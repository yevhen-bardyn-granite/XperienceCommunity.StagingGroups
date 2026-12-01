using CMS;

using StagingGroups.Modules;

[assembly: RegisterModule(typeof(XperienceCommunityStagingGroupsAdminRegistrationModule))]

namespace StagingGroups.Modules;

public class XperienceCommunityStagingGroupsAdminRegistrationModule() : AdminModule(nameof(XperienceCommunityStagingGroupsAdminRegistrationModule))
{
    private const string Organization = "staginggroups";
    private const string ProjectName = "admin";
    internal const string ClientModuleName = "@" + Organization + "/" + ProjectName;

    protected override void OnInit()
    {
        base.OnInit();
        RegisterClientModule(Organization, ProjectName);
    }
}
