using System;

namespace Ched.Plugins
{
    /// <summary>
    /// 标记属于「蓝条处理」二级菜单的内置插件（Plugins\SlideProcessing 目录下的插件）。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    internal sealed class SlideProcessingPluginAttribute : Attribute
    {
    }

    /// <summary>
    /// 插件菜单的分组判定。
    /// 外部 DLL 提供的插件没有分组标记，一律留在插件菜单顶层。
    /// </summary>
    public static class ScorePluginCategories
    {
        /// <summary>
        /// 判断插件是否属于「蓝条处理」分组。
        /// </summary>
        public static bool IsSlideProcessing(IScorePlugin plugin)
        {
            return plugin != null && plugin.GetType().IsDefined(typeof(SlideProcessingPluginAttribute), false);
        }
    }
}
