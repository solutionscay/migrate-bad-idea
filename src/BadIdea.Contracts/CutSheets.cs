namespace BadIdea.Contracts;

// UI-06 Cut Sheet Entry (OP-CUT-01, OP-CUT-02) and the file upload (A#89) that the master data screens share.
// Paths use the surrogate id of a row (plan 05); the cut sheet id is a field.

public static class CutSheetApi
{
    /// <summary>The change scope of the cut sheet list and details. A cut sheet command also sends laser and jobs.</summary>
    public const string Scope = "cut-sheets";
}

/// <summary>The values of allowed_actions on a cut sheet and its rows.</summary>
public static class CutSheetActions
{
    public const string Edit = "edit";
    public const string SetImage = "set_image";
    public const string AddPart = "add_part";
    public const string AddFile = "add_file";
    public const string Remove = "remove";
}

/// <summary>The refusals of the upload (plan 05: 413 file_too_large, 415 unsupported_type).</summary>
public static class UploadErrorCodes
{
    public const string FileTooLarge = "file_too_large";
    public const string UnsupportedType = "unsupported_type";
}

public static class UploadLimits
{
    /// <summary>OD-05-10: 20 MB.</summary>
    public const long MaxBytes = 20L * 1024 * 1024;

    /// <summary>The form field of the file in POST /files.</summary>
    public const string FormField = "file";
}

/// <param name="ProductIds">The products on the sheet, for the product filter.</param>
public record CutSheetRow(long Id, string CutSheetId, string? Description, string? MaterialId, IReadOnlyList<string> ProductIds);

public record CutSheetPart(long Id, int Version, string ProductId, string? ProductDescription, int? Quantity, IReadOnlyList<string> AllowedActions);

/// <param name="UsedByJobs">The jobs with this cut sheet and this laser. While there is one, the file cannot be removed.</param>
/// <param name="LaserAverageSeconds">The average of the closed laser runs with this sheet and file (v_cut_sheet_file_laser_stats).</param>
public record CutSheetProgramFile(
    long Id,
    int Version,
    string LaserId,
    string CutSheetFileId,
    double? LaserAverageSeconds,
    IReadOnlyList<int> UsedByJobs,
    IReadOnlyList<string> AllowedActions);

public record CutSheetDetail(
    long Id,
    int Version,
    string CutSheetId,
    string? Description,
    string? MaterialId,
    string? MaterialDescription,
    string? Notes,
    long? ImageFileId,
    IReadOnlyList<CutSheetPart> Parts,
    IReadOnlyList<CutSheetProgramFile> Files,
    IReadOnlyList<string> AllowedActions);

public record NewCutSheet(string? CutSheetId, string? Description, string? MaterialId, string? Notes);

/// <summary>The editable fields of a sheet. All are sent; the id cannot change (OD-06-18).</summary>
public record CutSheetEdit(int? Version, string? Description, string? MaterialId, string? Notes);

/// <param name="FileId">A file from POST /files. Null removes the image from the sheet; the file stays (D-10).</param>
public record CutSheetImageEdit(int? Version, long? FileId);

public record NewCutSheetPart(string? ProductId, int? Quantity);

public record CutSheetPartEdit(int? Version, int? Quantity);

public record NewProgramFile(string? LaserId, string? CutSheetFileId);

public record ProgramFileEdit(int? Version, string? CutSheetFileId);

/// <summary>A value of a picker: an id and its description.</summary>
public record Choice(string Id, string? Description);

/// <summary>The values of the pickers of Cut Sheet Entry, in one read.</summary>
public record CutSheetChoices(IReadOnlyList<Choice> Materials, IReadOnlyList<Choice> Products, IReadOnlyList<string> Lasers);

/// <summary>The answer of POST /files.</summary>
public record StoredFileInfo(long FileId, string Filename, string ContentType, long SizeBytes, string Sha256);
