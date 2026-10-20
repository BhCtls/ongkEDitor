using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;
using Ched.Drawing;
using Ched.UI.Operations;

namespace Ched.UI
{
    /// <summary>
    /// 谱面纵条图（Ched-Image）导出。
    /// 把 Ched 内打开的 <see cref="Score"/> 渲染成一张 PNG：
    /// 横向 = 16 游戏 lane，纵向 = 时间推进；每 <see cref="Options.BarsPerColumn"/> 小节
    /// （默认 8 小节，对应“384*8 tick / 1920*8 tick”）换到下一小节的起点，向右追加一列再纵向渲染。
    ///
    /// 平面渲染复用 <see cref="NoteView.OnPaint"/> 的既有绘制（Slide 曲线 / Crush / AirSlide /
    /// AIR / SLA 等），通过一个离屏临时 <see cref="NoteView"/> 按列调用
    /// <see cref="System.Windows.Forms.Control.DrawToBitmap"/> 离屏绘制。
    /// 透视模式以相同坐标变换绘制带高度的 CRUSH / AIR-SLIDE。
    /// </summary>
    public static class ChartImageExporter
    {
        /// <summary>渲染参数。</summary>
        public class Options
        {
            /// <summary>使用 MarisaBot a48a001 风格的独立渲染器。</summary>
            public bool UseNewMode { get; set; }

            /// <summary>每列容纳的小节数（默认 8）。</summary>
            public int BarsPerColumn { get; set; } = 8;

            /// <summary>1 拍占用的像素高度（默认 96，预览式高密度放大便于阅读）。</summary>
            public float PixelsPerBeat { get; set; } = 96f;

            /// <summary>每 lane 像素宽度（0 表示用编辑器默认值）。</summary>
            public int LaneWidth { get; set; } = 0;

            /// <summary>单列顶部/底部固定的像素留白。</summary>
            public int ColumnPadPx { get; set; } = 24;

            /// <summary>尾部追加的空白小节数（容纳跨列的末尾长音符跨度）。</summary>
            public int TailPadBars { get; set; } = 0;

            // ---------- 三维透视（伪 3D 抬升）层 ----------
            // 见 文档/透视渲染差异分析与移植设计.md
            // 仅在导出图使用，不影响编辑器（NoteView）平面预览。

            /// <summary>
            /// 是否将 CRUSH / AIR-SLIDE 的路径、节点及背景统一按 Height 抬升投影。
            /// 这些音符拥有 Height（Z 第三维），透视渲染用来表达立体。
            /// </summary>
            public bool Perspective { get; set; } = false;

            /// <summary>总抬升强度倍率。</summary>
            public float PerspectiveStrength { get; set; } = 1f;

            /// <summary>每单位 Height 的纵向推进像素（= 逆向代码里的 yOffset）。</summary>
            public int PerspectiveYPerH { get; set; } = 2;

            /// <summary>lane→横向扇形系数，越大两端随高度产生的偏移越明显。</summary>
            public float PerspectiveFan { get; set; } = 0.14f;

            /// <summary>AIR-SLIDE 投影背景的边缘不透明度（0-255，填充使用一半）。</summary>
            public int PerspectiveAlpha { get; set; } = 130;
        }

        public static Bitmap Render(Score score, Options options)
        {
            if (score == null) throw new ArgumentNullException(nameof(score));
            if (options == null) options = new Options();
            if (options.UseNewMode)
            {
                string c2s = new Components.Exporter.C2sExporter().ExportToString(new ScoreBook { Score = score });
                return MarisaChartImageExporter.Render(c2s);
            }

            int ticksPerBeat = score.TicksPerBeat;
            var bars = BuildMeasureList(score.Events, ticksPerBeat);
            if (bars.Count == 0) bars.Add((Start: 0, Length: ticksPerBeat * 4));
            bool perspective = options.Perspective && options.PerspectiveStrength > 0f;
            // Bake once per export, retaining Height and leaving the source curve nodes intact.
            var airSlidePaths = perspective
                ? score.Notes.AirSlides.ToDictionary(p => p, BuildAirSlidePath)
                : null;
            var crushPaths = perspective ? BuildCrushPaths(score) : null;
            int contentEnd = ComputeContentEndTick(score);
            if (perspective)
                contentEnd = ComputeProjectedContentEndTick(score, options, airSlidePaths, contentEnd);
            int paddedEnd = contentEnd + options.TailPadBars * (ticksPerBeat * 4);
            var columns = PlanColumns(bars, paddedEnd, options.BarsPerColumn);
            if (columns.Count == 0) return null;

            var tiles = new List<Bitmap>();
            try
            {
                using (var nv = new NoteView(new OperationManager()))
                {
                    nv.Initialize(score);
                    nv.Editable = false;
                    nv.BackColor = NoteView.FieldBackColor;
                    nv.DrawFlatHeightNotes = !perspective;
                    if (options.LaneWidth > 0) nv.UnitLaneWidth = options.LaneWidth;
                    nv.UnitBeatHeight = options.PixelsPerBeat;
                    nv.ShortNoteHeight = 4;

                    int gameLaneWidth = nv.UnitLaneWidth * Constants.LanesCount
                        + nv.BorderThickness * (Constants.LanesCount - 1);
                    int tileWidth = perspective
                        ? ComputeProjectedTileWidth(nv, options, airSlidePaths, crushPaths, gameLaneWidth)
                        : gameLaneWidth + 60;
                    double pxPerTick = options.PixelsPerBeat / ticksPerBeat;

                    foreach (var col in columns)
                    {
                        int headTick = bars[col.StartBar].Start;
                        int endTick = col.EndBar < bars.Count ? bars[col.EndBar].Start
                            : Math.Max(paddedEnd, headTick + ticksPerBeat * 4);
                        int spanPx = (int)Math.Ceiling((endTick - headTick) * pxPerTick);
                        int clientH = Math.Max(8, spanPx + options.ColumnPadPx * 2);
                        int headFix = headTick - (int)Math.Floor(options.PixelsPerBeat / 8.0);
                        nv.ClientSize = new Size(tileWidth, clientH);
                        nv.HeadTick = headFix;

                        var bmp = new Bitmap(tileWidth, clientH);
                        try
                        {
                            nv.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                            if (perspective)
                                PaintPerspectiveLayer(bmp, nv, score, options, airSlidePaths, crushPaths);
                        }
                        catch
                        {
                            bmp.Dispose();
                            throw;
                        }
                        tiles.Add(bmp);
                    }
                }

                if (tiles.Count == 0) return null;
                var result = new Bitmap(tiles.Sum(t => t.Width), tiles.Max(t => t.Height));
                try
                {
                    using (var g = Graphics.FromImage(result))
                    {
                        int x = 0;
                        foreach (var tile in tiles)
                        {
                            g.DrawImage(tile, x, 0, tile.Width, tile.Height);
                            x += tile.Width;
                        }
                    }
                    return result;
                }
                catch
                {
                    result.Dispose();
                    throw;
                }
            }
            finally
            {
                foreach (var tile in tiles) tile.Dispose();
            }
        }

        // A single projection is used for guides, full-width nodes and both ribbon edges.
        // Coordinates remain in NoteView's pre-flip drawing space.
        private sealed class PerspectiveProjection
        {
            private readonly float laneStep, border, pxPerTick, liftY, fan;
            private readonly int headTick;

            public PerspectiveProjection(NoteView nv, Options options)
            {
                laneStep = nv.UnitLaneWidth + nv.BorderThickness;
                border = nv.BorderThickness;
                pxPerTick = nv.UnitBeatHeight / nv.UnitBeatTick;
                headTick = nv.HeadTick;
                liftY = options.PerspectiveStrength * options.PerspectiveYPerH;
                fan = options.PerspectiveStrength * options.PerspectiveFan;
            }

            private PointF Point(float tick, float lanePosition, float height)
            {
                float center = Constants.LanesCount / 2f;
                return new PointF(laneStep * lanePosition + fan * (lanePosition - center) * height,
                    (tick - headTick) * pxPerTick + liftY * height);
            }

            public PerspectiveStep Step(float tick, float lane, float width, float height)
            {
                return new PerspectiveStep
                {
                    Left = Point(tick, lane + border / laneStep, height),
                    Right = Point(tick, lane + width, height)
                };
            }

            public RectangleF Rect(int tick, int lane, int width, float height, float noteHeight)
            {
                var step = Step(tick, lane, width, height);
                return new RectangleF(Math.Min(step.Left.X, step.Right.X), step.Center.Y - noteHeight / 2,
                    Math.Max(0.1f, Math.Abs(step.Right.X - step.Left.X)), noteHeight);
            }
        }

        private struct PerspectiveStep
        {
            public PointF Left, Right;
            public PointF Center => new PointF((Left.X + Right.X) / 2, (Left.Y + Right.Y) / 2);
        }

        private sealed class CrushPath
        {
            public CrushLane Lane;
            public IReadOnlyList<CrushNote> Nodes;
        }

        private static int ComputeProjectedContentEndTick(Score score, Options options,
            Dictionary<AirSlide, List<AirSlideNote>> airSlidePaths, int contentEnd)
        {
            double tail = contentEnd;
            double ticksPerHeight = (double)options.PerspectiveStrength * options.PerspectiveYPerH
                * score.TicksPerBeat / options.PixelsPerBeat;
            void Include(int tick, float height)
            {
                tail = Math.Max(tail, tick + height * ticksPerHeight);
            }

            foreach (var crush in score.Notes.Crushes)
                foreach (var lane in crush.CrushLanes)
                {
                    Include(lane.StartTick, lane.StartHeight);
                    Include(lane.EndTick, lane.EndHeight);
                }
            foreach (var path in airSlidePaths.Values)
                foreach (var node in path)
                    Include(node.Tick, node.Height);
            // Bezier controls are also rendered even when they lie outside the baked path.
            foreach (var airSlide in score.Notes.AirSlides)
                foreach (var node in airSlide.AirSlideNotes)
                    Include(node.Tick, node.Height);
            return (int)Math.Min(int.MaxValue, Math.Ceiling(tail));
        }

        private static int ComputeProjectedTileWidth(NoteView nv, Options options,
            Dictionary<AirSlide, List<AirSlideNote>> airSlidePaths, List<CrushPath> crushPaths, int gameLaneWidth)
        {
            var projection = new PerspectiveProjection(nv, options);
            float margin = 30;
            void Include(PerspectiveStep step)
            {
                // Include stroke thickness while keeping NoteView's centered lane layout.
                float left = Math.Min(step.Left.X, step.Right.X);
                float right = Math.Max(step.Left.X, step.Right.X);
                margin = Math.Max(margin, Math.Max(-left, right - gameLaneWidth) + nv.ShortNoteHeight);
            }

            foreach (var path in airSlidePaths.Values)
                foreach (var step in ProjectAirSlidePath(path, projection))
                    Include(step);
            foreach (var airSlide in airSlidePaths.Keys)
                foreach (var node in airSlide.AirSlideNotes)
                    Include(projection.Step(node.Tick, node.LaneIndex, node.Width, node.Height));
            foreach (var crushPath in crushPaths)
            {
                var lane = crushPath.Lane;
                Include(projection.Step(lane.StartTick, lane.StartLaneIndex, lane.StartWidth, lane.StartHeight));
                Include(projection.Step(lane.EndTick, lane.EndLaneIndex, lane.EndWidth, lane.EndHeight));
                foreach (var node in crushPath.Nodes)
                    Include(projection.Step(node.Tick, node.LaneIndex, node.Width, node.Height));
            }
            return gameLaneWidth + 2 * (int)Math.Ceiling(margin);
        }

        private static List<CrushPath> BuildCrushPaths(Score score)
        {
            var paths = new List<CrushPath>();
            foreach (var crush in score.Notes.Crushes)
            {
                foreach (var lane in crush.CrushLanes)
                {
                    // Use the core generator per lane so guides pass through the actual
                    // quantized block centers without connecting unrelated lane segments.
                    var copy = new Crush { QuantizeTick = crush.QuantizeTick };
                    copy.CrushLanes.Add(lane);
                    copy.RegenerateNotes();
                    paths.Add(new CrushPath { Lane = lane, Nodes = copy.GeneratedNotes });
                }
            }
            return paths;
        }

        /// <summary>Replace the flat CRUSH / AIR-SLIDE geometry with its height projection.</summary>
        private static void PaintPerspectiveLayer(Bitmap bmp, NoteView nv, Score score, Options options,
            Dictionary<AirSlide, List<AirSlideNote>> airSlidePaths, List<CrushPath> crushPaths)
        {
            using (var g = Graphics.FromImage(bmp))
            using (var matrix = new Matrix())
            {
                // The opaque NoteView can leave untouched bitmap pixels transparent.
                // Composite the base onto black before painting translucent ribbons.
                using (var baseLayer = (Bitmap)bmp.Clone())
                {
                    g.Clear(Color.Black);
                    g.DrawImageUnscaled(baseLayer, 0, 0);
                }
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int gameLaneWidth = nv.UnitLaneWidth * Constants.LanesCount
                    + nv.BorderThickness * (Constants.LanesCount - 1);
                matrix.Scale(1, -1);
                matrix.Translate(0, bmp.Height - 1, MatrixOrder.Append);
                matrix.Translate((bmp.Width - gameLaneWidth) / 2f, 0, MatrixOrder.Append);
                g.Transform = matrix;

                var projection = new PerspectiveProjection(nv, options);
                var dc = new DrawingContext(g, nv.ColorProfile);
                foreach (var crushPath in crushPaths)
                {
                    var lane = crushPath.Lane;
                    var points = crushPath.Nodes.Count >= 2
                        ? crushPath.Nodes.Select(p => projection.Step(p.Tick, p.LaneIndex, p.Width, p.Height).Center).ToList()
                        : new List<PointF>
                        {
                            projection.Step(lane.StartTick, lane.StartLaneIndex, lane.StartWidth, lane.StartHeight).Center,
                            projection.Step(lane.EndTick, lane.EndLaneIndex, lane.EndWidth, lane.EndHeight).Center
                        };
                    if (!IntersectsColumn(points, bmp.Height, nv.ShortNoteHeight)) continue;
                    Color color = lane.LaneColor != Color.Empty ? lane.LaneColor : nv.ColorProfile.CrushLineColor;
                    for (int i = 0; i < points.Count - 1; i++)
                    {
                        var from = points[i];
                        var to = points[i + 1];
                        dc.DrawCrushLine(from.X, from.Y, to.X, to.Y, nv.ShortNoteHeight, color);
                    }
                    foreach (var note in crushPath.Nodes)
                    {
                        var rect = projection.Rect(note.Tick, note.LaneIndex, note.Width, note.Height, nv.ShortNoteHeight);
                        if (rect.Bottom >= 0 && rect.Top <= bmp.Height) dc.DrawCrushNote(rect);
                    }
                }

                foreach (var airSlide in score.Notes.AirSlides.OrderBy(p => p.StartTick))
                {
                    var path = airSlidePaths[airSlide];
                    var steps = ProjectAirSlidePath(path, projection);
                    var start = path[0];
                    var ground = projection.Step(start.Tick, start.LaneIndex, start.Width, 0).Center;
                    // The parent stays on the ground plane; its guide can remain visible
                    // even when the lifted ribbon starts above the current column.
                    if (steps.Count < 2 || !IntersectsColumn(steps.Select(p => p.Center).Concat(new[] { ground }), bmp.Height, nv.ShortNoteHeight))
                        continue;
                    DrawProjectedAirSlideBackground(g, steps, nv.ColorProfile.AirSlideBackgroundColor, options.PerspectiveAlpha);
                    Color color = airSlide.LaneColor != Color.Empty ? airSlide.LaneColor : nv.ColorProfile.AirHoldLineColor;
                    if (start.Height > 0)
                    {
                        var lifted = steps[0].Center;
                        dc.DrawAirSlide(ground.X, ground.Y, lifted.X, lifted.Y, nv.ShortNoteHeight, color);
                    }
                    for (int i = 0; i < steps.Count - 1; i++)
                    {
                        var from = steps[i].Center;
                        var to = steps[i + 1].Center;
                        dc.DrawAirSlide(from.X, from.Y, to.X, to.Y, nv.ShortNoteHeight, color);
                    }

                    // Draw the actual relay rectangle at the projected control position.
                    // There is no extra square cap or pillar between it and the ground plane.
                    foreach (var note in airSlide.AirSlideNotes.OrderBy(p => p.Tick))
                    {
                        var rect = projection.Rect(note.Tick, note.LaneIndex, note.Width, note.Height, nv.ShortNoteHeight);
                        if (rect.Bottom < 0 || rect.Top > bmp.Height) continue;
                        if (!note.Visible) dc.DrawAirSlideNoteInvisible(rect);
                        else if (note.IsCurve) dc.DrawAirSlideCurve(rect);
                        else dc.DrawAirAction(rect.Expand(-nv.ShortNoteHeight * 0.28f));
                    }
                }
            }
        }

        private static bool IntersectsColumn(IEnumerable<PointF> points, int height, float padding)
        {
            var ys = points.Select(p => p.Y).ToList();
            return ys.Count > 0 && ys.Max() >= -padding && ys.Min() <= height + padding;
        }

        private static List<AirSlideNote> BuildAirSlidePath(AirSlide source)
        {
            // BakeCurves normalizes its receiver, so use an independent copy for rendering.
            var copy = new AirSlide { StartTick = source.StartTick, StartHeight = source.StartHeight };
            int lane = AirSlide.ClampLaneIndex(source.StartLaneIndex, source.StartWidth);
            copy.SetStartPosition(lane, AirSlide.ClampLaneWidth(lane, source.StartWidth));
            foreach (var node in source.AirSlideNotes)
            {
                var clone = new AirSlideNote
                {
                    Tick = node.Tick, Height = node.Height, Visible = node.Visible, IsCurve = node.IsCurve
                };
                lane = AirSlide.ClampLaneIndex(node.LaneIndex, node.Width);
                clone.SetPosition(lane, AirSlide.ClampLaneWidth(lane, node.Width));
                copy.AirSlideNotes.Add(clone);
            }
            copy.NormalizeGeometry();
            var path = new List<AirSlideNote>();
            var start = new AirSlideNote { Tick = copy.StartTick, Height = copy.StartHeight };
            start.SetPosition(copy.StartLaneIndex, copy.StartWidth);
            path.Add(start);
            path.AddRange(source.IsFitCurve ? copy.BakeFitCurve() : copy.BakeCurves());
            return path;
        }

        private static List<PerspectiveStep> ProjectAirSlidePath(List<AirSlideNote> path, PerspectiveProjection projection)
        {
            var steps = new List<PerspectiveStep>();
            if (path.Count == 0) return steps;
            var first = path[0];
            steps.Add(projection.Step(first.Tick, first.LaneIndex, first.Width, first.Height));
            for (int i = 1; i < path.Count; i++)
            {
                var from = path[i - 1];
                var to = path[i];
                var end = projection.Step(to.Tick, to.LaneIndex, to.Width, to.Height);
                var prev = steps[steps.Count - 1];
                float span = Math.Max(Math.Abs(end.Left.Y - prev.Left.Y),
                    Math.Max(Math.Abs(end.Left.X - prev.Left.X), Math.Abs(end.Right.X - prev.Right.X)));
                int samples = Math.Max(1, Math.Min(1024, (int)Math.Ceiling(span / 8)));
                for (int j = 1; j <= samples; j++)
                {
                    float t = j / (float)samples;
                    steps.Add(projection.Step(from.Tick + (to.Tick - from.Tick) * t,
                        from.LaneIndex + (to.LaneIndex - from.LaneIndex) * t,
                        from.Width + (to.Width - from.Width) * t,
                        from.Height + (to.Height - from.Height) * t));
                }
            }
            return steps;
        }

        private static void DrawProjectedAirSlideBackground(Graphics g, List<PerspectiveStep> steps, Color color, int alpha)
        {
            int opacity = Math.Max(0, Math.Min(255, alpha));
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(Color.FromArgb(opacity / 2, color)))
            using (var pen = new Pen(Color.FromArgb(opacity, color), 1f))
            {
                // Preserve tick order: height changes can reverse projected Y locally.
                // Sorting by projected Y would detach the edges from their control nodes.
                path.AddPolygon(steps.Select(p => p.Left)
                    .Concat(steps.AsEnumerable().Reverse().Select(p => p.Right)).ToArray());
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }

        /// <summary>把小节序列切成若干列；保证覆盖到 <paramref name="paddedEnd"/> 的小节。</summary>
        private static List<(int StartBar, int EndBar)> PlanColumns(
            List<(int Start, int Length)> bars, int paddedEnd, int barsPerColumn)
        {
            int lastBar = 0;
            while (lastBar < bars.Count - 1 && bars[lastBar].Start + bars[lastBar].Length < paddedEnd) lastBar++;
            if (lastBar < 0) return new List<(int, int)>();

            var cols = new List<(int, int)>();
            int b = 0;
            int guard = 0;
            while (b <= lastBar && guard++ < 10000)
            {
                int e = Math.Min(b + Math.Max(1, barsPerColumn), lastBar + 1);
                cols.Add((b, e));
                b = e;
            }
            return cols;
        }

        /// <summary>按时间签名生成“小节”序列。口径与 NoteView.OnPaint 一致。</summary>
        private static List<(int Start, int Length)> BuildMeasureList(EventCollection events, int ticksPerBeat)
        {
            int barTick = ticksPerBeat * 4;
            var sigs = events.TimeSignatureChangeEvents.OrderBy(p => p.Tick).ToList();
            var result = new List<(int, int)>();

            for (int j = 0; j < sigs.Count; j++)
            {
                int dur = barTick * Math.Max(1, sigs[j].Numerator) / Math.Max(1, sigs[j].Denominator);
                int start = sigs[j].Tick;
                while (true)
                {
                    result.Add((start, dur));
                    start += dur;
                    if (start > 50_000_000) break; // 防御极端拍号
                    if (j < sigs.Count - 1 && start >= sigs[j + 1].Tick)
                    {
                        break; // 交给下一签名（若 start 越界则不改动到下一签名 tick，
                               // 直接在下一次循环用该 start，可能与签名起点不一致，但极少见）
                    }
                    if (result.Count > 500000) break;
                }
            }
            return result;
        }

        /// <summary>估算所有内容的末尾 tick（含长音符长度）。</summary>
        private static int ComputeContentEndTick(Score score)
        {
            long tail = 0;
            var n = score.Notes;
            void Max(long v) { if (v > tail) tail = v; }

            foreach (var x in n.Taps) Max(x.Tick);
            foreach (var x in n.ExTaps) Max(x.Tick);
            foreach (var x in n.Flicks) Max(x.Tick);
            foreach (var x in n.Damages) Max(x.Tick);
            foreach (var x in n.Holds) Max(x.StartTick + x.Duration);
            foreach (var x in n.Slides) Max(x.StartTick + x.GetDuration());
            foreach (var x in n.Airs) Max(x.Tick);
            foreach (var x in n.AirActions) Max(x.StartTick + x.GetDuration());
            foreach (var x in n.Crushes) if (x != null) { try { Max(x.EndTick); } catch { } }
            foreach (var x in n.AirSlides) if (x != null) Max(x.EndTick);
            foreach (var x in n.Slas) if (x != null) { try { Max(x.EndTick); } catch { } }
            foreach (var e in score.Events.BpmChangeEvents) Max(e.Tick);
            return (int)tail;
        }
    }
}
