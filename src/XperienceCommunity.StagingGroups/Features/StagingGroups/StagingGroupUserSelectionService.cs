using CMS;
using CMS.DataEngine;

using Kentico.Xperience.Admin.Base.Authentication;

using Site.XperienceCustomization.Classes.StagingGroup;
using Site.XperienceCustomization.Classes.StagingGroupUserSelection;
using Site.XperienceCustomization.Features.StagingGroups;


namespace Site.XperienceCustomization.Features.StagingGroups;

public interface IStagingGroupUserSelectionService
{
    Task<StagingGroupInfo?> GetCurrent(CancellationToken cancellationToken = default);
    Task SetCurrent(int? groupId, CancellationToken cancellationToken = default);
    Task<bool> UnselectCurrent(int groupId, CancellationToken cancellationToken = default);
    Task DeleteGroupSelections(int groupId, CancellationToken cancellationToken);
}

public sealed class StagingGroupUserSelectionService(
    IInfoProvider<StagingGroupUserSelectionInfo> selections,
    IInfoProvider<StagingGroupInfo> groups,
    IAuthenticatedUserAccessor users) : IStagingGroupUserSelectionService
{
    public async Task<StagingGroupInfo?> GetCurrent(CancellationToken cancellationToken = default)
    {
        var user = await users.Get();
        var selection = (await selections.Get()
            .WhereEquals(nameof(StagingGroupUserSelectionInfo.StagingGroupUserSelectionUserID), user.UserID)
            .OrderBy(nameof(StagingGroupUserSelectionInfo.StagingGroupUserSelectionID)).TopN(1)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).FirstOrDefault();
        return selection is null ? null : await groups.GetAsync(selection.StagingGroupUserSelectionGroupID, cancellationToken);
    }

    public Task SetCurrent(int? groupId, CancellationToken cancellationToken = default) =>
        SaveCurrent(groupId, null, cancellationToken);

    public Task<bool> UnselectCurrent(int groupId, CancellationToken cancellationToken = default)
    {
        if (groupId <= 0) throw new ArgumentOutOfRangeException(nameof(groupId));
        return SaveCurrent(null, groupId, cancellationToken);
    }

    private async Task<bool> SaveCurrent(int? groupId, int? expectedGroupId, CancellationToken cancellationToken)
    {
        if (groupId is <= 0) throw new ArgumentOutOfRangeException(nameof(groupId));
        var user = await users.Get();
        using var connection = new CMSConnectionScope(true);
        connection.Open();
        connection.Connection.BeginTransaction(System.Data.IsolationLevel.Serializable);
        try
        {
            if (groupId.HasValue && await groups.GetAsync(groupId.Value, cancellationToken) is null)
            {
                throw new StagingGroupNotFoundException();
            }
            var existing = (await selections.Get()
                .WhereEquals(nameof(StagingGroupUserSelectionInfo.StagingGroupUserSelectionUserID), user.UserID)
                .OrderBy(nameof(StagingGroupUserSelectionInfo.StagingGroupUserSelectionID))
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).ToList();
            // A stale Unselect action must not clear a different group selected
            // in another tab. The check and deletion share the transaction.
            if (expectedGroupId.HasValue)
            {
                existing = existing.Where(selection => selection.StagingGroupUserSelectionGroupID == expectedGroupId.Value).ToList();
            }
            if (groupId.HasValue)
            {
                var selection = existing.FirstOrDefault() ?? new StagingGroupUserSelectionInfo
                {
                    StagingGroupUserSelectionUserID = user.UserID
                };
                selection.StagingGroupUserSelectionGroupID = groupId.Value;
                await selections.SetAsync(selection, cancellationToken);
                foreach (var duplicate in existing.Skip(1)) await selections.DeleteAsync(duplicate, cancellationToken);
            }
            else
            {
                foreach (var selection in existing) await selections.DeleteAsync(selection, cancellationToken);
            }
            connection.Connection.CommitTransaction();
            return !expectedGroupId.HasValue || existing.Count > 0;
        }
        catch
        {
            connection.Connection.RollbackTransaction();
            throw;
        }
    }

    public async Task DeleteGroupSelections(int groupId, CancellationToken cancellationToken)
    {
        var entries = await selections.Get()
            .WhereEquals(nameof(StagingGroupUserSelectionInfo.StagingGroupUserSelectionGroupID), groupId)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
        foreach (var entry in entries) await selections.DeleteAsync(entry, cancellationToken);
    }
}
