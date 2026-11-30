using System.Globalization;

using CMS.ContentSynchronization;

using Kentico.Xperience.Admin.Base.FormAnnotations;

using Microsoft.Extensions.Options;

using Site.XperienceCustomization.Features.StagingGroups;
using Site.XperienceCustomization.UIPages.StagingGroups;

[assembly: PageExtender(typeof(ContentHubStagingGroupsExtender))]

namespace Site.XperienceCustomization.UIPages.StagingGroups;

public sealed class ContentHubStagingGroupsExtender(
    IStagingGroupContentItemService items,
    IOptions<ContentSynchronizationOptions> synchronizationOptions) : PageExtender<ContentHubList>
{
    public override Task ConfigurePage()
    {
        if (StagingGroupContentSync.CanSend(synchronizationOptions.Value))
        {
            Page.PageConfiguration.MassActions.AddCommandWithConfirmation(
                label: "Add to staging group", command: nameof(AddContentItemsToStagingGroup), icon: Icons.Boxes,
                confirmation: "Add selected items to staging group", confirmationButton: "Add",
                confirmationDetail: "Add the selected Content hub items in the current language to a staging group.",
                confirmationModel: typeof(AddContentItemsToStagingGroupModel));
        }
        return base.ConfigurePage();
    }

    [PageCommand]
    public async Task<ICommandResponse<MassActionResult>> AddContentItemsToStagingGroup(
        IEnumerable<int> identifiers, AddContentItemsToStagingGroupModel model, CancellationToken cancellationToken)
    {
        var response = ResponseFrom(new MassActionResult(reload: false));
        if (!StagingGroupContentSync.CanSend(synchronizationOptions.Value))
        {
            return response.AddErrorMessage(StagingGroupContentSync.ConfigureSourceMessage);
        }
        if (!int.TryParse(model.GroupId, NumberStyles.None, CultureInfo.InvariantCulture, out var groupId) || groupId <= 0)
        {
            return response.AddErrorMessage("Select a staging group.");
        }
        try
        {
            var result = await items.AddItems(groupId, identifiers ?? [], Page.ContentLanguageIdentifier.LanguageName, cancellationToken);
            if (result.Added == 0) return response.AddInfoMessage("All selected items are already in this staging group for the current language.");
            var message = $"Added {result.Added} content item(s) to the staging group.";
            if (result.AlreadyPresent > 0) message += $" {result.AlreadyPresent} item(s) were already present.";
            return response.AddSuccessMessage(message);
        }
        catch (StagingGroupNotFoundException exception)
        {
            return response.AddErrorMessage(exception.Message);
        }
        catch (StagingGroupPageUnavailableException exception)
        {
            return response.AddErrorMessage(exception.Message);
        }
    }
}

[CommandConfirmationModel]
public sealed class AddContentItemsToStagingGroupModel
{
    [DropDownComponent(Label = "Staging group", Order = 1, Placeholder = "Select a staging group",
        DataProviderType = typeof(StagingGroupSelectorDataProvider))]
    [RequiredValidationRule]
    public string GroupId { get; set; } = string.Empty;
}
