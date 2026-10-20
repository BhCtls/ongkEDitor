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

        internal List<Tuple<ILineHost, LineKind, int>> Keys { get; } = new List<Tuple<ILineHost, LineKind, int>>();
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
    /// 曲线 / Fit 的 Slide 应当在调用前已经烘焙（它们不能作为线的宿主）。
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

        public static LaneFlattenResult Flatten(NoteCollection notes)
        {
            var result = new LaneFlattenResult();
            var pieces = new List<Piece>();

            // Slide
            foreach (var slide in notes.Slides)
            {
                if (slide.StepNotes.Count == 0) continue;
                if (slide.IsBindingDisabled)
                {
                    result.Warnings.Add(string.Format("曲线 / Fit 的 SLIDE 没有被烘焙，已忽略（tick {0}）", slide.StartTick));
                    continue;
                }
                var kinds = slide.Variant != SlideVariant.Normal
                    ? new[] { LineKind.LeftSide, LineKind.RightSide }
                    : new[] { LineKind.Red, LineKind.Green, LineKind.Blue };
                foreach (var kind in kinds)
                    AddHostLine(pieces, slide, kind, 0);
            }

            // PATTERN HOLD（Ongeki Check 没有替换的，例如 4key）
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
                    piece.Brightness = 1;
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

        /// <summary>
        /// 同类型的折线 A 的终点恰好是折线 B 的起点，且双方在该点上都是唯一的，就把 B 接到 A 后面。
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
                    var followers = pieces.Where(p => p != a && p.Type == a.Type && Same(p.Points[0], end)).ToList();
                    if (followers.Count != 1) continue;
                    var b = followers[0];
                    // 起点相同的其他折线、终点相同的其他折线都会让对应关系含混
                    bool otherEnds = pieces.Any(p => p != a && p != b && p.Type == a.Type && Same(p.Points[p.Points.Count - 1], end));
                    bool otherStarts = pieces.Any(p => p != a && p != b && p.Type == a.Type && Same(p.Points[0], b.Points[0]));
                    if (otherEnds || otherStarts) continue;

                    a.Points.AddRange(b.Points.Skip(1));
                    a.Keys.AddRange(b.Keys);
                    pieces.Remove(b);
                    merged = true;
                    break;
                }
            }
        }
    }
}
