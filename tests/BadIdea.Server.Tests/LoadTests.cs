using BadIdea.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BadIdea.Server.Tests;

/// <summary>The first start: the tables of all demo screens, the load of the export and its report.</summary>
public sealed class LoadTests : IDisposable
{
    // Without the demo jobs, so that each table has exactly the rows of the export.
    private readonly TestHost _server = new(("Seed:DemoQueue", "false"));

    public void Dispose() => _server.Dispose();

    /// <summary>Each export file, and the table that it goes to.</summary>
    private static readonly Dictionary<string, Func<ShopDb, int>> Tables = new()
    {
        ["OrderStatus"] = db => db.OrderStatuses.Count(),
        ["ProcessStatus"] = db => db.ProcessStatuses.Count(),
        ["ProcessID"] = db => db.Processes.Count(),
        ["Shipping"] = db => db.Shippings.Count(),
        ["Material"] = db => db.Materials.Count(),
        ["Welder"] = db => db.Welders.Count(),
        ["Laser"] = db => db.Lasers.Count(),
        ["BrakeProfiles"] = db => db.BrakeProfiles.Count(),
        ["BlastProfile"] = db => db.BlastProfiles.Count(),
        ["WeldProfile"] = db => db.WeldProfiles.Count(),
        ["TapToolingDetail"] = db => db.TapToolingDetails.Count(),
        ["Product"] = db => db.Products.Count(),
        ["CutSheet"] = db => db.CutSheets.Count(),
        ["ProductOnSheet"] = db => db.ProductsOnSheets.Count(),
        ["CutSheetFilesForSheets"] = db => db.CutSheetFiles.Count(),
        ["BrakeContainers"] = db => db.BrakeContainers.Count(),
        ["FinishingContainers"] = db => db.FinishingContainers.Count(),
        ["WeldProfilesForProduct"] = db => db.WeldProfilesForProducts.Count(),
        ["WeldProfileSpecs"] = db => db.WeldProfileSpecs.Count(),
        ["WeldContainers"] = db => db.WeldContainers.Count(),
        ["TapToolingProfile"] = db => db.TapToolingProfiles.Count(),
        ["TapToolingContainers"] = db => db.TapToolingContainers.Count(),
        ["Job"] = db => db.Jobs.Count(),
        ["SubJob"] = db => db.SubJobs.Count(),
        ["SubJobTask"] = db => db.SubJobTasks.Count(),
        ["TaskTimes"] = db => db.TaskTimes.Count(),
        ["LaserTaskTimes"] = db => db.LaserRuns.Count(),
    };

    [Fact]
    public async Task Each_table_has_the_row_count_of_the_export_and_each_difference_is_explained()
    {
        await _server.Http.GetAsync("/health"); // starts the server: the first start loads the export
        var report = _server.Services.GetRequiredService<LoadReport>();

        // The export counts its own rows in manifest.csv. The load read the same number.
        var exported = ExportManifestCounts();
        foreach (var (table, count) in Tables)
        {
            Assert.Equal((table, exported[table]), (table, report.ExportRows[table]));
            Assert.Equal((table, report.ExpectedRows(table)), (table, _server.Scoped(count)));
        }

        // The known cases, and no others.
        var notes = report.Notes.GroupBy(n => (n.Table, n.Action)).ToDictionary(g => g.Key, g => g.ToList());
        Assert.Equal(
            [
                ("BlastProfile", LoadAction.Skipped, 4),
                ("BrakeProfiles", LoadAction.Skipped, 14),
                ("CutSheet", LoadAction.Skipped, 1),
                ("LaserTaskTimes", LoadAction.Repaired, 13),
                ("ProductOnSheet", LoadAction.Skipped, 3),
                ("SubJobTask", LoadAction.Skipped, 31),
                ("TapToolingDetail", LoadAction.Added, 2),
            ],
            notes.Select(n => (n.Key.Table, n.Key.Action, n.Value.Count)).Order());
        Assert.All(notes[("BrakeProfiles", LoadAction.Skipped)], n => Assert.Equal("all its fields are empty.", n.Reason));
        Assert.All(notes[("BlastProfile", LoadAction.Skipped)], n => Assert.Equal("all its fields are empty.", n.Reason));
        Assert.Contains("HR316-15X28-BOTHNDL", Assert.Single(notes[("CutSheet", LoadAction.Skipped)]).Reason);
        Assert.Equal(["436", "438", "451"], notes[("ProductOnSheet", LoadAction.Skipped)].Select(n => n.RowId).Order());
        Assert.Equal(["TapProfile1", "TapProfile3"], notes[("TapToolingDetail", LoadAction.Added)].Select(n => n.RowId).Order());

        // One log line for each skipped, repaired or added row.
        var lines = _server.Log.Where(line => line.StartsWith("Load ") && line.Contains(" row ")).ToList();
        Assert.Equal(report.Notes.Count, lines.Count);
        Assert.Contains(lines, line => line.StartsWith("Load BrakeProfiles row 36: skipped, because all its fields are empty."));
    }

    /// <summary>
    /// #9: the load removes the "Completed" pseudo-tasks (BR-STATION-08). A line whose pseudo-task was Ready or Completed
    /// gets sub_job.completed_at. Jobs 1008 and 1012 have only complete lines, but they keep the status of the export.
    /// </summary>
    [Fact]
    public async Task The_load_removes_the_Completed_pseudo_tasks_and_completes_their_lines()
    {
        await _server.Http.GetAsync("/health");
        var report = _server.Services.GetRequiredService<LoadReport>();
        var skipped = report.Notes.Where(n => n.Table == "SubJobTask").ToList();
        Assert.All(skipped, n => Assert.StartsWith("the \"Completed\" pseudo-task is not carried over", n.Reason));
        Assert.Equal(15, skipped.Count(n => n.Reason.EndsWith("so the line gets a completion time.")));

        await _server.WithDbAsync(async db =>
        {
            Assert.False(await db.SubJobTasks.AnyAsync(t => t.ProcessId == Process.CompletedMarker));
            var lines = await db.SubJobs.ToListAsync();
            Assert.Equal(
                ["1006 KC0012", "1006 KC0016", "1007 KC0016", "1008 BRENT", "1008 BRENT2", "1008 KC0016", "1009 BRENT2", "1009 KC0016",
                 "1010 BRENT2", "1010 KC0016", "1011 FTSPATHOLE", "1012 BRENT2", "1012 FTSPATHOLE", "1013 FTSPATHOLE", "1014 KC0012"],
                lines.Where(l => l.CompletedAt != null).Select(l => $"{l.JobId} {l.ProductId}").Order(StringComparer.Ordinal));
            // A complete line has no open task; each line that is not complete has one.
            var open = await db.SubJobTasks.Where(t => t.TaskStatusId == "Ready" || t.TaskStatusId == "In Work" || t.TaskStatusId == "Paused")
                .Select(t => new { t.JobId, t.ProductId }).ToListAsync();
            Assert.All(lines, l => Assert.Equal(l.CompletedAt is null, open.Contains(new { l.JobId, l.ProductId })));
            // The time is the last stop of the tasks of the line.
            var line = lines.Single(l => l is { JobId: 1008, ProductId: "BRENT" });
            Assert.Equal(await db.TaskTimes.Where(t => t.JobId == 1008 && t.ProductId == "BRENT").MaxAsync(t => t.TimeStop), line.CompletedAt);

            Assert.Equal(["In Progress", "In Progress"],
                await db.Jobs.Where(j => j.JobId == 1008 || j.JobId == 1012).Select(j => j.JobStatusId).ToListAsync());
            Assert.All(lines.Where(l => l.JobId is 1008 or 1012), l => Assert.NotNull(l.CompletedAt));
        });
    }

    [Fact]
    public async Task The_added_tooling_rows_have_only_the_id_and_the_rows_that_refer_to_them_load()
    {
        await _server.Http.GetAsync("/health");
        await _server.WithDbAsync(async db =>
        {
            var added = await db.TapToolingDetails.Where(t => t.TapToolingId != "TapProfile2").OrderBy(t => t.TapToolingId).ToListAsync();
            Assert.Equal(["TapProfile1", "TapProfile3"], added.Select(t => t.TapToolingId));
            Assert.All(added, t => Assert.Equal((null, null), (t.Description, t.Notes)));
            Assert.Equal(4, await db.TapToolingContainers.CountAsync(c => c.ImageFileId != null));
            Assert.Contains(await db.TapToolingProfiles.ToListAsync(), p => p.TapToolingId == "TapProfile3");
        });
    }

    [Fact]
    public async Task All_container_images_load_with_their_table_and_the_product_columns_are_filled()
    {
        await _server.Http.GetAsync("/health");
        await _server.WithDbAsync(async db =>
        {
            var files = await db.StoredFiles.Select(f => new { f.SourceTable, f.SizeBytes, f.Sha256, Length = f.Content.Length }).ToListAsync();
            Assert.Equal(
                [("BrakeContainers", 7), ("CutSheet", 4), ("FinishingContainers", 3), ("Product", 2), ("TapToolingContainers", 4), ("WeldContainers", 6)],
                files.GroupBy(f => f.SourceTable!).Select(g => (g.Key, g.Count())).Order());
            Assert.All(files, f => Assert.Equal((f.Length, 64), (checked((int)f.SizeBytes), f.Sha256!.Length)));
            Assert.Equal(7, await db.BrakeContainers.CountAsync(c => c.BrakeContainerFileId != null));
            Assert.Equal(3, await db.FinishingContainers.CountAsync(c => c.ContainerFileId != null));
            Assert.Equal(6, await db.WeldContainers.CountAsync(c => c.ImageFileId != null));

            var brent2 = await db.Products.SingleAsync(p => p.ProductId == "BRENT2");
            Assert.Equal(("Brake Profile 2", "BlastProfile2", "Finishing notes for part BRENT2"),
                (brent2.BrakeProfileId, brent2.BlastProfileId, brent2.FinishingNotes));
            Assert.NotNull(brent2.ImageFileId);
            Assert.Equal(TimeSpan.FromHours(18), (await db.BlastProfiles.SingleAsync(b => b.BlastProfileId == "BlastProfile2")).BlastTime);
            Assert.Equal(1.6m, (await db.Materials.SingleAsync(m => m.MaterialId == "Material2")).Cost);
            Assert.Equal(50, await db.TaskTimes.CountAsync(t => t.TimeStop != null));
            Assert.Equal(15, await db.OrderStatusTransitions.CountAsync());
        });
    }

    [Fact]
    public async Task A_job_with_priority_4_is_refused_by_the_database()
    {
        await _server.Http.GetAsync("/health");
        await _server.WithDbAsync(async db =>
        {
            var job = await db.Jobs.FirstAsync();
            job.Priority = 3;
            await db.SaveChangesAsync();

            job.Priority = 4;
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Contains("job_priority_ck", error.InnerException!.Message);
            db.ChangeTracker.Clear();
            Assert.Equal(3, (await db.Jobs.SingleAsync(j => j.Id == job.Id)).Priority);
            Assert.Equal(0, await db.Jobs.CountAsync(j => j.Priority < 1 || j.Priority > 3));
        });
    }

    /// <summary>Plan 04: these tables get row_version. Not here: app_user is the only table of sign-in the demo has.</summary>
    private static readonly string[] VersionedTables =
    [
        "app_user", "order_status", "process_status", "process_id", "shipping", "material", "welder", "laser",
        "brake_profiles", "blast_profile", "weld_profile", "tap_tooling_detail", "product", "cut_sheet", "product_on_sheet",
        "cut_sheet_files_for_sheets", "brake_containers", "finishing_containers", "weld_profiles_for_product",
        "weld_profile_specs", "weld_containers", "tap_tooling_profile", "tap_tooling_containers", "job", "sub_job",
        "sub_job_task", "task_times", "laser_task_times",
    ];

    [Fact]
    public async Task Each_table_that_a_screen_edits_has_row_version_and_an_update_adds_one()
    {
        await _server.Http.GetAsync("/health");
        await _server.WithDbAsync(async db =>
        {
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            await connection.OpenAsync();
            foreach (var table in VersionedTables)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = $"SELECT count(*) FROM pragma_table_info('{table}') WHERE name = 'row_version' AND \"notnull\" = 1";
                Assert.Equal((table, 1L), (table, (long)(await command.ExecuteScalarAsync())!));
                var entity = db.Model.GetEntityTypes().Single(e => e.GetTableName() == table);
                Assert.True(entity.FindProperty(nameof(VersionedRow.RowVersion))!.IsConcurrencyToken, table);
            }

            var product = await db.Products.SingleAsync(p => p.ProductId == "BRENT");
            var sheet = await db.ProductsOnSheets.FirstAsync();
            Assert.Equal((1, 1), (product.RowVersion, sheet.RowVersion));
            product.Description += " (changed)";
            sheet.Quantity += 1;
            await db.SaveChangesAsync();
            Assert.Equal((2, 2), (product.RowVersion, sheet.RowVersion));
        });
    }

    private static Dictionary<string, int> ExportManifestCounts()
    {
        var path = Path.Combine(TestHost.RepositoryFolder, "filemaker-source", "exports", "2026-12-09_082427", "manifest.csv");
        return Csv.Read(path)
            .Where(r => r["section"] == "table" && r["name"] == "record_count" && r["value"] != "")
            .ToDictionary(r => r["base_table"], r => int.Parse(r["value"]));
    }
}

/// <summary>The demo has no migrations: a database of an older version stops the server with the steps to reset it.</summary>
public class SchemaTests
{
    [Theory]
    [InlineData(0)] // a database of the version before this check: tables, no version
    [InlineData(1)]
    public void A_database_with_an_old_schema_stops_the_server_and_tells_how_to_reset_the_demo_data(int version)
    {
        var folder = Directory.CreateTempSubdirectory("badidea-test-").FullName;
        var path = Path.Combine(folder, "test.db");
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"CREATE TABLE order_status (id INTEGER PRIMARY KEY, status_id TEXT); INSERT INTO order_status VALUES (1, 'Entry'); PRAGMA user_version = {version};";
            command.ExecuteNonQuery();
        }

        try
        {
            using var server = new TestHost(folder);
            Assert.ThrowsAny<Exception>(() => server.Http);
            CheckRefusal(server, path, version);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void CheckRefusal(TestHost server, string path, int version)
    {
        var line = Assert.Single(server.Log, l => l.StartsWith("The server does not start."));
        Assert.Contains($"has the schema version {version}, but this server needs version {SchemaCheck.Version}", line);
        Assert.Contains("delete the database file", line);
        Assert.Contains("test.db-wal", line);
        // The file is not changed: the person decides.
        using var check = new SqliteConnection($"Data Source={path};Mode=ReadOnly");
        check.Open();
        using var count = check.CreateCommand();
        count.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table'";
        Assert.Equal(1L, (long)count.ExecuteScalar()!);
    }

    [Fact]
    public async Task A_database_of_this_version_starts_again_with_its_data_and_no_new_load()
    {
        var folder = Directory.CreateTempSubdirectory("badidea-test-").FullName;
        try
        {
            using (var first = new TestHost(folder))
            {
                await first.Http.GetAsync("/health");
                await first.WithDbAsync(async db =>
                {
                    (await db.Jobs.SingleAsync(j => j.JobId == 1006)).Description = "Changed in the demo";
                    await db.SaveChangesAsync();
                });
            }

            using var second = new TestHost(folder);
            await second.Http.GetAsync("/health");
            Assert.Contains("The database has data. No load is necessary.", second.Log);
            Assert.Equal("Changed in the demo", second.Scoped(db => db.Jobs.Single(j => j.JobId == 1006).Description!));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, recursive: true);
        }
    }
}
