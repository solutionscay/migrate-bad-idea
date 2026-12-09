using System.Globalization;
using BadIdea.Contracts;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Data;

/// <summary>Creates the database and, when it is empty, loads the real FileMaker export from the seed folder.</summary>
public class Seeder(ShopDb db, IConfiguration config, ILogger<Seeder> log)
{
    private readonly string _seedDir = Path.Combine(AppContext.BaseDirectory, "seed");

    public async Task RunAsync()
    {
        log.LogInformation("Database: {Path}", db.Database.GetDbConnection().DataSource);
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL;");
        if (await db.OrderStatuses.AnyAsync())
        {
            log.LogInformation("The database has data. No seed is necessary.");
            return;
        }

        // One transaction: if a row fails, the database stays empty and the next start tries again.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LoadReferenceDataAsync();
        await LoadJobsAsync();
        if (config.GetValue("Seed:DemoQueue", true))
            await AddDemoJobsAsync();
        await transaction.CommitAsync();
        log.LogInformation("Seed complete: {Jobs} jobs, {Tasks} tasks, {Runs} laser runs.",
            await db.Jobs.CountAsync(), await db.SubJobTasks.CountAsync(), await db.LaserRuns.CountAsync());
    }

    private async Task LoadReferenceDataAsync()
    {
        db.AddRange(Read("OrderStatus").Select(r => new OrderStatus { StatusId = r["StatusID"], Sequence = Int(r["Sequence"])!.Value }));
        db.AddRange(Read("ProcessStatus").Select(r => new ProcessStatus { StatusId = r["StatusID"], Sequence = Int(r["Sequence"])!.Value }));
        db.AddRange(Read("ProcessID").Select(r => new Process { ProcessId = r["ProcessID"], Sequence = Int(r["Sequence"])!.Value }));
        db.AddRange(Read("Shipping").Select(r => new Shipping { ShippingId = r["ShippingID"], Description = Text(r["Description"]) }));
        db.AddRange(Read("Material").Select(r => new Material { MaterialId = r["MaterialID"], Description = Text(r["Description"]) }));
        db.AddRange(Read("Laser").Select(r => new Laser { LaserId = r["LaserID"] }));

        // The export has no operators: all FileMaker users share one account. These names are placeholders.
        db.AddRange(Enumerable.Range(1, 3).Select(n => new AppUser { DisplayName = $"Operator {n}", RoleCode = "OPERATOR" }));

        var products = Distinct("Product", r => r["ProductID"]);
        db.AddRange(products.Select(r => new Product { ProductId = r["ProductID"], Description = Text(r["Description"]) }));
        // chkSubProcesses holds one process on each line (D-20). "Completed" is not a real process.
        db.AddRange(products.SelectMany(r => r["chkSubProcesses"]
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(process => process is not (Process.Laser or Process.CompletedMarker))
            .Distinct()
            .Select(process => new ProductProcess { ProductId = r["ProductID"], ProcessId = process })));

        var images = Read("containers_manifest")
            .Where(r => r["base_table"] == "CutSheet" && r["exported_path"] != "")
            .ToDictionary(r => r["key_value"], r => new StoredFile
            {
                Filename = r["filename"],
                ContentType = "image/png",
                Content = File.ReadAllBytes(Path.Combine(_seedDir, r["exported_path"])),
            });
        db.AddRange(images.Values);
        await db.SaveChangesAsync();

        var sheets = Distinct("CutSheet", r => r["CutSheetID"]);
        db.AddRange(sheets.Select(r => new CutSheet
        {
            CutSheetId = r["CutSheetID"],
            Description = Text(r["Description"]),
            MaterialId = Text(r["MaterialID"]),
            Notes = Text(r["Notes"]),
            ImageFileId = images.GetValueOrDefault(r["CutSheetID"])?.Id,
        }));

        var productIds = products.Select(r => r["ProductID"]).ToHashSet();
        var sheetIds = sheets.Select(r => r["CutSheetID"]).ToHashSet();
        var parts = Distinct("ProductOnSheet", r => (r["CutSheetID"], r["ProductID"]));
        var known = parts.Where(r => productIds.Contains(r["ProductID"]) && sheetIds.Contains(r["CutSheetID"])).ToList();
        if (known.Count < parts.Count)
            log.LogWarning("ProductOnSheet: skipped {Count} rows that refer to a missing product or cut sheet.", parts.Count - known.Count);
        db.AddRange(known.Select(r => new ProductOnSheet
        {
            CutSheetId = r["CutSheetID"], ProductId = r["ProductID"], Quantity = Int(r["Quantity"]),
        }));
        db.AddRange(Read("CutSheetFilesForSheets").Select(r => new CutSheetFile
        {
            LaserId = r["LaserID"], CutSheetId = r["CutSheetID"], CutSheetFileId = r["CutSheetFileID"],
        }));
        await db.SaveChangesAsync();
    }

    private async Task LoadJobsAsync()
    {
        var jobs = Read("Job").Select(r => new Job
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
        db.AddRange(Read("SubJob").Select(r => new SubJob
        {
            JobId = Int(r["JobID"])!.Value,
            ProductId = r["ProductID"],
            PartQuantity = Int(r["PartQuantity"]),
            SheetQuantity = Int(r["SheetQuantity"]),
            PartsShipped = Int(r["PartsShipped"]),
        }));
        db.AddRange(Read("SubJobTask").Select(r => new SubJobTask
        {
            JobId = Int(r["JobID"])!.Value,
            ProductId = r["ProductID"],
            ProcessId = r["ProcessID"],
            ProcessSequence = Int(r["ProcessSequence"])!.Value,
            TaskStatusId = r["TaskStatusID"],
            StatusSequence = Int(r["StatusSequence"])!.Value,
            ScheduleDate = Date(r["ScheduleDate"]),
        }));

        // An old run has no laser or file of its own, so it gets the current values of its job (plan 04, laser_task_times).
        var files = await db.CutSheetFiles.ToDictionaryAsync(f => (f.CutSheetId, f.LaserId), f => f.CutSheetFileId);
        var byId = jobs.ToDictionary(j => j.JobId);
        db.AddRange(Read("LaserTaskTimes").Select(r =>
        {
            var job = byId[Int(r["JobID"])!.Value];
            return new LaserRunRow
            {
                JobId = job.JobId,
                TimeStart = Time(r["timeStart"])!.Value,
                TimeStop = Time(r["timeStop"]),
                LaserId = job.LaserId,
                CutSheetId = job.CutSheetId,
                CutSheetFileId = files.GetValueOrDefault((job.CutSheetId ?? "", job.LaserId ?? "")),
            };
        }));
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// In the export, the laser step of each released job is complete, so the real laser queue is empty.
    /// This method repeats six of the real jobs as new jobs and releases them, so that there is work to do.
    /// The lines and tasks come from the release rules BR-JOB-03, BR-JOB-05 and BR-JOB-06.
    /// </summary>
    private async Task AddDemoJobsAsync()
    {
        int[] sources = [1006, 1008, 1009, 1010, 1014, 1015];
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var processes = await db.Processes.ToDictionaryAsync(p => p.ProcessId, p => p.Sequence);
        var statuses = await db.ProcessStatuses.ToDictionaryAsync(s => s.StatusId, s => s.Sequence);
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
                JobStatusId = JobStates.InQueue,
                StartDate = today,
                DueDate = today.AddDays(source.DueDate!.Value.DayNumber - source.StartDate!.Value.DayNumber),
                Priority = source.Priority,
                ShippingId = source.ShippingId,
                CutSheetId = source.CutSheetId,
                LaserId = source.LaserId,
                LaserScheduleDate = today,
            };
            db.Add(job);

            var parts = await db.ProductsOnSheets.Where(p => p.CutSheetId == job.CutSheetId).ToListAsync();
            var perSheet = parts.Single(p => p.ProductId == job.ProductId).Quantity!.Value;
            var sheets = (int)Math.Ceiling(job.QuantityOrdered!.Value / (double)perSheet);
            foreach (var part in parts)
            {
                db.Add(new SubJob
                {
                    JobId = job.JobId, ProductId = part.ProductId,
                    PartQuantity = sheets * part.Quantity, SheetQuantity = sheets, PartsShipped = 0,
                });
                db.Add(NewTask(Process.Laser, TaskStates.Ready));
                var routing = await db.ProductProcesses.Where(p => p.ProductId == part.ProductId).ToListAsync();
                db.AddRange(routing.Select(p => NewTask(p.ProcessId, TaskStates.Waiting)));

                SubJobTask NewTask(string process, string status) => new()
                {
                    JobId = job.JobId, ProductId = part.ProductId, ProcessId = process,
                    ProcessSequence = processes[process], TaskStatusId = status, StatusSequence = statuses[status],
                };
            }
        }
        await db.SaveChangesAsync();
    }

    private List<Dictionary<string, string>> Read(string table) => Csv.Read(Path.Combine(_seedDir, table + ".csv"));

    /// <summary>The plan makes these keys unique. The export has a few duplicates; the first row wins.</summary>
    private List<Dictionary<string, string>> Distinct<TKey>(string table, Func<Dictionary<string, string>, TKey> key)
    {
        var rows = Read(table);
        var distinct = rows.DistinctBy(key).ToList();
        if (distinct.Count < rows.Count)
            log.LogWarning("{Table}: skipped {Count} rows with a duplicate key.", table, rows.Count - distinct.Count);
        return distinct;
    }

    private static string? Text(string value) => value == "" ? null : value;
    private static int? Int(string value) => value == "" ? null : int.Parse(value, CultureInfo.InvariantCulture);
    private static DateOnly? Date(string value) => value == "" ? null : DateOnly.Parse(value, CultureInfo.InvariantCulture);

    /// <summary>The export has no time zone and D-46 is open, so the time is read as UTC. Durations are correct in any case.</summary>
    private static DateTime? Time(string value) => value == ""
        ? null
        : DateTime.SpecifyKind(DateTime.Parse(value, CultureInfo.InvariantCulture), DateTimeKind.Utc);
}
