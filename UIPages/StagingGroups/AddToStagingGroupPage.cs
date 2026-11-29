using System.Globalization;

using CMS.ContentSynchronization;
using CMS.Membership;
using CMS.Websites;

using Kentico.Xperience.Admin.Base.FormAnnotations;
using Kentico.Xperience.Admin.Base.Forms.Internal;
using Kentico.Xperience.Admin.Websites;
using Kentico.Xperience.Admin.Websites.UIPages;

using Microsoft.Extensions.Options;

using Site.XperienceCustomization.Features.StagingGroups;
using Site.XperienceCustomization.UIPages.StagingGroups;

[assembly: UIPage(typeof(WebPageLayout), "add-to-staging-group", typeof(AddToStagingGroupPage),
    "Add to staging group", TemplateNames.EDIT, 1000)]

namespace Site.XperienceCustomization.UIPages.StagingGroups;

[UIEvaluatePermission(SystemPermissions.VIEW)]
[UIPageLocation(PageLocationEnum.Dialog)]
[UIBreadcrumbs(false)]
[UINavigation(false)]
public sealed class AddToStagingGroupPage(
    IFormItemCollectionProvider formItems,
    IFormDataBinder binder,
    IStagingGroupService groups,
    IOptions<ContentSynchronizationOptions> synchronizationOptions,
    IPageLinkGenerator links) : ModelEditPage<AddToStagingGroupModel>(formItems, binder)
{
    [PageParameter(typeof(WebPageUrlIdentifierPageModelBinder), typeof(WebPageLayout))]
    public WebPageUrlIdentifier WebPageIdentifier { get; set; } = null!;

    [PageParameter(typeof(StringPageModelBinder), typeof(WebPagesApplication))]
    public string ApplicationSlug { get; set; } = string.Empty;

    private WebPagesApplicationUrlIdentifier ApplicationIdentifier => new(ApplicationSlug);

    protected override AddToStagingGroupModel Model { get; } = new();

    public override async Task ConfigurePage()
    {
        PageConfiguration.Headline = "Add to staging group";
        PageConfiguration.SubmitConfiguration.Label = "Add";
        if (!StagingGroupContentSync.CanSend(synchronizationOptions.Value))
        {
            PageConfiguration.EditMode = FormEditMode.Disabled;
            PageConfiguration.ErrorMessage = StagingGroupContentSync.ConfigureSourceMessage;
            await base.ConfigurePage();
            return;
        }
        try
        {
            var page = await GetPage();
            PageConfiguration.Headline = $"Add \"{page.DisplayName}\" to staging group";
        }
        catch (Exception exception) when (exception is WebPageNotFoundException or InvalidOperationException)
        {
            PageConfiguration.EditMode = FormEditMode.Disabled;
            PageConfiguration.ErrorMessage = "Select an existing page and language variant. Folders cannot be added to staging groups.";
            await base.ConfigurePage();
            return;
        }
        if (!await groups.HasGroups())
        {
            PageConfiguration.EditMode = FormEditMode.Disabled;
            PageConfiguration.ErrorMessage = "No staging groups exist yet. Create one in the Staging groups application, then reopen this dialog.";
        }
        await base.ConfigurePage();
    }

    protected override async Task<ICommandResponse> ProcessFormData(AddToStagingGroupModel model, ICollection<IFormItem> formItems)
    {
        if (!StagingGroupContentSync.CanSend(synchronizationOptions.Value))
        {
            return await Failure(formItems, StagingGroupContentSync.ConfigureSourceMessage);
        }
        if (!int.TryParse(model.GroupId, NumberStyles.None, CultureInfo.InvariantCulture, out var groupId) || groupId <= 0)
        {
            return await Failure(formItems, "Select a staging group.");
        }

        bool added;
        try
        {
            // Resolve the page from the bound route again; never accept a client-supplied GUID or channel.
            added = await groups.AddPage(groupId, await GetPage());
        }
        catch (StagingGroupNotFoundException exception)
        {
            return await Failure(formItems, exception.Message);
        }
        catch (StagingGroupLockedException exception)
        {
            return await Failure(formItems, exception.Message);
        }

        if (!added)
        {
            return await Failure(formItems, "This page is already in this group.");
        }

        return NavigateTo(links.GetPath<WebPageLayout>(new PageParameterValues
        {
            { typeof(WebPagesApplication), ApplicationIdentifier.Slug },
            { typeof(WebPageLayout), WebPageIdentifier.ToString() }
        }));
    }

    private Task<StagingPage> GetPage() => groups.GetPage(ApplicationIdentifier.WebsiteChannelID,
        WebPageIdentifier.WebPageItemID, WebPageIdentifier.LanguageName);

    private async Task<ICommandResponse> Failure(ICollection<IFormItem> formItems, string message) =>
        ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationFailure)
        {
            Items = await formItems.OnlyVisible().GetClientProperties()
        }).AddErrorMessage(message);
}

public sealed class AddToStagingGroupModel
{
    [SingleGeneralSelectorComponent(typeof(StagingGroupSelectorDataProvider), Label = "Staging group", Order = 1,
        Placeholder = "Search staging groups")]
    [RequiredValidationRule]
    public string GroupId { get; set; } = string.Empty;
}
