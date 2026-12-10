namespace Site.XperienceCustomization.Features.StagingGroups;

public static class StagingGroupStatuses
{
    public const string New = "New";
    public const string Synced = "Synced";
    public const string ChangesPending = "Changes pending";
}

public sealed record StagingGroupSnapshot(string Fingerprint, bool HasUnsentDrafts, int Count = 0);

public sealed record StagingGroupTransferMember(string Kind, Guid Guid, string Language);

public sealed record StagingGroupTransferReference(StagingGroupTransferMember Source, Guid SourceVersionGuid,
    StagingGroupTransferMember Target, Guid FieldGuid, Guid ReferenceGuid);

public sealed record StagingGroupTransfer(Guid RunId, Guid GroupGuid, string Name,
    IReadOnlyList<StagingGroupTransferMember> Members, IReadOnlyList<StagingGroupTransferReference>? References = null);

public sealed class StagingGroupRunItem
{
    public required StagingGroupTransferMember Member { get; init; }
    public required int MembershipId { get; init; }
    public required int ContentItemId { get; init; }
    public required int LanguageId { get; init; }
    public required int ContentScopeId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public Guid? JobId { get; set; }
    public DateTime? SubmittingSinceUtc { get; set; }
    public DateTime? SubmittedUtc { get; set; }
    public string? TargetStatus { get; set; }
    public bool StatusUnconfirmed { get; set; }
    public bool Restored { get; set; }
    public string? Error { get; set; }
}

public sealed class StagingGroupRun
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid GroupGuid { get; init; }
    public required string Name { get; init; }
    public required string TargetUrl { get; init; }
    public required int UserId { get; init; }
    public required string Culture { get; init; }
    public DateTime? ScheduledUtc { get; init; }
    // Runs saved before the option was introduced included dependencies.
    public bool IncludeDependencies { get; init; } = true;
    // Older runs keep their original job layout, including any job already submitted.
    public bool UseSharedJob { get; init; }
    public bool HasGroupHistory { get; init; }
    public IReadOnlyList<StagingGroupTransferReference>? References { get; set; }
    public required StagingGroupSnapshot Snapshot { get; init; }
    public required List<StagingGroupRunItem> Items { get; init; }
    public bool Merged { get; set; }
    public bool Failed { get; set; }
    public string? MergeError { get; set; }
    public string? ConnectionError { get; set; }
    public bool IsActive => !Merged && !Failed;
    public int RestoredCount => Items.Count(item => item.Restored);
    internal IReadOnlyList<StagingGroupRunItem> GetJobItems(int index) => UseSharedJob ? Items : [Items[index]];
    internal bool CanRetryGroupRestore => IsActive && MergeError is not null && Items.Count > 0 && RestoredCount == Items.Count;
}

public sealed record StagingGroupRunItemProgress(int MembershipId, StagingGroupTransferMember Member, string Status, string? Error);

public sealed record StagingGroupRunProgress(Guid RunId, int Restored, int Total, string Status, string? Error,
    bool Active, bool NeedsReconciliation, bool CanRetryGroupRestore, IReadOnlyList<StagingGroupRunItemProgress> Items);

internal static class StagingGroupRunPresentation
{
    internal static bool NeedsReconciliation(StagingGroupRunItem item) =>
        item.StatusUnconfirmed || item.JobId is null && item.SubmittingSinceUtc is { } started
        && (item.Error is not null || DateTime.UtcNow - started >= TimeSpan.FromMinutes(5));

    internal static StagingGroupRunProgress? Describe(StagingGroupRun? run)
    {
        if (run is null) return null;
        var needsReconciliation = run.IsActive && run.Items.Any(NeedsReconciliation);
        var status = run switch
        {
            { Merged: true } => "Target group updated",
            { Failed: true } => "Group sync failed",
            { CanRetryGroupRestore: true } => "Target group update failed",
            _ when needsReconciliation => "Submission needs review",
            _ when run.RestoredCount == run.Items.Count => "Content restored · group update pending",
            _ => "Group sync in progress"
        };
        return new(run.Id, run.RestoredCount, run.Items.Count, status, run.ConnectionError ?? run.MergeError, run.IsActive,
            needsReconciliation, run.CanRetryGroupRestore, run.Items.Select(item => new StagingGroupRunItemProgress(
                item.MembershipId, item.Member, ItemStatus(item, run.Failed), item.Error)).ToArray());
    }

    private static string ItemStatus(StagingGroupRunItem item, bool failed) => item switch
    {
        { Restored: true } => "Restored",
        _ when failed && item.Error is not null => "Failed",
        _ when NeedsReconciliation(item) => "Job needs review",
        { TargetStatus: "Restoring" } => "Restoring",
        { JobId: not null } => "Awaiting restoration",
        { SubmittingSinceUtc: not null } => "Submitting",
        _ => failed ? "Not started" : "Queued"
    };
}

// Persist the attempt before starting transfers. An interrupted/partial start can
// never be mistaken for a successfully synchronized group after a process restart.
public sealed class StagingGroupSyncAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime StartedUtc { get; set; } = DateTime.UtcNow;
    public StagingGroupSnapshot Snapshot { get; set; } = new("", false);
    public int ExpectedCount { get; set; }
    public bool Sealed { get; set; }
    public Dictionary<Guid, bool> Jobs { get; set; } = [];

    public bool IsComplete => Sealed && ExpectedCount > 0 && Jobs.Count == ExpectedCount && Jobs.Values.All(completed => completed);
}

public sealed class StagingGroupStatusState
{
    public string? SyncedFingerprint { get; set; }
    public StagingGroupSyncAttempt? Attempt { get; set; }
    public StagingGroupRun? Run { get; set; }

    public string Reconcile(StagingGroupSnapshot current)
    {
        if (Attempt?.IsComplete == true)
        {
            SyncedFingerprint = Attempt.Snapshot.Fingerprint;
            Attempt = null;
        }
        if (Run is { IsActive: true } run)
        {
            if (run.Items.Any(StagingGroupRunPresentation.NeedsReconciliation)) return "Submission needs review";
            if (run.CanRetryGroupRestore) return "Target group update failed";
            if (run.RestoredCount == run.Items.Count) return "Content restored · group update pending";
            return $"{run.RestoredCount} of {run.Items.Count} restored";
        }
        if (Run is { Failed: true } failed)
        {
            return $"Failed · {failed.RestoredCount} of {failed.Items.Count} restored";
        }
        return SyncedFingerprint is null ? StagingGroupStatuses.New
            : SyncedFingerprint == current.Fingerprint && !current.HasUnsentDrafts
                ? StagingGroupStatuses.Synced : StagingGroupStatuses.ChangesPending;
    }
}
