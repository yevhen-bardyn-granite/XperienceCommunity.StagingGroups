using CMS.DataEngine;
using CMS.Membership;
using CMS.ContentSynchronization;
using Kentico.Xperience.Admin.Base.Authentication;

using Microsoft.Extensions.Options;

using Site.XperienceCustomization.Classes.StagingGroup;
using Site.XperienceCustomization.Features.StagingGroups;
using Site.XperienceCustomization.Modules;
using Site.XperienceCustomization.UIPages.StagingGroups;

[assembly: UIPage(typeof(StagingGroupsListingPage), PageParameterConstants.PARAMETERIZED_SLUG,
    typeof(StagingGroupPagesPage), "Group items", ClientSiteWebAdminRegistrationModule.ClientModuleName + "/StagingGroupPages", 20)]

namespace Site.XperienceCustomization.UIPages.StagingGroups;

[UIEvaluatePermission(SystemPermissions.VIEW)]
[UINavigation(false)]
public sealed class StagingGroupPagesPage(
    IInfoProvider<StagingGroupInfo> groups,
    IStagingGroupService staging,
    IStagingGroupContentItemService contentItems,
    IUIPermissionEvaluator permissions,
    IOptions<ContentSynchronizationOptions> synchronizationOptions,
    IStagingPageSynchronization synchronization,
    IStagingGroupStatusService status,
    IAuthenticatedUserAccessor users,
    IPageLinkGenerator links) : Page<StagingGroupPagesProperties>
{
    [PageParameter(typeof(IntPageModelBinder), typeof(StagingGroupPagesPage))]
    public int GroupId { get; set; }

    public override async Task<StagingGroupPagesProperties> ConfigureTemplateProperties(StagingGroupPagesProperties properties)
    {
        var group = await groups.GetAsync(GroupId) ?? throw new InvalidOperationException("The staging group no longer exists.");
        properties.GroupId = GroupId;
        properties.GroupName = group.StagingGroupName;
        properties.Run = StagingGroupRunPresentation.Describe(StagingGroupStatusService.Read(group).Run);
        properties.CanResolveInterrupted = (await users.Get()).IsAdministrator();
        properties.Pages = (await staging.GetPages(GroupId)).Concat(await contentItems.GetRows(GroupId))
            .OrderByDescending(item => item.AddedWhen).ToList();
        properties.BackUrl = links.GetPath<StagingGroupsListingPage>();
        properties.CanDelete = (await permissions.Evaluate(SystemPermissions.DELETE)).Succeeded;
        properties.CanSynchronize = (await permissions.Evaluate(StagingGroupsApplication.SynchronizePermission)).Succeeded;
        return properties;
    }

    [PageCommand(Permission = SystemPermissions.VIEW)]
    public async Task<ICommandResponse<StagingGroupRunProgress?>> GetGroupRun(CancellationToken cancellationToken)
    {
        var group = await groups.GetAsync(GroupId, cancellationToken);
        return ResponseFrom(group is null ? null : StagingGroupRunPresentation.Describe(StagingGroupStatusService.Read(group).Run));
    }

    [PageCommand(Permission = StagingGroupsApplication.SynchronizePermission)]
    public async Task<ICommandResponse<StagingGroupRunProgress?>> RetryGroupRestore(StagingGroupRunArguments arguments,
        CancellationToken cancellationToken)
    {
        try
        {
            var requested = await status.RetryGroupRestore(GroupId, arguments.RunId, cancellationToken);
            var response = await GetGroupRun(cancellationToken);
            return requested ? response.AddSuccessMessage("Target group restoration retry requested.") : response;
        }
        catch (StagingGroupPageUnavailableException exception)
        {
            return (await GetGroupRun(cancellationToken)).AddErrorMessage(exception.Message);
        }
    }

    [PageCommand(Permission = StagingGroupsApplication.SynchronizePermission)]
    public async Task<ICommandResponse<StagingGroupRunProgress?>> CloseInterruptedRun(StagingGroupRunArguments arguments,
        CancellationToken cancellationToken)
    {
        await status.ResolveInterrupted(GroupId, arguments.RunId, cancellationToken);
        return await GetGroupRun(cancellationToken);
    }

    [PageCommand(Permission = SystemPermissions.DELETE)]
    public async Task<ICommandResponse<StagingGroupItemArguments?>> RemoveItem(StagingGroupItemArguments item)
    {
        try
        {
            var removed = item.Kind switch
            {
                StagingGroupItemKinds.Page => await staging.RemovePage(GroupId, item.MembershipId),
                StagingGroupItemKinds.ContentItem => await contentItems.Remove(GroupId, item.MembershipId),
                _ => throw new ArgumentException("Unknown staging group item kind.")
            };
            return ResponseFrom<StagingGroupItemArguments?>(item)
                .AddSuccessMessage(removed ? "Item removed from the staging group." : "This entry is no longer in the staging group.");
        }
        catch (Exception exception) when (exception is StagingGroupLockedException or StagingGroupNotFoundException)
        {
            return ResponseFrom<StagingGroupItemArguments?>(null).AddErrorMessage(exception.Message);
        }
    }

    [PageCommand(Permission = StagingGroupsApplication.SynchronizePermission)]
    public async Task<ICommandResponse> SyncItem(StagingGroupItemArguments item, CancellationToken cancellationToken)
    {
        var source = synchronizationOptions.Value.Source;
        if (!source.Enabled || string.IsNullOrWhiteSpace(source.Secret) || source.Secret.Length < 32 ||
            !Uri.TryCreate(source.TargetUrl, UriKind.Absolute, out var target) || target.Scheme != Uri.UriSchemeHttps)
        {
            return Response().AddErrorMessage("Content synchronization is not configured. Configure this environment as a content sync source and set its next environment first.");
        }

        try
        {
            var result = item.Kind switch
            {
                StagingGroupItemKinds.Page => await synchronization.Start(
                    await staging.GetGroupPage(GroupId, item.MembershipId, cancellationToken), cancellationToken),
                StagingGroupItemKinds.ContentItem => await synchronization.StartContentItem(
                    await contentItems.GetGroupItem(GroupId, item.MembershipId, cancellationToken), cancellationToken),
                _ => throw new ArgumentException("Unknown staging group item kind.")
            };
            return ResponseFrom(result);
        }
        catch (StagingGroupPageUnavailableException exception)
        {
            return Response().AddErrorMessage(exception.Message);
        }

    }

    [PageCommand(Permission = StagingGroupsApplication.SynchronizePermission)]
    public async Task<ICommandResponse<StagingSyncProgress>> GetSyncProgress(StagingSyncProgressArguments arguments,
        CancellationToken cancellationToken) => ResponseFrom(await synchronization.GetProgress(arguments.SynchronizationGuid, cancellationToken));
}

public sealed class StagingGroupRunArguments
{
    public Guid RunId { get; set; }
}

public sealed class StagingSyncProgressArguments
{
    public Guid SynchronizationGuid { get; set; }
}

public sealed class StagingGroupItemArguments
{
    public int MembershipId { get; set; }
    public string Kind { get; set; } = StagingGroupItemKinds.Page;
}

public sealed class StagingGroupPagesProperties : TemplateClientProperties
{
    public int GroupId { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public string BackUrl { get; set; } = string.Empty;
    public bool CanDelete { get; set; }
    public bool CanSynchronize { get; set; }
    public bool CanResolveInterrupted { get; set; }
    public StagingGroupRunProgress? Run { get; set; }
    public IReadOnlyList<StagingGroupPageRow> Pages { get; set; } = [];
}
