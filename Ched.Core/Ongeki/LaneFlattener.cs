using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

using Ched.Core.Notes;

namespace Ched.Core.Ongeki
{
    /// <summary>OGKR 的轨道种类。数值与 OngekiFumenEditor 的 LaneType 一致（写出时按数值从大到小排序）。</summary>
    public enum FlatLaneType
    {
        WallRight = -1,
        Center = 0,
        WallLeft = 1,
        Left = 2,
        Right = 3,
        Colorful = 4
    }

    /// <summary>压平后的一条轨道：一条折线（tick, lane 位置）。</summary>
    public class FlatLane
    {
        public int RecordId { get; internal set; }
        public FlatLaneType Type { get; internal set; }
        public int ColorId { get; internal set; }
        public int Brightness { get; internal set; }
        public List<LinePoint> Points { get; } = new List<LinePoint>();

        /// <summary>保留曲线时：段终点的 tick → 该段的贝塞尔控制点（tick, lane 位置）。没有控制点的段是直线。</summary>
        public Dictionary<int, LinePoint> Controls { get; } = new Dictionary<int, LinePoint>();

        internal List<Tuple<ILineHost, LineKind, int>> Keys { get; } = new List<Tuple<ILineHost, LineKind, int>>();
    }

    /// <summary>保留曲线时一条线上的节点：位置、所在 Slide 节点的宽度，以及以它为终点的那一段的控制点（直线段为 null）。</summary>
    public struct CurveNode
    {
        public int Tick;
        public float Position;
        public int Width;
        public LinePoint? Control;
    }

    public class LaneFlattenResult
    {
        private readonly Dictionary<Tuple<ILineHost, LineKind, int>, FlatLane> map = new Dictionary<Tuple<ILineHost, LineKind, int>, FlatLane>();

        /// <summary>按写出顺序排列的轨道（类型数值从大到小，其次按 RecordId）。</summary>
        public List<FlatLane> Lanes { get; } = new List<FlatLane>();

        public List<string> Warnings { get; } = new List<string>();

        internal void Register(Tuple<ILineHost, LineKind, int> key, FlatLane lane)
        {
            map[key] = lane;
        }

        /// <summary>宿主上的某条线被合并进了哪条轨道。</summary>
        public bool TryGetLane(ILineHost host, LineKind kind, int ordinal, out FlatLane lane)
        {
            return map.TryGetValue(Tuple.Create(host, kind, ordinal), out lane);
        }
    }

    /// <summary>
    /// 把谱面里所有“线的来源”（Slide / PATTERN HOLD / Line / Crush）压平成折线，并把首尾相接的同种线合并成一条轨道。
    /// Fit 的 Slide 应当在调用前已经烘焙（它不能作为线的宿主）；未烘焙的曲线 Slide 按烘焙后的折线压平。
    /// </summary>
    public static class LaneFlattener
    {
        private const float Epsilon = 1e-3f;
        private const int MaxOrdinal = 4;

        private class Piece
        {
            public FlatLaneType Type;
            public int ColorId;
            public int Brightness;
            public List<LinePoint> Points = new List<LinePoint>();
            public Dictionary<int, LinePoint> Controls = new Dictionary<int, LinePoint>();
            public List<Tuple<ILineHost, LineKind, int>> Keys = new List<Tuple<ILineHost, LineKind, int>>();
        }

        private static FlatLaneType ToType(LineKind kind)
        {
            switch (kind)
            {
                case LineKind.LeftSide: return FlatLaneType.WallLeft;
                case LineKind.RightSide: return FlatLaneType.WallRight;
                case LineKind.Red: return FlatLaneType.Left;
                case LineKind.Green: return FlatLaneType.Center;
                case LineKind.Blue: return FlatLaneType.Right;
                default: return FlatLaneType.Colorful;
            }
        }

        /// <param name="keepCurves">
        /// 为 true 时（OngekiFumenEditor 格式）未烘焙的曲线 Slide 只写非曲线节点，并给能用一个控制点精确表示的段记下控制点（<see cref="FlatLane.Controls"/>）；
        /// 为 false 时曲线 Slide 按烘焙后的折线压平。
        /// </param>
        public static LaneFlattenResult Flatten(NoteCollection notes, bool keepCurves = false)
        {
            var result = new LaneFlattenResult();
            var pieces = new List<Piece>();
            int bakedSegments = 0;

            // Slide
            foreach (var slide in notes.Slides)
            {
                if (slide.StepNotes.Count == 0) continue;
                if (slide.IsBindingDisabled)
                {
                    result.Warnings.Add(string.Format("Fit 的 SLIDE 没有被烘焙，已忽略（tick {0}）", slide.StartTick));
                    continue;
                }
                if (slide.IsColorful)
                {
                    AddColorfulSlide(pieces, slide, keepCurves, ref bakedSegments);
                    continue;
                }
                // 缺少的颜色（MissingColor）不导出
                foreach (var kind in new[] { LineKind.LeftSide, LineKind.RightSide, LineKind.Red, LineKind.Green, LineKind.Blue }.Where(slide.HasLine))
                {
                    if (keepCurves && slide.HasCurveHandles)
                        AddCurvedSlideLine(pieces, slide, kind, ref bakedSegments);
                    else
                        AddHostLine(pieces, slide, kind, 0);
                }
            }
            if (bakedSegments > 0)
                result.Warnings.Add(string.Format("{0} 段曲线无法用一个控制点精确表示（前后节点宽度不同、一段内有多个控制点等），已按烘焙后的折线导出。", bakedSegments));

            // PATTERN HOLD（Ongeki Check 没有替换的）
            foreach (var hold in notes.Holds.Where(p => p.Variant != HoldVariant.Normal))
            {
                foreach (var kind in new[] { LineKind.LeftSide, LineKind.RightSide, LineKind.Red, LineKind.Green, LineKind.Blue })
                {
                    for (int ordinal = 0; ordinal < MaxOrdinal; ordinal++)
                    {
                        if (!AddHostLine(pieces, hold, kind, ordinal)) break;
                    }
                }
            }

            // Line
            foreach (var line in notes.Lines)
            {
                var piece = new Piece { Type = ToType(line.Kind) };
                if (line.Kind == LineKind.Other)
                {
                    piece.ColorId = OngekiColors.NearestColorId(line.OtherColor);
                    piece.Brightness = line.Brightness;
                }
                piece.Points.AddRange(line.GetPoints());
                piece.Keys.Add(Tuple.Create((ILineHost)line, line.Kind, 0));
                pieces.Add(piece);
            }

            // Crush → 彩色线（CrushLane 首尾相接的合并为一条）
            foreach (var crush in notes.Crushes)
                AddCrush(pieces, crush);

            // 太短的折线没有意义
            foreach (var piece in pieces.Where(p => p.Points.Count < 2).ToList())
            {
                if (piece.Keys.Count > 0)
                    result.Warnings.Add("有一条线不足两个点，已忽略。");
                pieces.Remove(piece);
            }

            Merge(pieces);

            // 编号：类型数值从大到小，类型内按起点 tick
            var ordered = pieces
                .OrderByDescending(p => (int)p.Type)
                .ThenBy(p => p.Points[0].Tick)
                .ThenBy(p => p.Points[0].Position)
                .ToList();
            int id = 1;
            foreach (var piece in ordered)
            {
                var lane = new FlatLane { RecordId = id++, Type = piece.Type, ColorId = piece.ColorId, Brightness = piece.Brightness };
                lane.Points.AddRange(piece.Points);
                foreach (var control in piece.Controls)
                    lane.Controls[control.Key] = control.Value;
                lane.Keys.AddRange(piece.Keys);
                result.Lanes.Add(lane);
                foreach (var key in piece.Keys)
                    result.Register(key, lane);
            }
            return result;
        }

        private static bool AddHostLine(List<Piece> pieces, ILineHost host, LineKind kind, int ordinal)
        {
            var piece = new Piece { Type = ToType(kind) };
            foreach (int tick in host.GetLineBreakTicks().Distinct().OrderBy(p => p))
            {
                float position;
                if (host.TryGetLinePosition(kind, ordinal, tick, out position))
                    piece.Points.Add(new LinePoint(tick, position));
            }
            if (piece.Points.Count < 2) return false;
            piece.Keys.Add(Tuple.Create(host, kind, ordinal));
            pieces.Add(piece);
            return true;
        }

        private static void AddCurvedSlideLine(List<Piece> pieces, Slide slide, LineKind kind, ref int bakedSegments)
        {
            int baked;
            var nodes = GetCurveNodes(slide, kind, out baked);
            bakedSegments += baked;
            if (nodes.Count < 2) return;
            var piece = new Piece { Type = ToType(kind) };
            foreach (var node in nodes)
            {
                piece.Points.Add(new LinePoint(node.Tick, node.Position));
                if (node.Control.HasValue) piece.Controls[node.Tick] = node.Control.Value;
            }
            piece.Keys.Add(Tuple.Create((ILineHost)slide, kind, 0));
            pieces.Add(piece);
        }

        /// <summary>
        /// 彩色线 Slide：中心线写成 CLS。预设颜色一条，自定义颜色按 R / G / B 拆成至多三条重合的线（见 <see cref="OngekiColors.GetExportLanes"/>）。
        /// 宿主键为 (slide, Other, 第几条)。
        /// </summary>
        private static void AddColorfulSlide(List<Piece> pieces, Slide slide, bool keepCurves, ref int bakedSegments)
        {
            var points = new List<LinePoint>();
            var controls = new Dictionary<int, LinePoint>();
            if (keepCurves && slide.HasCurveHandles)
            {
                int baked;
                foreach (var node in GetCurveNodes(slide, LineKind.Green, out baked))
                {
                    points.Add(new LinePoint(node.Tick, node.Position));
                    if (node.Control.HasValue) controls[node.Tick] = node.Control.Value;
                }
                bakedSegments += baked;
            }
            else
            {
                foreach (int tick in slide.GetLineBreakTicks().Distinct().OrderBy(p => p))
                {
                    float position;
                    if (slide.TryGetCenterPosition(tick, out position))
                        points.Add(new LinePoint(tick, position));
                }
            }
            if (points.Count < 2) return;

            var lanes = slide.GetColorfulExportLanes();
            for (int i = 0; i < lanes.Count; i++)
            {
                var piece = new Piece { Type = FlatLaneType.Colorful, ColorId = lanes[i].Item1, Brightness = lanes[i].Item2 };
                piece.Points.AddRange(points);
                foreach (var control in controls)
                    piece.Controls[control.Key] = control.Value;
                piece.Keys.Add(Tuple.Create((ILineHost)slide, LineKind.Other, i));
                pieces.Add(piece);
            }
        }

        /// <summary>
        /// 保留曲线时 slide 上 kind 这条线的节点：起点与非曲线节点（可见与否均可），按 tick 升序。
        /// 两个节点之间的曲线控制点能用一个贝塞尔控制点精确表示时记在段终点上（<see cref="CurveNode.Control"/>）；
        /// 不能时（前后节点宽度不同、一段内有多个控制点等）插入烘焙后的折线点，并计入 bakedSegments。
        /// RGB 手柄：弯曲这条线的手柄就是控制点（红 = 手柄左缘、绿 = 中心、蓝 = 右缘；场地左墙按红、右墙按蓝），不弯曲时为直线。
        /// kind 为 Green 时就是 Slide 的水平中心（激光也用它）。
        /// </summary>
        public static List<CurveNode> GetCurveNodes(Slide slide, LineKind kind, out int bakedSegments)
        {
            bakedSegments = 0;
            var nodes = new List<CurveNode> { CreateNode(slide.StartTick, kind, slide.StartLaneIndex, slide.StartWidth, null) };
            var baked = slide.GetBakedSteps();
            Slide.TapBase prev = slide.StartNote;
            var handles = new List<Slide.StepTap>();
            foreach (var step in slide.StepNotes.OrderBy(p => p.TickOffset))
            {
                // 与 BakeCurves 相同：控制点属于它前后最近的两个非曲线节点之间的那一段
                if (step.IsCurve)
                {
                    handles.Add(step);
                    continue;
                }
                LinePoint? control = null;
                bool exact;
                var rgb = handles.Where(p => SlideCurveTypes.IsRgb(p.CurveType)).ToList();
                if (rgb.Count > 0 && (slide.Variant == SlideVariant.Normal || slide.IsField))
                {
                    // RGB 手柄（与 BakeRgbStrands / BakeFieldRgbSegment 相同）：这一段只看 RGB 手柄，
                    // 弯曲这条线的手柄就是它的控制点（手柄矩形上这条线的位置），没有就是直线；多于一个时按烘焙后的折线
                    var active = rgb.Where(p => SlideCurveTypes.Bends(p.CurveType, kind)).ToList();
                    exact = active.Count <= 1;
                    if (active.Count == 1)
                        control = new LinePoint(active[0].Tick, LinePosition(kind, active[0].LaneIndex, active[0].Width));
                }
                else
                {
                    exact = handles.Count == 0 || (handles.Count == 1 && TryGetControl(kind, prev, step, handles[0], out control));
                }
                if (!exact)
                {
                    bakedSegments++;
                    // 红绿蓝各自弯曲的普通 Slide 按这种颜色的单色 Slide 取折线
                    Slide strand;
                    var source = slide.IsRgbSplit && slide.GetRgbStrands().TryGetValue(kind, out strand)
                        ? (IEnumerable<Slide.StepTap>)strand.StepNotes
                        : baked;
                    foreach (var p in source.Where(p => p.Tick > prev.Tick && p.Tick < step.Tick))
                        nodes.Add(CreateNode(p.Tick, kind, p.LaneIndex, p.Width, null));
                }
                nodes.Add(CreateNode(step.Tick, kind, step.LaneIndex, step.Width, control));
                prev = step;
                handles.Clear();
            }
            return nodes;
        }

        private static CurveNode CreateNode(int tick, LineKind kind, int laneIndex, int width, LinePoint? control)
        {
            return new CurveNode { Tick = tick, Position = LinePosition(kind, laneIndex, width), Width = width, Control = control };
        }

        /// <summary>Slide 上 kind 这条线的横向位置：红 / 左墙在左缘，蓝 / 右墙在右缘，绿在中心。</summary>
        private static float LinePosition(LineKind kind, float laneIndex, float width)
        {
            if (kind == LineKind.Red || kind == LineKind.LeftSide) return laneIndex;
            if (kind == LineKind.Blue || kind == LineKind.RightSide) return laneIndex + width;
            return laneIndex + width / 2f;
        }

        /// <summary>
        /// prev 与 next 之间只有一个控制点 handle 时，kind 这条线能否写成一个贝塞尔控制点（与 BakeCurves 的结果一致）。
        /// 能时返回 true，control 为控制点（这条线在这一段是直线时为 null）。
        /// </summary>
        private static bool TryGetControl(LineKind kind, Slide.TapBase prev, Slide.TapBase next, Slide.StepTap handle, out LinePoint? control)
        {
            control = null;
            bool isLeft = kind == LineKind.Red || kind == LineKind.LeftSide;
            bool isRight = kind == LineKind.Blue || kind == LineKind.RightSide;
            if (SlideCurveTypes.IsRgb(handle.CurveType))
            {
                // 激光 / 彩色线上的 RGB 手柄烘焙时当作直线
                return true;
            }
            switch (handle.CurveType)
            {
                case SlideCurveType.Symmetry:
                    // 右缘 = 2 × 轴 − 左缘，轴为前后节点中心的平均（见 Slide.BakeCurves）：
                    // 前后节点中心相同时，蓝线是左缘曲线的镜像，绿线在中心不动
                    int axis2 = 2 * prev.LaneIndex + prev.Width;
                    if (2 * next.LaneIndex + next.Width != axis2) return false;
                    if (isLeft) control = new LinePoint(handle.Tick, handle.LaneIndex);
                    else if (isRight) control = new LinePoint(handle.Tick, axis2 - handle.LaneIndex);
                    return true;

                case SlideCurveType.Stair:
                    // 台阶不是贝塞尔，按烘焙后的折线导出
                    return false;

                default:
                    // Curve / Function：左缘按贝塞尔、宽度固定为前一节点的宽度，所以前后宽度相同时三条线都是平移的同一条曲线
                    if (prev.Width != next.Width) return false;
                    control = new LinePoint(handle.Tick, LinePosition(kind, handle.LaneIndex, prev.Width));
                    return true;
            }
        }

        private static void AddCrush(List<Piece> pieces, Crush crush)
        {
            Piece current = null;
            foreach (var lane in crush.CrushLanes.OrderBy(p => p.StartTick))
            {
                float startPos = lane.StartLaneIndex + lane.StartWidth / 2f;
                float endPos = lane.EndLaneIndex + lane.EndWidth / 2f;
                var last = current == null ? default(LinePoint) : current.Points[current.Points.Count - 1];
                bool continues = current != null && last.Tick == lane.StartTick && Math.Abs(last.Position - startPos) < Epsilon;
                if (!continues)
                {
                    if (current != null) pieces.Add(current);
                    current = new Piece
                    {
                        Type = FlatLaneType.Colorful,
                        ColorId = OngekiColors.NearestColorId(lane.LaneColor),
                        Brightness = Math.Max(0, Math.Min(255, lane.StartWidth))
                    };
                    current.Points.Add(new LinePoint(lane.StartTick, startPos));
                }
                if (lane.EndTick > lane.StartTick)
                    current.Points.Add(new LinePoint(lane.EndTick, endPos));
            }
            if (current != null) pieces.Add(current);
        }

        private static bool Same(LinePoint a, LinePoint b)
        {
            return a.Tick == b.Tick && Math.Abs(a.Position - b.Position) < Epsilon;
        }

        /// <summary>同一种线：类型相同，彩色线还要颜色与亮度都相同。</summary>
        private static bool SameKind(Piece a, Piece b)
        {
            return a.Type == b.Type && (a.Type != FlatLaneType.Colorful || (a.ColorId == b.ColorId && a.Brightness == b.Brightness));
        }

        /// <summary>
        /// 同一种线的折线 A 的终点恰好是折线 B 的起点，且双方在该点上都是唯一的，就把 B 接到 A 后面。
        /// </summary>
        private static void Merge(List<Piece> pieces)
        {
            bool merged = true;
            while (merged)
            {
                merged = false;
                foreach (var a in pieces)
                {
                    var end = a.Points[a.Points.Count - 1];
                    var followers = pieces.Where(p => p != a && SameKind(p, a) && Same(p.Points[0], end)).ToList();
                    if (followers.Count != 1) continue;
                    var b = followers[0];
                    // 起点相同的其他折线、终点相同的其他折线都会让对应关系含混
                    bool otherEnds = pieces.Any(p => p != a && p != b && SameKind(p, a) && Same(p.Points[p.Points.Count - 1], end));
                    bool otherStarts = pieces.Any(p => p != a && p != b && SameKind(p, a) && Same(p.Points[0], b.Points[0]));
                    if (otherEnds || otherStarts) continue;

                    a.Points.AddRange(b.Points.Skip(1));
                    foreach (var control in b.Controls)
                        a.Controls[control.Key] = control.Value;
                    a.Keys.AddRange(b.Keys);
                    pieces.Remove(b);
                    merged = true;
                    break;
                }
            }
        }
    }
}
