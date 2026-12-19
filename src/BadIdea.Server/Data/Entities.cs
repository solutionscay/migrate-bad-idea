using System.ComponentModel.DataAnnotations.Schema;

namespace BadIdea.Server.Data;

// Table and column names come from migration/plan/04_database_schema.sql (the context maps PascalCase to snake_case).
// The tables of all demo screens are here. Left out: the sign-in, audit and retry tables (app_role, station_device,
// user_station, audit_event, idempotency_key), which belong to later issues.

/// <summary>
/// A row that a screen can change. RowVersion is the version the API sends as "version" (plan 05, optimistic
/// concurrency); <see cref="ShopDb"/> adds 1 to it on each update.
/// </summary>
public abstract class VersionedRow
{
    public long Id { get; set; }
    public int RowVersion { get; set; } = 1;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class AppUser : VersionedRow
{
    public required string DisplayName { get; set; }
    public required string RoleCode { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>A container file of FileMaker. The bytes are in the database (the plan uses object storage).</summary>
public class StoredFile
{
    public long Id { get; set; }
    public required string Filename { get; set; }
    public required string ContentType { get; set; }
    public long SizeBytes { get; set; }
    public string? Sha256 { get; set; }
    public string? SourceTable { get; set; }
    public string? SourceField { get; set; }
    public long? FmRecordId { get; set; }
    public required byte[] Content { get; set; }
}

// ---------------------------------------------------------------------------------------------------------------
// Reference tables
// ---------------------------------------------------------------------------------------------------------------

public class OrderStatus : VersionedRow
{
    public required string StatusId { get; set; }
    public int Sequence { get; set; }
    /// <summary>BR-REF-04: the server refers to this code. No screen can rename or delete it.</summary>
    public bool IsSystem { get; set; }
    public bool Active { get; set; } = true;
}

public class ProcessStatus : VersionedRow
{
    public required string StatusId { get; set; }
    public int Sequence { get; set; }
    public bool IsSystem { get; set; }
    public bool Active { get; set; } = true;
}

[Table("process_id")]
public class Process : VersionedRow
{
    public const string Laser = "Laser";
    /// <summary>FileMaker pseudo-process. Old jobs have it; new jobs use sub_job.completed_at (BR-STATION-08).</summary>
    public const string CompletedMarker = "Completed";

    public required string ProcessId { get; set; }
    public int Sequence { get; set; }
    public string? KeyField { get; set; }
    public string? TimeTable { get; set; }
    public bool IsSystem { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>The allowed manual job status changes for each screen (BR-JOB-10, D-19). Insert and delete only.</summary>
public class OrderStatusTransition
{
    public long Id { get; set; }
    public required string Screen { get; set; }
    public string? FromStatusId { get; set; }
    public required string ToStatusId { get; set; }
}

public class Shipping : VersionedRow
{
    public required string ShippingId { get; set; }
    public string? Description { get; set; }
    public bool Active { get; set; } = true;
}

public class Material : VersionedRow
{
    public required string MaterialId { get; set; }
    public string? Description { get; set; }
    public string? Usage { get; set; }
    public decimal? Cost { get; set; }
    public bool Active { get; set; } = true;
}

public class Welder : VersionedRow
{
    public required string WelderId { get; set; }
    public bool Active { get; set; } = true;
}

public class Laser : VersionedRow
{
    public required string LaserId { get; set; }
    public int? JobInWork { get; set; }
    public bool Active { get; set; } = true;
}

// ---------------------------------------------------------------------------------------------------------------
// Master data: profiles, products, cut sheets and their images
// ---------------------------------------------------------------------------------------------------------------

[Table("brake_profiles")]
public class BrakeProfile : VersionedRow
{
    public required string BrakeProfileId { get; set; }
    public string? Description { get; set; }
    public decimal? BrakeCost { get; set; }
    public bool Active { get; set; } = true;
}

public class BlastProfile : VersionedRow
{
    public required string BlastProfileId { get; set; }
    public string? Description { get; set; }
    public TimeSpan? BlastTime { get; set; }
    public decimal? BlastCost { get; set; }
    public bool Active { get; set; } = true;
}

public class WeldProfile : VersionedRow
{
    public required string WeldProfileId { get; set; }
    public string? Description { get; set; }
    public bool Active { get; set; } = true;
}

public class TapToolingDetail : VersionedRow
{
    public required string TapToolingId { get; set; }
    public string? Description { get; set; }
    public string? Notes { get; set; }
    public bool Active { get; set; } = true;
}

public class Product : VersionedRow
{
    public required string ProductId { get; set; }
    public string? Description { get; set; }
    public string? Customer { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal? UnitCost { get; set; }
    public long? ImageFileId { get; set; }
    public decimal? TapTime { get; set; }
    public string? FinishingStatus { get; set; }
    public string? FinishingNotes { get; set; }
    public string? BrakeProfileId { get; set; }
    public string? BlastProfileId { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>The routing of a product: one row for each checked process (D-20). Insert and delete only.</summary>
public class ProductProcess
{
    public long Id { get; set; }
    public required string ProductId { get; set; }
    public required string ProcessId { get; set; }
}

public class CutSheet : VersionedRow
{
    public required string CutSheetId { get; set; }
    public string? Description { get; set; }
    public string? MaterialId { get; set; }
    public long? ImageFileId { get; set; }
    public TimeSpan? CutTime { get; set; }
    public decimal? LaserCost { get; set; }
    public string? Notes { get; set; }
    public bool Active { get; set; } = true;
}

public class ProductOnSheet : VersionedRow
{
    public required string CutSheetId { get; set; }
    public required string ProductId { get; set; }
    public int? Quantity { get; set; }
}

[Table("cut_sheet_files_for_sheets")]
public class CutSheetFile : VersionedRow
{
    public required string LaserId { get; set; }
    public required string CutSheetId { get; set; }
    public required string CutSheetFileId { get; set; }
}

[Table("brake_containers")]
public class BrakeContainer : VersionedRow
{
    public string? BrakeProfileId { get; set; }
    public int? Step { get; set; }
    public string? Description { get; set; }
    public long? BrakeContainerFileId { get; set; }
    public long? FmRecordId { get; set; }
}

[Table("finishing_containers")]
public class FinishingContainer : VersionedRow
{
    public string? ProductId { get; set; }
    public long? ContainerFileId { get; set; }
    public long? FmRecordId { get; set; }
}

[Table("weld_profiles_for_product")]
public class WeldProfileForProduct : VersionedRow
{
    public required string ProductId { get; set; }
    public required string WeldProfileId { get; set; }
    public int? Sequence { get; set; }
}

[Table("weld_profile_specs")]
public class WeldProfileSpec : VersionedRow
{
    public string? WeldProfileId { get; set; }
    public string? WelderId { get; set; }
    public decimal? Amperage { get; set; }
    public string? Wire { get; set; }
    public string? Gas { get; set; }
    public long? FmRecordId { get; set; }
}

[Table("weld_containers")]
public class WeldContainer : VersionedRow
{
    public string? WeldProfileId { get; set; }
    public long? ImageFileId { get; set; }
    public long? FmRecordId { get; set; }
}

public class TapToolingProfile : VersionedRow
{
    public required string ProductId { get; set; }
    public required string TapToolingId { get; set; }
    public int? Sequence { get; set; }
}

[Table("tap_tooling_containers")]
public class TapToolingContainer : VersionedRow
{
    public string? TapToolingId { get; set; }
    public long? ImageFileId { get; set; }
    public long? FmRecordId { get; set; }
}

// ---------------------------------------------------------------------------------------------------------------
// Jobs and production
// ---------------------------------------------------------------------------------------------------------------

public class Job : VersionedRow
{
    public int JobId { get; set; }
    public string? ProductId { get; set; }
    public int? QuantityOrdered { get; set; }
    public string? Customer { get; set; }
    public string? Description { get; set; }
    public string? JobStatusId { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateOnly? StartDate { get; set; }
    /// <summary>BR-REF-05: 1, 2 or 3. The database checks it.</summary>
    public int? Priority { get; set; }
    public string? ShippingId { get; set; }
    public string? CutSheetId { get; set; }
    public string? LaserId { get; set; }
    public DateOnly? LaserScheduleDate { get; set; }
    /// <summary>OP-JOB-05: why the job was canceled. The demo has no audit log, so the job keeps it.</summary>
    public string? CancelReason { get; set; }
}

public class SubJob : VersionedRow
{
    public int JobId { get; set; }
    public required string ProductId { get; set; }
    public int? PartQuantity { get; set; }
    public int? SheetQuantity { get; set; }
    public int? PartsShipped { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public class SubJobTask : VersionedRow
{
    public int JobId { get; set; }
    public required string ProductId { get; set; }
    public required string ProcessId { get; set; }
    public int ProcessSequence { get; set; }
    public required string TaskStatusId { get; set; }
    public int StatusSequence { get; set; }
    public DateOnly? ScheduleDate { get; set; }
}

/// <summary>A work interval at a station (brake, weld, blast, tap, finishing).</summary>
[Table("task_times")]
public class TaskTime : VersionedRow
{
    public int JobId { get; set; }
    public required string ProcessId { get; set; }
    public required string ProductId { get; set; }
    public DateTime TimeStart { get; set; }
    public DateTime? TimeStop { get; set; }
    public int? Quantity { get; set; }
    public long? RecordedByUserId { get; set; }
    public long? FmRecordId { get; set; }
}

[Table("laser_task_times")]
public class LaserRunRow : VersionedRow
{
    public int JobId { get; set; }
    public DateTime TimeStart { get; set; }
    public DateTime? TimeStop { get; set; }
    public long? RecordedByUserId { get; set; }
    public string? LaserId { get; set; }
    public string? CutSheetId { get; set; }
    public string? CutSheetFileId { get; set; }
    public long? FmRecordId { get; set; }
}
