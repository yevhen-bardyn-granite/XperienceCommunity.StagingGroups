using CMS.ContentEngine;
using CMS.ContentEngine.Internal;
using CMS.ContentSynchronization;
using CMS.ContentSynchronization.Internal;
using CMS.DataEngine;
using CMS.Websites.Internal;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Site.XperienceCustomization.Classes.StagingGroupSyncHistory;

namespace Site.XperienceCustomization.Features.StagingGroups;

internal sealed class StagingGroupSyncHistory(
    IInfoProvider<StagingGroupSyncHistoryInfo> entries,
    IInfoProvider<WebPageItemInfo> pages,
    IInfoProvider<ContentLanguageInfo> languages,
    IInfoProvider<ContentItemLanguageMetadataInfo> variants,
    IInfoProvider<SynchronizationInfo> jobs,
    IOptionsMonitor<ContentSynchronizationOptions> synchronization,
    ILogger<StagingGroupSyncHistory> logger)
{
    internal const string GroupMethod = "Staging Groups";
    internal const string KenticoMethod = "Default Kentico";
    internal const string Pending = "Awaiting restore";
    internal const string Restored = "Restored";
    internal const string Failed = "Failed";
    internal const string Unconfirmed = "Unconfirmed";
    internal const string GroupKind = "Group";

    internal static async Task RecordGroup(IInfoProvider<StagingGroupSyncHistoryInfo> entries,
        StagingGroupRun run, string actor, string status, CancellationToken cancellationToken)
    {
        var submittedUtc = DateTime.UtcNow;
        var summary = CreateEntry(GroupKind, run.GroupGuid, run.Name, string.Empty, string.Empty, status);
        summary.SyncHistoryScheduledUtc = run.ScheduledUtc;
        await entries.SetAsync(summary, cancellationToken);

        foreach (var item in run.Items)
        {
            await entries.SetAsync(CreateEntry(item.Member.Kind, item.Member.Guid, item.Title, item.Path,
                item.Member.Language, "Member"), cancellationToken);
        }

        StagingGroupSyncHistoryInfo CreateEntry(string kind, Guid guid, string title, string path, string language,
            string entryStatus) => new()
        {
            // Group summaries and member snapshots are saved before native jobs are created.
            SyncHistoryJobGuid = Guid.Empty,
            SyncHistoryGroupRunGuid = run.Id,
            SyncHistoryItemKind = kind,
            SyncHistoryPageGuid = guid,
            SyncHistoryPageTitle = title,
            SyncHistoryPagePath = path,
            SyncHistoryLanguage = language,
            SyncHistoryActor = actor,
            SyncHistoryMethod = GroupMethod,
            SyncHistorySubmittedUtc = submittedUtc,
            SyncHistoryStatus = entryStatus,
            SyncHistoryNextCheckUtc = submittedUtc,
            SyncHistoryTargetUrl = run.TargetUrl
        };
    }

    internal static async Task UpdateGroup(IInfoProvider<StagingGroupSyncHistoryInfo> entries, StagingGroupRun run,
        string status, CancellationToken cancellationToken)
    {
        var summary = (await entries.Get()
            .WhereEquals(nameof(StagingGroupSyncHistoryInfo.SyncHistoryGroupRunGuid), run.Id)
            .WhereEquals(nameof(StagingGroupSyncHistoryInfo.SyncHistoryItemKind), GroupKind)
            .TopN(1).GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).SingleOrDefault();
        if (summary is null) return;

        summary.SyncHistoryStatus = run.Merged ? Restored : run.Failed ? Failed : status;
        if (run.Merged) summary.SyncHistoryRestoredUtc ??= DateTime.UtcNow;
        if (summary.HasChanged) await entries.SetAsync(summary, cancellationToken);
    }

    internal string? GetTarget() => GetTarget(synchronization.CurrentValue.Source);

    private static string? GetTarget(SourceContentSynchronizationOptions source) =>
        source.Enabled && StagingSynchronizationStatusClient.IsConfigured(source.TargetUrl, source.Secret)
            ? source.TargetUrl.TrimEnd('/') : null;

    internal void TryRecord(Guid jobId, IReadOnlyCollection<HistoryContent> selected, string actor, string method,
        DateTime submittedUtc, DateTime? scheduledUtc, string target)
    {
        if (jobId == Guid.Empty || selected.Count == 0) return;

        try
        {
            var snapshots = Snapshot(selected).ToArray();
            if (snapshots.Length == 0) return;

            using var transaction = new CMSTransactionScope();
            var parameters = new QueryDataParameters { { "@Resource", $"StagingGroups.SyncHistory:{jobId:D}" } };
            var result = transaction.Connection.ExecuteScalar("""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = @Resource, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 5000;
                SELECT @result;
                """, parameters, QueryTypeEnum.SQLQuery, false);
            if (result is not int lockResult || lockResult < 0)
            {
                throw new InvalidOperationException("Could not lock the synchronization history entry.");
            }

            if (!entries.Get().WhereEquals(nameof(StagingGroupSyncHistoryInfo.SyncHistoryJobGuid), jobId).TopN(1).Any())
            {
                foreach (var snapshot in snapshots)
                {
                    snapshot.SyncHistoryJobGuid = jobId;
                    snapshot.SyncHistoryActor = actor;
                    snapshot.SyncHistoryMethod = method;
                    snapshot.SyncHistorySubmittedUtc = submittedUtc;
                    snapshot.SyncHistoryScheduledUtc = scheduledUtc;
                    snapshot.SyncHistoryTargetUrl = target;
                    snapshot.SyncHistoryStatus = Pending;
                    snapshot.SyncHistoryNextCheckUtc = submittedUtc;
                    entries.Set(snapshot);
                }
            }
            transaction.Commit();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not capture history for synchronization job {JobId}", jobId);
        }
    }

    private IEnumerable<StagingGroupSyncHistoryInfo> Snapshot(IReadOnlyCollection<HistoryContent> selection)
    {
        var languageIds = selection.Select(item => item.LanguageId).Distinct().ToArray();
        var languageNames = languages.Get().WhereIn(nameof(ContentLanguageInfo.ContentLanguageID), languageIds)
            .ToDictionary(language => language.ContentLanguageID, language => language.ContentLanguageName);
        foreach (var batch in selection.Chunk(250))
        {
            var contentIds = batch.Select(item => item.ContentId).Distinct().ToArray();
            var targetPages = pages.Get().WhereIn(nameof(WebPageItemInfo.WebPageItemContentItemID), contentIds)
                .ToLookup(page => page.WebPageItemContentItemID);
            var titles = variants.Get()
                .WhereIn(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentItemID), contentIds)
                .WhereIn(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentLanguageID), languageIds)
                .ToDictionary(row => new HistoryContent(row.ContentItemLanguageMetadataContentItemID,
                    row.ContentItemLanguageMetadataContentLanguageID), row => row.ContentItemLanguageMetadataDisplayName);
            foreach (var item in batch)
            {
                if (!languageNames.TryGetValue(item.LanguageId, out var language)) continue;
                foreach (var page in targetPages[item.ContentId])
                {
                    var title = titles.GetValueOrDefault(item);
                    yield return new StagingGroupSyncHistoryInfo
                    {
                        SyncHistoryPageGuid = page.WebPageItemGUID,
                        SyncHistoryPageTitle = string.IsNullOrWhiteSpace(title) ? page.WebPageItemTreePath : title,
                        SyncHistoryPagePath = page.WebPageItemTreePath,
                        SyncHistoryLanguage = language
                    };
                }
            }
        }
    }

    internal async Task Refresh(CancellationToken cancellationToken)
    {
        var source = synchronization.CurrentValue.Source;
        var target = GetTarget(source);
        if (target is null) return;
        var secret = source.Secret;
        var requested = await entries.Get()
            .Columns(nameof(StagingGroupSyncHistoryInfo.SyncHistoryJobGuid), nameof(StagingGroupSyncHistoryInfo.SyncHistorySubmittedUtc),
                nameof(StagingGroupSyncHistoryInfo.SyncHistoryScheduledUtc), nameof(StagingGroupSyncHistoryInfo.SyncHistoryNextCheckUtc))
            .WhereNull(nameof(StagingGroupSyncHistoryInfo.SyncHistoryGroupRunGuid))
            .WhereEquals(nameof(StagingGroupSyncHistoryInfo.SyncHistoryStatus), Pending)
            .WhereEquals(nameof(StagingGroupSyncHistoryInfo.SyncHistoryTargetUrl), target)
            .WhereLessOrEquals(nameof(StagingGroupSyncHistoryInfo.SyncHistoryNextCheckUtc), DateTime.UtcNow)
            .Distinct()
            .OrderBy(nameof(StagingGroupSyncHistoryInfo.SyncHistoryNextCheckUtc), nameof(StagingGroupSyncHistoryInfo.SyncHistoryJobGuid))
            .TopN(40)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);

        await Parallel.ForEachAsync(requested, new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = 4 },
            async (entry, token) => await RefreshJob(entry, target, secret, token));
    }

    private async Task RefreshJob(StagingGroupSyncHistoryInfo entry, string target, string secret, CancellationToken cancellationToken)
    {
        var jobId = entry.SyncHistoryJobGuid;
        var now = DateTime.UtcNow;
        var next = now.AddSeconds(30);
        var state = Pending;
        try
        {
            var result = await StagingSynchronizationStatusClient.GetStatus(target, secret, jobId, cancellationToken);
            if (result?.Completed == true)
            {
                state = Restored;
            }
            else if (result?.Failed == true || result?.Status == "Missing"
                && (await jobs.GetAsync(jobId, cancellationToken))?.SynchronizationStatus == SynchronizationStatus.Failed)
            {
                state = Failed;
            }
            else if (now > (entry.SyncHistoryScheduledUtc ?? entry.SyncHistorySubmittedUtc).AddHours(24))
            {
                state = Unconfirmed;
            }
            else if (result?.Status == nameof(SynchronizationStatus.Ready) && entry.SyncHistoryScheduledUtc > next)
            {
                next = entry.SyncHistoryScheduledUtc.Value;
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Could not check restoration for synchronization history job {JobId}", jobId);
            next = now.AddMinutes(2);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var parameters = new QueryDataParameters
        {
            { "@status", state }, { "@pending", Pending }, { "@job", jobId },
            { "@restored", state == Restored ? now : (object)DBNull.Value }, { "@next", next }
        };
        using var connection = new CMSConnectionScope();
        connection.Connection.ExecuteNonQuery("""
            UPDATE SITE_StagingGroupSyncHistory
               SET SyncHistoryStatus = @status, SyncHistoryRestoredUtc = @restored, SyncHistoryNextCheckUtc = @next
             WHERE SyncHistoryJobGuid = @job AND SyncHistoryStatus = @pending
            """, parameters, QueryTypeEnum.SQLQuery, false);
    }
}
