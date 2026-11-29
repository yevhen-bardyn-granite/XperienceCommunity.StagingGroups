using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using CMS.ContentEngine;
using CMS.ContentEngine.Internal;
using CMS.ContentSynchronization;
using CMS.DataEngine;
using CMS.Membership;
using CMS.Websites;
using CMS.Websites.Internal;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

using Site.XperienceCustomization.Classes.StagingGroup;
using Site.XperienceCustomization.Classes.StagingGroupContentItem;
using Site.XperienceCustomization.Classes.StagingGroupPage;
using Site.XperienceCustomization.Features.StagingGroups;

namespace Site.Web.Features.Admin;

[ApiController]
[AllowAnonymous] // Authenticate the server-to-server request against Content Sync target options.
[Route(StagingSynchronizationStatusClient.GroupMergeRoute)]
public sealed class StagingGroupMergeController(
    IOptions<ContentSynchronizationOptions> options,
    IInfoProvider<StagingGroupInfo> groups,
    IInfoProvider<StagingGroupPageInfo> pages,
    IInfoProvider<StagingGroupContentItemInfo> items,
    IInfoProvider<WebPageItemInfo> webPages,
    IInfoProvider<ContentItemInfo> contentItems,
    IInfoProvider<ContentLanguageInfo> languages,
    IInfoProvider<ContentItemLanguageMetadataInfo> variants,
    IInfoProvider<UserInfo> users,
    ILogger<StagingGroupMergeController> logger) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Merge(StagingGroupTransfer request, CancellationToken cancellationToken)
    {
        var target = options.Value.Target;
        if (!target.Enabled) return NotFound();
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization.ToString(), out var credential)
            || !string.Equals(credential.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || credential.Parameter is not { } provided || target.Secret is not { Length: >= 32 } secret
            || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(secret)),
                SHA256.HashData(Encoding.UTF8.GetBytes(provided))))
        {
            return Unauthorized();
        }

        var name = request.Name?.Trim();
        if (request.RunId == Guid.Empty || request.GroupGuid == Guid.Empty || name is not { Length: > 0 and <= 200 }
            || request.Members is not { Count: > 0 } || request.Members.Any(member => member is null
                || member.Guid == Guid.Empty || string.IsNullOrWhiteSpace(member.Language)
                || member.Kind is not (StagingGroupItemKinds.Page or StagingGroupItemKinds.ContentItem)))
        {
            return BadRequest();
        }

        try
        {
            await MergeCore(request, name, cancellationToken);
            return NoContent();
        }
        catch (StagingGroupLockedException)
        {
            return StatusCode(StatusCodes.Status423Locked);
        }
        catch (StagingGroupPageUnavailableException exception)
        {
            logger.LogWarning("Staging group merge {RunId} could not be applied: {Reason}", request.RunId, exception.Message);
            return Conflict();
        }
    }

    private async Task MergeCore(StagingGroupTransfer request, string name, CancellationToken cancellationToken)
    {
        using var connection = new CMSConnectionScope(true);
        connection.Open();
        connection.Connection.BeginTransaction(System.Data.IsolationLevel.Serializable);
        try
        {
            var members = await ResolveMembers(request.Members, cancellationToken);
            var candidates = (await StagingGroupWrites.LockedGroups(groups)
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).ToList();
            var matches = candidates.Where(group => StagingGroupWrites.NameMatches(group, name)).Take(2).ToList();
            if (matches.Count > 1)
            {
                throw new StagingGroupPageUnavailableException("More than one group on the target has the requested name.");
            }

            var group = matches.SingleOrDefault();
            if (group is null)
            {
                if (candidates.Any(existing => existing.StagingGroupGUID == request.GroupGuid))
                {
                    throw new StagingGroupPageUnavailableException("The group GUID already belongs to a different target group name.");
                }
                var owner = (await users.Get().WhereEquals(nameof(UserInfo.UserName), "kentico-system-service")
                    .TopN(1).GetEnumerableTypedResultAsync(cancellationToken: cancellationToken)).SingleOrDefault()
                    ?? throw new StagingGroupPageUnavailableException("The Kentico system service account is missing on the target.");
                group = new StagingGroupInfo
                {
                    StagingGroupGUID = request.GroupGuid,
                    StagingGroupName = name,
                    StagingGroupCreatedWhen = DateTime.Now,
                    StagingGroupCreatedByUserID = owner.UserID,
                    StagingGroupStatus = StagingGroupStatuses.New,
                    StagingGroupStatusData = JsonSerializer.Serialize(new StagingGroupStatusState())
                };
                await groups.SetAsync(group, cancellationToken);
            }
            else
            {
                StagingGroupWrites.EnsureEditable(group);
            }

            await AddMissing(group.StagingGroupID, members, cancellationToken);
            connection.Connection.CommitTransaction();
        }
        catch
        {
            connection.Connection.RollbackTransaction();
            throw;
        }
    }

    private async Task<List<ResolvedMember>> ResolveMembers(IReadOnlyList<StagingGroupTransferMember> members,
        CancellationToken cancellationToken)
    {
        var availableLanguages = (await languages.Get().GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .ToDictionary(language => language.ContentLanguageName, StringComparer.OrdinalIgnoreCase);
        var resolved = new List<ResolvedMember>();
        foreach (var batch in members.Distinct().Chunk(250))
        {
            var targets = await GetTargets(batch, cancellationToken);
            var contentIds = targets.Values.Select(target => target.ContentId).Distinct().ToArray();
            var languageIds = batch.Select(member => availableLanguages.GetValueOrDefault(member.Language)?.ContentLanguageID)
                .OfType<int>().Distinct().ToArray();
            var targetVariants = new HashSet<(int ContentId, int LanguageId)>();
            if (contentIds.Length > 0 && languageIds.Length > 0)
            {
                var rows = await variants.Get()
                    .WhereIn(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentItemID), contentIds)
                    .WhereIn(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentLanguageID), languageIds)
                    .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
                targetVariants = rows.Select(row => (row.ContentItemLanguageMetadataContentItemID,
                    row.ContentItemLanguageMetadataContentLanguageID)).ToHashSet();
            }
            foreach (var member in batch)
            {
                if (!targets.TryGetValue((member.Kind, member.Guid), out var target)
                    || !availableLanguages.TryGetValue(member.Language, out var language)
                    || !targetVariants.Contains((target.ContentId, language.ContentLanguageID)))
                {
                    throw new StagingGroupPageUnavailableException(
                        $"Target content {member.Guid:D} in language {member.Language} could not be resolved.");
                }
                resolved.Add(new(member.Guid, language.ContentLanguageName, target.ChannelId));
            }
        }
        return resolved;
    }

    private async Task<Dictionary<(string Kind, Guid Guid), TargetContent>> GetTargets(
        IReadOnlyList<StagingGroupTransferMember> members, CancellationToken cancellationToken)
    {
        var targets = new Dictionary<(string Kind, Guid Guid), TargetContent>();
        var pageGuids = members.Where(member => member.Kind == StagingGroupItemKinds.Page)
            .Select(member => member.Guid).Distinct().ToArray();
        if (pageGuids.Length > 0)
        {
            var matches = await webPages.Get().WhereIn(nameof(WebPageItemInfo.WebPageItemGUID), pageGuids)
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
            foreach (var page in matches)
            {
                targets.Add((StagingGroupItemKinds.Page, page.WebPageItemGUID),
                    new(page.WebPageItemContentItemID, page.WebPageItemWebsiteChannelID));
            }
        }
        var itemGuids = members.Where(member => member.Kind == StagingGroupItemKinds.ContentItem)
            .Select(member => member.Guid).Distinct().ToArray();
        if (itemGuids.Length > 0)
        {
            var matches = await contentItems.Get().WhereIn(nameof(ContentItemInfo.ContentItemGUID), itemGuids)
                .WhereTrue(nameof(ContentItemInfo.ContentItemIsReusable))
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
            foreach (var item in matches)
            {
                targets.Add((StagingGroupItemKinds.ContentItem, item.ContentItemGUID), new(item.ContentItemID, null));
            }
        }
        return targets;
    }

    private async Task AddMissing(int groupId, IReadOnlyList<ResolvedMember> members, CancellationToken cancellationToken)
    {
        var pageKeys = (await pages.Get()
                .WhereEquals(nameof(StagingGroupPageInfo.StagingGroupPageGroupID), groupId)
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .Select(page => (page.StagingGroupPageWebPageGUID, page.StagingGroupPageLanguageName.ToUpperInvariant())).ToHashSet();
        var itemKeys = (await items.Get()
                .WhereEquals(nameof(StagingGroupContentItemInfo.StagingGroupContentItemGroupID), groupId)
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .Select(item => (item.StagingGroupContentItemItemGUID, item.StagingGroupContentItemLanguageName.ToUpperInvariant())).ToHashSet();
        foreach (var member in members)
        {
            var key = (member.Guid, member.Language.ToUpperInvariant());
            if (member.ChannelId is { } channelId)
            {
                if (!pageKeys.Add(key)) continue;
                await pages.SetAsync(new StagingGroupPageInfo
                {
                    StagingGroupPageGroupID = groupId,
                    StagingGroupPageWebPageGUID = member.Guid,
                    StagingGroupPageLanguageName = member.Language,
                    StagingGroupPageWebsiteChannelID = channelId,
                    StagingGroupPageLastCapturedWhen = DateTime.Now
                }, cancellationToken);
            }
            else if (itemKeys.Add(key))
            {
                await items.SetAsync(new StagingGroupContentItemInfo
                {
                    StagingGroupContentItemGroupID = groupId,
                    StagingGroupContentItemItemGUID = member.Guid,
                    StagingGroupContentItemLanguageName = member.Language,
                    StagingGroupContentItemAddedWhen = DateTime.Now
                }, cancellationToken);
            }
        }
    }

    private sealed record TargetContent(int ContentId, int? ChannelId);
    private sealed record ResolvedMember(Guid Guid, string Language, int? ChannelId);
}
