using System.Data;

using CMS;
using CMS.DataEngine;
using CMS.Helpers;

using Site.XperienceCustomization.Classes.StagingGroupSyncHistory;

[assembly: RegisterObjectType(typeof(StagingGroupSyncHistoryInfo), StagingGroupSyncHistoryInfo.OBJECT_TYPE)]

namespace Site.XperienceCustomization.Classes.StagingGroupSyncHistory;

public sealed class StagingGroupSyncHistoryInfo : AbstractInfo<StagingGroupSyncHistoryInfo, IInfoProvider<StagingGroupSyncHistoryInfo>>, IInfoWithId
{
    public const string OBJECT_TYPE = "site.staginggroupsynchistory";

    public static readonly ObjectTypeInfo TYPEINFO = new(typeof(IInfoProvider<StagingGroupSyncHistoryInfo>),
        OBJECT_TYPE, "Site.StagingGroupSyncHistory", nameof(SyncHistoryID), null, null, null, null, null, null, null);

    static StagingGroupSyncHistoryInfo() => TYPEINFO.ContinuousIntegrationSettings.Enabled = false;

    public StagingGroupSyncHistoryInfo() : base(TYPEINFO) { }

    public StagingGroupSyncHistoryInfo(DataRow row) : base(TYPEINFO, row) { }

    [DatabaseField]
    public int SyncHistoryID
    {
        get => ValidationHelper.GetInteger(GetValue(nameof(SyncHistoryID)), 0);
        set => SetValue(nameof(SyncHistoryID), value);
    }

    [DatabaseField]
    public Guid SyncHistoryJobGuid
    {
        get => ValidationHelper.GetGuid(GetValue(nameof(SyncHistoryJobGuid)), Guid.Empty);
        set => SetValue(nameof(SyncHistoryJobGuid), value);
    }

    [DatabaseField]
    public Guid? SyncHistoryGroupRunGuid
    {
        get => GetValue(nameof(SyncHistoryGroupRunGuid)) as Guid?;
        set => SetValue(nameof(SyncHistoryGroupRunGuid), value);
    }

    [DatabaseField]
    public string SyncHistoryItemKind
    {
        get => ValidationHelper.GetString(GetValue(nameof(SyncHistoryItemKind)), string.Empty);
        set => SetValue(nameof(SyncHistoryItemKind), value);
    }

    [DatabaseField]
    public Guid SyncHistoryPageGuid
    {
        get => ValidationHelper.GetGuid(GetValue(nameof(SyncHistoryPageGuid)), Guid.Empty);
        set => SetValue(nameof(SyncHistoryPageGuid), value);
    }

    [DatabaseField]
    public string SyncHistoryPageTitle
    {
        get => ValidationHelper.GetString(GetValue(nameof(SyncHistoryPageTitle)), string.Empty);
        set => SetValue(nameof(SyncHistoryPageTitle), value);
    }

    [DatabaseField]
    public string SyncHistoryPagePath
    {
        get => ValidationHelper.GetString(GetValue(nameof(SyncHistoryPagePath)), string.Empty);
        set => SetValue(nameof(SyncHistoryPagePath), value);
    }

    [DatabaseField]
    public string SyncHistoryLanguage
    {
        get => ValidationHelper.GetString(GetValue(nameof(SyncHistoryLanguage)), string.Empty);
        set => SetValue(nameof(SyncHistoryLanguage), value);
    }

    [DatabaseField]
    public string SyncHistoryActor
    {
        get => ValidationHelper.GetString(GetValue(nameof(SyncHistoryActor)), string.Empty);
        set => SetValue(nameof(SyncHistoryActor), value);
    }

    [DatabaseField]
    public string SyncHistoryMethod
    {
        get => ValidationHelper.GetString(GetValue(nameof(SyncHistoryMethod)), string.Empty);
        set => SetValue(nameof(SyncHistoryMethod), value);
    }

    [DatabaseField]
    public DateTime SyncHistorySubmittedUtc
    {
        get => ValidationHelper.GetDateTime(GetValue(nameof(SyncHistorySubmittedUtc)), DateTimeHelper.ZERO_TIME);
        set => SetValue(nameof(SyncHistorySubmittedUtc), value);
    }

    [DatabaseField]
    public DateTime? SyncHistoryScheduledUtc
    {
        get => GetValue(nameof(SyncHistoryScheduledUtc)) as DateTime?;
        set => SetValue(nameof(SyncHistoryScheduledUtc), value);
    }

    [DatabaseField]
    public DateTime? SyncHistoryRestoredUtc
    {
        get => GetValue(nameof(SyncHistoryRestoredUtc)) as DateTime?;
        set => SetValue(nameof(SyncHistoryRestoredUtc), value);
    }

    [DatabaseField]
    public string SyncHistoryStatus
    {
        get => ValidationHelper.GetString(GetValue(nameof(SyncHistoryStatus)), string.Empty);
        set => SetValue(nameof(SyncHistoryStatus), value);
    }

    [DatabaseField]
    public DateTime SyncHistoryNextCheckUtc
    {
        get => ValidationHelper.GetDateTime(GetValue(nameof(SyncHistoryNextCheckUtc)), DateTimeHelper.ZERO_TIME);
        set => SetValue(nameof(SyncHistoryNextCheckUtc), value);
    }

    [DatabaseField]
    public string SyncHistoryTargetUrl
    {
        get => ValidationHelper.GetString(GetValue(nameof(SyncHistoryTargetUrl)), string.Empty);
        set => SetValue(nameof(SyncHistoryTargetUrl), value);
    }

    protected override void DeleteObject() => Provider.Delete(this);

    protected override void SetObject() => Provider.Set(this);
}
