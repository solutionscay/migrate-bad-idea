using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Products;

/// <summary>
/// OP-PROD-04: the Weld, Tap and Finishing tabs of Part Entry. The tabs link existing weld profiles and tap tooling to the
/// part; UI-12 makes new ones (#19). Each row is reached through the part: a link of this part, and a spec or an image
/// of the profile or tooling of that link. A new row takes its parent from the path (BR-PROD-04). Each edit and removal
/// sends the version of its own row.
/// </summary>
public partial class ProductCommands
{
    // Weld profiles ----------------------------------------------------------------------------------------------------

    /// <summary>Links an existing weld profile to the part (BR-PROD-06: a sequence). A profile is on a part once.</summary>
    public Task LinkWeldProfileAsync(long id, NewWeldLink body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var profileId = ProductRules.Clean(body.WeldProfileId) ?? throw ProductRules.Invalid("weld_profile_id", "required", "Select a weld profile.");
        if (!await db.WeldProfiles.AnyAsync(w => w.WeldProfileId == profileId && w.Active))
            throw ProductRules.Invalid("weld_profile_id", "unknown", $"Weld profile {profileId} does not exist.");
        var sequence = ProductRules.Sequence(body.Sequence);
        if (await db.WeldProfilesForProducts.AnyAsync(l => l.ProductId == product.ProductId && l.WeldProfileId == profileId))
            throw Refusals.Conflict(ErrorCodes.DuplicateKey, $"Weld profile {profileId} is already on part {product.ProductId}.");
        db.Add(new WeldProfileForProduct { ProductId = product.ProductId, WeldProfileId = profileId, Sequence = sequence });
        await db.SaveChangesAsync();
        Changed(changes);
    });

    public Task EditWeldLinkAsync(long id, long linkId, LinkEdit body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await WeldLinkAsync(product, linkId);
        Refusals.CheckVersion(body.Version, link.RowVersion, $"weld profile {link.WeldProfileId} of part {product.ProductId}");
        link.Sequence = ProductRules.Sequence(body.Sequence);
        db.Entry(link).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>Removes the link only: the weld profile, its specs and its images stay, for the other parts (D-12).</summary>
    public Task UnlinkWeldProfileAsync(long id, long linkId, int? version) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await WeldLinkAsync(product, linkId);
        Refusals.CheckVersion(version, link.RowVersion, $"weld profile {link.WeldProfileId} of part {product.ProductId}");
        db.Remove(link);
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>BR-PROD-04: the spec gets the weld profile of the link in the path. FileMaker took it from a global field.</summary>
    public Task AddWeldSpecAsync(long id, long linkId, NewWeldSpec body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await WeldLinkAsync(product, linkId);
        var welder = await CheckSpecAsync(body.WelderId, body.Amperage);
        db.Add(new WeldProfileSpec
        {
            WeldProfileId = link.WeldProfileId, WelderId = welder, Amperage = body.Amperage, Wire = ProductRules.Clean(body.Wire), Gas = ProductRules.Clean(body.Gas),
        });
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>Welder, amperage, wire and gas. The profile of the spec does not change (BR-PROD-04).</summary>
    public Task EditWeldSpecAsync(long id, long linkId, long specId, WeldSpecEdit body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await WeldLinkAsync(product, linkId);
        var spec = await db.WeldProfileSpecs.SingleOrDefaultAsync(s => s.Id == specId && s.WeldProfileId == link.WeldProfileId) ?? throw Gone("specification", link);
        Refusals.CheckVersion(body.Version, spec.RowVersion, $"a specification of weld profile {link.WeldProfileId}");
        spec.WelderId = await CheckSpecAsync(body.WelderId, body.Amperage);
        spec.Amperage = body.Amperage;
        spec.Wire = ProductRules.Clean(body.Wire);
        spec.Gas = ProductRules.Clean(body.Gas);
        db.Entry(spec).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    public Task RemoveWeldSpecAsync(long id, long linkId, long specId, int? version) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await WeldLinkAsync(product, linkId);
        var spec = await db.WeldProfileSpecs.SingleOrDefaultAsync(s => s.Id == specId && s.WeldProfileId == link.WeldProfileId) ?? throw Gone("specification", link);
        Refusals.CheckVersion(version, spec.RowVersion, $"a specification of weld profile {link.WeldProfileId}");
        db.Remove(spec);
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>BR-PROD-04: the image gets the weld profile of the link in the path.</summary>
    public Task AddWeldImageAsync(long id, long linkId, NewImage body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await WeldLinkAsync(product, linkId);
        db.Add(new WeldContainer { WeldProfileId = link.WeldProfileId, ImageFileId = await RequiredFileAsync(body.FileId) });
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>The file stays in the database (D-10).</summary>
    public Task RemoveWeldImageAsync(long id, long linkId, long imageId, int? version) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await WeldLinkAsync(product, linkId);
        var image = await db.WeldContainers.SingleOrDefaultAsync(c => c.Id == imageId && c.WeldProfileId == link.WeldProfileId) ?? throw Gone("image", link);
        Refusals.CheckVersion(version, image.RowVersion, $"an image of weld profile {link.WeldProfileId}");
        db.Remove(image);
        await db.SaveChangesAsync();
        Changed(changes);
    });

    // Tap tooling ------------------------------------------------------------------------------------------------------

    /// <summary>Links an existing tap tooling to the part (BR-PROD-06: a sequence). A tooling is on a part once.</summary>
    public Task LinkTapToolingAsync(long id, NewTapLink body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var toolingId = ProductRules.Clean(body.TapToolingId) ?? throw ProductRules.Invalid("tap_tooling_id", "required", "Select a tap tooling.");
        if (!await db.TapToolingDetails.AnyAsync(t => t.TapToolingId == toolingId && t.Active))
            throw ProductRules.Invalid("tap_tooling_id", "unknown", $"Tap tooling {toolingId} does not exist.");
        var sequence = ProductRules.Sequence(body.Sequence);
        if (await db.TapToolingProfiles.AnyAsync(l => l.ProductId == product.ProductId && l.TapToolingId == toolingId))
            throw Refusals.Conflict(ErrorCodes.DuplicateKey, $"Tap tooling {toolingId} is already on part {product.ProductId}.");
        db.Add(new TapToolingProfile { ProductId = product.ProductId, TapToolingId = toolingId, Sequence = sequence });
        await db.SaveChangesAsync();
        Changed(changes);
    });

    public Task EditTapLinkAsync(long id, long linkId, LinkEdit body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await TapLinkAsync(product, linkId);
        Refusals.CheckVersion(body.Version, link.RowVersion, $"tap tooling {link.TapToolingId} of part {product.ProductId}");
        link.Sequence = ProductRules.Sequence(body.Sequence);
        db.Entry(link).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>
    /// BR-PROD-05: removes the link only. The tap tooling and its images stay, because other parts can use them.
    /// FileMaker deleted the tooling with the link (relationship 69).
    /// </summary>
    public Task UnlinkTapToolingAsync(long id, long linkId, int? version) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await TapLinkAsync(product, linkId);
        Refusals.CheckVersion(version, link.RowVersion, $"tap tooling {link.TapToolingId} of part {product.ProductId}");
        db.Remove(link);
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>BR-PROD-04: the image gets the tap tooling of the link in the path.</summary>
    public Task AddTapImageAsync(long id, long linkId, NewImage body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await TapLinkAsync(product, linkId);
        db.Add(new TapToolingContainer { TapToolingId = link.TapToolingId, ImageFileId = await RequiredFileAsync(body.FileId) });
        await db.SaveChangesAsync();
        Changed(changes);
    });

    public Task RemoveTapImageAsync(long id, long linkId, long imageId, int? version) => RunOnProductAsync(id, async (product, changes) =>
    {
        var link = await TapLinkAsync(product, linkId);
        var image = await db.TapToolingContainers.SingleOrDefaultAsync(c => c.Id == imageId && c.TapToolingId == link.TapToolingId)
            ?? throw Refusals.NotFound($"This image is no longer in tap tooling {link.TapToolingId}.");
        Refusals.CheckVersion(version, image.RowVersion, $"an image of tap tooling {link.TapToolingId}");
        db.Remove(image);
        await db.SaveChangesAsync();
        Changed(changes);
    });

    // Finishing --------------------------------------------------------------------------------------------------------

    /// <summary>A finishing image of the part. The notes are saved with the part (ProductEdit).</summary>
    public Task AddFinishingImageAsync(long id, NewImage body) => RunOnProductAsync(id, async (product, changes) =>
    {
        db.Add(new FinishingContainer { ProductId = product.ProductId, ContainerFileId = await RequiredFileAsync(body.FileId) });
        await db.SaveChangesAsync();
        Changed(changes);
    });

    public Task RemoveFinishingImageAsync(long id, long imageId, int? version) => RunOnProductAsync(id, async (product, changes) =>
    {
        var image = await db.FinishingContainers.SingleOrDefaultAsync(c => c.Id == imageId && c.ProductId == product.ProductId)
            ?? throw Refusals.NotFound($"This image is no longer a finishing image of part {product.ProductId}.");
        Refusals.CheckVersion(version, image.RowVersion, $"a finishing image of part {product.ProductId}");
        db.Remove(image);
        await db.SaveChangesAsync();
        Changed(changes);
    });

    // Helpers ----------------------------------------------------------------------------------------------------------

    /// <summary>A weld profile link of this part. A link of a different part is not found here.</summary>
    private async Task<WeldProfileForProduct> WeldLinkAsync(Product product, long linkId) =>
        await db.WeldProfilesForProducts.SingleOrDefaultAsync(l => l.Id == linkId && l.ProductId == product.ProductId)
        ?? throw Refusals.NotFound($"This weld profile is no longer on part {product.ProductId}.");

    private async Task<TapToolingProfile> TapLinkAsync(Product product, long linkId) =>
        await db.TapToolingProfiles.SingleOrDefaultAsync(l => l.Id == linkId && l.ProductId == product.ProductId)
        ?? throw Refusals.NotFound($"This tap tooling is no longer on part {product.ProductId}.");

    private static RefusedException Gone(string what, WeldProfileForProduct link) =>
        Refusals.NotFound($"This {what} is no longer in weld profile {link.WeldProfileId}.");

    /// <summary>A spec needs a welder of the list; the amperage is a number of 0 or more, or empty.</summary>
    private async Task<string> CheckSpecAsync(string? welderId, decimal? amperage)
    {
        var welder = ProductRules.Clean(welderId) ?? throw ProductRules.Invalid("welder_id", "required", "Select a welder.");
        if (!await db.Welders.AnyAsync(w => w.WelderId == welder))
            throw ProductRules.Invalid("welder_id", "unknown", $"Welder {welder} does not exist.");
        if (amperage < 0) throw ProductRules.Invalid("amperage", "must_not_be_negative", "The amperage must be 0 or more.");
        return welder;
    }

    private async Task<long> RequiredFileAsync(long? fileId)
    {
        if (fileId is null) throw ProductRules.Invalid("file_id", "required", "Select an image.");
        await CheckFileAsync(fileId);
        return fileId.Value;
    }
}
