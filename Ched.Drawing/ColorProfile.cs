using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Drawing
{
    public class GradientColor
    {
        public Color DarkColor { get; set; }
        public Color LightColor { get; set; }

        public GradientColor(Color darkColor, Color lightColor)
        {
            DarkColor = darkColor;
            LightColor = lightColor;
        }
    }

    public class ColorProfile
    {
        public GradientColor BorderColor { get; set; }
        public GradientColor TapColor { get; set; }
        public GradientColor ExTapColor { get; set; }

        /// <summary>
        /// フリックを描画する際の<see cref="GradientColor"/>を指定します.
        /// Item1には背景色, Item2には前景色を指定します.
        /// </summary>
        public Tuple<GradientColor, GradientColor> FlickColor { get; set; }
        public GradientColor DamageColor { get; set; }
        public GradientColor HoldBackgroundColor { get; set; }
        public GradientColor HoldColor { get; set; }
        public GradientColor SlideBackgroundColor { get; set; }
        public GradientColor SlideColor { get; set; }
        public Color SlideLineColor { get; set; }
        /// <summary>Slideの左境界線の色。中央線は <see cref="SlideLineColor"/>。</summary>
        public Color SlideLeftEdgeColor { get; set; } = Color.FromArgb(220, 0, 0);
        /// <summary>Slideの右境界線の色。</summary>
        public Color SlideRightEdgeColor { get; set; } = Color.FromArgb(0, 80, 255);
        /// <summary>場地Slide(PinkPurpleField)の左境界色。</summary>
        public Color FieldSlideLeftColor { get; set; } = Color.FromArgb(255, 120, 190);
        /// <summary>場地Slide(PinkPurpleField)の右境界色。</summary>
        public Color FieldSlideRightColor { get; set; } = Color.FromArgb(150, 40, 220);
        /// <summary>場地Slide(PinkPurpleField)の腹部の色。</summary>
        public Color FieldSlideBodyColor { get; set; } = Color.Black;
        /// <summary>exside(EX墙)になっている左境界の色（高輝度の桃色）。</summary>
        public Color FieldSlideLeftExColor { get; set; } = Color.FromArgb(255, 195, 175);
        /// <summary>exside(EX墙)になっている右境界の色（高輝度の紫）。</summary>
        public Color FieldSlideRightExColor { get; set; } = Color.FromArgb(205, 150, 255);
        /// <summary>激光Slide(Beam)の判定幅の腹部の色(半透明)。</summary>
        public Color BeamBodyColor { get; set; } = Color.FromArgb(110, 190, 40, 220);
        /// <summary>激光Slideの描画幅(widthDraw)の芯の色(半透明)。</summary>
        public Color BeamCoreColor { get; set; } = Color.FromArgb(180, 255, 110, 255);
        public GradientColor SlideCurveColor { get; set; }
        /// <summary>
        /// Fit 曲線制御点の色を取得または設定します。
        /// SlideCurveColor より明るめの色で区別します。
        /// </summary>
        public GradientColor SlideFitColor { get; set; }
        /// <summary>Symmetry 曲線制御点の色を取得または設定します。</summary>
        public GradientColor SlideSymmetryColor { get; set; }
        /// <summary>Function 曲線制御点の色を取得または設定します。</summary>
        public GradientColor SlideFunctionColor { get; set; }
        /// <summary>Edge（单边）曲線制御点の色を取得または設定します。</summary>
        public GradientColor SlideEdgeColor { get; set; }
        public GradientColor CrushColor { get; set; }
        public Color CrushLineColor { get; set; }
        /// <summary>
        /// SLA背景描画時の不透明度（Alpha値）を取得または設定します。
        /// </summary>
        public int SlaBackgroundAlpha { get; set; } = 51;

        /// <summary>
        /// SLAの表示色一覧（チャンネル0-14に対応）を取得または設定します。
        /// </summary>
        public Color[] SlaChannelColors { get; set; } = new Color[]
        {
            Color.FromArgb(128, 128, 128),   // 0: Gray
            Color.FromArgb(255, 0, 0),        // 1: Red
            Color.FromArgb(0, 192, 0),        // 2: Green
            Color.FromArgb(0, 128, 216),      // 3: Blue
            Color.FromArgb(216, 216, 0),      // 4: Yellow
            Color.FromArgb(128, 0, 216),      // 5: Purple
            Color.FromArgb(255, 128, 192),    // 6: Pink
            Color.FromArgb(0, 216, 216),      // 7: Aqua
            Color.FromArgb(216, 128, 0),      // 8: Orange
            Color.FromArgb(0, 255, 255),      // 9: Cyan
            Color.FromArgb(160, 0, 0),        // 10: Dark Red
            Color.FromArgb(0, 100, 0),        // 11: Dark Green
            Color.FromArgb(0, 0, 160),        // 12: Dark Blue
            Color.FromArgb(160, 160, 0),      // 13: Dark Yellow
            Color.FromArgb(100, 0, 160),      // 14: Dark Purple
        };
    }
}
