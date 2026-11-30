using CMS.DataEngine;

using Site.XperienceCustomization.Classes.StagingGroup;

namespace Site.XperienceCustomization.Features.StagingGroups;

internal static class StagingGroupWrites
{
    internal static ObjectQuery<StagingGroupInfo> LockedGroups(IInfoProvider<StagingGroupInfo> groups) =>
        groups.Get().From(new QuerySource(new QuerySourceTable("Site_StagingGroup", null, ["UPDLOCK", "HOLDLOCK"])));

    internal static async Task<StagingGroupInfo?> GetLocked(IInfoProvider<StagingGroupInfo> groups, int groupId,
        CancellationToken cancellationToken) =>
        (await LockedGroups(groups).WhereEquals(nameof(StagingGroupInfo.StagingGroupID), groupId).TopN(1)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).SingleOrDefault();

    internal static bool NameMatches(StagingGroupInfo group, string trimmedName) =>
        string.Equals(group.StagingGroupName.Trim(), trimmedName, StringComparison.OrdinalIgnoreCase);

    internal static void EnsureEditable(StagingGroupInfo group)
    {
        if (StagingGroupStatusService.Read(group).Run?.IsActive == true) throw new StagingGroupLockedException();
    }

    internal static async Task<T> ChangeMembership<T>(IInfoProvider<StagingGroupInfo> groups, int groupId,
        Func<Task<T>> change, CancellationToken cancellationToken)
    {
        using var connection = new CMSConnectionScope(true);
        connection.Open();
        connection.Connection.BeginTransaction(System.Data.IsolationLevel.Serializable);
        try
        {
            var group = await GetLocked(groups, groupId, cancellationToken) ?? throw new StagingGroupNotFoundException();
            EnsureEditable(group);
            var result = await change();
            connection.Connection.CommitTransaction();
            return result;
        }
        catch
        {
            connection.Connection.RollbackTransaction();
            throw;
        }
    }
}
