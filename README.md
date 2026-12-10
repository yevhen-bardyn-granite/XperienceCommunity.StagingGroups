# Staging Groups for Xperience by Kentico

Staging Groups lets editors collect website pages and reusable Content Hub items, track their restoration, and update the group on the next environment after its members restore. This preview targets .NET 10 and Xperience by Kentico 31.11.0.

Licensed under the MIT License. [Source repository](https://github.com/yevhen-bardyn-granite/XperienceCommunity.StagingGroups)

## Install into an Xperience host

Install [`XperienceCommunity.StagingGroups`](https://www.nuget.org/packages/XperienceCommunity.StagingGroups) in each participating Xperience host, then follow these steps.

1. Register the package controllers in `Program.cs`. Add `.AddStagingGroups()` to your existing MVC registration. Keep your host's normal Kentico route mapping and `app.MapControllers()`.

   ```csharp
   using StagingGroups;

   builder.Services.AddControllersWithViews().AddStagingGroups();
   ```

   For the active-group reminder and the website tree menu action, add `app.UseStagingGroupsAdminEnhancements()` after `app.UseAuthentication()` and before `app.UseKentico()`. These enhancements depend on the admin shell tested with this preview.

2. Configure native [Kentico Content Sync](https://docs.kentico.com/documentation/developers-and-admins/configuration/content-sync-configuration) for the Source and Target. Supply the target HTTPS URL and matching secret through your host's configuration. The website page and Content Hub add-to-group actions become available on environments configured to send content.

3. Start each host. The package automatically installs the module and its five CMS classes during Kentico initialization. On later starts it adds any missing fields while preserving group records and memberships. Open **Content management → Staging groups** and grant the relevant roles access.

The package includes the compiled admin client. Package consumers build only their .NET project.

On the source instance, **Sync group** offers **Only items in group** and **Items with their dependencies**. Group-only sync restores the selected members together. Including dependencies can transfer content outside the group and take longer. Install this preview on both environments for groups with links between different languages.

In **Staging groups → Sync history**, each new group run has a **Details** action that shows its website pages and Content Hub items as recorded when the run was queued. Search by group name, item title, or page path, including items inside a group. Individual website page syncs also appear in the listing. Grant the **ViewSyncHistory** permission to roles that need access to the audit log.

## Advanced deployment with restricted database permissions

Use this override if your deployment pipeline applies schema changes using a separate database account. Set it in the host's configuration and apply the schema during deployment using a connection with schema permissions.

```json
{
  "XperienceCommunity": {
    "StagingGroups": {
      "InstallSchemaOnStartup": false
    }
  }
}
```

The package copies the matching Kentico CD repository to `StagingGroups.Schema` in the build and publish output. To apply it from a host project directory using the default .NET 10 Debug output path, run:

```powershell
dotnet build
dotnet run --no-build -- --kxp-db-status
dotnet run --no-build -- --kxp-cd-restore --repository-path ./bin/Debug/net10.0/StagingGroups.Schema
```

From a published deployment, run `dotnet YourHost.dll --kxp-cd-restore --repository-path ./StagingGroups.Schema` from the publish directory. Apply the version-matched schema to each participating database before starting the host with the package.
