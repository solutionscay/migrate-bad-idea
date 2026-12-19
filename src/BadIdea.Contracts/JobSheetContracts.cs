namespace BadIdea.Contracts;

// The printed job sheet (UI-11, OP-SYS-01, A#28): the fields of FileMaker layout 162, and the offer after Complete (D-13).

/// <summary>A task of the ordered part on the sheet (Task Detail of layout 162).</summary>
public record JobSheetTask(string ProductId, string ProcessId, string TaskStatusId, DateOnly? ScheduleDate);

/// <summary>
/// The job sheet, read from the database at the moment of the request (layout 162): the heading (the part of the job and
/// its description), the image of the part, Job Detail, Items on Order (all lines of the job) and Task Detail (BR-SYS-03:
/// the tasks of the ordered part only, without the "Completed" pseudo-task). No cost or price is on the sheet (AP-09).
/// </summary>
public record JobSheet(
    int JobId,
    string? JobStatusId,
    string? Customer,
    string? Description,
    string? ShippingId,
    int? Priority,
    DateOnly? DueDate,
    DateOnly? StartDate,
    int? QuantityOrdered,
    string? ProductId,
    string? ProductDescription,
    long? ProductImageFileId,
    IReadOnlyList<JobLine> Lines,
    IReadOnlyList<JobSheetTask> Tasks);

/// <summary>
/// After a Complete the answer offers the job sheet one time (BR-SYS-02, D-13). The client asks "Print the job sheet?"
/// and never prints without the answer. Href is the sheet of the job of the completed task.
/// </summary>
public record PrintOffer(int JobId, string Href)
{
    public static PrintOffer For(int jobId) => new(jobId, $"{ApiRoutes.Base}/jobs/{jobId}/sheet");
}

/// <summary>The answer of a laser command. Only Complete has a print offer.</summary>
public partial record JobDetail
{
    public PrintOffer? PrintOffer { get; init; }
}

/// <summary>The answer of a station command. Only Complete has a print offer.</summary>
public partial record StationTask
{
    public PrintOffer? PrintOffer { get; init; }
}
