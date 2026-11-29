using System.Globalization;

using CMS.Membership;

using Kentico.Xperience.Admin.Base.FormAnnotations;
using Kentico.Xperience.Admin.Base.Forms.Internal;

using Site.XperienceCustomization.Features.StagingGroups;
using Site.XperienceCustomization.UIPages.StagingGroups;

[assembly: UIPage(typeof(StagingGroupsListingPage), "automatic-adding", typeof(StagingGroupUserSelectionPage),
    "Automatic adding", TemplateNames.EDIT, 15)]

namespace Site.XperienceCustomization.UIPages.StagingGroups;

[UIEvaluatePermission(SystemPermissions.VIEW)]
[UIPageLocation(PageLocationEnum.Dialog)]
[UINavigation(false)]
public sealed class StagingGroupUserSelectionPage(
    IFormItemCollectionProvider formItems,
    IFormDataBinder binder,
    IStagingGroupUserSelectionService selections,
    IPageLinkGenerator links) : ModelEditPage<StagingGroupUserSelectionModel>(formItems, binder)
{
    protected override StagingGroupUserSelectionModel Model { get; } = new();

    public override async Task ConfigurePage()
    {
        PageConfiguration.Headline = "Automatically add my published content";
        PageConfiguration.SubmitConfiguration.Label = "Save";
        Model.GroupId = (await selections.GetCurrent())?.StagingGroupID.ToString(CultureInfo.InvariantCulture) ?? "0";
        await base.ConfigurePage();
    }

    protected override async Task<ICommandResponse> ProcessFormData(StagingGroupUserSelectionModel model, ICollection<IFormItem> formItems)
    {
        if (!int.TryParse(model.GroupId, NumberStyles.None, CultureInfo.InvariantCulture, out var groupId) || groupId < 0)
        {
            return await Failure(formItems, "Select a staging group or turn automatic adding off.");
        }
        try
        {
            await selections.SetCurrent(groupId == 0 ? null : groupId);
        }
        catch (StagingGroupNotFoundException exception)
        {
            return await Failure(formItems, exception.Message);
        }
        return NavigateTo(links.GetPath<StagingGroupsListingPage>())
            .AddSuccessMessage(groupId == 0 ? "Automatic adding is off for your account." : "Your published pages and Content hub items will be added to the selected staging group.");
    }

    private async Task<ICommandResponse> Failure(ICollection<IFormItem> formItems, string message) =>
        ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationFailure)
        {
            Items = await formItems.OnlyVisible().GetClientProperties()
        }).AddErrorMessage(message);
}

public sealed class StagingGroupUserSelectionModel
{
    [DropDownComponent(Label = "Add my published pages and Content hub items to", Order = 1,
        DataProviderType = typeof(StagingGroupUserSelectionOptionsProvider))]
    [RequiredValidationRule]
    public string GroupId { get; set; } = "0";
}

public sealed class StagingGroupUserSelectionOptionsProvider(IStagingGroupService groups) : IDropDownOptionsProvider
{
    public async Task<IEnumerable<DropDownOptionItem>> GetOptionItems() =>
        new[] { new DropDownOptionItem { Value = "0", Text = "Off — do not add automatically" } }
            .Concat((await groups.GetGroups()).Select(group => new DropDownOptionItem
            {
                Value = group.StagingGroupID.ToString(CultureInfo.InvariantCulture),
                Text = group.StagingGroupName
            }));
}
