using System;
using System.Data;
using System.Collections.Generic;
using System.Linq;

using CMS;
using CMS.DataEngine;
using CMS.Helpers;
using Site.XperienceCustomization.Classes.StagingGroupUserSelection;

[assembly: RegisterObjectType(typeof(StagingGroupUserSelectionInfo), StagingGroupUserSelectionInfo.OBJECT_TYPE)]

namespace Site.XperienceCustomization.Classes.StagingGroupUserSelection
{
    /// <summary>
    /// Data container class for <see cref="StagingGroupUserSelectionInfo"/>.
    /// </summary>
    public partial class StagingGroupUserSelectionInfo : AbstractInfo<StagingGroupUserSelectionInfo, IInfoProvider<StagingGroupUserSelectionInfo>>, IInfoWithId
    {
        /// <summary>
        /// Object type.
        /// </summary>
        public const string OBJECT_TYPE = "site.staginggroupuserselection";


        /// <summary>
        /// Type information.
        /// </summary>
        public static readonly ObjectTypeInfo TYPEINFO = new ObjectTypeInfo(typeof(IInfoProvider<StagingGroupUserSelectionInfo>), OBJECT_TYPE, "Site.StagingGroupUserSelection", "StagingGroupUserSelectionID", null, null, null, null, null, null, null)
        {
            TouchCacheDependencies = true,
            DependsOn = new List<ObjectDependency>()
            {
                new ObjectDependency("StagingGroupUserSelectionUserID", "cms.user", ObjectDependencyEnum.Required),
            },
        };


        /// <summary>
        /// Staging group user selection ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupUserSelectionID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupUserSelectionID)), 0);
            set => SetValue(nameof(StagingGroupUserSelectionID), value);
        }


        /// <summary>
        /// Staging group user selection user ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupUserSelectionUserID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupUserSelectionUserID)), 0);
            set => SetValue(nameof(StagingGroupUserSelectionUserID), value);
        }


        /// <summary>
        /// Staging group user selection group ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupUserSelectionGroupID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupUserSelectionGroupID)), 0);
            set => SetValue(nameof(StagingGroupUserSelectionGroupID), value);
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
        /// Creates an empty instance of the <see cref="StagingGroupUserSelectionInfo"/> class.
        /// </summary>
        public StagingGroupUserSelectionInfo()
            : base(TYPEINFO)
        {
        }


        /// <summary>
        /// Creates a new instances of the <see cref="StagingGroupUserSelectionInfo"/> class from the given <see cref="DataRow"/>.
        /// </summary>
        /// <param name="dr">DataRow with the object data.</param>
        public StagingGroupUserSelectionInfo(DataRow dr)
            : base(TYPEINFO, dr)
        {
        }
    }
}
