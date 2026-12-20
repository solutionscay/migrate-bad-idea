using BadIdea.Contracts;
using BadIdea.Server;
using BadIdea.Server.Api;
using BadIdea.Server.CutSheets;
using BadIdea.Server.Data;
using BadIdea.Server.Laser;
using BadIdea.Server.Scheduling;
using BadIdea.Server.StationQueue;
using BadIdea.Server.Times;
using BadIdea.Server.Jobs;
using BadIdea.Server.Products;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = ResetCommand.ServerArgs(args),
    // appsettings.json and the seed folder are next to the program, also when the start folder is different.
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddDbContext<ShopDb>((services, options) =>
{
    var path = Path.GetFullPath(services.GetRequiredService<IConfiguration>()["Database:Path"] ?? "data/badidea.db");
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    options.UseSqlite(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
});
builder.Services.AddSingleton<LoadReport>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ShopClock>(); // #11: the shop's day, Shop:TimeZone
builder.Services.AddScoped<Seeder>();
builder.Services.AddScoped<CommandRunner>();
builder.Services.AddScoped<LaserQueries>();
builder.Services.AddScoped<LaserCommands>();
builder.Services.AddScoped<StationQueries>();
builder.Services.AddScoped<StationCommands>();
builder.Services.AddScoped<TimeQueries>();
builder.Services.AddScoped<TimeCommands>();
builder.Services.AddScoped<ScheduleQueries>();
builder.Services.AddScoped<ScheduleCommands>();
builder.Services.AddCutSheetApi();
builder.Services.AddProductApi();
builder.Services.AddScoped<JobQueries>();
builder.Services.AddScoped<JobCommands>();
builder.Services.AddScoped<JobStatusCommands>();
// A body that is not valid JSON goes to ProblemMiddleware as bad_request, not as an empty 400.
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options => ApiJson.Configure(options.SerializerOptions));
builder.Services.AddSignalR().AddJsonProtocol(options => ApiJson.Configure(options.PayloadSerializerOptions));

var app = builder.Build();
app.Services.GetRequiredService<ShopClock>(); // a wrong Shop:TimeZone stops the start with its message
// #13: an end before the server runs disposes the app first: the console logger writes from a queue, and a process
// that ends without the dispose can lose the message that says why.
if (ResetCommand.IsAsked(args))
    return await EndAsync(await ResetCommand.RunAsync(app, args)); // "BadIdea.Server reset" deletes and loads the data, then ends
if (!DatabaseLock.TakeForServer(app))
    return await EndAsync(1); // one server for each database file, and no reset while it runs

await using (var scope = app.Services.CreateAsyncScope())
{
    try
    {
        await scope.ServiceProvider.GetRequiredService<Seeder>().RunAsync();
    }
    catch (SchemaMismatchException e)
    {
        // No stack trace: this is not an error of the program, and the message says what to do.
        app.Logger.LogCritical("The server does not start. {Reason}", e.Message);
        return 1;
    }
}

app.UseStatusCodePages(ProblemMiddleware.WriteStatusAsync);
app.UseMiddleware<ProblemMiddleware>();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapLaserApi();
app.MapCutSheetApi();
app.MapJobApi();
app.MapProductApi();
app.MapJobStatusApi();
app.MapStationApi();
app.MapTimeApi();
app.MapJobSheetApi();
app.MapScheduleApi();
app.MapHub<EventsHub>(ApiRoutes.Hub);
app.Run();
return 0;

async Task<int> EndAsync(int code)
{
    await app.DisposeAsync();
    return code;
}

public partial class Program;
