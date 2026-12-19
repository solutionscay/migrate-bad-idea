using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>
/// Cut Sheet Entry on the server: BR-CUT-01 to BR-CUT-04, the version check, the upload and the change events.
/// Each test has its own server and database, loaded from the export.
/// </summary>
public sealed class CutSheetTests : IDisposable
{
    // From the export: BRENT3 has the parts BRENT2, KC0016, BRENT and 10002, and files for Ventis 1 and Ventis 2.
    // Job 1007 uses BRENT3 on Ventis 1; jobs 1006 and 1008 use it on Ventis 2.
    private const string Brent3 = "HR11GA-48X120-BRENT3";
    private const string Lid = "HR11GA-48X120-BCLID"; // one part (KC0005), no program file, no job

    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    private HttpClient Http => _server.Http;

    [Fact]
    public async Task The_list_has_each_sheet_once_sorted_by_id_and_filters_by_id_description_and_product()
    {
        var all = await List("");
        Assert.Equal(all.Select(s => s.CutSheetId).Order(StringComparer.Ordinal), all.Select(s => s.CutSheetId));
        Assert.Single(all, s => s.CutSheetId == "HR316-15X28-BOTHNDL"); // D-11: the export has it twice; the first row wins
        Assert.Equal(["BRENT2", "KC0016", "BRENT", "10002"], all.Single(s => s.CutSheetId == Brent3).ProductIds);

        Assert.Equal([Brent3], (await List("?q=brent3")).Select(s => s.CutSheetId));
        Assert.Equal(["HR11GA-48X120-BRENT1", "HR11GA-48X120-BRENT2", Brent3, "HR11GA-48X120-BRENT4"],
            (await List("?description=test cut sheet")).Select(s => s.CutSheetId));
        Assert.All(await List("?product=kc0016"), s => Assert.Contains("KC0016", s.ProductIds));
        Assert.Contains(await List("?product=kc0016"), s => s.CutSheetId == Brent3);
    }

    [Fact]
    public async Task The_detail_has_the_material_the_parts_the_files_and_the_image()
    {
        var sheet = await Sheet(Brent3);
        Assert.Equal(("Third Test Cut Sheet for Brent", "Material1", "First Material"), (sheet.Description, sheet.MaterialId, sheet.MaterialDescription));
        Assert.Equal([("BRENT2", 5), ("KC0016", 2), ("BRENT", 3), ("10002", 2)], sheet.Parts.Select(p => (p.ProductId, p.Quantity ?? 0)));
        Assert.Equal("Second Test Data Part for Brent", sheet.Parts[0].ProductDescription);
        Assert.Equal([("Ventis 2", "HR11GA-48X120-BRENT3-VENTIS2"), ("Ventis 1", "HR11GA-48X120-BRENT3-VENTIS1")],
            sheet.Files.Select(f => (f.LaserId, f.CutSheetFileId)));
        Assert.NotNull(sheet.ImageFileId);
        Assert.Equal(CutSheetRulesAll, sheet.AllowedActions.Order());
    }

    private static readonly string[] CutSheetRulesAll =
        [CutSheetActions.AddFile, CutSheetActions.AddPart, CutSheetActions.Edit, CutSheetActions.SetImage];

    /// <summary>BR-CUT-01 and OD-06-18: a new sheet needs an id that no other sheet has; after that, the id cannot change.</summary>
    [Fact]
    public async Task A_new_sheet_needs_a_unique_id_that_cannot_change_later()
    {
        await Refused(Http.PostAsJsonAsync("/api/v1/cut-sheets", new NewCutSheet("  ", "x", null, null), ApiJson.Options),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "cut_sheet_id");
        await Refused(Http.PostAsJsonAsync("/api/v1/cut-sheets", new NewCutSheet(Brent3.ToLower(), "x", null, null), ApiJson.Options),
            HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        await Refused(Http.PostAsJsonAsync("/api/v1/cut-sheets", new NewCutSheet("NEW-1", "x", "No such material", null), ApiJson.Options),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "material_id");

        using var created = await Http.PostAsJsonAsync("/api/v1/cut-sheets", new NewCutSheet(" NEW-1 ", "New sheet", "Material2", "Use the new nozzle"), ApiJson.Options);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var sheet = (await created.Content.ReadFromJsonAsync<CutSheetDetail>(ApiJson.Options))!;
        Assert.Equal(("NEW-1", "New sheet", "Material2", "Second Material", "Use the new nozzle", 1),
            (sheet.CutSheetId, sheet.Description, sheet.MaterialId, sheet.MaterialDescription, sheet.Notes, sheet.Version));
        Assert.Empty(sheet.Parts);
        Assert.Empty(sheet.Files);

        // An edit has no id field. A body with one changes nothing of the id.
        using var edit = await Http.PatchAsync($"/api/v1/cut-sheets/{sheet.Id}",
            JsonContent.Create(new { version = 1, cut_sheet_id = "RENAMED", description = "Edited", material_id = "Material1", notes = (string?)null }));
        edit.EnsureSuccessStatusCode();
        var edited = (await edit.Content.ReadFromJsonAsync<CutSheetDetail>(ApiJson.Options))!;
        Assert.Equal(("NEW-1", "Edited", "Material1", null, 2), (edited.CutSheetId, edited.Description, edited.MaterialId, edited.Notes, edited.Version));
        Assert.False(await _server.Scoped(db => db.CutSheets.AnyAsync(s => s.CutSheetId == "RENAMED")));
    }

    /// <summary>
    /// BR-CUT-01: the material id is unique too. No screen of this epic edits materials (the reference data screens
    /// are #19); the unique key of the database holds the rule, and a sheet can only pick an existing material.
    /// </summary>
    [Fact]
    public async Task The_database_refuses_a_second_material_with_the_same_id()
    {
        await _server.WithDbAsync(async db =>
        {
            db.Add(new Material { MaterialId = "Material1" });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        });
    }

    /// <summary>BR-CUT-02: a product, a quantity greater than 0, and a product only one time on a sheet.</summary>
    [Fact]
    public async Task A_part_needs_a_product_and_a_quantity_above_0_and_is_on_a_sheet_only_once()
    {
        var sheet = await Sheet(Lid);
        await Refused(Post(sheet, "products", new NewCutSheetPart(null, 2)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "product_id");
        await Refused(Post(sheet, "products", new NewCutSheetPart("NO SUCH PART", 2)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "product_id");
        await Refused(Post(sheet, "products", new NewCutSheetPart("BRENT", 0)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "quantity");
        await Refused(Post(sheet, "products", new NewCutSheetPart("BRENT", -3)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "quantity");
        await Refused(Post(sheet, "products", new NewCutSheetPart("BRENT", null)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "quantity");
        var twice = await Refused(Post(sheet, "products", new NewCutSheetPart("KC0005", 4)), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        Assert.Equal($"Product KC0005 is already on cut sheet {Lid}. Change its quantity instead.", twice.Detail);

        var added = await Ok(Post(sheet, "products", new NewCutSheetPart("BRENT", 7)));
        Assert.Equal([("KC0005", 10), ("BRENT", 7)], added.Parts.Select(p => (p.ProductId, p.Quantity ?? 0)));
        var part = added.Parts[1];
        await Refused(Patch(sheet, $"products/{part.Id}", new CutSheetPartEdit(part.Version, 0)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "quantity");
        var changed = await Ok(Patch(sheet, $"products/{part.Id}", new CutSheetPartEdit(part.Version, 9)));
        Assert.Equal((9, part.Version + 1), (changed.Parts[1].Quantity, changed.Parts[1].Version));
    }

    /// <summary>BR-CUT-03 and D-26: a laser, a file id, and one file for each sheet and laser.</summary>
    [Fact]
    public async Task A_program_file_needs_a_laser_and_a_file_id_and_each_laser_has_one_file_on_a_sheet()
    {
        var sheet = await Sheet(Lid);
        await Refused(Post(sheet, "files", new NewProgramFile(null, "LID-V1")), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "laser_id");
        await Refused(Post(sheet, "files", new NewProgramFile("Ventis 9", "LID-V9")), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "laser_id");
        await Refused(Post(sheet, "files", new NewProgramFile("Ventis 1", " ")), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "cut_sheet_file_id");

        var added = await Ok(Post(sheet, "files", new NewProgramFile("Ventis 1", "LID-V1")));
        var file = Assert.Single(added.Files);
        Assert.Equal(("Ventis 1", "LID-V1"), (file.LaserId, file.CutSheetFileId));
        Assert.Empty(file.UsedByJobs);
        Assert.Contains(CutSheetActions.Remove, file.AllowedActions);

        var renamed = await Ok(Patch(sheet, $"files/{file.Id}", new ProgramFileEdit(file.Version, "LID-V1-B")));
        Assert.Equal("LID-V1-B", Assert.Single(renamed.Files).CutSheetFileId);
        await Refused(Patch(sheet, $"files/{file.Id}", new ProgramFileEdit(file.Version + 1, "")), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "cut_sheet_file_id");
    }

    /// <summary>
    /// T-07-33: a second sheet with the same id and a second file for the same laser are refused; when a part is
    /// removed, the program files of the sheet stay (BR-CUT-04, D-12: FileMaker deleted them).
    /// </summary>
    [Fact]
    public async Task T_07_33_duplicate_sheet_and_duplicate_laser_file_are_refused_and_the_files_stay_after_a_part_is_removed()
    {
        await Refused(Http.PostAsJsonAsync("/api/v1/cut-sheets", new NewCutSheet(Brent3, "Again", null, null), ApiJson.Options),
            HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        var sheet = await Sheet(Brent3);
        var duplicate = await Refused(Post(sheet, "files", new NewProgramFile("Ventis 1", "OTHER-FILE")), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        Assert.Equal($"Cut sheet {Brent3} already has a program file for Ventis 1. Change that file instead.", duplicate.Detail);
        Assert.Equal(2, duplicate.Current!.Value.GetProperty("files").GetArrayLength()); // the 409 carries the sheet as it is

        var part = sheet.Parts.Single(p => p.ProductId == "BRENT");
        var after = await Ok(Http.DeleteAsync($"/api/v1/cut-sheets/{sheet.Id}/products/{part.Id}?version={part.Version}"));
        Assert.DoesNotContain(after.Parts, p => p.ProductId == "BRENT");
        Assert.Equal(sheet.Files.Select(f => (f.Id, f.LaserId, f.CutSheetFileId)), after.Files.Select(f => (f.Id, f.LaserId, f.CutSheetFileId)));
        Assert.Equal(2, await _server.Scoped(db => db.CutSheetFiles.CountAsync(f => f.CutSheetId == Brent3)));

        // All parts gone: the files still stay.
        foreach (var other in after.Parts)
            (await Http.DeleteAsync($"/api/v1/cut-sheets/{sheet.Id}/products/{other.Id}?version={other.Version}")).EnsureSuccessStatusCode();
        Assert.Equal(2, (await Sheet(Brent3)).Files.Count);
    }

    [Fact]
    public async Task A_program_file_that_a_job_uses_cannot_be_removed()
    {
        var sheet = await Sheet(Brent3);
        var used = sheet.Files.Single(f => f.LaserId == "Ventis 1");
        Assert.Equal([1007], used.UsedByJobs);
        Assert.DoesNotContain(CutSheetActions.Remove, used.AllowedActions); // the client shows no Remove button

        var refusal = await Refused(Http.DeleteAsync($"/api/v1/cut-sheets/{sheet.Id}/files/{used.Id}?version={used.Version}"),
            HttpStatusCode.Conflict, ErrorCodes.InUse);
        Assert.Contains("1007", refusal.Detail);
        Assert.Equal(2, (await Sheet(Brent3)).Files.Count);

        // When no job uses it any more, it can go.
        await _server.WithDbAsync(db => db.Jobs.Where(j => j.JobId == 1007).ExecuteUpdateAsync(s => s.SetProperty(j => j.LaserId, "Ventis 2")));
        var free = (await Sheet(Brent3)).Files.Single(f => f.LaserId == "Ventis 1");
        Assert.Contains(CutSheetActions.Remove, free.AllowedActions);
        var after = await Ok(Http.DeleteAsync($"/api/v1/cut-sheets/{sheet.Id}/files/{free.Id}?version={free.Version}"));
        Assert.Equal(["Ventis 2"], after.Files.Select(f => f.LaserId));
    }

    /// <summary>The version check of each edit and removal: an old version gives 409 stale_version with the current data, and changes nothing.</summary>
    [Fact]
    public async Task An_old_version_is_refused_with_the_current_data_and_changes_nothing()
    {
        var sheet = await Sheet(Brent3);
        var first = await Ok(Patch(sheet, "", new CutSheetEdit(sheet.Version, "Changed by A", sheet.MaterialId, null)));
        Assert.Equal(sheet.Version + 1, first.Version);

        var stale = await Refused(Patch(sheet, "", new CutSheetEdit(sheet.Version, "Changed by B", sheet.MaterialId, null)),
            HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        var current = stale.Current!.Value.Deserialize<CutSheetDetail>(ApiJson.Options)!;
        Assert.Equal(("Changed by A", first.Version), (current.Description, current.Version));
        await Refused(Http.PutAsJsonAsync($"/api/v1/cut-sheets/{sheet.Id}/image", new CutSheetImageEdit(sheet.Version, null), ApiJson.Options),
            HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        await Refused(Patch(sheet, "", new CutSheetEdit(null, "No version", null, null)), HttpStatusCode.BadRequest, ErrorCodes.BadRequest);

        var part = sheet.Parts[0];
        await Ok(Patch(sheet, $"products/{part.Id}", new CutSheetPartEdit(part.Version, 8)));
        await Refused(Patch(sheet, $"products/{part.Id}", new CutSheetPartEdit(part.Version, 9)), HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        await Refused(Http.DeleteAsync($"/api/v1/cut-sheets/{sheet.Id}/products/{part.Id}?version={part.Version}"), HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        var file = sheet.Files[0];
        await Ok(Patch(sheet, $"files/{file.Id}", new ProgramFileEdit(file.Version, "RENAMED-FILE")));
        await Refused(Patch(sheet, $"files/{file.Id}", new ProgramFileEdit(file.Version, "OTHER")), HttpStatusCode.Conflict, ErrorCodes.StaleVersion);

        var now = await Sheet(Brent3);
        Assert.Equal(("Changed by A", 8, "RENAMED-FILE"), (now.Description, now.Parts[0].Quantity ?? 0, now.Files[0].CutSheetFileId));
        Assert.Equal(sheet.Parts.Count, now.Parts.Count);
    }

    [Fact]
    public async Task A_quantity_edit_on_a_sheet_does_not_change_the_lines_of_released_jobs()
    {
        var lines = await JobLines();
        Assert.NotEmpty(lines);
        var sheet = await Sheet(Brent3);
        foreach (var part in sheet.Parts)
            await Ok(Patch(sheet, $"products/{part.Id}", new CutSheetPartEdit(part.Version, (part.Quantity ?? 1) * 10)));
        Assert.Equal(lines, await JobLines());

        // The lines of the jobs on this sheet, with their quantities and versions.
        Task<List<(int, string, int?, int?, int)>> JobLines() => _server.Scoped(db => (
            from line in db.SubJobs
            join job in db.Jobs on line.JobId equals job.JobId
            where job.CutSheetId == Brent3
            orderby line.JobId, line.ProductId
            select new { line.JobId, line.ProductId, line.PartQuantity, line.SheetQuantity, line.RowVersion })
            .ToListAsync().ContinueWith(t => t.Result.Select(l => (l.JobId, l.ProductId, l.PartQuantity, l.SheetQuantity, l.RowVersion)).ToList()));
    }

    /// <summary>T-05-15, without the links that expire: PNG and JPEG up to 20 MB; others are refused with a clear message.</summary>
    [Fact]
    public async Task T_05_15_the_upload_takes_PNG_and_JPEG_up_to_20_MB_and_refuses_others()
    {
        var png = await Upload(TestImages.Png(), "sheet.png", "image/png");
        Assert.Equal(HttpStatusCode.Created, png.StatusCode);
        var info = (await png.Content.ReadFromJsonAsync<StoredFileInfo>(ApiJson.Options))!;
        Assert.Equal(("sheet.png", "image/png", TestImages.Png().Length), (info.Filename, info.ContentType, info.SizeBytes));
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(TestImages.Png())), info.Sha256);
        var row = await _server.Scoped(db => db.StoredFiles.SingleAsync(f => f.Id == info.FileId));
        Assert.Equal((info.Sha256, info.SizeBytes), (row.Sha256, row.SizeBytes));
        Assert.Equal(TestImages.Png(), await Http.GetByteArrayAsync($"/api/v1/files/{info.FileId}"));

        // A JPEG of exactly 20 MB is accepted. The type comes from the bytes, not from the name or the sent type.
        var jpeg = TestImages.Jpeg(UploadLimits.MaxBytes);
        using (var big = await Upload(jpeg, "photo.bin", "application/octet-stream"))
        {
            Assert.Equal(HttpStatusCode.Created, big.StatusCode);
            Assert.Equal("image/jpeg", (await big.Content.ReadFromJsonAsync<StoredFileInfo>(ApiJson.Options))!.ContentType);
        }

        var tooLarge = await Refused(Upload(TestImages.Jpeg(21 * 1024 * 1024), "large.jpg", "image/jpeg"), HttpStatusCode.RequestEntityTooLarge, UploadErrorCodes.FileTooLarge);
        Assert.Contains("20 MB", tooLarge.Detail);
        byte[] exe = [(byte)'M', (byte)'Z', 0x90, 0, 3, 0, 0, 0];
        var program = await Refused(Upload(exe, "setup.exe", "application/octet-stream"), HttpStatusCode.UnsupportedMediaType, UploadErrorCodes.UnsupportedType);
        Assert.Contains("PNG or JPEG", program.Detail);
        await Refused(Upload("%PDF-1.7\n"u8.ToArray(), "drawing.pdf", "application/pdf"), HttpStatusCode.UnsupportedMediaType, UploadErrorCodes.UnsupportedType);
        await Refused(Upload(exe, "fake.png", "image/png"), HttpStatusCode.UnsupportedMediaType, UploadErrorCodes.UnsupportedType);
        await Refused(Http.PostAsync("/api/v1/files", new StringContent("no form")), HttpStatusCode.BadRequest, ErrorCodes.BadRequest);
        Assert.Equal(2, await _server.Scoped(db => db.StoredFiles.CountAsync(f => f.SourceTable == null)));

        // A new image of a sheet is a new file; the old file stays.
        var sheet = await Sheet(Brent3);
        var old = sheet.ImageFileId!.Value;
        var oldBytes = await Http.GetByteArrayAsync($"/api/v1/files/{old}");
        var replaced = await Ok(Http.PutAsJsonAsync($"/api/v1/cut-sheets/{sheet.Id}/image", new CutSheetImageEdit(sheet.Version, info.FileId), ApiJson.Options));
        Assert.Equal((info.FileId, sheet.Version + 1), (replaced.ImageFileId!.Value, replaced.Version));
        Assert.Equal(oldBytes, await Http.GetByteArrayAsync($"/api/v1/files/{old}"));
        await Refused(Http.PutAsJsonAsync($"/api/v1/cut-sheets/{sheet.Id}/image", new CutSheetImageEdit(replaced.Version, 99999), ApiJson.Options),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "file_id");
    }

    [Fact]
    public async Task Each_saved_command_sends_the_cut_sheet_laser_and_job_scopes_and_a_refusal_sends_none()
    {
        var events = new ConcurrentQueue<QueueChanged>();
        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(Http.BaseAddress!, ApiRoutes.Hub), options =>
            {
                options.HttpMessageHandlerFactory = _ => _server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .AddJsonProtocol(options => ApiJson.Configure(options.PayloadSerializerOptions))
            .Build();
        hub.On<QueueChanged>(ApiRoutes.QueueChanged, events.Enqueue);
        await hub.StartAsync();

        var sheet = await Sheet(Lid);
        await Refused(Post(sheet, "products", new NewCutSheetPart("KC0005", 1)), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        await Task.Delay(300);
        Assert.Empty(events);

        await Ok(Post(sheet, "products", new NewCutSheetPart("BRENT", 1)));
        for (var i = 0; i < 100 && events.Count < 3; i++) await Task.Delay(50);
        await Task.Delay(200);
        Assert.Equal([CutSheetApi.Scope, ChangeScopes.Jobs, ChangeScopes.Laser], events.Select(e => e.Scope).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Each_refusal_of_cut_sheet_entry_has_a_code_and_a_text_for_the_user()
    {
        var sheet = await Sheet(Brent3);
        var refusals = new List<ApiProblem<JsonElement?>>
        {
            await Refused(Http.GetAsync("/api/v1/cut-sheets/99999"), HttpStatusCode.NotFound, ErrorCodes.NotFound),
            await Refused(Http.DeleteAsync($"/api/v1/cut-sheets/{sheet.Id}/products/99999?version=1"), HttpStatusCode.NotFound, ErrorCodes.NotFound),
            await Refused(Http.DeleteAsync($"/api/v1/cut-sheets/{sheet.Id}/files/99999?version=1"), HttpStatusCode.NotFound, ErrorCodes.NotFound),
            await Refused(Http.DeleteAsync($"/api/v1/cut-sheets/{sheet.Id}"), HttpStatusCode.MethodNotAllowed, ErrorCodes.BadRequest), // no delete of a full sheet
            await Refused(Http.PostAsync("/api/v1/cut-sheets", new StringContent("{not json", System.Text.Encoding.UTF8, "application/json")),
                HttpStatusCode.BadRequest, ErrorCodes.BadRequest),
            await Refused(Post(sheet, "files", new NewProgramFile("Ventis 2", "X")), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey),
            await Refused(Post(sheet, "products", new NewCutSheetPart("BRENT", 0)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "quantity"),
        };
        foreach (var problem in refusals)
        {
            Assert.False(string.IsNullOrWhiteSpace(problem.Title));
            Assert.EndsWith(".", problem.Detail);
            foreach (var word in new[] { "SQLite", "constraint", "Exception", "UNIQUE", "product_on_sheet", "cut_sheet_files" })
                Assert.DoesNotContain(word, problem.Detail);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------

    private async Task<List<CutSheetRow>> List(string query) =>
        (await Http.GetFromJsonAsync<List<CutSheetRow>>($"/api/v1/cut-sheets{query}", ApiJson.Options))!;

    private async Task<CutSheetDetail> Sheet(string cutSheetId)
    {
        var id = (await List("")).Single(s => s.CutSheetId == cutSheetId).Id;
        return (await Http.GetFromJsonAsync<CutSheetDetail>($"/api/v1/cut-sheets/{id}", ApiJson.Options))!;
    }

    private Task<HttpResponseMessage> Post<T>(CutSheetDetail sheet, string path, T body) =>
        Http.PostAsJsonAsync($"/api/v1/cut-sheets/{sheet.Id}/{path}", body, ApiJson.Options);

    private Task<HttpResponseMessage> Patch<T>(CutSheetDetail sheet, string path, T body) =>
        Http.PatchAsJsonAsync($"/api/v1/cut-sheets/{sheet.Id}{(path == "" ? "" : "/" + path)}", body, ApiJson.Options);

    private Task<HttpResponseMessage> Upload(byte[] bytes, string name, string type)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        form.Add(file, UploadLimits.FormField, name);
        return Http.PostAsync("/api/v1/files", form);
    }

    private static async Task<CutSheetDetail> Ok(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<CutSheetDetail>(body, ApiJson.Options)!;
    }

    private static async Task<ApiProblem<JsonElement?>> Refused(Task<HttpResponseMessage> request, HttpStatusCode status, string code, string? field = null)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Expected {status}, got {(int)response.StatusCode}: {body}");
        Assert.Equal(ProblemMiddleware.ContentType, response.Content.Headers.ContentType?.MediaType);
        var problem = JsonSerializer.Deserialize<ApiProblem<JsonElement?>>(body, ApiJson.Options)!;
        Assert.Equal(code, problem.Code);
        if (field is not null) Assert.Equal(field, Assert.Single(problem.Errors!).Field);
        return problem;
    }
}

/// <summary>Small valid images for the upload tests.</summary>
public static class TestImages
{
    /// <summary>A PNG of 1x1 pixel.</summary>
    public static byte[] Png() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    /// <summary>A file of the given size that starts as a JPEG.</summary>
    public static byte[] Jpeg(long size)
    {
        var bytes = new byte[size];
        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        bytes[3] = 0xE0;
        return bytes;
    }
}
