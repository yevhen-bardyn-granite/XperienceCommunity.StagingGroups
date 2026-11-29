using System.Text;

using Site.XperienceCustomization.Modules;

namespace Site.Web.Middlewares;

/// <summary>
/// Loads the custom client module on the admin shell so the content-tree adapter
/// and staging reminder are available before an editor opens a custom component.
/// </summary>
public sealed class StagingGroupsAdminMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        // Matches the administration path already used by the host middleware.
        var adminPath = new PathString("/admin");
        if (!HttpMethods.IsGet(context.Request.Method) ||
            !context.Request.Path.StartsWithSegments(adminPath, out var remaining) ||
            remaining.StartsWithSegments("/api") || remaining.StartsWithSegments("/adminresources") ||
            !context.Request.Headers.Accept.Any(value => value?.Contains("text/html", StringComparison.OrdinalIgnoreCase) == true))
        {
            await next(context);
            return;
        }

        var originalBody = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next(context);
            context.Response.Body = originalBody;
            if (context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true &&
                !context.Response.Headers.ContainsKey("Content-Encoding"))
            {
                var html = Encoding.UTF8.GetString(buffer.ToArray());
                const string nativeBootstrap = "System.import('@kentico/xperience-admin-app');";
                const string customBootstrap = "System.import('@kentico/xperience-admin-app').then(function () { return System.import('"
                    + ClientSiteWebAdminRegistrationModule.ClientModuleName + "'); });";
                if (html.Contains(nativeBootstrap, StringComparison.Ordinal))
                {
                    var bytes = Encoding.UTF8.GetBytes(html.Replace(nativeBootstrap, customBootstrap, StringComparison.Ordinal));
                    context.Response.ContentLength = bytes.Length;
                    await originalBody.WriteAsync(bytes, context.RequestAborted);
                    return;
                }
            }

            buffer.Position = 0;
            await buffer.CopyToAsync(originalBody, context.RequestAborted);
        }
        finally
        {
            context.Response.Body = originalBody;
        }
    }
}
