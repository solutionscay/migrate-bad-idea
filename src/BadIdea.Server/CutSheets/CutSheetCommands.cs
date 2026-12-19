using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.CutSheets;

/// <summary>
/// The commands of Cut Sheet Entry (OP-CUT-01, OP-CUT-02). Each one runs in <see cref="CommandRunner"/>: one transaction
/// that starts with BEGIN IMMEDIATE, so the checks below see the result of a command that came first. The unique keys
/// of the database are the last defence. An edit or a removal sends the version that the client read (row_version).
/// </summary>
public class CutSheetCommands(ShopDb db, CommandRunner runner)
{
    public async Task<long> CreateAsync(NewCutSheet body)
    {
        var id = CutSheetRules.Clean(body.CutSheetId);
        long created = 0;
        await runner.RunAsync($"cut sheet {id}", async changes =>
        {
            // BR-CUT-01: unique and not empty. FileMaker compares without case, so "abc" and "ABC" are the same sheet.
            if (id is null) throw CutSheetRules.Invalid("cut_sheet_id", "required", "Type a cut sheet ID.");
            if (await db.CutSheets.AnyAsync(s => s.CutSheetId.ToLower() == id.ToLower()))
                throw Refusals.Conflict(ErrorCodes.DuplicateKey, $"Cut sheet {id} already exists. Type a different ID.");
            var material = await MaterialAsync(body.MaterialId);
            var sheet = new CutSheet { CutSheetId = id, Description = CutSheetRules.Clean(body.Description), MaterialId = material, Notes = CutSheetRules.Clean(body.Notes) };
            db.Add(sheet);
            await db.SaveChangesAsync();
            created = sheet.Id;
            Changed(changes);
        });
        return created;
    }

    /// <summary>Description, material and notes. The id cannot change (OD-06-18).</summary>
    public Task EditAsync(long id, CutSheetEdit body) => RunOnSheetAsync(id, async (sheet, changes) =>
    {
        Refusals.CheckVersion(body.Version, sheet.RowVersion, $"cut sheet {sheet.CutSheetId}");
        sheet.Description = CutSheetRules.Clean(body.Description);
        sheet.MaterialId = await MaterialAsync(body.MaterialId);
        sheet.Notes = CutSheetRules.Clean(body.Notes);
        db.Entry(sheet).State = EntityState.Modified; // a save with the same values is still a save: the version goes up
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>Sets the image of the sheet to an uploaded file. The old file stays in the database (D-10).</summary>
    public Task SetImageAsync(long id, CutSheetImageEdit body) => RunOnSheetAsync(id, async (sheet, changes) =>
    {
        Refusals.CheckVersion(body.Version, sheet.RowVersion, $"cut sheet {sheet.CutSheetId}");
        if (body.FileId is { } fileId && !await db.StoredFiles.AnyAsync(f => f.Id == fileId))
            throw CutSheetRules.Invalid("file_id", "unknown", "The image is not on the server. Upload it again.");
        sheet.ImageFileId = body.FileId;
        db.Entry(sheet).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>BR-CUT-02: a product, a quantity greater than 0, and each product only one time on a sheet.</summary>
    public Task AddPartAsync(long id, NewCutSheetPart body) => RunOnSheetAsync(id, async (sheet, changes) =>
    {
        var productId = CutSheetRules.Clean(body.ProductId) ?? throw CutSheetRules.Invalid("product_id", "required", "Select a product.");
        if (!await db.Products.AnyAsync(p => p.ProductId == productId))
            throw CutSheetRules.Invalid("product_id", "unknown", $"Product {productId} does not exist.");
        CheckQuantity(body.Quantity);
        if (await db.ProductsOnSheets.AnyAsync(p => p.CutSheetId == sheet.CutSheetId && p.ProductId == productId))
            throw Refusals.Conflict(ErrorCodes.DuplicateKey, $"Product {productId} is already on cut sheet {sheet.CutSheetId}. Change its quantity instead.");
        db.Add(new ProductOnSheet { CutSheetId = sheet.CutSheetId, ProductId = productId, Quantity = body.Quantity });
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>
    /// The parts per sheet. The lines of jobs keep their quantities: a job copied them when it was released, and this
    /// command changes no job.
    /// </summary>
    public Task EditPartAsync(long id, long partId, CutSheetPartEdit body) => RunOnSheetAsync(id, async (sheet, changes) =>
    {
        var part = await PartAsync(sheet, partId);
        Refusals.CheckVersion(body.Version, part.RowVersion, $"product {part.ProductId} on cut sheet {sheet.CutSheetId}");
        CheckQuantity(body.Quantity);
        part.Quantity = body.Quantity;
        db.Entry(part).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>BR-CUT-04 (D-12): the program files of the sheet stay. FileMaker deleted them.</summary>
    public Task RemovePartAsync(long id, long partId, int? version) => RunOnSheetAsync(id, async (sheet, changes) =>
    {
        var part = await PartAsync(sheet, partId);
        Refusals.CheckVersion(version, part.RowVersion, $"product {part.ProductId} on cut sheet {sheet.CutSheetId}");
        db.Remove(part);
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>BR-CUT-03 (D-26): a laser, a file id, and one file for each sheet and laser.</summary>
    public Task AddFileAsync(long id, NewProgramFile body) => RunOnSheetAsync(id, async (sheet, changes) =>
    {
        var laserId = CutSheetRules.Clean(body.LaserId) ?? throw CutSheetRules.Invalid("laser_id", "required", "Select a laser.");
        if (!await db.Lasers.AnyAsync(l => l.LaserId == laserId))
            throw CutSheetRules.Invalid("laser_id", "unknown", $"Laser {laserId} does not exist.");
        var fileId = CutSheetRules.Clean(body.CutSheetFileId)
            ?? throw CutSheetRules.Invalid("cut_sheet_file_id", "required", "Type the name of the program file.");
        if (await db.CutSheetFiles.AnyAsync(f => f.CutSheetId == sheet.CutSheetId && f.LaserId == laserId))
            throw Refusals.Conflict(ErrorCodes.DuplicateKey,
                $"Cut sheet {sheet.CutSheetId} already has a program file for {laserId}. Change that file instead.");
        db.Add(new CutSheetFile { CutSheetId = sheet.CutSheetId, LaserId = laserId, CutSheetFileId = fileId });
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>The name of the program file. A different laser is a different row: remove this one and add that one.</summary>
    public Task EditFileAsync(long id, long fileRowId, ProgramFileEdit body) => RunOnSheetAsync(id, async (sheet, changes) =>
    {
        var file = await FileAsync(sheet, fileRowId);
        Refusals.CheckVersion(body.Version, file.RowVersion, $"the program file for {file.LaserId}");
        file.CutSheetFileId = CutSheetRules.Clean(body.CutSheetFileId)
            ?? throw CutSheetRules.Invalid("cut_sheet_file_id", "required", "Type the name of the program file.");
        db.Entry(file).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>Refused (409 in_use) while a job has this sheet and this laser.</summary>
    public Task RemoveFileAsync(long id, long fileRowId, int? version) => RunOnSheetAsync(id, async (sheet, changes) =>
    {
        var file = await FileAsync(sheet, fileRowId);
        Refusals.CheckVersion(version, file.RowVersion, $"the program file for {file.LaserId}");
        var jobs = await db.Jobs.Where(j => j.CutSheetId == sheet.CutSheetId && j.LaserId == file.LaserId)
            .OrderBy(j => j.JobId).Select(j => j.JobId).ToListAsync();
        if (jobs.Count > 0) throw CutSheetRules.FileInUse(file.LaserId, jobs);
        db.Remove(file);
        await db.SaveChangesAsync();
        Changed(changes);
    });

    private async Task RunOnSheetAsync(long id, Func<CutSheet, ChangeSet, Task> command)
    {
        var name = await db.CutSheets.Where(s => s.Id == id).Select(s => s.CutSheetId).SingleOrDefaultAsync();
        await runner.RunAsync($"cut sheet {name ?? id.ToString()}", async changes =>
        {
            var sheet = await db.CutSheets.SingleOrDefaultAsync(s => s.Id == id) ?? throw NotFound(id);
            await command(sheet, changes);
        });
    }

    public static RefusedException NotFound(long id) => Refusals.NotFound($"Cut sheet {id} does not exist.");

    private async Task<string?> MaterialAsync(string? materialId)
    {
        var id = CutSheetRules.Clean(materialId);
        if (id is not null && !await db.Materials.AnyAsync(m => m.MaterialId == id))
            throw CutSheetRules.Invalid("material_id", "unknown", $"Material {id} does not exist.");
        return id;
    }

    private async Task<ProductOnSheet> PartAsync(CutSheet sheet, long partId) =>
        await db.ProductsOnSheets.SingleOrDefaultAsync(p => p.Id == partId && p.CutSheetId == sheet.CutSheetId)
        ?? throw Refusals.NotFound($"This product is no longer on cut sheet {sheet.CutSheetId}.");

    private async Task<CutSheetFile> FileAsync(CutSheet sheet, long fileRowId) =>
        await db.CutSheetFiles.SingleOrDefaultAsync(f => f.Id == fileRowId && f.CutSheetId == sheet.CutSheetId)
        ?? throw Refusals.NotFound($"This program file is no longer on cut sheet {sheet.CutSheetId}.");

    private static void CheckQuantity(int? quantity)
    {
        if (quantity is not > 0)
            throw CutSheetRules.Invalid("quantity", "must_be_positive", "The quantity must be a whole number greater than 0.");
    }

    /// <summary>The cut sheet list and details change. The laser queue and the job screens show the sheet too.</summary>
    private static void Changed(ChangeSet changes)
    {
        changes.Add(CutSheetApi.Scope);
        changes.Add(ChangeScopes.Laser);
        changes.Add(ChangeScopes.Jobs);
    }
}
