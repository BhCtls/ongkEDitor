using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Localization;

namespace Ched.UI
{
    /// <summary>
    /// 版本信息的说明文字，以及选区教程提示。
    /// </summary>
    internal static class HelpText
    {
        /// <summary>
        /// 编辑器概要与不兼容特性（版本信息窗口）。
        /// </summary>
        public static readonly string[] Overview =
        {
            "本谱面编辑器提供官方支持的谱面特性和一些额外特性。即开即写，主界面信息量小，操作简单便利，适合快速做谱。",
            "可写包含tap，ex-tap，flick，damage，hold，slide，air-slide等音符类型的谱面。可扩展轨道，也可添加individual soflan等要素",
            "还可以写彩色slide中线/airslide/air，但不支持导出。",
            "",
            "> 不同点/不兼容特性 <",
            "onEDitor使用slide-curve手柄以拟合曲线slide，但必须经过c2s检查后才能被官方识别。",
            "onEDitor对于airSlide/Crush，需要在音符属性管理器插件中调整高度，颜色等信息。",
            "ched内，airSlide可使用airSlide添加不可见节点，或用airAction添加可见节点。",
            "对于导出，部分支持/不支持：官方格式设置音源延迟，彩色slide中线/airslide/air（pink和green色的air/airslide可以导出官方格式，但不等于umiguri的invert air）",
            "对于写谱，部分支持/不支持：timeline时间线（官方以SLA note和插入速度代用）"
        };

        /// <summary>
        /// 选区教程提示：<see cref="Applies"/> 根据选区内的音符判断该提示是否相关。
        /// </summary>
        public sealed class SelectionTip
        {
            public string Text { get; }
            public Func<NoteCollection, bool> Applies { get; }

            public SelectionTip(string text, Func<NoteCollection, bool> applies)
            {
                Text = text;
                Applies = applies;
            }
        }

        private static bool Any(NoteCollection c) => true;
        private static bool HasSlides(NoteCollection c) => c.Slides.Count > 0;

        private static string Plugin(string name) => MainFormStrings.Plugin + " > " + name;

        /// <summary>
        /// 按顺序展示；相关性越具体的提示排得越靠前。
        /// </summary>
        public static readonly IReadOnlyList<SelectionTip> SelectionTips = new List<SelectionTip>()
        {
            // SLIDE
            new SelectionTip("Slide-Curve 前后需为可见节点，且要经过 Ongeki Check 烘焙后官方才能识别", HasSlides),
            new SelectionTip(Plugin(PluginStrings.SlideKnitter) + "：按开头等间隔节点的样式补齐后续节点", HasSlides),
            new SelectionTip(Plugin(PluginStrings.SlideNoiseKnitter) + "：每小节 128 等分重新生成左右交替的隐藏中继点", HasSlides),
            new SelectionTip(Plugin(PluginStrings.SlideConnector) + "：把尾首相接的蓝条强制连成一条", HasSlides),
            new SelectionTip(Plugin(PluginStrings.SlideMerger) + "：把终点与起点相同的蓝条拼接成一条", HasSlides),
            new SelectionTip(Plugin(PluginStrings.SlideSplitter) + "：在光标 tick 处分割蓝条", HasSlides),
            new SelectionTip(Plugin(PluginStrings.SlideReverser) + "：上下翻转蓝条", HasSlides),
            new SelectionTip(Plugin(PluginStrings.SlideToDamageConverter) + "：按中继点把蓝条转成一组 Damage", HasSlides),
            new SelectionTip(Plugin(PluginStrings.SlideHolePuncher) + "：以框选范围为孔洞，让穿过的蓝条绕开", HasSlides),
            new SelectionTip(Plugin(PluginStrings.SlideTrimmer) + "：让蓝条避让指定轨道范围", HasSlides),

            // 通用
            new SelectionTip(MainFormStrings.InsertMenu + " > " + MainFormStrings.InsertTemplate + "：可把当前选区保存为模板", Any),
            new SelectionTip(Plugin(PluginStrings.NotePropertyManager) + "：批量修改选区内音符属性", Any),
            new SelectionTip(Plugin(PluginStrings.NoteLaneNormalizer) + "：删除选区内出界的音符", Any),
            new SelectionTip(Plugin(PluginStrings.LeftMirrorNormalizer) + "：以 lane 8 为中心生成左镜像", Any),
            new SelectionTip(Plugin(PluginStrings.ComboCalculator) + "：统计物量，口径与 OGKR 导出的 T_TOTAL 一致", Any),
            new SelectionTip("Ongeki Check：烘焙曲线、去除重复短音符、标注 EX 头、检查宽度>16", Any),
        };

        /// <summary>
        /// 集合内是否有音符（选区教程、从选区新建模板共用）。
        /// </summary>
        public static bool HasAnyNote(NoteCollection c)
        {
            return c.GetShortNotes().Any() || c.Holds.Count > 0 || c.Slides.Count > 0 || c.Slas.Count > 0
                || c.Crushes.Count > 0 || c.Lines.Count > 0 || c.LineChips.Count > 0 || c.LineLongs.Count > 0
                || c.Bullets.Count > 0;
        }
    }
}
