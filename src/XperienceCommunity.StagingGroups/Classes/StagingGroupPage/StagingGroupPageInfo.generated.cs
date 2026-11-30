using System;
using System.Data;
using System.Collections.Generic;
using System.Linq;

using CMS;
using CMS.DataEngine;
using CMS.Helpers;
using Site.XperienceCustomization.Classes.StagingGroupPage;

[assembly: RegisterObjectType(typeof(StagingGroupPageInfo), StagingGroupPageInfo.OBJECT_TYPE)]

namespace Site.XperienceCustomization.Classes.StagingGroupPage
{
    /// <summary>
    /// Data container class for <see cref="StagingGroupPageInfo"/>.
    /// </summary>
    // The page GUID and language are references, not this object's identity.
    // Keep only IInfoWithId when regenerating (see the companion partial).
    public partial class StagingGroupPageInfo : AbstractInfo<StagingGroupPageInfo, IInfoProvider<StagingGroupPageInfo>>, IInfoWithId
    {
        /// <summary>
        /// Object type.
        /// </summary>
        public const string OBJECT_TYPE = "site.staginggrouppage";


        /// <summary>
        /// Type information.
        /// </summary>
        public static readonly ObjectTypeInfo TYPEINFO = new ObjectTypeInfo(typeof(IInfoProvider<StagingGroupPageInfo>), OBJECT_TYPE, "Site.StagingGroupPage", "StagingGroupPageID", null, "StagingGroupPageWebPageGUID", "StagingGroupPageLanguageName", null, null, null, null)
        {
            TouchCacheDependencies = true,
            DependsOn = new List<ObjectDependency>()
            {
                new ObjectDependency("StagingGroupPageWebsiteChannelID", "cms.websitechannel", ObjectDependencyEnum.Required),
            },
        };


        /// <summary>
        /// Staging group page ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupPageID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupPageID)), 0);
            set => SetValue(nameof(StagingGroupPageID), value);
        }


        /// <summary>
        /// Staging group page group ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupPageGroupID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupPageGroupID)), 0);
            set => SetValue(nameof(StagingGroupPageGroupID), value);
        }


        /// <summary>
        /// Staging group page web page GUID.
        /// </summary>
        [DatabaseField]
        public virtual Guid StagingGroupPageWebPageGUID
        {
            get => ValidationHelper.GetGuid(GetValue(nameof(StagingGroupPageWebPageGUID)), Guid.Empty);
            set => SetValue(nameof(StagingGroupPageWebPageGUID), value);
        }


        /// <summary>
        /// Staging group page language name.
        /// </summary>
        [DatabaseField]
        public virtual string StagingGroupPageLanguageName
        {
            get => ValidationHelper.GetString(GetValue(nameof(StagingGroupPageLanguageName)), String.Empty);
            set => SetValue(nameof(StagingGroupPageLanguageName), value);
        }


        /// <summary>
        /// Staging group page website channel ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupPageWebsiteChannelID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupPageWebsiteChannelID)), 0);
            set => SetValue(nameof(StagingGroupPageWebsiteChannelID), value);
        }


        /// <summary>
        /// Staging group page last captured when.
        /// </summary>
        [DatabaseField]
        public virtual DateTime StagingGroupPageLastCapturedWhen
        {
            get => ValidationHelper.GetDateTime(GetValue(nameof(StagingGroupPageLastCapturedWhen)), DateTimeHelper.ZERO_TIME);
            set => SetValue(nameof(StagingGroupPageLastCapturedWhen), value);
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
        /// Creates an empty instance of the <see cref="StagingGroupPageInfo"/> class.
        /// </summary>
        public StagingGroupPageInfo()
            : base(TYPEINFO)
        {
        }


        /// <summary>
        /// Creates a new instances of the <see cref="StagingGroupPageInfo"/> class from the given <see cref="DataRow"/>.
        /// </summary>
        /// <param name="dr">DataRow with the object data.</param>
        public StagingGroupPageInfo(DataRow dr)
            : base(TYPEINFO, dr)
        {
        }
    }
}
