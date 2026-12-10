using System.Globalization;

using CMS.DataEngine;

using Kentico.Xperience.Admin.Base.Filters;
using Kentico.Xperience.Admin.Base.FormAnnotations;

using Site.XperienceCustomization.Classes.StagingGroupSyncHistory;
using Site.XperienceCustomization.Features.StagingGroups;
using Site.XperienceCustomization.UIPages.StagingGroups;

[assembly: UIPage(typeof(StagingGroupsApplication), "sync-history", typeof(StagingGroupSyncHistoryPage),
    "Sync history", TemplateNames.LISTING, 1)]

namespace Site.XperienceCustomization.UIPages.StagingGroups;

[UIEvaluatePermission(StagingGroupsApplication.ViewSyncHistoryPermission)]
public sealed class StagingGroupSyncHistoryPage : ListingPage
{
    protected override string ObjectType => StagingGroupSyncHistoryInfo.OBJECT_TYPE;

    public override Task ConfigurePage()
    {
        PageConfiguration.ColumnConfigurations
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryPageTitle), "Item or group")
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryItemKind), "Type",
                formatter: (value, _) => Equals(value, StagingGroupSyncHistory.GroupKind) ? "Staging group" : "Website page")
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryPagePath), "Path")
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryLanguage), "Language")
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryActor), "Started by")
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryMethod), "Sync method")
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistorySubmittedUtc), "Submitted (UTC)",
                formatter: (value, _) => FormatUtcTimestamp(value))
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryRestoredUtc), "Restore confirmed (UTC)",
                formatter: (value, _) => FormatUtcTimestamp(value))
            .AddColumn(nameof(StagingGroupSyncHistoryInfo.SyncHistoryStatus), "Status");
        PageConfiguration.TableActions.AddLink<StagingGroupSyncHistoryDetailsPage>("Details", icon: Icons.ListBullets, title: "Details",
            actionStateEvaluator: (action, row) => action.Visible =
                Equals(row[nameof(StagingGroupSyncHistoryInfo.SyncHistoryItemKind)], StagingGroupSyncHistory.GroupKind),
            parameters: new PageParameterValues
            {
                { typeof(StagingGroupSyncHistoryDetailsPage), ActionConfiguration.ROW_IDENTIFIER_PLACEHOLDER }
            });
        PageConfiguration.FilterConfiguration.FormModel = new SyncHistoryFilter();
        PageConfiguration.QueryModifiers.AddModifier((query, _) =>
        {
            query.Where(where => where.WhereNull(nameof(StagingGroupSyncHistoryInfo.SyncHistoryGroupRunGuid)).Or()
                .WhereEquals(nameof(StagingGroupSyncHistoryInfo.SyncHistoryItemKind), StagingGroupSyncHistory.GroupKind));
            if (string.IsNullOrWhiteSpace(query.OrderByColumns))
            {
                query.OrderByDescending(nameof(StagingGroupSyncHistoryInfo.SyncHistorySubmittedUtc),
                    nameof(StagingGroupSyncHistoryInfo.SyncHistoryID));
            }
            return query;
        });
        return base.ConfigurePage();
    }

    private static string FormatUtcTimestamp(object? value) => value is DateTime date
        ? date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
        : string.Empty;

    public sealed class SyncHistoryFilter
    {
        [TextInputComponent(Label = "Group name, item title, or page path", Order = 0)]
        [FilterCondition(BuilderType = typeof(PageCondition), ColumnName = nameof(StagingGroupSyncHistoryInfo.SyncHistoryPageTitle))]
        public string? Page { get; set; }

        [TextInputComponent(Label = "Started by", Order = 1)]
        [FilterCondition(BuilderType = typeof(ActorCondition), ColumnName = nameof(StagingGroupSyncHistoryInfo.SyncHistoryActor))]
        public string? Actor { get; set; }

        [DateInputComponent(Label = "Restore confirmed from (UTC)", Order = 2)]
        [FilterCondition(BuilderType = typeof(FromCondition), ColumnName = nameof(StagingGroupSyncHistoryInfo.SyncHistoryRestoredUtc))]
        public DateTime? From { get; set; }

        [DateInputComponent(Label = "Restore confirmed through (UTC)", Order = 3)]
        [FilterCondition(BuilderType = typeof(ThroughCondition), ColumnName = nameof(StagingGroupSyncHistoryInfo.SyncHistoryRestoredUtc))]
        public DateTime? Through { get; set; }

        [DropDownComponent(Label = "Sync method", Placeholder = "Any",
            Options = StagingGroupSyncHistory.GroupMethod + ";" + StagingGroupSyncHistory.GroupMethod + "\n"
                + StagingGroupSyncHistory.KenticoMethod + ";" + StagingGroupSyncHistory.KenticoMethod, Order = 4)]
        [FilterCondition(ColumnName = nameof(StagingGroupSyncHistoryInfo.SyncHistoryMethod))]
        public string? Method { get; set; }
    }

    public sealed class PageCondition : IWhereConditionBuilder
    {
        public Task<IWhereCondition> Build(string columnName, object value)
        {
            var condition = new WhereCondition();
            if (value is string text && !string.IsNullOrWhiteSpace(text))
            {
                var term = text.Trim();
                const string runColumn = nameof(StagingGroupSyncHistoryInfo.SyncHistoryGroupRunGuid);
                var matchingGroups = new ObjectQuery<StagingGroupSyncHistoryInfo>().Columns(runColumn)
                    .WhereNotNull(runColumn)
                    .Where(where => where.WhereContains(columnName, term).Or()
                        .WhereContains(nameof(StagingGroupSyncHistoryInfo.SyncHistoryPagePath), term));
                condition.Where(where => where.WhereContains(columnName, term).Or()
                    .WhereContains(nameof(StagingGroupSyncHistoryInfo.SyncHistoryPagePath), term).Or()
                    .WhereIn(runColumn, matchingGroups));
            }
            return Task.FromResult<IWhereCondition>(condition);
        }
    }

    public sealed class ActorCondition : IWhereConditionBuilder
    {
        public Task<IWhereCondition> Build(string columnName, object value)
        {
            var condition = new WhereCondition();
            if (value is string text && !string.IsNullOrWhiteSpace(text))
            {
                condition.WhereContains(columnName, text.Trim());
            }
            return Task.FromResult<IWhereCondition>(condition);
        }
    }

    public sealed class FromCondition : IWhereConditionBuilder
    {
        public Task<IWhereCondition> Build(string columnName, object value) =>
            Task.FromResult<IWhereCondition>(value is DateTime date
                ? new WhereCondition().WhereGreaterOrEquals(columnName, date.Date)
                : new WhereCondition());
    }

    public sealed class ThroughCondition : IWhereConditionBuilder
    {
        public Task<IWhereCondition> Build(string columnName, object value) =>
            Task.FromResult<IWhereCondition>(value is DateTime date && date.Date < DateTime.MaxValue.Date
                ? new WhereCondition().WhereLessThan(columnName, date.Date.AddDays(1))
                : new WhereCondition());
    }
}
