using BadIdea.Contracts;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Products;

/// <summary>Reads for Part Entry (OP-PROD-01 to OP-PROD-03).</summary>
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

        return new ProductDetail(product.Id, product.RowVersion, product.ProductId, product.Description, product.UnitCost, product.UnitPrice,
            product.ImageFileId, ProductRules.InOrder(processes), sheets, brake, blast, ProductRules.ProductActionsFor(brake is not null, blast is not null));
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
            await db.CutSheets.AsNoTracking().Where(s => s.Active).OrderBy(s => s.CutSheetId).Select(s => new SheetChoice(s.Id, s.CutSheetId, s.Description)).ToListAsync());
    }
}
