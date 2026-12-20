using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using BadIdea.Server.Laser;
using BadIdea.Server.StationQueue;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Scheduling;

public static class ScheduleEndpoints
{
    public static void MapScheduleApi(this WebApplication app)
    {
        var api = app.MapGroup(ApiRoutes.Base);

        // The shop's day (#11): the schedule screens open on it, not on the day of the client computer.
        api.MapGet("/shop/day", (ShopClock clock) => new ShopDay(clock.Today, clock.Zone.Id));

        // OP-SCHED-03 (A#42, A#43): the work of one day.
        api.MapGet("/schedule/laser", (ScheduleQueries queries, DateOnly? date, [FromQuery(Name = "laser_id")] string? laserId) =>
            queries.LaserDayAsync(date ?? throw Refusals.BadRequest("The request has no date."),
                string.IsNullOrWhiteSpace(laserId) ? throw Refusals.BadRequest("The request has no laser.") : laserId));
        api.MapGet("/schedule/stations/{process}", (string process, ScheduleQueries queries, DateOnly? date) =>
            queries.StationDayAsync(Stations.FromKey(process) ?? throw Refusals.NotFound($"There is no station \"{process}\"."),
                date ?? throw Refusals.BadRequest("The request has no date.")));

        // The lasers of the day picker (vlLaserAll), and the lasers with a program file for a sheet (A#106, vlLaserAvailable).
        api.MapGet("/lookups/lasers", (ShopDb db) => db.Lasers.Where(l => l.Active).OrderBy(l => l.LaserId).Select(l => l.LaserId).ToListAsync());
        api.MapGet("/lookups/lasers-for-cut-sheet", (ShopDb db, [FromQuery(Name = "cut_sheet_id")] string? cutSheetId) =>
            db.CutSheetFiles.Where(f => f.CutSheetId == cutSheetId).Select(f => f.LaserId).Distinct().OrderBy(l => l).ToListAsync());

        // OP-SCHED-01 (A#45): the answer is the job as the laser screens show it.
        api.MapPatch("/jobs/{jobId:int}/laser-schedule", async (int jobId, LaserScheduleEdit edit, ScheduleCommands commands, LaserQueries queries) =>
        {
            try
            {
                await commands.SetLaserScheduleAsync(jobId, edit);
            }
            catch (RefusedException e) when (e.Status == StatusCodes.Status409Conflict)
            {
                e.Current = await queries.JobAsync(jobId);
                throw;
            }
            return (await queries.JobAsync(jobId))!;
        });

        // OP-SCHED-02 (A#46): the answer is the task as the station screens show it.
        api.MapPatch("/tasks/{taskId:long}/schedule", async (long taskId, TaskScheduleEdit edit, ScheduleCommands commands, StationQueries queries) =>
        {
            try
            {
                await commands.SetTaskScheduleAsync(taskId, edit);
            }
            catch (RefusedException e) when (e.Status == StatusCodes.Status409Conflict)
            {
                e.Current = await queries.TaskAsync(taskId);
                throw;
            }
            return (await queries.TaskAsync(taskId))!;
        });
    }
}
