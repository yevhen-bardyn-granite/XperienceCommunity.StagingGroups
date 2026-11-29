using System;
using System.Data;

using CMS;
using CMS.DataEngine;
using CMS.Helpers;
using Site.XperienceCustomization.Classes.StagingGroupContentItem;

[assembly: RegisterObjectType(typeof(StagingGroupContentItemInfo), StagingGroupContentItemInfo.OBJECT_TYPE)]

namespace Site.XperienceCustomization.Classes.StagingGroupContentItem
{
    /// <summary>
    /// Data container class for <see cref="StagingGroupContentItemInfo"/>.
    /// </summary>
    // GUID and language reference the content item, not this membership's identity.
    // Keep only IInfoWithId when regenerating (see the companion partial).
    public partial class StagingGroupContentItemInfo : AbstractInfo<StagingGroupContentItemInfo, IInfoProvider<StagingGroupContentItemInfo>>, IInfoWithId
    {
        /// <summary>
        /// Object type.
        /// </summary>
        public const string OBJECT_TYPE = "site.staginggroupcontentitem";


        /// <summary>
        /// Type information.
        /// </summary>
        public static readonly ObjectTypeInfo TYPEINFO = new ObjectTypeInfo(typeof(IInfoProvider<StagingGroupContentItemInfo>), OBJECT_TYPE, "Site.StagingGroupContentItem", "StagingGroupContentItemID", null, "StagingGroupContentItemItemGUID", "StagingGroupContentItemLanguageName", null, null, null, null)
        {
            TouchCacheDependencies = true,
        };


        /// <summary>
        /// Staging group content item ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupContentItemID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupContentItemID)), 0);
            set => SetValue(nameof(StagingGroupContentItemID), value);
        }


        /// <summary>
        /// Staging group content item group ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupContentItemGroupID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupContentItemGroupID)), 0);
            set => SetValue(nameof(StagingGroupContentItemGroupID), value);
        }


        /// <summary>
        /// Staging group content item item GUID.
        /// </summary>
        [DatabaseField]
        public virtual Guid StagingGroupContentItemItemGUID
        {
            get => ValidationHelper.GetGuid(GetValue(nameof(StagingGroupContentItemItemGUID)), Guid.Empty);
            set => SetValue(nameof(StagingGroupContentItemItemGUID), value);
        }


        /// <summary>
        /// Staging group content item language name.
        /// </summary>
        [DatabaseField]
        public virtual string StagingGroupContentItemLanguageName
        {
            get => ValidationHelper.GetString(GetValue(nameof(StagingGroupContentItemLanguageName)), String.Empty);
            set => SetValue(nameof(StagingGroupContentItemLanguageName), value);
        }


        /// <summary>
        /// Staging group content item added when.
        /// </summary>
        [DatabaseField]
        public virtual DateTime StagingGroupContentItemAddedWhen
        {
            get => ValidationHelper.GetDateTime(GetValue(nameof(StagingGroupContentItemAddedWhen)), DateTimeHelper.ZERO_TIME);
            set => SetValue(nameof(StagingGroupContentItemAddedWhen), value);
        }


        /// <summary>
        /// Deletes the object using appropriate provider.
        /// </summary>
        protected override void DeleteObject()
        {
            Provider.Delete(this);
        }


        /// <summary>
        /// Updates the object using appropriate provider.
        /// </summary>
        protected override void SetObject()
        {
            Provider.Set(this);
        }


        /// <summary>
        /// Creates an empty instance of the <see cref="StagingGroupContentItemInfo"/> class.
        /// </summary>
        public StagingGroupContentItemInfo()
            : base(TYPEINFO)
        {
        }


        /// <summary>
        /// Creates a new instances of the <see cref="StagingGroupContentItemInfo"/> class from the given <see cref="DataRow"/>.
        /// </summary>
        /// <param name="dr">DataRow with the object data.</param>
        public StagingGroupContentItemInfo(DataRow dr)
            : base(TYPEINFO, dr)
        {
        }
    }
}
