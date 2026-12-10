using Kentico.Xperience.Admin.Base.FormAnnotations;

namespace Site.XperienceCustomization.UIPages.StagingGroups;

/// <summary>
/// Matches the native sync restoration controls. Scheduling postpones target
/// restoration, not source transfer or the selection of group members.
/// </summary>
[CommandConfirmationModel]
public sealed class StagingGroupSyncModel
{
    [DropDownComponent(Label = "Content to sync", Order = 1,
        Options = "False;Only items in group\nTrue;Items with their dependencies",
        ExplanationText = "Including dependencies can sync content outside this group and take longer. "
            + "In group-only sync, add any linked items you want to transfer to the group.")]
    [RequiredValidationRule]
    public string IncludeDependencies { get; set; } = bool.FalseString;

    [RadioGroupComponent(Order = 2, AriaLabel = "Restoration time",
        Options = "True;Restore on the target immediately\nFalse;Postpone restoration on the target")]
    public string RestoreNow { get; set; } = bool.TrueString;

    [DateTimeInputComponent(Label = "Restoration date and time", Order = 3)]
    [DateInFutureValidationRule]
    [VisibleIfEqualTo(nameof(RestoreNow), "False")]
    [RequiredValidationRule]
    public DateTime? ScheduledTime { get; set; }
}
