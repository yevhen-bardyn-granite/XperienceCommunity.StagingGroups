using System;
using System.Data;
using System.Collections.Generic;
using System.Linq;

using CMS;
using CMS.DataEngine;
using CMS.Helpers;
using Site.XperienceCustomization.Classes.StagingGroup;

[assembly: RegisterObjectType(typeof(StagingGroupInfo), StagingGroupInfo.OBJECT_TYPE)]

namespace Site.XperienceCustomization.Classes.StagingGroup
{
    /// <summary>
    /// Data container class for <see cref="StagingGroupInfo"/>.
    /// </summary>
    public partial class StagingGroupInfo : AbstractInfo<StagingGroupInfo, IInfoProvider<StagingGroupInfo>>, IInfoWithId, IInfoWithName, IInfoWithGuid
    {
        /// <summary>
        /// Object type.
        /// </summary>
        public const string OBJECT_TYPE = "site.staginggroup";


        /// <summary>
        /// Type information.
        /// </summary>
        public static readonly ObjectTypeInfo TYPEINFO = new ObjectTypeInfo(typeof(IInfoProvider<StagingGroupInfo>), OBJECT_TYPE, "Site.StagingGroup", "StagingGroupID", null, "StagingGroupGUID", "StagingGroupName", null, null, null, null)
        {
            TouchCacheDependencies = true,
            DependsOn = new List<ObjectDependency>()
            {
                new ObjectDependency("StagingGroupCreatedByUserID", "cms.user", ObjectDependencyEnum.Required),
            },
        };


        /// <summary>
        /// Staging group ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupID)), 0);
            set => SetValue(nameof(StagingGroupID), value);
        }


        /// <summary>
        /// Staging group GUID.
        /// </summary>
        [DatabaseField]
        public virtual Guid StagingGroupGUID
        {
            get => ValidationHelper.GetGuid(GetValue(nameof(StagingGroupGUID)), Guid.Empty);
            set => SetValue(nameof(StagingGroupGUID), value);
        }


        /// <summary>
        /// Staging group name.
        /// </summary>
        [DatabaseField]
        public virtual string StagingGroupName
        {
            get => ValidationHelper.GetString(GetValue(nameof(StagingGroupName)), String.Empty);
            set => SetValue(nameof(StagingGroupName), value);
        }


        /// <summary>
        /// Staging group created when.
        /// </summary>
        [DatabaseField]
        public virtual DateTime StagingGroupCreatedWhen
        {
            get => ValidationHelper.GetDate(GetValue(nameof(StagingGroupCreatedWhen)), DateTimeHelper.ZERO_TIME);
            set => SetValue(nameof(StagingGroupCreatedWhen), value);
        }


        /// <summary>
        /// Staging group created by user ID.
        /// </summary>
        [DatabaseField]
        public virtual int StagingGroupCreatedByUserID
        {
            get => ValidationHelper.GetInteger(GetValue(nameof(StagingGroupCreatedByUserID)), 0);
            set => SetValue(nameof(StagingGroupCreatedByUserID), value);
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
        /// Creates an empty instance of the <see cref="StagingGroupInfo"/> class.
        /// </summary>
        public StagingGroupInfo()
            : base(TYPEINFO)
        {
        }


        /// <summary>
        /// Creates a new instances of the <see cref="StagingGroupInfo"/> class from the given <see cref="DataRow"/>.
        /// </summary>
        /// <param name="dr">DataRow with the object data.</param>
        public StagingGroupInfo(DataRow dr)
            : base(TYPEINFO, dr)
        {
        }
    }
}
