using CMS.Membership;

using Kentico.Xperience.Admin.Base.FormAnnotations;
using Kentico.Xperience.Admin.Base.Forms.Internal;

using Site.XperienceCustomization.Features.StagingGroups;
using Site.XperienceCustomization.UIPages.StagingGroups;

[assembly: UIPage(typeof(StagingGroupsListingPage), "create", typeof(StagingGroupCreatePage),
    "New staging group", TemplateNames.EDIT, 10)]

namespace Site.XperienceCustomization.UIPages.StagingGroups;

[UIEvaluatePermission(SystemPermissions.CREATE)]
[UIPageLocation(PageLocationEnum.Dialog)]
[UINavigation(false)]
public sealed class StagingGroupCreatePage(
    IFormItemCollectionProvider formItems,
    IFormDataBinder binder,
    IStagingGroupService groups,
    IPageLinkGenerator links) : ModelEditPage<StagingGroupCreateModel>(formItems, binder)
{
    protected override StagingGroupCreateModel Model { get; } = new();

    public override Task ConfigurePage()
    {
        PageConfiguration.Headline = "New staging group";
        PageConfiguration.SubmitConfiguration.Label = "Create";
        return base.ConfigurePage();
    }

    protected override async Task<ICommandResponse> ProcessFormData(StagingGroupCreateModel model, ICollection<IFormItem> formItems)
    {
        if (string.IsNullOrWhiteSpace(model.Name) || model.Name.Trim().Length > 200)
        {
            return await Failure(formItems, "Enter a group name of up to 200 characters.");
        }

        try
        {
            await groups.CreateGroup(model.Name);
            return NavigateTo(links.GetPath<StagingGroupsListingPage>());
        }
        catch (StagingGroupPageUnavailableException exception)
        {
            return await Failure(formItems, exception.Message);
        }
    }

    private async Task<ICommandResponse> Failure(ICollection<IFormItem> formItems, string message) =>
        ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationFailure)
        {
            Items = await formItems.OnlyVisible().GetClientProperties()
        }).AddErrorMessage(message);
}

public sealed class StagingGroupCreateModel
{
    [TextInputComponent(Label = "Group name", Order = 1)]
    [RequiredValidationRule]
    public string Name { get; set; } = string.Empty;
}
