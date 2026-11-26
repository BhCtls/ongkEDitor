using System;
using System.Drawing;
using System.Linq;

namespace Ched.Core.Notes
{
    /// <summary>
    /// 中二节奏（C2S / UGC）的轨道颜色表。Ongeki 的彩色线颜色见 <see cref="Ongeki.OngekiColors"/>。
    /// </summary>
    public static class LaneColorHelper
    {
        private class PaletteEntry
        {
            public string UgcName;
            public string C2sCode;
            public char UgcHex;
            public Color? Color;
        }

        private static readonly PaletteEntry[] Palette =
        {
            new PaletteEntry { UgcName = "Normal",       C2sCode = "DEF", UgcHex = '0', Color = null },
            new PaletteEntry { UgcName = "Red",          C2sCode = "RED", UgcHex = '1', Color = System.Drawing.Color.Red },
            new PaletteEntry { UgcName = "Orange",       C2sCode = "ORN", UgcHex = '2', Color = System.Drawing.Color.Orange },
            new PaletteEntry { UgcName = "Yellow",       C2sCode = "YEL", UgcHex = '3', Color = System.Drawing.Color.Yellow },
            new PaletteEntry { UgcName = "Grass",        C2sCode = "LIM", UgcHex = '4', Color = System.Drawing.Color.Lime },
            new PaletteEntry { UgcName = "Green",        C2sCode = "GRN", UgcHex = '5', Color = System.Drawing.Color.Green },
            new PaletteEntry { UgcName = "Sky",          C2sCode = "CYN",  UgcHex = '6', Color = System.Drawing.Color.DeepSkyBlue },
            new PaletteEntry { UgcName = "Sky blue",     C2sCode = "DGR",  UgcHex = '7', Color = System.Drawing.Color.LightSkyBlue },
            new PaletteEntry { UgcName = "Cobalt blue",  C2sCode = "AQA", UgcHex = '8', Color = System.Drawing.Color.Cyan },
            new PaletteEntry { UgcName = "Blue",         C2sCode = "BLU", UgcHex = '9', Color = System.Drawing.Color.Blue },
            new PaletteEntry { UgcName = "Violet",       C2sCode = "VLT", UgcHex = 'A', Color = System.Drawing.Color.Violet },
            new PaletteEntry { UgcName = "Purple",       C2sCode = "PPL", UgcHex = 'B', Color = System.Drawing.Color.Purple },
            new PaletteEntry { UgcName = "Pink",         C2sCode = "PNK", UgcHex = 'C', Color = System.Drawing.Color.Pink },
            new PaletteEntry { UgcName = "White",        C2sCode = "GRY", UgcHex = 'D', Color = System.Drawing.Color.White },
            new PaletteEntry { UgcName = "Black",        C2sCode = "BLK", UgcHex = 'E', Color = System.Drawing.Color.Black },
            new PaletteEntry { UgcName = "Transparent",  C2sCode = "NON", UgcHex = 'Z', Color = System.Drawing.Color.Transparent },
        };

        #region C2S ↔ Color


        /// <param name="code">C2S 颜色缩写，如 "YEL"、"RED"。</param>
        /// <returns>对应的 Color；DEF 返回 null（使用默认色）；无法识别返回 null。</returns>
        public static Color? FromC2sCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            var upper = code.ToUpperInvariant();

            // CYN 特殊处理：同时映射到 Sky(6) 和 Sky blue(7)，这里返回 Sky
            if (upper == "CYN") return System.Drawing.Color.DeepSkyBlue;

            var entry = Palette.FirstOrDefault(e => e.C2sCode == upper);
            return entry?.Color;
        }

        /// <summary>
        /// 将 System.Drawing.Color 转换为 C2S 颜色缩写。
        /// 精确匹配调色板；Color.Empty 或无法匹配返回 "DEF"。
        /// </summary>
        /// <param name="color">待转换的颜色。</param>
        /// <returns>C2S 三字母代码。</returns>
        public static string ToC2sCode(Color? color)
        {
            if (color == null || color.Value == Color.Empty) return "DEF";
            // NON (Transparent) 比较特殊 —— Color.Transparent 的 A=0，Equals 不可靠
            if (color.Value.ToArgb() == Color.Transparent.ToArgb()) return "NON";
            var entry = Palette.FirstOrDefault(e =>
                e.Color.HasValue && e.Color.Value.ToArgb() == color.Value.ToArgb());
            return entry?.C2sCode ?? "DEF";
        }

        #endregion

        #region UGC ↔ Color

        /// <summary>
        /// 将 UGC 颜色 hex 字符（单个 0-9,A-F,Z）转换为 System.Drawing.Color。
        /// </summary>
        /// <param name="hex">UGC 颜色码。</param>
        /// <returns>对应的 Color；0 返回 null（使用默认色）；无法识别返回 null。</returns>
        public static Color? FromUgcHex(char hex)
        {
            var upper = char.ToUpperInvariant(hex);
            var entry = Palette.FirstOrDefault(e => e.UgcHex == upper);
            return entry?.Color;
        }

        /// <summary>
        /// 将 System.Drawing.Color 转换为 UGC hex 字符。
        /// 精确匹配调色板；Color.Empty 或无法匹配返回 '0'。
        /// </summary>
        /// <param name="color">待转换的颜色。</param>
        /// <returns>UGC hex 字符。</returns>
        public static char ToUgcHex(Color? color)
        {
            if (color == null || color.Value == Color.Empty) return '0';
            if (color.Value.ToArgb() == Color.Transparent.ToArgb()) return 'Z';
            var entry = Palette.FirstOrDefault(e =>
                e.Color.HasValue && e.Color.Value.ToArgb() == color.Value.ToArgb());
            return entry?.UgcHex ?? '0';
        }

        #endregion

        #region Display Name ↔ Color

        /// <summary>
        /// 将 UGC 显示名（如 "Normal"、"Sky blue"）转换为 System.Drawing.Color。
        /// </summary>
        /// <param name="name">UGC 显示名。</param>
        /// <returns>对应的 Color；"Normal" 返回 null；无法识别返回 null。</returns>
        public static Color? FromDisplayName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var entry = Palette.FirstOrDefault(e =>
                string.Equals(e.UgcName, name, StringComparison.OrdinalIgnoreCase));
            return entry?.Color;
        }

        /// <summary>
        /// 将 System.Drawing.Color 转换为 UGC 显示名。
        /// </summary>
        /// <param name="color">待转换的颜色。</param>
        /// <returns>UGC 显示名；null/Color.Empty 返回 "Normal"。</returns>
        public static string ToDisplayName(Color? color)
        {
            if (color == null || color.Value == Color.Empty) return "Normal";
            if (color.Value.ToArgb() == Color.Transparent.ToArgb()) return "Transparent";
            var entry = Palette.FirstOrDefault(e =>
                e.Color.HasValue && e.Color.Value.ToArgb() == color.Value.ToArgb());
            return entry?.UgcName ?? "Normal";
        }

        #endregion

        #region Note helpers

        /// <summary>
        /// 统一设置音符的 LaneColor 和 LaneColorName。
        /// </summary>
        /// <param name="note">CrushLane 等带颜色的音符。</param>
        /// <param name="color">颜色；null 表示使用默认色。</param>
        public static void SetNoteColor(ILaneColored note, Color? color)
        {
            note.LaneColor = color ?? Color.Empty;
            note.LaneColorName = color.HasValue && color.Value != Color.Empty
                ? ToDisplayName(color)
                : null;
        }

        /// <summary>
        /// 以 C2S 代码设置音符颜色。
        /// </summary>
        public static void SetNoteColorFromC2s(ILaneColored note, string c2sCode)
        {
            SetNoteColor(note, FromC2sCode(c2sCode));
        }

        /// <summary>
        /// 以 UGC hex 字符设置音符颜色。
        /// </summary>
        public static void SetNoteColorFromUgc(ILaneColored note, char ugcHex)
        {
            SetNoteColor(note, FromUgcHex(ugcHex));
        }

        /// <summary>
        /// 从字符串设置音符颜色：优先按 HTML 颜色（#RRGGBB、命名颜色），否则依次尝试 UGC 显示名、C2S 代码。
        /// 空字符串不做任何修改；都无法识别时恢复默认色。
        /// </summary>
        public static void SetColorFromStr(ILaneColored note, string colorStr)
        {
            if (string.IsNullOrEmpty(colorStr)) return;
            try
            {
                note.LaneColor = ColorTranslator.FromHtml(colorStr);
                note.LaneColorName = colorStr;
            }
            catch
            {
                var color = FromDisplayName(colorStr) ?? FromC2sCode(colorStr);
                note.LaneColor = color ?? Color.Empty;
                note.LaneColorName = color.HasValue ? ToDisplayName(color) : null;
            }
        }

        #endregion
    }
}
