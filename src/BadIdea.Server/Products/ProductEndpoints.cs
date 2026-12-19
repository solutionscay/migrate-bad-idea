using BadIdea.Contracts;
using BadIdea.Server.Api;
using Microsoft.AspNetCore.Mvc;

namespace BadIdea.Server.Products;

/// <summary>
/// The routes of Part Entry (plan 05 appendix A#51-A#84). The profile routes are below the product: New and Edit work on
/// exactly the profile of this part (D-08), and each answer is the product as it is after the command. The parts on a
/// cut sheet use the cut sheet routes of #3.
/// </summary>
public static class ProductEndpoints
{
    public static IServiceCollection AddProductApi(this IServiceCollection services) => services
        .AddScoped<ProductQueries>()
        .AddScoped<ProductCommands>();

    public static void MapProductApi(this WebApplication app)
    {
        var api = app.MapGroup(ApiRoutes.Base + "/products");

        api.MapGet("", (ProductQueries queries, string? q, string? description) => queries.ListAsync(q, description));
        api.MapGet("/choices", (ProductQueries queries) => queries.ChoicesAsync());
        api.MapGet("/{id:long}", async (long id, ProductQueries queries) => await queries.DetailAsync(id) ?? throw ProductCommands.NotFound(id));

        api.MapPost("", async (NewProduct body, ProductCommands commands, ProductQueries queries) =>
        {
            var id = await commands.CreateAsync(body);
            return Results.Created($"{ApiRoutes.Base}/products/{id}", await queries.DetailAsync(id));
        });

        api.MapPatch("/{id:long}", (long id, ProductEdit body, ProductCommands c, ProductQueries q) => Run(id, q, () => c.EditAsync(id, body)));
        api.MapPut("/{id:long}/image", (long id, ProductImageEdit body, ProductCommands c, ProductQueries q) => Run(id, q, () => c.SetImageAsync(id, body)));

        api.MapPut("/{id:long}/brake-profile", (long id, ProfileLink body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.SetBrakeProfileAsync(id, body)));
        api.MapPost("/{id:long}/brake-profile", (long id, NewBrakeProfile body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.NewBrakeProfileAsync(id, body)));
        api.MapPatch("/{id:long}/brake-profile", (long id, BrakeProfileEdit body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.EditBrakeProfileAsync(id, body)));
        api.MapPost("/{id:long}/brake-profile/steps", (long id, NewBrakeStep body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.AddStepAsync(id, body)));
        api.MapPatch("/{id:long}/brake-profile/steps/{stepId:long}", (long id, long stepId, BrakeStepEdit body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.EditStepAsync(id, stepId, body)));
        api.MapDelete("/{id:long}/brake-profile/steps/{stepId:long}", (long id, long stepId, [FromQuery] int? version, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.RemoveStepAsync(id, stepId, version)));

        api.MapPut("/{id:long}/blast-profile", (long id, ProfileLink body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.SetBlastProfileAsync(id, body)));
        api.MapPost("/{id:long}/blast-profile", (long id, NewBlastProfile body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.NewBlastProfileAsync(id, body)));
        api.MapPatch("/{id:long}/blast-profile", (long id, BlastProfileEdit body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.EditBlastProfileAsync(id, body)));

        // OP-PROD-04 (A#71-A#84). The rows are reached through the link of this part; the plan's whole-set PUT of the
        // links is a command for each link here, with the version of the link.
        api.MapPost("/{id:long}/weld-profiles", (long id, NewWeldLink body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.LinkWeldProfileAsync(id, body)));
        api.MapPatch("/{id:long}/weld-profiles/{linkId:long}", (long id, long linkId, LinkEdit body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.EditWeldLinkAsync(id, linkId, body)));
        api.MapDelete("/{id:long}/weld-profiles/{linkId:long}", (long id, long linkId, [FromQuery] int? version, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.UnlinkWeldProfileAsync(id, linkId, version)));
        api.MapPost("/{id:long}/weld-profiles/{linkId:long}/specs", (long id, long linkId, NewWeldSpec body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.AddWeldSpecAsync(id, linkId, body)));
        api.MapPatch("/{id:long}/weld-profiles/{linkId:long}/specs/{specId:long}",
            (long id, long linkId, long specId, WeldSpecEdit body, ProductCommands c, ProductQueries q) => Run(id, q, () => c.EditWeldSpecAsync(id, linkId, specId, body)));
        api.MapDelete("/{id:long}/weld-profiles/{linkId:long}/specs/{specId:long}",
            (long id, long linkId, long specId, [FromQuery] int? version, ProductCommands c, ProductQueries q) => Run(id, q, () => c.RemoveWeldSpecAsync(id, linkId, specId, version)));
        api.MapPost("/{id:long}/weld-profiles/{linkId:long}/images", (long id, long linkId, NewImage body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.AddWeldImageAsync(id, linkId, body)));
        api.MapDelete("/{id:long}/weld-profiles/{linkId:long}/images/{imageId:long}",
            (long id, long linkId, long imageId, [FromQuery] int? version, ProductCommands c, ProductQueries q) => Run(id, q, () => c.RemoveWeldImageAsync(id, linkId, imageId, version)));

        api.MapPost("/{id:long}/tap-tooling", (long id, NewTapLink body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.LinkTapToolingAsync(id, body)));
        api.MapPatch("/{id:long}/tap-tooling/{linkId:long}", (long id, long linkId, LinkEdit body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.EditTapLinkAsync(id, linkId, body)));
        api.MapDelete("/{id:long}/tap-tooling/{linkId:long}", (long id, long linkId, [FromQuery] int? version, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.UnlinkTapToolingAsync(id, linkId, version)));
        api.MapPost("/{id:long}/tap-tooling/{linkId:long}/images", (long id, long linkId, NewImage body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.AddTapImageAsync(id, linkId, body)));
        api.MapDelete("/{id:long}/tap-tooling/{linkId:long}/images/{imageId:long}",
            (long id, long linkId, long imageId, [FromQuery] int? version, ProductCommands c, ProductQueries q) => Run(id, q, () => c.RemoveTapImageAsync(id, linkId, imageId, version)));

        api.MapPost("/{id:long}/finishing-images", (long id, NewImage body, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.AddFinishingImageAsync(id, body)));
        api.MapDelete("/{id:long}/finishing-images/{imageId:long}", (long id, long imageId, [FromQuery] int? version, ProductCommands c, ProductQueries q) =>
            Run(id, q, () => c.RemoveFinishingImageAsync(id, imageId, version)));
    }

    /// <summary>Runs a command on a product and gives the product as it is after it. A 409 carries the product as it is now.</summary>
    private static async Task<ProductDetail> Run(long id, ProductQueries queries, Func<Task> command)
    {
        try
        {
            await command();
        }
        catch (RefusedException e) when (e.Status == StatusCodes.Status409Conflict)
        {
            e.Current = await queries.DetailAsync(id);
            throw;
        }
        return (await queries.DetailAsync(id))!;
    }
}
