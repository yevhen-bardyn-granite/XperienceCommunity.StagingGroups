using CMS.Membership;

using Site.XperienceCustomization.UIPages.StagingGroups;

[assembly: UIApplication(
    identifier: StagingGroupsApplication.Identifier,
    type: typeof(StagingGroupsApplication),
    slug: "staging-groups",
    name: "Staging groups",
    category: BaseApplicationCategories.CONTENT_MANAGEMENT,
    icon: Icons.Folder,
    templateName: TemplateNames.SECTION_LAYOUT)]

namespace Site.XperienceCustomization.UIPages.StagingGroups;

[UIPermission(SystemPermissions.VIEW)]
[UIPermission(SystemPermissions.CREATE)]
[UIPermission(SystemPermissions.DELETE)]
[UIPermission(StagingGroupsApplication.SynchronizePermission)]
[UIPermission(StagingGroupsApplication.ViewSyncHistoryPermission)]
public sealed class StagingGroupsApplication : ApplicationPage
{
    public const string Identifier = "Site.StagingGroups";
    public const string SynchronizePermission = "Synchronize";
    public const string ViewSyncHistoryPermission = "ViewSyncHistory";
}
