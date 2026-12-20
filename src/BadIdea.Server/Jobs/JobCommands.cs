using BadIdea.Contracts;
using BadIdea.Server.Api;
using BadIdea.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace BadIdea.Server.Jobs;

/// <summary>
/// Create, edit and release a job (OP-JOB-01 to OP-JOB-03). Each command runs in <see cref="CommandRunner"/>: one
/// transaction that starts with BEGIN IMMEDIATE, so two requests at the same time run one after the other.
/// </summary>
public class JobCommands(ShopDb db, CommandRunner runner, ShopClock clock)
{
    /// <summary>OP-JOB-01, BR-JOB-01: the server gives the number (D-24: one more than the highest), the status Entry and today.</summary>
    /// <returns>The new job number.</returns>
    public async Task<int> CreateAsync(JobFields fields)
    {
        CheckNames(fields);
        var jobId = 0;
        await runner.RunAsync("the new job", async changes =>
        {
            jobId = (await db.Jobs.MaxAsync(j => (int?)j.JobId) ?? 0) + 1;
            var job = new Job { JobId = jobId, JobStatusId = JobStates.Entry, StartDate = clock.Today }; // the shop's day (#11)
            db.Add(job);
            await ApplyAsync(job, fields, isNew: true, hasLines: false);
            await db.SaveChangesAsync();
            changes.Add(ChangeScopes.Jobs, jobId);
        });
        return jobId;
    }

    /// <summary>OP-JOB-02, with the side effects BR-JOB-02 (new product) and BR-JOB-04 (new cut sheet, laser check).</summary>
    public Task UpdateAsync(int jobId, JobFields fields) => runner.RunAsync($"job {jobId}", async changes =>
    {
        CheckNames(fields);
        var job = await FindAsync(jobId);
        Refusals.CheckVersion(fields.Version, job.RowVersion, $"job {jobId}");
        var hasLines = await db.SubJobs.AnyAsync(s => s.JobId == jobId);
        await ApplyAsync(job, fields, isNew: false, hasLines);
        await db.SaveChangesAsync();
        changes.Add(ChangeScopes.Jobs, jobId);
        if (hasLines) changes.Add(ChangeScopes.Laser, jobId); // a released job can be in the laser queue
    });

    /// <summary>OP-JOB-03. BR-JOB-07 comes before the version check: a client that retries a release that worked learns it.</summary>
    /// <returns>The number of lines.</returns>
    public async Task<int> ReleaseAsync(int jobId, ReleaseCommand command)
    {
        var lines = 0;
        await runner.RunAsync($"job {jobId}", async changes =>
        {
            var job = await FindAsync(jobId);
            if (JobRelease.Check(job, await JobRelease.FactsAsync(db, job)) is { Code: JobErrorCodes.AlreadyReleased } released)
                throw released;
            Refusals.CheckVersion(command.Version, job.RowVersion, $"job {jobId}");
            lines = await JobRelease.ReleaseAsync(db, job);
            changes.Add(ChangeScopes.Jobs, jobId);
            changes.Add(ChangeScopes.Laser, jobId); // the job arrives in the laser queue
        });
        return lines;
    }

    private async Task<Job> FindAsync(int jobId) =>
        await db.Jobs.SingleOrDefaultAsync(j => j.JobId == jobId) ?? throw Refusals.NotFound($"Job {jobId} does not exist.");

    /// <summary>The server gives the job number, the status and the start date: a body that names them, or any other unknown name, is refused.</summary>
    private static void CheckNames(JobFields fields)
    {
        if (fields.Unknown is not { Count: > 0 } unknown) return;
        throw new RefusedException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed,
            $"The server gives the job number, the status and the start date. These values cannot be sent: {string.Join(", ", unknown.Keys)}.",
            unknown.Keys.Select(name => new FieldError(name, "not_allowed")).ToList());
    }

    private async Task ApplyAsync(Job job, JobFields fields, bool isNew, bool hasLines)
    {
        // Job Detail. The database checks the priority (1 to 3) and the shipping reference.
        job.Customer = Text(fields.Customer);
        job.Description = Text(fields.Description);
        job.ShippingId = Text(fields.ShippingId);
        job.Priority = fields.Priority;
        job.DueDate = fields.DueDate;

        // Item and cut sheet: the lines of the release come from these, so they cannot change after it.
        var (product, quantity, sheet, laser) = (Text(fields.ProductId), fields.QuantityOrdered, Text(fields.CutSheetId), Text(fields.LaserId));
        if (hasLines && (product, quantity, sheet, laser) != (job.ProductId, job.QuantityOrdered, job.CutSheetId, job.LaserId))
            throw Refusals.Conflict(ErrorCodes.InvalidJobState,
                $"Job {job.JobId} is in the job queue. Its product, quantity, cut sheet and laser cannot change.");
        if (quantity is <= 0)
            throw Invalid("quantity_ordered", "out_of_range", "The order quantity must be 1 or more.");

        if (product != job.ProductId)
        {
            if (product is not null && !await db.Products.AnyAsync(p => p.ProductId == product))
                throw Invalid("product_id", "unknown", $"Product {product} does not exist.");
            // BR-JOB-02: a new product sets the quantity to 1 and clears the cut sheet; with one sheet only, it is selected.
            // A new job takes the quantity and the cut sheet of the same request, if it has them.
            var sheets = await db.ProductsOnSheets.Where(p => p.ProductId == product).Select(p => p.CutSheetId).Take(2).ToListAsync();
            quantity = isNew && quantity is not null ? quantity : product is null ? null : 1;
            sheet = isNew && sheet is not null ? sheet : sheets.Count == 1 ? sheets[0] : null;
        }
        if (sheet != job.CutSheetId)
        {
            if (sheet is not null && !await db.CutSheets.AnyAsync(s => s.CutSheetId == sheet))
                throw Invalid("cut_sheet_id", "unknown", $"Cut sheet {sheet} does not exist.");
            // BR-JOB-04: a new sheet clears a laser that has no program file for it.
            if (laser is not null && laser == job.LaserId && !await HasFileAsync(sheet, laser)) laser = null;
        }
        if (laser is not null && laser != job.LaserId && !await HasFileAsync(sheet, laser))
            throw new RefusedException(StatusCodes.Status422UnprocessableEntity, JobErrorCodes.LaserWithoutProgramFile,
                sheet is null
                    ? $"Select a cut sheet before the laser: a laser needs a program file for the cut sheet."
                    : $"Laser {laser} has no program file for cut sheet {sheet}. Select a laser that has one.",
                [new FieldError("laser_id", "no_program_file")]);

        (job.ProductId, job.QuantityOrdered, job.CutSheetId, job.LaserId) = (product, quantity, sheet, laser);
    }

    private Task<bool> HasFileAsync(string? sheet, string laser) =>
        db.CutSheetFiles.AnyAsync(f => f.CutSheetId == sheet && f.LaserId == laser);

    private static RefusedException Invalid(string field, string code, string detail) =>
        new(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, [new FieldError(field, code)]);

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
