using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using Ched.Core.Notes;

namespace Ched.UI
{
    /// <summary>
    /// C2S-only renderer based on MarisaBot a48a001, with rounded notes, event labels
    /// and extended color tokens. Curve baking belongs to the C2S exporter.
    /// </summary>
    public static class MarisaChartImageExporter
    {
        private const float StageWidth = 160, LaneWidth = 10, NoteHeight = 6, GuideWidth = 7;
        private const int Padding = 24, LabelWidth = 180, MeasureWidth = 40, LabelGap = 4, ColumnGap = 8;
        /// <summary>图片用 C2S 中标记 PinkPurpleField 变体 Slide 的中线令牌。</summary>
        internal const string FieldPinkPurpleToken = "FLDPP";
        /// <summary>图片用 C2S 中标记激光 Slide 的中线令牌；倾斜激光在第 9 列写发射偏移(XUnit)。</summary>
        internal const string BeamToken = "BEAM";
        /// <summary>图片用 C2S 中 Slide 第 9 列：缺少的颜色（NOR / NOG / NOB / NORG / NORB / NOGB）。</summary>
        private const string MissingColorTokenPrefix = "NO";

        internal static string ToMissingColorToken(SlideMissingColor missing)
        {
            switch (missing)
            {
                case SlideMissingColor.Red: return MissingColorTokenPrefix + "R";
                case SlideMissingColor.Green: return MissingColorTokenPrefix + "G";
                case SlideMissingColor.Blue: return MissingColorTokenPrefix + "B";
                case SlideMissingColor.RedGreen: return MissingColorTokenPrefix + "RG";
                case SlideMissingColor.RedBlue: return MissingColorTokenPrefix + "RB";
                case SlideMissingColor.GreenBlue: return MissingColorTokenPrefix + "GB";
                default: return "";
            }
        }

        /// <summary>token 是否表示缺少 color（'R' / 'G' / 'B'）这条线。</summary>
        private static bool LacksColor(string token, char color)
        {
            return token.StartsWith(MissingColorTokenPrefix, StringComparison.Ordinal)
                && token.IndexOf(color, MissingColorTokenPrefix.Length) >= 0;
        }
        private static readonly Color Background = Color.FromArgb(96, 96, 96);
        private static readonly Color Stage = Color.FromArgb(96, 96, 96); // 黒くなるのは場地Slideの範囲のみ
        private static readonly Color Beat = Color.FromArgb(75, 85, 99);
        private static readonly Color Measure = Color.FromArgb(22, 163, 74);
        private static readonly Color Tap = Color.FromArgb(248, 113, 113);
        private static readonly Color ExTap = Color.FromArgb(250, 204, 21);
        private static readonly Color Flick = Color.FromArgb(147, 197, 253);
        private static readonly Color Damage = Color.FromArgb(29, 78, 216);
        private static readonly Color HoldHead = Color.FromArgb(251, 146, 60);
        private static readonly Color HoldBody = Color.FromArgb(204, 253, 186, 116);
        private static readonly Color SlideHead = Color.FromArgb(208, 208, 208); // 透明腹部，仅描边
        private static readonly Color SlideLeft = Color.FromArgb(220, 0, 0);
        private static readonly Color SlideCenter = Color.FromArgb(0, 200, 0); // 中央線
        private static readonly Color SlideRight = Color.FromArgb(0, 80, 255);
        private static readonly Color FieldLeft = Color.FromArgb(255, 120, 190);
        private static readonly Color FieldRight = Color.FromArgb(150, 40, 220);
        private static readonly Color BeamBody = Color.FromArgb(110, 190, 40, 220); // 半透明，判定宽度
        private static readonly Color BeamCore = Color.FromArgb(180, 255, 110, 255); // 半透明，widthDraw
        private static readonly Color AirGuide = Color.FromArgb(22, 101, 52);
        private static readonly Color CrushGuide = Color.FromArgb(236, 72, 153);
        private static readonly Color AirRelay = Color.FromArgb(192, 132, 252);
        private static readonly Color AirUp = Color.FromArgb(134, 239, 172);
        private static readonly Color AirDown = Color.FromArgb(244, 114, 182);

        public static Bitmap Render(string c2s)
        {
            if (c2s == null) throw new ArgumentNullException(nameof(c2s));
            var chart = C2sChart.Parse(c2s);
            // Damage (MNE) 不绘制，也不计入图片长度。
            chart.Rows.RemoveAll(r => r.Tag == "MNE");
            var timeline = new Timeline(chart);
            var scene = new Scene(timeline);
            BuildNotes(chart, scene);
            BuildAnnotations(chart, timeline, scene);
            int endTick = Math.Max(scene.EndTick, chart.Rows.Select(r => r.EndTick).DefaultIfEmpty(0).Max());
            var grid = BuildGrid(chart, Math.Max(endTick, chart.Resolution));
            double length = Math.Max(timeline.At(endTick), grid.Max(p => timeline.At(p.Tick)));
            // Reference layout: roughly twenty equal-time columns. Short/empty charts need a nonzero step.
            double step = Math.Max(576, Math.Floor(length / 20));
            if (double.IsNaN(step) || double.IsInfinity(step) || step > 32719)
                throw ImageTooLarge();
            int columnCount = checked((int)Math.Ceiling((length + 10) / step));
            float minX = scene.Shapes.Count == 0 ? 0 : scene.Shapes.Min(s => s.Points.Min(p => p.X));
            float maxX = scene.Shapes.Count == 0 ? StageWidth : scene.Shapes.Max(s => s.Points.Max(p => p.X));
            using (var font = new Font("Microsoft YaHei UI", 11, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var metrics = new Bitmap(1, 1))
            using (var measureGraphics = Graphics.FromImage(metrics))
            {
                var labels = new List<List<Label>>();
                var columnOffsets = new List<int>();
                var leftMargins = new List<int>();
                long width = Padding * 2;
                int height = (int)Math.Ceiling(step) + Padding * 2;
                for (int column = 0; column < columnCount; column++)
                {
                    double start = column * step;
                    var columnLabels = LayoutLabels(scene, grid, start, step, measureGraphics, font);
                    labels.Add(columnLabels);
                    if (columnLabels.Count > 0)
                        height = Math.Max(height, (int)Math.Ceiling(columnLabels.Max(p => p.Top + p.Height)) + Padding);
                    int leftLabelWidth = (int)Math.Ceiling(columnLabels.Where(p => !p.Right).Select(p => p.Width).DefaultIfEmpty(0).Max());
                    int rightLabelWidth = (int)Math.Ceiling(columnLabels.Where(p => p.Right).Select(p => p.Width).DefaultIfEmpty(0).Max());
                    int areaWidth = scene.Areas.Any(a => a.End > start && a.Start < start + step) ? 14 : 0;
                    int left = areaWidth + (int)Math.Ceiling(Math.Max(leftLabelWidth + LabelGap, Math.Max(0, -minX)));
                    int right = (int)Math.Ceiling(Math.Max(rightLabelWidth + LabelGap, Math.Max(0, maxX - StageWidth)));
                    columnOffsets.Add(checked((int)width - Padding));
                    leftMargins.Add(left);
                    width += left + (int)StageWidth + right + (column + 1 < columnCount ? ColumnGap : 0);
                    if (width > 32767) throw ImageTooLarge();
                }
                if (height > 32767 || width * height > 64000000) throw ImageTooLarge();
                var bitmap = new Bitmap((int)width, height, PixelFormat.Format32bppArgb);
                try
                {
                    using (var g = Graphics.FromImage(bitmap))
                    using (var stageBrush = new SolidBrush(Stage))
                    using (var beatPen = new Pen(Beat, 2))
                    using (var measurePen = new Pen(Color.FromArgb(102, Measure), 2))
                    {
                        g.Clear(Background);
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        var shapes = scene.Shapes.OrderBy(s => s.Layer).ToList();
                        for (int column = 0; column < columnCount; column++)
                        {
                            double start = column * step, end = start + step;
                            float columnX = columnOffsets[column];
                            float stageX = columnX + leftMargins[column];
                            float bottom = Padding + (float)step;
                            g.FillRectangle(stageBrush, stageX, Padding, StageWidth, (float)step);
                            Action<Shape> drawShape = shape =>
                            {
                                if (shape.Long ? shape.End < start || shape.Start >= end : shape.Start < start || shape.Start >= end)
                                    return;
                                var state = g.Save();
                                try
                                {
                                    g.SetClip(new RectangleF(stageX + Math.Min(0, minX), shape.Long ? Padding : 0,
                                        Math.Max(StageWidth, maxX) - Math.Min(0, minX), shape.Long ? (float)step : bitmap.Height));
                                    g.SmoothingMode = SmoothingMode.AntiAlias;
                                    var points = shape.Points.Select(p => new PointF(stageX + p.X, bottom - (float)(p.Y - start))).ToArray();
                                    if (shape.Rounded)
                                    {
                                        var rect = RectangleF.FromLTRB(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
                                        using (var path = RoundedRectangle(rect, 2))
                                        {
                                            if (shape.Outline)
                                                using (var pen = new Pen(shape.Color, 1.5f)) g.DrawPath(pen, path);
                                            else
                                                using (var brush = new SolidBrush(shape.Color)) g.FillPath(brush, path);
                                        }
                                    }
                                    else
                                        using (var brush = new SolidBrush(shape.Color)) g.FillPolygon(brush, points, FillMode.Winding);
                                }
                                finally { g.Restore(state); }
                            };
                            // 场地Slide(Layer < 0)作为场地最底层，先于网格线绘制
                            foreach (var shape in shapes.Where(s => s.Layer < 0)) drawShape(shape);
                            foreach (var mark in grid)
                            {
                                double time = timeline.At(mark.Tick);
                                if (time < start || time >= end) continue;
                                float y = bottom - (float)(time - start);
                                g.DrawLine(mark.MeasureNumber >= 0 ? measurePen : beatPen, stageX, y, stageX + StageWidth, y);
                            }
                            foreach (var shape in shapes.Where(s => s.Layer >= 0)) drawShape(shape);
                            DrawAnnotations(g, font, scene, labels[column], columnX, stageX, start, step);
                        }
                    }
                    return bitmap;
                }
                catch { bitmap.Dispose(); throw; }
            }
        }

        private static InvalidOperationException ImageTooLarge() => new InvalidOperationException("谱面过长，新版纵条图超过图片尺寸限制（32767 像素或 6400 万像素）。");
        private static float Lerp(float from, float to, double ratio) => (float)(from + (to - from) * ratio);
        private static Color Opacity(Color color, int alpha) => Color.FromArgb(color.A * alpha / 255, color);

        private static Color? ReadColor(string token)
        {
            token = (token ?? "DEF").ToUpperInvariant();
            if (token == "DEF" || token == "SLD") return null;
            if (token == "NCL" || token == "NON") return Color.Transparent;
            if (token.StartsWith("#") && (token.Length == 7 || token.Length == 9)
                && uint.TryParse(token.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
                return Color.FromArgb(token.Length == 9 ? (int)(value >> 24) : 255,
                    (int)((value >> 16) & 255), (int)((value >> 8) & 255), (int)(value & 255));
            return LaneColorHelper.FromC2sCode(token);
        }

        private static GraphicsPath RoundedRectangle(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float diameter = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
            if (diameter <= 0) { path.AddRectangle(rect); return path; }
            path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void BuildNotes(C2sChart chart, Scene scene)
        {
            var slideEnds = new HashSet<Tuple<int, float, float>>(chart.Rows.Where(r => r.GroundSlide && r.Token(8) != BeamToken)
                .Select(r => Tuple.Create(r.EndTick, r.EndLane, r.EndWidth)));
            var beamEnds = new HashSet<Tuple<int, float, float>>(chart.Rows.Where(r => r.GroundSlide && r.Token(8) == BeamToken)
                .Select(r => Tuple.Create(r.EndTick, r.EndLane, r.EndWidth)));
            // DEF on a continuing AIR-SLIDE inherits that chain's color. Queues preserve
            // distinct same-position chains in the exporter's stable occurrence order.
            var airEnds = new Dictionary<Tuple<int, float, float, string>, Queue<Color?>>();
            foreach (var row in chart.Rows.OrderBy(r => r.Tick))
            {
                if (!row.IsNote) continue;
                int tick = row.Tick, end = row.EndTick;
                float lane = row.Number(3), width = row.Number(4);
                var path = new[] { new Node(tick, lane, width), new Node(end, row.EndLane, row.EndWidth) };
                switch (row.Tag)
                {
                    case "TAP": scene.Note(tick, lane, width, Tap, 40); break;
                    case "CHR": scene.Note(tick, lane, width, ExTap, 40); break;
                    case "FLK": scene.Note(tick, lane, width, Flick, 40); break;
                    case "MNE": scene.Note(tick, lane, width, Damage, 40); break;
                    case "HLD":
                    case "HXD":
                        scene.Ribbon(path, HoldBody, 3, false);
                        scene.Note(tick, lane, width, row.Tag == "HXD" ? ExTap : HoldHead, row.Tag == "HXD" ? 40 : 6);
                        scene.Note(end, lane, width, HoldHead, 6);
                        break;
                    case "SLD":
                    case "SLC":
                    case "SXD":
                    case "SXC":
                        string slideToken = row.Token(8, "SLD");
                        if (slideToken == BeamToken)
                        {
                            // 激光: 半透明判定宽度腹部 + 更亮的 widthDraw 芯，画在 Slide 之上、音符之下；没有音符头
                            scene.Ribbon(path, BeamBody, 30, false);
                            scene.Ribbon(path.Select(n =>
                            {
                                float core = n.Width * BeamWidths.DrawRatio(n.Width);
                                return new Node(n.Tick, n.Lane + (n.Width - core) / 2, core);
                            }).ToArray(), BeamCore, 31, false);
                            // 倾斜激光：只有起点（不是上一段的终点）画发射位置
                            if (int.TryParse(row.Token(9), NumberStyles.Integer, CultureInfo.InvariantCulture, out int shootOffset)
                                && !beamEnds.Contains(Tuple.Create(tick, lane, width)))
                                scene.ShootMarker(tick, lane + width / 2, lane + width / 2 + shootOffset / 2f, Color.FromArgb(255, BeamCore), 32);
                            break;
                        }
                        if (slideToken == FieldPinkPurpleToken)
                        {
                            // 场地Slide: 黑色腹部 + 粉(左)/紫(右)边界，作为场地在最底层渲染。
                            // 缺少一侧墙（第 9 列 NOR = 左墙、NOB = 右墙）时只画剩下的墙，没有腹部
                            string missingWall = row.Token(9, "");
                            bool lacksLeft = LacksColor(missingWall, 'R'), lacksRight = LacksColor(missingWall, 'B');
                            if (!lacksLeft && !lacksRight) scene.Ribbon(path, Color.Black, -10, false);
                            if (!lacksLeft) scene.Edge(path, true, FieldLeft, -9);
                            if (!lacksRight) scene.Edge(path, false, FieldRight, -9);
                        }
                        else
                        {
                            // 红/绿/蓝三条线: 左边界、中线、右边界（缺少的颜色不画）
                            string missingToken = row.Token(9, "");
                            if (!LacksColor(missingToken, 'R')) scene.Edge(path, true, SlideLeft, 4);
                            if (!LacksColor(missingToken, 'B')) scene.Edge(path, false, SlideRight, 4);
                            if (!LacksColor(missingToken, 'G')) scene.Ribbon(path, ReadColor(slideToken) ?? SlideCenter, 4, true);
                        }
                        // Slide音符腹部透明，仅描边
                        if (!slideEnds.Contains(Tuple.Create(tick, lane, width)))
                        {
                            if (row.Tag[1] == 'X') scene.Note(tick, lane, width, ExTap, 40);
                            else scene.Note(tick, lane, width, SlideHead, 6, NoteHeight, 0, true);
                        }
                        if (row.Tag.EndsWith("D", StringComparison.Ordinal)) scene.Note(end, row.EndLane, row.EndWidth, SlideHead, 6, NoteHeight, 0, true);
                        break;
                    case "AHD":
                    case "AHX":
                    case "ASC":
                    case "ASD":
                        string parent = row.Token(5);
                        Color? inherited = null;
                        var startKey = Tuple.Create(tick, lane, width, parent);
                        if (airEnds.TryGetValue(startKey, out var colors) && colors.Count > 0) inherited = colors.Dequeue();
                        string colorToken = row.Token(row.AirSlide ? 11 : 7, "DEF");
                        Color? color = colorToken == "DEF" ? inherited : ReadColor(colorToken);
                        // The translucent green surface follows both lane edges; the
                        // independently colored centerline is painted on top of it.
                        if (row.AirSlide) scene.Ribbon(path, Opacity(AirUp, 64), 49, false, 3);
                        scene.Ribbon(path, Opacity(color ?? AirGuide, 153), 50, true, 3);
                        if (parent != "ASC" && parent != "ASD" && parent != "AHD" && parent != "AHX")
                            scene.Arrow(tick, lane, width, false, 0, color ?? AirUp);
                        if (row.Tag != "ASC") scene.Note(end, row.EndLane, row.EndWidth, AirRelay, 60, 3, 1.5f);
                        var endKey = Tuple.Create(end, row.EndLane, row.EndWidth, row.Tag);
                        if (!airEnds.TryGetValue(endKey, out var pending)) airEnds[endKey] = pending = new Queue<Color?>();
                        pending.Enqueue(color);
                        break;
                    case "ALD":
                        scene.Ribbon(path, Opacity(ReadColor(row.Token(11, "DEF")) ?? CrushGuide, 153), 50, true, 3);
                        int interval = row.Integer(5);
                        if (interval > 0)
                            for (long t = tick; t < end; t += interval)
                            {
                                double ratio = (t - tick) / (double)(end - tick);
                                scene.Note((int)t, Lerp(lane, row.EndLane, ratio), Lerp(width, row.EndWidth, ratio), AirRelay, 60, 3, 1.5f);
                            }
                        break;
                    default:
                        bool down = row.Tag.StartsWith("AD", StringComparison.Ordinal);
                        int direction = row.Tag.EndsWith("R", StringComparison.Ordinal) ? 1 : row.Tag.EndsWith("L", StringComparison.Ordinal) ? -1 : 0;
                        scene.Arrow(tick, lane, width, down, down ? -direction : direction,
                            ReadColor(row.Token(6, "DEF")) ?? (down ? AirDown : AirUp));
                        break;
                }
            }
        }

        private static void BuildAnnotations(C2sChart chart, Timeline timeline, Scene scene)
        {
            foreach (var bpm in timeline.Changes)
                scene.Annotations.Add(new Annotation(bpm.Tick, bpm.Bpm.ToString("0.###", CultureInfo.InvariantCulture), ExTap, true));
            foreach (var met in chart.Meters)
                scene.Annotations.Add(new Annotation(met.Tick, met.Numerator + "/" + met.Denominator, AirUp, true));
            var speeds = chart.Rows.Where(r => r.Tag == "SFL" || r.Tag == "SLP").ToList();
            foreach (var speed in speeds)
            {
                string prefix = speed.Tag == "SLP" ? "G" + speed.Integer(5) + " x" : "x";
                scene.Annotations.Add(new Annotation(speed.Tick, prefix + speed.Number(4).ToString("0.######", CultureInfo.InvariantCulture), Flick));
                if (!speeds.Any(r => r.Tick == speed.EndTick && r.Tag == speed.Tag
                    && (r.Tag == "SFL" || r.Integer(5) == speed.Integer(5))))
                    scene.Annotations.Add(new Annotation(speed.EndTick, prefix + "1", Flick));
            }
            foreach (var area in chart.Rows.Where(r => r.Tag == "SLA"))
            {
                string title = "SLA G" + area.Integer(6);
                string lanes = "L" + area.Integer(3) + "–" + (area.Integer(3) + area.Integer(4) - 1);
                scene.Annotations.Add(new Annotation(area.Tick, title + " 起 · " + lanes, AirRelay));
                scene.Annotations.Add(new Annotation(area.EndTick, title + " 止", AirRelay));
                scene.Areas.Add(new Area { Start = timeline.At(area.Tick), End = timeline.At(area.EndTick), Title = title + " · " + lanes });
            }
        }

        private static List<Label> LayoutLabels(Scene scene, List<GridMark> grid, double start, double step, Graphics g, Font font)
        {
            var annotations = scene.Annotations.Select(a => new { Time = scene.Time.At(a.Tick), a.Text, a.Color, a.Right })
                .Where(a => a.Time >= start && a.Time < start + step).ToList();
            foreach (var area in scene.Areas.Where(a => a.Start < start && a.End > start))
                annotations.Add(new { Time = start, Text = area.Title + "（续）", Color = AirRelay, Right = false });
            var labels = annotations.GroupBy(a => new { a.Time, a.Right }).OrderByDescending(a => a.Key.Time).Select(group =>
            {
                string text = string.Join(group.Key.Right ? " " : "\n", group.Select(a => a.Text).Distinct());
                var size = g.MeasureString(text, font, LabelWidth);
                return new Label { Text = text, Width = (float)Math.Ceiling(size.Width), Height = (float)Math.Ceiling(size.Height),
                    Anchor = Padding + (float)(step - (group.Key.Time - start)), Color = group.First().Color, Right = group.Key.Right };
            }).ToList();
            foreach (var mark in grid.Where(p => p.MeasureNumber >= 0))
            {
                double time = scene.Time.At(mark.Tick);
                if (time < start || time >= start + step) continue;
                string text = "#" + mark.MeasureNumber;
                var size = g.MeasureString(text, font);
                labels.Add(new Label { Text = text, Width = Math.Max(MeasureWidth, (float)Math.Ceiling(size.Width)),
                    Height = (float)Math.Ceiling(size.Height), Anchor = Padding + (float)(step - (time - start)),
                    Color = Color.White, IsMeasure = true });
            }
            foreach (var side in labels.GroupBy(p => p.Right))
            {
                var sideLabels = side.OrderBy(p => p.Anchor).ThenByDescending(p => p.IsMeasure).ToList();
                float required = sideLabels.Sum(p => p.Height + 3);
                float limit = Padding + Math.Max((float)step, required);
                float cursor = Padding;
                foreach (var label in sideLabels)
                {
                    label.Top = Math.Max(cursor, label.Anchor - (label.IsMeasure ? label.Height : label.Height / 2));
                    cursor = label.Top + label.Height + 3;
                }
                for (int i = sideLabels.Count - 1; i >= 0; i--)
                {
                    sideLabels[i].Top = Math.Min(sideLabels[i].Top, limit - sideLabels[i].Height);
                    limit = sideLabels[i].Top - 3;
                }
            }
            return labels;
        }

        private static void DrawAnnotations(Graphics g, Font font, Scene scene, List<Label> labels,
            float columnX, float stageX, double start, double step)
        {
            using (var areaPen = new Pen(AirRelay, 2))
            {
                int index = 0;
                foreach (var area in scene.Areas.Where(a => a.End > start && a.Start < start + step))
                {
                    float x = columnX + 4 + index++ % 3 * 3;
                    float bottom = Padding + (float)(step - Math.Max(0, area.Start - start));
                    float top = Padding + (float)(step - Math.Min(step, area.End - start));
                    g.DrawLine(areaPen, x, top, x, bottom);
                    g.DrawLine(areaPen, x, top, x + 4, top);
                    g.DrawLine(areaPen, x, bottom, x + 4, bottom);
                }
            }
            using (var leftFormat = new StringFormat { Alignment = StringAlignment.Far })
            using (var rightFormat = new StringFormat { Alignment = StringAlignment.Near })
                foreach (var label in labels)
                {
                    using (var pen = new Pen(label.IsMeasure ? Measure : Opacity(label.Color, 180), label.IsMeasure ? 2 : 1))
                    using (var brush = new SolidBrush(label.Color))
                    {
                        float edge = label.Right ? stageX + StageWidth : stageX;
                        float x = label.Right ? edge + LabelGap : edge - LabelGap - label.Width;
                        float labelY = label.Top + (label.IsMeasure ? label.Height : label.Height / 2);
                        if (label.IsMeasure)
                            g.DrawLine(pen, x, labelY, x + label.Width, labelY);
                        if (label.IsMeasure || Math.Abs(labelY - label.Anchor) > 1)
                            g.DrawLine(pen, label.Right ? x : x + label.Width, labelY, edge, label.Anchor);
                        g.DrawString(label.Text, font, brush, new RectangleF(x, label.Top, label.Width, label.Height),
                            label.Right ? rightFormat : leftFormat);
                    }
                }
        }

        private sealed class Annotation
        {
            public int Tick;
            public string Text;
            public Color Color;
            public bool Right;
            public Annotation(int tick, string text, Color color, bool right = false) { Tick = tick; Text = text; Color = color; Right = right; }
        }
        private sealed class Label
        {
            public string Text;
            public Color Color;
            public bool Right;
            public bool IsMeasure;
            public float Top, Width, Height, Anchor;
        }
        private sealed class Area
        {
            public double Start, End;
            public string Title;
        }
        private sealed class Meter
        {
            public int Tick, Numerator, Denominator;
        }
        private sealed class GridMark
        {
            public int Tick, MeasureNumber;
        }

        private static List<GridMark> BuildGrid(C2sChart chart, int endTick)
        {
            var result = new List<GridMark>();
            int measure = 0, index = 0;
            long tick = 0;
            while (tick < endTick)
            {
                while (index + 1 < chart.Meters.Count && chart.Meters[index + 1].Tick <= tick) index++;
                var signature = chart.Meters[index];
                double beat = chart.Resolution / (double)signature.Denominator;
                long next = tick + Math.Max(1, (long)Math.Round(beat * signature.Numerator));
                if (index + 1 < chart.Meters.Count) next = Math.Min(next, chart.Meters[index + 1].Tick);
                result.Add(new GridMark { Tick = checked((int)tick), MeasureNumber = measure++ });
                for (int b = 1; b < signature.Numerator; b++)
                {
                    long beatTick = tick + (long)Math.Round(beat * b);
                    if (beatTick >= next) break;
                    result.Add(new GridMark { Tick = checked((int)beatTick), MeasureNumber = -1 });
                    if (result.Count > 1000000) throw ImageTooLarge();
                }
                tick = next;
                if (result.Count > 1000000) throw ImageTooLarge();
            }
            return result;
        }

        private sealed class C2sChart
        {
            public int Resolution = 384;
            public double DefaultBpm = 120;
            public readonly List<Row> Rows = new List<Row>();
            public List<Meter> Meters;

            public static C2sChart Parse(string text)
            {
                var chart = new C2sChart();
                int numerator = 4, denominator = 4;
                var supported = new HashSet<string> { "TAP", "CHR", "FLK", "MNE", "HLD", "HXD", "SLD", "SLC", "SXD", "SXC",
                    "AIR", "AUR", "AUL", "ADW", "ADR", "ADL", "AHD", "AHX", "ASC", "ASD", "ALD", "BPM", "MET", "SFL", "SLP", "SLA" };
                using (var reader = new StringReader(text))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var fields = line.Trim().TrimStart('\uFEFF').Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (fields.Length == 0) continue;
                        var row = new Row { Fields = fields, Tag = fields[0].ToUpperInvariant() };
                        if (row.Tag == "RESOLUTION") chart.Resolution = row.Integer(1);
                        else if (row.Tag == "BPM_DEF") chart.DefaultBpm = row.Number(1);
                        else if (row.Tag == "MET_DEF") { denominator = row.Integer(1); numerator = row.Integer(2); }
                        else if (supported.Contains(row.Tag)) chart.Rows.Add(row);
                    }
                }
                if (chart.Resolution <= 0) throw new FormatException("C2S RESOLUTION 必须大于 0。");
                foreach (var row in chart.Rows)
                {
                    row.Tick = checked(row.Integer(1) * chart.Resolution + row.Integer(2));
                    if (row.Tick < 0) throw new FormatException("C2S 时间不能为负数。");
                }
                chart.Meters = chart.Rows.Where(r => r.Tag == "MET")
                    .Select(r => new Meter { Tick = r.Tick, Denominator = Math.Max(1, r.Integer(3)), Numerator = Math.Max(1, r.Integer(4)) })
                    .OrderBy(m => m.Tick).GroupBy(m => m.Tick).Select(g => g.Last()).ToList();
                if (chart.Meters.Count == 0 || chart.Meters[0].Tick != 0)
                    chart.Meters.Insert(0, new Meter { Tick = 0, Numerator = Math.Max(1, numerator), Denominator = Math.Max(1, denominator) });
                return chart;
            }
        }

        private sealed class Row
        {
            public string Tag;
            public string[] Fields;
            public int Tick;
            public bool GroundSlide => Tag == "SLD" || Tag == "SLC" || Tag == "SXD" || Tag == "SXC";
            public bool AirSlide => Tag == "ASD" || Tag == "ASC";
            public bool IsNote => Tag != "BPM" && Tag != "MET" && Tag != "SFL" && Tag != "SLP" && Tag != "SLA";
            public string Token(int index, string fallback = "") => index < Fields.Length ? Fields[index].ToUpperInvariant() : fallback;
            public float Number(int index)
            {
                if (index >= Fields.Length || !float.TryParse(Fields[index], NumberStyles.Float, CultureInfo.InvariantCulture, out float number)
                    || float.IsNaN(number) || float.IsInfinity(number))
                    throw new FormatException("C2S " + Tag + " 字段 " + index + " 无效。");
                return number;
            }
            public int Integer(int index) => checked((int)Number(index));
            public int EndTick
            {
                get
                {
                    int duration = GroundSlide || Tag == "HLD" || Tag == "HXD" || Tag == "SLA" ? Integer(5)
                        : AirSlide || Tag == "ALD" ? Integer(7)
                        : Tag == "AHD" || Tag == "AHX" ? Integer(6)
                        : Tag == "SFL" || Tag == "SLP" ? Integer(3) : 0;
                    return checked(Tick + Math.Max(0, duration));
                }
            }
            public float EndLane => GroundSlide ? Number(6) : AirSlide || Tag == "ALD" ? Number(8) : Number(3);
            public float EndWidth => GroundSlide ? (Fields.Length > 7 ? Number(7) : Number(4)) : AirSlide || Tag == "ALD" ? Number(9) : Number(4);
        }

        private sealed class Timeline
        {
            internal sealed class Change
            {
                public int Tick;
                public double Bpm, Position, Rate;
            }
            public readonly List<Change> Changes;
            public Timeline(C2sChart chart)
            {
                Changes = chart.Rows.Where(r => r.Tag == "BPM").Select(r => new Change { Tick = r.Tick, Bpm = r.Number(3) })
                    .Where(p => p.Bpm > 0).OrderBy(p => p.Tick).GroupBy(p => p.Tick).Select(p => p.Last()).ToList();
                if (Changes.Count == 0 || Changes[0].Tick != 0)
                    Changes.Insert(0, new Change { Tick = 0, Bpm = chart.DefaultBpm > 0 ? chart.DefaultBpm : 120 });
                for (int i = 0; i < Changes.Count; i++)
                {
                    var change = Changes[i];
                    change.Rate = 576.0 / chart.Resolution * Changes[0].Bpm / change.Bpm;
                    if (i > 0)
                    {
                        var previous = Changes[i - 1];
                        change.Position = previous.Position + (change.Tick - previous.Tick) * previous.Rate;
                    }
                }
            }
            public double At(int tick)
            {
                int lo = 0, hi = Changes.Count - 1;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (Changes[mid].Tick <= tick) lo = mid;
                    else hi = mid - 1;
                }
                var change = Changes[lo];
                return change.Position + (tick - change.Tick) * change.Rate;
            }
        }

        private struct Node
        {
            public int Tick;
            public float Lane, Width;
            public Node(int tick, float lane, float width) { Tick = tick; Lane = lane; Width = width; }
        }
        private sealed class Shape
        {
            public PointF[] Points;
            public Color Color;
            public int Layer;
            public double Start, End;
            public bool Long, Rounded, Outline;
        }
        private sealed class Scene
        {
            public readonly List<Shape> Shapes = new List<Shape>();
            public readonly List<Annotation> Annotations = new List<Annotation>();
            public readonly List<Area> Areas = new List<Area>();
            public readonly Timeline Time;
            public int EndTick;
            private readonly HashSet<string> arrows = new HashSet<string>();
            public Scene(Timeline timeline) { Time = timeline; }
            private void Add(PointF[] points, Color color, int layer, int start, int end, bool isLong, bool rounded = false, bool outline = false)
            {
                EndTick = Math.Max(EndTick, end);
                if (color.A == 0) return;
                Shapes.Add(new Shape { Points = points, Color = color, Layer = layer,
                    Start = Time.At(start), End = Time.At(end), Long = isLong, Rounded = rounded, Outline = outline });
                if (Shapes.Count > 1000000) throw ImageTooLarge();
            }
            public void Note(int tick, float lane, float width, Color color, int layer, float height = NoteHeight, float offset = 0, bool outline = false)
            {
                float x = lane * LaneWidth + 1, right = Math.Max(x + 1, (lane + width) * LaneWidth - 1);
                float y = (float)Time.At(tick) + offset;
                Add(new[] { new PointF(x, y), new PointF(right, y), new PointF(right, y + height), new PointF(x, y + height) }, color, layer, tick, tick, false, true, outline);
            }
            public void Ribbon(Node[] nodes, Color color, int layer, bool centerOnly, float offset = 0)
            {
                EndTick = Math.Max(EndTick, nodes.Max(p => p.Tick));
                if (nodes.Length < 2 || color.A == 0) return;
                var expanded = new List<Node> { nodes[0] };
                for (int i = 1; i < nodes.Length; i++)
                {
                    var from = nodes[i - 1];
                    var to = nodes[i];
                    foreach (var bpm in Time.Changes.Where(p => p.Tick > from.Tick && p.Tick < to.Tick))
                    {
                        double ratio = (bpm.Tick - from.Tick) / (double)(to.Tick - from.Tick);
                        expanded.Add(new Node(bpm.Tick, Lerp(from.Lane, to.Lane, ratio), Lerp(from.Width, to.Width, ratio)));
                    }
                    expanded.Add(to);
                }
                var left = new List<PointF>();
                var right = new List<PointF>();
                foreach (var node in expanded)
                {
                    float center = (node.Lane + node.Width / 2) * LaneWidth;
                    float y = (float)Time.At(node.Tick) + offset;
                    left.Add(new PointF(centerOnly ? center - GuideWidth / 2 : node.Lane * LaneWidth + 1, y));
                    right.Add(new PointF(centerOnly ? center + GuideWidth / 2 : (node.Lane + node.Width) * LaneWidth - 1, y));
                }
                right.Reverse();
                Add(left.Concat(right).ToArray(), color, layer, nodes[0].Tick, nodes[nodes.Length - 1].Tick, true);
            }
            /// <summary>倾斜激光的发射位置：shootLane 处尖端朝下的小三角形，并以细线连到起点中心 centerLane。</summary>
            public void ShootMarker(int tick, float centerLane, float shootLane, Color color, int layer)
            {
                float x = shootLane * LaneWidth, center = centerLane * LaneWidth;
                float y = (float)Time.At(tick) + NoteHeight / 2;
                Add(new[] { new PointF(Math.Min(x, center), y - 0.75f), new PointF(Math.Max(x, center), y - 0.75f),
                    new PointF(Math.Max(x, center), y + 0.75f), new PointF(Math.Min(x, center), y + 0.75f) }, color, layer, tick, tick, false);
                Add(new[] { new PointF(x - 4, y + 4), new PointF(x + 4, y + 4), new PointF(x, y - 4) }, color, layer, tick, tick, false);
            }
            /// <summary>沿 Slide 左/右边界绘制细带。</summary>
            public void Edge(Node[] nodes, bool leftSide, Color color, int layer, float thickness = 3)
            {
                EndTick = Math.Max(EndTick, nodes.Max(p => p.Tick));
                if (nodes.Length < 2 || color.A == 0) return;
                var outer = new List<PointF>();
                var inner = new List<PointF>();
                foreach (var node in nodes)
                {
                    float x = leftSide ? node.Lane * LaneWidth + 1 : (node.Lane + node.Width) * LaneWidth - 1;
                    float y = (float)Time.At(node.Tick);
                    outer.Add(new PointF(x, y));
                    inner.Add(new PointF(leftSide ? x + thickness : x - thickness, y));
                }
                inner.Reverse();
                Add(outer.Concat(inner).ToArray(), color, layer, nodes[0].Tick, nodes[nodes.Length - 1].Tick, true);
            }
            public void Arrow(int tick, float lane, float width, bool down, int skew, Color color)
            {
                string key = string.Join("/", tick, lane, width, down, skew, color.ToArgb());
                if (!arrows.Add(key)) return;
                float x = lane * LaneWidth + 1, w = width * LaneWidth - 2;
                float y = (float)Time.At(tick) + NoteHeight / 2;
                Func<float, float, PointF> point = (u, v) => new PointF(x + u * w + skew * 0.7002075f * v * 15, y + v * 15);
                Add(new[] { point(0, 0), point(1, 0), point(1, 1), point(0, 1) }, Opacity(color, 51), 70, tick, tick, false);
                var polygon = down
                    ? new[] { point(.2f, 1), point(.8f, 1), point(.8f, .4f), point(.5f, 0), point(.2f, .4f) }
                    : new[] { point(.2f, 0), point(.8f, 0), point(.8f, .6f), point(.5f, 1), point(.2f, .6f) };
                Add(polygon, color, 70, tick, tick, false);
            }
        }
    }
}
