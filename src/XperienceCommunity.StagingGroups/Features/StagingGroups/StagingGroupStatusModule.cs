using CMS;
using CMS.Base;
using CMS.Core;
using CMS.DataEngine;

using Microsoft.Extensions.DependencyInjection;

using Site.XperienceCustomization.Features.StagingGroups;

[assembly: RegisterModule(typeof(StagingGroupStatusModule))]

namespace Site.XperienceCustomization.Features.StagingGroups;

public sealed class StagingGroupStatusModule() : Module(nameof(StagingGroupStatusModule))
{
    protected override void OnPreInit(ModulePreInitParameters parameters)
    {
        base.OnPreInit(parameters);
        parameters.Services.AddScoped<IStagingGroupService, StagingGroupService>();
        parameters.Services.AddScoped<IStagingGroupContentItemService, StagingGroupContentItemService>();
        parameters.Services.AddScoped<IStagingGroupUserSelectionService, StagingGroupUserSelectionService>();
        parameters.Services.AddScoped<IStagingPageSynchronization, StagingPageSynchronization>();
        parameters.Services.AddScoped<IStagingGroupStatusService, StagingGroupStatusService>();
        parameters.Services.AddSingleton<StagingGroupSchemaInstaller>();
        parameters.Services.AddSingleton<StagingGroupSyncHistory>();
        parameters.Services.AddSingleton<StagingGroupStatusWorker>();
        parameters.Services.AddHostedService(services => services.GetRequiredService<StagingGroupStatusWorker>());
        parameters.Services.AddHostedService<StagingGroupSyncHistoryWorker>();
    }

    protected override void OnInit(ModuleInitParameters parameters)
    {
        base.OnInit(parameters);
        var services = parameters.Services;
        ApplicationEvents.Initialized.Execute += (_, _) =>
        {
            services.GetRequiredService<StagingGroupSchemaInstaller>().Install();
            services.GetRequiredService<StagingGroupStatusWorker>().MarkSchemaReady();
        };
    }
}
