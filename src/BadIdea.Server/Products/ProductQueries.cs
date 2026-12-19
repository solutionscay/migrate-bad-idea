using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Products;

/// <summary>Reads for Part Entry (OP-PROD-01 to OP-PROD-04).</summary>
public class ProductQueries(ShopDb db)
{
    /// <summary>The parts, sorted by product id (scripts 9, 81). The filters are "contains", without case.</summary>
    public async Task<List<ProductRow>> ListAsync(string? q, string? description)
    {
        var products = db.Products.AsNoTracking().Where(p => p.Active);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim().ToLower();
            products = products.Where(p => p.ProductId.ToLower().Contains(text));
        }
        if (!string.IsNullOrWhiteSpace(description))
        {
            var text = description.Trim().ToLower();
            products = products.Where(p => p.Description != null && p.Description.ToLower().Contains(text));
        }
        var found = await products.OrderBy(p => p.ProductId).Select(p => new { p.Id, p.ProductId, p.Description }).ToListAsync();
        var routing = (await db.ProductProcesses.AsNoTracking().ToListAsync()).ToLookup(p => p.ProductId, p => p.ProcessId);
        return found.Select(p => new ProductRow(p.Id, p.ProductId, p.Description, ProductRules.InOrder(routing[p.ProductId]))).ToList();
    }

    public async Task<ProductDetail?> DetailAsync(long id)
    {
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id);
        if (product is null) return null;

        var processes = await db.ProductProcesses.AsNoTracking().Where(p => p.ProductId == product.ProductId).Select(p => p.ProcessId).ToListAsync();
        // Unsorted in FileMaker (portal 75); here in the order they were added.
        var sheets = await (
            from part in db.ProductsOnSheets.AsNoTracking()
            join sheet in db.CutSheets on part.CutSheetId equals sheet.CutSheetId
            where part.ProductId == product.ProductId
            orderby part.Id
            select new ProductSheet(part.Id, part.RowVersion, sheet.Id, sheet.CutSheetId, part.Quantity, ProductRules.RowActions))
            .ToListAsync();

        BrakeProfileDetail? brake = null;
        if (product.BrakeProfileId is { } brakeId && await db.BrakeProfiles.AsNoTracking().SingleOrDefaultAsync(b => b.BrakeProfileId == brakeId) is { } profile)
        {
            var steps = await db.BrakeContainers.AsNoTracking().Where(s => s.BrakeProfileId == brakeId)
                .OrderBy(s => s.Step).ThenBy(s => s.Id) // step ascending (UI-03)
                .Select(s => new BrakeStep(s.Id, s.RowVersion, s.Step, s.Description, s.BrakeContainerFileId, ProductRules.RowActions))
                .ToListAsync();
            brake = new BrakeProfileDetail(profile.Id, profile.RowVersion, profile.BrakeProfileId, profile.Description, profile.BrakeCost, steps,
                await UsedByAsync(p => p.BrakeProfileId == brakeId));
        }

        BlastProfileDetail? blast = null;
        if (product.BlastProfileId is { } blastId && await db.BlastProfiles.AsNoTracking().SingleOrDefaultAsync(b => b.BlastProfileId == blastId) is { } blastProfile)
            blast = new BlastProfileDetail(blastProfile.Id, blastProfile.RowVersion, blastProfile.BlastProfileId, blastProfile.Description,
                blastProfile.BlastCost, await UsedByAsync(p => p.BlastProfileId == blastId));

        var finishingImages = await db.FinishingContainers.AsNoTracking().Where(c => c.ProductId == product.ProductId)
            .OrderBy(c => c.Id) // unsorted in FileMaker (portal 190): here in the order they were added
            .Select(c => new ProfileImage(c.Id, c.RowVersion, c.ContainerFileId, ProductRules.ImageActions))
            .ToListAsync();

        return new ProductDetail(product.Id, product.RowVersion, product.ProductId, product.Description, product.UnitCost, product.UnitPrice,
            product.ImageFileId, ProductRules.InOrder(processes), sheets, brake, blast, product.FinishingNotes,
            await WeldsAsync(product.ProductId), await TapsAsync(product.ProductId), finishingImages,
            ProductRules.ProductActionsFor(brake is not null, blast is not null));
    }

    /// <summary>The weld profiles of the part in the order of their sequence (portal 133), each with its specs and images.</summary>
    private async Task<List<WeldLink>> WeldsAsync(string productId)
    {
        var links = await (
            from link in db.WeldProfilesForProducts.AsNoTracking()
            join profile in db.WeldProfiles on link.WeldProfileId equals profile.WeldProfileId
            where link.ProductId == productId
            select new { link.Id, link.RowVersion, link.WeldProfileId, profile.Description, link.Sequence })
            .ToListAsync();
        var ids = links.Select(l => l.WeldProfileId).ToList();
        var specs = (await db.WeldProfileSpecs.AsNoTracking().Where(s => s.WeldProfileId != null && ids.Contains(s.WeldProfileId)).ToListAsync())
            .OrderBy(s => s.Id).ToLookup(s => s.WeldProfileId!);
        var images = (await db.WeldContainers.AsNoTracking().Where(c => c.WeldProfileId != null && ids.Contains(c.WeldProfileId)).ToListAsync())
            .OrderBy(c => c.Id).ToLookup(c => c.WeldProfileId!);
        var users = (await db.WeldProfilesForProducts.AsNoTracking().Where(l => ids.Contains(l.WeldProfileId)).Select(l => new { l.WeldProfileId, l.ProductId }).ToListAsync())
            .ToLookup(l => l.WeldProfileId, l => l.ProductId);
        return links.OrderBy(l => l.Sequence ?? int.MaxValue).ThenBy(l => l.Id)
            .Select(l => new WeldLink(l.Id, l.RowVersion, l.WeldProfileId, l.Description, l.Sequence,
                specs[l.WeldProfileId].Select(s => new WeldSpec(s.Id, s.RowVersion, s.WelderId, s.Amperage, s.Wire, s.Gas, ProductRules.RowActions)).ToList(),
                images[l.WeldProfileId].Select(c => new ProfileImage(c.Id, c.RowVersion, c.ImageFileId, ProductRules.ImageActions)).ToList(),
                users[l.WeldProfileId].Order(StringComparer.Ordinal).ToList(), ProductRules.WeldLinkActions))
            .ToList();
    }

    /// <summary>The tap tooling of the part in the order of their sequence (portal 193), each with its images.</summary>
    private async Task<List<TapLink>> TapsAsync(string productId)
    {
        var links = await (
            from link in db.TapToolingProfiles.AsNoTracking()
            join tooling in db.TapToolingDetails on link.TapToolingId equals tooling.TapToolingId
            where link.ProductId == productId
            select new { link.Id, link.RowVersion, link.TapToolingId, tooling.Description, tooling.Notes, link.Sequence })
            .ToListAsync();
        var ids = links.Select(l => l.TapToolingId).ToList();
        var images = (await db.TapToolingContainers.AsNoTracking().Where(c => c.TapToolingId != null && ids.Contains(c.TapToolingId)).ToListAsync())
            .OrderBy(c => c.Id).ToLookup(c => c.TapToolingId!);
        var users = (await db.TapToolingProfiles.AsNoTracking().Where(l => ids.Contains(l.TapToolingId)).Select(l => new { l.TapToolingId, l.ProductId }).ToListAsync())
            .ToLookup(l => l.TapToolingId, l => l.ProductId);
        return links.OrderBy(l => l.Sequence ?? int.MaxValue).ThenBy(l => l.Id)
            .Select(l => new TapLink(l.Id, l.RowVersion, l.TapToolingId, l.Description, l.Notes, l.Sequence,
                images[l.TapToolingId].Select(c => new ProfileImage(c.Id, c.RowVersion, c.ImageFileId, ProductRules.ImageActions)).ToList(),
                users[l.TapToolingId].Order(StringComparer.Ordinal).ToList(), ProductRules.TapLinkActions))
            .ToList();
    }

    private Task<List<string>> UsedByAsync(System.Linq.Expressions.Expression<Func<Product, bool>> uses) =>
        db.Products.AsNoTracking().Where(uses).OrderBy(p => p.ProductId).Select(p => p.ProductId).ToListAsync();

    /// <summary>The values of the pickers: the processes of the routing, the profiles and the cut sheets that are active.</summary>
    public async Task<ProductChoices> ChoicesAsync()
    {
        var known = await db.Processes.AsNoTracking().Select(p => p.ProcessId).ToListAsync();
        return new ProductChoices(
            ProductApi.RoutingProcesses.Where(known.Contains).ToList(),
            await db.BrakeProfiles.AsNoTracking().Where(b => b.Active).OrderBy(b => b.BrakeProfileId).Select(b => new Choice(b.BrakeProfileId, b.Description)).ToListAsync(),
            await db.BlastProfiles.AsNoTracking().Where(b => b.Active).OrderBy(b => b.BlastProfileId).Select(b => new Choice(b.BlastProfileId, b.Description)).ToListAsync(),
            await db.CutSheets.AsNoTracking().Where(s => s.Active).OrderBy(s => s.CutSheetId).Select(s => new SheetChoice(s.Id, s.CutSheetId, s.Description)).ToListAsync(),
            await db.WeldProfiles.AsNoTracking().Where(w => w.Active).OrderBy(w => w.WeldProfileId).Select(w => new Choice(w.WeldProfileId, w.Description)).ToListAsync(),
            await db.TapToolingDetails.AsNoTracking().Where(t => t.Active).OrderBy(t => t.TapToolingId).Select(t => new Choice(t.TapToolingId, t.Description)).ToListAsync(),
            await db.Welders.AsNoTracking().Where(w => w.Active).OrderBy(w => w.WelderId).Select(w => w.WelderId).ToListAsync());
    }
}
