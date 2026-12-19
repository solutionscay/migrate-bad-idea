using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadIdea.Contracts;

// The contracts of Job Entry (UI-02): create, edit and release a job (OP-JOB-01 to OP-JOB-03), and its list (OP-JOB-07).

/// <summary>The commands of Job Entry. The server puts each one in allowed_actions when it would accept it now.</summary>
public static class JobActions
{
    /// <summary>Customer, description, shipping, priority and due date.</summary>
    public const string Update = "update";

    /// <summary>Product, quantity, cut sheet and laser: only before the release, because the lines come from them.</summary>
    public const string ChangePart = "change_part";

    /// <summary>"Move To Job Queue" (OP-JOB-03).</summary>
    public const string Release = "release";

    /// <summary>A new status from the status list of the screen (OP-JOB-04).</summary>
    public const string ChangeStatus = "change_status";

    /// <summary>"Cancel job" (OP-JOB-05).</summary>
    public const string Cancel = "cancel";
}

/// <summary>The refusal codes of the job commands (plan 05, OP-JOB-01 to OP-JOB-03), besides the shared <see cref="ErrorCodes"/>.</summary>
public static class JobErrorCodes
{
    /// <summary>BR-JOB-07: the job has lines. The body has the job with its lines, so a retry learns the result.</summary>
    public const string AlreadyReleased = "already_released";

    /// <summary>BR-JOB-03: no sheets needed, because the product is not on the cut sheet or a value is missing.</summary>
    public const string SheetsNeededUnavailable = "sheets_needed_unavailable";

    /// <summary>BR-JOB-04: the laser has no program file for the cut sheet of the job.</summary>
    public const string LaserWithoutProgramFile = "laser_without_program_file";
}

/// <summary>A row of the Job Entry list: the columns of the FileMaker portal 305.</summary>
/// <param name="MinTask">The process of the lowest open task of the job (FileMaker cMinProcessID).</param>
/// <param name="TaskStatus">The status of that task.</param>
public record JobListRow(
    int JobId,
    string? Description,
    string? ProductId,
    int? Priority,
    string? MinTask,
    string? TaskStatus,
    string? JobStatusId,
    string? Customer,
    DateOnly? StartDate,
    DateOnly? DueDate);

/// <summary>A part on the cut sheet of the job (FileMaker portal 48), with the number on each sheet.</summary>
public record SheetPart(int? Quantity, string ProductId, string? ProductDescription);

/// <summary>A cut sheet that carries the product of the job: a choice of the Cut Sheet Variant list.</summary>
public record CutSheetChoice(string CutSheetId, string? Description);

/// <summary>A product for the ProductID list.</summary>
public record ProductChoice(string ProductId, string? Description);

/// <summary>The lists of Job Entry that do not depend on the job.</summary>
public record JobEntryChoices(IReadOnlyList<ProductChoice> Products, IReadOnlyList<string> Shipping, IReadOnlyList<int> Priorities);

/// <summary>One job as Job Entry shows it: Job Detail, Item Detail, Job Queue and Cut Sheet Detail.</summary>
/// <param name="CutSheetChoices">The cut sheets that carry the product (vlCutSheetDropDownJobforJob).</param>
/// <param name="LaserChoices">The lasers that have a program file for the cut sheet (vlLaserAvailable, BR-JOB-04).</param>
/// <param name="ReleaseNote">Why the job cannot be released yet, while it is not released. Null when it can.</param>
public record JobEntryDetail(
    int JobId,
    int Version,
    string? JobStatusId,
    DateOnly? StartDate,
    string? Customer,
    string? Description,
    string? ShippingId,
    int? Priority,
    DateOnly? DueDate,
    string? ProductId,
    string? ProductDescription,
    long? ProductImageFileId,
    int? QuantityOrdered,
    string? CutSheetId,
    string? CutSheetDescription,
    long? CutSheetImageFileId,
    string? LaserId,
    int? PartsPerSheet,
    int? SheetsNeeded,
    double? LaserTimePerSheetSeconds,
    double? EstimatedSeconds,
    IReadOnlyList<SheetPart> PartsOnSheet,
    IReadOnlyList<JobLine> Lines,
    IReadOnlyList<CutSheetChoice> CutSheetChoices,
    IReadOnlyList<string> LaserChoices,
    IReadOnlyList<string> AllowedActions,
    string? ReleaseNote);

/// <summary>
/// The fields of a job that Job Entry writes: the body of create (all optional) and of edit (with the version).
/// Edit sends all fields, as the screen shows them; the server changes the ones that are different. The server gives
/// the job number, the status and the start date, so a body with one of those (or any other unknown name) is refused.
/// </summary>
public record JobFields
{
    /// <summary>The version (row_version) of the job that the client read. Required for an edit.</summary>
    public int? Version { get; init; }

    public string? Customer { get; init; }
    public string? Description { get; init; }
    public string? ShippingId { get; init; }
    public int? Priority { get; init; }
    public DateOnly? DueDate { get; init; }
    public string? ProductId { get; init; }
    public int? QuantityOrdered { get; init; }
    public string? CutSheetId { get; init; }
    public string? LaserId { get; init; }

    /// <summary>Names that are not fields of this body. The server refuses them (422).</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; init; }
}

/// <param name="Version">The job version that the person saw when they confirmed the release.</param>
public record ReleaseCommand(int? Version);
