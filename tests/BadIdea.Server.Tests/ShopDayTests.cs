using System.Net.Http.Json;
using BadIdea.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>
/// The shop's day (#11): the dates that the server sets for "today" are days in the shop's time zone, not in UTC. At
/// 02:00 UTC on December 20 it is still December 19 in Chicago and already December 20 in Tokyo.
/// </summary>
public class ShopDayTests
{
    private static readonly DateTimeOffset Moment = new(2026, 12, 20, 2, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("America/Chicago", 19)]
    [InlineData("Asia/Tokyo", 20)]
    public async Task The_demo_work_and_new_jobs_are_on_the_shop_day_and_the_schedules_show_it(string zone, int day)
    {
        var today = new DateOnly(2026, 12, day);
        using var server = Host(("Shop:TimeZone", zone), ("Seed:DemoStations", "true"));

        var shop = await server.Http.GetFromJsonAsync<ShopDay>("/api/v1/shop/day", ApiJson.Options);
        Assert.Equal(new ShopDay(today, zone), shop);

        // The first start: the laser demo jobs and the station demo work are scheduled for the shop's today, and the
        // two scheduling screens show work on that day.
        foreach (var laser in new[] { "Ventis 1", "Ventis 2" })
        {
            var laserDay = await server.Http.GetFromJsonAsync<ScheduleDay>($"/api/v1/schedule/laser?date={today:yyyy-MM-dd}&laser_id={Uri.EscapeDataString(laser)}", ApiJson.Options);
            Assert.NotEmpty(laserDay!.Items);
        }
        foreach (var station in Stations.All)
        {
            var stationDay = await server.Http.GetFromJsonAsync<ScheduleDay>($"/api/v1/schedule/stations/{Stations.Key(station)}?date={today:yyyy-MM-dd}", ApiJson.Options);
            Assert.True(stationDay!.Items.Count > 0, $"{station} has work on {today}.");
        }

        // A new job starts on the shop's today.
        var created = await server.Http.PostAsJsonAsync("/api/v1/jobs", new JobFields(), ApiJson.Options);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        Assert.Equal(today, server.Scoped(db => db.Jobs.OrderByDescending(j => j.JobId).First().StartDate ?? default));
    }

    [Fact]
    public void Without_the_setting_the_shop_day_is_the_day_of_the_server_computer()
    {
        using var server = Host();
        var clock = server.Services.GetRequiredService<ShopClock>();
        Assert.Same(TimeZoneInfo.Local, clock.Zone);
        Assert.Equal(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Moment, TimeZoneInfo.Local).DateTime), clock.Today);
    }

    [Fact]
    public void A_wrong_time_zone_stops_the_start_with_its_name()
    {
        using var server = Host(("Shop:TimeZone", "Mars/Olympus"));
        var error = Assert.ThrowsAny<Exception>(() => server.Http);
        Assert.Contains("Mars/Olympus", error.ToString());
    }

    private static TestHost Host(params (string Key, string Value)[] settings) =>
        new(folder: null, host => host.ConfigureServices(s => s.AddSingleton<TimeProvider>(new FixedTime(Moment))), settings);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
