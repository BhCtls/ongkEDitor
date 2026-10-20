using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Ched.Core;
using Ched.Core.Notes;
using Ched.Localization;
using SWF = System.Windows.Forms;

namespace Ched.Plugins
{
    /// <summary>
    /// 把选区内的 Slide 转换为 AIR-SLIDE。
    /// Slide 起点位置上必须已经存在一个可挂载 AIR 的音符（TAP / EX-TAP / FLICK / DAMAGE /
    /// HOLD 终点 / 其他 Slide 终点），转换出的 AIR-SLIDE 绑定到该音符，中继点按原坐标搬过去，
    /// 原 Slide 随后被删除。
    /// </summary>
    public class SlideToAirSlideConverter : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideToAirSlideConverter;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();

            int minTick = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int maxTick = Math.Max(range.StartTick, range.StartTick + range.Duration);
            int minLaneIndex = range.StartLaneIndex;
            int maxLaneIndex = range.StartLaneIndex + range.SelectedLanesCount;

            // 与编辑器的框选判定一致：起点和所有中继点都要完整落在选区内。
            var targets = score.Notes.Slides
                .Where(p => p.StepNotes.Count > 0)
                .Where(p => p.StartTick >= minTick && p.StartTick + p.GetDuration() <= maxTick)
                .Where(p => p.StartLaneIndex >= minLaneIndex && p.StartLaneIndex + p.StartWidth <= maxLaneIndex)
                .Where(p => p.StepNotes.All(q => q.LaneIndex >= minLaneIndex && q.LaneIndex + q.Width <= maxLaneIndex))
                .OrderBy(p => p.StartTick)
                .ToList();

            if (targets.Count == 0)
            {
                SWF.MessageBox.Show("选区内没有完整的 SLIDE。", DisplayName, SWF.MessageBoxButtons.OK, SWF.MessageBoxIcon.Information);
                return;
            }

            // 被转换的 Slide 连同它的终点一起消失，因此不能作为绑定目标。
            var removedSlides = new HashSet<Slide>(targets);
            var airables = GetAirables(score, removedSlides).ToList();

            int converted = 0;
            int missingParentCount = 0;
            int occupiedParentCount = 0;
            int droppedAttachmentCount = 0;
            int detachedAirSlideCount = 0;

            foreach (var slide in targets)
            {
                var parent = FindParentNote(airables, slide);
                if (parent == null)
                {
                    missingParentCount++;
                    continue;
                }

                // 一个音符上只能挂一条 AIR-SLIDE（与编辑器的新建判定一致）。
                if (score.Notes.AirSlides.Any(p => ReferenceEquals(p.ParentNote, parent)))
                {
                    occupiedParentCount++;
                    continue;
                }

                var airSlide = CreateAirSlide(slide, parent);
                DiscardSlideAttachments(score, slide, ref droppedAttachmentCount, ref detachedAirSlideCount);
                score.Notes.Slides.Remove(slide);
                score.Notes.AirSlides.Add(airSlide);
                converted++;
            }

            if (converted > 0) args.UpdateScore(score);

            ShowResult(converted, missingParentCount, occupiedParentCount, droppedAttachmentCount, detachedAirSlideCount);
        }

        /// <summary>
        /// 可作为 AIR-SLIDE 父音符的候选集合。与编辑器挂载 AIR 时使用的集合保持一致。
        /// </summary>
        private static IEnumerable<IAirable> GetAirables(Score score, HashSet<Slide> removedSlides)
        {
            return Enumerable.Empty<IAirable>()
                .Concat(score.Notes.Taps)
                .Concat(score.Notes.ExTaps)
                .Concat(score.Notes.Flicks)
                .Concat(score.Notes.Damages)
                .Concat(score.Notes.Holds.Select(p => p.EndNote))
                .Concat(score.Notes.Slides
                    .Where(p => p.StepNotes.Count > 0 && !removedSlides.Contains(p))
                    .Select(p => p.StepNotes.OrderByDescending(q => q.TickOffset).First()));
        }

        /// <summary>
        /// 取 Slide 起点位置上的可挂载音符。要求 Tick 完全相同且轨道范围有重叠，
        /// 同位置有多个候选时优先取轨道完全一致的那个，其次取重叠最多的。
        /// </summary>
        private static IAirable FindParentNote(IEnumerable<IAirable> airables, Slide slide)
        {
            int slideRight = slide.StartLaneIndex + slide.StartWidth;
            return airables
                .Where(p => p.Tick == slide.StartTick)
                .Where(p => p.LaneIndex < slideRight && slide.StartLaneIndex < p.LaneIndex + p.Width)
                .OrderByDescending(p => p.LaneIndex == slide.StartLaneIndex && p.Width == slide.StartWidth)
                .ThenByDescending(p => Math.Min(p.LaneIndex + p.Width, slideRight) - Math.Max(p.LaneIndex, slide.StartLaneIndex))
                .ThenBy(p => Math.Abs(p.LaneIndex - slide.StartLaneIndex))
                .FirstOrDefault();
        }

        /// <summary>
        /// 按 Slide 的中继点生成 AIR-SLIDE。起点坐标由父音符决定，因此只搬运中继点。
        /// 高度统一取 AIR-SLIDE 的默认起始高度（Slide 没有高度信息）。
        /// </summary>
        private static AirSlide CreateAirSlide(Slide slide, IAirable parent)
        {
            var airSlide = new AirSlide(parent) { IsFitCurve = slide.IsFitCurve };
            foreach (var step in slide.StepNotes.OrderBy(p => p.TickOffset))
            {
                var note = new AirSlideNote()
                {
                    Tick = slide.StartTick + step.TickOffset,
                    Height = airSlide.StartHeight,
                    Visible = step.IsVisible,
                    IsCurve = step.IsCurve
                };
                note.SetPosition(step.LaneIndex, step.Width);
                airSlide.AirSlideNotes.Add(note);
            }
            return airSlide;
        }

        /// <summary>
        /// 清理挂在待删除 Slide 上的附属物。AIR / AIR-ACTION 失去锚点只能删除，
        /// 挂在中继点上的其他 AIR-SLIDE 则固化坐标后保留。
        /// </summary>
        private static void DiscardSlideAttachments(Score score, Slide slide, ref int droppedCount, ref int detachedCount)
        {
            var owned = new HashSet<IAirable>(slide.StepNotes.Cast<IAirable>()) { slide.StartNote };

            droppedCount += score.Notes.Airs.RemoveAll(p => owned.Contains(p.ParentNote));
            droppedCount += score.Notes.AirActions.RemoveAll(p => owned.Contains(p.ParentNote));

            foreach (var airSlide in score.Notes.AirSlides.Where(p => owned.Contains(p.ParentNote)).ToList())
            {
                airSlide.DetachParent();
                detachedCount++;
            }
        }

        private void ShowResult(int converted, int missingParentCount, int occupiedParentCount, int droppedAttachmentCount, int detachedAirSlideCount)
        {
            if (converted > 0 && missingParentCount == 0 && occupiedParentCount == 0
                && droppedAttachmentCount == 0 && detachedAirSlideCount == 0)
            {
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("已转换 " + converted + " 条 SLIDE。");
            if (missingParentCount > 0) sb.AppendLine("跳过 " + missingParentCount + " 条：起点位置没有可挂载 AIR 的音符。");
            if (occupiedParentCount > 0) sb.AppendLine("跳过 " + occupiedParentCount + " 条：起点音符上已经有 AIR-SLIDE。");
            if (droppedAttachmentCount > 0) sb.AppendLine("删除了 " + droppedAttachmentCount + " 个挂在原 SLIDE 上的 AIR / AIR-ACTION。");
            if (detachedAirSlideCount > 0) sb.AppendLine("解绑了 " + detachedAirSlideCount + " 条挂在原 SLIDE 中继点上的 AIR-SLIDE（坐标已固化）。");

            var icon = converted > 0 ? SWF.MessageBoxIcon.Information : SWF.MessageBoxIcon.Warning;
            SWF.MessageBox.Show(sb.ToString().TrimEnd(), DisplayName, SWF.MessageBoxButtons.OK, icon);
        }
    }
}
