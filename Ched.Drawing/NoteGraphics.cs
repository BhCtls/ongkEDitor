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
        /// IsFitCurve が有効な Slide の可視アンカーポイントを描画します。
        /// SlideCurve（マゼンタ）より明るい水色で区別します。
        /// </summary>
        public static void DrawSlideFitCurve(this DrawingContext dc, RectangleF rect)
        {
            var color = dc.ColorProfile.SlideFitColor ?? new GradientColor(Color.FromArgb(100, 200, 255), Color.FromArgb(180, 230, 255));
            dc.Graphics.DrawNote(rect, color, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// AirSlideのラインを描画します（AIR-ACTIONガイド線と同じ太さ）。
        /// </summary>
        public static void DrawAirSlide(this DrawingContext dc, float xStart, float yStart, float xEnd, float yEnd, float noteHeight, Color renderColor)
        {
            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(renderColor, noteHeight / 2))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                dc.Graphics.DrawLine(pen, xStart, yStart, xEnd, yEnd);
            }
            dc.Graphics.SmoothingMode = prevMode;
        }

        /// <summary>
        /// AirSlideのノートを描画します（可視中継点：AirAction風の塗りつぶし＋境界線）。
        /// </summary>
        public static void DrawAirSlideNote(this DrawingContext dc, RectangleF rect)
        {
            // AirAction风：紫色渐变填充 + 边框
            using (var brush = new LinearGradientBrush(rect, dc.ColorProfile.AirActionColor.DarkColor, dc.ColorProfile.AirActionColor.LightColor, LinearGradientMode.Vertical))
            {
                dc.Graphics.FillRectangle(brush, rect);
            }
            using (var brush = new LinearGradientBrush(rect.Expand(rect.Height * 0.1f), dc.ColorProfile.BorderColor.DarkColor, dc.ColorProfile.BorderColor.LightColor, LinearGradientMode.Vertical))
            {
                using (var pen = new Pen(brush, rect.Height * 0.1f))
                {
                    dc.Graphics.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                }
            }
        }

        /// <summary>
        /// AirSlideのベジェ曲線制御点を描画します（青緑色）。
        /// </summary>
        public static void DrawAirSlideCurve(this DrawingContext dc, RectangleF rect)
        {
            var color = dc.ColorProfile.AirSlideCurveColor ?? new GradientColor(Color.FromArgb(0, 209, 178), Color.FromArgb(0, 255, 200));
            dc.Graphics.DrawNote(rect, color, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// AirSlideの不可視中継点を描画します（白色外枠のみ）。
        /// </summary>
        public static void DrawAirSlideNoteInvisible(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawBorder(rect, dc.ColorProfile.BorderColor);
        }

        /// <summary>
        /// AirSlideの背景を描画します（半透明緑色のバックグラウンドポリゴン）。
        /// </summary>
        public static void DrawAirSlideBackground(this DrawingContext dc, IEnumerable<SlideStepElement> steps)
        {
            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var orderedSteps = steps.OrderBy(p => p.Point.Y).ToList();
            if (orderedSteps.Count < 2) return;

            using (var path = new GraphicsPath())
            {
                var left = orderedSteps.Select(p => p.Point);
                var right = orderedSteps.Select(p => new PointF(p.Point.X + p.Width, p.Point.Y)).Reverse();
                path.AddPolygon(left.Concat(right).ToArray());

                Color bgColor = Color.FromArgb(64,50, 255, 48);
                using (var brush = new SolidBrush(Color.FromArgb(64, bgColor)))
                {
                    dc.Graphics.FillPath(brush, path);
                }
                using (var pen = new Pen(Color.FromArgb(128, bgColor), 1))
                {
                    dc.Graphics.DrawPath(pen, path);
                }
            }

            dc.Graphics.SmoothingMode = prevMode;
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
        /// <param name="centerlineColor">中央線の色。Color.Transparent で非表示、Color.Empty で既定色。</param>
        public static void DrawSlideBackground(this DrawingContext dc, IEnumerable<SlideStepElement> steps, IEnumerable<float> visibleSteps, float noteHeight, Color centerlineColor = default(Color), SlideVariant variant = SlideVariant.Normal)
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

            if (variant == SlideVariant.PinkPurpleField)
            {
                // 場地Slide: 黒い腹部 + ピンク(左)/紫(右)の境界線
                using (var path = new GraphicsPath())
                {
                    path.AddPolygon(leftPoints.Concat(rightPoints.Reverse()).ToArray());
                    using (var brush = new SolidBrush(dc.ColorProfile.FieldSlideBodyColor))
                    {
                        dc.Graphics.FillPath(brush, path);
                    }
                }
                float edgeWidth = Math.Max(1f, noteHeight * 0.25f);
                using (var leftPen = new Pen(dc.ColorProfile.FieldSlideLeftColor, edgeWidth))
                using (var rightPen = new Pen(dc.ColorProfile.FieldSlideRightColor, edgeWidth))
                {
                    // 境界線を腹部の内側へ寄せる(レーン分割線に隠れないように)
                    dc.Graphics.DrawLines(leftPen, InsetPoints(leftPoints, edgeWidth / 2));
                    dc.Graphics.DrawLines(rightPen, InsetPoints(rightPoints, -edgeWidth / 2));
                }
                dc.Graphics.SmoothingMode = prevMode;
                return;
            }

            // 通常Slide: 左境界=赤 / 中央線=緑 / 右境界=青 の3本線
            float lineWidth = noteHeight * 0.4f;
            using (var leftPen = new Pen(dc.ColorProfile.SlideLeftEdgeColor, lineWidth))
            using (var rightPen = new Pen(dc.ColorProfile.SlideRightEdgeColor, lineWidth))
            {
                dc.Graphics.DrawLines(leftPen, InsetPoints(leftPoints, lineWidth / 2));
                dc.Graphics.DrawLines(rightPen, InsetPoints(rightPoints, -lineWidth / 2));
            }

            if (centerlineColor != Color.Transparent)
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

        private static PointF[] InsetPoints(PointF[] points, float dx)
        {
            return points.Select(p => new PointF(p.X + dx, p.Y)).ToArray();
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

        public static void DrawAir(this DrawingContext dc, RectangleF targetNoteRect, VerticalAirDirection verticalDirection, HorizontalAirDirection horizontalDirection, Color? noteColor = null)
        {
            var targetRect = GetAirRect(targetNoteRect);
            // ノートを内包するRect(ノートの下部中心が原点)
            var box = new RectangleF(-targetRect.Width / 2, -targetRect.Height, targetRect.Width, targetRect.Height);
            // ノート形状の構成点(上向き)
            var points = new PointF[]
            {
                new PointF(box.Left, box.Bottom),
                new PointF(box.Left, box.Top + box.Height / 3),
                new PointF(box.Left + box.Width / 2 , box.Top),
                new PointF(box.Right, box.Top + box.Height / 3),
                new PointF(box.Right, box.Bottom),
                new PointF(box.Left + box.Width / 2, box.Bottom - box.Height / 3)
            };

            using (var path = new GraphicsPath())
            {
                path.AddPolygon(points);
                var prevMatrix = dc.Graphics.Transform;
                var matrix = prevMatrix.Clone();

                // 描画先の下部中心を原点にもってくる
                matrix.Translate(targetRect.Left + targetRect.Width / 2, targetRect.Top);
                // 振り上げなら上下反転(描画座標が上下逆になってるので……)
                if (verticalDirection == VerticalAirDirection.Up) matrix.Scale(1, -1);
                // 左右分で傾斜をかける
                if (horizontalDirection != HorizontalAirDirection.Center) matrix.Shear(horizontalDirection == HorizontalAirDirection.Left ? 0.5f : -0.5f, 0);
                // 振り下げでずれた高さを補正
                if (verticalDirection == VerticalAirDirection.Down) matrix.Translate(0, box.Height);

                dc.Graphics.Transform = matrix;

                using (var brush = new SolidBrush(noteColor ?? (verticalDirection == VerticalAirDirection.Down ? dc.ColorProfile.AirDownColor : dc.ColorProfile.AirUpColor)))
                {
                    dc.Graphics.FillPath(brush, path);
                }
                // 斜めになると太さが大きく出てしまう
                using (var pen = new Pen(dc.ColorProfile.BorderColor.LightColor, targetRect.Height * (horizontalDirection == HorizontalAirDirection.Center ? 0.12f : 0.1f)) { LineJoin = LineJoin.Bevel })
                {
                    dc.Graphics.DrawPath(pen, path);
                }

                dc.Graphics.Transform = prevMatrix;
            }
        }

        public static RectangleF GetAirRect(RectangleF targetNoteRect)
        {
            var targetSize = new SizeF(targetNoteRect.Width * 0.9f, targetNoteRect.Height * 3);
            var targetLocation = new PointF(targetNoteRect.Left + targetNoteRect.Width * 0.05f, targetNoteRect.Bottom + targetNoteRect.Height);
            return new RectangleF(targetLocation, targetSize);
        }

        public static void DrawAirAction(this DrawingContext dc, RectangleF rect)
        {
            using (var brush = new LinearGradientBrush(rect, dc.ColorProfile.AirActionColor.DarkColor, dc.ColorProfile.AirActionColor.LightColor, LinearGradientMode.Vertical))
            {
                dc.Graphics.FillRectangle(brush, rect);
            }
            using (var brush = new LinearGradientBrush(rect.Expand(rect.Height * 0.1f), dc.ColorProfile.BorderColor.DarkColor, dc.ColorProfile.BorderColor.LightColor, LinearGradientMode.Vertical))
            {
                using (var pen = new Pen(brush, rect.Height * 0.1f))
                {
                    dc.Graphics.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                }
            }
        }

        public static void DrawAirStep(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawNote(rect, dc.ColorProfile.AirStepColor, dc.ColorProfile.BorderColor);
        }

        public static void DrawAirHoldLine(this DrawingContext dc, float x, float y1, float y2, float noteHeight)
        {
            using (var pen = new Pen(dc.ColorProfile.AirHoldLineColor, noteHeight / 2))
            {
                dc.Graphics.DrawLine(pen, x, y1, x, y2);
            }
        }

        public static void DrawBorder(this DrawingContext dc, RectangleF rect)
        {
            dc.Graphics.DrawBorder(rect, dc.ColorProfile.BorderColor);
        }
    }

    public class SlideStepElement
    {
        public PointF Point { get; set; }
        public float Width { get; set; }
    }
}
