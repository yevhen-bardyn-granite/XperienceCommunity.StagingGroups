using CMS.DataEngine;

using Site.XperienceCustomization.Classes.StagingGroup;

namespace Site.XperienceCustomization.Classes.StagingGroupPage;

public partial class StagingGroupPageInfo
{
    protected override bool ValidateCodeName { get => false; set { } }
    protected override bool CheckUnique { get => false; set { } }

    static StagingGroupPageInfo()
    {
        // A page can belong to several groups/languages. Its GUID is a reference,
        // not the identity of this membership object.
        // Construct the descriptor without identity GUID/name columns from the
        // outset; changing them afterwards leaves inferred system-field flags.
        TYPEINFO = new ObjectTypeInfo(typeof(IInfoProvider<StagingGroupPageInfo>), OBJECT_TYPE,
            "Site.StagingGroupPage", nameof(StagingGroupPageID), null, null, null, null, null,
            nameof(StagingGroupPageGroupID), StagingGroupInfo.OBJECT_TYPE)
        {
            TouchCacheDependencies = true,
            DependsOn = [new ObjectDependency(nameof(StagingGroupPageWebsiteChannelID), "cms.websitechannel", ObjectDependencyEnum.Required)]
        };
        TYPEINFO.ContinuousIntegrationSettings.Enabled = false;
    }
}

