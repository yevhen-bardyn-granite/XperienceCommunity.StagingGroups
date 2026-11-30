using CMS.Websites;

using Site.XperienceCustomization.Classes.StagingGroup;

namespace Site.XperienceCustomization.Features.StagingGroups;

public interface IStagingGroupService
{
    Task<bool> HasGroups(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StagingGroupInfo>> GetGroups(CancellationToken cancellationToken = default);
    Task<StagingGroupInfo> CreateGroup(string name, CancellationToken cancellationToken = default);
    Task<bool> DeleteGroup(int groupId, CancellationToken cancellationToken = default);
    Task<bool> RemovePage(int groupId, int membershipId, CancellationToken cancellationToken = default);
    Task<StagingPage> GetGroupPage(int groupId, int membershipId, CancellationToken cancellationToken = default);
    Task<bool> CanSynchronizePage(StagingPage page, CancellationToken cancellationToken = default);
    Task<StagingPage> GetPage(int channelId, int pageId, string language, CancellationToken cancellationToken = default);
    Task<bool> AddPage(int groupId, StagingPage page, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StagingGroupPageRow>> GetPages(int groupId, CancellationToken cancellationToken = default);
}

public sealed record StagingPage(WebPageMetadata Metadata, string Language, string DisplayName);

public sealed record StagingGroupPageRow(
    int Id, Guid PageGuid, string Title, string Channel, string Language, DateTime AddedWhen, string? EditUrl,
    string Kind = StagingGroupItemKinds.Page);

public static class StagingGroupItemKinds
{
    public const string Page = "Page";
    public const string ContentItem = "ContentItem";
}

public sealed class StagingGroupNotFoundException()
    : Exception("The staging group no longer exists. Reopen the dialog and select another group.");

public class StagingGroupPageUnavailableException(string message) : Exception(message);

public sealed class StagingGroupLockedException()
    : StagingGroupPageUnavailableException("This staging group is locked while a sync run is active. Wait for the run to finish before making changes.");
