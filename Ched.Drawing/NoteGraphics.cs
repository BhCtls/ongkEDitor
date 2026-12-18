using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;

using Ched.Core.Notes;

namespace Ched.Drawing
{
    public static class NoteGraphics
    {
        public static void DrawTap(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawTappableNote(rect, dc.ColorProfile.TapColor, dc.ColorProfile.BorderColor);
        }

        public static void DrawExTap(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawTappableNote(rect, dc.ColorProfile.ExTapColor, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// BELL（ExTAP の見た目のまま角丸を最大にしたカプセル形）を描画します。
        /// </summary>
        public static void DrawBell(this DrawingContext dc, RectangleF rect)
        {
            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            dc.Graphics.DrawTappableNoteCapsule(rect, dc.ColorProfile.ExTapColor, dc.ColorProfile.BorderColor);
            dc.Graphics.SmoothingMode = prevMode;
        }

        public static void DrawFlick(this DrawingContext dc, RectangleF rect)
        {
            var foregroundRect = new RectangleF(rect.Left + rect.Width / 4, rect.Top, rect.Width / 2, rect.Height);
            dc.Graphics.DrawNoteBase(rect, dc.ColorProfile.FlickColor.Item1);
            dc.Graphics.DrawNoteBase(foregroundRect, dc.ColorProfile.FlickColor.Item2);
            dc.Graphics.DrawBorder(rect, dc.ColorProfile.BorderColor);
            dc.Graphics.DrawTapSymbol(foregroundRect);
        }

        public static void DrawDamage(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawSquarishNote(rect, dc.ColorProfile.DamageColor, dc.ColorProfile.BorderColor);
        }

        public static void DrawHoldBegin(this DrawingContext dc, RectangleF rect)
        {
            dc.DrawHoldEnd(rect);
            dc.Graphics.DrawTapSymbol(rect);
        }

        public static void DrawHoldEnd(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawNote(rect, dc.ColorProfile.HoldColor, dc.ColorProfile.BorderColor);
        }

        public static void DrawHoldBackground(this DrawingContext dc, RectangleF rect)
        {
            Color BackgroundEdgeColor = dc.ColorProfile.HoldBackgroundColor.DarkColor;
            Color BackgroundMiddleColor = dc.ColorProfile.HoldBackgroundColor.LightColor;

            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new LinearGradientBrush(rect, BackgroundEdgeColor, BackgroundMiddleColor, LinearGradientMode.Vertical))
            {
                var blend = new ColorBlend(4)
                {
                    Colors = new Color[] { BackgroundEdgeColor, BackgroundMiddleColor, BackgroundMiddleColor, BackgroundEdgeColor },
                    Positions = new float[] { 0.0f, 0.3f, 0.7f, 1.0f }
                };
                brush.InterpolationColors = blend;
                dc.Graphics.FillRectangle(brush, rect);
            }
            dc.Graphics.SmoothingMode = prevMode;
        }

        /// <summary>
        /// SLA（Soflan Area）の背景領域を半透明色で描画します。
        /// </summary>
        public static void DrawSlaBackground(this DrawingContext dc, RectangleF rect, Color channelColor)
        {
            int alpha = dc.ColorProfile.SlaBackgroundAlpha;
            var fillColor = Color.FromArgb(alpha, channelColor);
            var borderColor = Color.FromArgb(Math.Min(255, alpha * 3), channelColor);

            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(fillColor))
            {
                dc.Graphics.FillRectangle(brush, rect);
            }
            using (var pen = new Pen(borderColor, 1f))
            {
                dc.Graphics.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
            }
            dc.Graphics.SmoothingMode = prevMode;
        }

        public static void DrawSlideBegin(this DrawingContext dc, RectangleF rect, bool isStartExTap = false)
        {
            if (isStartExTap)
            {
                dc.Graphics.DrawNote(rect, dc.ColorProfile.ExTapColor, dc.ColorProfile.BorderColor);
            }
            else
            {
                dc.DrawSlideStep(rect);
            }
            dc.Graphics.DrawTapSymbol(rect);
        }

        public static void DrawSlideStep(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawNote(rect, dc.ColorProfile.SlideColor, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// 不可視のSlideStepノートを描画します（透明内部＋白色外枠）。
        /// </summary>
        public static void DrawSlideStepInvisible(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawBorder(rect, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// ベジェ曲線制御点を描画します。
        /// </summary>
        public static void DrawSlideCurve(this DrawingContext dc, RectangleF rect)
        {
            var color = dc.ColorProfile.SlideCurveColor ?? new GradientColor(Color.Magenta, Color.Purple);
            dc.Graphics.DrawNote(rect, color, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// Fit 曲線制御点を描画します。
        /// SlideCurve（マゼンタ）より明るい水色で区別します。
        /// </summary>
        public static void DrawSlideFitCurve(this DrawingContext dc, RectangleF rect)
        {
            var color = dc.ColorProfile.SlideFitColor ?? new GradientColor(Color.FromArgb(100, 200, 255), Color.FromArgb(180, 230, 255));
            dc.Graphics.DrawNote(rect, color, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// Stair 曲線制御点を描画します（青緑）。
        /// </summary>
        public static void DrawSlideStair(this DrawingContext dc, RectangleF rect)
        {
            var color = dc.ColorProfile.SlideStairColor ?? new GradientColor(Color.FromArgb(0, 140, 150), Color.FromArgb(110, 220, 225));
            dc.Graphics.DrawNote(rect, color, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// Symmetry 曲線制御点を描画します（オレンジ）。
        /// </summary>
        public static void DrawSlideSymmetry(this DrawingContext dc, RectangleF rect)
        {
            var color = dc.ColorProfile.SlideSymmetryColor ?? new GradientColor(Color.FromArgb(255, 140, 0), Color.FromArgb(255, 200, 80));
            dc.Graphics.DrawNote(rect, color, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// RGB 手柄：SlideCurve 的粉色手柄左右三等分，弯曲的颜色那一份换成该色（左 = 红，中 = 绿，右 = 蓝）。
        /// 例如 RgbGB 为 粉 / 绿 / 蓝，RgbG 为 粉 / 绿 / 粉。Rgb（无，三条线都弯曲）全粉。
        /// </summary>
        public static void DrawSlideRgb(this DrawingContext dc, RectangleF rect, SlideCurveType type)
        {
            var pink = dc.ColorProfile.SlideCurveColor ?? new GradientColor(Color.Magenta, Color.Purple);
            if (type == SlideCurveType.Rgb)
            {
                dc.Graphics.DrawNote(rect, pink, dc.ColorProfile.BorderColor);
                return;
            }
            var red = ToGradient(dc.ColorProfile.SlideLeftEdgeColor);
            var green = ToGradient(dc.ColorProfile.SlideLineColor.IsEmpty ? Color.FromArgb(0, 200, 0) : dc.ColorProfile.SlideLineColor);
            var blue = ToGradient(dc.ColorProfile.SlideRightEdgeColor);
            var thirds = new[]
            {
                SlideCurveTypes.BendsRed(type) ? red : pink,
                SlideCurveTypes.BendsGreen(type) ? green : pink,
                SlideCurveTypes.BendsBlue(type) ? blue : pink
            };

            // 宽度为负的手柄也按画面上的左 / 中 / 右三分
            float left = Math.Min(rect.Left, rect.Right), width = Math.Abs(rect.Width);
            var state = dc.Graphics.Save();
            for (int i = 0; i < 3; i++)
            {
                dc.Graphics.SetClip(new RectangleF(left + width * i / 3f, rect.Top - 1, width / 3f, rect.Height + 2));
                dc.Graphics.DrawNote(rect, thirds[i], dc.ColorProfile.BorderColor);
            }
            dc.Graphics.Restore(state);
        }

        /// <summary>单色 → 手柄用的渐变（暗端为原色的 75%）。</summary>
        private static GradientColor ToGradient(Color color)
        {
            return new GradientColor(Color.FromArgb(color.A, color.R * 3 / 4, color.G * 3 / 4, color.B * 3 / 4), color);
        }

        /// <summary>
        /// Function 曲線制御点を描画します（黄緑）。
        /// </summary>
        public static void DrawSlideFunction(this DrawingContext dc, RectangleF rect)
        {
            var color = dc.ColorProfile.SlideFunctionColor ?? new GradientColor(Color.FromArgb(120, 200, 0), Color.FromArgb(200, 255, 100));
            dc.Graphics.DrawNote(rect, color, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// Crushノートを描画します（Tap同様の円角矩形、t軸と平行な「幅」を1/3縮小、紫色80%透明度・境界線なし）。
        /// </summary>
        public static void DrawCrushNote(this DrawingContext dc, RectangleF rect)
        {
            // 縮小するのは Lanewidth（長さ）ではなく、t軸と平行な「幅」= 矩形の高さ方向
            // 高さを 1/3 縮小し、t軸方向の中心に寄せる
            float shrunkHeight = rect.Height * 2f / 3f;
            var shrunkRect = new RectangleF(rect.Left, rect.Top + (rect.Height - shrunkHeight) / 2f, rect.Width, shrunkHeight);

            // 紫色を 80% 透明度（アルファ 0.8）に設定
            const int Crushalpha = 204;
            var darkColor = Color.FromArgb(Crushalpha, dc.ColorProfile.CrushColor.DarkColor);
            var lightColor = Color.FromArgb(Crushalpha, dc.ColorProfile.CrushColor.LightColor);

            // Tap 同様の円角矩形、塗りつぶしのみ（境界線を一切描画しない）
            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = shrunkRect.ToRoundedPath(shrunkRect.Height * 0.3f))
            {
                using (var brush = new LinearGradientBrush(shrunkRect, darkColor, lightColor, LinearGradientMode.Vertical))
                {
                    dc.Graphics.FillPath(brush, path);
                }
            }
            dc.Graphics.SmoothingMode = prevMode;
        }

        /// <summary>
        /// Crushのラインを描画します（既定の CrushLineColor を使用）。
        /// </summary>
        public static void DrawCrushLine(this DrawingContext dc, float xStart, float yStart, float xEnd, float yEnd, float noteHeight)
        {
            dc.DrawCrushLine(xStart, yStart, xEnd, yEnd, noteHeight, dc.ColorProfile.CrushLineColor);
        }

        /// <summary>
        /// Crushのラインを指定色で描画します。
        /// </summary>
        public static void DrawCrushLine(this DrawingContext dc, float xStart, float yStart, float xEnd, float yEnd, float noteHeight, Color lineColor)
        {
            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(lineColor, noteHeight * 0.6f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                dc.Graphics.DrawLine(pen, xStart, yStart, xEnd, yEnd);
            }
            dc.Graphics.SmoothingMode = prevMode;
        }

        /// <summary>
        /// SLIDEの背景を描画します。
        /// </summary>
        /// <param name="dc">処理対象の<see cref="DrawingContext"/></param>
        /// <param name="steps">全ての中継点位置からなるリスト</param>
        /// <param name="visibleSteps">可視中継点のY座標からなるリスト</param>
        /// <param name="noteHeight">ノート描画高さ</param>
        /// <param name="centerlineColor">中央線の色。Color.Transparent で非表示、Color.Empty で既定色。彩色线（Colorful）では線の色。</param>
        /// <param name="missingColor">通常Slideで描画しない色の線。</param>
        /// <param name="laneUnit">1 レーン分の幅(px)。激光の芯の幅(widthDraw)をレーン幅から求めるのに使う。0 なら判定幅の半分。</param>
        public static void DrawSlideBackground(this DrawingContext dc, IEnumerable<SlideStepElement> steps, IEnumerable<float> visibleSteps, float noteHeight, Color centerlineColor = default(Color), SlideVariant variant = SlideVariant.Normal, SlideMissingColor missingColor = SlideMissingColor.None, float laneUnit = 0)
        {
            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            // 背景不再依赖可视中继点：只有不可视中继点的 Slide 也能完整绘制（visibleSteps 仅为兼容旧调用保留）
            var orderedSteps = steps.OrderBy(p => p.Point.Y).ToList();
            if (orderedSteps.Count < 2)
            {
                dc.Graphics.SmoothingMode = prevMode;
                return;
            }

            var leftPoints = orderedSteps.Select(p => p.Point).ToArray();
            var rightPoints = orderedSteps.Select(p => new PointF(p.Point.X + p.Width, p.Point.Y)).ToArray();

            if (variant == SlideVariant.Field)
            {
                // 場地Slide: 黒い腹部 + ピンク(左)/紫(右)の境界線。片側の壁が欠けている場合は腹部なしで残りの壁だけ描く
                bool lacksLeft = SlideMissingColors.Lacks(missingColor, LineKind.LeftSide);
                bool lacksRight = SlideMissingColors.Lacks(missingColor, LineKind.RightSide);
                if (!lacksLeft && !lacksRight)
                {
                    using (var path = new GraphicsPath())
                    {
                        path.AddPolygon(leftPoints.Concat(rightPoints.Reverse()).ToArray());
                        using (var brush = new SolidBrush(dc.ColorProfile.FieldSlideBodyColor))
                        {
                            dc.Graphics.FillPath(brush, path);
                        }
                    }
                }
                float edgeWidth = FieldWallWidth(noteHeight);
                using (var leftPen = new Pen(dc.ColorProfile.FieldSlideLeftColor, edgeWidth))
                using (var rightPen = new Pen(dc.ColorProfile.FieldSlideRightColor, edgeWidth))
                {
                    // 境界線を腹部の内側へ寄せる(レーン分割線に隠れないように)
                    if (!lacksLeft) dc.Graphics.DrawLines(leftPen, InsetPoints(leftPoints, edgeWidth / 2));
                    if (!lacksRight) dc.Graphics.DrawLines(rightPen, InsetPoints(rightPoints, -edgeWidth / 2));
                }
                dc.Graphics.SmoothingMode = prevMode;
                return;
            }

            if (variant == SlideVariant.Beam)
            {
                // 激光: 判定幅(widthJudge)は半透明の実心腹部、描画幅(widthDraw)はより明るい芯
                using (var brush = new SolidBrush(dc.ColorProfile.BeamBodyColor))
                {
                    dc.Graphics.FillPolygon(brush, leftPoints.Concat(rightPoints.Reverse()).ToArray());
                }
                var coreWidths = orderedSteps.Select(p => p.Width * (laneUnit > 0 ? BeamWidths.DrawRatio(p.Width / laneUnit) : 0.5f)).ToList();
                var coreLeft = orderedSteps.Select((p, i) => new PointF(p.Point.X + (p.Width - coreWidths[i]) / 2, p.Point.Y));
                var coreRight = orderedSteps.Select((p, i) => new PointF(p.Point.X + (p.Width + coreWidths[i]) / 2, p.Point.Y));
                using (var brush = new SolidBrush(dc.ColorProfile.BeamCoreColor))
                {
                    dc.Graphics.FillPolygon(brush, coreLeft.Concat(coreRight.Reverse()).ToArray());
                }
                dc.Graphics.SmoothingMode = prevMode;
                return;
            }

            if (variant == SlideVariant.Colorful)
            {
                // 彩色线: centerlineColor が線の色。腹部は塗らず、中央に線だけを描く
                using (var pen = new Pen(Color.FromArgb(255, centerlineColor), noteHeight * 0.5f))
                {
                    dc.Graphics.DrawLines(pen, orderedSteps.Select(p => new PointF(p.Point.X + p.Width / 2, p.Point.Y)).ToArray());
                }
                dc.Graphics.SmoothingMode = prevMode;
                return;
            }

            // 通常Slide: 左境界=赤 / 中央線=緑 / 右境界=青 の3本線（欠けている色は描かない）
            float lineWidth = noteHeight * 0.4f;
            if (!SlideMissingColors.Lacks(missingColor, LineKind.Red))
            {
                using (var leftPen = new Pen(dc.ColorProfile.SlideLeftEdgeColor, lineWidth))
                    dc.Graphics.DrawLines(leftPen, InsetPoints(leftPoints, lineWidth / 2));
            }
            if (!SlideMissingColors.Lacks(missingColor, LineKind.Blue))
            {
                using (var rightPen = new Pen(dc.ColorProfile.SlideRightEdgeColor, lineWidth))
                    dc.Graphics.DrawLines(rightPen, InsetPoints(rightPoints, -lineWidth / 2));
            }

            if (centerlineColor != Color.Transparent && !SlideMissingColors.Lacks(missingColor, LineKind.Green))
            {
                Color lineColor = centerlineColor == Color.Empty
                    ? dc.ColorProfile.SlideLineColor
                    : centerlineColor;
                using (var pen = new Pen(lineColor, noteHeight * 0.4f))
                {
                    dc.Graphics.DrawLines(pen, orderedSteps.Select(p => new PointF(p.Point.X + p.Width / 2, p.Point.Y)).ToArray());
                }
            }

            dc.Graphics.SmoothingMode = prevMode;
        }

        /// <summary>
        /// 倾斜激光的发射位置标记：发射位置处朝下的三角形，并以虚线连到激光起点的中心。
        /// </summary>
        public static void DrawBeamShootMarker(this DrawingContext dc, PointF shoot, PointF target, float size)
        {
            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var color = Color.FromArgb(255, dc.ColorProfile.BeamCoreColor);
            using (var pen = new Pen(color, Math.Max(1f, size * 0.2f)) { DashStyle = DashStyle.Dash })
            {
                dc.Graphics.DrawLine(pen, shoot, target);
            }
            using (var brush = new SolidBrush(color))
            {
                // 谱面坐标 Y 轴向上（时间方向），尖端朝向判定线
                dc.Graphics.FillPolygon(brush, new[]
                {
                    new PointF(shoot.X - size / 2, shoot.Y + size / 2),
                    new PointF(shoot.X + size / 2, shoot.Y + size / 2),
                    new PointF(shoot.X, shoot.Y - size / 2)
                });
            }
            dc.Graphics.SmoothingMode = prevMode;
        }

        private static PointF[] InsetPoints(PointF[] points, float dx)
        {
            return points.Select(p => new PointF(p.X + dx, p.Y)).ToArray();
        }

        /// <summary>场地 Slide 墙壁线的线宽。</summary>
        private static float FieldWallWidth(float noteHeight)
        {
            return Math.Max(1f, noteHeight * 0.25f);
        }

        /// <summary>
        /// exside（EX墙）区间：在墙壁线的同一位置画一条更亮、宽 1px 的线把它盖住（不再画发光）。
        /// points 是墙所在的 lane 边界（未内收）的坐标；与 <see cref="DrawSlideBackground"/> 一样向腹部内侧收半个线宽，
        /// 右墙再减去 borderThickness（腹部宽度 = lane 数 × 单位宽 − borderThickness）。
        /// </summary>
        public static void DrawExWall(this DrawingContext dc, PointF[] points, bool rightSide, float noteHeight, float borderThickness)
        {
            float wallWidth = FieldWallWidth(noteHeight);
            var line = InsetPoints(points, rightSide ? -(wallWidth / 2 + borderThickness) : wallWidth / 2);
            var color = rightSide ? dc.ColorProfile.FieldSlideRightExColor : dc.ColorProfile.FieldSlideLeftExColor;
            using (var pen = new Pen(color, wallWidth + 1f) { LineJoin = LineJoin.Round })
            {
                dc.Graphics.DrawLines(pen, line);
            }
        }

        public static GraphicsPath GetSlideBackgroundPath(float width1, float width2, float x1, float y1, float x2, float y2)
        {
            var path = new GraphicsPath();
            path.AddPolygon(new PointF[]
            {
                new PointF(x1, y1),
                new PointF(x1 + width1, y1),
                new PointF(x2 + width2, y2),
                new PointF(x2, y2)
            });
            return path;
        }

        public static void DrawBorder(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawBorder(rect, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// 子弹的显示尺寸。width 为圆形的直径，其余形状按比例取宽高（竖长）。
        /// </summary>
        public static SizeF GetBulletSize(BulletShape shape, float width)
        {
            switch (shape)
            {
                case BulletShape.Trapezoid: return new SizeF(width * 0.8f, width * 1.5f);
                case BulletShape.Needle: return new SizeF(width * 0.8f, width * 1.8f);
                default: return new SizeF(width, width);
            }
        }

        /// <summary>子弹的显示尺寸（按样式取形状）。</summary>
        public static SizeF GetBulletSize(BulletVariant variant, float width)
        {
            return GetBulletSize(BulletVariants.GetShape(variant), width);
        }

        /// <summary>BELL 的颜色（谱面与工具栏图标都画成这个颜色的圆形子弹）。</summary>
        public static readonly Color BellColor = Color.FromArgb(255, 236, 68);

        /// <summary>子弹颜色：常规 = 粉、紫色、橙色。</summary>
        public static Color GetBulletColor(BulletVariant variant)
        {
            switch (BulletVariants.GetColor(variant))
            {
                case BulletColor.Purple: return Color.FromArgb(150, 70, 255);
                case BulletColor.Orange: return Color.FromArgb(255, 150, 40);
                default: return Color.FromArgb(255, 40, 170);
            }
        }

        /// <summary>
        /// 子弹を描画します（按样式取形状与颜色）。
        /// </summary>
        /// <param name="center">子弹的中心</param>
        /// <param name="width">显示宽度（圆形的直径）</param>
        /// <param name="yAxisUp">坐标系的 Y 轴是否朝上（谱面描画时为 true）。决定“朝下”的方向</param>
        public static void DrawBullet(this Graphics g, PointF center, float width, BulletVariant variant, bool yAxisUp)
        {
            g.DrawBullet(center, width, BulletVariants.GetShape(variant), GetBulletColor(variant), yAxisUp);
        }

        /// <summary>
        /// 子弹を描画します（直接指定形状与颜色，不依赖 <see cref="BulletVariant"/>；供图标等场合复用）。
        /// 圆形为圆环，梯形为上宽下窄的梯形，针型为朝下的三角形，外侧带一圈光晕。
        /// </summary>
        /// <param name="center">子弹的中心</param>
        /// <param name="width">显示宽度（圆形的直径）</param>
        /// <param name="yAxisUp">坐标系的 Y 轴是否朝上（谱面描画时为 true）。决定“朝下”的方向</param>
        public static void DrawBullet(this Graphics g, PointF center, float width, BulletShape shape, Color color, bool yAxisUp)
        {
            var prevMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var light = BlendColor(color, Color.White, 0.6f);
            var size = GetBulletSize(shape, width);
            float down = yAxisUp ? -1 : 1;
            float top = center.Y - down * size.Height / 2;
            float bottom = center.Y + down * size.Height / 2;

            if (shape == BulletShape.Circle)
            {
                var rect = new RectangleF(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);
                float ring = Math.Max(1.5f, size.Width * 0.22f);
                var ringRect = rect.Expand(-ring / 2);
                using (var hole = new SolidBrush(Color.FromArgb(150, 30, 0, 30)))
                using (var glow = new Pen(Color.FromArgb(90, color), ring * 1.8f))
                using (var pen = new Pen(color, ring))
                using (var highlight = new Pen(light, Math.Max(1f, ring * 0.3f)))
                {
                    g.FillEllipse(hole, ringRect);
                    g.DrawEllipse(glow, ringRect);
                    g.DrawEllipse(pen, ringRect);
                    g.DrawEllipse(highlight, ringRect);
                }
                g.SmoothingMode = prevMode;
                return;
            }

            PointF[] points;
            PointF lightCenter;
            if (shape == BulletShape.Trapezoid)
            {
                points = new[]
                {
                    new PointF(center.X - size.Width / 2, top),
                    new PointF(center.X + size.Width / 2, top),
                    new PointF(center.X + size.Width * 0.3f, bottom),
                    new PointF(center.X - size.Width * 0.3f, bottom)
                };
                lightCenter = center;
            }
            else
            {
                points = new[]
                {
                    new PointF(center.X - size.Width / 2, top),
                    new PointF(center.X + size.Width / 2, top),
                    new PointF(center.X, bottom)
                };
                // 针尖一侧更亮
                lightCenter = new PointF(center.X, center.Y + down * size.Height * 0.15f);
            }

            using (var glow = new Pen(Color.FromArgb(80, color), Math.Max(2f, width * 0.25f)) { LineJoin = LineJoin.Round })
            using (var brush = new PathGradientBrush(points) { CenterColor = light, CenterPoint = lightCenter, SurroundColors = Enumerable.Repeat(color, points.Length).ToArray() })
            using (var edge = new Pen(BlendColor(color, Color.White, 0.3f), 1) { LineJoin = LineJoin.Round })
            {
                g.DrawPolygon(glow, points);
                g.FillPolygon(brush, points);
                g.DrawPolygon(edge, points);
            }
            g.SmoothingMode = prevMode;
        }

        /// <summary>
        /// FLICK を描画します（Y 軸朝上の座標系）。横条 + 立在横条上的三道斜杠，斜杠朝滑动方向。
        /// </summary>
        /// <param name="rect">音符的矩形</param>
        /// <param name="direction">滑动方向</param>
        /// <param name="laneUnit">1 lane 的宽度</param>
        /// <param name="noteHeight">短音符的高度</param>
        /// <param name="borderColor">横条的边框色</param>
        public static void DrawFlick(this Graphics g, RectangleF rect, FlickDirection direction, float laneUnit, float noteHeight, GradientColor borderColor)
        {
            var prevMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = rect.Left + rect.Width / 2;
            float cy = rect.Top + rect.Height / 2;
            float halfW = Math.Max(rect.Width, laneUnit * 2) / 2;
            float dir = direction == FlickDirection.Left ? -1 : 1;

            // 横条压在判定线上，与普通 note 同高的直角矩形 + 标准边框：橙色边、黄色中心
            float barHeight = rect.Height;
            var bar = new RectangleF(cx - halfW, cy - barHeight / 2, halfW * 2, barHeight);
            var barEdge = Color.FromArgb(255, 140, 30);
            var barMiddle = Color.FromArgb(255, 230, 120);
            float borderWidth = barHeight * 0.1f;
            using (var brush = new LinearGradientBrush(bar, barEdge, barMiddle, LinearGradientMode.Vertical))
            using (var edgeBrush = new LinearGradientBrush(bar.Expand(borderWidth), borderColor.DarkColor, borderColor.LightColor, LinearGradientMode.Vertical))
            using (var edge = new Pen(edgeBrush, borderWidth))
            {
                brush.InterpolationColors = new ColorBlend(3)
                {
                    Colors = new[] { barEdge, barMiddle, barEdge },
                    Positions = new[] { 0f, 0.5f, 1f }
                };
                g.FillRectangle(brush, bar);
                g.DrawRectangle(edge, bar.X, bar.Y, bar.Width, bar.Height);
            }

            // 立在横条上的三道粗斜杠：向右为 "\\\"，向左镜像为 "///"；后方红、前方黄
            // 从滑动方向一端起算（"/" 靠左端，"\" 靠右端），三道斜杠分别占 lane 0-2、2-4、4-6（每道横跨 2 lane，含粗细）
            float span = laneUnit * 2;
            float thickness = laneUnit * 0.6f;
            float bottom = cy + barHeight / 2;
            float top = bottom + noteHeight * 3;
            float start = cx + dir * halfW;
            var strokeColors = new[] { Color.FromArgb(225, 45, 35), Color.FromArgb(255, 130, 30), Color.FromArgb(255, 220, 50) };
            for (int k = 0; k < 3; k++)
            {
                // b 为该斜杠下端（前方）的外侧 x，上端（后方）向内偏 2 lane
                float b = start - dir * span * k;
                var stroke = new[]
                {
                    new PointF(b - dir * span, top),
                    new PointF(b - dir * (span - thickness), top),
                    new PointF(b, bottom),
                    new PointF(b - dir * thickness, bottom)
                };
                var color = strokeColors[2 - k];
                using (var brush = new SolidBrush(color))
                using (var edge = new Pen(BlendColor(color, Color.Black, 0.4f), 1) { LineJoin = LineJoin.Round })
                {
                    g.FillPolygon(brush, stroke);
                    g.DrawPolygon(edge, stroke);
                }
            }
            g.SmoothingMode = prevMode;
        }

        /// <summary>EX化（CHIP/LONG、exside）用的半透明金色粗线，上面再叠原色线。</summary>
        public static readonly Color ExEdgeColor = Color.FromArgb(120, 255, 236, 68);

        /// <summary>
        /// chip（以及 long 的头尾）的形状。红绿蓝线上是以线为中心的小平行四边形（parallelogram 为 false 时为矩形）；
        /// 墙上是贴着墙、向场内伸出的梯形（墙侧较高）。
        /// </summary>
        public static PointF[] GetLineBoundShape(LineKind kind, float x, float y, float width, float height, bool parallelogram = true)
        {
            float h = height;
            float w = width;
            if (kind == LineKind.LeftSide || kind == LineKind.RightSide)
            {
                float inward = kind == LineKind.LeftSide ? 1 : -1;
                return new[]
                {
                    new PointF(x, y - h * 0.5f),
                    new PointF(x + inward * w, y - h * 0.25f),
                    new PointF(x + inward * w, y + h * 0.25f),
                    new PointF(x, y + h * 0.5f)
                };
            }
            float skew = parallelogram ? h * 0.5f : 0;
            return new[]
            {
                new PointF(x - w / 2 + skew, y - h / 2),
                new PointF(x + w / 2 + skew, y - h / 2),
                new PointF(x + w / 2 - skew, y + h / 2),
                new PointF(x - w / 2 - skew, y + h / 2)
            };
        }

        /// <summary>
        /// chip 形状（<see cref="GetLineBoundShape"/>）を塗ります。白い縁 + 中央の明るい横線、EX は金色の縁を重ねる。
        /// </summary>
        public static void FillLineBoundShape(this Graphics g, PointF[] shape, Color color, bool isEx = false)
        {
            using (var brush = new SolidBrush(color))
            using (var edge = new Pen(Color.White, 1))
            {
                g.FillPolygon(brush, shape);
                if (isEx)
                {
                    using (var exEdge = new Pen(ExEdgeColor, 2.5f) { LineJoin = LineJoin.Round })
                        g.DrawPolygon(exEdge, shape);
                }
                g.DrawPolygon(edge, shape);
                // 中间的横线：左右两边中点的连线，两端各缩进 20%，不碰到边
                var left = new PointF((shape[0].X + shape[3].X) / 2, (shape[0].Y + shape[3].Y) / 2);
                var right = new PointF((shape[1].X + shape[2].X) / 2, (shape[1].Y + shape[2].Y) / 2);
                const float inset = 0.2f;
                var from = new PointF(left.X + (right.X - left.X) * inset, left.Y + (right.Y - left.Y) * inset);
                var to = new PointF(right.X - (right.X - left.X) * inset, right.Y - (right.Y - left.Y) * inset);
                using (var bar = new Pen(BlendColor(color, Color.White, 0.6f), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(bar, from, to);
            }
        }

        private static Color BlendColor(Color color, Color target, float t)
        {
            return Color.FromArgb(color.A,
                (int)(color.R + (target.R - color.R) * t),
                (int)(color.G + (target.G - color.G) * t),
                (int)(color.B + (target.B - color.B) * t));
        }
    }

    public class SlideStepElement
    {
        public PointF Point { get; set; }
        public float Width { get; set; }
    }
}
