using System;
using System.Collections.Generic;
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

        /// <summary>颜色名（OngekiFumenEditor 的 ColorIdConst，按 Id 排列）。</summary>
        private static readonly string[] Names =
        {
            "Akari", "Yuzu", "Rio", "Riku", "Tsubaki", "Ayaka", "Kaede", "Saki", "Koboshi", "Alice",
            "Mia", "Chinatsu", "Tsumugi", "Setsuna", "Brown", "Haruna", "Black", "Akane", "LaneG", "Aoi"
        };

        public static int Count { get { return Table.Length; } }

        /// <summary>彩色线的“自定义颜色”：不是一个 colorId，而是用 <see cref="MixColorIds"/> 三条线叠加混合出来的任意颜色。</summary>
        public const int CustomColorId = -1;

        /// <summary>CLS brightness 列的取值范围与新建彩色线的默认值。</summary>
        public const int MinBrightness = -3;
        public const int MaxBrightness = 3;
        public const int DefaultBrightness = 1;

        /// <summary>自定义颜色混合用的 R / G / B 三条线的 colorId（Akane / LaneG / Aoi）。</summary>
        public static readonly int[] MixColorIds = { 17, 18, 19 };

        /// <summary>全黑的自定义颜色（三个分量都为 0）导出为这个 colorId。</summary>
        public const int BlackColorId = 16;

        public static int ClampBrightness(int brightness)
        {
            return Math.Max(MinBrightness, Math.Min(MaxBrightness, brightness));
        }

        /// <summary>
        /// 一条彩色线导出的 CLS 线（colorId, brightness）。
        /// 预设颜色就是它自己一条；自定义颜色拆成 R / G / B 三条（分量 0〜255 线性映射到 brightness −3〜3，分量为 0 的不导出），
        /// 全黑时导出一条 Black。
        /// </summary>
        public static List<Tuple<int, int>> GetExportLanes(int colorId, int brightness, Color customColor)
        {
            var lanes = new List<Tuple<int, int>>();
            if (colorId != CustomColorId)
            {
                lanes.Add(Tuple.Create(colorId >= 0 && colorId < Table.Length ? colorId : 0, ClampBrightness(brightness)));
                return lanes;
            }
            int[] components = { customColor.R, customColor.G, customColor.B };
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i] == 0) continue;
                int level = (int)Math.Round(components[i] / 255.0 * (MaxBrightness - MinBrightness), MidpointRounding.AwayFromZero);
                lanes.Add(Tuple.Create(MixColorIds[i], MinBrightness + level));
            }
            if (lanes.Count == 0) lanes.Add(Tuple.Create(BlackColorId, DefaultBrightness));
            return lanes;
        }

        /// <summary>
        /// 导入时：同一路径上的几条 CLS 线（colorId, brightness）是否是一条自定义颜色拆出来的（都是 <see cref="MixColorIds"/> 且互不重复，至少两条）。
        /// 是时返回混合出的颜色。
        /// </summary>
        public static bool TryComposeCustomColor(IList<Tuple<int, int>> lanes, out Color color)
        {
            color = Color.Empty;
            if (lanes.Count < 2 || lanes.Count > MixColorIds.Length) return false;
            var components = new int[MixColorIds.Length];
            var seen = new bool[MixColorIds.Length];
            foreach (var lane in lanes)
            {
                int index = Array.IndexOf(MixColorIds, lane.Item1);
                if (index < 0 || seen[index]) return false;
                seen[index] = true;
                double level = ClampBrightness(lane.Item2) - MinBrightness;
                components[index] = (int)Math.Round(level / (MaxBrightness - MinBrightness) * 255);
            }
            color = Color.FromArgb(components[0], components[1], components[2]);
            return true;
        }

        /// <summary>颜色 ID 的显示名（超出范围时为 ID 本身）。</summary>
        public static string GetName(int colorId)
        {
            return colorId >= 0 && colorId < Names.Length ? Names[colorId] : colorId.ToString();
        }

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