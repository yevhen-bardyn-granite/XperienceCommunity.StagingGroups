using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using CMS;
using CMS.ContentEngine;
using CMS.ContentEngine.Internal;
using CMS.ContentSynchronization;
using CMS.DataEngine;
using CMS.Membership;
using Kentico.Xperience.Admin.Base.Authentication;
using CMS.Websites.Internal;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Site.XperienceCustomization.Classes.StagingGroup;
using Site.XperienceCustomization.Classes.StagingGroupPage;
using Site.XperienceCustomization.Classes.StagingGroupContentItem;
using Site.XperienceCustomization.Classes.StagingGroupSyncHistory;
using Site.XperienceCustomization.Features.StagingGroups;


namespace Site.XperienceCustomization.Features.StagingGroups;

public interface IStagingGroupStatusService
{
    Task<int> Queue(int groupId, DateTime? scheduledRestore, bool includeDependencies, CancellationToken cancellationToken);
    Task<bool> RetryGroupRestore(int groupId, Guid runId, CancellationToken cancellationToken);
    Task<bool> ResolveInterrupted(int groupId, Guid runId, CancellationToken cancellationToken);
    Task RefreshAll(CancellationToken cancellationToken);
}

public sealed class StagingGroupStatusService(
    IInfoProvider<StagingGroupInfo> groups,
    IInfoProvider<StagingGroupPageInfo> pages,
    IInfoProvider<StagingGroupContentItemInfo> contentMemberships,
    IInfoProvider<WebPageItemInfo> webPages,
    IInfoProvider<ContentItemInfo> contentItems,
    IInfoProvider<ContentLanguageInfo> languages,
    IInfoProvider<ContentItemLanguageMetadataInfo> metadata,
    IInfoProvider<StagingGroupSyncHistoryInfo> historyEntries,
    IOptions<ContentSynchronizationOptions> synchronizationOptions,
    IStagingPageSynchronization synchronization,
    IAuthenticatedUserAccessor users,
    IInfoProvider<UserInfo> userProvider,
    StagingGroupStatusWorker worker,
    ILogger<StagingGroupStatusService> logger) : IStagingGroupStatusService
{
    private static readonly SemaphoreSlim UpdateLock = new(1, 1);
    public async Task<int> Queue(int groupId, DateTime? scheduledRestore, bool includeDependencies,
        CancellationToken cancellationToken)
    {
        var source = synchronizationOptions.Value.Source;
        if (!StagingGroupContentSync.CanSend(synchronizationOptions.Value))
        {
            throw new StagingGroupPageUnavailableException(StagingGroupContentSync.ConfigureSourceMessage);
        }

        var group = await groups.GetAsync(groupId, cancellationToken)
            ?? throw new StagingGroupPageUnavailableException("The staging group no longer exists.");
        if (Read(group).Run?.IsActive == true)
        {
            throw new StagingGroupPageUnavailableException("This group already has an active sync run.");
        }

        var baseline = await Snapshot(groupId, cancellationToken);
        var items = await synchronization.PrepareGroup(groupId, cancellationToken);
        if (items.Count == 0) return 0;

        var actor = await users.Get();
        var run = new StagingGroupRun
        {
            GroupGuid = group.StagingGroupGUID,
            Name = group.StagingGroupName,
            TargetUrl = source.TargetUrl.TrimEnd('/'),
            UserId = actor.UserID,
            Culture = CultureInfo.CurrentUICulture.Name,
            ScheduledUtc = scheduledRestore?.ToUniversalTime(),
            IncludeDependencies = includeDependencies,
            UseSharedJob = !includeDependencies,
            HasGroupHistory = true,
            Snapshot = baseline,
            Items = items
        };

        var queued = await Update(groupId, async (currentGroup, state, snapshot) =>
        {
            if (state.Run?.IsActive == true)
            {
                throw new StagingGroupPageUnavailableException("This group already has an active sync run.");
            }
            if (state.Attempt is { } old && old.Jobs.Values.Any(completed => !completed))
            {
                throw new StagingGroupPageUnavailableException(
                    "An earlier group sync still has unconfirmed jobs. Check the destination before starting a new run.");
            }
            if (currentGroup.StagingGroupGUID != run.GroupGuid || currentGroup.StagingGroupName != run.Name
                || snapshot.Fingerprint != baseline.Fingerprint || items.Count != snapshot.Count
                || !await MembershipsMatch(groupId, run.Items, cancellationToken))
            {
                throw new StagingGroupPageUnavailableException("The group changed while it was being checked. Run Sync group again.");
            }

            state.Attempt = null;
            state.Run = run;
            await StagingGroupSyncHistory.RecordGroup(historyEntries, run, actor.UserName, state.Reconcile(snapshot), cancellationToken);
        }, cancellationToken);
        if (!queued) throw new StagingGroupPageUnavailableException("The staging group no longer exists.");
        return items.Count;
    }

    private async Task<bool> MembershipsMatch(int groupId, IReadOnlyList<StagingGroupRunItem> approved,
        CancellationToken cancellationToken)
    {
        // The group row is locked here. Only read memberships under this lock, not Kentico content.
        var pageEntries = await pages.Get().WhereEquals(nameof(StagingGroupPageInfo.StagingGroupPageGroupID), groupId)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
        var itemEntries = await contentMemberships.Get().WhereEquals(nameof(StagingGroupContentItemInfo.StagingGroupContentItemGroupID), groupId)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
        var current = pageEntries.Select(entry => (StagingGroupItemKinds.Page, entry.StagingGroupPageID,
                entry.StagingGroupPageWebPageGUID, entry.StagingGroupPageLanguageName, entry.StagingGroupPageWebsiteChannelID))
            .Concat(itemEntries.Select(entry => (StagingGroupItemKinds.ContentItem, entry.StagingGroupContentItemID,
                entry.StagingGroupContentItemItemGUID, entry.StagingGroupContentItemLanguageName, 0))).ToHashSet();
        return current.SetEquals(approved.Select(item => (item.Member.Kind, item.MembershipId, item.Member.Guid,
            item.Member.Language, item.Member.Kind == StagingGroupItemKinds.Page ? item.ContentScopeId : 0)));
    }

    public async Task<bool> RetryGroupRestore(int groupId, Guid runId, CancellationToken cancellationToken)
    {
        var requested = false;
        await Update(groupId, (state, _) =>
        {
            if (state.Run is not { CanRetryGroupRestore: true } run || run.Id != runId) return;
            if (!IsOriginalTargetConfigured(run))
            {
                throw new StagingGroupPageUnavailableException("Configure this run's original Content Sync target before retrying.");
            }

            run.MergeError = null;
            requested = true;
        }, cancellationToken, readCurrentContent: false);
        if (requested) worker.RequestRefresh();
        return requested;
    }

    public async Task<bool> ResolveInterrupted(int groupId, Guid runId, CancellationToken cancellationToken)
    {
        if (!(await users.Get()).IsAdministrator()) throw new ForbiddenAccessException();

        var resolved = false;
        await Update(groupId, (state, _) =>
        {
            var run = state.Run;
            if (run?.Id != runId || !run.IsActive) return;

            var index = run.Items.FindIndex(item => !item.Restored);
            if (index < 0 || !StagingGroupRunPresentation.NeedsReconciliation(run.Items[index])) return;

            foreach (var jobItem in run.GetJobItems(index))
            {
                jobItem.Error = "An administrator closed this run after checking the native Content Sync jobs.";
            }
            run.ConnectionError = null;
            run.Failed = true;
            resolved = true;
        }, cancellationToken);
        return resolved;
    }

    public async Task RefreshAll(CancellationToken cancellationToken)
    {
        foreach (var group in await groups.Get().GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
        {
            try
            {
                await Refresh(group, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One unavailable item/remote target must not stop other groups.
                logger.LogWarning(exception, "Could not refresh staging group {GroupId} status", group.StagingGroupID);
            }
        }
    }

    private async Task Refresh(StagingGroupInfo group, CancellationToken cancellationToken)
    {
        var state = Read(group);
        if (state.Run is { } run)
        {
            if (run.IsActive)
            {
                await Advance(group.StagingGroupID, run, cancellationToken);
                if (run.Items.Any(StagingGroupRunPresentation.NeedsReconciliation)
                    && group.StagingGroupStatus != "Submission needs review")
                {
                    await Update(group.StagingGroupID, (_, _) => { }, cancellationToken);
                }
            }
            else if (run.Merged) await Update(group.StagingGroupID, (_, _) => { }, cancellationToken);
            return;
        }

        var attempt = state.Attempt;
        if (attempt is null && state.SyncedFingerprint is null) return;
        var completed = new List<Guid>();
        var settledFailures = 0;
        var source = synchronizationOptions.Value.Source;
        if (attempt is not null && source.Enabled)
        {
            foreach (var job in attempt.Jobs.Where(job => !job.Value))
            {
                try
                {
                    // Scheduled source jobs are marked Completed at submission,
                    // before restoration. Only the target can confirm completion.
                    var target = await StagingSynchronizationStatusClient.GetStatus(
                        source.TargetUrl, source.Secret, job.Key, cancellationToken);
                    if (target?.Completed == true) completed.Add(job.Key);
                    else if (target?.Failed == true || (target?.Status is "Missing" or "Unknown")
                        && await synchronization.HasFailed(job.Key, cancellationToken))
                    {
                        settledFailures++;
                    }
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    logger.LogWarning(exception, "Could not check synchronization {SynchronizationId} for staging group {GroupId}", job.Key, group.StagingGroupID);
                }
            }
        }
        // Network calls happen outside the transaction. Reread state under a
        // serializable lock so a later attempt cannot be overwritten by this one.
        await Update(group.StagingGroupID, (current, _) =>
        {
            if (current.Attempt?.Id != attempt?.Id) return;
            foreach (var job in completed) current.Attempt!.Jobs[job] = true;
            if (settledFailures > 0 && current.Attempt!.Jobs.Values.Count(restored => !restored) == settledFailures)
            {
                current.Attempt = null;
            }
        }, cancellationToken);
    }

    private bool IsOriginalTargetConfigured(StagingGroupRun run)
    {
        var source = synchronizationOptions.Value.Source;
        return StagingGroupContentSync.CanSend(synchronizationOptions.Value)
            && string.Equals(source.TargetUrl.TrimEnd('/'), run.TargetUrl, StringComparison.Ordinal);
    }

    private async Task Advance(int groupId, StagingGroupRun run, CancellationToken cancellationToken)
    {
        if (!IsOriginalTargetConfigured(run))
        {
            const string configurationError = "This run is paused until its original Content Sync target is configured.";
            if (run.ConnectionError != configurationError)
            {
                await UpdateRun(groupId, run.Id, current =>
                    current.ConnectionError = configurationError, cancellationToken);
            }
            return;
        }

        var secret = synchronizationOptions.Value.Source.Secret;
        var index = run.Items.FindIndex(item => !item.Restored);
        if (run.ConnectionError is not null && (index < 0 || run.Items[index].JobId is null))
        {
            await UpdateRun(groupId, run.Id, current => current.ConnectionError = null, cancellationToken);
        }
        if (index < 0)
        {
            await Merge(groupId, run, secret, cancellationToken);
            return;
        }

        var item = run.Items[index];
        if (item.JobId is { } jobId)
        {
            StagingSynchronizationStatusClient.TargetStatus? target = null;
            try
            {
                target = await StagingSynchronizationStatusClient.GetStatus(run.TargetUrl, secret, jobId, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
                exception is HttpRequestException or OperationCanceledException or IOException or JsonException)
            {
                logger.LogWarning(exception, "Could not read target status for Kentico job {JobId} in staging group {GroupId}",
                    jobId, groupId);
            }

            var targetUnavailable = string.IsNullOrWhiteSpace(target?.Status);
            var targetFailed = target?.Failed == true;
            // Source-side failures can occur before the target receives the job.
            // Once the target has acknowledged a job, it remains authoritative.
            var sourceFailed = (targetUnavailable || target?.Status is "Missing" or "Unknown") && item.TargetStatus is null
                && await synchronization.HasFailed(jobId, cancellationToken);
            var failed = targetFailed || sourceFailed;
            var connectionError = targetUnavailable && !failed
                ? "Unable to check restoration status on the target. The group will check again."
                : null;
            var latestStart = index == 0 && run.ScheduledUtc > item.SubmittedUtc ? run.ScheduledUtc : item.SubmittedUtc;
            var unconfirmed = !failed && (targetUnavailable || target?.Status is "Missing" or "Unknown" or "PollingTimeout")
                && latestStart is { } time && DateTime.UtcNow - time >= TimeSpan.FromHours(2);
            var observedStatus = targetUnavailable || target?.Status is "Missing" or "Unknown" or "PollingTimeout"
                ? item.TargetStatus : target?.Status;
            if (target?.Completed != true && !failed && observedStatus == item.TargetStatus
                && item.StatusUnconfirmed == unconfirmed && run.ConnectionError == connectionError) return;

            StagingGroupRun? advanced = null;
            await UpdateRun(groupId, run.Id, current =>
            {
                var step = current.Items[index];
                if (step.JobId != jobId || step.Restored) return;
                current.ConnectionError = connectionError;
                var jobItems = current.GetJobItems(index);
                foreach (var jobItem in jobItems)
                {
                    jobItem.TargetStatus = observedStatus;
                    jobItem.StatusUnconfirmed = unconfirmed;
                }
                if (failed)
                {
                    logger.LogWarning("Kentico job {JobId} failed for staging group {GroupId} run {RunId}",
                        jobId, groupId, run.Id);
                    var message = targetFailed
                        ? "Kentico reported a restoration failure. Check the target Event log for details."
                        : "Kentico reported a synchronization failure on the source. Check the source Event log for details.";
                    foreach (var jobItem in jobItems) jobItem.Error = message;
                    current.Failed = true;
                }
                else if (target?.Completed == true)
                {
                    foreach (var jobItem in jobItems) jobItem.Restored = true;
                    advanced = current;
                }
            }, cancellationToken);
            if (advanced is not null) await Advance(groupId, advanced, cancellationToken);
            return;
        }

        if (item.SubmittingSinceUtc.HasValue) return;
        var claimed = false;
        await UpdateRun(groupId, run.Id, current =>
        {
            var step = current.Items[index];
            if (step.SubmittingSinceUtc.HasValue || step.JobId.HasValue || step.Restored) return;
            var claimedAt = DateTime.UtcNow;
            foreach (var jobItem in current.GetJobItems(index)) jobItem.SubmittingSinceUtc = claimedAt;
            claimed = true;
        }, cancellationToken);
        if (!claimed) return;

        try
        {
            var actor = await userProvider.GetAsync(run.UserId, cancellationToken);
            if (actor is null || !actor.UserEnabled)
            {
                await FailItem(groupId, run.Id, index, "The account that started this run is no longer enabled.", cancellationToken);
                return;
            }
            var scheduled = index == 0 && run.ScheduledUtc > DateTime.UtcNow ? run.ScheduledUtc?.ToLocalTime() : null;
            var submitted = await synchronization.StartQueued(item, run, actor, scheduled, cancellationToken);
            await UpdateRun(groupId, run.Id, current =>
            {
                current.References = submitted.References;
                var submittedAt = DateTime.UtcNow;
                foreach (var jobItem in current.GetJobItems(index))
                {
                    jobItem.JobId = submitted.JobId;
                    jobItem.SubmittedUtc = submittedAt;
                    jobItem.SubmittingSinceUtc = null;
                    jobItem.Error = null;
                }
            }, CancellationToken.None);
        }
        catch (StagingGroupPageUnavailableException exception)
        {
            await FailItem(groupId, run.Id, index, exception.Message, CancellationToken.None);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Create returns the identifier after submission. A transport failure can leave a native job in flight.
            logger.LogWarning(exception, "Could not confirm submission of staging group {GroupId} run {RunId} item {ItemIndex}",
                groupId, run.Id, index);
            await UpdateRun(groupId, run.Id, current =>
            {
                foreach (var jobItem in current.GetJobItems(index))
                {
                    jobItem.Error = "Kentico job submission could not be confirmed.";
                }
            }, CancellationToken.None);
        }
    }

    private Task FailItem(int groupId, Guid runId, int index, string message, CancellationToken cancellationToken) =>
        UpdateRun(groupId, runId, current =>
        {
            var step = current.Items[index];
            if (step.JobId.HasValue || step.Restored) return;
            foreach (var jobItem in current.GetJobItems(index)) jobItem.Error = message;
            current.Failed = true;
        }, cancellationToken);

    private async Task Merge(int groupId, StagingGroupRun run, string secret, CancellationToken cancellationToken)
    {
        string? error;
        try
        {
            error = await StagingSynchronizationStatusClient.MergeGroup(run.TargetUrl, secret,
                new(run.Id, run.GroupGuid, run.Name, run.Items.Select(item => item.Member).ToArray(), run.References),
                cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Could not merge staging group {GroupId} run {RunId} on the target", groupId, run.Id);
            error = "Could not reach the target to update the staging group.";
        }

        await Update(groupId, (state, _) =>
        {
            if (state.Run is not { IsActive: true } current || current.Id != run.Id) return;
            current.MergeError = error;
            if (error is not null) return;
            current.Merged = true;
            state.SyncedFingerprint = current.Snapshot.Fingerprint;
        }, cancellationToken);
    }

    private Task UpdateRun(int groupId, Guid runId, Action<StagingGroupRun> update, CancellationToken cancellationToken) =>
        Update(groupId, (state, _) =>
        {
            if (state.Run is { IsActive: true } current && current.Id == runId) update(current);
        }, cancellationToken, readCurrentContent: false);

    private Task<bool> Update(int groupId, Action<StagingGroupStatusState, StagingGroupSnapshot> update,
        CancellationToken cancellationToken, bool readCurrentContent = true) =>
        Update(groupId, (_, state, snapshot) =>
        {
            update(state, snapshot);
            return Task.CompletedTask;
        }, cancellationToken, readCurrentContent);

    private async Task<bool> Update(int groupId, Func<StagingGroupInfo, StagingGroupStatusState, StagingGroupSnapshot, Task> update,
        CancellationToken cancellationToken, bool readCurrentContent = true)
    {
        // Content reads precede the group-row lock: publishing may hold content
        // locks before adding group memberships. Do not invert that lock order.
        var snapshot = readCurrentContent ? await Snapshot(groupId, cancellationToken) : null;
        await UpdateLock.WaitAsync(cancellationToken);
        try
        {
            return await UpdateCore(groupId, snapshot, update, cancellationToken);
        }
        finally { UpdateLock.Release(); }
    }

    private async Task<bool> UpdateCore(int groupId, StagingGroupSnapshot? snapshot,
        Func<StagingGroupInfo, StagingGroupStatusState, StagingGroupSnapshot, Task> update, CancellationToken cancellationToken)
    {
        using var connection = new CMSConnectionScope(true);
        connection.Open();
        connection.Connection.BeginTransaction(System.Data.IsolationLevel.Serializable);
        try
        {
            // Serialize read/modify/write across web instances as well as within
            // this process. Read the row directly rather than a cached Info.
            var group = await StagingGroupWrites.GetLocked(groups, groupId, cancellationToken);
            if (group is not null)
            {
                var state = Read(group);
                var current = snapshot ?? state.Run?.Snapshot;
                if (current is not null)
                {
                    var previousRunId = state.Run?.Id;
                    await update(group, state, current);
                    var status = state.Reconcile(current);
                    var data = JsonSerializer.Serialize(state);
                    if (group.StagingGroupStatus != status || group.StagingGroupStatusData != data)
                    {
                        if (group.StagingGroupStatus != status && state.Run is { HasGroupHistory: true } run
                            && run.Id == previousRunId)
                        {
                            await StagingGroupSyncHistory.UpdateGroup(historyEntries, run, status, cancellationToken);
                        }
                        group.StagingGroupStatus = status;
                        group.StagingGroupStatusData = data;
                        await groups.SetAsync(group, cancellationToken);
                    }
                }
            }
            connection.Connection.CommitTransaction();
            return group is not null;
        }
        catch
        {
            connection.Connection.RollbackTransaction();
            throw;
        }
    }

    internal static StagingGroupStatusState Read(StagingGroupInfo group) =>
        string.IsNullOrWhiteSpace(group.StagingGroupStatusData) ? new()
            : JsonSerializer.Deserialize<StagingGroupStatusState>(group.StagingGroupStatusData)
                ?? throw new InvalidOperationException("The staging group status data is invalid.");

    private async Task<StagingGroupSnapshot> Snapshot(int groupId, CancellationToken cancellationToken)
    {
        var entries = new List<(string Kind, Guid Guid, string Language, int Channel)>();
        entries.AddRange((await pages.Get().WhereEquals(nameof(StagingGroupPageInfo.StagingGroupPageGroupID), groupId)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).Select(entry =>
                ("Page", entry.StagingGroupPageWebPageGUID, entry.StagingGroupPageLanguageName, entry.StagingGroupPageWebsiteChannelID)));
        entries.AddRange((await contentMemberships.Get().WhereEquals(nameof(StagingGroupContentItemInfo.StagingGroupContentItemGroupID), groupId)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).Select(entry =>
                ("ContentItem", entry.StagingGroupContentItemItemGUID, entry.StagingGroupContentItemLanguageName, 0)));
        var languageIds = (await languages.Get().GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .ToDictionary(language => language.ContentLanguageName, language => language.ContentLanguageID, StringComparer.OrdinalIgnoreCase);
        var values = new List<string>();
        var hasDrafts = false;
        foreach (var entry in entries.OrderBy(entry => entry.Kind, StringComparer.Ordinal)
            .ThenBy(entry => entry.Guid).ThenBy(entry => entry.Language, StringComparer.Ordinal).ThenBy(entry => entry.Channel))
        {
            var page = entry.Kind == "Page" ? await webPages.GetAsync(entry.Guid, cancellationToken) : null;
            var item = entry.Kind == "Page"
                ? page is null ? null : await contentItems.GetAsync(page.WebPageItemContentItemID, cancellationToken)
                : await contentItems.GetAsync(entry.Guid, cancellationToken);
            ContentItemLanguageMetadataInfo? variant = null;
            if (item is not null && languageIds.TryGetValue(entry.Language, out var languageId))
            {
                variant = (await metadata.Get()
                    .WhereEquals(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentItemID), item.ContentItemID)
                    .WhereEquals(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentLanguageID), languageId)
                    .TopN(1).GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).SingleOrDefault();
            }
            // A newer draft is deliberately not sent by the native sync engine.
            hasDrafts |= variant is null || variant.ContentItemLanguageMetadataLatestVersionStatus is not (VersionStatus.Published or VersionStatus.Unpublished);
            values.Add(JsonSerializer.Serialize(new
            {
                entry.Kind, entry.Guid, entry.Language, entry.Channel,
                Parent = page?.WebPageItemParentID, Path = page?.WebPageItemTreePath, Order = page?.WebPageItemOrder,
                Name = item?.ContentItemName, Secured = item?.ContentItemIsSecured, Folder = item?.ContentItemContentFolderID,
                Modified = variant?.ContentItemLanguageMetadataModifiedWhen,
                Version = variant?.ContentItemLanguageMetadataVersionTimestamp,
                Status = variant?.ContentItemLanguageMetadataLatestVersionStatus
            }));
        }
        var snapshot = JsonSerializer.Serialize(new { Target = synchronizationOptions.Value.Source.TargetUrl, Members = values });
        return new StagingGroupSnapshot(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(snapshot))), hasDrafts, entries.Count);
    }
}
