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
    Task<StagingQueuedSync> StartQueued(StagingGroupRunItem item, StagingGroupRun run, UserInfo actor, DateTime? scheduledRestore,
        CancellationToken cancellationToken);
}

public sealed record StagingSyncStarted(bool Success, Guid SynchronizationGuid);
public sealed record StagingQueuedSync(Guid JobId, IReadOnlyList<StagingGroupTransferReference>? References);
public sealed record StagingSyncProgress(string Status, string Title, string Description, bool Finished);
// These core types are publicly accessible in 31.8.4, but belong to Kentico's
// Internal namespaces. Keep the dependency here and recheck it after upgrades.
// No reflection or calls to inaccessible administration interfaces are used.
public sealed class StagingPageSynchronization(
    ISynchronizationService synchronization,
    IInfoProvider<ContentItemCommonDataInfo> commonData,
    IInfoProvider<ContentItemReferenceInfo> references,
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
                page.Metadata.WebsiteChannelID, page.DisplayName, page.Metadata.TreePath, cancellationToken));
        }
        foreach (var entry in (await contentMemberships.GetMemberships(groupId, cancellationToken))
                     .OrderBy(entry => entry.StagingGroupContentItemID))
        {
            var item = await contentMemberships.GetGroupItem(groupId, entry.StagingGroupContentItemID, cancellationToken);
            if (!await contentMemberships.CanSynchronize(item)) throw new ForbiddenAccessException();
            items.Add(await PrepareItem(entry.StagingGroupContentItemID, StagingGroupItemKinds.ContentItem,
                entry.StagingGroupContentItemItemGUID, item.Language, item.Metadata.ContentItemID,
                item.Metadata.WorkspaceId, item.DisplayName, string.Empty, cancellationToken));
        }
        return items;
    }

    private async Task<StagingGroupRunItem> PrepareItem(int membershipId, string kind, Guid guid,
        string language, int contentItemId, int contentScopeId, string title, string path, CancellationToken cancellationToken)
    {
        var languageId = await GetLanguageId(language, cancellationToken);
        await GetEligibleContent(contentItemId, languageId, cancellationToken);
        return new StagingGroupRunItem
        {
            Member = new(kind, guid, language),
            MembershipId = membershipId,
            ContentItemId = contentItemId,
            LanguageId = languageId,
            ContentScopeId = contentScopeId,
            Title = title,
            Path = path
        };
    }

    public async Task<StagingQueuedSync> StartQueued(StagingGroupRunItem item, StagingGroupRun run, UserInfo actor,
        DateTime? scheduledRestore, CancellationToken cancellationToken)
    {
        IReadOnlyList<StagingGroupRunItem> selection = run.UseSharedJob ? run.Items : [item];
        var content = new List<ContentItemCommonDataInfo>();
        foreach (var member in selection)
        {
            content.AddRange(await GetApprovedContent(member, cancellationToken));
        }

        var crossLanguageReferences = await GetCrossLanguageReferences(selection, content, cancellationToken);
        var job = await Create(content, selection.Select(member => member.ContentItemId).Distinct().ToArray(),
            item.LanguageId, actor, run.Culture, scheduledRestore, run.IncludeDependencies, run.HasGroupHistory,
            cancellationToken);
        return new(job, crossLanguageReferences);
    }

    private async Task<IReadOnlyList<StagingGroupTransferReference>?> GetCrossLanguageReferences(
        IReadOnlyList<StagingGroupRunItem> selection, IReadOnlyList<ContentItemCommonDataInfo> versions,
        CancellationToken cancellationToken)
    {
        // Kentico's selected-dependencies graph omits links whose targets have no version in the source language.
        if (selection.All(member => member.LanguageId == selection[0].LanguageId)) return null;

        var membersByContent = selection.ToLookup(member => member.ContentItemId);
        var result = new List<StagingGroupTransferReference>();
        foreach (var batch in versions.Chunk(250))
        {
            var byId = batch.ToDictionary(version => version.ContentItemCommonDataID);
            var links = await references.Get()
                .WhereIn(nameof(ContentItemReferenceInfo.ContentItemReferenceSourceCommonDataID), byId.Keys.ToArray())
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
            foreach (var link in links)
            {
                var version = byId[link.ContentItemReferenceSourceCommonDataID];
                var targets = membersByContent[link.ContentItemReferenceTargetItemID];
                var target = targets.FirstOrDefault();
                if (target is null || targets.Any(member => member.LanguageId == version.ContentItemCommonDataContentLanguageID))
                    continue;

                var source = membersByContent[version.ContentItemCommonDataContentItemID]
                    .First(member => member.LanguageId == version.ContentItemCommonDataContentLanguageID);
                result.Add(new(source.Member, version.ContentItemCommonDataGUID, target.Member,
                    link.ContentItemReferenceGroupGUID, link.ContentItemReferenceGUID));
            }
        }
        return result.Count == 0 ? null : result;
    }

    private async Task<ContentItemCommonDataInfo[]> GetApprovedContent(StagingGroupRunItem item, CancellationToken cancellationToken)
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
        return await GetEligibleContent(item.ContentItemId, item.LanguageId, cancellationToken);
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
        var guid = await Create(items, [contentItemId], languageId, user, CultureInfo.CurrentUICulture.Name,
            scheduledRestore, includeDependencies: true, hasGroupHistory: false, cancellationToken);
        return new(true, guid);
    }

    private async Task<int> GetLanguageId(string languageName, CancellationToken cancellationToken)
    {
        var language = (await languages.Get().WhereEquals(nameof(ContentLanguageInfo.ContentLanguageName), languageName)
            .TopN(1).GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).SingleOrDefault();
        return language?.ContentLanguageID
            ?? throw new StagingGroupPageUnavailableException("The saved language is no longer available.");
    }

    private async Task<ContentItemCommonDataInfo[]> GetEligibleContent(int contentItemId, int languageId, CancellationToken cancellationToken)
    {
        // Match the native selection of published or unpublished common data.
        var items = (await commonData.Get()
            .WhereEquals(nameof(ContentItemCommonDataInfo.ContentItemCommonDataContentItemID), contentItemId)
            .WhereEquals(nameof(ContentItemCommonDataInfo.ContentItemCommonDataContentLanguageID), languageId)
            .And(where => where
                .WhereEquals(nameof(ContentItemCommonDataInfo.ContentItemCommonDataVersionStatus), VersionStatus.Published)
                .Or().WhereEquals(nameof(ContentItemCommonDataInfo.ContentItemCommonDataVersionStatus), VersionStatus.Unpublished))
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).ToArray();
        if (items.Length == 0)
        {
            throw new StagingGroupPageUnavailableException("This item has no eligible published content in the saved language. Publish it before synchronizing.");
        }
        return items;
    }

    private Task<Guid> Create(IReadOnlyCollection<BaseInfo> items, IReadOnlyCollection<int> contentItemIds,
        int languageId, UserInfo user, string culture,
        DateTime? scheduledRestore, bool includeDependencies, bool hasGroupHistory, CancellationToken cancellationToken) =>
        StagingGroupSyncHistoryCapture.FromStagingGroups(hasGroupHistory, () =>
            synchronization.Create(() => items, user.UserName, user.UserID, languageId, culture,
                includeLinkedForms: false, scheduledRestore: scheduledRestore, withSelectedDependencies: !includeDependencies,
                synchronizationIdentifiers: contentItemIds, cancellationToken: cancellationToken));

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
