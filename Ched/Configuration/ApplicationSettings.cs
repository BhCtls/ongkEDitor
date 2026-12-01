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

        /// <summary>
        /// 原版按键宽度：CHIP / LONG 宽度变为 ±1.5 格，LONG 身体与头同宽，图片导出跟随。
        /// </summary>
        [UserScopedSetting]
        [DefaultSettingValue("False")]
        public bool UseOriginalTapWidth
        {
            get { return (bool)this[nameof(UseOriginalTapWidth)]; }
            set { this[nameof(UseOriginalTapWidth)] = value; }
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

        /// <summary>
        /// Ongeki Check 中被关闭的步骤（<see cref="UI.OngekiCheckSteps"/> 的位标志）。
        /// 记录“关闭”而不是“开启”：默认 0 即全部执行，以后新增的步骤也默认执行。
        /// </summary>
        [UserScopedSetting]
        [DefaultSettingValue("0")]
        public int DisabledOngekiCheckSteps
        {
            get { return (int)this[nameof(DisabledOngekiCheckSteps)]; }
            set { this[nameof(DisabledOngekiCheckSteps)] = value; }
        }
    }
}
