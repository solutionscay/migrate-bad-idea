using System.ComponentModel.DataAnnotations.Schema;

namespace BadIdea.Server.Data;

// Table and column names come from migration/plan/04_database_schema.sql (the context maps PascalCase to snake_case).
// Only the tables and columns that the laser queue needs are here.

public abstract class VersionedRow
{
    public long Id { get; set; }
    public int RowVersion { get; set; } = 1;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class AppUser
{
    public long Id { get; set; }
    public required string DisplayName { get; set; }
    public required string RoleCode { get; set; }
    public bool Active { get; set; } = true;
}

public class StoredFile
{
    public long Id { get; set; }
    public required string Filename { get; set; }
    public required string ContentType { get; set; }
    public required byte[] Content { get; set; }
}

public class OrderStatus
{
    public long Id { get; set; }
    public required string StatusId { get; set; }
    public int Sequence { get; set; }
}

public class ProcessStatus
{
    public long Id { get; set; }
    public required string StatusId { get; set; }
    public int Sequence { get; set; }
}

[Table("process_id")]
public class Process
{
    public const string Laser = "Laser";
    /// <summary>FileMaker pseudo-process. Old jobs have it; new jobs use sub_job.completed_at (BR-STATION-08).</summary>
    public const string CompletedMarker = "Completed";

    public long Id { get; set; }
    public required string ProcessId { get; set; }
    public int Sequence { get; set; }
}

public class Shipping
{
    public long Id { get; set; }
    public required string ShippingId { get; set; }
    public string? Description { get; set; }
}

public class Material
{
    public long Id { get; set; }
    public required string MaterialId { get; set; }
    public string? Description { get; set; }
}

public class Laser : VersionedRow
{
    public required string LaserId { get; set; }
    public int? JobInWork { get; set; }
}

public class Product
{
    public long Id { get; set; }
    public required string ProductId { get; set; }
    public string? Description { get; set; }
}

public class ProductProcess
{
    public long Id { get; set; }
    public required string ProductId { get; set; }
    public required string ProcessId { get; set; }
}

public class CutSheet
{
    public long Id { get; set; }
    public required string CutSheetId { get; set; }
    public string? Description { get; set; }
    public string? MaterialId { get; set; }
    public string? Notes { get; set; }
    public long? ImageFileId { get; set; }
}

public class ProductOnSheet
{
    public long Id { get; set; }
    public required string CutSheetId { get; set; }
    public required string ProductId { get; set; }
    public int? Quantity { get; set; }
}

[Table("cut_sheet_files_for_sheets")]
public class CutSheetFile
{
    public long Id { get; set; }
    public required string LaserId { get; set; }
    public required string CutSheetId { get; set; }
    public required string CutSheetFileId { get; set; }
}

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
    public int? Priority { get; set; }
    public string? ShippingId { get; set; }
    public string? CutSheetId { get; set; }
    public string? LaserId { get; set; }
    public DateOnly? LaserScheduleDate { get; set; }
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
}
