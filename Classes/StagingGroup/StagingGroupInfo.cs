using CMS.DataEngine;
using CMS.Helpers;

namespace Site.XperienceCustomization.Classes.StagingGroup;

public partial class StagingGroupInfo
{
    [DatabaseField]
    public string StagingGroupStatus
    {
        get => ValidationHelper.GetString(GetValue(nameof(StagingGroupStatus)), "New");
        set => SetValue(nameof(StagingGroupStatus), value);
    }

    // Durable baseline and synchronization IDs; not an editable administration field.
    [DatabaseField]
    public string StagingGroupStatusData
    {
        get => ValidationHelper.GetString(GetValue(nameof(StagingGroupStatusData)), string.Empty);
        set => SetValue(nameof(StagingGroupStatusData), value);
    }

    protected override bool ValidateCodeName { get => false; set { } }
    protected override bool CheckUnique { get => false; set { } }

    static StagingGroupInfo()
    {
        // Names are display labels, not unique object code names.
        TYPEINFO.CodeNameColumn = nameof(StagingGroupName);
        TYPEINFO.DisplayNameColumn = nameof(StagingGroupName);
        TYPEINFO.ContinuousIntegrationSettings.Enabled = false;
    }
}
