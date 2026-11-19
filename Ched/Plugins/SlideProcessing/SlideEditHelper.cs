using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Core.Notes;
using Ched.UI;

namespace Ched.Plugins
{
    /// <summary>
    /// 蓝条处理插件共用：绑定音符（CHIP / LONG）的迁移、exside 区间的裁剪与右键目标的筛选。
    /// </summary>
    internal static class SlideEditHelper
    {
        private static readonly LineKind[] Walls = { LineKind.LeftSide, LineKind.RightSide };

        public static int GetEndTick(Slide slide)
        {
            return slide.StartTick + slide.GetDuration();
        }

        /// <summary>绑定在 host 上的全部 CHIP / LONG。</summary>
        public static List<LineBoundNote> GetBoundNotes(Score score, ILineHost host)
        {
            return score.Notes.LineChips.Where(p => p.Host == host).Cast<LineBoundNote>()
                .Concat(score.Notes.LineLongs.Where(p => p.Host == host))
                .ToList();
        }

        /// <summary>
        /// from 即将被移除时，把绑定在它上面的 CHIP / LONG 改绑到 to（绝对 tick 不变），
        /// 否则它们会指向一个已不在谱面上的宿主，导出时被当作无主音符丢弃。
        /// </summary>
        public static void Rebind(Score score, Slide from, Slide to)
        {
            foreach (var bound in GetBoundNotes(score, from))
            {
                bound.Bind(to, bound.Color, bound.Ordinal);
            }
        }

        /// <summary>删除绑定在 host 上的全部 CHIP / LONG（宿主被转换成其他音符时）。</summary>
        public static void RemoveBoundNotes(Score score, ILineHost host)
        {
            score.Notes.LineChips.RemoveAll(p => p.Host == host);
            score.Notes.LineLongs.RemoveAll(p => p.Host == host);
        }

        /// <summary>
        /// original 在 cutTick 处被分成 first / second 时迁移绑定音符：
        /// cutTick 及之前的归 first，之后的归 second；跨过 cutTick 的 LONG 拆成两段。
        /// </summary>
        public static void SplitBoundNotes(Score score, Slide original, Slide first, Slide second, int cutTick)
        {
            foreach (var chip in score.Notes.LineChips.Where(p => p.Host == original).ToList())
            {
                chip.Bind(chip.Tick <= cutTick ? first : second, chip.Color, chip.Ordinal);
            }

            foreach (var lineLong in score.Notes.LineLongs.Where(p => p.Host == original).ToList())
            {
                if (lineLong.EndTick <= cutTick)
                {
                    lineLong.Bind(first, lineLong.Color, lineLong.Ordinal);
                }
                else if (lineLong.StartTick >= cutTick)
                {
                    lineLong.Bind(second, lineLong.Color, lineLong.Ordinal);
                }
                else
                {
                    int endTick = lineLong.EndTick;
                    lineLong.Bind(first, lineLong.Color, lineLong.Ordinal);
                    lineLong.EndTick = cutTick;
                    score.Notes.LineLongs.Add(new LineLong(second, lineLong.Color, lineLong.Ordinal, cutTick, endTick) { IsEx = lineLong.IsEx });
                }
            }
        }

        /// <summary>
        /// 把 source 的 exside 区间（绝对 tick）裁剪到 [fromTick, toTick] 后设给 target，完全落在外面的区间删除。
        /// 区间相对宿主起点保存，target 改过 StartTick 时必须从原 Slide 读取。
        /// </summary>
        public static void ClipExSide(Slide source, Slide target, int fromTick, int toTick)
        {
            foreach (var side in Walls)
                target.SetExSideRanges(side, ExSideHelper.Clip(source.GetExSideRanges(side), fromTick, toTick));
        }

        /// <summary>把 from 的 exside 区间（绝对 tick）合并到 to 上（合并 / 连接 Slide 时）。</summary>
        public static void MergeExSide(Slide from, Slide to)
        {
            foreach (var side in Walls)
                to.SetExSideRanges(side, to.GetExSideRanges(side).Concat(from.GetExSideRanges(side)).ToList());
        }

        /// <summary>
        /// 逐个变换 source 的 exside 区间（绝对 tick）后设给 target；map 返回 null 表示删除该区间。
        /// 区间相对宿主起点保存，target 改过 StartTick 时必须从原 Slide 读取。
        /// </summary>
        public static void MapExSide(Slide source, Slide target, Func<ExSideRange, ExSideRange> map)
        {
            foreach (var side in Walls)
                target.SetExSideRanges(side, source.GetExSideRanges(side).Select(map).Where(p => p != null).ToList());
        }

        /// <summary>
        /// 按原路径与宽度截出 slide 在 [fromTick, toTick] 内的一段，返回新 Slide（属性同原 Slide，exside 裁剪到该段）。
        /// 有曲线控制点的 Slide 沿烘焙后的折线截取（结果不再有控制点）。
        /// 截点落在斜段中间时位置 / 宽度按插值四舍五入到整数 lane；toTick 超过原终点时按终点的位置竖直延长。
        /// fromTick 早于起点、或 toTick &lt;= fromTick 时返回 null。
        /// </summary>
        public static Slide TrimToRange(Slide slide, int fromTick, int toTick)
        {
            if (toTick <= fromTick || fromTick < slide.StartTick) return null;

            var points = new List<(int Tick, float Lane, float Width, bool Visible)> { (slide.StartTick, slide.StartLaneIndex, slide.StartWidth, true) };
            IEnumerable<Slide.StepTap> steps = slide.HasCurveHandles && !slide.IsFit
                ? (IEnumerable<Slide.StepTap>)slide.GetBakedSteps()
                : slide.StepNotes.OrderBy(p => p.TickOffset);
            points.AddRange(steps.Select(p => (p.Tick, (float)p.LaneIndex, (float)p.Width, p.IsVisible && !p.IsCurve)));

            (int Lane, int Width) at(int tick)
            {
                if (tick >= points[points.Count - 1].Tick)
                    return ((int)Math.Round(points[points.Count - 1].Lane), (int)Math.Round(points[points.Count - 1].Width));
                for (int i = 0; i < points.Count - 1; i++)
                {
                    var a = points[i];
                    var b = points[i + 1];
                    if (tick < a.Tick || tick > b.Tick) continue;
                    float rate = b.Tick == a.Tick ? 1f : (tick - a.Tick) / (float)(b.Tick - a.Tick);
                    return ((int)Math.Round(a.Lane + (b.Lane - a.Lane) * rate), (int)Math.Round(a.Width + (b.Width - a.Width) * rate));
                }
                return ((int)Math.Round(points[0].Lane), (int)Math.Round(points[0].Width));
            }

            var start = at(fromTick);
            if (start.Width < 1) return null;
            var copy = slide.CloneWithoutSteps();
            copy.StartTick = fromTick;
            copy.SetPosition(start.Lane, start.Width);
            if (fromTick != slide.StartTick) copy.IsExStart = false;

            foreach (var p in points.Where(p => p.Tick > fromTick && p.Tick < toTick))
                copy.AddStep(p.Tick - fromTick, (int)Math.Round(p.Lane), Math.Max(1, (int)Math.Round(p.Width)), p.Visible);
            var end = at(toTick);
            copy.AddStep(toTick - fromTick, end.Lane, Math.Max(1, end.Width), true);

            ClipExSide(slide, copy, fromTick, toTick);
            return copy;
        }

        /// <summary>只保留 kept 中颜色（红 / 绿 / 蓝）的缺色值；三色都保留（或为空）时为 None。</summary>
        public static SlideMissingColor MissingColorKeeping(ICollection<LineKind> kept)
        {
            bool r = kept.Contains(LineKind.Red), g = kept.Contains(LineKind.Green), b = kept.Contains(LineKind.Blue);
            if (r && g && b) return SlideMissingColor.None;
            if (r && g) return SlideMissingColor.Blue;
            if (r && b) return SlideMissingColor.Green;
            if (g && b) return SlideMissingColor.Red;
            if (r) return SlideMissingColor.GreenBlue;
            if (g) return SlideMissingColor.RedBlue;
            if (b) return SlideMissingColor.RedGreen;
            return SlideMissingColor.None;
        }

        /// <summary>
        /// 取得要处理的 Slide：从右键菜单运行时就是被右键（或选中）的那几条，
        /// 从主菜单运行时为 score 中满足 rangeFilter（按选区筛选）的 Slide。
        /// score 须为本次 GetCurrentScore() 返回、尚未增删 Slide 的副本。
        /// </summary>
        public static List<Slide> SelectTargets(IScorePluginArgs args, Score score, Func<Slide, bool> rangeFilter)
        {
            var indices = (args as ScorePluginArgs)?.ContextSlideIndices;
            if (indices != null)
            {
                var slides = score.Notes.Slides;
                return indices.Where(i => i >= 0 && i < slides.Count).Select(i => slides[i]).Distinct().ToList();
            }
            return score.Notes.Slides.Where(rangeFilter).ToList();
        }

        /// <summary>
        /// slide 的起点到终点、以及全部非曲线节点的轨道范围都落在 range 内（主菜单按选区筛选用）。
        /// </summary>
        public static bool IsFullyInRange(Slide slide, SelectionRange range)
        {
            int minTick = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int maxTick = Math.Max(range.StartTick, range.StartTick + range.Duration);
            int minLane = Math.Min(range.StartLaneIndex, range.StartLaneIndex + range.SelectedLanesCount);
            int maxLane = Math.Max(range.StartLaneIndex, range.StartLaneIndex + range.SelectedLanesCount);
            if (slide.StepNotes.Count == 0) return false;
            if (slide.StartTick < minTick || GetEndTick(slide) > maxTick) return false;

            bool Within(int lane, int width) => lane >= minLane && lane + width <= maxLane;
            return Within(slide.StartLaneIndex, slide.StartWidth)
                && slide.StepNotes.Where(p => !p.IsCurve).All(p => Within(p.LaneIndex, p.Width));
        }
    }
}
