using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Core.Notes;
using Ched.Localization;
using SWF = System.Windows.Forms;

namespace Ched.Plugins
{
    /// <summary>
    /// 只把 Slide 的起点与非曲线中继点钳制到 [0, LanesCount) 内，不碰 TAP / BELL / FLICK / DAMAGE / HOLD
    /// （界外的 BELL / FLICK 是合法的）。右键时只处理被右键（或选中）的 Slide，主菜单时处理完全落在选区内的 Slide。
    /// 宽度 &gt;= 1 的点完全超出时强制设为 (LanesCount-2, 2)；宽度 &lt;= 0 的中继点只把两端拉回 [0, LanesCount]。
    /// 曲线控制点允许在界外，保持绝对位置不变。
    /// </summary>
    [SlideProcessingPlugin]
    public class SlideLaneNormalizer : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideAirSlideLaneNormalizer;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();

            bool fromContextMenu = (args as ScorePluginArgs)?.ContextSlideIndices != null;
            bool wholeScore = !fromContextMenu && range.Duration == 0 && range.SelectedLanesCount == 0;
            if (wholeScore)
            {
                var result = SWF.MessageBox.Show("确认对全谱进行此操作？", "确认全谱操作", SWF.MessageBoxButtons.YesNo, SWF.MessageBoxIcon.Question);
                if (result == SWF.DialogResult.No)
                    return;
            }

            bool modified = false;
            var targets = SlideEditHelper.SelectTargets(args, score, p => wholeScore || SlideEditHelper.IsFullyInRange(p, range));
            foreach (var slide in targets.Where(p => p.StepNotes.Count > 0))
            {
                modified |= Normalize(slide);
            }
            if (modified) args.UpdateScore(score);
        }

        private static bool Normalize(Slide slide)
        {
            int startLane = slide.StartLaneIndex;
            int startWidth = slide.StartWidth;
            LaneClampHelper.Clamp(ref startLane, ref startWidth, true);
            bool changed = startLane != slide.StartLaneIndex || startWidth != slide.StartWidth;

            var steps = slide.StepNotes.Select(step =>
            {
                int lane = step.LaneIndex;
                int width = step.Width;
                if (!step.IsCurve)
                {
                    if (width >= 1) LaneClampHelper.Clamp(ref lane, ref width, true);
                    else ClampEnds(ref lane, ref width);
                }
                changed |= lane != step.LaneIndex || width != step.Width;
                return (Step: step, Lane: lane, Width: width);
            }).ToList();

            if (!changed) return false;

            // 中继点偏移相对于起点：起点移动后全部按绝对位置重算（曲线控制点因此保持原位）
            slide.StepNotes.Clear();
            slide.SetPosition(startLane, startWidth);
            foreach (var p in steps)
            {
                p.Step.SetPosition(p.Lane - startLane, p.Width - startWidth);
                slide.StepNotes.Add(p.Step);
            }
            return true;
        }

        /// <summary>宽度 &lt;= 0（右端在左端左侧）的点：两端分别拉回 [0, LanesCount]。</summary>
        private static void ClampEnds(ref int lane, ref int width)
        {
            int left = Clamp(lane);
            int right = Clamp(lane + width);
            lane = left;
            width = right - left;
        }

        private static int Clamp(int lane)
        {
            return Math.Max(0, Math.Min(Constants.LanesCount, lane));
        }
    }
}
