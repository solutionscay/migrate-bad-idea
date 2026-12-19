using BadIdea.Contracts;
using BadIdea.Server.Api;

namespace BadIdea.Server.Products;

/// <summary>
/// BR-PROD-01 to BR-PROD-06. The commands use these checks, and the same checks make allowed_actions, so
/// the buttons of the client agree with the server. There are no roles in the demo (AP-03, AP-10 are for later, #18).
/// </summary>
public static class ProductRules
{
    public static readonly IReadOnlyList<string> RowActions = [ProductActions.Edit, ProductActions.Remove];

    /// <summary>An image row has no field to edit: it is added or removed.</summary>
    public static readonly IReadOnlyList<string> ImageActions = [ProductActions.Remove];

    /// <summary>A weld profile of the part: its place in the order, the removal of the link, new specs and images.</summary>
    public static readonly IReadOnlyList<string> WeldLinkActions = [ProductActions.Edit, ProductActions.Remove, ProductActions.AddSpec, ProductActions.AddImage];

    /// <summary>A tap tooling of the part: its place in the order, the removal of the link (BR-PROD-05), new images.</summary>
    public static readonly IReadOnlyList<string> TapLinkActions = [ProductActions.Edit, ProductActions.Remove, ProductActions.AddImage];

    /// <summary>Edit and Add Step need a brake profile; Edit of the blast profile needs a blast profile.</summary>
    public static IReadOnlyList<string> ProductActionsFor(bool hasBrake, bool hasBlast)
    {
        List<string> actions = [ProductActions.Edit, ProductActions.SetImage, ProductActions.AddToSheet,
            ProductActions.SetBrakeProfile, ProductActions.NewBrakeProfile, ProductActions.SetBlastProfile, ProductActions.NewBlastProfile,
            ProductActions.LinkWeldProfile, ProductActions.LinkTapTooling, ProductActions.AddFinishingImage];
        if (hasBrake) actions.AddRange([ProductActions.EditBrakeProfile, ProductActions.AddStep]);
        if (hasBlast) actions.Add(ProductActions.EditBlastProfile);
        return actions;
    }

    /// <summary>The processes in the fixed order of D-20 (Laser, Brake, Weld, Blast, Tap, Finishing), without Laser.</summary>
    public static List<string> InOrder(IEnumerable<string> processes)
    {
        var set = processes.ToHashSet();
        return ProductApi.RoutingProcesses.Where(set.Contains).ToList();
    }

    /// <summary>
    /// BR-PROD-02: only Brake, Weld, Blast, Tap and Finishing can be ticked. Laser is always the first step and has no
    /// check box; "Completed" is not a process of the routing (BR-STATION-08).
    /// </summary>
    public static List<string> Routing(IReadOnlyList<string>? processes)
    {
        var ticked = (processes ?? []).Select(p => p?.Trim() ?? "").ToList();
        foreach (var process in ticked)
            if (!ProductApi.RoutingProcesses.Contains(process))
                throw Invalid("processes", "unknown", process == "Laser"
                    ? "Laser is always the first step of a part. It has no check box."
                    : $"{(process == "" ? "An empty value" : process)} is not a process of the routing. Tick Brake, Weld, Blast, Tap or Finishing.");
        return InOrder(ticked);
    }

    /// <summary>A cost or a price is 0 or more. Empty is allowed.</summary>
    public static void CheckMoney(decimal? value, string field, string name)
    {
        if (value < 0) throw Invalid(field, "must_not_be_negative", $"The {name} must be 0 or more.");
    }

    /// <summary>BR-PROD-06: the place in the order of a weld profile or a tap tooling is a whole number greater than 0.</summary>
    public static int Sequence(int? sequence) =>
        sequence is > 0 ? sequence.Value : throw Invalid("sequence", "required", "Type the sequence, a whole number greater than 0.");

    /// <summary>A value is missing or not valid (422), with the field it is about.</summary>
    public static RefusedException Invalid(string field, string code, string detail) =>
        new(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, [new FieldError(field, code)]);

    /// <summary>Trims the text; an empty text is null.</summary>
    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
