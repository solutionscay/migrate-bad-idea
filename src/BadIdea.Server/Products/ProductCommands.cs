using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Products;

/// <summary>
/// The commands of Part Entry (OP-PROD-01 to OP-PROD-03; OP-PROD-04 is in ProductCommands.Tabs.cs). Each one runs in <see cref="CommandRunner"/>: one transaction
/// that starts with BEGIN IMMEDIATE. An edit sends the version that the client read (row_version). The brake and blast
/// profile commands reach the profile through the product: New and Edit work on exactly the profile of this part (D-08).
/// </summary>
public partial class ProductCommands(ShopDb db, CommandRunner runner)
{
    public async Task<long> CreateAsync(NewProduct body)
    {
        var id = ProductRules.Clean(body.ProductId);
        long created = 0;
        await runner.RunAsync($"part {id}", async changes =>
        {
            // BR-PROD-01: unique and not empty. FileMaker compares without case, so "abc" and "ABC" are the same part.
            if (id is null) throw ProductRules.Invalid("product_id", "required", "Type a product ID.");
            if (await db.Products.AnyAsync(p => p.ProductId.ToLower() == id.ToLower()))
                throw Refusals.Conflict(ErrorCodes.DuplicateKey, $"Part {id} already exists. Type a different product ID.");
            ProductRules.CheckMoney(body.UnitCost, "unit_cost", "cost");
            ProductRules.CheckMoney(body.UnitPrice, "unit_price", "price");
            var routing = ProductRules.Routing(body.Processes);
            var product = new Product { ProductId = id, Description = ProductRules.Clean(body.Description), UnitCost = body.UnitCost, UnitPrice = body.UnitPrice };
            db.Add(product);
            foreach (var process in routing) db.Add(new ProductProcess { ProductId = id, ProcessId = process });
            await db.SaveChangesAsync();
            created = product.Id;
            Changed(changes);
        });
        return created;
    }

    /// <summary>
    /// Description, cost, price, the finishing notes and the routing (BR-PROD-02). The product id cannot change. The tasks of released jobs
    /// stay: a job copied the routing when it was released, and this command changes no job.
    /// </summary>
    public Task EditAsync(long id, ProductEdit body) => RunOnProductAsync(id, async (product, changes) =>
    {
        Refusals.CheckVersion(body.Version, product.RowVersion, $"part {product.ProductId}");
        ProductRules.CheckMoney(body.UnitCost, "unit_cost", "cost");
        ProductRules.CheckMoney(body.UnitPrice, "unit_price", "price");
        var routing = ProductRules.Routing(body.Processes);
        product.Description = ProductRules.Clean(body.Description);
        product.UnitCost = body.UnitCost;
        product.UnitPrice = body.UnitPrice;
        if (body.FinishingNotes is { } notes) product.FinishingNotes = ProductRules.Clean(notes);
        var old = await db.ProductProcesses.Where(p => p.ProductId == product.ProductId).ToListAsync();
        db.RemoveRange(old.Where(p => !routing.Contains(p.ProcessId)));
        foreach (var process in routing.Where(r => old.All(p => p.ProcessId != r)))
            db.Add(new ProductProcess { ProductId = product.ProductId, ProcessId = process });
        db.Entry(product).State = EntityState.Modified; // a save with the same values is still a save: the version goes up
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>Sets the image of the part to an uploaded file. The old file stays in the database (D-10).</summary>
    public Task SetImageAsync(long id, ProductImageEdit body) => RunOnProductAsync(id, async (product, changes) =>
    {
        Refusals.CheckVersion(body.Version, product.RowVersion, $"part {product.ProductId}");
        await CheckFileAsync(body.FileId);
        product.ImageFileId = body.FileId;
        db.Entry(product).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    // Brake profile (OP-PROD-02) -------------------------------------------------------------------------------------

    /// <summary>Selects an existing brake profile for the part, or none. The steps stay with their profile (BR-PROD-04).</summary>
    public Task SetBrakeProfileAsync(long id, ProfileLink body) => RunOnProductAsync(id, async (product, changes) =>
    {
        Refusals.CheckVersion(body.Version, product.RowVersion, $"part {product.ProductId}");
        var profile = ProductRules.Clean(body.ProfileId);
        if (profile is not null && !await db.BrakeProfiles.AnyAsync(b => b.BrakeProfileId == profile))
            throw ProductRules.Invalid("brake_profile_id", "unknown", $"Brake profile {profile} does not exist.");
        product.BrakeProfileId = profile;
        db.Entry(product).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>BR-PROD-03, BR-PROD-06: a new brake profile with a unique id, set on this part in the same transaction.</summary>
    public Task NewBrakeProfileAsync(long id, NewBrakeProfile body) => RunOnProductAsync(id, async (product, changes) =>
    {
        Refusals.CheckVersion(body.Version, product.RowVersion, $"part {product.ProductId}");
        var profileId = ProductRules.Clean(body.BrakeProfileId) ?? throw ProductRules.Invalid("brake_profile_id", "required", "Type a brake profile ID.");
        if (await db.BrakeProfiles.AnyAsync(b => b.BrakeProfileId.ToLower() == profileId.ToLower()))
            throw Refusals.Conflict(ErrorCodes.DuplicateKey, $"Brake profile {profileId} already exists. Type a different ID, or select it in the list.");
        ProductRules.CheckMoney(body.BrakeCost, "brake_cost", "brake cost");
        db.Add(new BrakeProfile { BrakeProfileId = profileId, Description = ProductRules.Clean(body.Description), BrakeCost = body.BrakeCost });
        await db.SaveChangesAsync(); // the profile first: the product refers to it
        product.BrakeProfileId = profileId;
        db.Entry(product).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>The description and the cost of the brake profile of this part. The id cannot change.</summary>
    public Task EditBrakeProfileAsync(long id, BrakeProfileEdit body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var profile = await BrakeProfileAsync(product);
        Refusals.CheckVersion(body.Version, profile.RowVersion, $"brake profile {profile.BrakeProfileId}");
        ProductRules.CheckMoney(body.BrakeCost, "brake_cost", "brake cost");
        profile.Description = ProductRules.Clean(body.Description);
        profile.BrakeCost = body.BrakeCost;
        db.Entry(profile).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>BR-PROD-04: the step gets the brake profile of this part, from the path. BR-PROD-06: step and description.</summary>
    public Task AddStepAsync(long id, NewBrakeStep body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var profile = await BrakeProfileAsync(product);
        CheckStep(body.Step, body.Description);
        await CheckFileAsync(body.FileId);
        db.Add(new BrakeContainer
        {
            BrakeProfileId = profile.BrakeProfileId, Step = body.Step, Description = ProductRules.Clean(body.Description), BrakeContainerFileId = body.FileId,
        });
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>Step, description and image. The profile of the step does not change (BR-PROD-04).</summary>
    public Task EditStepAsync(long id, long stepId, BrakeStepEdit body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var step = await StepAsync(product, stepId);
        Refusals.CheckVersion(body.Version, step.RowVersion, $"step {step.Step} of brake profile {step.BrakeProfileId}");
        CheckStep(body.Step, body.Description);
        await CheckFileAsync(body.FileId);
        step.Step = body.Step;
        step.Description = ProductRules.Clean(body.Description);
        step.BrakeContainerFileId = body.FileId;
        db.Entry(step).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>The image file stays in the database (D-10).</summary>
    public Task RemoveStepAsync(long id, long stepId, int? version) => RunOnProductAsync(id, async (product, changes) =>
    {
        var step = await StepAsync(product, stepId);
        Refusals.CheckVersion(version, step.RowVersion, $"step {step.Step} of brake profile {step.BrakeProfileId}");
        db.Remove(step);
        await db.SaveChangesAsync();
        Changed(changes);
    });

    // Blast profile (OP-PROD-03) -------------------------------------------------------------------------------------

    public Task SetBlastProfileAsync(long id, ProfileLink body) => RunOnProductAsync(id, async (product, changes) =>
    {
        Refusals.CheckVersion(body.Version, product.RowVersion, $"part {product.ProductId}");
        var profile = ProductRules.Clean(body.ProfileId);
        if (profile is not null && !await db.BlastProfiles.AnyAsync(b => b.BlastProfileId == profile))
            throw ProductRules.Invalid("blast_profile_id", "unknown", $"Blast profile {profile} does not exist.");
        product.BlastProfileId = profile;
        db.Entry(product).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    /// <summary>
    /// BR-PROD-03: a new blast profile is set as the blast profile of this part, and the brake profile stays. FileMaker
    /// wrote the brake profile instead. BR-PROD-06: a unique id and a number for the cost.
    /// </summary>
    public Task NewBlastProfileAsync(long id, NewBlastProfile body) => RunOnProductAsync(id, async (product, changes) =>
    {
        Refusals.CheckVersion(body.Version, product.RowVersion, $"part {product.ProductId}");
        var profileId = ProductRules.Clean(body.BlastProfileId) ?? throw ProductRules.Invalid("blast_profile_id", "required", "Type a blast profile ID.");
        if (await db.BlastProfiles.AnyAsync(b => b.BlastProfileId.ToLower() == profileId.ToLower()))
            throw Refusals.Conflict(ErrorCodes.DuplicateKey, $"Blast profile {profileId} already exists. Type a different ID, or select it in the list.");
        CheckBlastCost(body.BlastCost);
        db.Add(new BlastProfile { BlastProfileId = profileId, Description = ProductRules.Clean(body.Description), BlastCost = body.BlastCost });
        await db.SaveChangesAsync();
        product.BlastProfileId = profileId;
        db.Entry(product).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    public Task EditBlastProfileAsync(long id, BlastProfileEdit body) => RunOnProductAsync(id, async (product, changes) =>
    {
        var profile = product.BlastProfileId is { } blastId ? await db.BlastProfiles.SingleOrDefaultAsync(b => b.BlastProfileId == blastId) : null;
        if (profile is null) throw Refusals.NotFound($"Part {product.ProductId} has no blast profile. Select one, or make a new one.");
        Refusals.CheckVersion(body.Version, profile.RowVersion, $"blast profile {profile.BlastProfileId}");
        CheckBlastCost(body.BlastCost);
        profile.Description = ProductRules.Clean(body.Description);
        profile.BlastCost = body.BlastCost;
        db.Entry(profile).State = EntityState.Modified;
        await db.SaveChangesAsync();
        Changed(changes);
    });

    // Helpers ----------------------------------------------------------------------------------------------------------

    private async Task RunOnProductAsync(long id, Func<Product, ChangeSet, Task> command)
    {
        var name = await db.Products.Where(p => p.Id == id).Select(p => p.ProductId).SingleOrDefaultAsync();
        await runner.RunAsync($"part {name ?? id.ToString()}", async changes =>
        {
            var product = await db.Products.SingleOrDefaultAsync(p => p.Id == id) ?? throw NotFound(id);
            await command(product, changes);
        });
    }

    public static RefusedException NotFound(long id) => Refusals.NotFound($"Part {id} does not exist.");

    private async Task<BrakeProfile> BrakeProfileAsync(Product product) =>
        (product.BrakeProfileId is { } brakeId ? await db.BrakeProfiles.SingleOrDefaultAsync(b => b.BrakeProfileId == brakeId) : null)
        ?? throw Refusals.NotFound($"Part {product.ProductId} has no brake profile. Select one, or make a new one.");

    /// <summary>A step of the brake profile of this part. A step of a different profile is not found here.</summary>
    private async Task<BrakeContainer> StepAsync(Product product, long stepId) =>
        await db.BrakeContainers.SingleOrDefaultAsync(s => s.Id == stepId && s.BrakeProfileId != null && s.BrakeProfileId == product.BrakeProfileId)
        ?? throw Refusals.NotFound($"This step is no longer in the brake profile of part {product.ProductId}.");

    private async Task CheckFileAsync(long? fileId)
    {
        if (fileId is { } file && !await db.StoredFiles.AnyAsync(f => f.Id == file))
            throw ProductRules.Invalid("file_id", "unknown", "The image is not on the server. Upload it again.");
    }

    private static void CheckStep(int? step, string? description)
    {
        if (step is not > 0) throw ProductRules.Invalid("step", "required", "Type the step number, a whole number greater than 0.");
        if (ProductRules.Clean(description) is null) throw ProductRules.Invalid("description", "required", "Type a description of the step.");
    }

    private static void CheckBlastCost(decimal? cost)
    {
        if (cost is null) throw ProductRules.Invalid("blast_cost", "required", "Type the blast cost, a number.");
        ProductRules.CheckMoney(cost, "blast_cost", "blast cost");
    }

    /// <summary>The part list and details change. Cut Sheet Entry and the job screens show the part too.</summary>
    private static void Changed(ChangeSet changes)
    {
        changes.Add(ProductApi.Scope);
        changes.Add(CutSheetApi.Scope);
        changes.Add(ChangeScopes.Jobs);
    }
}
