using BadIdea.Contracts;
using BadIdea.Server.Api;
using Microsoft.AspNetCore.Mvc;

namespace BadIdea.Server.CutSheets;

/// <summary>The routes of Cut Sheet Entry (plan 05 appendix A#85-A#97) and of the file upload (A#89).</summary>
public static class CutSheetEndpoints
{
    public static IServiceCollection AddCutSheetApi(this IServiceCollection services) => services
        .AddScoped<CutSheetQueries>()
        .AddScoped<CutSheetCommands>();

    public static void MapCutSheetApi(this WebApplication app)
    {
        var api = app.MapGroup(ApiRoutes.Base);
        api.MapFileUpload();

        api.MapGet("/cut-sheets", (CutSheetQueries queries, string? q, string? description, string? product) =>
            queries.ListAsync(q, description, product));

        api.MapGet("/cut-sheets/choices", (CutSheetQueries queries) => queries.ChoicesAsync());

        api.MapGet("/cut-sheets/{id:long}", async (long id, CutSheetQueries queries) =>
            await queries.DetailAsync(id) ?? throw CutSheetCommands.NotFound(id));

        api.MapPost("/cut-sheets", async (NewCutSheet body, CutSheetCommands commands, CutSheetQueries queries) =>
        {
            var id = await commands.CreateAsync(body);
            return Results.Created($"{ApiRoutes.Base}/cut-sheets/{id}", await queries.DetailAsync(id));
        });

        api.MapPatch("/cut-sheets/{id:long}", (long id, CutSheetEdit body, CutSheetCommands commands, CutSheetQueries queries) =>
            Run(id, queries, () => commands.EditAsync(id, body)));

        api.MapPut("/cut-sheets/{id:long}/image", (long id, CutSheetImageEdit body, CutSheetCommands commands, CutSheetQueries queries) =>
            Run(id, queries, () => commands.SetImageAsync(id, body)));

        api.MapPost("/cut-sheets/{id:long}/products", (long id, NewCutSheetPart body, CutSheetCommands commands, CutSheetQueries queries) =>
            Run(id, queries, () => commands.AddPartAsync(id, body)));

        api.MapPatch("/cut-sheets/{id:long}/products/{partId:long}", (long id, long partId, CutSheetPartEdit body,
                CutSheetCommands commands, CutSheetQueries queries) =>
            Run(id, queries, () => commands.EditPartAsync(id, partId, body)));

        api.MapDelete("/cut-sheets/{id:long}/products/{partId:long}", (long id, long partId, [FromQuery] int? version,
                CutSheetCommands commands, CutSheetQueries queries) =>
            Run(id, queries, () => commands.RemovePartAsync(id, partId, version)));

        api.MapPost("/cut-sheets/{id:long}/files", (long id, NewProgramFile body, CutSheetCommands commands, CutSheetQueries queries) =>
            Run(id, queries, () => commands.AddFileAsync(id, body)));

        api.MapPatch("/cut-sheets/{id:long}/files/{fileId:long}", (long id, long fileId, ProgramFileEdit body,
                CutSheetCommands commands, CutSheetQueries queries) =>
            Run(id, queries, () => commands.EditFileAsync(id, fileId, body)));

        api.MapDelete("/cut-sheets/{id:long}/files/{fileId:long}", (long id, long fileId, [FromQuery] int? version,
                CutSheetCommands commands, CutSheetQueries queries) =>
            Run(id, queries, () => commands.RemoveFileAsync(id, fileId, version)));
    }

    /// <summary>Runs a command on a sheet and gives the sheet as it is after it. A 409 carries the sheet as it is now.</summary>
    private static async Task<CutSheetDetail> Run(long id, CutSheetQueries queries, Func<Task> command)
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
