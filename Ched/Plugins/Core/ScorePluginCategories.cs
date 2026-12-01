using System;

namespace Ched.Plugins
{
    /// <summary>
    /// 处理插件出现在哪类音符的右键属性菜单里。
    /// </summary>
    public enum SlideProcessingTarget
    {
        /// <summary>不出现在右键菜单（仍在主菜单）。</summary>
        None,
        /// <summary>SLIDE（普通 / 场地）。</summary>
        Slide,
        /// <summary>CHIP / LONG（插件处理它们所在的 Slide）。</summary>
        LineBound,
        /// <summary>DAMAGE（插件处理它上面的子弹）。</summary>
        Damage
    }

    /// <summary>
    /// 标记属于「蓝条处理」二级菜单的内置插件（Plugins\SlideProcessing 目录下的插件）。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    internal sealed class SlideProcessingPluginAttribute : Attribute
    {
        /// <summary>出现在哪类音符的右键菜单里。框选区域本身有含义的插件（打孔、裁剪）设为 None。</summary>
        public SlideProcessingTarget Target { get; set; } = SlideProcessingTarget.Slide;

        /// <summary>为 true 时插件把 range.StartTick 当作切点而不是范围起点（分割）。</summary>
        public bool AtCursor { get; set; }

        /// <summary>为 false 时不收进「蓝条处理」二级菜单（留在插件菜单顶层），只借用右键菜单的归类（子弹类插件）。</summary>
        public bool SlideCategory { get; set; } = true;
    }

    /// <summary>
    /// 插件菜单的分组判定。
    /// 外部 DLL 提供的插件没有分组标记，一律留在插件菜单顶层。
    /// </summary>
    public static class ScorePluginCategories
    {
        private static SlideProcessingPluginAttribute GetAttribute(IScorePlugin plugin)
        {
            return plugin == null ? null
                : (SlideProcessingPluginAttribute)Attribute.GetCustomAttribute(plugin.GetType(), typeof(SlideProcessingPluginAttribute), false);
        }

        /// <summary>
        /// 判断插件是否属于「蓝条处理」分组。
        /// </summary>
        public static bool IsSlideProcessing(IScorePlugin plugin)
        {
            return GetAttribute(plugin)?.SlideCategory ?? false;
        }

        /// <summary>
        /// 插件出现在哪类音符的右键菜单里，没有标记的插件（外部 DLL）返回 None。
        /// </summary>
        public static SlideProcessingTarget GetContextTarget(IScorePlugin plugin)
        {
            return GetAttribute(plugin)?.Target ?? SlideProcessingTarget.None;
        }

        /// <summary>
        /// 插件是否把 range.StartTick 当作切点。
        /// </summary>
        public static bool RunsAtCursor(IScorePlugin plugin)
        {
            return GetAttribute(plugin)?.AtCursor ?? false;
        }
    }
}
