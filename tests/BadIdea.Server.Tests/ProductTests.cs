using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BadIdea.Contracts;
using BadIdea.Server.Api;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>
/// Part Entry on the server: BR-PROD-01 to BR-PROD-04 and BR-PROD-06, the version check, the routing and the change
/// events. Each test has its own server and database, loaded from the export.
/// </summary>
public sealed class ProductTests : IDisposable
{
    // From the export: BRENT has Brake, Weld, Blast and Finishing, Brake Profile 2 (one step, with an image), BlastProfile1
    // and the image PartDiagram1.png. BRENT2 has Brake Profile 2 too. 10002 has no routing and no profile.
    private const string Brent = "BRENT";
    private const string Plain = "10002";

    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    private HttpClient Http => _server.Http;

    [Fact]
    public async Task The_list_is_sorted_by_product_id_filters_by_id_and_description_and_has_the_routing_in_the_fixed_order()
    {
        var all = await List("");
        Assert.Equal(all.Select(p => p.ProductId).Order(StringComparer.Ordinal), all.Select(p => p.ProductId));
        Assert.Equal(["Brake", "Weld", "Blast", "Finishing"], all.Single(p => p.ProductId == Brent).Processes); // D-20
        Assert.Equal(["Brake", "Weld", "Blast", "Tap", "Finishing"], all.Single(p => p.ProductId == "BRENT2").Processes);
        Assert.Empty(all.Single(p => p.ProductId == Plain).Processes);

        Assert.Equal([Brent, "BRENT2"], (await List("?q=brent")).Select(p => p.ProductId));
        Assert.Equal([Brent, "BRENT2"], (await List("?description=PART FOR BRENT")).Select(p => p.ProductId));
        Assert.Equal(["BRENT2"], (await List("?q=brent&description=second")).Select(p => p.ProductId));
    }

    [Fact]
    public async Task The_detail_of_BRENT_has_its_processes_sheets_image_brake_profile_with_its_step_image_and_blast_profile()
    {
        var part = await Part(Brent);
        Assert.Equal("Test Part for Brent", part.Description);
        Assert.Equal(["Brake", "Weld", "Blast", "Finishing"], part.Processes);
        Assert.Equal("PartDiagram1.png", await FileName(part.ImageFileId));
        Assert.Contains(part.Sheets, s => s.CutSheetId == "HR11GA-48X120-BRENT3" && s.Quantity == 3);

        var brake = part.Brake!;
        Assert.Equal(("Brake Profile 2", "Second Test Brake Profile", 19.4m), (brake.BrakeProfileId, brake.Description, brake.BrakeCost));
        var step = Assert.Single(brake.Steps);
        Assert.Equal((1, "Description for Profile 2 Step 1"), (step.Step, step.Description));
        Assert.Equal("Untitled (4).png", await FileName(step.FileId));
        Assert.Equal([Brent, "BRENT2"], brake.UsedBy);

        Assert.Equal(("BlastProfile1", "FirstTest Blast Profile", 5.7m), (part.Blast!.BlastProfileId, part.Blast.Description, part.Blast.BlastCost));
        Assert.Contains(ProductActions.EditBrakeProfile, part.AllowedActions);
        Assert.Contains(ProductActions.EditBlastProfile, part.AllowedActions);

        var plain = await Part(Plain);
        Assert.Null(plain.Brake);
        Assert.Null(plain.Blast);
        Assert.DoesNotContain(ProductActions.EditBrakeProfile, plain.AllowedActions); // nothing to edit
        Assert.DoesNotContain(ProductActions.AddStep, plain.AllowedActions);
        Assert.DoesNotContain(ProductActions.EditBlastProfile, plain.AllowedActions);
        Assert.Contains(ProductActions.NewBrakeProfile, plain.AllowedActions);
    }

    [Fact]
    public async Task The_choices_have_the_seven_brake_profiles_the_two_blast_profiles_and_the_processes_without_Laser()
    {
        var choices = (await Http.GetFromJsonAsync<ProductChoices>("/api/v1/products/choices", ApiJson.Options))!;
        Assert.Equal(["Brake Profile 1", "Brake Profile 2", "Brake Profile 3", "Brake Profile 4", "Brake Profile 5", "Brake Profile 6", "Brake Profile 7"],
            choices.BrakeProfiles.Select(b => b.Id));
        Assert.Equal(["BlastProfile1", "BlastProfile2"], choices.BlastProfiles.Select(b => b.Id));
        Assert.Equal(["Brake", "Weld", "Blast", "Tap", "Finishing"], choices.Processes);
        Assert.Contains(choices.CutSheets, s => s.CutSheetId == "HR11GA-48X120-BRENT3");
    }

    /// <summary>BR-PROD-01 and BR-PROD-02: a unique id, the routing in the fixed order, Laser never ticked.</summary>
    [Fact]
    public async Task A_new_part_needs_a_unique_id_and_a_routing_of_Brake_Weld_Blast_Tap_or_Finishing()
    {
        await Refused(Create(new NewProduct(" ", "x", null, null, null)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "product_id");
        await Refused(Create(new NewProduct("NEW-1", "x", null, null, ["Laser"])), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "processes");
        await Refused(Create(new NewProduct("NEW-1", "x", null, null, ["Completed"])), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "processes");
        await Refused(Create(new NewProduct("NEW-1", "x", -1m, null, null)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "unit_cost");
        await Refused(Create(new NewProduct("NEW-1", "x", null, -0.01m, null)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "unit_price");

        using var created = await Create(new NewProduct(" NEW-1 ", "New part", 12.5m, 30m, ["Finishing", "Brake", "Brake"]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var part = (await created.Content.ReadFromJsonAsync<ProductDetail>(ApiJson.Options))!;
        Assert.Equal(("NEW-1", "New part", 12.5m, 30m, 1), (part.ProductId, part.Description, part.UnitCost, part.UnitPrice, part.Version));
        Assert.Equal(["Brake", "Finishing"], part.Processes);
        Assert.Empty(part.Sheets);
    }

    /// <summary>T-07-31 (without the role part): a duplicate part is refused; a saved blast profile leaves the brake profile.</summary>
    [Fact]
    public async Task T_07_31_a_duplicate_part_is_refused_and_a_saved_blast_profile_does_not_change_the_brake_profile()
    {
        var problem = await Refused(Create(new NewProduct("brent", "x", null, null, null)), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        Assert.Equal("Part brent already exists. Type a different product ID.", problem.Detail);

        var part = await Part(Brent);
        var made = await Ok(Http.PostAsJsonAsync($"/api/v1/products/{part.Id}/blast-profile", new NewBlastProfile(part.Version, "BlastProfile3", "Fine glass", 7.25m), ApiJson.Options));
        Assert.Equal(("BlastProfile3", "Fine glass", 7.25m), (made.Blast!.BlastProfileId, made.Blast.Description, made.Blast.BlastCost));
        Assert.Equal("Brake Profile 2", made.Brake!.BrakeProfileId);

        var edited = await Ok(Http.PatchAsJsonAsync($"/api/v1/products/{part.Id}/blast-profile", new BlastProfileEdit(made.Blast.Version, "Finer glass", 8m), ApiJson.Options));
        Assert.Equal(("Finer glass", "Brake Profile 2"), (edited.Blast!.Description, edited.Brake!.BrakeProfileId));
        var selected = await Ok(Http.PutAsJsonAsync($"/api/v1/products/{part.Id}/blast-profile", new ProfileLink(edited.Version, "BlastProfile2"), ApiJson.Options));
        Assert.Equal(("BlastProfile2", "Brake Profile 2"), (selected.Blast!.BlastProfileId, selected.Brake!.BrakeProfileId));
        Assert.Equal(("BlastProfile2", "Brake Profile 2"), _server.Scoped(db => db.Products.Where(p => p.ProductId == Brent).Select(p => ValueTuple.Create(p.BlastProfileId, p.BrakeProfileId)).Single()));
    }

    /// <summary>BR-PROD-06: a unique blast profile id and a number for the blast cost.</summary>
    [Fact]
    public async Task A_blast_profile_needs_a_unique_id_and_a_number_for_the_cost()
    {
        var part = await Part(Plain);
        await Refused(NewBlast(part, new NewBlastProfile(part.Version, "BlastProfile9", "x", null)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "blast_cost");
        await Refused(NewBlast(part, new NewBlastProfile(part.Version, "", "x", 1m)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "blast_profile_id");
        await Refused(NewBlast(part, new NewBlastProfile(part.Version, "blastprofile1", "x", 1m)), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        await Refused(Http.PatchAsJsonAsync($"/api/v1/products/{part.Id}/blast-profile", new BlastProfileEdit(1, "x", 1m), ApiJson.Options),
            HttpStatusCode.NotFound, ErrorCodes.NotFound); // 10002 has no blast profile to edit
        var made = await Ok(NewBlast(part, new NewBlastProfile(part.Version, "BlastProfile9", "x", 0m)));
        Assert.Equal("BlastProfile9", made.Blast!.BlastProfileId);
        Assert.Null(made.Brake);
        await Refused(Http.PatchAsJsonAsync($"/api/v1/products/{part.Id}/blast-profile", new BlastProfileEdit(made.Blast.Version, "x", null), ApiJson.Options),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "blast_cost");
    }

    /// <summary>BR-PROD-03, BR-PROD-06: a new brake profile has a unique id, and it is set on this part in the same command.</summary>
    [Fact]
    public async Task A_new_brake_profile_needs_a_unique_id_and_is_set_on_the_part()
    {
        var part = await Part(Plain);
        await Refused(NewBrake(part, new NewBrakeProfile(part.Version, " ", "x", null)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "brake_profile_id");
        var problem = await Refused(NewBrake(part, new NewBrakeProfile(part.Version, "brake profile 1", "x", null)), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        Assert.Equal("Brake profile brake profile 1 already exists. Type a different ID, or select it in the list.", problem.Detail);
        await Refused(NewBrake(part, new NewBrakeProfile(part.Version, "Brake Profile 8", "x", -5m)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "brake_cost");
        await Refused(NewBrake(part, new NewBrakeProfile(part.Version + 1, "Brake Profile 8", "x", null)), HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        Assert.Equal(7, _server.Scoped(db => db.BrakeProfiles.Count())); // nothing was made by a refused command

        var made = await Ok(NewBrake(part, new NewBrakeProfile(part.Version, " Brake Profile 8 ", "Eighth", 12m)));
        Assert.Equal(("Brake Profile 8", "Eighth", 12m, part.Version + 1), (made.Brake!.BrakeProfileId, made.Brake.Description, made.Brake.BrakeCost, made.Version));
        Assert.Empty(made.Brake.Steps);
        Assert.Equal([Plain], made.Brake.UsedBy);
    }

    /// <summary>
    /// T-07-32 (brake part), BR-PROD-04: a new step image gets the brake profile of the part from the path, and a
    /// different profile for the part moves no step. BR-PROD-06: step and description are needed.
    /// </summary>
    [Fact]
    public async Task T_07_32_a_new_step_image_gets_the_profile_of_the_part_and_existing_steps_stay()
    {
        var file = await UploadPng();
        var part = await Part(Brent);
        var before = Steps();
        await Refused(AddStep(part, new NewBrakeStep(null, "Bend", file)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "step");
        await Refused(AddStep(part, new NewBrakeStep(2, " ", file)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "description");
        await Refused(AddStep(part, new NewBrakeStep(2, "Bend", 99999)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "file_id");

        var added = await Ok(AddStep(part, new NewBrakeStep(2, "Bend the lip", file)));
        Assert.Equal([(1, "Description for Profile 2 Step 1"), (2, "Bend the lip")], added.Brake!.Steps.Select(s => (s.Step ?? 0, s.Description)));
        var step = added.Brake.Steps[1];
        Assert.Equal("Brake Profile 2", _server.Scoped(db => db.BrakeContainers.Single(s => s.Id == step.Id).BrakeProfileId ?? ""));

        // BRENT takes Brake Profile 1: no step moves, and the steps of BRENT are now those of profile 1.
        var other = await Ok(Http.PutAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile", new ProfileLink(added.Version, "Brake Profile 1"), ApiJson.Options));
        Assert.Equal(["Description for Profile 1 Step 1", "Description for Profile 1 Step 2"], other.Brake!.Steps.Select(s => s.Description));
        Assert.Equal([.. before, (step.Id, "Brake Profile 2")], Steps());
        Assert.Equal(2, (await Part("BRENT2")).Brake!.Steps.Count); // BRENT2 has profile 2 and sees the new step

        // A step of profile 2 is not a step of BRENT any more: it cannot be changed or removed through BRENT.
        await Refused(Http.PatchAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile/steps/{step.Id}", new BrakeStepEdit(step.Version, 3, "x", null), ApiJson.Options),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await Refused(Http.DeleteAsync($"/api/v1/products/{part.Id}/brake-profile/steps/{step.Id}?version={step.Version}"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal([.. before, (step.Id, "Brake Profile 2")], Steps());

        // Edit and remove of a step of the profile of the part.
        var first = other.Brake.Steps[0];
        var edited = await Ok(Http.PatchAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile/steps/{first.Id}", new BrakeStepEdit(first.Version, 5, "Last bend", first.FileId), ApiJson.Options));
        Assert.Equal((5, "Last bend"), (edited.Brake!.Steps[^1].Step ?? 0, edited.Brake.Steps[^1].Description)); // step ascending
        Assert.Equal("Brake Profile 1", _server.Scoped(db => db.BrakeContainers.Single(s => s.Id == first.Id).BrakeProfileId ?? ""));
        var removed = await Ok(Http.DeleteAsync($"/api/v1/products/{part.Id}/brake-profile/steps/{first.Id}?version={first.Version + 1}"));
        Assert.Single(removed.Brake!.Steps);

        List<(long, string?)> Steps() => _server.Scoped(db => db.BrakeContainers.OrderBy(s => s.Id).Select(s => ValueTuple.Create(s.Id, s.BrakeProfileId)).ToList());
    }

    /// <summary>Brake Profile 2 belongs to BRENT and BRENT2: an edit through BRENT shows on BRENT2.</summary>
    [Fact]
    public async Task An_edit_of_a_brake_profile_shows_on_each_part_that_has_it_and_an_old_version_is_refused()
    {
        var part = await Part(Brent);
        var brake = part.Brake!;
        var edited = await Ok(Http.PatchAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile", new BrakeProfileEdit(brake.Version, "Two bends", 22m), ApiJson.Options));
        Assert.Equal(("Brake Profile 2", "Two bends", 22m), (edited.Brake!.BrakeProfileId, edited.Brake.Description, edited.Brake.BrakeCost));
        Assert.Equal("Two bends", (await Part("BRENT2")).Brake!.Description);

        var problem = await Refused(Http.PatchAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile", new BrakeProfileEdit(brake.Version, "Old", 1m), ApiJson.Options),
            HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        Assert.Equal("Two bends", problem.Current!.Value.Deserialize<ProductDetail>(ApiJson.Options)!.Brake!.Description);
        await Refused(Http.PatchAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile", new BrakeProfileEdit(null, "Old", 1m), ApiJson.Options),
            HttpStatusCode.BadRequest, ErrorCodes.BadRequest);
        await Refused(Http.PutAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile", new ProfileLink(edited.Version, "Brake Profile 99"), ApiJson.Options),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "brake_profile_id");
        var none = await Ok(Http.PutAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile", new ProfileLink(edited.Version, null), ApiJson.Options));
        Assert.Null(none.Brake);
        Assert.Equal("BlastProfile1", none.Blast!.BlastProfileId);
    }

    /// <summary>T-05-05 (product part): the second update with the same version is refused, with the current data.</summary>
    [Fact]
    public async Task T_05_05_the_second_update_with_the_same_version_is_refused_with_the_current_data()
    {
        var part = await Part(Brent);
        var first = await Ok(Patch(part, new ProductEdit(part.Version, "First save", 10m, 20m, ["Brake"])));
        Assert.Equal(("First save", 10m, 20m, part.Version + 1), (first.Description, first.UnitCost, first.UnitPrice, first.Version));

        var problem = await Refused(Patch(part, new ProductEdit(part.Version, "Second save", 1m, 2m, ["Tap"])), HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        Assert.Equal("A different client changed part BRENT. The screen now shows the new data; look at it and try again.", problem.Detail);
        var current = problem.Current!.Value.Deserialize<ProductDetail>(ApiJson.Options)!;
        Assert.Equal(("First save", first.Version), (current.Description, current.Version));
        Assert.Equal(["Brake"], current.Processes);
        await Refused(Patch(part, new ProductEdit(null, "No version", null, null, null)), HttpStatusCode.BadRequest, ErrorCodes.BadRequest);
        await Refused(Http.PutAsJsonAsync($"/api/v1/products/{part.Id}/image", new ProductImageEdit(part.Version, null), ApiJson.Options),
            HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        Assert.Equal(("First save", first.Version), ((await Part(Brent)).Description, (await Part(Brent)).Version));
    }

    /// <summary>Gate: a change of the routing does not change the tasks of released jobs; they copied the routing at release.</summary>
    [Fact]
    public async Task A_change_of_the_routing_does_not_change_the_tasks_of_released_jobs()
    {
        var tasks = Tasks();
        Assert.Contains(tasks, t => t.Item1 == 1018 && t.Item2 == "Weld"); // job 1018 is released (In Queue) with BRENT

        var part = await Part(Brent);
        var saved = await Ok(Patch(part, new ProductEdit(part.Version, part.Description, part.UnitCost, part.UnitPrice, ["Tap"])));
        Assert.Equal(["Tap"], saved.Processes);
        Assert.Equal(["Tap"], _server.Scoped(db => db.ProductProcesses.Where(p => p.ProductId == Brent).Select(p => p.ProcessId).ToList()));
        Assert.Equal(tasks, Tasks());

        List<(int, string, string, int)> Tasks() => _server.Scoped(db => db.SubJobTasks.Where(t => t.ProductId == Brent)
            .OrderBy(t => t.JobId).ThenBy(t => t.ProcessId)
            .Select(t => ValueTuple.Create(t.JobId, t.ProcessId, t.TaskStatusId, t.RowVersion)).ToList());
    }

    [Fact]
    public async Task The_image_of_a_part_is_an_uploaded_file()
    {
        var part = await Part(Plain);
        await Refused(Http.PutAsJsonAsync($"/api/v1/products/{part.Id}/image", new ProductImageEdit(part.Version, 99999), ApiJson.Options),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "file_id");
        var file = await UploadPng();
        var saved = await Ok(Http.PutAsJsonAsync($"/api/v1/products/{part.Id}/image", new ProductImageEdit(part.Version, file), ApiJson.Options));
        Assert.Equal((file, part.Version + 1), (saved.ImageFileId, saved.Version));
    }

    [Fact]
    public async Task Each_saved_command_sends_the_product_cut_sheet_and_job_scopes_and_a_refusal_sends_none()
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

        var part = await Part(Brent);
        await Refused(Patch(part, new ProductEdit(part.Version + 5, "x", null, null, null)), HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        await Task.Delay(300);
        Assert.Empty(events);

        await Ok(Patch(part, new ProductEdit(part.Version, "Changed", null, null, part.Processes)));
        for (var i = 0; i < 100 && events.Count < 3; i++) await Task.Delay(50);
        await Task.Delay(200);
        Assert.Equal([CutSheetApi.Scope, ChangeScopes.Jobs, ProductApi.Scope], events.Select(e => e.Scope).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Each_refusal_of_part_entry_has_a_code_and_a_text_for_the_user()
    {
        var part = await Part(Brent);
        var plain = await Part(Plain);
        var refusals = new List<ApiProblem<JsonElement?>>
        {
            await Refused(Http.GetAsync("/api/v1/products/99999"), HttpStatusCode.NotFound, ErrorCodes.NotFound),
            await Refused(Patch(new ProductDetail(99999, 1, "X", null, null, null, null, [], [], null, null, null, [], [], [], []), new ProductEdit(1, "x", null, null, null)),
                HttpStatusCode.NotFound, ErrorCodes.NotFound),
            await Refused(Http.DeleteAsync($"/api/v1/products/{part.Id}"), HttpStatusCode.MethodNotAllowed, ErrorCodes.BadRequest), // no delete of a part (#19)
            await Refused(Http.DeleteAsync($"/api/v1/products/{part.Id}/brake-profile/steps/99999?version=1"), HttpStatusCode.NotFound, ErrorCodes.NotFound),
            await Refused(AddStep(plain, new NewBrakeStep(1, "x", null)), HttpStatusCode.NotFound, ErrorCodes.NotFound), // 10002 has no brake profile
            await Refused(Patch(part, new ProductEdit(part.Version, "x", null, null, ["Laser"])), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "processes"),
            await Refused(Create(new NewProduct("BRENT", null, null, null, null)), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey),
        };
        foreach (var problem in refusals)
        {
            Assert.False(string.IsNullOrWhiteSpace(problem.Title));
            Assert.EndsWith(".", problem.Detail);
            foreach (var word in new[] { "SQLite", "constraint", "Exception", "UNIQUE", "product_process", "brake_containers" })
                Assert.DoesNotContain(word, problem.Detail);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------

    private async Task<List<ProductRow>> List(string query) =>
        (await Http.GetFromJsonAsync<List<ProductRow>>($"/api/v1/products{query}", ApiJson.Options))!;

    private async Task<ProductDetail> Part(string productId)
    {
        var id = (await List("")).Single(p => p.ProductId == productId).Id;
        return (await Http.GetFromJsonAsync<ProductDetail>($"/api/v1/products/{id}", ApiJson.Options))!;
    }

    private Task<HttpResponseMessage> Create(NewProduct body) => Http.PostAsJsonAsync("/api/v1/products", body, ApiJson.Options);

    private Task<HttpResponseMessage> Patch(ProductDetail part, ProductEdit body) => Http.PatchAsJsonAsync($"/api/v1/products/{part.Id}", body, ApiJson.Options);

    private Task<HttpResponseMessage> NewBrake(ProductDetail part, NewBrakeProfile body) =>
        Http.PostAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile", body, ApiJson.Options);

    private Task<HttpResponseMessage> NewBlast(ProductDetail part, NewBlastProfile body) =>
        Http.PostAsJsonAsync($"/api/v1/products/{part.Id}/blast-profile", body, ApiJson.Options);

    private Task<HttpResponseMessage> AddStep(ProductDetail part, NewBrakeStep body) =>
        Http.PostAsJsonAsync($"/api/v1/products/{part.Id}/brake-profile/steps", body, ApiJson.Options);

    private async Task<long> UploadPng()
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(TestImages.Png());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, UploadLimits.FormField, "step.png");
        using var response = await Http.PostAsync("/api/v1/files", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StoredFileInfo>(ApiJson.Options))!.FileId;
    }

    private Task<string?> FileName(long? id) => Task.FromResult(id is { } file
        ? _server.Scoped(db => db.StoredFiles.Where(f => f.Id == file).Select(f => f.Filename).Single())
        : null);

    private static async Task<ProductDetail> Ok(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<ProductDetail>(body, ApiJson.Options)!;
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
