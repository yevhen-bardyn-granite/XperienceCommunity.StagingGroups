using System.Globalization;

using CMS;
using CMS.ContentEngine;
using CMS.ContentEngine.Internal;
using CMS.ContentSynchronization.Internal;
using CMS.DataEngine;
using CMS.Membership;
using CMS.Websites;
using CMS.Websites.Internal;

using Kentico.Xperience.Admin.Base.Authentication;

using Site.XperienceCustomization.Features.StagingGroups;
using Site.XperienceCustomization.Classes.StagingGroupPage;


namespace Site.XperienceCustomization.Features.StagingGroups;

public interface IStagingPageSynchronization
{
    Task<StagingSyncStarted> Start(StagingPage page, CancellationToken cancellationToken);
    Task<StagingSyncStarted> StartContentItem(StagingContentItem item, CancellationToken cancellationToken);
    Task<StagingSyncProgress> GetProgress(Guid synchronizationGuid, CancellationToken cancellationToken);
    Task<bool> HasFailed(Guid synchronizationGuid, CancellationToken cancellationToken);
    Task<List<StagingGroupRunItem>> PrepareGroup(int groupId, CancellationToken cancellationToken);
    Task<Guid> StartQueued(StagingGroupRunItem item, UserInfo actor, string culture, DateTime? scheduledRestore,
        CancellationToken cancellationToken);
}

public sealed record StagingSyncStarted(bool Success, Guid SynchronizationGuid);
public sealed record StagingSyncProgress(string Status, string Title, string Description, bool Finished);
// These core types are publicly accessible in 31.8.4, but belong to Kentico's
// Internal namespaces. Keep the dependency here and recheck it after upgrades.
// No reflection or calls to inaccessible administration interfaces are used.
public sealed class StagingPageSynchronization(
    ISynchronizationService synchronization,
    IInfoProvider<ContentItemCommonDataInfo> commonData,
    IInfoProvider<ContentLanguageInfo> languages,
    IInfoProvider<WebPageItemInfo> webPages,
    IInfoProvider<ContentItemInfo> itemsByGuid,
    IInfoProvider<SynchronizationInfo> synchronizations,
    IAuthenticatedUserAccessor users,
    IStagingGroupService staging,
    IStagingGroupContentItemService contentMemberships,
    IInfoProvider<StagingGroupPageInfo> memberships) : IStagingPageSynchronization
{
    public async Task<List<StagingGroupRunItem>> PrepareGroup(int groupId, CancellationToken cancellationToken)
    {
        var entries = await memberships.Get()
            .WhereEquals(nameof(StagingGroupPageInfo.StagingGroupPageGroupID), groupId)
            .OrderBy(nameof(StagingGroupPageInfo.StagingGroupPageID))
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
        var items = new List<StagingGroupRunItem>();
        foreach (var entry in entries)
        {
            var page = await staging.GetGroupPage(groupId, entry.StagingGroupPageID, cancellationToken);
            if (!await staging.CanSynchronizePage(page, cancellationToken)) throw new ForbiddenAccessException();
            items.Add(await PrepareItem(entry.StagingGroupPageID, StagingGroupItemKinds.Page,
                entry.StagingGroupPageWebPageGUID, page.Language, page.Metadata.ContentItemID,
                page.Metadata.WebsiteChannelID, cancellationToken));
        }
        foreach (var entry in (await contentMemberships.GetMemberships(groupId, cancellationToken))
                     .OrderBy(entry => entry.StagingGroupContentItemID))
        {
            var item = await contentMemberships.GetGroupItem(groupId, entry.StagingGroupContentItemID, cancellationToken);
            if (!await contentMemberships.CanSynchronize(item)) throw new ForbiddenAccessException();
            items.Add(await PrepareItem(entry.StagingGroupContentItemID, StagingGroupItemKinds.ContentItem,
                entry.StagingGroupContentItemItemGUID, item.Language, item.Metadata.ContentItemID,
                item.Metadata.WorkspaceId, cancellationToken));
        }
        return items;
    }

    private async Task<StagingGroupRunItem> PrepareItem(int membershipId, string kind, Guid guid,
        string language, int contentItemId, int contentScopeId, CancellationToken cancellationToken)
    {
        var languageId = await GetLanguageId(language, cancellationToken);
        await GetEligibleContent(contentItemId, languageId, cancellationToken);
        return new StagingGroupRunItem
        {
            Member = new(kind, guid, language),
            MembershipId = membershipId,
            ContentItemId = contentItemId,
            LanguageId = languageId,
            ContentScopeId = contentScopeId
        };
    }

    public async Task<Guid> StartQueued(StagingGroupRunItem item, UserInfo actor, string culture,
        DateTime? scheduledRestore, CancellationToken cancellationToken)
    {
        // The editor authorized this specific content and scope when queuing the run.
        var language = await languages.GetAsync(item.LanguageId, cancellationToken);
        if (!string.Equals(language?.ContentLanguageName, item.Member.Language, StringComparison.OrdinalIgnoreCase))
        {
            throw new StagingGroupPageUnavailableException("The approved language has changed. Start a new group sync.");
        }

        var scopeMatches = item.Member.Kind == StagingGroupItemKinds.Page
            ? await webPages.GetAsync(item.Member.Guid, cancellationToken) is { } page
                && page.WebPageItemContentItemID == item.ContentItemId && page.WebPageItemWebsiteChannelID == item.ContentScopeId
            : await itemsByGuid.GetAsync(item.Member.Guid, cancellationToken) is { ContentItemIsReusable: true } reusable
                && reusable.ContentItemID == item.ContentItemId && reusable.ContentItemWorkspaceID == item.ContentScopeId;
        if (!scopeMatches)
        {
            throw new StagingGroupPageUnavailableException("The approved content was moved or removed. Start a new group sync.");
        }
        var content = await GetEligibleContent(item.ContentItemId, item.LanguageId, cancellationToken);
        return await Create(content, item.ContentItemId, item.LanguageId, actor, culture, scheduledRestore, cancellationToken);
    }

    public Task<StagingSyncStarted> Start(StagingPage page, CancellationToken cancellationToken) =>
        Start(page, null, cancellationToken);

    private async Task<StagingSyncStarted> Start(StagingPage page, DateTime? scheduledRestore, CancellationToken cancellationToken)
    {
        if (!await staging.CanSynchronizePage(page, cancellationToken)) throw new ForbiddenAccessException();
        return await StartContent(page.Metadata.ContentItemID, page.Language, scheduledRestore, cancellationToken);
    }

    public Task<StagingSyncStarted> StartContentItem(StagingContentItem item, CancellationToken cancellationToken) =>
        StartContentItem(item, null, cancellationToken);

    private async Task<StagingSyncStarted> StartContentItem(StagingContentItem item, DateTime? scheduledRestore, CancellationToken cancellationToken)
    {
        if (!await contentMemberships.CanSynchronize(item)) throw new ForbiddenAccessException();
        return await StartContent(item.Metadata.ContentItemID, item.Language, scheduledRestore, cancellationToken);
    }

    private async Task<StagingSyncStarted> StartContent(int contentItemId, string languageName, DateTime? scheduledRestore,
        CancellationToken cancellationToken)
    {
        var languageId = await GetLanguageId(languageName, cancellationToken);
        var items = await GetEligibleContent(contentItemId, languageId, cancellationToken);
        var user = await users.Get();
        var guid = await Create(items, contentItemId, languageId, user, CultureInfo.CurrentUICulture.Name,
            scheduledRestore, cancellationToken);
        return new(true, guid);
    }

    private async Task<int> GetLanguageId(string languageName, CancellationToken cancellationToken)
    {
        var language = (await languages.Get().WhereEquals(nameof(ContentLanguageInfo.ContentLanguageName), languageName)
            .TopN(1).GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).SingleOrDefault();
        return language?.ContentLanguageID
            ?? throw new StagingGroupPageUnavailableException("The saved language is no longer available.");
    }

    private async Task<BaseInfo[]> GetEligibleContent(int contentItemId, int languageId, CancellationToken cancellationToken)
    {
        // Match the native selection of published or unpublished common data.
        var items = (await commonData.Get()
            .WhereEquals(nameof(ContentItemCommonDataInfo.ContentItemCommonDataContentItemID), contentItemId)
            .WhereEquals(nameof(ContentItemCommonDataInfo.ContentItemCommonDataContentLanguageID), languageId)
            .And(where => where
                .WhereEquals(nameof(ContentItemCommonDataInfo.ContentItemCommonDataVersionStatus), VersionStatus.Published)
                .Or().WhereEquals(nameof(ContentItemCommonDataInfo.ContentItemCommonDataVersionStatus), VersionStatus.Unpublished))
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).Cast<BaseInfo>().ToArray();
        if (items.Length == 0)
        {
            throw new StagingGroupPageUnavailableException("This item has no eligible published content in the saved language. Publish it before synchronizing.");
        }
        return items;
    }

    private Task<Guid> Create(BaseInfo[] items, int contentItemId, int languageId, UserInfo user, string culture,
        DateTime? scheduledRestore, CancellationToken cancellationToken) =>
        synchronization.Create(() => items, user.UserName, user.UserID, languageId, culture,
            includeLinkedForms: false, scheduledRestore: scheduledRestore, withSelectedDependencies: false,
            synchronizationIdentifiers: [contentItemId], cancellationToken: cancellationToken);

    public async Task<bool> HasFailed(Guid synchronizationGuid, CancellationToken cancellationToken)
    {
        var session = await synchronizations.GetAsync(synchronizationGuid, cancellationToken);
        return session?.SynchronizationStatus.ToString() == nameof(SynchronizationStatus.Failed);
    }

    public async Task<StagingSyncProgress> GetProgress(Guid synchronizationGuid, CancellationToken cancellationToken)
    {
        var user = await users.Get();
        var session = (await synchronizations.Get()
            .WhereEquals(nameof(SynchronizationInfo.SynchronizationGUID), synchronizationGuid)
            .WhereEquals(nameof(SynchronizationInfo.SynchronizationCreatedByUserID), user.UserID)
            .TopN(1).GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).SingleOrDefault();
        if (session is null) throw new ForbiddenAccessException();

        var progress = await synchronization.GetProgress(synchronizationGuid, cancellationToken);
        var errors = string.Join(" ", (progress.Errors ?? []).Select(error => error.Message));
        return new StagingSyncProgress(progress.Status.ToString(), progress.Title,
            string.IsNullOrWhiteSpace(errors) ? progress.Description : $"{progress.Description} {errors}",
            progress.Status is SynchronizationStatus.Completed or SynchronizationStatus.Failed or SynchronizationStatus.PollingTimeout);
    }
}
