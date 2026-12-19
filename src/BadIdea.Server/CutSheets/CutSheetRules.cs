using BadIdea.Contracts;
using BadIdea.Server.Api;

namespace BadIdea.Server.CutSheets;

/// <summary>
/// BR-CUT-01 to BR-CUT-04. The commands use these checks, and the same checks make allowed_actions, so the buttons of
/// the client agree with the server. There are no roles in the demo (AP-03 is for later, #18): each person may edit.
/// </summary>
public static class CutSheetRules
{
    public static readonly IReadOnlyList<string> SheetActions =
        [CutSheetActions.Edit, CutSheetActions.SetImage, CutSheetActions.AddPart, CutSheetActions.AddFile];

    public static readonly IReadOnlyList<string> RowActions = [CutSheetActions.Edit, CutSheetActions.Remove];

    /// <summary>A program file that a job uses (same sheet and laser) cannot be removed: the job needs it (BR-JOB-04).</summary>
    public static IReadOnlyList<string> FileActions(IReadOnlyList<int> usedByJobs) =>
        usedByJobs.Count == 0 ? RowActions : [CutSheetActions.Edit];

    public static RefusedException FileInUse(string laserId, IReadOnlyList<int> jobs) => Refusals.Conflict(ErrorCodes.InUse,
        $"The program file for {laserId} cannot be removed: job{(jobs.Count == 1 ? "" : "s")} {string.Join(", ", jobs)} " +
        $"use{(jobs.Count == 1 ? "s" : "")} this cut sheet on {laserId}.");

    /// <summary>A value is missing or not valid (422), with the field it is about.</summary>
    public static RefusedException Invalid(string field, string code, string detail) =>
        new(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, [new FieldError(field, code)]);

    /// <summary>Trims the text; an empty text is null.</summary>
    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
