using System;
using System.Collections.Generic;
using System.Linq;

namespace Ched.Core.Notes
{
    /// <summary>
    /// 墙壁被标记为 exside（导出为 LBK）的一段时间区间，覆盖 [StartTick, EndTick]。
    /// 以绝对 tick 保存，因此曲线烘焙(BakeCurves)等不触碰宿主自身字段的操作不会影响它。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class ExSideRange
    {
        [Newtonsoft.Json.JsonProperty]
        private int startTick;
        [Newtonsoft.Json.JsonProperty]
        private int endTick;

        public int StartTick { get { return startTick; } set { startTick = value; } }
        public int EndTick { get { return endTick; } set { endTick = value; } }

        public ExSideRange()
        {
        }

        public ExSideRange(int startTick, int endTick)
        {
            this.startTick = startTick;
            this.endTick = endTick;
        }
    }

    /// <summary>
    /// 可以把自己的墙(LeftSide/RightSide)标记为 exside 的线宿主：场地 Slide 与 Pattern(变体 HOLD)。
    /// LINE 画的墙暂不支持。
    /// </summary>
    public interface IExSideHost : ILineHost
    {
        /// <summary>指定墙(LeftSide/RightSide)上标记为 exside 的区间（按 StartTick 升序，互不重叠）。</summary>
        IReadOnlyList<ExSideRange> GetExSideRanges(LineKind side);

        /// <summary>
        /// 切换 [startTick, endTick] 区间的 exside 状态：与现有区间完全相同就移除，否则添加。
        /// </summary>
        void ToggleExSide(LineKind side, int startTick, int endTick);
    }

    public static class ExSideHelper
    {
        /// <summary>list 是否已经存在与 [startTick,endTick] 完全相同的区间（即该段是否已是 exside）。</summary>
        public static bool Contains(IReadOnlyList<ExSideRange> ranges, int startTick, int endTick)
        {
            return ranges.Any(p => p.StartTick == startTick && p.EndTick == endTick);
        }

        /// <summary>切换：存在与 [startTick,endTick] 完全相同的区间就移除，不存在就按 StartTick 顺序插入。</summary>
        public static void Toggle(List<ExSideRange> ranges, int startTick, int endTick)
        {
            int index = ranges.FindIndex(p => p.StartTick == startTick && p.EndTick == endTick);
            if (index >= 0)
            {
                ranges.RemoveAt(index);
                return;
            }
            int insertAt = ranges.FindIndex(p => p.StartTick > startTick);
            ranges.Insert(insertAt < 0 ? ranges.Count : insertAt, new ExSideRange(startTick, endTick));
        }

        /// <summary>按比例整体缩放区间的 tick（TicksPerBeat 变化时）。</summary>
        public static void ScaleTicks(IExSideHost host, double factor)
        {
            foreach (var side in new[] { LineKind.LeftSide, LineKind.RightSide })
            {
                var ranges = host.GetExSideRanges(side).ToList();
                if (ranges.Count == 0) continue;
                // Toggle 是自身的逆操作：先把旧区间（一定存在）逐个移除，再按缩放后的 tick 加回
                foreach (var r in ranges) host.ToggleExSide(side, r.StartTick, r.EndTick);
                foreach (var r in ranges) host.ToggleExSide(side, (int)(r.StartTick * factor), (int)(r.EndTick * factor));
            }
        }

        /// <summary>原样复制一份区间列表（深拷贝 ExSideRange）。</summary>
        public static List<ExSideRange> Clone(IReadOnlyList<ExSideRange> ranges)
        {
            return ranges.Select(p => new ExSideRange(p.StartTick, p.EndTick)).ToList();
        }
    }
}
