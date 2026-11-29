using CMS.DataEngine;

using Site.XperienceCustomization.Classes.StagingGroup;

namespace Site.XperienceCustomization.Classes.StagingGroupContentItem;

public partial class StagingGroupContentItemInfo
{
    protected override bool ValidateCodeName { get => false; set { } }
    protected override bool CheckUnique { get => false; set { } }

    static StagingGroupContentItemInfo()
    {
        TYPEINFO = new ObjectTypeInfo(typeof(IInfoProvider<StagingGroupContentItemInfo>), OBJECT_TYPE,
            "Site.StagingGroupContentItem", nameof(StagingGroupContentItemID), null, null, null, null, null,
            nameof(StagingGroupContentItemGroupID), StagingGroupInfo.OBJECT_TYPE)
        {
            TouchCacheDependencies = true
        };
        TYPEINFO.ContinuousIntegrationSettings.Enabled = false;
    }
}
