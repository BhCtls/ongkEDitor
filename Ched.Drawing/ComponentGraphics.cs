using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Drawing
{
    internal static class ComponentGraphics
    {
        public static void DrawTappableNote(this Graphics g, RectangleF rect, GradientColor foregroundColors, GradientColor borderColors)
        {
            g.DrawNote(rect, foregroundColors, borderColors);
            g.DrawTapSymbol(rect);
        }

        /// <summary>
        /// 角丸を最大にした（カプセル形の）タップ可能ノーツを描画します。
        /// </summary>
        public static void DrawTappableNoteCapsule(this Graphics g, RectangleF rect, GradientColor foregroundColors, GradientColor borderColors)
        {
            float radius = Math.Min(rect.Width, rect.Height) / 2;
            g.DrawNoteBase(rect, foregroundColors, radius);
            g.DrawBorder(rect, borderColors, radius);
            g.DrawTapSymbol(rect);
        }

        public static void DrawNote(this Graphics g, RectangleF rect, GradientColor foregroundColors, GradientColor borderColors)
        {
            DrawNoteBase(g, rect, foregroundColors);
            DrawBorder(g, rect, borderColors);
        }

        public static void DrawNoteBase(this Graphics g, RectangleF rect, GradientColor colors)
        {
            DrawNoteBase(g, rect, colors, rect.Height * 0.3f);
        }

        public static void DrawNoteBase(this Graphics g, RectangleF rect, GradientColor colors, float cornerRadius)
        {
            using (var path = rect.ToRoundedPath(cornerRadius))
            {
                using (var brush = new LinearGradientBrush(rect, colors.DarkColor, colors.LightColor, LinearGradientMode.Vertical))
                {
                    g.FillPath(brush, path);
                }
            }
        }

        public static void DrawBorder(this Graphics g, RectangleF rect, GradientColor colors)
        {
            DrawBorder(g, rect, colors, rect.Height * 0.3f);
        }

        public static void DrawBorder(this Graphics g, RectangleF rect, GradientColor colors, float cornerRadius)
        {
            float borderWidth = rect.Height * 0.1f;
            using (var brush = new LinearGradientBrush(rect.Expand(borderWidth), colors.DarkColor, colors.LightColor, LinearGradientMode.Vertical))
            {
                using (var pen = new Pen(brush, borderWidth))
                {
                    using (var path = rect.ToRoundedPath(cornerRadius))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
        }

        public static void DrawSquarishNote(this Graphics g, RectangleF rect, GradientColor foregroundColors, GradientColor borderColors)
        {
            float borderWidth = rect.Height * 0.1f;
            using (var brush = new LinearGradientBrush(rect, foregroundColors.DarkColor, foregroundColors.LightColor, LinearGradientMode.Vertical))
            {
                g.FillRectangle(brush, rect);
            }

            using (var brush = new LinearGradientBrush(rect.Expand(borderWidth), borderColors.DarkColor, borderColors.LightColor, LinearGradientMode.Vertical))
            {
                using (var pen = new Pen(brush, borderWidth))
                {
                    g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                }
            }
        }

        public static void DrawTapSymbol(this Graphics g, RectangleF rect)
        {
            using (var pen = new Pen(Color.White, rect.Height * 0.1f))
            {
                g.DrawLine(pen, rect.Left + rect.Width * 0.2f, rect.Top + rect.Height / 2f, rect.Right - rect.Width * 0.2f, rect.Top + rect.Height / 2);
            }
        }
    }
}
