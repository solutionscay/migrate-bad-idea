using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Tests;

/// <summary>
/// Job Entry on the server: create, edit and release a job (OP-JOB-01 to OP-JOB-03) and its list (OP-JOB-07), with
/// the rules BR-JOB-01 to BR-JOB-07 and BR-JOB-12. Each test has its own server and database, loaded from the export.
/// </summary>
public sealed class JobEntryTests : IDisposable
{
    // Cut sheets of the export. BRENT2 has 3 parts on HR11GA-48X120-BRENT2, with BRENT (2), KC0012 (4) and KC0016 (6).
    private const string SheetBrent1 = "HR11GA-48X120-BRENT1"; // files for Ventis 1 and Ventis 2
    private const string SheetBrent2 = "HR11GA-48X120-BRENT2"; // a file for Ventis 1 only
    private const string SheetBrent3 = "HR11GA-48X120-BRENT3"; // files for Ventis 1 and Ventis 2

    private readonly TestHost _server = new();

    public void Dispose() => _server.Dispose();

    /// <summary>T-07-01: the next number, the status Entry and today; a number or a status from the client and priority 4 are refused.</summary>
    [Fact]
    public async Task A_new_job_gets_the_next_number_the_status_Entry_and_the_date_of_today()
    {
        var first = await Create();
        Assert.Equal((1024, JobStates.Entry, DateOnly.FromDateTime(DateTime.Now), 1),
            (first.JobId, first.JobStatusId, first.StartDate, first.Version)); // D-24: the demo jobs end at 1023
        Assert.Equal([JobActions.Update, JobActions.ChangePart, JobActions.ChangeStatus, JobActions.Cancel], first.AllowedActions);
        Assert.Equal("Job 1024 has no product. Select a product first.", first.ReleaseNote);
        Assert.Equal(1025, (await Create()).JobId);

        var numbered = await AssertRefused(await _server.Http.PostAsJsonAsync("/api/v1/jobs",
            new { job_id = 2000, job_status_id = "In Queue", customer = "A" }), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        Assert.Equal(["job_id", "job_status_id"], numbered.Errors!.Select(e => e.Field).Order());
        var priority = await AssertRefused(await _server.Http.PostAsJsonAsync("/api/v1/jobs", new JobFields { Priority = 4 }, ApiJson.Options),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        Assert.Equal("priority", Assert.Single(priority.Errors!).Field);
        Assert.Equal(2, _server.Scoped(db => db.Jobs.Count(j => j.JobId > 1023))); // the refused requests made no job

        // The number is unique in the database too.
        await Assert.ThrowsAsync<DbUpdateException>(() => _server.WithDbAsync(db =>
        {
            db.Add(new Job { JobId = 1024 });
            return db.SaveChangesAsync();
        }));

        // A create with values: the product sets its only cut sheet; the given quantity stays.
        var full = await Create(new JobFields { Customer = "Customer9", ProductId = "KC0015", QuantityOrdered = 16, Priority = 2, ShippingId = "UPS" });
        Assert.Equal(("Customer9", "KC0015", 16, SheetBrent1, 2, "UPS"),
            (full.Customer, full.ProductId, full.QuantityOrdered, full.CutSheetId, full.Priority, full.ShippingId));
    }

    /// <summary>T-07-02 and T-05-06: a new product sets the quantity to 1 and clears the cut sheet, or selects the only one.</summary>
    [Fact]
    public async Task A_new_product_sets_the_quantity_to_1_and_selects_the_cut_sheet_only_when_there_is_one()
    {
        var job = await Create();
        job = await Update(job, job.Fields() with { ProductId = "BRENT2", QuantityOrdered = 7 });
        Assert.Equal(("BRENT2", 1, null), (job.ProductId, job.QuantityOrdered, job.CutSheetId)); // BRENT2 is on 4 sheets
        Assert.Equal(["HR11GA-48X120-BRENT1", "HR11GA-48X120-BRENT2", "HR11GA-48X120-BRENT3", "HR11GA-48X120-BRENT4"],
            job.CutSheetChoices.Select(c => c.CutSheetId));
        Assert.Equal("Second Test Data Part for Brent", job.ProductDescription);
        Assert.NotNull(job.ProductImageFileId);

        job = await Update(job, job.Fields() with { CutSheetId = SheetBrent3, QuantityOrdered = 5, LaserId = "Ventis 2" });
        Assert.Equal((SheetBrent3, 5, "Ventis 2"), (job.CutSheetId, job.QuantityOrdered, job.LaserId));

        job = await Update(job, job.Fields() with { ProductId = "KC0015" }); // only on HR11GA-48X120-BRENT1
        Assert.Equal(("KC0015", 1, SheetBrent1, "Ventis 2"), (job.ProductId, job.QuantityOrdered, job.CutSheetId, job.LaserId));
        Assert.Equal(8, job.PartsPerSheet);

        job = await Update(job, job.Fields() with { ProductId = "BSA" }); // on no sheet
        Assert.Equal(("BSA", 1, null, null), (job.ProductId, job.QuantityOrdered, job.CutSheetId, job.LaserId));
        Assert.Empty(job.CutSheetChoices);

        await AssertRefused(await Patch(job, job.Fields() with { ProductId = "NO SUCH PART" }), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
        await AssertRefused(await Patch(job, job.Fields() with { QuantityOrdered = 0 }), HttpStatusCode.UnprocessableEntity, ErrorCodes.ValidationFailed);
    }

    /// <summary>T-07-03 and T-05-06: a new cut sheet clears a laser without a program file; a laser without a file is refused.</summary>
    [Fact]
    public async Task A_new_cut_sheet_keeps_the_laser_only_when_it_has_a_program_file_for_it()
    {
        var job = await Create(new JobFields { ProductId = "BRENT2", CutSheetId = SheetBrent3, LaserId = "Ventis 2", QuantityOrdered = 10 });
        Assert.Equal(["Ventis 1", "Ventis 2"], job.LaserChoices);

        job = await Update(job, job.Fields() with { CutSheetId = SheetBrent2 });
        Assert.Equal((SheetBrent2, null), (job.CutSheetId, job.LaserId)); // BRENT2 has a file for Ventis 1 only
        Assert.Equal(["Ventis 1"], job.LaserChoices);

        var refused = await AssertRefused(await Patch(job, job.Fields() with { LaserId = "Ventis 2" }),
            HttpStatusCode.UnprocessableEntity, JobErrorCodes.LaserWithoutProgramFile);
        Assert.Equal("laser_id", Assert.Single(refused.Errors!).Field);
        Assert.Null(refused.Current!.LaserId);

        job = await Update(job, job.Fields() with { LaserId = "Ventis 1" });
        job = await Update(job, job.Fields() with { CutSheetId = SheetBrent1 });
        Assert.Equal((SheetBrent1, "Ventis 1", 6, 2), (job.CutSheetId, job.LaserId, job.PartsPerSheet, job.SheetsNeeded));
    }

    /// <summary>T-07-04: a line for each part on the sheet, quantity = sheets needed x quantity on the sheet, and the tasks of each line.</summary>
    [Fact]
    public async Task The_release_makes_a_line_for_each_part_on_the_sheet_and_the_tasks_of_each_line()
    {
        var job = await Create(new JobFields { ProductId = "BRENT2", CutSheetId = SheetBrent2, QuantityOrdered = 10, LaserId = "Ventis 1" });
        Assert.Equal((3, 4), (job.PartsPerSheet, job.SheetsNeeded)); // 10 / 3, rounded up
        Assert.Contains(JobActions.Release, job.AllowedActions);
        Assert.Null(job.ReleaseNote);
        Assert.Equal([("BRENT", 2), ("BRENT2", 3), ("KC0012", 4), ("KC0016", 6)], job.PartsOnSheet.Select(p => (p.ProductId, p.Quantity ?? 0)));

        var released = await Release(job);
        Assert.Equal(JobStates.InQueue, released.JobStatusId);
        Assert.Equal([JobActions.Update, JobActions.ChangeStatus, JobActions.Cancel], released.AllowedActions); // no second release, no change of the part
        Assert.Equal([("BRENT", 8), ("BRENT2", 12), ("KC0012", 16), ("KC0016", 24)], released.Lines.Select(l => (l.ProductId, l.PartQuantity ?? 0)));

        var (lines, tasks, routing, sequences) = await _server.Scoped(async db => (
            await db.SubJobs.Where(s => s.JobId == job.JobId).ToListAsync(),
            await db.SubJobTasks.Where(t => t.JobId == job.JobId).ToListAsync(),
            (await db.ProductProcesses.ToListAsync()).ToLookup(p => p.ProductId, p => p.ProcessId),
            await db.Processes.ToDictionaryAsync(p => p.ProcessId, p => p.Sequence)));
        Assert.All(lines, l => Assert.Equal((4, 0), (l.SheetQuantity, l.PartsShipped)));
        foreach (var line in lines)
        {
            var own = tasks.Where(t => t.ProductId == line.ProductId).OrderBy(t => t.ProcessSequence).ToList();
            Assert.Equal((Process.Laser, TaskStates.Ready), (own[0].ProcessId, own[0].TaskStatusId));
            Assert.Equal(routing[line.ProductId].OrderBy(p => sequences[p]), own.Skip(1).Select(t => t.ProcessId));
            Assert.All(own.Skip(1), t => Assert.Equal(TaskStates.Waiting, t.TaskStatusId));
            Assert.All(own, t => Assert.Equal(sequences[t.ProcessId], t.ProcessSequence));
        }
        Assert.DoesNotContain(tasks, t => t.ProcessId == Process.CompletedMarker);
        Assert.Contains(tasks, t => t.ProcessId != Process.Laser); // the parts of this sheet have a routing

        // The job is in the laser queue now.
        var queue = await _server.Http.GetFromJsonAsync<List<LaserQueueRow>>("/api/v1/laser-queue", ApiJson.Options);
        Assert.Contains(queue!, r => r.JobId == job.JobId && r.LaserStatus == TaskStates.Ready);
    }

    /// <summary>T-07-05 and T-06-02: a job is released one time only. The 409 carries the lines that exist.</summary>
    [Fact]
    public async Task A_second_release_is_refused_and_makes_no_rows()
    {
        var job = await Create(new JobFields { ProductId = "BRENT2", CutSheetId = SheetBrent2, QuantityOrdered = 10 });
        var released = await Release(job);
        var counts = Counts(job.JobId);

        var again = await AssertRefused(await PostRelease(job.JobId, released.Version), HttpStatusCode.Conflict, JobErrorCodes.AlreadyReleased);
        Assert.Equal(released.Lines, again.Current!.Lines);
        await AssertRefused(await PostRelease(job.JobId, job.Version), HttpStatusCode.Conflict, JobErrorCodes.AlreadyReleased); // also with the old version
        Assert.Equal(counts, Counts(job.JobId));

        // After the release the part cannot change; the job header can.
        await AssertRefused(await Patch(released, released.Fields() with { QuantityOrdered = 20 }), HttpStatusCode.Conflict, ErrorCodes.InvalidJobState);
        var changed = await Update(released, released.Fields() with { Customer = "Customer2, Inc", Priority = 1 });
        Assert.Equal(("Customer2, Inc", 1, released.Version + 1), (changed.Customer, changed.Priority, changed.Version));
    }

    /// <summary>T-05-07: 20 release requests at the same time give one release; the 19 others are 409 already_released with the same lines.</summary>
    [Fact]
    public async Task Twenty_release_requests_at_the_same_time_give_one_release()
    {
        var job = await Create(new JobFields { ProductId = "BRENT2", CutSheetId = SheetBrent2, QuantityOrdered = 10 });
        var gate = new TaskCompletionSource();
        var requests = Enumerable.Range(0, 20).Select(async _ =>
        {
            await gate.Task;
            return await PostRelease(job.JobId, job.Version);
        }).ToList();
        gate.SetResult();
        var responses = await Task.WhenAll(requests);

        var winner = await Read<JobEntryDetail>(Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK));
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            var problem = await AssertRefused(response, HttpStatusCode.Conflict, JobErrorCodes.AlreadyReleased);
            Assert.Equal(winner.Lines, problem.Current!.Lines);
        }
        Assert.Equal((4, job.Version + 1), (Counts(job.JobId).Lines, winner.Version)); // one release: 4 lines
    }

    /// <summary>T-05-07: an error in the middle of the release (a task insert fails) leaves no lines, no tasks and no new status.</summary>
    [Fact]
    public async Task An_error_in_the_middle_of_the_release_leaves_no_lines_no_tasks_and_no_new_status()
    {
        var job = await Create(new JobFields { ProductId = "BRENT2", CutSheetId = SheetBrent2, QuantityOrdered = 10 });
        // The lines and the laser tasks go in; the first brake task fails.
        await _server.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER fail_in_release BEFORE INSERT ON sub_job_task WHEN NEW.process_id = 'Brake' BEGIN SELECT RAISE(ABORT, 'test fault'); END;"));

        var response = await PostRelease(job.JobId, job.Version);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal((0, 0), Counts(job.JobId));
        var after = await Job(job.JobId);
        Assert.Equal((JobStates.Entry, job.Version), (after.JobStatusId, after.Version));
        Assert.Contains(JobActions.Release, after.AllowedActions);

        await _server.WithDbAsync(db => db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_in_release;"));
        Assert.Equal(4, (await Release(after)).Lines.Count);
    }

    /// <summary>T-07-06: the release matches the cut sheet id exactly. FileMaker would also take the parts of "CS10" for "CS1".</summary>
    [Fact]
    public async Task The_release_takes_only_the_parts_of_the_exact_cut_sheet()
    {
        await _server.WithDbAsync(db =>
        {
            db.AddRange(new CutSheet { CutSheetId = "CS1" }, new CutSheet { CutSheetId = "CS10" }, new CutSheet { CutSheetId = "cs1" });
            db.AddRange(
                new ProductOnSheet { CutSheetId = "CS1", ProductId = "BSA", Quantity = 2 },
                new ProductOnSheet { CutSheetId = "CS10", ProductId = "BRENT", Quantity = 5 },
                new ProductOnSheet { CutSheetId = "CS10", ProductId = "BSA", Quantity = 1 },
                new ProductOnSheet { CutSheetId = "cs1", ProductId = "KC0012", Quantity = 1 });
            return db.SaveChangesAsync();
        });
        var job = await Create(new JobFields { ProductId = "BSA", CutSheetId = "CS1", QuantityOrdered = 3 });
        var released = await Release(job);
        Assert.Equal([("BSA", 4)], released.Lines.Select(l => (l.ProductId, l.PartQuantity ?? 0)));
    }

    /// <summary>T-07-07: without sheets needed there is no release (422), and nothing is written.</summary>
    [Fact]
    public async Task Without_sheets_needed_the_release_is_refused_and_writes_nothing()
    {
        // The product is not on the cut sheet.
        var job = await Create(new JobFields { ProductId = "BRENT2", QuantityOrdered = 10, CutSheetId = "HR11GA-48X120-LOUVER" });
        Assert.Null(job.SheetsNeeded);
        Assert.DoesNotContain(JobActions.Release, job.AllowedActions);
        Assert.Equal("The sheets needed are unknown: product BRENT2 is not on cut sheet HR11GA-48X120-LOUVER.", job.ReleaseNote);
        var refused = await AssertRefused(await PostRelease(job.JobId, job.Version), HttpStatusCode.UnprocessableEntity, JobErrorCodes.SheetsNeededUnavailable);
        Assert.Equal(job.ReleaseNote, refused.Detail);

        // The quantity on the sheet is 0.
        var zero = await Create(new JobFields { ProductId = "BRENT2", QuantityOrdered = 10, CutSheetId = SheetBrent2 });
        await _server.WithDbAsync(db => db.ProductsOnSheets.Where(p => p.CutSheetId == SheetBrent2 && p.ProductId == "BRENT2")
            .ExecuteUpdateAsync(p => p.SetProperty(x => x.Quantity, 0)));
        await AssertRefused(await PostRelease(zero.JobId, zero.Version), HttpStatusCode.UnprocessableEntity, JobErrorCodes.SheetsNeededUnavailable);

        Assert.Equal((0, 0), Counts(job.JobId));
        Assert.Equal((0, 0), Counts(zero.JobId));
        Assert.Equal(JobStates.Entry, (await Job(zero.JobId)).JobStatusId);
    }

    /// <summary>A job on hold cannot be released, and an old version is refused with the current job.</summary>
    [Fact]
    public async Task A_job_on_hold_and_an_old_version_are_refused()
    {
        var job = await Create(new JobFields { ProductId = "BRENT2", CutSheetId = SheetBrent2, QuantityOrdered = 10 });
        var changed = await Update(job, job.Fields() with { Customer = "First" });

        var stale = await AssertRefused(await Patch(job, job.Fields() with { Customer = "Second" }), HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        Assert.Equal(("First", changed.Version), (stale.Current!.Customer, stale.Current.Version));
        await AssertRefused(await PostRelease(job.JobId, job.Version), HttpStatusCode.Conflict, ErrorCodes.StaleVersion);
        await AssertRefused(await PostRelease(job.JobId, null), HttpStatusCode.BadRequest, ErrorCodes.BadRequest);

        await _server.WithDbAsync(db => db.Jobs.Where(j => j.JobId == job.JobId)
            .ExecuteUpdateAsync(j => j.SetProperty(x => x.JobStatusId, "On Hold")));
        var onHold = await Job(job.JobId);
        Assert.DoesNotContain(JobActions.Release, onHold.AllowedActions);
        await AssertRefused(await PostRelease(job.JobId, onHold.Version), HttpStatusCode.Conflict, ErrorCodes.InvalidJobState);
        Assert.Equal((0, 0), Counts(job.JobId));
    }

    /// <summary>T-07-11, the part for Job Entry: the default list, the status, job number and product filters, and an empty result.</summary>
    [Fact]
    public async Task The_list_shows_Entry_and_In_Queue_by_default_and_filters_by_status_number_and_product()
    {
        // The export: 1017 is Entry, 1006 to 1015 In Progress; the demo jobs 1018 to 1023 are In Queue.
        Assert.Equal([1017, 1018, 1019, 1020, 1021, 1022, 1023], (await List("")).Select(r => r.JobId));
        Assert.Equal(Enumerable.Range(1006, 10), (await List("&status=In%20Progress")).Select(r => r.JobId));
        Assert.Equal(17, (await List("&any_status=true")).Count);
        Assert.Equal([1020, 1021, 1022, 1023], (await List("&q=102")).Select(r => r.JobId));
        Assert.Empty(await List("&q=9999"));

        // The product of the job or of one of its lines. KC0016 is on the sheets of 1018 (BRENT3) and 1019 (BRENT3).
        var kc = await List("&product=kc0016");
        Assert.All(kc, r => Assert.NotEqual("KC0016", r.ProductId));
        Assert.NotEmpty(kc);
        var job = await Create(new JobFields { ProductId = "BSA" });
        Assert.Equal([job.JobId], (await List("&product=bsa")).Select(r => r.JobId));

        var row = (await List("&q=1018")).Single();
        Assert.Equal(("Laser", TaskStates.Ready, JobStates.InQueue), (row.MinTask, row.TaskStatus, row.JobStatusId));
        var old = (await List("&q=1006&status=In%20Progress")).Single();
        Assert.Equal(("Weld", TaskStates.Ready), (old.MinTask, old.TaskStatus)); // the laser and the brake are complete

        await AssertRefused(await _server.Http.GetAsync("/api/v1/jobs"), HttpStatusCode.BadRequest, ErrorCodes.BadRequest);
    }

    /// <summary>
    /// The demo jobs of the first start come from the release code: job 1018 repeats job 1006, and a release of the
    /// same values now gives the same lines and tasks.
    /// </summary>
    [Fact]
    public async Task The_demo_jobs_of_the_first_start_are_the_same_as_a_release_of_the_same_values()
    {
        var source = await Job(1006);
        var job = await Create(new JobFields { ProductId = source.ProductId, CutSheetId = source.CutSheetId, QuantityOrdered = source.QuantityOrdered });
        await Release(job);

        var (demo, now) = await _server.Scoped(async db => (await Rows(db, 1018), await Rows(db, job.JobId)));
        Assert.NotEmpty(demo);
        Assert.Equal(demo.Order(), now.Order());
        var demoJob = await Job(1018);
        Assert.Equal(JobStates.InQueue, demoJob.JobStatusId);
        Assert.Equal([JobActions.Update, JobActions.ChangeStatus, JobActions.Cancel], demoJob.AllowedActions);

        static async Task<List<string>> Rows(ShopDb db, int jobId) =>
        [
            .. (await db.SubJobs.Where(s => s.JobId == jobId).ToListAsync())
                .Select(s => $"line {s.ProductId} {s.PartQuantity} {s.SheetQuantity} {s.PartsShipped}"),
            .. (await db.SubJobTasks.Where(t => t.JobId == jobId).ToListAsync())
                .Select(t => $"task {t.ProductId} {t.ProcessId} {t.ProcessSequence} {t.TaskStatusId} {t.StatusSequence}"),
        ];
    }

    /// <summary>Each refusal code of the job commands comes as application/problem+json with a text for the user.</summary>
    [Fact]
    public async Task Each_job_refusal_code_is_problem_json_with_a_text_for_the_user()
    {
        var job = await Create(new JobFields { ProductId = "BRENT2", CutSheetId = SheetBrent2, QuantityOrdered = 10 });
        var codes = new List<string>
        {
            (await AssertRefused(await Patch(job, job.Fields() with { LaserId = "Ventis 2" }), HttpStatusCode.UnprocessableEntity, JobErrorCodes.LaserWithoutProgramFile)).Code,
        };
        var other = await Update(job, job.Fields() with { CutSheetId = "HR11GA-48X120-LOUVER" });
        codes.Add((await AssertRefused(await PostRelease(job.JobId, other.Version), HttpStatusCode.UnprocessableEntity, JobErrorCodes.SheetsNeededUnavailable)).Code);
        await Release(await Update(other, other.Fields() with { CutSheetId = SheetBrent2 }));
        codes.Add((await AssertRefused(await PostRelease(job.JobId, 1), HttpStatusCode.Conflict, JobErrorCodes.AlreadyReleased)).Code);

        var all = typeof(JobErrorCodes).GetFields().Select(f => (string)f.GetValue(null)!);
        Assert.Equal(all.Order(), codes.Order());
        await AssertRefused(await _server.Http.GetAsync("/api/v1/jobs/9999/entry"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertRefused(await _server.Http.PatchAsJsonAsync("/api/v1/jobs/9999", new JobFields { Version = 1 }, ApiJson.Options),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    // -----------------------------------------------------------------------------------------------------------

    private async Task<JobEntryDetail> Create(JobFields? fields = null)
    {
        var response = await _server.Http.PostAsJsonAsync("/api/v1/jobs", fields ?? new JobFields(), ApiJson.Options);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await Read<JobEntryDetail>(response);
    }

    private async Task<JobEntryDetail> Job(int jobId) =>
        (await _server.Http.GetFromJsonAsync<JobEntryDetail>($"/api/v1/jobs/{jobId}/entry", ApiJson.Options))!;

    private async Task<List<JobListRow>> List(string query) =>
        (await _server.Http.GetFromJsonAsync<List<JobListRow>>("/api/v1/jobs?view=entry" + query, ApiJson.Options))!;

    private Task<HttpResponseMessage> Patch(JobEntryDetail job, JobFields fields) =>
        _server.Http.PatchAsJsonAsync($"/api/v1/jobs/{job.JobId}", fields with { Version = fields.Version ?? job.Version }, ApiJson.Options);

    private async Task<JobEntryDetail> Update(JobEntryDetail job, JobFields fields)
    {
        var response = await Patch(job, fields);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await Read<JobEntryDetail>(response);
    }

    private Task<HttpResponseMessage> PostRelease(int jobId, int? version) =>
        _server.Http.PostAsJsonAsync($"/api/v1/jobs/{jobId}/release", new ReleaseCommand(version), ApiJson.Options);

    private async Task<JobEntryDetail> Release(JobEntryDetail job)
    {
        var response = await PostRelease(job.JobId, job.Version);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await Read<JobEntryDetail>(response);
    }

    private (int Lines, int Tasks) Counts(int jobId) =>
        _server.Scoped(db => (db.SubJobs.Count(s => s.JobId == jobId), db.SubJobTasks.Count(t => t.JobId == jobId)));

    private static async Task<ApiProblem<JobEntryDetail>> AssertRefused(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"{response.StatusCode}: {body}");
        Assert.Equal(ProblemMiddleware.ContentType, response.Content.Headers.ContentType?.MediaType);
        var problem = JsonSerializer.Deserialize<ApiProblem<JobEntryDetail>>(body, ApiJson.Options)!;
        Assert.Equal(code, problem.Code);
        Assert.EndsWith(".", problem.Detail);
        foreach (var word in new[] { "SQLite", "constraint", "Exception", "System.", "UNIQUE", "FOREIGN" })
            Assert.DoesNotContain(word, problem.Detail);
        return problem;
    }

    private static async Task<T> Read<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
}

internal static class JobFieldsOf
{
    /// <summary>The fields of a job as the screen sends them back, with its version.</summary>
    public static JobFields Fields(this JobEntryDetail job) => new()
    {
        Version = job.Version, Customer = job.Customer, Description = job.Description, ShippingId = job.ShippingId,
        Priority = job.Priority, DueDate = job.DueDate, ProductId = job.ProductId, QuantityOrdered = job.QuantityOrdered,
        CutSheetId = job.CutSheetId, LaserId = job.LaserId,
    };
}
