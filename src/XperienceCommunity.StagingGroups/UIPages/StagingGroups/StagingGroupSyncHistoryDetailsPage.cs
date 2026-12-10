using CMS.DataEngine;

using Site.XperienceCustomization.Classes.StagingGroupSyncHistory;
using Site.XperienceCustomization.Features.StagingGroups;
using Site.XperienceCustomization.UIPages.StagingGroups;

[assembly: UIPage(typeof(StagingGroupSyncHistoryPage), PageParameterConstants.PARAMETERIZED_SLUG,
    typeof(StagingGroupSyncHistoryDetailsPage), "Group sync details", TemplateNames.LISTING, 0)]

namespace Site.XperienceCustomization.UIPages.StagingGroups;

[UIEvaluatePermission(StagingGroupsApplication.ViewSyncHistoryPermission)]
[UINavigation(false)]
public sealed class StagingGroupSyncHistoryDetailsPage(IInfoProvider<StagingGroupSyncHistoryInfo> entries) : ListingPage
{
    [PageParameter(typeof(IntPageModelBinder), typeof(StagingGroupSyncHistoryDetailsPage))]
    public int HistoryId { get; set; }

    protected override string ObjectType => StagingGroupSyncHistoryInfo.OBJECT_TYPE;

    public override async Task ConfigurePage()
    {
        var summary = await entries.GetAsync(HistoryId);
        if (summary?.SyncHistoryGroupRunGuid is not { } runId || summary.SyncHistoryItemKind != StagingGroupSyncHistory.GroupKind)
        {
            throw new InvalidOperationException("This group sync history entry is unavailable.");
        }

        PageConfiguration.Caption = summary.SyncHistoryPageTitle;
        PageConfiguration.HeaderActions.AddLink<StagingGroupSyncHistoryPage>("Back to sync history");
        PageConfiguration.ColumnConfigurations
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryPageTitle), "Item")
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryItemKind), "Type",
                formatter: (value, _) => Equals(value, StagingGroupItemKinds.ContentItem) ? "Content hub item" : "Website page")
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryPagePath), "Path")
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryLanguage), "Language");
        PageConfiguration.QueryModifiers.AddModifier((query, _) => query
            .WhereEquals(nameof(StagingGroupSyncHistoryInfo.SyncHistoryGroupRunGuid), runId)
            .WhereNotEquals(nameof(StagingGroupSyncHistoryInfo.SyncHistoryItemKind), StagingGroupSyncHistory.GroupKind));

        await base.ConfigurePage();
    }
}
