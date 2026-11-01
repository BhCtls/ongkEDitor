using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Configuration;

namespace Ched.Configuration
{
    internal sealed class ApplicationSettings : SettingsBase
    {
        public static ApplicationSettings Default { get; } = (ApplicationSettings)Synchronized(new ApplicationSettings());

        private ApplicationSettings()
        {
        }

        [UserScopedSetting]
        [DefaultSettingValue("False")]
        public bool UseNewChartImageMode
        {
            get { return (bool)this[nameof(UseNewChartImageMode)]; }
            set { this[nameof(UseNewChartImageMode)] = value; }
        }

        /// <summary>
        /// 选区内有音符时在标题栏弹出教程提示。
        /// </summary>
        [UserScopedSetting]
        [DefaultSettingValue("True")]
        public bool ShowSelectionTips
        {
            get { return (bool)this[nameof(ShowSelectionTips)]; }
            set { this[nameof(ShowSelectionTips)] = value; }
        }

        [UserScopedSetting]
        [DefaultSettingValue("12")]
        public int UnitLaneWidth
        {
            get { return ((int)(this["UnitLaneWidth"])); }
            set { this["UnitLaneWidth"] = value; }
        }

        [UserScopedSetting]
        [DefaultSettingValue("120")]
        public int UnitBeatHeight
        {
            get { return ((int)(this["UnitBeatHeight"])); }
            set { this["UnitBeatHeight"] = value; }
        }

        [UserScopedSetting]
        [DefaultSettingValue("False")]
        public bool IsPreviewAbortAtLastNote
        {
            get { return ((bool)(this["IsPreviewAbortAtLastNote"])); }
            set { this["IsPreviewAbortAtLastNote"] = value; }
        }

        [UserScopedSetting]
        [DefaultSettingValue("False")]
        public bool IsSlowDownPreviewEnabled
        {
            get => (bool)this["IsSlowDownPreviewEnabled"];
            set => this["IsSlowDownPreviewEnabled"] = value;
        }

        [UserScopedSetting]
        [DefaultSettingValue("False")]
        public bool AllowOutOfBoundsSelection
        {
            get { return ((bool)(this["AllowOutOfBoundsSelection"])); }
            set { this["AllowOutOfBoundsSelection"] = value; }
        }

        [UserScopedSetting]
        [DefaultSettingValue("False")]
        public bool FilterOperationsByHand
        {
            get { return ((bool)(this["FilterOperationsByHand"])); }
            set { this["FilterOperationsByHand"] = value; }
        }
    }
}
