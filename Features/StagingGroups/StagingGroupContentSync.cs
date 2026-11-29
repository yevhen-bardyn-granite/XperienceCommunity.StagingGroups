using CMS.ContentSynchronization;

namespace Site.XperienceCustomization.Features.StagingGroups;

internal static class StagingGroupContentSync
{
    public const string ConfigureSourceMessage =
        "Enable this environment as a Content Sync source and set the shared secret and the next environment's HTTPS URL.";

    public static bool CanSend(ContentSynchronizationOptions options) =>
        options.Source is { Enabled: true } source &&
        !string.IsNullOrWhiteSpace(source.Secret) &&
        StagingSynchronizationStatusClient.IsConfigured(source.TargetUrl, source.Secret);
}
