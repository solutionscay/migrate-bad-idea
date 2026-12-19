namespace BadIdea.Contracts;

// UI-03 Part Entry with the Laser, Brake, Weld, Blast, Tap and Finishing tabs, UI-04 the brake profile dialog and UI-05
// the blast profile dialog (OP-PROD-01 to OP-PROD-04). Paths use the surrogate id of the product. The brake and blast profile of a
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
    public const string LinkWeldProfile = "link_weld_profile";
    public const string LinkTapTooling = "link_tap_tooling";
    public const string AddFinishingImage = "add_finishing_image";
    /// <summary>On a weld profile of the part: add a specification.</summary>
    public const string AddSpec = "add_spec";
    /// <summary>On a weld profile or a tap tooling of the part: add an image.</summary>
    public const string AddImage = "add_image";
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

/// <summary>An image row of a weld profile, a tap tooling or the finishing of a part.</summary>
public record ProfileImage(long Id, int Version, long? FileId, IReadOnlyList<string> AllowedActions);

/// <summary>A specification of a weld profile (weld_profile_specs).</summary>
public record WeldSpec(long Id, int Version, string? WelderId, decimal? Amperage, string? Wire, string? Gas, IReadOnlyList<string> AllowedActions);

/// <summary>
/// A weld profile of the part (weld_profiles_for_product), with the specifications and images of the profile. Id and
/// Version are those of the link. The profile can be on more parts (UsedBy): a change of a specification or an image
/// shows on each of them.
/// </summary>
public record WeldLink(
    long Id,
    int Version,
    string WeldProfileId,
    string? Description,
    int? Sequence,
    IReadOnlyList<WeldSpec> Specs,
    IReadOnlyList<ProfileImage> Images,
    IReadOnlyList<string> UsedBy,
    IReadOnlyList<string> AllowedActions);

/// <summary>A tap tooling of the part (tap_tooling_profile), with the description, notes and images of the tooling.</summary>
public record TapLink(
    long Id,
    int Version,
    string TapToolingId,
    string? Description,
    string? Notes,
    int? Sequence,
    IReadOnlyList<ProfileImage> Images,
    IReadOnlyList<string> UsedBy,
    IReadOnlyList<string> AllowedActions);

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
    string? FinishingNotes,
    IReadOnlyList<WeldLink> Welds,
    IReadOnlyList<TapLink> Taps,
    IReadOnlyList<ProfileImage> FinishingImages,
    IReadOnlyList<string> AllowedActions);

/// <summary>A cut sheet in the picker of the Laser tab.</summary>
public record SheetChoice(long Id, string CutSheetId, string? Description);

public record ProductChoices(
    IReadOnlyList<string> Processes,
    IReadOnlyList<Choice> BrakeProfiles,
    IReadOnlyList<Choice> BlastProfiles,
    IReadOnlyList<SheetChoice> CutSheets,
    IReadOnlyList<Choice> WeldProfiles,
    IReadOnlyList<Choice> TapTooling,
    IReadOnlyList<string> Welders);

public record NewProduct(string? ProductId, string? Description, decimal? UnitCost, decimal? UnitPrice, IReadOnlyList<string>? Processes);

/// <summary>The fields of Part Detail, with the routing. The product id cannot change.</summary>
/// <param name="FinishingNotes">The notes of the Finishing tab. Null keeps them; an empty text removes them.</param>
public record ProductEdit(int? Version, string? Description, decimal? UnitCost, decimal? UnitPrice, IReadOnlyList<string>? Processes,
    string? FinishingNotes = null);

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

/// <summary>Links an existing weld profile to the part, at a place in the order (BR-PROD-06: the sequence is required).</summary>
public record NewWeldLink(string? WeldProfileId, int? Sequence);

/// <summary>Links an existing tap tooling to the part, at a place in the order (BR-PROD-06).</summary>
public record NewTapLink(string? TapToolingId, int? Sequence);

/// <summary>The place of a weld profile or a tap tooling in the order of the part. Version is the version of the link.</summary>
public record LinkEdit(int? Version, int? Sequence);

/// <summary>A new specification of a weld profile of the part. The profile comes from the path (BR-PROD-04).</summary>
public record NewWeldSpec(string? WelderId, decimal? Amperage, string? Wire, string? Gas);

public record WeldSpecEdit(int? Version, string? WelderId, decimal? Amperage, string? Wire, string? Gas);

/// <summary>A new image row for an uploaded file. The parent comes from the path (BR-PROD-04).</summary>
public record NewImage(long? FileId);
