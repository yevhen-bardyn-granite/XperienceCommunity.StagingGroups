using System.Globalization;

using CMS.DataEngine;

using Kentico.Xperience.Admin.Base.FormAnnotations;

using Site.XperienceCustomization.Classes.StagingGroup;

namespace Site.XperienceCustomization.UIPages.StagingGroups;

/// <summary>
/// Shared native searchable picker for manual page and Content hub membership.
/// Values remain group IDs, so duplicate display names cannot select the wrong group.
/// </summary>
public sealed class StagingGroupSelectorDataProvider(IInfoProvider<StagingGroupInfo> groups) : IGeneralSelectorDataProvider
{
    private const int PageSize = 20;

    public async Task<PagedSelectListItems<string>> GetItemsAsync(
        string searchTerm, int pageIndex, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        var query = groups.Get();
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            query.WhereContains(nameof(StagingGroupInfo.StagingGroupName), searchTerm.Trim());
        }
        // Deterministic ordering keeps page boundaries stable for duplicate names.
        query.OrderBy($"{nameof(StagingGroupInfo.StagingGroupName)}, {nameof(StagingGroupInfo.StagingGroupID)}")
            .Page(pageIndex, PageSize);
        var page = await query.GetEnumerableTypedResultAsync(cancellationToken: cancellationToken);
        return new PagedSelectListItems<string>
        {
            Items = page.Select(ToItem).ToArray(),
            NextPageAvailable = query.NextPageAvailable
        };
    }

    public async Task<IEnumerable<ObjectSelectorListItem<string>>> GetSelectedItemsAsync(
        IEnumerable<string> selectedValues, CancellationToken cancellationToken)
    {
        var value = selectedValues?.FirstOrDefault();
        if (string.IsNullOrEmpty(value)) return [];
        StagingGroupInfo? group = null;
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
        {
            group = await groups.GetAsync(id, cancellationToken);
        }
        return group is null
            ? [new ObjectSelectorListItem<string> { Value = value, Text = "Group no longer available", IsValid = false }]
            : [ToItem(group)];
    }

    private static ObjectSelectorListItem<string> ToItem(StagingGroupInfo group) => new()
    {
        Value = group.StagingGroupID.ToString(CultureInfo.InvariantCulture),
        Text = group.StagingGroupName,
        IsValid = true
    };
}
