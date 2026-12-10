using CMS;
using CMS.ContentEngine.Internal;
using CMS.ContentSynchronization.Internal;
using CMS.DataEngine;
using CMS.Websites.Internal;

using Site.XperienceCustomization.Features.StagingGroups;

[assembly: RegisterImplementation(typeof(ISynchronizationService), typeof(StagingGroupSyncHistoryCapture))]

namespace Site.XperienceCustomization.Features.StagingGroups;

// Kentico's website tree, Detailed selection, and Staging Groups use this service in 31.11.0.
internal sealed class StagingGroupSyncHistoryCapture(
    ISynchronizationService inner, StagingGroupSyncHistory history) : ISynchronizationService
{
    private enum HistorySource { Kentico, StagingGroupItem, StagingGroupRun }

    private static readonly AsyncLocal<HistorySource> Source = new();

    internal static async Task<Guid> FromStagingGroups(bool hasGroupHistory, Func<Task<Guid>> start)
    {
        var previous = Source.Value;
        Source.Value = hasGroupHistory ? HistorySource.StagingGroupRun : HistorySource.StagingGroupItem;
        try { return await start(); }
        finally { Source.Value = previous; }
    }

    public async Task<Guid> Create(Func<IReadOnlyCollection<BaseInfo>> retrieveFunc, string userName, int userId,
        int languageId, string cultureCode, bool includeLinkedForms, DateTime? scheduledRestore,
        bool withSelectedDependencies, IReadOnlyCollection<int> synchronizationIdentifiers,
        CancellationToken cancellationToken)
    {
        var source = Source.Value;
        var method = source == HistorySource.Kentico ? StagingGroupSyncHistory.KenticoMethod : StagingGroupSyncHistory.GroupMethod;
        var submittedUtc = DateTime.UtcNow;
        var target = source == HistorySource.StagingGroupRun ? null : history.GetTarget();
        if (target is null)
        {
            return await inner.Create(retrieveFunc, userName, userId, languageId, cultureCode, includeLinkedForms,
                scheduledRestore, withSelectedDependencies, synchronizationIdentifiers, cancellationToken);
        }

        var gate = new object();
        Guid job = Guid.Empty;
        HistoryContent[]? selection = null;
        var id = await inner.Create(() =>
        {
            var items = retrieveFunc();
            var selected = items.Select(item => item switch
            {
                ContentItemCommonDataInfo content => new HistoryContent(content.ContentItemCommonDataContentItemID,
                    content.ContentItemCommonDataContentLanguageID),
                WebPageItemInfo page => new HistoryContent(page.WebPageItemContentItemID, languageId),
                _ => default
            }).Where(item => item.ContentId > 0 && item.LanguageId > 0).Distinct().ToArray();

            lock (gate)
            {
                selection = selected;
                if (job != Guid.Empty) Write(job, selected);
            }
            return items;
        }, userName, userId, languageId, cultureCode, includeLinkedForms, scheduledRestore,
            withSelectedDependencies, synchronizationIdentifiers, cancellationToken);

        // Kentico can invoke its selection callback before or after returning the job GUID.
        // The second arrival records the selection without waiting on the other callback.
        lock (gate)
        {
            job = id;
            if (selection is not null) Write(job, selection);
        }
        return id;

        void Write(Guid synchronizationId, HistoryContent[] selected) =>
            history.TryRecord(synchronizationId, selected, userName, method, submittedUtc,
                scheduledRestore?.ToUniversalTime(), target);
    }

    public Task<SynchronizationProgress> GetProgress(Guid synchronizationGuid, CancellationToken cancellationToken) =>
        inner.GetProgress(synchronizationGuid, cancellationToken);
}

internal readonly record struct HistoryContent(int ContentId, int LanguageId);
