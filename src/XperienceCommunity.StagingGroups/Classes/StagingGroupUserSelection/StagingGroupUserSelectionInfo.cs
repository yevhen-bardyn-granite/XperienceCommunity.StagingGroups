using CMS.DataEngine;

using Site.XperienceCustomization.Classes.StagingGroup;

namespace Site.XperienceCustomization.Classes.StagingGroupUserSelection;

public partial class StagingGroupUserSelectionInfo
{
    protected override bool ValidateCodeName { get => false; set { } }
    protected override bool CheckUnique { get => false; set { } }

    static StagingGroupUserSelectionInfo()
    {
        TYPEINFO = new ObjectTypeInfo(typeof(IInfoProvider<StagingGroupUserSelectionInfo>), OBJECT_TYPE,
            "Site.StagingGroupUserSelection", nameof(StagingGroupUserSelectionID), null, null, null, null, null,
            nameof(StagingGroupUserSelectionGroupID), StagingGroupInfo.OBJECT_TYPE)
        {
            TouchCacheDependencies = true,
            DependsOn = [new ObjectDependency(nameof(StagingGroupUserSelectionUserID), "cms.user", ObjectDependencyEnum.Required)]
        };
        TYPEINFO.ContinuousIntegrationSettings.Enabled = false;
    }
}
