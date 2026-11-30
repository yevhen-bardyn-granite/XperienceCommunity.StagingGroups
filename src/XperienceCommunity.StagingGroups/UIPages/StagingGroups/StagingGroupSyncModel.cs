using Kentico.Xperience.Admin.Base.FormAnnotations;

namespace Site.XperienceCustomization.UIPages.StagingGroups;

/// <summary>
/// Matches the native sync restoration controls. Scheduling postpones target
/// restoration, not source transfer or the selection of group members.
/// </summary>
[CommandConfirmationModel]
public sealed class StagingGroupSyncModel
{
    [RadioGroupComponent(Order = 1, AriaLabel = "Restoration time",
        Options = "True;Restore on the target immediately\nFalse;Postpone restoration on the target")]
    public string RestoreNow { get; set; } = bool.TrueString;

    [DateTimeInputComponent(Label = "Restoration date and time", Order = 2)]
    [DateInFutureValidationRule]
    [VisibleIfEqualTo(nameof(RestoreNow), "False")]
    [RequiredValidationRule]
    public DateTime? ScheduledTime { get; set; }
}
