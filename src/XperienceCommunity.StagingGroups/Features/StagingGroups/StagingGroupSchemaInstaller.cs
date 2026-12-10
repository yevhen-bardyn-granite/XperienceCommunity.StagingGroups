using System.Xml.Linq;

using CMS.DataEngine;
using CMS.FormEngine;
using CMS.Modules;

using Microsoft.Extensions.Configuration;

namespace Site.XperienceCustomization.Features.StagingGroups;

internal sealed class StagingGroupSchemaInstaller(
    IConfiguration configuration,
    IInfoProvider<ResourceInfo> resources)
{
    private const string InstallOnStartup = "XperienceCommunity:StagingGroups:InstallSchemaOnStartup";
    private static readonly string[] ClassDefinitions =
    [
        "site.staginggroup.xml",
        "site.staginggrouppage.xml",
        "site.staginggroupcontentitem.xml",
        "site.staginggroupsynchistory.xml",
        "site.staginggroupuserselection.xml"
    ];

    internal void Install()
    {
        if (!configuration.GetValue(InstallOnStartup, true)) return;

        // Serialize schema installation when multiple hosts start against the same database.
        using var scope = new CMSTransactionScope();
        var result = scope.Connection.ExecuteScalar("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = N'XperienceCommunity.StagingGroups.Schema',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 20000;
            SELECT @result;
            """, null, QueryTypeEnum.SQLQuery, false);
        if (result is not int lockStatus || lockStatus < 0)
        {
            throw new InvalidOperationException("Could not acquire the Staging Groups schema installation lock.");
        }

        var resource = InstallResource(ReadDefinition("staginggroups.xml"));
        foreach (var file in ClassDefinitions)
        {
            InstallClass(resource.ResourceID, ReadDefinition(file));
        }

        scope.Commit();
    }

    private ResourceInfo InstallResource(XElement definition)
    {
        var name = ReadValue(definition, nameof(ResourceInfo.ResourceName));
        var resource = resources.Get(name) ?? new ResourceInfo
        {
            ResourceName = name,
            ResourceGUID = Guid.Parse(ReadValue(definition, nameof(ResourceInfo.ResourceGUID)))
        };
        resource.ResourceDisplayName = ReadValue(definition, nameof(ResourceInfo.ResourceDisplayName));
        resource.ResourceIsInDevelopment = bool.Parse(ReadValue(definition, nameof(ResourceInfo.ResourceIsInDevelopment)));
        if (resource.HasChanged) resources.Set(resource);
        return resource;
    }

    private static void InstallClass(int resourceId, XElement definition)
    {
        var name = ReadValue(definition, nameof(DataClassInfo.ClassName));
        var table = ReadValue(definition, nameof(DataClassInfo.ClassTableName));
        var form = definition.Element(nameof(DataClassInfo.ClassFormDefinition))?.Element("form")
            ?? throw new InvalidOperationException($"The packaged {name} class is missing its form definition.");
        var dataClass = DataClassInfoProvider.GetDataClassInfo(name);
        if (dataClass is null)
        {
            dataClass = DataClassInfo.New(DataClassInfo.OBJECT_TYPE_SYSTEMTABLE);
            dataClass.ClassName = name;
            dataClass.ClassGUID = Guid.Parse(ReadValue(definition, nameof(DataClassInfo.ClassGUID)));
            dataClass.ClassDisplayName = ReadValue(definition, nameof(DataClassInfo.ClassDisplayName));
            dataClass.ClassTableName = table;
            dataClass.ClassResourceID = resourceId;
            dataClass.ClassType = ReadValue(definition, nameof(DataClassInfo.ClassType));
            dataClass.ClassHasUnmanagedDbSchema = bool.Parse(ReadValue(definition, nameof(DataClassInfo.ClassHasUnmanagedDbSchema)));
            dataClass.ClassFormDefinition = form.ToString(SaveOptions.DisableFormatting);
        }
        else
        {
            if (dataClass.ClassResourceID != resourceId || dataClass.ClassHasUnmanagedDbSchema
                || !string.Equals(dataClass.ClassTableName, table, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"The existing {name} class does not match the Staging Groups module or table.");
            }

            // Add missing fields while preserving existing fields and their database identities.
            var installedForm = new FormInfo(dataClass.ClassFormDefinition);
            var previous = installedForm.GetXmlDefinition();
            installedForm.CombineWithForm(new FormInfo(form.ToString(SaveOptions.DisableFormatting)), new() { OverwriteExisting = false });
            var updated = installedForm.GetXmlDefinition();
            if (updated != previous) dataClass.ClassFormDefinition = updated;
        }

        if (dataClass.HasChanged) DataClassInfoProvider.SetDataClassInfo(dataClass);
    }

    private static XElement ReadDefinition(string file)
    {
        using var xml = typeof(StagingGroupSchemaInstaller).Assembly.GetManifestResourceStream($"StagingGroups.Schema.{file}")
            ?? throw new InvalidOperationException($"The Staging Groups package is missing the schema definition {file}.");
        return XElement.Load(xml);
    }

    private static string ReadValue(XElement definition, string name) => definition.Element(name)?.Value
        ?? throw new InvalidOperationException($"A packaged Staging Groups schema definition is missing {name}.");
}
