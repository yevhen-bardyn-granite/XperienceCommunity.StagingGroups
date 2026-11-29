using System.Text.Json;

using CMS;
using CMS.ContentEngine;
using CMS.DataEngine;
using CMS.Membership;
using CMS.Websites;

using Kentico.Xperience.Admin.Base.Authentication;
using Kentico.Xperience.Admin.Websites;
using Kentico.Xperience.Admin.Websites.UIPages;

using Site.XperienceCustomization.Classes.StagingGroup;
using Site.XperienceCustomization.Classes.StagingGroupPage;
using Site.XperienceCustomization.Features.StagingGroups;


namespace Site.XperienceCustomization.Features.StagingGroups;

public sealed class StagingGroupService(
    IInfoProvider<StagingGroupInfo> groups,
    IInfoProvider<StagingGroupPageInfo> memberships,
    IInfoProvider<WebsiteChannelInfo> channels,
    IInfoProvider<ChannelInfo> channelDefinitions,
    IInfoProvider<UserRoleInfo> userRoles,
    IAuthenticatedUserAccessor users,
    IWebPageManagerFactory pageManagers,
    IWebPageAclManagerFactory aclManagers,
    IStagingGroupContentItemService contentMemberships,
    IStagingGroupUserSelectionService userSelections,
    IContentQueryExecutor contentQueryExecutor,
    IPageLinkGenerator links) : IStagingGroupService
{
    public async Task<bool> HasGroups(CancellationToken cancellationToken = default) =>
        (await groups.Get().TopN(1).GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).Any();

    public async Task<IReadOnlyList<StagingGroupInfo>> GetGroups(CancellationToken cancellationToken = default) =>
        (await groups.Get().OrderBy(nameof(StagingGroupInfo.StagingGroupName))
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).ToList();

    public async Task<StagingGroupInfo> CreateGroup(string name, CancellationToken cancellationToken = default)
    {
        name = name.Trim();
        if (name.Length is 0 or > 200)
        {
            throw new ArgumentException("Enter a group name of up to 200 characters.", nameof(name));
        }

        var user = await users.Get();
        var group = new StagingGroupInfo
        {
            StagingGroupGUID = Guid.NewGuid(),
            StagingGroupName = name,
            StagingGroupStatus = StagingGroupStatuses.New,
            StagingGroupStatusData = JsonSerializer.Serialize(new StagingGroupStatusState()),
            StagingGroupCreatedWhen = DateTime.Now,
            StagingGroupCreatedByUserID = user.UserID
        };
        using var connection = new CMSConnectionScope(true);
        connection.Open();
        connection.Connection.BeginTransaction(System.Data.IsolationLevel.Serializable);
        try
        {
            // Use the same name comparison and locks as the incoming group merge.
            var existing = await StagingGroupWrites.LockedGroups(groups).Columns(nameof(StagingGroupInfo.StagingGroupName))
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
            if (existing.Any(candidate => StagingGroupWrites.NameMatches(candidate, name)))
            {
                throw new StagingGroupPageUnavailableException("A staging group with this name already exists.");
            }

            await groups.SetAsync(group, cancellationToken);
            connection.Connection.CommitTransaction();
            return group;
        }
        catch
        {
            connection.Connection.RollbackTransaction();
            throw;
        }
    }

    public async Task<StagingPage> GetPage(int channelId, int pageId, string language, CancellationToken cancellationToken = default)
    {
        var user = await users.Get();
        var manager = pageManagers.Create(channelId, user.UserID);
        var metadata = await manager.GetWebPageMetadata(pageId, cancellationToken);
        if (metadata is null || metadata.WebsiteChannelID != channelId || metadata.ContentItemID <= 0 || metadata.ContentTypeID <= 0)
        {
            throw new InvalidOperationException("The page is no longer available in this channel.");
        }

        if (!await CanReadPage(channelId, pageId, cancellationToken))
        {
            throw new ForbiddenAccessException();
        }

        // This also rejects folders and missing language variants; no fallback is used.
        var variant = await manager.GetContentItemLanguageMetadata(pageId, language, cancellationToken);
        if (variant is null)
        {
            throw new InvalidOperationException("The selected language variant is no longer available.");
        }
        return new StagingPage(metadata, language, variant.DisplayName);
    }

    public Task<bool> AddPage(int groupId, StagingPage page, CancellationToken cancellationToken = default) =>
        StagingGroupWrites.ChangeMembership(groups, groupId, async () =>
        {
            var existing = await memberships.Get()
                .WhereEquals(nameof(StagingGroupPageInfo.StagingGroupPageGroupID), groupId)
                .WhereEquals(nameof(StagingGroupPageInfo.StagingGroupPageWebPageGUID), page.Metadata.WebPageGUID)
                .WhereEquals(nameof(StagingGroupPageInfo.StagingGroupPageLanguageName), page.Language)
                .TopN(1).GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
            if (existing.Any()) return false;

            await memberships.SetAsync(new StagingGroupPageInfo
            {
                StagingGroupPageGroupID = groupId,
                StagingGroupPageWebPageGUID = page.Metadata.WebPageGUID,
                StagingGroupPageLanguageName = page.Language,
                StagingGroupPageWebsiteChannelID = page.Metadata.WebsiteChannelID,
                StagingGroupPageLastCapturedWhen = DateTime.Now
            }, cancellationToken);
            return true;
        }, cancellationToken);

    public async Task<bool> DeleteGroup(int groupId, CancellationToken cancellationToken = default)
    {
        // Keep membership cleanup and group deletion atomic with additions.
        using var connection = new CMSConnectionScope(true);
        connection.Open();
        connection.Connection.BeginTransaction(System.Data.IsolationLevel.Serializable);
        try
        {
            var group = await StagingGroupWrites.GetLocked(groups, groupId, cancellationToken);
            if (group is null)
            {
                connection.Connection.CommitTransaction();
                return false;
            }
            StagingGroupWrites.EnsureEditable(group);

            var entries = await memberships.Get()
                .WhereEquals(nameof(StagingGroupPageInfo.StagingGroupPageGroupID), groupId)
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
            foreach (var entry in entries)
            {
                await memberships.DeleteAsync(entry, cancellationToken);
            }
            await contentMemberships.DeleteGroupMemberships(groupId, cancellationToken);
            await userSelections.DeleteGroupSelections(groupId, cancellationToken);
            await groups.DeleteAsync(group, cancellationToken);
            connection.Connection.CommitTransaction();
            return true;
        }
        catch
        {
            connection.Connection.RollbackTransaction();
            throw;
        }
    }

    public Task<bool> RemovePage(int groupId, int membershipId, CancellationToken cancellationToken = default) =>
        StagingGroupWrites.ChangeMembership(groups, groupId, async () =>
        {
            var entry = await memberships.GetAsync(membershipId, cancellationToken);
            if (entry is null || entry.StagingGroupPageGroupID != groupId) return false;

            await memberships.DeleteAsync(entry, cancellationToken);
            return true;
        }, cancellationToken);

    public async Task<StagingPage> GetGroupPage(int groupId, int membershipId, CancellationToken cancellationToken = default)
    {
        var entry = await memberships.GetAsync(membershipId, cancellationToken);
        if (entry is null || entry.StagingGroupPageGroupID != groupId || await groups.GetAsync(groupId, cancellationToken) is null)
        {
            throw new StagingGroupPageUnavailableException("This page is no longer in the staging group. Refresh the group and try again.");
        }

        var query = new ContentItemQueryBuilder()
            .ForContentTypes(parameters => parameters.ForWebsite())
            .Parameters(parameters => parameters.Where(where => where.WhereEquals(nameof(WebPageFields.WebPageItemGUID), entry.StagingGroupPageWebPageGUID)))
            .InLanguage(entry.StagingGroupPageLanguageName);
        var pages = await contentQueryExecutor.GetWebPageResult(query, data => data.WebPageItemID,
            new ContentQueryExecutionOptions { ForPreview = true, IncludeSecuredItems = true }, cancellationToken);
        var pageId = pages.SingleOrDefault();
        if (pageId <= 0)
        {
            throw new StagingGroupPageUnavailableException("The page or its saved language variant is no longer available.");
        }

        return await GetPage(entry.StagingGroupPageWebsiteChannelID, pageId, entry.StagingGroupPageLanguageName, cancellationToken);
    }

    public async Task<IReadOnlyList<StagingGroupPageRow>> GetPages(int groupId, CancellationToken cancellationToken = default)
    {
        var entries = (await memberships.Get()
            .WhereEquals(nameof(StagingGroupPageInfo.StagingGroupPageGroupID), groupId)
            .OrderByDescending(nameof(StagingGroupPageInfo.StagingGroupPageLastCapturedWhen))
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).ToList();
        var definitions = (await channelDefinitions.Get().GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .ToDictionary(channel => channel.ChannelID, channel => channel.ChannelDisplayName);
        var channelNames = (await channels.Get().GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .ToDictionary(channel => channel.WebsiteChannelID, channel => definitions.GetValueOrDefault(channel.WebsiteChannelChannelID));
        var rows = new List<StagingGroupPageRow>();
        var user = await users.Get();

        foreach (var languageEntries in entries.GroupBy(entry => entry.StagingGroupPageLanguageName))
        {
            var query = new ContentItemQueryBuilder()
                .ForContentTypes(parameters => parameters.ForWebsite())
                .Parameters(parameters => parameters.Where(where => where.WhereIn(nameof(WebPageFields.WebPageItemGUID),
                    languageEntries.Select(entry => entry.StagingGroupPageWebPageGUID))))
                .InLanguage(languageEntries.Key);
            var pages = (await contentQueryExecutor.GetWebPageResult(query,
                data => new { Guid = data.WebPageItemGUID, Id = data.WebPageItemID },
                new ContentQueryExecutionOptions { ForPreview = true, IncludeSecuredItems = true }, cancellationToken))
                .ToDictionary(page => page.Guid);

            foreach (var entry in languageEntries)
            {
                pages.TryGetValue(entry.StagingGroupPageWebPageGUID, out var page);
                channelNames.TryGetValue(entry.StagingGroupPageWebsiteChannelID, out var channelName);
                var canRead = page is not null && await CanReadPage(entry.StagingGroupPageWebsiteChannelID, page.Id, cancellationToken);
                var title = canRead && page is not null
                    ? (await pageManagers.Create(entry.StagingGroupPageWebsiteChannelID, user.UserID)
                        .GetContentItemLanguageMetadata(page.Id, entry.StagingGroupPageLanguageName, cancellationToken)).DisplayName
                    : "Page unavailable or access denied";
                var url = canRead && page is not null && channelName is not null
                    ? links.GetPath<WebPageLayout>(new PageParameterValues
                    {
                        { typeof(WebPagesApplication), $"webpages-{entry.StagingGroupPageWebsiteChannelID}" },
                        { typeof(WebPageLayout), new WebPageUrlIdentifier(entry.StagingGroupPageLanguageName, page.Id).ToString() }
                    })
                    : null;
                rows.Add(new StagingGroupPageRow(entry.StagingGroupPageID, entry.StagingGroupPageWebPageGUID,
                    title, channelName ?? "Channel no longer available",
                    entry.StagingGroupPageLanguageName, entry.StagingGroupPageLastCapturedWhen, url));
            }
        }
        return rows.OrderByDescending(row => row.AddedWhen).ToList();
    }

    public Task<bool> CanSynchronizePage(StagingPage page, CancellationToken cancellationToken = default) =>
        HasPagePermission(page.Metadata.WebsiteChannelID, page.Metadata.WebPageID, WebPageAclPermissions.SYNCHRONIZE, cancellationToken);

    private Task<bool> CanReadPage(int channelId, int pageId, CancellationToken cancellationToken) =>
        HasPagePermission(channelId, pageId, WebPageAclPermissions.READ, cancellationToken);

    private async Task<bool> HasPagePermission(int channelId, int pageId, string permission, CancellationToken cancellationToken)
    {
        var user = await users.Get();
        if (user.IsAdministrator()) return true;

        var permissions = await aclManagers.Create(channelId).GetPermissions(pageId, cancellationToken);
        var roleIds = (await userRoles.Get().WhereEquals(nameof(UserRoleInfo.UserID), user.UserID)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).Select(role => role.RoleID).ToHashSet();
        return permissions.PermissionsConfiguration.Roles.Any(role =>
            roleIds.Contains(role.RoleID) && role.Permissions.Contains(permission));
    }
}
