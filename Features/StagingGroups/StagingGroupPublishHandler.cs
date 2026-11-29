using CMS.Base;
using CMS.ContentEngine;
using CMS.ContentEngine.Internal;
using CMS.DataEngine;
using CMS.Websites;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Kentico.Xperience.Admin.Base.Authentication;

namespace Site.XperienceCustomization.Features.StagingGroups;

// Kentico registers event handlers as singletons. Resolve user-aware services
// from the current request instead of capturing scoped services in this class.
public sealed class StagingGroupPublishHandler(
    IHttpContextAccessor httpContexts,
    ILogger<StagingGroupPublishHandler> logger) :
    IAsyncEventHandler<AfterPublishWebPageEvent>, IAsyncEventHandler<AfterPublishContentItemEvent>
{
    public Task HandleAsync(AfterPublishWebPageEvent asyncEvent, CancellationToken cancellationToken) =>
        Capture("Page", asyncEvent.Data.ID, asyncEvent.Data.ContentLanguageName, async (services, groupId) =>
        {
            var staging = services.GetRequiredService<IStagingGroupService>();
            var page = await staging.GetPage(asyncEvent.Data.WebsiteChannelID, asyncEvent.Data.ID,
                asyncEvent.Data.ContentLanguageName, cancellationToken);
            await staging.AddPage(groupId, page, cancellationToken);
        });

    public Task HandleAsync(AfterPublishContentItemEvent asyncEvent, CancellationToken cancellationToken) =>
        Capture("ContentItem", asyncEvent.Data.ID, asyncEvent.Data.ContentLanguageName, async (services, groupId) =>
        {
            // Core content events can also represent channel-bound content.
            // Only reusable Content hub items belong in this membership table.
            var item = await services.GetRequiredService<IInfoProvider<ContentItemInfo>>()
                .GetAsync(asyncEvent.Data.ID, cancellationToken);
            if (item is null || !item.ContentItemIsReusable) return;
            await services.GetRequiredService<IStagingGroupContentItemService>().AddItems(groupId,
                [asyncEvent.Data.ID], asyncEvent.Data.ContentLanguageName, cancellationToken);
        });

    private async Task Capture(string kind, int itemId, string language, Func<IServiceProvider, int, Task> add)
    {
        var context = httpContexts.HttpContext;
        // First version: authenticated administration publishing only. Background
        // scheduled operations and incoming content-sync requests have no such user.
        if (context?.User.Identity?.IsAuthenticated != true || !context.Request.Path.StartsWithSegments("/admin/api")) return;

        int? groupId = null;
        try
        {
            var services = context.RequestServices;
            var user = await services.GetRequiredService<IAuthenticatedUserAccessor>().Get();
            if (user.UserID <= 0 || string.Equals(user.UserName, "kentico-system-service", StringComparison.OrdinalIgnoreCase)) return;
            var group = await services.GetRequiredService<IStagingGroupUserSelectionService>().GetCurrent();
            if (group is null) return;
            groupId = group.StagingGroupID;
            await add(services, groupId.Value);
        }
        catch (StagingGroupLockedException)
        {
            // Publishing can continue while membership in the active group is frozen.
        }
        catch (Exception exception)
        {
            // The publish has already succeeded. Optional group capture must not
            // turn it into a failed publish or trigger a second publication.
            logger.LogError(exception,
                "Automatic staging-group capture failed for {Kind} {ItemId}, language {Language}, group {GroupId}. The publish was preserved.",
                kind, itemId, language, groupId);
        }
    }
}
