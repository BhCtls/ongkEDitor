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
    /// 左对称插件。
    /// 所有 lane ≥ 8 的 note 被丢弃；
    /// 所有 lane < 8 的 note，宽度改为 2 × (8 − laneIndex)，
    /// 实现以 lane 8 为轴的左右对称。
    /// 规律：原宽度覆盖从 lane 到 rightEnd，新宽度覆盖从 lane 到 (7 + (7 - rightEnd + lane))。
    /// 简便公式：newWidth = 2 × (8 − lane)
    /// </summary>
    public class LeftMirrorNormalizer : IScorePlugin
    {
        public string DisplayName => PluginStrings.LeftMirrorNormalizer;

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

            // 1. Tap / ExTap / Flick / Damage
            ProcessShortNotes(score, range);

            // 2. Hold
            ProcessHolds(score, range);

            // 3. Slide（起始位置 + 所有 StepTap）
            ProcessSlides(score.Notes.Slides, range);

            // 4. AirSlide（起始位置 + 所有 AirSlideNote）
            ProcessAirSlides(score.Notes.AirSlides, range);

            args.UpdateScore(score);
        }

        private bool IsNoteInRange(int tick, SelectionRange range)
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

        private void ProcessShortNotes(Score score, SelectionRange range)
        {
            var removable = new List<TappableBase>();

            foreach (var note in score.Notes.Taps.Cast<TappableBase>()
                .Concat(score.Notes.ExTaps)
                .Concat(score.Notes.Flicks)
                .Concat(score.Notes.Damages))
            {
                if (!IsNoteInRange(note.Tick, range))
                    continue;

                if (note.LaneIndex >= 8)
                {
                    removable.Add(note);
                }
                else
                {
                    note.Width = 2 * (8 - note.LaneIndex);
                }
            }

            score.Notes.Taps.RemoveAll(p => removable.Contains(p));
            score.Notes.ExTaps.RemoveAll(p => removable.Contains(p));
            score.Notes.Flicks.RemoveAll(p => removable.Contains(p));
            score.Notes.Damages.RemoveAll(p => removable.Contains(p));
        }

        private void ProcessHolds(Score score, SelectionRange range)
        {
            var removable = new List<Hold>();
            foreach (var hold in score.Notes.Holds)
            {
                if (!IsNoteInRange(hold.StartTick, range))
                    continue;

                if (hold.LaneIndex >= 8)
                {
                    removable.Add(hold);
                }
                else
                {
                    hold.Width = 2 * (8 - hold.LaneIndex);
                }
            }
            foreach (var h in removable) score.Notes.Holds.Remove(h);
        }

        /// <summary>
        /// 处理 Slide。起始点 lane ≥ 8 → 整条移除。
        /// 否则收集所有点（起始 + 中继）的绝对位置，去掉 lane ≥ 8 的中继点，
        /// 对保留的点按 newWidth = 2 × (8 − absLane) 计算新宽度，
        /// 然后重建 Slide。
        /// </summary>
        private void ProcessSlides(List<Slide> slides, SelectionRange range)
        {
            var removableSlides = new List<Slide>();

            foreach (var slide in slides)
            {
                if (!IsNoteInRange(slide.StartTick, range))
                    continue;

                int startLane = slide.StartLaneIndex;
                int startWidth = slide.StartWidth;

                // 起始点 lane ≥ 8 → 丢弃整条
                if (startLane >= 8)
                {
                    removableSlides.Add(slide);
                    continue;
                }

                // 1. 收集所有点的绝对位置（起始 + 每个 StepTap）
                var absPoints = new List<(int absLane, int absWidth, bool isStart, Slide.StepTap step)>();
                absPoints.Add((startLane, startWidth, true, null));
                foreach (var step in slide.StepNotes)
                {
                    absPoints.Add((step.LaneIndex, step.Width, false, step));
                }

                // 2. 对每个点：lane ≥ 8 → 丢弃（起始点已经在前面处理了不会出现）
                //    对保留的点：newAbsWidth = 2 × (8 − absLane)
                var keptPoints = new List<(int absLane, int absWidth, bool isStart, Slide.StepTap step)>();
                foreach (var p in absPoints)
                {
                    if (p.absLane >= 8) continue; // 丢弃此中继点
                    int newAbsWidth = 2 * (8 - p.absLane);
                    keptPoints.Add((p.absLane, newAbsWidth, p.isStart, p.step));
                }

                // 如果起始点本身也被丢弃了（不应发生，因为前面已检查），或者只有起始点无中继点
                if (keptPoints.Count == 0)
                {
                    removableSlides.Add(slide);
                    continue;
                }

                // 如果只有起始点没有中继点了，丢弃整条 Slide
                if (keptPoints.Count == 1)
                {
                    removableSlides.Add(slide);
                    continue;
                }

                // 3. 重建 Slide
                var newStart = keptPoints[0]; // 起始点
                var newStepList = keptPoints.Skip(1).ToList();

                // 清空 StepTap，设置新的起始位置
                slide.StepNotes.Clear();
                slide.SetPosition(newStart.absLane, newStart.absWidth);

                // 添加每个 StepTap，计算相对偏移
                foreach (var sp in newStepList)
                {
                    int newOffset = sp.absLane - slide.StartLaneIndex;
                    int newWidthChange = sp.absWidth - slide.StartWidth;
                    sp.step.SetPosition(newOffset, newWidthChange);
                    slide.StepNotes.Add(sp.step);
                }
            }

            foreach (var s in removableSlides) slides.Remove(s);
        }

        /// <summary>
        /// 处理 AirSlide。与 Air / AirAction 一致，保持 AirSlide 与母音符的绑定，就地修改原 note，
        /// 不 detach / 不 rebind。
        /// 起点由母音符决定：母音符已被上面的 Slide/Hold/短音符左对称处理就地折叠（lane<8 保留、宽度折成
        /// 2×(8−lane)），因此绑定的 AirSlide 起点会随之合法。这里只就地处理各 AirSlideNote 中继点：
        /// lane ≥ 8 丢弃、lane < 8 的宽度折成 2×(8−lane)。
        /// 仅当 AirSlide 本身未绑定母音符时才需要独立折叠其起点（rule 与短音符一致：起点 lane≥8 → 整条移除，
        /// lane<8 → 宽度折成 2×(8−lane)）。
        /// </summary>
        private void ProcessAirSlides(List<AirSlide> airSlides, SelectionRange range)
        {
            var removableSlides = new List<AirSlide>();

            foreach (var airSlide in airSlides)
            {
                if (!IsNoteInRange(airSlide.StartTick, range))
                    continue;

                bool bound = airSlide.ParentNote != null;

                // 未绑定的 AirSlide 独立折叠起点（与短音符一致）；
                // 绑定的 AirSlide 起点交给母音符决定，此处不改。
                if (!bound)
                {
                    int startLane = airSlide.StartLaneIndex;
                    if (startLane >= 8)
                    {
                        removableSlides.Add(airSlide);
                        continue;
                    }
                    airSlide.StartWidth = 2 * (8 - startLane);
                }

                // 每个 AirSlideNote：lane ≥ 8 丢弃；lane < 8 → 宽度折叠
                var keptNotes = new List<AirSlideNote>();
                foreach (var note in airSlide.AirSlideNotes)
                {
                    if (note.LaneIndex >= 8) continue; // 丢弃
                    note.Width = 2 * (8 - note.LaneIndex);
                    keptNotes.Add(note);
                }

                airSlide.AirSlideNotes.Clear();
                airSlide.AirSlideNotes.AddRange(keptNotes);

                if (airSlide.AirSlideNotes.Count == 0)
                {
                    removableSlides.Add(airSlide);
                }
            }

            foreach (var s in removableSlides) airSlides.Remove(s);
        }
    }
}
