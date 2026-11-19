using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Ched.Core.Notes
{
    /// <summary>
    /// 屎山。目前用来导入ogkr。
    /// </summary>
    public enum LineKind
    {
        /// <summary>场地左侧边界（粉色）。</summary>
        LeftSide = 0,
        /// <summary>场地右侧边界（紫色）。</summary>
        RightSide = 1,
        Red = 2,
        Green = 3,
        Blue = 4,
        /// <summary>自定义颜色（见 <see cref="Line.OtherColor"/>）。</summary>
        Other = 5
    }

    /// <summary>
    /// Line 的中继点（相对起点的偏移）。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class LineStep
    {
        [Newtonsoft.Json.JsonProperty]
        private int tickOffset = 1;
        [Newtonsoft.Json.JsonProperty]
        private float positionOffset;

        /// <summary>相对起点的 tick 偏移量（必须为正数）。</summary>
        public int TickOffset
        {
            get { return tickOffset; }
            set
            {
                if (value <= 0) throw new ArgumentOutOfRangeException("value", "value must be positive.");
                tickOffset = value;
            }
        }

        /// <summary>相对起点位置的横向偏移（单位：lane，可为小数）。</summary>
        public float PositionOffset
        {
            get { return positionOffset; }
            set { positionOffset = value; }
        }
    }

    public struct LinePoint
    {
        public int Tick;
        public float Position;
        public LinePoint(int tick, float position) { Tick = tick; Position = position; }
    }

    /// <summary>
    /// 一条竖直线（场地边界、红/绿/蓝线等）。有中继点，可以斜走。
    /// Position 为 lane 坐标系下的横向位置（0 = 第 0 lane 的左边界，可为小数）。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class Line : ILongNote, ILineHost
    {
        [Newtonsoft.Json.JsonProperty]
        private int startTick;
        [Newtonsoft.Json.JsonProperty]
        private float position;
        [Newtonsoft.Json.JsonProperty]
        private LineKind kind;
        [Newtonsoft.Json.JsonProperty]
        private int otherColorArgb = Color.White.ToArgb();
        [Newtonsoft.Json.JsonProperty]
        private int brightness = DefaultBrightness;
        [Newtonsoft.Json.JsonProperty]
        private List<LineStep> steps = new List<LineStep>();

        public int StartTick
        {
            get { return startTick; }
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException("value", "value must not be negative.");
                startTick = value;
            }
        }

        public float Position
        {
            get { return position; }
            set { position = value; }
        }

        public LineKind Kind
        {
            get { return kind; }
            set { kind = value; }
        }

        /// <summary>
        /// <see cref="LineKind.Other"/> 时使用的颜色。
        /// </summary>
        public Color OtherColor
        {
            get { return Color.FromArgb(otherColorArgb); }
            set { otherColorArgb = value.ToArgb(); }
        }

        /// <summary>彩色线（<see cref="LineKind.Other"/>）亮度的默认值（旧谱面没有该字段时也取此值，与以前导出的 1 相同）。</summary>
        public const int DefaultBrightness = 1;

        /// <summary>
        /// 彩色线（<see cref="LineKind.Other"/>）的亮度，导出为 CLS 的 brightness 列。其他种类不使用。
        /// </summary>
        public int Brightness
        {
            get { return brightness; }
            set { brightness = value; }
        }

        public List<LineStep> Steps { get { return steps; } }

        public int GetDuration()
        {
            return steps.Count == 0 ? 0 : steps.Max(p => p.TickOffset);
        }

        /// <summary>
        /// Line 自身就是一条线：只有与自己种类相同的线（序号 0）。
        /// 彩色线（<see cref="LineKind.Other"/>）不能绑定 CHIP / LONG（游戏的 CLS 不承载音符），总是返回 false。
        /// </summary>
        public bool TryGetLinePosition(LineKind kind, int ordinal, int tick, out float position)
        {
            position = 0;
            if (Kind == LineKind.Other) return false;
            if (kind != Kind || ordinal != 0) return false;
            float pos, unused;
            if (!LineHostHelper.Interpolate(GetPoints().Select(p => Tuple.Create(p.Tick, p.Position, 0f)).ToList(), tick, out pos, out unused)) return false;
            position = pos;
            return true;
        }

        public IEnumerable<int> GetLineBreakTicks()
        {
            return GetPoints().Select(p => p.Tick);
        }

        /// <summary>
        /// 左右镜像（以游戏区 0〜LanesCount 的中心为轴）。只改变几何位置，种类不变。
        /// </summary>
        public void Flip()
        {
            position = Constants.LanesCount - position;
            foreach (var step in steps)
                step.PositionOffset = -step.PositionOffset;
        }

        /// <summary>
        /// 按时间顺序返回路径上的所有点（含起点）。
        /// </summary>
        public IEnumerable<LinePoint> GetPoints()
        {
            yield return new LinePoint(StartTick, Position);
            foreach (var step in steps.OrderBy(p => p.TickOffset))
                yield return new LinePoint(StartTick + step.TickOffset, Position + step.PositionOffset);
        }
    }
}
