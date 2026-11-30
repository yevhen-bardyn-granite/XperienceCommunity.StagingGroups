using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using Site.Web.Features.Admin;
using Site.Web.Middlewares;

namespace StagingGroups;

public static class StagingGroupsExtensions
{
    /// <summary>
    /// Makes the Staging Groups controllers available to the host's MVC application.
    /// </summary>
    public static IMvcBuilder AddStagingGroups(this IMvcBuilder mvc) =>
        mvc.AddApplicationPart(typeof(StagingGroupMergeController).Assembly);

    /// <summary>
    /// Enables the active-group reminder and the website tree menu action in the admin shell.
    /// </summary>
    public static IApplicationBuilder UseStagingGroupsAdminEnhancements(this IApplicationBuilder app) =>
        app.UseMiddleware<StagingGroupsAdminMiddleware>();
}
