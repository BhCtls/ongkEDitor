using System;
using System.Drawing;

namespace Ched.Core.Ongeki
{
    /// <summary>
    /// Ongeki 彩色线（CLS）的颜色 ID 与显示色的对应表（colorId 0〜19）。
    /// 以后可能加入system.Drawing
    /// </summary>
    public static class OngekiColors
    {
        private static readonly Color[] Table =
        {
            ColorTranslator.FromHtml("#ff999e"), // 0
            ColorTranslator.FromHtml("#ffea73"), // 1
            ColorTranslator.FromHtml("#8d5ce0"), // 2
            ColorTranslator.FromHtml("#ff71d9"), // 3
            ColorTranslator.FromHtml("#50bfa3"), // 4
            ColorTranslator.FromHtml("#d169ed"), // 5
            ColorTranslator.FromHtml("#484878"), // 6
            ColorTranslator.FromHtml("#ced1d9"), // 7
            ColorTranslator.FromHtml("#94f453"), // 8
            ColorTranslator.FromHtml("#baf4fe"), // 9
            ColorTranslator.FromHtml("#febad4"), // 10
            ColorTranslator.FromHtml("#ffd427"), // 11
            ColorTranslator.FromHtml("#4f9bab"), // 12
            ColorTranslator.FromHtml("#604aa3"), // 13
            ColorTranslator.FromHtml("#964b00"), // 14
            ColorTranslator.FromHtml("#fef2f4"), // 15
            ColorTranslator.FromHtml("#000000"), // 16
            ColorTranslator.FromHtml("#cc0000"), // 17
            ColorTranslator.FromHtml("#00ff00"), // 18
            ColorTranslator.FromHtml("#4791ff")  // 19
        };

        public static int Count { get { return Table.Length; } }

        public static Color GetColor(int colorId)
        {
            return colorId >= 0 && colorId < Table.Length ? Table[colorId] : Table[0];
        }

        /// <summary>与指定颜色最接近的颜色 ID。空色返回 0。</summary>
        public static int NearestColorId(Color color)
        {
            if (color.IsEmpty) return 0;
            int best = 0;
            long bestDistance = long.MaxValue;
            for (int i = 0; i < Table.Length; i++)
            {
                long dr = Table[i].R - color.R, dg = Table[i].G - color.G, db = Table[i].B - color.B;
                long distance = dr * dr + dg * dg + db * db;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }
            return best;
        }
    }
}

        ///游戏中还有颜色混合的机制。待补充