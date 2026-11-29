using Kentico.Xperience.Admin.Base;
using Kentico.Xperience.Admin.Base.Authentication;
using Kentico.Xperience.Admin.Base.UIPages;

using Microsoft.AspNetCore.Authorization;

using Site.XperienceCustomization.Features.StagingGroups;
using Site.XperienceCustomization.UIPages.StagingGroups;

namespace Site.Web.Features.Admin;

[ApiController]
[Route("admin/api/site/staging-groups/reminder")]
// The installed Kentico administration uses this identity cookie scheme.
[Authorize(AuthenticationSchemes = "Xperience.Application")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StagingGroupReminderController(
    IStagingGroupUserSelectionService selections,
    IAuthenticatedUserAccessor users,
    IPageLinkGenerator links) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var user = await users.Get();
        var group = await selections.GetCurrent(cancellationToken);
        return Ok(new
        {
            userId = user.UserID,
            groupId = group?.StagingGroupID,
            groupName = group?.StagingGroupName,
            contentHubPath = AdminUrl<ContentHubApplication>(),
            manageUrl = AdminUrl<StagingGroupsListingPage>()
        });
    }

    // GetPath returns a path within the admin router, without its /admin base.
    private string AdminUrl<TPage>() where TPage : IPage =>
        Request.PathBase.Add(new PathString("/admin")).Add(new PathString(links.GetPath<TPage>())).Value!;
}
