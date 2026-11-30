using CMS;

using Site.XperienceCustomization.Modules;

[assembly: RegisterModule(typeof(ClientSiteWebAdminRegistrationModule))]

namespace Site.XperienceCustomization.Modules;

public class ClientSiteWebAdminRegistrationModule() : AdminModule(nameof(ClientSiteWebAdminRegistrationModule))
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
