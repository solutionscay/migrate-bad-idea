using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.CutSheets;

/// <summary>Reads for Cut Sheet Entry (OP-CUT-01, OP-CUT-02).</summary>
public class CutSheetQueries(ShopDb db)
{
    /// <summary>The sheets, sorted by cut sheet id (scripts 10, 80). The filters are "contains", without case.</summary>
    public async Task<List<CutSheetRow>> ListAsync(string? q, string? description, string? product)
    {
        var sheets = db.CutSheets.AsNoTracking().Where(s => s.Active);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim().ToLower();
            sheets = sheets.Where(s => s.CutSheetId.ToLower().Contains(text));
        }
        if (!string.IsNullOrWhiteSpace(description))
        {
            var text = description.Trim().ToLower();
            sheets = sheets.Where(s => s.Description != null && s.Description.ToLower().Contains(text));
        }
        if (!string.IsNullOrWhiteSpace(product))
        {
            var text = product.Trim().ToLower();
            sheets = sheets.Where(s => db.ProductsOnSheets.Any(p => p.CutSheetId == s.CutSheetId && p.ProductId.ToLower().Contains(text)));
        }

        var found = await sheets.OrderBy(s => s.CutSheetId).ToListAsync();
        var products = (await db.ProductsOnSheets.AsNoTracking().OrderBy(p => p.Id).Select(p => new { p.CutSheetId, p.ProductId }).ToListAsync())
            .ToLookup(p => p.CutSheetId, p => p.ProductId);
        return found.Select(s => new CutSheetRow(s.Id, s.CutSheetId, s.Description, s.MaterialId, products[s.CutSheetId].ToList())).ToList();
    }

    public async Task<CutSheetDetail?> DetailAsync(long id)
    {
        var sheet = await db.CutSheets.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id);
        if (sheet is null) return null;

        var material = await db.Materials.AsNoTracking().SingleOrDefaultAsync(m => m.MaterialId == sheet.MaterialId);
        // Unsorted in FileMaker (portal 25); here in the order they were added.
        var parts = await (
            from part in db.ProductsOnSheets.AsNoTracking()
            join product in db.Products on part.ProductId equals product.ProductId
            where part.CutSheetId == sheet.CutSheetId
            orderby part.Id
            select new CutSheetPart(part.Id, part.RowVersion, part.ProductId, product.Description, part.Quantity, CutSheetRules.RowActions))
            .ToListAsync();

        var files = await db.CutSheetFiles.AsNoTracking().Where(f => f.CutSheetId == sheet.CutSheetId).OrderBy(f => f.Id).ToListAsync();
        var users = (await db.Jobs.AsNoTracking().Where(j => j.CutSheetId == sheet.CutSheetId && j.LaserId != null)
                .OrderBy(j => j.JobId).Select(j => new { j.LaserId, j.JobId }).ToListAsync())
            .ToLookup(j => j.LaserId!, j => j.JobId);
        var runs = (await db.LaserRuns.AsNoTracking().Where(r => r.CutSheetId == sheet.CutSheetId && r.TimeStop != null).ToListAsync())
            .ToLookup(r => r.CutSheetFileId ?? "", r => (r.TimeStop!.Value - r.TimeStart).TotalSeconds);

        return new CutSheetDetail(sheet.Id, sheet.RowVersion, sheet.CutSheetId, sheet.Description, sheet.MaterialId,
            material?.Description, sheet.Notes, sheet.ImageFileId, parts,
            files.Select(f =>
            {
                var jobs = users[f.LaserId].ToList();
                var times = runs[f.CutSheetFileId].ToList();
                return new CutSheetProgramFile(f.Id, f.RowVersion, f.LaserId, f.CutSheetFileId,
                    times.Count == 0 ? null : times.Average(), jobs, CutSheetRules.FileActions(jobs));
            }).ToList(),
            CutSheetRules.SheetActions);
    }

    /// <summary>The values of the pickers: materials, products and lasers that are active.</summary>
    public async Task<CutSheetChoices> ChoicesAsync() => new(
        await db.Materials.AsNoTracking().Where(m => m.Active).OrderBy(m => m.MaterialId).Select(m => new Choice(m.MaterialId, m.Description)).ToListAsync(),
        await db.Products.AsNoTracking().Where(p => p.Active).OrderBy(p => p.ProductId).Select(p => new Choice(p.ProductId, p.Description)).ToListAsync(),
        await db.Lasers.AsNoTracking().Where(l => l.Active).OrderBy(l => l.LaserId).Select(l => l.LaserId).ToListAsync());
}
