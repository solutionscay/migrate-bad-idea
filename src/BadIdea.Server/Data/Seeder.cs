using System.Globalization;
using System.Security.Cryptography;
using BadIdea.Contracts;
using BadIdea.Server.Jobs;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Data;

/// <summary>
/// Creates the database and, when it is new, loads the real FileMaker export from the seed folder in one transaction.
/// Each row that the load skips, repairs or adds goes to <see cref="LoadReport"/> and to the log, one line for each row.
/// </summary>
public class Seeder(ShopDb db, IConfiguration config, LoadReport report, ShopClock clock, ILogger<Seeder> log)
{
    private readonly string _seedDir = Path.Combine(AppContext.BaseDirectory, "seed");
    private readonly Dictionary<(string Table, string RowId), StoredFile> _files = [];

    public async Task RunAsync()
    {
        var path = db.Database.GetDbConnection().DataSource;
        log.LogInformation("Database: {Path}", path);
        switch (await SchemaCheck.CheckAsync(db, path))
        {
            case DatabaseState.Loaded:
                log.LogInformation("The database has data. No load is necessary.");
                return;
            case DatabaseState.New:
                await db.Database.EnsureCreatedAsync();
                await SchemaCheck.MarkAsync(db);
                await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL;");
                break;
        }

        // One transaction: if a row fails, the database stays empty and the next start tries again.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LoadReferenceDataAsync();
        await LoadFilesAsync();
        await LoadMasterDataAsync();
        await LoadJobsAsync();
        if (config.GetValue("Seed:DemoQueue", true))
            await AddDemoJobsAsync();
        if (config.GetValue("Seed:DemoStations", true))
            await DemoData.AddAsync(db, clock.Today); // #13: a job in Entry and work at each station
        await transaction.CommitAsync();
        log.LogInformation("Load complete: {Jobs} jobs, {Tasks} tasks, {Runs} laser runs. {Skipped} rows skipped, {Repaired} repaired, {Added} added.",
            await db.Jobs.CountAsync(), await db.SubJobTasks.CountAsync(), await db.LaserRuns.CountAsync(),
            report.Notes.Count(n => n.Action == LoadAction.Skipped), report.Notes.Count(n => n.Action == LoadAction.Repaired),
            report.Notes.Count(n => n.Action == LoadAction.Added));
    }

    // -----------------------------------------------------------------------------------------------------------
    // Reference data
    // -----------------------------------------------------------------------------------------------------------

    // BR-REF-04: the codes that the server uses (plan 04, "Protected codes").
    private static readonly string[] SystemOrderStatuses =
        [JobStates.Entry, JobStates.InQueue, JobStates.InProgress, JobStates.Completed, "Canceled"];
    private static readonly string[] SystemProcesses = ["Laser", "Brake", "Weld", "Blast", "Tap", "Finishing", "Completed"];

    private async Task LoadReferenceDataAsync()
    {
        db.AddRange(Rows("OrderStatus", r => r["StatusID"]).Select(r => new OrderStatus
        {
            StatusId = r["StatusID"], Sequence = Int(r["Sequence"])!.Value, IsSystem = SystemOrderStatuses.Contains(r["StatusID"]),
        }));
        db.AddRange(Rows("ProcessStatus", r => r["StatusID"]).Select(r => new ProcessStatus
        {
            StatusId = r["StatusID"], Sequence = Int(r["Sequence"])!.Value, IsSystem = true, // all five are in the rules
        }));
        db.AddRange(Rows("ProcessID", r => r["ProcessID"]).Select(r => new Process
        {
            ProcessId = r["ProcessID"], Sequence = Int(r["Sequence"])!.Value, KeyField = Text(r["KeyField"]), TimeTable = Text(r["TimeTable"]),
            IsSystem = SystemProcesses.Contains(r["ProcessID"]), Active = r["ProcessID"] != Process.CompletedMarker,
        }));
        db.AddRange(Rows("Shipping", r => r["ShippingID"]).Select(r => new Shipping { ShippingId = r["ShippingID"], Description = Text(r["Description"]) }));
        db.AddRange(Rows("Material", r => r["MaterialID"]).Select(r => new Material
        {
            MaterialId = r["MaterialID"], Description = Text(r["Description"]), Usage = Text(r["Usage"]), Cost = Decimal(r["Cost"]),
        }));
        db.AddRange(Rows("Welder", r => r["WelderID"]).Select(r => new Welder { WelderId = r["WelderID"] }));
        // JobInWork is empty in the export; the laser commands set it.
        db.AddRange(Rows("Laser", r => r["LaserID"]).Select(r => new Laser { LaserId = r["LaserID"] }));

        // D-19 default: the manual status changes of each screen (plan 04, order_status_transition). Not from the export.
        string[] entry = ["Canceled", "In Queue", "Entry", "On Hold", "Pending"];
        string[] queue = ["Canceled", "In Queue", "In Progress", "On Hold", "Pending"];
        db.AddRange(entry.Select(to => new OrderStatusTransition { Screen = "entry", ToStatusId = to }));
        db.AddRange(entry.Select(to => new OrderStatusTransition { Screen = "master", ToStatusId = to }));
        db.AddRange(queue.Select(to => new OrderStatusTransition { Screen = "queue", ToStatusId = to }));

        // The export has no operators: all FileMaker users share one account. These names are placeholders.
        db.AddRange(Enumerable.Range(1, 3).Select(n => new AppUser { DisplayName = $"Operator {n}", RoleCode = "OPERATOR" }));
        await db.SaveChangesAsync();
    }

    /// <summary>The container files: one stored_file row for each exported file.</summary>
    private async Task LoadFilesAsync()
    {
        foreach (var r in Read("containers_manifest"))
        {
            if (r["exported_path"] == "") continue; // the container is empty: not a row of a table
            var content = await File.ReadAllBytesAsync(Path.Combine(_seedDir, r["exported_path"]));
            if (!string.Equals(Convert.ToHexString(MD5.HashData(content)), r["md5"], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The file {r["exported_path"]} of the export is damaged: its MD5 is not the one in the manifest.");
            var file = new StoredFile
            {
                Filename = r["filename"],
                ContentType = Path.GetExtension(r["filename"]).ToLowerInvariant() switch
                {
                    ".png" => "image/png",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    _ => "application/octet-stream",
                },
                SizeBytes = content.Length,
                Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
                SourceTable = r["base_table"],
                SourceField = r["field"],
                FmRecordId = long.Parse(r["rowid"], CultureInfo.InvariantCulture),
                Content = content,
            };
            _files[(r["base_table"], r["rowid"])] = file;
            db.Add(file);
        }
        await db.SaveChangesAsync();
    }

    private long? FileOf(string table, Dictionary<string, string> row) => _files.GetValueOrDefault((table, row["ROWID"]))?.Id;

    // -----------------------------------------------------------------------------------------------------------
    // Master data
    // -----------------------------------------------------------------------------------------------------------

    private async Task LoadMasterDataAsync()
    {
        var brakeProfiles = Rows("BrakeProfiles", r => r["BrakeProfileID"]);
        db.AddRange(brakeProfiles.Select(r => new BrakeProfile
        {
            BrakeProfileId = r["BrakeProfileID"], Description = Text(r["Description"]), BrakeCost = Decimal(r["BrakeCost"]),
        }));
        var blastProfiles = Rows("BlastProfile", r => r["BlastProfileID"]);
        db.AddRange(blastProfiles.Select(r => new BlastProfile
        {
            BlastProfileId = r["BlastProfileID"], Description = Text(r["Description"]),
            BlastTime = Duration(r["BlastTime"]), BlastCost = Decimal(r["BlastCost"]),
        }));
        var weldProfiles = Rows("WeldProfile", r => r["WeldProfileID"]);
        db.AddRange(weldProfiles.Select(r => new WeldProfile { WeldProfileId = r["WeldProfileID"], Description = Text(r["Description"]) }));
        var welders = await db.Welders.Select(w => w.WelderId).ToHashSetAsync();

        // TapToolingProfile and TapToolingContainers name tooling ids that TapToolingDetail does not have.
        // The plan makes TapToolingDetail the owner of the id (OD-04-14), so the load adds a row with only the id.
        var tapDetails = Rows("TapToolingDetail", r => r["TapToolingID"]);
        db.AddRange(tapDetails.Select(r => new TapToolingDetail
        {
            TapToolingId = r["TapToolingID"], Description = Text(r["Description"]), Notes = Text(r["Notes"]),
        }));
        var tapIds = tapDetails.Select(r => r["TapToolingID"]).ToHashSet();
        var tapProfiles = Read("TapToolingProfile");
        var tapContainers = Read("TapToolingContainers");
        foreach (var id in tapProfiles.Concat(tapContainers).Select(r => r["TapToolingID"]).Where(id => id != "").Distinct())
        {
            if (!tapIds.Add(id)) continue;
            db.Add(new TapToolingDetail { TapToolingId = id });
            Note("TapToolingDetail", id, LoadAction.Added, "other rows refer to this tooling id, but TapToolingDetail has no row for it. The new row has only the id.");
        }
        await db.SaveChangesAsync();

        var brakeIds = brakeProfiles.Select(r => r["BrakeProfileID"]).ToHashSet();
        var blastIds = blastProfiles.Select(r => r["BlastProfileID"]).ToHashSet();
        var weldIds = weldProfiles.Select(r => r["WeldProfileID"]).ToHashSet();

        var products = Rows("Product", r => r["ProductID"]);
        db.AddRange(products.Select(r => new Product
        {
            ProductId = r["ProductID"],
            Description = Text(r["Description"]),
            Customer = Text(r["Customer"]),
            UnitPrice = Decimal(r["UnitPrice"]),
            UnitCost = Decimal(r["UnitCost"]),
            ImageFileId = FileOf("Product", r),
            TapTime = Decimal(r["TapTime"]),
            FinishingStatus = Text(r["FinishingStatus"]),
            FinishingNotes = Text(r["FinishingNotes"]),
            BrakeProfileId = Known("Product", r, "BrakeProfileID", brakeIds),
            BlastProfileId = Known("Product", r, "BlastProfileID", blastIds),
        }));
        // chkSubProcesses holds one process on each line (D-20). "Laser" and "Completed" are not routed steps.
        db.AddRange(products.SelectMany(r => r["chkSubProcesses"]
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(process => process is not (Process.Laser or Process.CompletedMarker))
            .Distinct()
            .Select(process => new ProductProcess { ProductId = r["ProductID"], ProcessId = process })));
        await db.SaveChangesAsync();

        var productIds = products.Select(r => r["ProductID"]).ToHashSet();
        var sheets = Rows("CutSheet", r => r["CutSheetID"]);
        db.AddRange(sheets.Select(r => new CutSheet
        {
            CutSheetId = r["CutSheetID"],
            Description = Text(r["Description"]),
            MaterialId = Text(r["MaterialID"]),
            ImageFileId = FileOf("CutSheet", r),
            CutTime = Duration(r["Cut Time"]),
            LaserCost = Decimal(r["LaserCost"]),
            Notes = Text(r["Notes"]),
        }));
        var sheetIds = sheets.Select(r => r["CutSheetID"]).ToHashSet();

        db.AddRange(Rows("ProductOnSheet", r => (r["CutSheetID"], r["ProductID"]),
                r => Missing("CutSheetID", r, sheetIds) ?? Missing("ProductID", r, productIds))
            .Select(r => new ProductOnSheet { CutSheetId = r["CutSheetID"], ProductId = r["ProductID"], Quantity = Int(r["Quantity"]) }));
        var lasers = await db.Lasers.Select(l => l.LaserId).ToHashSetAsync();
        db.AddRange(Rows("CutSheetFilesForSheets", r => (r["CutSheetID"], r["LaserID"]),
                r => Missing("CutSheetID", r, sheetIds) ?? Missing("LaserID", r, lasers))
            .Select(r => new CutSheetFile { LaserId = r["LaserID"], CutSheetId = r["CutSheetID"], CutSheetFileId = r["CutSheetFileID"] }));

        db.AddRange(AllRows("BrakeContainers", r => Missing("BrakeProfileID", r, brakeIds)).Select(r => new BrakeContainer
        {
            BrakeProfileId = r["BrakeProfileID"], Step = Int(r["Step"]), Description = Text(r["Description"]),
            BrakeContainerFileId = FileOf("BrakeContainers", r), FmRecordId = RowId(r),
        }));
        db.AddRange(AllRows("FinishingContainers", r => Missing("ProductID", r, productIds)).Select(r => new FinishingContainer
        {
            ProductId = r["ProductID"], ContainerFileId = FileOf("FinishingContainers", r), FmRecordId = RowId(r),
        }));
        db.AddRange(Rows("WeldProfilesForProduct", r => (r["ProductID"], r["WeldProfileID"]),
                r => Missing("ProductID", r, productIds) ?? Missing("WeldProfileID", r, weldIds))
            .Select(r => new WeldProfileForProduct { ProductId = r["ProductID"], WeldProfileId = r["WeldProfileID"], Sequence = Int(r["Sequence"]) }));
        db.AddRange(AllRows("WeldProfileSpecs", r => Missing("WeldProfileID", r, weldIds) ?? Missing("WelderID", r, welders))
            .Select(r => new WeldProfileSpec
            {
                WeldProfileId = r["WeldProfileID"], WelderId = Text(r["WelderID"]), Amperage = Decimal(r["Amperage"]),
                Wire = Text(r["Wire"]), Gas = Text(r["Gas"]), FmRecordId = RowId(r),
            }));
        db.AddRange(AllRows("WeldContainers", r => Missing("WeldProfileID", r, weldIds)).Select(r => new WeldContainer
        {
            WeldProfileId = r["WeldProfileID"], ImageFileId = FileOf("WeldContainers", r), FmRecordId = RowId(r),
        }));
        db.AddRange(Rows("TapToolingProfile", r => (r["ProductID"], r["TapToolingID"]),
                r => Missing("ProductID", r, productIds) ?? Missing("TapToolingID", r, tapIds))
            .Select(r => new TapToolingProfile { ProductId = r["ProductID"], TapToolingId = r["TapToolingID"], Sequence = Int(r["Sequence"]) }));
        db.AddRange(AllRows("TapToolingContainers", r => Missing("TapToolingID", r, tapIds)).Select(r => new TapToolingContainer
        {
            TapToolingId = r["TapToolingID"], ImageFileId = FileOf("TapToolingContainers", r), FmRecordId = RowId(r),
        }));
        await db.SaveChangesAsync();
    }

    // -----------------------------------------------------------------------------------------------------------
    // Jobs, lines, tasks and times
    // -----------------------------------------------------------------------------------------------------------

    private async Task LoadJobsAsync()
    {
        var jobs = Rows("Job", r => r["JobID"]).Select(r => new Job
        {
            JobId = Int(r["JobID"])!.Value,
            ProductId = Text(r["ProductID"]),
            QuantityOrdered = Int(r["QuantityOrdered"]),
            Customer = Text(r["Customer"]),
            Description = Text(r["Description"]),
            JobStatusId = Text(r["JobStatusID"]),
            DueDate = Date(r["DueDate"]),
            StartDate = Date(r["StartDate"]),
            Priority = Int(r["Priority"]),
            ShippingId = Text(r["ShippingID"]),
            CutSheetId = Text(r["CutSheetID"]),
            LaserId = Text(r["LaserID"]),
            LaserScheduleDate = Date(r["LaserScheduleDate"]),
        }).ToList();
        db.AddRange(jobs);
        var lines = Rows("SubJob", r => (r["JobID"], r["ProductID"])).Select(r => new SubJob
        {
            JobId = Int(r["JobID"])!.Value,
            ProductId = r["ProductID"],
            PartQuantity = Int(r["PartQuantity"]),
            SheetQuantity = Int(r["SheetQuantity"]),
            PartsShipped = Int(r["PartsShipped"]),
        }).ToList();
        db.AddRange(lines);

        // BR-STATION-08: the "Completed" pseudo-task of FileMaker is not carried over. In FileMaker it became Ready when
        // the last real task of the line was complete, so a line whose pseudo-task is Ready or Completed is complete.
        var completeLines = new HashSet<(int, string)>();
        var tasks = Rows("SubJobTask", r => (r["JobID"], r["ProductID"], r["ProcessID"]), r =>
        {
            if (r["ProcessID"] != Process.CompletedMarker) return null;
            var complete = r["TaskStatusID"] is TaskStates.Ready or TaskStates.Completed;
            if (complete) completeLines.Add((Int(r["JobID"])!.Value, r["ProductID"]));
            return $"the \"Completed\" pseudo-task is not carried over (BR-STATION-08). Its status is \"{r["TaskStatusID"]}\", " +
                (complete ? "so the line gets a completion time." : "so the line is not complete.");
        });
        db.AddRange(tasks.Select(r => new SubJobTask
        {
            JobId = Int(r["JobID"])!.Value,
            ProductId = r["ProductID"],
            ProcessId = r["ProcessID"],
            ProcessSequence = Int(r["ProcessSequence"])!.Value,
            TaskStatusId = r["TaskStatusID"],
            StatusSequence = Int(r["StatusSequence"])!.Value,
            ScheduleDate = Date(r["ScheduleDate"]),
        }));

        // The plan permits one open time entry for each task (OD-04-26): a second open row is skipped for review.
        var taskKeys = tasks.Select(r => (r["JobID"], r["ProductID"], r["ProcessID"])).ToHashSet();
        var openTasks = new HashSet<(string, string, string)>();
        db.AddRange(AllRows("TaskTimes", r =>
                !taskKeys.Contains((r["JobID"], r["ProductID"], r["ProcessID"]))
                    ? $"job {r["JobID"]} has no {r["ProcessID"]} task for product {r["ProductID"]}."
                    : r["timeStop"] == "" && !openTasks.Add((r["JobID"], r["ProductID"], r["ProcessID"]))
                        ? "the task has a different open time entry. The plan permits one."
                        : null)
            .Select(r => new TaskTime
            {
                JobId = Int(r["JobID"])!.Value, ProcessId = r["ProcessID"], ProductId = r["ProductID"],
                TimeStart = Time(r["timeStart"])!.Value, TimeStop = Time(r["timeStop"]), Quantity = Int(r["Quantity"]),
                FmRecordId = RowId(r),
            }));

        // The export has no completion time: a complete line gets the last stop time of its tasks, or the time of the load.
        var now = DateTime.UtcNow;
        var times = db.ChangeTracker.Entries<TaskTime>().Select(e => e.Entity).ToList();
        foreach (var line in lines.Where(l => completeLines.Contains((l.JobId, l.ProductId))))
            line.CompletedAt = times.Where(t => t.JobId == line.JobId && t.ProductId == line.ProductId && t.TimeStop != null)
                .Max(t => t.TimeStop) ?? now;
        await db.SaveChangesAsync();

        // An old run has no laser or file of its own. The load copies the current values of its job (plan 03 and 04,
        // laser_task_times): that is a repair, so each row gets a line in the report.
        var files = await db.CutSheetFiles.ToDictionaryAsync(f => (f.CutSheetId, f.LaserId), f => f.CutSheetFileId);
        var byId = jobs.ToDictionary(j => j.JobId);
        db.AddRange(AllRows("LaserTaskTimes", r => byId.ContainsKey(Int(r["JobID"])!.Value) ? null : $"job {r["JobID"]} does not exist.")
            .Select(r =>
            {
                var job = byId[Int(r["JobID"])!.Value];
                var file = files.GetValueOrDefault((job.CutSheetId ?? "", job.LaserId ?? ""));
                Note("LaserTaskTimes", r["ROWID"], LoadAction.Repaired,
                    $"the run has no laser, cut sheet or program file; it gets those of job {job.JobId} " +
                    $"({job.LaserId ?? "no laser"}, {job.CutSheetId ?? "no cut sheet"}, {file ?? "no file"}).");
                return new LaserRunRow
                {
                    JobId = job.JobId,
                    TimeStart = Time(r["timeStart"])!.Value,
                    TimeStop = Time(r["timeStop"]),
                    LaserId = job.LaserId,
                    CutSheetId = job.CutSheetId,
                    CutSheetFileId = file,
                    FmRecordId = RowId(r),
                };
            }));
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// In the export, the laser step of each released job is complete, so the real laser queue is empty.
    /// This method repeats six of the real jobs as new jobs and releases them with the release code of Job Entry
    /// (<see cref="JobRelease"/>), so that there is work to do.
    /// </summary>
    private async Task AddDemoJobsAsync()
    {
        int[] sources = [1006, 1008, 1009, 1010, 1014, 1015];
        var today = clock.Today; // the shop's day (#11), not the UTC date
        var nextJobId = await db.Jobs.MaxAsync(j => j.JobId) + 1; // 1018, the next serial value in FileMaker

        foreach (var sourceId in sources)
        {
            var source = await db.Jobs.SingleAsync(j => j.JobId == sourceId);
            var job = new Job
            {
                JobId = nextJobId++,
                ProductId = source.ProductId,
                QuantityOrdered = source.QuantityOrdered,
                Customer = source.Customer,
                Description = $"Repeat of job {sourceId}",
                JobStatusId = JobStates.Entry,
                StartDate = today,
                DueDate = today.AddDays(source.DueDate!.Value.DayNumber - source.StartDate!.Value.DayNumber),
                Priority = source.Priority,
                ShippingId = source.ShippingId,
                CutSheetId = source.CutSheetId,
                LaserId = source.LaserId,
                LaserScheduleDate = today,
            };
            db.Add(job); // saved with its lines: a new job has version 1
            await JobRelease.ReleaseAsync(db, job);
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Rows and values
    // -----------------------------------------------------------------------------------------------------------

    private List<Dictionary<string, string>> Read(string table) => Csv.Read(Path.Combine(_seedDir, table + ".csv"));

    /// <summary>
    /// The rows of an export file that the load keeps. A row is skipped when all its fields are empty, when its key is
    /// empty or the same as the key of an earlier row (the plan makes the keys unique; the first row wins), or when
    /// <paramref name="skip"/> gives a reason.
    /// </summary>
    private List<Dictionary<string, string>> Rows<TKey>(string table, Func<Dictionary<string, string>, TKey>? key,
        Func<Dictionary<string, string>, string?>? skip = null)
    {
        var rows = Read(table);
        report.Read(table, rows.Count);
        var seen = new HashSet<TKey>();
        var kept = new List<Dictionary<string, string>>();
        foreach (var row in rows)
        {
            var reason = IsEmpty(row) ? "all its fields are empty."
                : key is not null && KeyText(key(row)) is var keyText && keyText.Split('|').Any(part => part == "") ? $"its key ({keyText}) is empty."
                : key is not null && !seen.Add(key(row)) ? $"its key ({KeyText(key(row))}) is the same as the key of an earlier row. The first row is kept."
                : skip?.Invoke(row);
            if (reason is null) kept.Add(row);
            else Note(table, row["ROWID"], LoadAction.Skipped, reason);
        }
        return kept;
    }

    /// <summary>The rows of an export file that has no key.</summary>
    private List<Dictionary<string, string>> AllRows(string table, Func<Dictionary<string, string>, string?>? skip = null) =>
        Rows<string>(table, key: null, skip);

    private static bool IsEmpty(Dictionary<string, string> row) =>
        row.Where(f => f.Key is not ("ROWID" or "ROWMODID")).All(f => f.Value == "");

    private static string KeyText<TKey>(TKey key) => key switch
    {
        string text => text,
        System.Runtime.CompilerServices.ITuple tuple => string.Join("|", Enumerable.Range(0, tuple.Length).Select(i => tuple[i])),
        _ => key?.ToString() ?? "",
    };

    private static string? Missing(string field, Dictionary<string, string> row, HashSet<string> known) =>
        row[field] == "" || known.Contains(row[field]) ? null : $"its {field} \"{row[field]}\" is not in the export.";

    /// <summary>A reference to a row that the export does not have is removed, so that the row itself can load.</summary>
    private string? Known(string table, Dictionary<string, string> row, string field, HashSet<string> known)
    {
        if (Missing(field, row, known) is not { } reason) return Text(row[field]);
        Note(table, row["ROWID"], LoadAction.Repaired, reason + " The load leaves the field empty.");
        return null;
    }

    private void Note(string table, string rowId, LoadAction action, string reason)
    {
        report.Add(new LoadNote(table, rowId, action, reason));
        log.LogWarning("Load {Table} row {RowId}: {Action}, because {Reason}", table, rowId, action.ToString().ToLowerInvariant(), reason);
    }

    private static long RowId(Dictionary<string, string> row) => long.Parse(row["ROWID"], CultureInfo.InvariantCulture);
    private static string? Text(string value) => value == "" ? null : value;
    private static int? Int(string value) => value == "" ? null : int.Parse(value, CultureInfo.InvariantCulture);
    private static decimal? Decimal(string value) => value == "" ? null : decimal.Parse(value, CultureInfo.InvariantCulture);
    private static DateOnly? Date(string value) => value == "" ? null : DateOnly.Parse(value, CultureInfo.InvariantCulture);
    private static TimeSpan? Duration(string value) => value == "" ? null : TimeSpan.Parse(value, CultureInfo.InvariantCulture);

    /// <summary>The export has no time zone and D-46 is open, so the time is read as UTC. Durations are correct in any case.</summary>
    private static DateTime? Time(string value) => value == ""
        ? null
        : DateTime.SpecifyKind(DateTime.Parse(value, CultureInfo.InvariantCulture), DateTimeKind.Utc);
}
