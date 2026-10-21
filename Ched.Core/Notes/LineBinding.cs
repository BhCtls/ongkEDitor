using System;
using System.Collections.Generic;
using System.Linq;

namespace Ched.Core.Notes
{
    /// <summary>
    /// Chip / Long 可以绑定的“线的宿主”：Slide、PATTERN(段落 HOLD)、Line。
    /// 线用 <see cref="LineKind"/>（颜色/边界）加序号（同色线从左到右的第几条，从 0 起）指定。
    /// </summary>
    public interface ILineHost
    {
        /// <summary>宿主的起始 tick。绑定音符的时间以它为基准保存，宿主移动时音符随之移动。</summary>
        int StartTick { get; }

        /// <summary>
        /// 取得指定线在 tick 处的横向位置（lane 坐标系，0 = 第 0 lane 左边界，可为小数）。
        /// 宿主没有这条线，或 tick 不在宿主的时间范围内时返回 false。
        /// </summary>
        bool TryGetLinePosition(LineKind kind, int ordinal, int tick, out float position);

        /// <summary>宿主的线发生转折的 tick（升序，含起点终点）。</summary>
        IEnumerable<int> GetLineBreakTicks();
    }

    /// <summary>
    /// 绑定音符的状态快照（宿主、线、相对宿主起点的 tick 偏移），用于撤销/重做。
    /// </summary>
    public sealed class LineBoundState
    {
        public ILineHost Host { get; }
        public LineKind Color { get; }
        public int Ordinal { get; }
        public int StartOffset { get; }
        public int EndOffset { get; }

        public LineBoundState(ILineHost host, LineKind color, int ordinal, int startOffset, int endOffset)
        {
            Host = host;
            Color = color;
            Ordinal = ordinal;
            StartOffset = startOffset;
            EndOffset = endOffset;
        }

        public bool SameAs(LineBoundState other)
        {
            return other != null && Host == other.Host && Color == other.Color && Ordinal == other.Ordinal
                && StartOffset == other.StartOffset && EndOffset == other.EndOffset;
        }
    }

    /// <summary>
    /// 绑定在线上的音符的共同基类。时间以“相对宿主起点的偏移”保存。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public abstract class LineBoundNote
    {
        [Newtonsoft.Json.JsonProperty]
        private ILineHost host;
        [Newtonsoft.Json.JsonProperty]
        private LineKind color;
        [Newtonsoft.Json.JsonProperty]
        private int ordinal;
        [Newtonsoft.Json.JsonProperty]
        private bool isEx;

        /// <summary>绑定的宿主（Slide / PATTERN HOLD / Line）。</summary>
        public ILineHost Host { get { return host; } }

        /// <summary>绑定的线：红/绿/蓝线，或左右边界（墙）。</summary>
        public LineKind Color { get { return color; } }

        /// <summary>
        /// 是否 EX 化。CHIP 导出为 XTP，LONG 导出为 XHD；用 EX 工具点击音符本体切换。
        /// </summary>
        public bool IsEx
        {
            get { return isEx; }
            set { isEx = value; }
        }

        /// <summary>同色线中的序号（5k/6k 的 PATTERN 有多条同色线）。</summary>
        public int Ordinal { get { return ordinal; } }

        /// <summary>是否绑定在边界（墙）上。边界上的音符以梯形绘制。</summary>
        public bool IsSide { get { return color == LineKind.LeftSide || color == LineKind.RightSide; } }

        protected int HostStartTick { get { return host == null ? 0 : host.StartTick; } }

        /// <summary>
        /// 改绑到另一条线。音符的绝对 tick 保持不变。
        /// </summary>
        public void Bind(ILineHost newHost, LineKind newColor, int newOrdinal)
        {
            int delta = HostStartTick - (newHost == null ? 0 : newHost.StartTick);
            host = newHost;
            color = newColor;
            ordinal = Math.Max(0, newOrdinal);
            ShiftOffsets(delta);
        }

        public bool TryGetPosition(int tick, out float position)
        {
            position = 0;
            return host != null && host.TryGetLinePosition(color, ordinal, tick, out position);
        }

        public LineBoundState CaptureState()
        {
            return new LineBoundState(host, color, ordinal, StartOffset, EndOffset);
        }

        public void RestoreState(LineBoundState state)
        {
            host = state.Host;
            color = state.Color;
            ordinal = state.Ordinal;
            StartOffset = state.StartOffset;
            EndOffset = state.EndOffset;
        }

        /// <summary>按比例缩放 tick 偏移（TicksPerBeat 变化时）。</summary>
        public abstract void ScaleTicks(double factor);

        protected abstract int StartOffset { get; set; }
        protected abstract int EndOffset { get; set; }
        protected abstract void ShiftOffsets(int delta);
    }

    /// <summary>
    /// 绑定在线上的点状音符（chip）。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class LineChip : LineBoundNote
    {
        [Newtonsoft.Json.JsonProperty]
        private int tickOffset;

        /// <summary>绝对 tick（= 宿主起点 + 偏移）。</summary>
        public int Tick
        {
            get { return HostStartTick + tickOffset; }
            set { tickOffset = Math.Max(0, value) - HostStartTick; }
        }

        protected override int StartOffset
        {
            get { return tickOffset; }
            set { tickOffset = value; }
        }

        protected override int EndOffset
        {
            get { return tickOffset; }
            set { tickOffset = value; }
        }

        protected override void ShiftOffsets(int delta)
        {
            tickOffset += delta;
        }

        public override void ScaleTicks(double factor)
        {
            tickOffset = (int)(tickOffset * factor);
        }

        public LineChip()
        {
        }

        public LineChip(ILineHost host, LineKind color, int ordinal, int tick)
        {
            Bind(host, color, ordinal);
            Tick = tick;
        }
    }

    /// <summary>
    /// 绑定在线上的区间音符（long），沿线从 StartTick 延伸到 EndTick。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class LineLong : LineBoundNote, ILongNote
    {
        [Newtonsoft.Json.JsonProperty]
        private int startOffset;
        [Newtonsoft.Json.JsonProperty]
        private int endOffset = 1;

        /// <summary>绝对起始 tick。</summary>
        public int StartTick
        {
            get { return HostStartTick + startOffset; }
            set { startOffset = Math.Max(0, value) - HostStartTick; }
        }

        /// <summary>绝对结束 tick。</summary>
        public int EndTick
        {
            get { return HostStartTick + endOffset; }
            set { endOffset = value - HostStartTick; }
        }

        protected override int StartOffset
        {
            get { return startOffset; }
            set { startOffset = value; }
        }

        protected override int EndOffset
        {
            get { return endOffset; }
            set { endOffset = value; }
        }

        protected override void ShiftOffsets(int delta)
        {
            startOffset += delta;
            endOffset += delta;
        }

        public override void ScaleTicks(double factor)
        {
            int start = (int)(startOffset * factor);
            endOffset = Math.Max(start + 1, (int)(endOffset * factor));
            startOffset = start;
        }

        public int GetDuration()
        {
            return Math.Max(0, endOffset - startOffset);
        }

        public LineLong()
        {
        }

        public LineLong(ILineHost host, LineKind color, int ordinal, int startTick, int endTick)
        {
            Bind(host, color, ordinal);
            StartTick = startTick;
            EndTick = endTick;
        }
    }

    /// <summary>
    /// 线的引用（宿主 + 颜色 + 序号）。
    /// </summary>
    public struct LineRef
    {
        public ILineHost Host;
        public LineKind Color;
        public int Ordinal;

        public LineRef(ILineHost host, LineKind color, int ordinal)
        {
            Host = host;
            Color = color;
            Ordinal = ordinal;
        }
    }

    public static class LineHostHelper
    {
        private static readonly LineKind[] BindableKinds = { LineKind.LeftSide, LineKind.Red, LineKind.Green, LineKind.Blue, LineKind.RightSide };

        /// <summary>同色线最多几条（6key PATTERN 为 2）。</summary>
        private const int MaxOrdinal = 4;

        /// <summary>
        /// 宿主在 tick 处存在的所有线及其位置。
        /// </summary>
        public static IEnumerable<KeyValuePair<LineRef, float>> GetLinesAt(ILineHost host, int tick)
        {
            foreach (var kind in BindableKinds)
            {
                for (int ordinal = 0; ordinal < MaxOrdinal; ordinal++)
                {
                    float pos;
                    if (!host.TryGetLinePosition(kind, ordinal, tick, out pos)) break;
                    yield return new KeyValuePair<LineRef, float>(new LineRef(host, kind, ordinal), pos);
                }
            }
        }

        /// <summary>
        /// 在多个宿主中找出 tick 处离 lane 坐标 x 最近的线（距离不超过 maxDistance lane）。
        /// </summary>
        public static bool TryFindNearestLine(IEnumerable<ILineHost> hosts, int tick, float x, float maxDistance, out LineRef line)
        {
            line = default(LineRef);
            float best = maxDistance;
            bool found = false;
            foreach (var host in hosts)
            {
                foreach (var candidate in GetLinesAt(host, tick))
                {
                    float d = Math.Abs(candidate.Value - x);
                    if (d > best) continue;
                    best = d;
                    line = candidate.Key;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>在按 tick 升序的 (tick, a, b) 折线上线性插值。</summary>
        internal static bool Interpolate(IList<Tuple<int, float, float>> points, int tick, out float a, out float b)
        {
            a = b = 0;
            if (points.Count == 0 || tick < points[0].Item1 || tick > points[points.Count - 1].Item1) return false;
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i].Item1 == tick)
                {
                    a = points[i].Item2;
                    b = points[i].Item3;
                    return true;
                }
                if (i + 1 < points.Count && points[i].Item1 < tick && tick < points[i + 1].Item1)
                {
                    float t = (tick - points[i].Item1) / (float)(points[i + 1].Item1 - points[i].Item1);
                    a = points[i].Item2 + (points[i + 1].Item2 - points[i].Item2) * t;
                    b = points[i].Item3 + (points[i + 1].Item3 - points[i].Item3) * t;
                    return true;
                }
            }
            return false;
        }
    }
}
