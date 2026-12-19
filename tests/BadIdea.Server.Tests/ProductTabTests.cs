using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BadIdea.Contracts;
using BadIdea.Server.Api;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using BadIdea.Server.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>
/// The Weld, Tap and Finishing tabs of Part Entry on the server (OP-PROD-04): BR-PROD-04 to BR-PROD-06, the order of
/// the links, the version check and the change events. Each test has its own server and database, loaded from the export.
/// </summary>
public sealed class ProductTabTests : IDisposable
{
    // From the export: BRENT2 has the weld profiles BrentWeldProfile1 to 4 (sequence 1 to 4), the tap tooling TapProfile2
    // (sequence 1) and TapProfile3 (sequence 3), and finishing notes with one image. BRENT has BrentWeldProfile2 (1) and
    // BrentWeldProfile1 (2), no tap tooling and two finishing images. 10002 has nothing.
    private const string Brent = "BRENT";
    private const string Brent2 = "BRENT2";
    private const string Plain = "10002";

    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    private HttpClient Http => _server.Http;

    [Fact]
    public async Task BRENT2_has_four_weld_profiles_in_order_with_their_specs_and_images_two_tap_tooling_and_finishing_notes_with_an_image()
    {
        var part = await Part(Brent2);
        Assert.Equal(["BrentWeldProfile1", "BrentWeldProfile2", "BrentWeldProfile3", "BrentWeldProfile4"], part.Welds.Select(w => w.WeldProfileId));
        Assert.Equal([1, 2, 3, 4], part.Welds.Select(w => w.Sequence));
        var first = part.Welds[0];
        Assert.Equal("First Test Weld Profile", first.Description);
        Assert.Equal([("Welder1", 1509m, "Wire1", "Gas1"), ("Welder2", 100m, "Wire3", "Gas3"), ("Welder1", 150m, "Wire4", "Gas4"), ("Welder2", 90m, "Wire9", "Gas9")],
            first.Specs.Select(s => (s.WelderId!, s.Amperage!.Value, s.Wire!, s.Gas!)));
        Assert.Equal(["60JH63_AS01.jpeg", "Untitled (7).png"], new[] { await FileName(first.Images[0].FileId) ?? "", await FileName(first.Images[1].FileId) ?? "" });
        Assert.Equal([Brent, Brent2], first.UsedBy); // a change of its specs shows on both parts
        Assert.Equal([("Welder2", 135m), ("Welder2", 900m)], part.Welds[1].Specs.Select(s => (s.WelderId!, s.Amperage!.Value)));
        Assert.All(part.Welds, w => Assert.Equal(ProductRules.WeldLinkActions, w.AllowedActions));

        Assert.Equal([("TapProfile2", 1), ("TapProfile3", 3)], part.Taps.Select(t => (t.TapToolingId, t.Sequence!.Value)));
        Assert.Equal(("Description for Tap Profile 2", "Notes for Tap Profile 2"), (part.Taps[0].Description, part.Taps[0].Notes));
        Assert.Equal(2, part.Taps[0].Images.Count);
        Assert.Single(part.Taps[1].Images);

        Assert.Equal("Finishing notes for part BRENT2", part.FinishingNotes);
        Assert.Single(part.FinishingImages);
        Assert.Contains(ProductActions.LinkWeldProfile, part.AllowedActions);
        Assert.Contains(ProductActions.LinkTapTooling, part.AllowedActions);
        Assert.Contains(ProductActions.AddFinishingImage, part.AllowedActions);

        var brent = await Part(Brent);
        Assert.Equal([("BrentWeldProfile2", 1), ("BrentWeldProfile1", 2)], brent.Welds.Select(w => (w.WeldProfileId, w.Sequence!.Value)));
        Assert.Empty(brent.Taps);
        Assert.Equal(2, brent.FinishingImages.Count);
        var plain = await Part(Plain);
        Assert.Equal((0, 0, 0, null), (plain.Welds.Count, plain.Taps.Count, plain.FinishingImages.Count, plain.FinishingNotes));

        var choices = (await Http.GetFromJsonAsync<ProductChoices>("/api/v1/products/choices", ApiJson.Options))!;
        Assert.Equal(["BrentWeldProfile1", "BrentWeldProfile2", "BrentWeldProfile3", "BrentWeldProfile4"], choices.WeldProfiles.Select(w => w.Id));
        Assert.Equal(["TapProfile1", "TapProfile2", "TapProfile3"], choices.TapTooling.Select(t => t.Id));
        Assert.Equal(["Welder1", "Welder2"], choices.Welders);
    }

    /// <summary>BR-PROD-06: a link needs an existing profile or tooling and a sequence. A profile is on a part once.</summary>
    [Fact]
    public async Task A_link_needs_an_existing_profile_and_a_sequence_is_on_a_part_once_and_the_sequence_sets_the_order()
    {
        var part = await Part(Brent);
        await Refused(LinkWeld(part, new NewWeldLink(null, 3)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "weld_profile_id");
        await Refused(LinkWeld(part, new NewWeldLink("NoSuchProfile", 3)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "weld_profile_id");
        await Refused(LinkWeld(part, new NewWeldLink("BrentWeldProfile3", null)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "sequence");
        await Refused(LinkWeld(part, new NewWeldLink("BrentWeldProfile3", 0)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "sequence");
        var duplicate = await Refused(LinkWeld(part, new NewWeldLink("BrentWeldProfile1", 5)), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        Assert.Equal("Weld profile BrentWeldProfile1 is already on part BRENT.", duplicate.Detail);

        part = await Ok(LinkWeld(part, new NewWeldLink("BrentWeldProfile3", 3)));
        Assert.Equal(["BrentWeldProfile2", "BrentWeldProfile1", "BrentWeldProfile3"], part.Welds.Select(w => w.WeldProfileId));
        var third = part.Welds[2];
        part = await Ok(Http.PatchAsJsonAsync($"{Url(part)}/weld-profiles/{third.Id}", new LinkEdit(third.Version, 1), ApiJson.Options));
        Assert.Equal([("BrentWeldProfile2", 1), ("BrentWeldProfile3", 1), ("BrentWeldProfile1", 2)], part.Welds.Select(w => (w.WeldProfileId, w.Sequence!.Value)));

        await Refused(LinkTap(part, new NewTapLink("TapProfile9", 1)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "tap_tooling_id");
        await Refused(LinkTap(part, new NewTapLink("TapProfile1", -2)), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "sequence");
        part = await Ok(LinkTap(part, new NewTapLink("TapProfile3", 2)));
        part = await Ok(LinkTap(part, new NewTapLink("TapProfile1", 1)));
        Assert.Equal(["TapProfile1", "TapProfile3"], part.Taps.Select(t => t.TapToolingId));
        await Refused(LinkTap(part, new NewTapLink("TapProfile1", 4)), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        var tap = part.Taps[0];
        part = await Ok(Http.PatchAsJsonAsync($"{Url(part)}/tap-tooling/{tap.Id}", new LinkEdit(tap.Version, 9), ApiJson.Options));
        Assert.Equal(["TapProfile3", "TapProfile1"], part.Taps.Select(t => t.TapToolingId));
        Assert.Equal([Brent, Brent2], part.Taps[0].UsedBy);
    }

    /// <summary>T-07-32 (weld part): a new spec and a new image get the profile of the link; the rows that exist stay.</summary>
    [Fact]
    public async Task T_07_32_a_new_spec_and_image_get_the_weld_profile_of_the_link_and_no_row_moves()
    {
        var part = await Part(Brent2);
        var second = part.Welds[1]; // BrentWeldProfile2, also on BRENT
        var before = _server.Scoped(db => db.WeldProfileSpecs.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.WeldProfileId }).ToList());

        part = await Ok(Http.PostAsJsonAsync($"{Url(part)}/weld-profiles/{second.Id}/specs", new NewWeldSpec("Welder1", 140.5m, "ER70S-6", "C25"), ApiJson.Options));
        var file = await UploadPng();
        part = await Ok(Http.PostAsJsonAsync($"{Url(part)}/weld-profiles/{second.Id}/images", new NewImage(file), ApiJson.Options));

        second = part.Welds.Single(w => w.Id == second.Id);
        Assert.Equal(("Welder1", 140.5m, "ER70S-6", "C25"), (second.Specs[^1].WelderId, second.Specs[^1].Amperage, second.Specs[^1].Wire, second.Specs[^1].Gas));
        Assert.Equal(file, second.Images[^1].FileId);
        var (newSpec, newImage) = (second.Specs[^1].Id, second.Images[^1].Id);
        Assert.Equal("BrentWeldProfile2", _server.Scoped(db => db.WeldProfileSpecs.Single(s => s.Id == newSpec).WeldProfileId ?? ""));
        Assert.Equal("BrentWeldProfile2", _server.Scoped(db => db.WeldContainers.Single(c => c.Id == newImage).WeldProfileId ?? ""));
        var after = _server.Scoped(db => db.WeldProfileSpecs.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.WeldProfileId }).ToList());
        Assert.Equal(before, after.Take(before.Count)); // the specs that existed keep their profile

        // The profile is shared: BRENT shows the new spec and image too.
        var brent = await Part(Brent);
        Assert.Equal(3, brent.Welds.Single(w => w.WeldProfileId == "BrentWeldProfile2").Specs.Count);

        // A spec of a different profile is not found through this link, so a stale screen cannot move it.
        var other = part.Welds[0].Specs[0];
        await Refused(Http.PatchAsJsonAsync($"{Url(part)}/weld-profiles/{second.Id}/specs/{other.Id}",
            new WeldSpecEdit(other.Version, "Welder2", 1m, "x", "y"), ApiJson.Options), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal("BrentWeldProfile1", _server.Scoped(db => db.WeldProfileSpecs.Single(s => s.Id == other.Id).WeldProfileId ?? ""));

        // Edit and remove keep the profile of the row.
        var spec = second.Specs[0];
        part = await Ok(Http.PatchAsJsonAsync($"{Url(part)}/weld-profiles/{second.Id}/specs/{spec.Id}", new WeldSpecEdit(spec.Version, "Welder1", 120m, "Wire7", null), ApiJson.Options));
        var edited = part.Welds[1].Specs[0];
        Assert.Equal(("Welder1", 120m, "Wire7", (string?)null), (edited.WelderId, edited.Amperage, edited.Wire, edited.Gas));
        part = await Ok(Http.DeleteAsync($"{Url(part)}/weld-profiles/{second.Id}/specs/{edited.Id}?version={edited.Version}"));
        Assert.DoesNotContain(part.Welds[1].Specs, s => s.Id == edited.Id);
    }

    /// <summary>T-07-32 (tap part), BR-PROD-05 and D-12: removing a link never deletes the shared tooling or the profile.</summary>
    [Fact]
    public async Task T_07_32_removing_a_link_keeps_the_shared_tooling_and_weld_profile_with_their_images()
    {
        var brent = await Ok(LinkTap(await Part(Brent), new NewTapLink("TapProfile2", 1)));
        var part = await Part(Brent2);
        var tap = part.Taps[0]; // TapProfile2, now on BRENT too
        part = await Ok(Http.DeleteAsync($"{Url(part)}/tap-tooling/{tap.Id}?version={tap.Version}"));
        Assert.Equal(["TapProfile3"], part.Taps.Select(t => t.TapToolingId));
        Assert.True(_server.Scoped(db => db.TapToolingDetails.Any(t => t.TapToolingId == "TapProfile2")));
        Assert.Equal(2, _server.Scoped(db => db.TapToolingContainers.Count(c => c.TapToolingId == "TapProfile2")));
        brent = await Part(Brent);
        Assert.Equal(("TapProfile2", "Notes for Tap Profile 2", 2), (brent.Taps[0].TapToolingId, brent.Taps[0].Notes, brent.Taps[0].Images.Count));

        // A new image of a tooling gets the tooling of the link.
        var file = await UploadPng();
        brent = await Ok(Http.PostAsJsonAsync($"{Url(brent)}/tap-tooling/{brent.Taps[0].Id}/images", new NewImage(file), ApiJson.Options));
        Assert.Equal("TapProfile2", _server.Scoped(db => db.TapToolingContainers.Single(c => c.ImageFileId == file).TapToolingId ?? ""));
        var image = brent.Taps[0].Images[^1];
        brent = await Ok(Http.DeleteAsync($"{Url(brent)}/tap-tooling/{brent.Taps[0].Id}/images/{image.Id}?version={image.Version}"));
        Assert.Equal(2, brent.Taps[0].Images.Count);

        var weld = part.Welds[0]; // BrentWeldProfile1, also on BRENT
        part = await Ok(Http.DeleteAsync($"{Url(part)}/weld-profiles/{weld.Id}?version={weld.Version}"));
        Assert.Equal(3, part.Welds.Count);
        Assert.Equal(4, _server.Scoped(db => db.WeldProfileSpecs.Count(s => s.WeldProfileId == "BrentWeldProfile1")));
        Assert.Equal(4, (await Part(Brent)).Welds.Single(w => w.WeldProfileId == "BrentWeldProfile1").Specs.Count);
    }

    [Fact]
    public async Task A_spec_needs_a_welder_of_the_list_and_an_amperage_of_zero_or_more_and_an_image_needs_an_uploaded_file()
    {
        var part = await Part(Brent2);
        var link = part.Welds[0];
        var specs = $"{Url(part)}/weld-profiles/{link.Id}/specs";
        await Refused(Http.PostAsJsonAsync(specs, new NewWeldSpec(null, 100m, "w", "g"), ApiJson.Options), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "welder_id");
        await Refused(Http.PostAsJsonAsync(specs, new NewWeldSpec("Welder9", 100m, "w", "g"), ApiJson.Options), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "welder_id");
        await Refused(Http.PostAsJsonAsync(specs, new NewWeldSpec("Welder1", -1m, "w", "g"), ApiJson.Options), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "amperage");
        part = await Ok(Http.PostAsJsonAsync(specs, new NewWeldSpec("Welder2", null, null, null), ApiJson.Options));
        Assert.Equal(5, part.Welds[0].Specs.Count);

        await Refused(Http.PostAsJsonAsync($"{Url(part)}/weld-profiles/{link.Id}/images", new NewImage(null), ApiJson.Options),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "file_id");
        await Refused(Http.PostAsJsonAsync($"{Url(part)}/finishing-images", new NewImage(99999), ApiJson.Options),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed, "file_id");
        await Refused(Http.PostAsJsonAsync($"{Url(part)}/weld-profiles/99999/specs", new NewWeldSpec("Welder1", 1m, null, null), ApiJson.Options),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    /// <summary>The notes are saved with the part (its version); the images are rows of their own.</summary>
    [Fact]
    public async Task The_finishing_notes_are_saved_with_the_part_and_the_finishing_images_are_added_and_removed()
    {
        var part = await Part(Brent2);
        part = await Ok(Http.PatchAsJsonAsync(Url(part), new ProductEdit(part.Version, part.Description, part.UnitCost, part.UnitPrice, part.Processes, "  Powder coat, black  "), ApiJson.Options));
        Assert.Equal("Powder coat, black", part.FinishingNotes);
        part = await Ok(Http.PatchAsJsonAsync(Url(part), new ProductEdit(part.Version, "No notes sent", part.UnitCost, part.UnitPrice, part.Processes), ApiJson.Options));
        Assert.Equal("Powder coat, black", part.FinishingNotes); // null keeps the notes
        part = await Ok(Http.PatchAsJsonAsync(Url(part), new ProductEdit(part.Version, part.Description, part.UnitCost, part.UnitPrice, part.Processes, ""), ApiJson.Options));
        Assert.Null(part.FinishingNotes);

        var file = await UploadPng();
        part = await Ok(Http.PostAsJsonAsync($"{Url(part)}/finishing-images", new NewImage(file), ApiJson.Options));
        Assert.Equal(2, part.FinishingImages.Count);
        Assert.Equal(Brent2, _server.Scoped(db => db.FinishingContainers.Single(c => c.ContainerFileId == file).ProductId ?? ""));
        var image = part.FinishingImages[0];
        part = await Ok(Http.DeleteAsync($"{Url(part)}/finishing-images/{image.Id}?version={image.Version}"));
        Assert.Equal(file, Assert.Single(part.FinishingImages).FileId);
        Assert.True(_server.Scoped(db => db.StoredFiles.Any(f => f.Id == image.FileId))); // the file stays (D-10)

        // An image of another part is not found through this part.
        var brentImage = (await Part(Brent)).FinishingImages[0];
        await Refused(Http.DeleteAsync($"{Url(part)}/finishing-images/{brentImage.Id}?version={brentImage.Version}"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    /// <summary>Each edit and removal sends the version of its row: an old one gives 409 with the part as it is now.</summary>
    [Fact]
    public async Task Each_edit_and_removal_sends_the_version_of_its_row_and_an_old_version_gives_the_current_part()
    {
        var part = await Part(Brent2);
        // Each request changes a row of its own, so that each one still has version 1 at the end.
        var (link, other) = (part.Welds[0], part.Welds[1]);
        var (spec, otherSpec) = (link.Specs[0], link.Specs[1]);
        var (tap, otherTap) = (part.Taps[0], part.Taps[1]);
        var finishing = part.FinishingImages[0];
        var requests = new Func<int?, Task<HttpResponseMessage>>[]
        {
            v => Http.PatchAsJsonAsync($"{Url(part)}/weld-profiles/{link.Id}", new LinkEdit(v, 7), ApiJson.Options),
            v => Http.PatchAsJsonAsync($"{Url(part)}/weld-profiles/{link.Id}/specs/{spec.Id}", new WeldSpecEdit(v, "Welder1", 1m, null, null), ApiJson.Options),
            v => Http.DeleteAsync($"{Url(part)}/weld-profiles/{link.Id}/specs/{otherSpec.Id}{Query(v)}"),
            v => Http.DeleteAsync($"{Url(part)}/weld-profiles/{link.Id}/images/{link.Images[0].Id}{Query(v)}"),
            v => Http.PatchAsJsonAsync($"{Url(part)}/tap-tooling/{tap.Id}", new LinkEdit(v, 7), ApiJson.Options),
            v => Http.DeleteAsync($"{Url(part)}/tap-tooling/{tap.Id}/images/{tap.Images[0].Id}{Query(v)}"),
            v => Http.DeleteAsync($"{Url(part)}/tap-tooling/{otherTap.Id}{Query(v)}"),
            v => Http.DeleteAsync($"{Url(part)}/finishing-images/{finishing.Id}{Query(v)}"),
            v => Http.DeleteAsync($"{Url(part)}/weld-profiles/{other.Id}{Query(v)}"),
        };
        foreach (var request in requests)
        {
            await Refused(request(null), HttpStatusCode.BadRequest, ErrorCodes.BadRequest);
            var stale = await Refused(request(5), HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
            var current = stale.Current!.Value.Deserialize<ProductDetail>(ApiJson.Options)!;
            Assert.Equal((Brent2, 4, 2), (current.ProductId, current.Welds.Count, current.Taps.Count));
        }
        foreach (var request in requests) await Ok(request(1)); // each row is still at version 1
        part = await Part(Brent2);
        Assert.Equal((3, 1, 0), (part.Welds.Count, part.Taps.Count, part.FinishingImages.Count));

        static string Query(int? version) => version is null ? "" : $"?version={version}";
    }

    [Fact]
    public async Task A_saved_tab_command_sends_the_product_scope_and_a_refusal_sends_none()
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
        await Refused(LinkWeld(part, new NewWeldLink("BrentWeldProfile1", 3)), HttpStatusCode.Conflict, ErrorCodes.DuplicateKey);
        await Task.Delay(300);
        Assert.Empty(events);

        await Ok(LinkWeld(part, new NewWeldLink("BrentWeldProfile4", 3)));
        for (var i = 0; i < 100 && !events.Any(e => e.Scope == ProductApi.Scope); i++) await Task.Delay(50);
        Assert.Contains(events, e => e.Scope == ProductApi.Scope);
    }

    // ---------------------------------------------------------------------------------------------------------------

    private static string Url(ProductDetail part) => $"/api/v1/products/{part.Id}";

    private Task<HttpResponseMessage> LinkWeld(ProductDetail part, NewWeldLink body) => Http.PostAsJsonAsync($"{Url(part)}/weld-profiles", body, ApiJson.Options);

    private Task<HttpResponseMessage> LinkTap(ProductDetail part, NewTapLink body) => Http.PostAsJsonAsync($"{Url(part)}/tap-tooling", body, ApiJson.Options);

    private async Task<ProductDetail> Part(string productId)
    {
        var id = (await Http.GetFromJsonAsync<List<ProductRow>>("/api/v1/products", ApiJson.Options))!.Single(p => p.ProductId == productId).Id;
        return (await Http.GetFromJsonAsync<ProductDetail>($"/api/v1/products/{id}", ApiJson.Options))!;
    }

    private async Task<long> UploadPng()
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(TestImages.Png());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, UploadLimits.FormField, "weld.png");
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
        var problem = JsonSerializer.Deserialize<ApiProblem<JsonElement?>>(body, ApiJson.Options)!;
        Assert.Equal(code, problem.Code);
        if (field is not null) Assert.Equal(field, Assert.Single(problem.Errors!).Field);
        Assert.EndsWith(".", problem.Detail);
        return problem;
    }
}
