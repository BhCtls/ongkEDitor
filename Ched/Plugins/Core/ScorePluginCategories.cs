using System;
using System.Collections.Generic;

namespace Ched.Plugins
{
    /// <summary>
    /// 插件菜单的分组判定。
    /// 只认识内置插件，外部 DLL 提供的插件一律留在插件菜单顶层。
    /// </summary>
    public static class ScorePluginCategories
    {
        /// <summary>
        /// 「蓝条处理」二级菜单收纳的插件。与 Plugins\SlideProcessing 目录保持一致。
        /// </summary>
        private static readonly HashSet<Type> SlideProcessingPlugins = new HashSet<Type>()
        {
            typeof(AirSlideSplitter),
            typeof(SlideConnector),
            typeof(SlideHolePuncher),
            typeof(SlideKnitter),
            typeof(SlideMerger),
            typeof(SlideNoiseKnitter),
            typeof(SlideReverser),
            typeof(SlideSplitter),
            typeof(SlideToAirSlideConverter),
            typeof(SlideToFlickConverter),
            typeof(SlideTrimmer)
        };

        /// <summary>
        /// 判断插件是否属于「蓝条处理」分组。
        /// </summary>
        public static bool IsSlideProcessing(IScorePlugin plugin)
        {
            return plugin != null && SlideProcessingPlugins.Contains(plugin.GetType());
        }
    }
}
