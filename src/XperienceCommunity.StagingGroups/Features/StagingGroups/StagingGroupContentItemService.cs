using CMS;
using CMS.ContentEngine;
using CMS.ContentEngine.Internal;
using CMS.DataEngine;
using CMS.Membership;

using Kentico.Xperience.Admin.Base.Authentication;

using Site.XperienceCustomization.Classes.StagingGroup;
using Site.XperienceCustomization.Classes.StagingGroupContentItem;
using Site.XperienceCustomization.Features.StagingGroups;


namespace Site.XperienceCustomization.Features.StagingGroups;

public sealed record StagingContentItem(ContentItemMetadata Metadata, string Language, string DisplayName);
public sealed record StagingGroupAddResult(int Added, int AlreadyPresent);

public interface IStagingGroupContentItemService
{
    Task<StagingGroupAddResult> AddItems(int groupId, IEnumerable<int> itemIds, string language, CancellationToken cancellationToken);
    Task<StagingContentItem> GetGroupItem(int groupId, int membershipId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StagingGroupPageRow>> GetRows(int groupId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StagingGroupContentItemInfo>> GetMemberships(int groupId, CancellationToken cancellationToken);
    Task<bool> Remove(int groupId, int membershipId, CancellationToken cancellationToken = default);
    Task DeleteGroupMemberships(int groupId, CancellationToken cancellationToken);
    Task<bool> CanSynchronize(StagingContentItem item);
}

public sealed class StagingGroupContentItemService(
    IInfoProvider<StagingGroupContentItemInfo> memberships,
    IInfoProvider<StagingGroupInfo> groups,
    IInfoProvider<ContentItemInfo> contentItems,
    IContentItemManagerFactory itemManagers,
    IWorkspacePermissionEvaluator permissions,
    IAuthenticatedUserAccessor users,
    IPageLinkGenerator links) : IStagingGroupContentItemService
{
    private async Task<StagingContentItem> GetItem(int itemId, string language, CancellationToken cancellationToken)
    {
        var item = await contentItems.GetAsync(itemId, cancellationToken);
        if (item is null || !item.ContentItemIsReusable)
        {
            throw new StagingGroupPageUnavailableException("The selected Content hub item is no longer available.");
        }
        var user = await users.Get();
        var manager = itemManagers.Create(user.UserID);
        try
        {
            var metadata = await manager.GetContentItemMetadata(itemId, cancellationToken);
            if (!(await permissions.Evaluate("View", typeof(ContentHubApplication), metadata.WorkspaceId)).Succeeded)
            {
                throw new ForbiddenAccessException();
            }
            var variant = await manager.GetContentItemLanguageMetadata(itemId, language, cancellationToken);
            return new StagingContentItem(metadata, language, variant.DisplayName);
        }
        catch (ContentItemNotFoundException)
        {
            throw new StagingGroupPageUnavailableException("The Content hub item or its saved language variant is no longer available.");
        }
    }

    public async Task<StagingGroupAddResult> AddItems(int groupId, IEnumerable<int> itemIds, string language, CancellationToken cancellationToken)
    {
        // Resolve every selection and verify workspace access before persisting any.
        var selected = new List<StagingContentItem>();
        foreach (var id in itemIds.Distinct())
        {
            if (id <= 0) throw new StagingGroupPageUnavailableException("Select existing Content hub items.");
            selected.Add(await GetItem(id, language, cancellationToken));
        }
        if (selected.Count == 0) throw new StagingGroupPageUnavailableException("Select at least one Content hub item.");

        return await StagingGroupWrites.ChangeMembership(groups, groupId, async () =>
        {
            var added = 0;
            foreach (var item in selected)
            {
                var existing = await memberships.Get()
                    .WhereEquals(nameof(StagingGroupContentItemInfo.StagingGroupContentItemGroupID), groupId)
                    .WhereEquals(nameof(StagingGroupContentItemInfo.StagingGroupContentItemItemGUID), item.Metadata.ContentItemGUID)
                    .WhereEquals(nameof(StagingGroupContentItemInfo.StagingGroupContentItemLanguageName), language)
                    .TopN(1).GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
                if (existing.Any()) continue;

                await memberships.SetAsync(new StagingGroupContentItemInfo
                {
                    StagingGroupContentItemGroupID = groupId,
                    StagingGroupContentItemItemGUID = item.Metadata.ContentItemGUID,
                    StagingGroupContentItemLanguageName = language,
                    StagingGroupContentItemAddedWhen = DateTime.Now
                }, cancellationToken);
                added++;
            }
            return new StagingGroupAddResult(added, selected.Count - added);
        }, cancellationToken);
    }

    public async Task<StagingContentItem> GetGroupItem(int groupId, int membershipId, CancellationToken cancellationToken)
    {
        var entry = await memberships.GetAsync(membershipId, cancellationToken);
        if (entry is null || entry.StagingGroupContentItemGroupID != groupId || await groups.GetAsync(groupId, cancellationToken) is null)
        {
            throw new StagingGroupPageUnavailableException("This content item is no longer in the staging group. Refresh the group and try again.");
        }
        var item = await contentItems.GetAsync(entry.StagingGroupContentItemItemGUID, cancellationToken);
        if (item is null) throw new StagingGroupPageUnavailableException("The Content hub item is no longer available.");
        return await GetItem(item.ContentItemID, entry.StagingGroupContentItemLanguageName, cancellationToken);
    }

    public async Task<IReadOnlyList<StagingGroupContentItemInfo>> GetMemberships(int groupId, CancellationToken cancellationToken) =>
        (await memberships.Get().WhereEquals(nameof(StagingGroupContentItemInfo.StagingGroupContentItemGroupID), groupId)
            .OrderBy(nameof(StagingGroupContentItemInfo.StagingGroupContentItemID))
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).ToList();

    public async Task<IReadOnlyList<StagingGroupPageRow>> GetRows(int groupId, CancellationToken cancellationToken = default)
    {
        var rows = new List<StagingGroupPageRow>();
        foreach (var entry in await GetMemberships(groupId, cancellationToken))
        {
            var title = "Content item unavailable or access denied";
            string? url = null;
            try
            {
                var item = await GetGroupItem(groupId, entry.StagingGroupContentItemID, cancellationToken);
                title = item.DisplayName;
                url = links.GetPath<ContentItemEdit>(new PageParameterValues
                {
                    { typeof(ContentHubWorkspace), item.Metadata.WorkspaceId },
                    { typeof(ContentHubContentLanguage), item.Language },
                    { typeof(ContentHubFolder), ContentHubSlugs.ALL_CONTENT_ITEMS },
                    { typeof(ContentItemEditSection), item.Metadata.ContentItemID }
                });
            }
            catch (StagingGroupPageUnavailableException) { }
            catch (ForbiddenAccessException) { }
            rows.Add(new StagingGroupPageRow(entry.StagingGroupContentItemID, entry.StagingGroupContentItemItemGUID,
                title, "Content hub", entry.StagingGroupContentItemLanguageName, entry.StagingGroupContentItemAddedWhen,
                url, StagingGroupItemKinds.ContentItem));
        }
        return rows;
    }

    public Task<bool> Remove(int groupId, int membershipId, CancellationToken cancellationToken = default) =>
        StagingGroupWrites.ChangeMembership(groups, groupId, async () =>
        {
            var entry = await memberships.GetAsync(membershipId, cancellationToken);
            if (entry is null || entry.StagingGroupContentItemGroupID != groupId) return false;
            await memberships.DeleteAsync(entry, cancellationToken);
            return true;
        }, cancellationToken);

    public async Task DeleteGroupMemberships(int groupId, CancellationToken cancellationToken)
    {
        foreach (var entry in await GetMemberships(groupId, cancellationToken))
        {
            await memberships.DeleteAsync(entry, cancellationToken);
        }
    }

    public async Task<bool> CanSynchronize(StagingContentItem item) =>
        (await permissions.Evaluate("Synchronize", typeof(ContentHubApplication), item.Metadata.WorkspaceId)).Succeeded;
}
