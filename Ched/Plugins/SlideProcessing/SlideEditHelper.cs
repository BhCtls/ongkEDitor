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

        /// <summary>把 slide 的 exside 区间裁剪到 [fromTick, toTick]，完全落在外面的区间删除。</summary>
        public static void ClipExSide(Slide slide, int fromTick, int toTick)
        {
            MapExSide(slide, r =>
            {
                int start = Math.Max(r.StartTick, fromTick);
                int end = Math.Min(r.EndTick, toTick);
                return start < end ? new ExSideRange(start, end) : null;
            });
        }

        /// <summary>把 from 的 exside 区间（绝对 tick）合并到 to 上（合并 / 连接 Slide 时）。</summary>
        public static void MergeExSide(Slide from, Slide to)
        {
            foreach (var side in Walls)
            {
                foreach (var r in from.GetExSideRanges(side))
                {
                    if (!ExSideHelper.Contains(to.GetExSideRanges(side), r.StartTick, r.EndTick))
                        to.ToggleExSide(side, r.StartTick, r.EndTick);
                }
            }
        }

        /// <summary>逐个变换 slide 的 exside 区间；map 返回 null 表示删除该区间。</summary>
        public static void MapExSide(Slide slide, Func<ExSideRange, ExSideRange> map)
        {
            foreach (var side in Walls)
            {
                var ranges = slide.GetExSideRanges(side).ToList();
                if (ranges.Count == 0) continue;
                // Toggle 是自身的逆操作：先把旧区间逐个移除，再加回变换后的区间
                foreach (var r in ranges) slide.ToggleExSide(side, r.StartTick, r.EndTick);
                foreach (var mapped in ranges.Select(map).Where(p => p != null))
                {
                    if (!ExSideHelper.Contains(slide.GetExSideRanges(side), mapped.StartTick, mapped.EndTick))
                        slide.ToggleExSide(side, mapped.StartTick, mapped.EndTick);
                }
            }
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
