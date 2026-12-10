using System.Globalization;

using Kentico.Xperience.Admin.Base.FormAnnotations;
using Kentico.Xperience.Admin.Base.Forms.Internal;

using CMS.Membership;
using CMS.ContentSynchronization;
using CMS.DataEngine;

using Microsoft.Extensions.Options;

using Site.XperienceCustomization.Classes.StagingGroup;
using Site.XperienceCustomization.Features.StagingGroups;
using StagingGroups.Modules;
using Site.XperienceCustomization.UIPages.StagingGroups;

[assembly: UIPage(typeof(StagingGroupsApplication), "list", typeof(StagingGroupsListingPage),
    "Staging groups", TemplateNames.LISTING, 0)]

namespace Site.XperienceCustomization.UIPages.StagingGroups;

public sealed class StagingGroupsListingPage(
    IStagingGroupService staging,
    IStagingGroupUserSelectionService selections,
    IStagingGroupStatusService status,
    IOptions<ContentSynchronizationOptions> synchronizationOptions,
    IUIPermissionEvaluator permissions,
    IFormItemCollectionProvider formItems) : ListingPage
{
    protected override string ObjectType => StagingGroupInfo.OBJECT_TYPE;

    public override async Task ConfigurePage()
    {
        var canSend = StagingGroupContentSync.CanSend(synchronizationOptions.Value);
        if (!canSend)
        {
            PageConfiguration.Callouts ??= [];
            PageConfiguration.Callouts.Add(new CalloutConfiguration
            {
                Headline = "Configure Content Sync first",
                Content = StagingGroupContentSync.ConfigureSourceMessage,
                Type = CalloutType.FriendlyWarning,
                Placement = CalloutPlacement.OnDesk
            });
        }

        var activeGroup = await selections.GetCurrent();
        var activeGroupId = activeGroup?.StagingGroupID;
        PageConfiguration.ColumnConfigurations
            .AddComponentColumn(nameof(StagingGroupInfo.StagingGroupName), XperienceCommunityStagingGroupsAdminRegistrationModule.ClientModuleName + "/StagingGroupName", "Group",
                searchable: true,
                modelRetriever: (value, row) => new StagingGroupNameCellProperties
                {
                    Name = Convert.ToString(value) ?? string.Empty,
                    SelectedForCurrentUser = Convert.ToInt32(row[nameof(StagingGroupInfo.StagingGroupID)]) == activeGroupId
                })
            .AddColumn(nameof(StagingGroupInfo.StagingGroupStatus), "Status")
            .AddColumn(nameof(StagingGroupInfo.StagingGroupCreatedWhen), "Created");
        PageConfiguration.QueryModifiers.AddModifier((query, _) =>
        {
            // Native sorting/search is already applied. Prefix it before SQL
            // pagination so the active group is first whenever it matches.
            var ordering = string.IsNullOrWhiteSpace(query.OrderByColumns)
                ? $"[{nameof(StagingGroupInfo.StagingGroupName)}] ASC" : query.OrderByColumns;
            if (!ordering.Contains(nameof(StagingGroupInfo.StagingGroupID), StringComparison.OrdinalIgnoreCase))
            {
                ordering += $", [{nameof(StagingGroupInfo.StagingGroupID)}] ASC";
            }
            if (activeGroupId.HasValue)
            {
                var id = activeGroupId.Value.ToString(CultureInfo.InvariantCulture);
                ordering = $"CASE WHEN [{nameof(StagingGroupInfo.StagingGroupID)}] = {id} THEN 0 ELSE 1 END, {ordering}";
            }
            query.OrderByColumns = ordering;
            return query;
        });
        PageConfiguration.HeaderActions.AddLink<StagingGroupCreatePage>("New staging group");
        PageConfiguration.AddEditRowAction<StagingGroupPagesPage>();
        PageConfiguration.MaxVisibleRowActions = 3;
        PageConfiguration.TableActions.AddCommand("Activate auto-adding", nameof(SelectGroup), icon: Icons.Check,
            title: "Automatically add my published content to this group",
            actionStateEvaluator: (action, row) =>
            {
                var selected = Convert.ToInt32(row[nameof(StagingGroupInfo.StagingGroupID)]) == activeGroupId;
                action.Name = selected ? nameof(UnselectGroup) : nameof(SelectGroup);
                // Kentico dispatches command actions through Parameter; Name
                // identifies the action but does not change the invoked command.
                action.Parameter = action.Name;
                action.Label = selected ? "Deactivate auto-adding" : "Activate auto-adding";
                action.Title = selected ? "Deactivate auto-adding to this group for my account"
                    : "Activate auto-adding — automatically add my published content to this group";
                action.Icon = selected ? Icons.Times : Icons.Check;
            });
        if (canSend && (await permissions.Evaluate(StagingGroupsApplication.SynchronizePermission)).Succeeded)
        {
            PageConfiguration.TableActions.AddCommandWithConfirmation(
                label: "Sync group", command: nameof(SyncGroup), icon: Icons.ArrowLeaveSquare,
                confirmation: "Sync staging group",
                confirmationDetail: "The chosen restoration time applies to the start of restoration in the next environment. After all items have restored, the group and its membership will be updated on the target.",
                confirmationButton: "Sync group", title: "Sync group",
                confirmationModel: typeof(StagingGroupSyncModel));
            var confirmation = PageConfiguration.TableActions.Last().ConfirmationConfiguration;
            confirmation.ChangeCommandName = nameof(ChangeSyncGroupForm);
            confirmation.FormContext = new ModelEditFormContext<StagingGroupSyncModel>
            {
                EditedModel = new StagingGroupSyncModel()
            };
        }
        PageConfiguration.TableActions.AddDeleteAction(nameof(Delete));
        await base.ConfigurePage();
    }

    [PageCommand(Permission = SystemPermissions.VIEW)]
    public async Task<ICommandResponse<RowActionResult>> SelectGroup(int id, CancellationToken cancellationToken)
    {
        try
        {
            await selections.SetCurrent(id, cancellationToken);
            return ResponseFrom(new RowActionResult(reload: true, refetchAll: true))
                .AddSuccessMessage("Auto-adding activated for your account. Your published content will be added to this group automatically.");
        }
        catch (StagingGroupNotFoundException exception)
        {
            return ResponseFrom(new RowActionResult(reload: true, refetchAll: true)).AddErrorMessage(exception.Message);
        }
    }

    [PageCommand(Permission = SystemPermissions.VIEW)]
    public async Task<ICommandResponse<RowActionResult>> UnselectGroup(int id, CancellationToken cancellationToken)
    {
        var cleared = await selections.UnselectCurrent(id, cancellationToken);
        return ResponseFrom(new RowActionResult(reload: true, refetchAll: true))
            .AddSuccessMessage(cleared ? "Auto-adding deactivated for your account. Items already in the group have been kept." : "This group is no longer selected for your account.");
    }

    [PageCommand(Permission = StagingGroupsApplication.SynchronizePermission)]
    public async Task<ICommandResponse<FormChangeResult>> ChangeSyncGroupForm(
        FormChangeCommandArguments args, CancellationToken cancellationToken)
    {
        // Confirmation forms need an explicit change command to reevaluate
        // server-side visibility rules when form values change.
        var model = new StagingGroupSyncModel();
        var context = new ModelEditFormContext<StagingGroupSyncModel> { EditedModel = model };
        // This public provider binds the posted values and evaluates visibility;
        // submission validation stays with the confirmation command pipeline.
        var items = await formItems.GetFormItems(model, args.Data, cancellationToken);
        foreach (var component in items.OfType<IFormComponent>()) await component.BindContext(context);
        return ResponseFrom(new FormChangeResult
        {
            Items = await items.OnlyVisible().GetClientProperties()
        });
    }

    [PageCommand(Permission = StagingGroupsApplication.SynchronizePermission)]
    public async Task<ICommandResponse<RowActionResult>> SyncGroup(int id, StagingGroupSyncModel model, CancellationToken cancellationToken)
    {
        var response = ResponseFrom(new RowActionResult(reload: false));
        if (model is null || !bool.TryParse(model.RestoreNow, out var restoreNow))
        {
            return response.AddErrorMessage("Choose when to restore the group on the target.");
        }
        if (!bool.TryParse(model.IncludeDependencies, out var includeDependencies))
        {
            return response.AddErrorMessage("Choose which content to sync.");
        }
        // Follow Kentico's native sync command: its date input binds the selected
        // instant and the engine receives the corresponding server-local value.
        DateTime? scheduledRestore = restoreNow ? null : model.ScheduledTime?.ToLocalTime();
        if (!restoreNow && (!scheduledRestore.HasValue || scheduledRestore.Value.ToUniversalTime() <= DateTime.UtcNow))
        {
            return response.AddErrorMessage("Select a restoration date and time in the future.");
        }
        if (!StagingGroupContentSync.CanSend(synchronizationOptions.Value))
        {
            return response.AddErrorMessage(StagingGroupContentSync.ConfigureSourceMessage);
        }

        try
        {
            var count = await status.Queue(id, scheduledRestore, includeDependencies, cancellationToken);
            if (count == 0) return response.AddInfoMessage("This staging group has no items to synchronize.");

            return ResponseFrom(new RowActionResult(reload: true, refetchAll: true))
                .AddSuccessMessage($"Group sync queued for {count} entries. Open the group to follow restoration progress.");
        }
        catch (StagingGroupPageUnavailableException exception)
        {
            return response.AddErrorMessage(exception.Message);
        }
        catch (ForbiddenAccessException)
        {
            return response.AddErrorMessage("You need permission to view and synchronize every item in the group.");
        }
    }

    [PageCommand(Permission = SystemPermissions.DELETE)]
    public override async Task<ICommandResponse<RowActionResult>> Delete(int id)
    {
        try
        {
            var deleted = await staging.DeleteGroup(id);
            return ResponseFrom(new RowActionResult(reload: true))
                .AddSuccessMessage(deleted ? "Staging group deleted. Website pages and Content hub items were preserved."
                    : "The staging group was already deleted.");
        }
        catch (StagingGroupPageUnavailableException exception)
        {
            return ResponseFrom(new RowActionResult(reload: false)).AddErrorMessage(exception.Message);
        }
    }
}

public sealed class StagingGroupNameCellProperties
{
    public string Name { get; set; } = string.Empty;
    public bool SelectedForCurrentUser { get; set; }
}
