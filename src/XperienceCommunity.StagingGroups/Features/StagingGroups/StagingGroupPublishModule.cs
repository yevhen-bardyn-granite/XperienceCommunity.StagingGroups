using CMS;
using CMS.Base;
using CMS.ContentEngine;
using CMS.Core;
using CMS.DataEngine;
using CMS.Websites;

using Site.XperienceCustomization.Features.StagingGroups;

[assembly: RegisterModule(typeof(StagingGroupPublishModule))]

namespace Site.XperienceCustomization.Features.StagingGroups;

public sealed class StagingGroupPublishModule() : Module(nameof(StagingGroupPublishModule))
{
    protected override void OnPreInit(ModulePreInitParameters parameters)
    {
        base.OnPreInit(parameters);
        parameters.Services.AddEventHandler<AfterPublishWebPageEvent, StagingGroupPublishHandler>();
        parameters.Services.AddEventHandler<AfterPublishContentItemEvent, StagingGroupPublishHandler>();
    }
}
