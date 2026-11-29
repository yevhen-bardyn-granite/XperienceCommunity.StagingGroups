# Staging Groups for Xperience by Kentico

Staging Groups lets editors collect website pages and reusable Content Hub items, track their sequential restoration, and update the group on the next environment after its members restore. This preview targets .NET 10 and Xperience by Kentico 31.10.2.

## Install into an Xperience host

1. Add the feed containing the preview package to your NuGet sources. For a package built locally, use the absolute path to this project's `artifacts/nuget` directory as the feed. Keep your existing NuGet sources enabled so restore can resolve the Kentico dependencies. Run this command in each participating Xperience host project directory.

   ```powershell
   dotnet package add XperienceCommunity.StagingGroups --version 0.1.0-preview.8
   ```

2. Register the package controllers in `Program.cs`. Add `.AddStagingGroups()` to your existing MVC registration. Keep your host's normal Kentico route mapping and `app.MapControllers()`.

   ```csharp
   using StagingGroups;

   builder.Services.AddControllersWithViews().AddStagingGroups();
   ```

   For the active-group reminder and the website tree menu action, add `app.UseStagingGroupsAdminEnhancements()` after `app.UseAuthentication()` and before `app.UseKentico()`. These enhancements depend on the admin shell tested with this preview.

3. Configure native [Kentico Content Sync](https://docs.kentico.com/documentation/developers-and-admins/configuration/content-sync-configuration) for the Source and Target. Supply the target HTTPS URL and matching secret through your host's configuration.

4. Start each host. The package automatically installs the module and its four CMS classes during Kentico initialization. On later starts it adds any missing fields while preserving group records and memberships. Open **Content management → Staging groups** and grant the relevant roles access.

The package includes the compiled admin client. Package consumers build only their .NET project.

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

## Build the preview package

Install the .NET 10 SDK, Node.js 24, and PowerShell 7. Run the pack script from the directory containing `XperienceCommunity.StagingGroups.csproj`. The library, admin client, and Kentico schema are all included in this project and can be built independently of an Xperience host.

```powershell
pwsh -File ./Pack-StagingGroups.ps1
```

The script installs the locked admin client dependencies, builds the admin client, and writes the `.nupkg` to `artifacts/nuget/`. Use `-OutputDirectory` to select a different destination.
