namespace BadIdea.Contracts;

// UI-03 Part Entry with the Laser, Brake and Blast tabs, UI-04 the brake profile dialog and UI-05 the blast profile
// dialog (OP-PROD-01 to OP-PROD-03). Paths use the surrogate id of the product. The brake and blast profile of a
// product are reached through the product (D-08: New and Edit open exactly the profile of this part).

public static class ProductApi
{
    /// <summary>The change scope of the part list and details. A product command also sends cut-sheets and jobs.</summary>
    public const string Scope = "products";

    /// <summary>The processes of the routing that a person can tick (BR-PROD-02, D-20). Laser is always the first step.</summary>
    public static readonly IReadOnlyList<string> RoutingProcesses = ["Brake", "Weld", "Blast", "Tap", "Finishing"];
}

/// <summary>The values of allowed_actions on a product, its profiles and their rows.</summary>
public static class ProductActions
{
    public const string Edit = "edit";
    public const string SetImage = "set_image";
    public const string AddToSheet = "add_to_sheet";
    public const string SetBrakeProfile = "set_brake_profile";
    public const string NewBrakeProfile = "new_brake_profile";
    public const string EditBrakeProfile = "edit_brake_profile";
    public const string AddStep = "add_step";
    public const string SetBlastProfile = "set_blast_profile";
    public const string NewBlastProfile = "new_blast_profile";
    public const string EditBlastProfile = "edit_blast_profile";
    public const string Remove = "remove";
}

/// <param name="Processes">The ticked processes, in the fixed order (D-20).</param>
public record ProductRow(long Id, string ProductId, string? Description, IReadOnlyList<string> Processes);

/// <summary>The product on a cut sheet (product_on_sheet). Edit and remove use the cut sheet routes of #3.</summary>
/// <param name="SheetId">The surrogate id of the cut sheet, for the cut sheet routes.</param>
public record ProductSheet(long Id, int Version, long SheetId, string CutSheetId, int? Quantity, IReadOnlyList<string> AllowedActions);

/// <param name="FileId">The step image (brake_container_file_id).</param>
public record BrakeStep(long Id, int Version, int? Step, string? Description, long? FileId, IReadOnlyList<string> AllowedActions);

/// <param name="UsedBy">The products that have this profile. An edit changes it for all of them.</param>
public record BrakeProfileDetail(
    long Id,
    int Version,
    string BrakeProfileId,
    string? Description,
    decimal? BrakeCost,
    IReadOnlyList<BrakeStep> Steps,
    IReadOnlyList<string> UsedBy);

public record BlastProfileDetail(long Id, int Version, string BlastProfileId, string? Description, decimal? BlastCost, IReadOnlyList<string> UsedBy);

/// <param name="UnitCost">Shown to each person in the demo: there are no roles (AP-10 is for later, #18).</param>
public record ProductDetail(
    long Id,
    int Version,
    string ProductId,
    string? Description,
    decimal? UnitCost,
    decimal? UnitPrice,
    long? ImageFileId,
    IReadOnlyList<string> Processes,
    IReadOnlyList<ProductSheet> Sheets,
    BrakeProfileDetail? Brake,
    BlastProfileDetail? Blast,
    IReadOnlyList<string> AllowedActions);

/// <summary>A cut sheet in the picker of the Laser tab.</summary>
public record SheetChoice(long Id, string CutSheetId, string? Description);

public record ProductChoices(
    IReadOnlyList<string> Processes,
    IReadOnlyList<Choice> BrakeProfiles,
    IReadOnlyList<Choice> BlastProfiles,
    IReadOnlyList<SheetChoice> CutSheets);

public record NewProduct(string? ProductId, string? Description, decimal? UnitCost, decimal? UnitPrice, IReadOnlyList<string>? Processes);

/// <summary>The fields of Part Detail, with the routing. The product id cannot change.</summary>
public record ProductEdit(int? Version, string? Description, decimal? UnitCost, decimal? UnitPrice, IReadOnlyList<string>? Processes);

public record ProductImageEdit(int? Version, long? FileId);

/// <summary>Selects an existing profile for the product, or none (null).</summary>
public record ProfileLink(int? Version, string? ProfileId);

/// <summary>A new brake profile, set on the product in the same command. Version is the version of the product.</summary>
public record NewBrakeProfile(int? Version, string? BrakeProfileId, string? Description, decimal? BrakeCost);

/// <summary>Version is the version of the profile. The profile id cannot change.</summary>
public record BrakeProfileEdit(int? Version, string? Description, decimal? BrakeCost);

public record NewBrakeStep(int? Step, string? Description, long? FileId);

/// <summary>The profile of a step cannot change (BR-PROD-04).</summary>
public record BrakeStepEdit(int? Version, int? Step, string? Description, long? FileId);

/// <summary>A new blast profile, set on the product in the same command. Version is the version of the product.</summary>
public record NewBlastProfile(int? Version, string? BlastProfileId, string? Description, decimal? BlastCost);

public record BlastProfileEdit(int? Version, string? Description, decimal? BlastCost);
