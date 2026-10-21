using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ched.Core;
using Ched.Core.Notes;
using Ched.Localization;
using Ched.UI;
using SWF = System.Windows.Forms;

namespace Ched.Plugins
{
    /// <summary>
    /// 将所有 note 的 LaneIndex 限制在 [0, 16) 范围内。
    /// 完全超出范围的 Tap/Hold 类 note 将被丢弃；
    /// Slide 完全超出时强制设为 (14, 2) 宽度；
    /// 中继点同样受限制。
    /// </summary>
    public class NoteLaneNormalizer : IScorePlugin
    {
        public string DisplayName => PluginStrings.NoteLaneNormalizer;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();

            // 检查是否为全谱操作（无选区）
            if (range.Duration == 0 && range.SelectedLanesCount == 0)
            {
                var result = SWF.MessageBox.Show("确认对全谱进行此操作？", "确认全谱操作", SWF.MessageBoxButtons.YesNo, SWF.MessageBoxIcon.Question);
                if (result == SWF.DialogResult.No)
                    return;
            }

            // 1. 处理 TappableBase 派生类（Tap, ExTap, Flick, Damage）
            var removableTaps = new List<TappableBase>();
            foreach (var note in score.Notes.Taps.Cast<TappableBase>()
                .Concat(score.Notes.ExTaps)
                .Concat(score.Notes.Flicks)
                .Concat(score.Notes.Damages))
            {
                if (!IsNoteInRange(note.Tick, range))
                    continue;

                int lane = note.LaneIndex;
                int width = note.Width;
                if (LaneClampHelper.Clamp(ref lane, ref width, false))
                {
                    note.LaneIndex = lane;
                    note.Width = width;
                }
                else
                {
                    removableTaps.Add(note);
                }
            }
            score.Notes.Taps.RemoveAll(p => removableTaps.Contains(p));
            score.Notes.ExTaps.RemoveAll(p => removableTaps.Contains(p));
            score.Notes.Flicks.RemoveAll(p => removableTaps.Contains(p));
            score.Notes.Damages.RemoveAll(p => removableTaps.Contains(p));
            // 被删除的 Damage 上的子弹一并删除
            score.Notes.RemoveOrphanBullets();

            // 2. 处理 Hold
            var removableHolds = new List<Hold>();
            foreach (var hold in score.Notes.Holds)
            {
                if (!IsNoteInRange(hold.StartTick, range))
                    continue;

                int lane = hold.LaneIndex;
                int width = hold.Width;
                if (LaneClampHelper.Clamp(ref lane, ref width, false))
                {
                    hold.LaneIndex = lane;
                    hold.Width = width;
                }
                else
                {
                    removableHolds.Add(hold);
                }
            }
            foreach (var hold in removableHolds) score.Notes.Holds.Remove(hold);

            // 3. 处理 Slide（起始位置 + 所有 StepTap）
            ProcessSlides(score.Notes.Slides, range);

            args.UpdateScore(score);
        }

        private static bool IsNoteInRange(int tick, SelectionRange range)
        {
            if (range.Duration == 0 && range.SelectedLanesCount == 0)
                return true;
            int start = range.StartTick;
            int end = range.StartTick + range.Duration;
            if (range.Duration < 0)
            {
                start = range.StartTick + range.Duration;
                end = range.StartTick;
            }
            return tick >= start && tick < end;
        }

        private static void ProcessSlides(List<Slide> slides, SelectionRange range)
        {
            foreach (var slide in slides)
            {
                if (!IsNoteInRange(slide.StartTick, range))
                    continue;

                // 收集所有点的绝对位置
                var points = new List<(int absLane, int absWidth, Slide.StepTap step)>();
                points.Add((slide.StartLaneIndex, slide.StartWidth, null));
                foreach (var step in slide.StepNotes)
                {
                    points.Add((step.LaneIndex, step.Width, step));
                }

                // 钳制所有点
                bool anyChanged = false;
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    int lane = p.absLane;
                    int width = p.absWidth;
                    if (LaneClampHelper.Clamp(ref lane, ref width, true))
                    {
                        if (lane != p.absLane || width != p.absWidth)
                        {
                            points[i] = (lane, width, p.step);
                            anyChanged = true;
                        }
                    }
                }

                if (!anyChanged) continue;

                var newStart = points[0];

                // 暂时移除 StepTap，设置起始位置，再重新添加
                slide.StepNotes.Clear();

                // 设置新的起始位置
                slide.SetPosition(newStart.absLane, newStart.absWidth);

                // 更新每个 StepTap 的偏移量并重新添加
                for (int i = 1; i < points.Count; i++)
                {
                    var p = points[i];
                    int newOffset = p.absLane - slide.StartLaneIndex;
                    int newWidthChange = p.absWidth - slide.StartWidth;
                    p.step.SetPosition(newOffset, newWidthChange);
                    slide.StepNotes.Add(p.step);
                }
            }
        }

    }
}
