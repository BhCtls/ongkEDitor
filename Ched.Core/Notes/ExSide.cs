using System;
using System.Collections.Generic;
using System.Linq;

namespace Ched.Core.Notes
{
    /// <summary>
    /// 墙壁被标记为 exside（导出为 LBK）的一段时间区间，覆盖 [StartTick, EndTick]（绝对 tick）。
    /// 宿主内部以 <see cref="ExSideSpan"/>（相对宿主起点）保存，这里只是取出/写入时的值。
    /// </summary>
    public class ExSideRange
    {
        public int StartTick { get; }
        public int EndTick { get; }

        public ExSideRange(int startTick, int endTick)
        {
            StartTick = startTick;
            EndTick = endTick;
        }
    }

    /// <summary>
    /// 宿主内保存的 exside 区间：相对宿主 StartTick 的偏移，与 CHIP / LONG 一样随宿主移动、粘贴。
    /// v2.3 以前以绝对 tick（startTick / endTick）保存，读入后由宿主换算（<see cref="ResolveLegacy"/>）。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class ExSideSpan
    {
        [Newtonsoft.Json.JsonProperty]
        private int startOffset;
        [Newtonsoft.Json.JsonProperty]
        private int endOffset;
        [Newtonsoft.Json.JsonProperty("startTick", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        private int? legacyStartTick;
        [Newtonsoft.Json.JsonProperty("endTick", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        private int? legacyEndTick;

        public int StartOffset { get { return startOffset; } }
        public int EndOffset { get { return endOffset; } }

        public ExSideSpan()
        {
        }

        public ExSideSpan(int startOffset, int endOffset)
        {
            this.startOffset = startOffset;
            this.endOffset = endOffset;
        }

        /// <summary>旧格式（绝对 tick）读入后换算成相对 hostStartTick 的偏移。</summary>
        public void ResolveLegacy(int hostStartTick)
        {
            if (legacyStartTick.HasValue && legacyEndTick.HasValue)
            {
                startOffset = legacyStartTick.Value - hostStartTick;
                endOffset = legacyEndTick.Value - hostStartTick;
            }
            legacyStartTick = null;
            legacyEndTick = null;
        }
    }

    /// <summary>
    /// 可以把自己的墙(LeftSide/RightSide)标记为 exside 的线宿主：场地 Slide 与 Pattern(变体 HOLD)。
    /// LINE 画的墙暂不支持。
    /// </summary>
    public interface IExSideHost : ILineHost
    {
        int StartTick { get; }

        /// <summary>EX 工具按段切换 exside 时的分段点（升序）。</summary>
        IEnumerable<int> GetExSideSegmentTicks();

        /// <summary>指定墙(LeftSide/RightSide)上标记为 exside 的区间（绝对 tick，按 StartTick 升序，互不重叠）。</summary>
        IReadOnlyList<ExSideRange> GetExSideRanges(LineKind side);

        /// <summary>用 ranges（绝对 tick）整体替换指定墙上的 exside 区间（会合并重叠、去掉空区间）。</summary>
        void SetExSideRanges(LineKind side, IEnumerable<ExSideRange> ranges);

        /// <summary>
        /// 切换 [startTick, endTick] 区间的 exside 状态：已被现有区间完全覆盖就挖掉这一段，否则并入。
        /// </summary>
        void ToggleExSide(LineKind side, int startTick, int endTick);
    }

    public static class ExSideHelper
    {
        public static readonly LineKind[] Walls = { LineKind.LeftSide, LineKind.RightSide };

        /// <summary>[startTick,endTick] 是否被 ranges 完全覆盖（即该段是否已是 exside）。</summary>
        public static bool Contains(IReadOnlyList<ExSideRange> ranges, int startTick, int endTick)
        {
            return Normalize(ranges).Any(p => p.StartTick <= startTick && p.EndTick >= endTick);
        }

        /// <summary>按 StartTick 排序，合并重叠或首尾相接的区间，去掉长度不为正的区间。</summary>
        public static List<ExSideRange> Normalize(IEnumerable<ExSideRange> ranges)
        {
            var result = new List<ExSideRange>();
            foreach (var r in ranges.Where(p => p.StartTick < p.EndTick).OrderBy(p => p.StartTick))
            {
                var last = result.Count > 0 ? result[result.Count - 1] : null;
                if (last != null && r.StartTick <= last.EndTick)
                    result[result.Count - 1] = new ExSideRange(last.StartTick, Math.Max(last.EndTick, r.EndTick));
                else
                    result.Add(r);
            }
            return result;
        }

        /// <summary>切换：[startTick,endTick] 已被完全覆盖就从 ranges 中挖掉，否则并入。</summary>
        public static List<ExSideRange> Toggle(IReadOnlyList<ExSideRange> ranges, int startTick, int endTick)
        {
            if (startTick >= endTick) return Normalize(ranges);
            if (Contains(ranges, startTick, endTick)) return Subtract(ranges, startTick, endTick);
            return Normalize(ranges.Concat(new[] { new ExSideRange(startTick, endTick) }));
        }

        /// <summary>从 ranges 中挖掉 [startTick,endTick]。</summary>
        public static List<ExSideRange> Subtract(IEnumerable<ExSideRange> ranges, int startTick, int endTick)
        {
            var result = new List<ExSideRange>();
            foreach (var r in ranges)
            {
                if (r.EndTick <= startTick || r.StartTick >= endTick)
                {
                    result.Add(r);
                    continue;
                }
                if (r.StartTick < startTick) result.Add(new ExSideRange(r.StartTick, startTick));
                if (r.EndTick > endTick) result.Add(new ExSideRange(endTick, r.EndTick));
            }
            return Normalize(result);
        }

        /// <summary>把 ranges 裁剪到 [fromTick, toTick]，完全落在外面的区间去掉。</summary>
        public static List<ExSideRange> Clip(IEnumerable<ExSideRange> ranges, int fromTick, int toTick)
        {
            return Normalize(ranges.Select(r => new ExSideRange(Math.Max(r.StartTick, fromTick), Math.Min(r.EndTick, toTick))));
        }

        /// <summary>保存的偏移区间 → 绝对 tick。</summary>
        public static IReadOnlyList<ExSideRange> ToRanges(IEnumerable<ExSideSpan> spans, int hostStartTick)
        {
            return spans.Select(p => new ExSideRange(hostStartTick + p.StartOffset, hostStartTick + p.EndOffset)).ToList();
        }

        /// <summary>绝对 tick → 保存用的偏移区间（合并重叠、去掉空区间）。</summary>
        public static List<ExSideSpan> ToSpans(IEnumerable<ExSideRange> ranges, int hostStartTick)
        {
            return Normalize(ranges).Select(p => new ExSideSpan(p.StartTick - hostStartTick, p.EndTick - hostStartTick)).ToList();
        }

        /// <summary>按比例整体缩放区间的 tick（TicksPerBeat 变化时）。须在宿主 StartTick 缩放之后调用：只缩放相对偏移。</summary>
        public static void ScaleTicks(IExSideHost host, double factor)
        {
            foreach (var side in Walls)
            {
                var ranges = host.GetExSideRanges(side);
                if (ranges.Count == 0) continue;
                int start = host.StartTick;
                host.SetExSideRanges(side, ranges.Select(r => new ExSideRange(
                    start + (int)((r.StartTick - start) * factor),
                    start + (int)((r.EndTick - start) * factor))).ToList());
            }
        }

        /// <summary>原样复制一份保存的区间列表（深拷贝 ExSideSpan）。</summary>
        public static List<ExSideSpan> Clone(IEnumerable<ExSideSpan> spans)
        {
            return spans.Select(p => new ExSideSpan(p.StartOffset, p.EndOffset)).ToList();
        }
    }
}
