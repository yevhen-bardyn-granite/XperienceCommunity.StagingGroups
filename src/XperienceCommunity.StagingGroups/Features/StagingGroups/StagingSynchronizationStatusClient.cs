using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Site.XperienceCustomization.Features.StagingGroups;

// Kentico 31.8.4's communicator is internal. Use its read-only v1 HTTP
// contract, isolated here so upgrades can be checked without reflection.
public static class StagingSynchronizationStatusClient
{
    public const string GroupMergeRoute = "api/staging-groups/v1/merge";
    public const string GroupMergeWithReferencesRoute = "api/staging-groups/v2/merge";

    private static readonly HttpClient Client = CreateClient(TimeSpan.FromSeconds(10));
    private static readonly HttpClient MergeClient = CreateClient(TimeSpan.FromMinutes(2));

    private static HttpClient CreateClient(TimeSpan timeout) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromHours(1)
    }) { Timeout = timeout };

    public static Task<bool> IsCompleted(string targetUrl, string secret, Guid jobId, CancellationToken cancellationToken) =>
        IsCompleted(Client, targetUrl, secret, jobId, cancellationToken);

    public static async Task<bool> IsCompleted(HttpClient client, string targetUrl, string secret, Guid jobId,
        CancellationToken cancellationToken) =>
        (await GetStatus(client, targetUrl, secret, jobId, cancellationToken))?.Completed == true;

    public static Task<TargetStatus?> GetStatus(string targetUrl, string secret, Guid jobId, CancellationToken cancellationToken) =>
        GetStatus(Client, targetUrl, secret, jobId, cancellationToken);

    private static async Task<TargetStatus?> GetStatus(HttpClient client, string targetUrl, string secret, Guid jobId,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured(targetUrl, secret)) return null;
        using var request = CreateRequest(HttpMethod.Get, targetUrl, $"Kentico.ContentSynchronization/v1/sync/{jobId:D}", secret);
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return new TargetStatus { Status = "Missing" };
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<TargetStatus>(cancellationToken)
            : null;
    }

    public static bool IsConfigured(string? targetUrl, string? secret) =>
        secret is { Length: >= 32 } && Uri.TryCreate(targetUrl, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo)
        && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);

    public static async Task<string?> MergeGroup(string targetUrl, string secret, StagingGroupTransfer transfer,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured(targetUrl, secret)) return "The target connection is unavailable.";
        var route = transfer.References is { Count: > 0 } ? GroupMergeWithReferencesRoute : GroupMergeRoute;
        using var request = CreateRequest(HttpMethod.Post, targetUrl, route, secret);
        request.Content = JsonContent.Create(transfer);
        using var response = await MergeClient.SendAsync(request, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent) return null;
        return response.StatusCode switch
        {
            System.Net.HttpStatusCode.Conflict => "The target could not apply the group or its references. Check the target application log.",
            System.Net.HttpStatusCode.Locked => "The target staging group is locked by an active sync run. The group update will be retried.",
            System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden => "The target rejected the group sync credentials.",
            System.Net.HttpStatusCode.NotFound when route == GroupMergeWithReferencesRoute =>
                "The target does not support restoring mixed-language group references. Update Staging Groups on the target and retry.",
            System.Net.HttpStatusCode.NotFound => "The group merge endpoint is unavailable on the target.",
            _ => $"The target group update returned HTTP {(int)response.StatusCode}."
        };
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string targetUrl, string route, string secret)
    {
        var request = new HttpRequestMessage(method, $"{targetUrl.TrimEnd('/')}/{route}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        return request;
    }

    public sealed class TargetStatus
    {
        public string? Status { get; set; }
        public JsonElement Errors { get; set; }
        public bool Completed => Status == "Completed" && (Errors.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
            || Errors.ValueKind == JsonValueKind.Array && Errors.GetArrayLength() == 0);
        public bool Failed => Status == "Failed" || Status == "Completed" && !Completed;
    }
}
