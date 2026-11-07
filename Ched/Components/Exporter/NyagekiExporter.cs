using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

using Ched.Core;

namespace Ched.Components.Exporter
{
    /// <summary>
    /// OngekiFumenEditor 的 .nyageki 导出。先用 <see cref="OgkrExporter"/>（<see cref="OgkrExporter.KeepCurves"/>，曲线不烘焙）写出 OGKR，
    /// 再把每一行改写成 .nyageki 的命令，所以音符的对应关系与 OGKR 导出完全相同；曲线控制点写成 CurveControlPoint。
    /// 格式与段的顺序参照 OngekiFumenEditor 的 DefaultNyagekiFumenFormatter（含其空白的写法）。
    /// </summary>
    public class NyagekiExporter
    {
        /// <summary>写出的曲线精度（OngekiFumenEditor 插值时参数 t 的步长）。</summary>
        private const string CurvePrecision = "0.01";

        /// <summary>OngekiFumenEditor 的 ColorIdConst（彩色线的颜色名，按 Id 排列）。</summary>
        private static readonly string[] ColorNames =
        {
            "Akari", "Yuzu", "Rio", "Riku", "Tsubaki", "Ayaka", "Kaede", "Saki", "Koboshi", "Alice",
            "Mia", "Chinatsu", "Tsumugi", "Setsuna", "Brown", "Haruna", "Black", "Akane", "LaneG", "Aoi"
        };

        private readonly List<string> warnings = new List<string>();

        /// <summary>最近一次导出产生的警告。</summary>
        public IReadOnlyList<string> Warnings { get { return warnings; } }

        public void Export(Stream stream, ScoreBook book)
        {
            var bytes = new UTF8Encoding(false).GetBytes(ExportToString(book));
            stream.Write(bytes, 0, bytes.Length);
        }

        public string ExportToString(ScoreBook book)
        {
            warnings.Clear();
            var ogkr = new OgkrExporter { KeepCurves = true };
            var sections = ReadSections(ogkr.ExportToString(book));
            warnings.AddRange(ogkr.Warnings);

            var sb = new StringBuilder();
            WriteHeader(sb, Rows(sections, "HEADER"));
            WritePalettes(sb, Rows(sections, "B_PALETTE"));
            WriteComposition(sb, Rows(sections, "COMPOSITION"));
            var laneTypes = WriteLanes(sb, Rows(sections, "LANE"));
            WriteBeams(sb, Rows(sections, "BEAM"));
            WriteBells(sb, Rows(sections, "BELL"));
            WriteBullets(sb, Rows(sections, "BULLET"));
            WriteLaneBlocks(sb, Rows(sections, "LANE_BLOCK"), laneTypes);
            WriteFlicks(sb, Rows(sections, "FLICK"));
            WriteNotes(sb, Rows(sections, "NOTES"), laneTypes);
            WriteCurves(sb, Rows(sections, "CURVE"));
            return sb.ToString();
        }

        #region 读取 OGKR

        /// <summary>OGKR 文本 → 段名 → 各行字段。#[CURVE] 也作为段名。</summary>
        private static Dictionary<string, List<string[]>> ReadSections(string text)
        {
            var sections = new Dictionary<string, List<string[]>>(StringComparer.OrdinalIgnoreCase);
            List<string[]> current = null;
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                string header = line.StartsWith("#[", StringComparison.Ordinal) ? line.Substring(1) : line;
                if (header.StartsWith("[", StringComparison.Ordinal) && header.EndsWith("]", StringComparison.Ordinal))
                {
                    string name = header.Substring(1, header.Length - 2);
                    if (!sections.TryGetValue(name, out current))
                        sections[name] = current = new List<string[]>();
                    continue;
                }
                current?.Add(line.Split('\t'));
            }
            return sections;
        }

        private static IEnumerable<string[]> Rows(Dictionary<string, List<string[]>> sections, string name)
        {
            List<string[]> rows;
            return sections.TryGetValue(name, out rows) ? rows : Enumerable.Empty<string[]>();
        }

        #endregion

        #region 各段

        private static void WriteHeader(StringBuilder sb, IEnumerable<string[]> rows)
        {
            var header = rows.Where(p => p.Length >= 2).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.First());
            string[] fields;
            string get(string key, int index, string fallback) => header.TryGetValue(key, out fields) && index < fields.Length ? fields[index] : fallback;

            sb.AppendLine("Header.Version\t:\t1.0.0");
            sb.AppendLine("Header.Creator\t:\t" + get("CREATOR", 1, ""));
            sb.AppendLine("Header.FirstBpm\t:\t" + get("BPM_DEF", 1, "120"));
            sb.AppendLine("Header.CommonBpm\t:\t" + get("BPM_DEF", 2, "120"));
            sb.AppendLine("Header.MaximumBpm\t:\t" + get("BPM_DEF", 3, "120"));
            sb.AppendLine("Header.MinimumBpm\t:\t" + get("BPM_DEF", 4, "120"));
            sb.AppendLine("Header.Meter\t:\t" + get("MET_DEF", 1, "4") + " / " + get("MET_DEF", 2, "4"));
            sb.AppendLine("Header.TRESOLUTION\t:\t" + get("TRESOLUTION", 1, "1920"));
            sb.AppendLine("Header.XRESOLUTION\t:\t" + get("XRESOLUTION", 1, "4096"));
            sb.AppendLine("Header.BeamDamage\t:\t" + get("BEAM_DAMAGE", 1, "2"));
            sb.AppendLine("Header.HardBulletDamage\t:\t" + get("HARDBULLET_DAMAGE", 1, "2"));
            sb.AppendLine("Header.DangerBulletDamage\t:\t" + get("DANGERBULLET_DAMAGE", 1, "3"));
            sb.AppendLine("Header.BulletDamage\t:\t" + get("BULLET_DAMAGE", 1, "1"));
            sb.AppendLine("Header.ProgJudgeBpm\t:\t" + get("PROGJUDGE_BPM", 1, "240"));
            sb.AppendLine();
        }

        /// <summary>BPL id shooter placeOffset target speed size type randomOffset</summary>
        private static void WritePalettes(StringBuilder sb, IEnumerable<string[]> rows)
        {
            foreach (var row in rows.Where(p => p[0] == "BPL"))
            {
                sb.AppendFormat("BulletPallete\t:\t{0}\t:\tTarget[{1}], Size[{2}], Type[{3}], Speed[{4}], RandomOffsetRange[{5}], PlaceOffset[{6}], Shooter[{7}]",
                    row[1], row[4] == "PLR" ? "Player" : "FixField", row[6] == "L" ? "Large" : "Normal", BulletTypeName(row[7]),
                    row[5], row[8], row[3], ShooterName(row[2]));
                sb.AppendLine();
            }
            sb.AppendLine();
        }

        private void WriteComposition(StringBuilder sb, IEnumerable<string[]> rows)
        {
            var list = rows.ToList();
            foreach (var row in list.Where(p => p[0] == "EST"))
                sb.AppendLine(string.Format("EnemySet\t:\t{0}\t:\t{1}", WaveName(row[3]), T(row, 1)));
            foreach (var row in list.Where(p => p[0] == "MET"))
                sb.AppendLine(string.Format("MeterChange\t:\t{0}/{1}\t:\t{2}", row[3], row[4], T(row, 1)));
            sb.AppendLine();
            foreach (var row in list.Where(p => p[0] == "BPM"))
                sb.AppendLine(string.Format("BpmChange\t:\t{0}\t:\t{1}", row[3], T(row, 1)));

            // SFL T 长度(grid) 速度 组 → Soflan : 速度 : (T[起点]) -> (T[终点]): SoflanGroup[组]
            foreach (var group in list.Where(p => p[0] == "SFL").GroupBy(p => p[5]))
            {
                foreach (var row in group)
                    sb.AppendLine(string.Format("Soflan\t:\t{0}\t:\t({1})\t->\t({2}): SoflanGroup[{3}]",
                        row[4], T(row, 1), T(TotalGrid(row, 1) + int.Parse(row[3], CultureInfo.InvariantCulture)), row[5]));
                sb.AppendLine();
            }

            // ISF T 中心X 长度(grid) 宽度(XGrid) 组
            foreach (var row in list.Where(p => p[0] == "ISF"))
            {
                double center = double.Parse(row[3], CultureInfo.InvariantCulture), width = double.Parse(row[5], CultureInfo.InvariantCulture);
                sb.AppendLine(string.Format("IndividualSoflanArea\t:\t({0})\t->\t({1})\t:\t(X[{2},0])\t->\t(X[{3},0])\t:\tSoflanGroup[{4}]",
                    T(row, 1), T(TotalGrid(row, 1) + int.Parse(row[4], CultureInfo.InvariantCulture)),
                    Format(center - width / 2), Format(center + width / 2), row[6]));
            }
            sb.AppendLine();
        }

        /// <summary>
        /// 轨道：同一 id 的行按顺序连成一条 Lane。返回 id → 轨道种类（前两个字母，LaneBlock 的方向、HOLD 是否在墙上要用）。
        /// </summary>
        private static Dictionary<string, string> WriteLanes(StringBuilder sb, IEnumerable<string[]> rows)
        {
            var types = new Dictionary<string, string>();
            foreach (var lane in rows.GroupBy(p => p[1]))
            {
                var points = lane.ToList();
                string family = points[0][0].Substring(0, 2);
                types[lane.Key] = family;
                string color = "";
                if (family == "CL")
                {
                    int colorId = int.Parse(points[0][5], CultureInfo.InvariantCulture);
                    color = string.Format(", C[{0},{1}]", colorId >= 0 && colorId < ColorNames.Length ? ColorNames[colorId] : ColorNames[0], points[0][6]);
                }
                sb.Append("Lane\t:\t").Append(lane.Key).Append("\t:\t");
                sb.Append(string.Join("\t->\t", points.Select(p => string.Format("(Type[{0}], X[{1},0], IsTransparent[False] , {2}{3})", p[0], p[4], T(p, 2), color))));
                sb.AppendLine();
            }
            sb.AppendLine();
            return types;
        }

        /// <summary>BMS/OBS id T X widthId [发射偏移]</summary>
        private static void WriteBeams(StringBuilder sb, IEnumerable<string[]> rows)
        {
            foreach (var beam in rows.GroupBy(p => p[1]))
            {
                sb.Append("Beam\t:\t").Append(beam.Key).Append(':');
                sb.Append(string.Join("\t->\t", beam.Select(p => string.Format("(Type[{0}], X[{1},0], {2}, W[{3}]{4})",
                    p[0], p[4], T(p, 2), p[5], p.Length > 6 ? ", OX[" + p[6] + ",0]" : ""))));
                sb.AppendLine();
            }
            sb.AppendLine();
        }

        /// <summary>BEL T X（BELL 不引用子弹模板，子弹模板留空）</summary>
        private static void WriteBells(StringBuilder sb, IEnumerable<string[]> rows)
        {
            foreach (var row in rows.Where(p => p[0] == "BEL"))
                sb.AppendLine(string.Format("Bell\t:\t\t:\tX[{0},0], {1}", row[3], T(row, 1)));
            sb.AppendLine();
        }

        /// <summary>BLT 子弹模板 T X 伤害</summary>
        private static void WriteBullets(StringBuilder sb, IEnumerable<string[]> rows)
        {
            foreach (var row in rows.Where(p => p[0] == "BLT"))
                sb.AppendLine(string.Format("Bullet\t:\t{0}\t:\tX[{1},0], {2}, D[{3}]", row[1], row[4], T(row, 2), DamageName(row[5])));
            sb.AppendLine();
        }

        /// <summary>LBK 轨道id T X T X → LaneBlock : Left|Right : (T[起点]) -> (T[终点])（OngekiFumenEditor 按方向找墙，不写轨道 id）</summary>
        private void WriteLaneBlocks(StringBuilder sb, IEnumerable<string[]> rows, Dictionary<string, string> laneTypes)
        {
            foreach (var row in rows.Where(p => p[0] == "LBK"))
            {
                string family;
                if (!laneTypes.TryGetValue(row[1], out family) || (family != "WL" && family != "WR"))
                {
                    warnings.Add(string.Format("EXSIDE 所在的轨道 {0} 不是墙，已忽略。", row[1]));
                    continue;
                }
                sb.AppendLine(string.Format("LaneBlock\t:\t{0}\t:\t({1})\t->\t({2})", family == "WR" ? "Right" : "Left", T(row, 2), T(row, 6)));
            }
            sb.AppendLine();
        }

        /// <summary>FLK T X L|R</summary>
        private static void WriteFlicks(StringBuilder sb, IEnumerable<string[]> rows)
        {
            foreach (var row in rows.Where(p => p[0] == "FLK"))
                sb.AppendLine(string.Format("Flick\t:\tX[{0},0], {1}, C[False], D[{2}]", row[3], T(row, 1), row[4] == "R" ? "Right" : "Left"));
            sb.AppendLine();
        }

        /// <summary>TAP/XTP 轨道id T X(unit grid)、HLD/XHD 轨道id T X T X。EX（XTP/XHD）写成 critical。</summary>
        private static void WriteNotes(StringBuilder sb, IEnumerable<string[]> rows, Dictionary<string, string> laneTypes)
        {
            var list = rows.ToList();
            foreach (var row in list.Where(p => p[0] == "TAP" || p[0] == "XTP"))
                sb.AppendLine(string.Format("Tap\t:\t{0}\t:\tX[{1},{2}], {3}, C[{4}]", row[1], row[4], row[5], T(row, 2), row[0] == "XTP" ? "True" : "False"));
            sb.AppendLine();
            foreach (var row in list.Where(p => p[0] == "HLD" || p[0] == "XHD"))
            {
                string family;
                bool onWall = laneTypes.TryGetValue(row[1], out family) && (family == "WL" || family == "WR");
                // 起点的 T 写成 “T[u, g]”（逗号后有空格），终点没有，与 OngekiFumenEditor 一致
                sb.AppendLine(string.Format("Hold\t:\t{0}, {1}, {2}\t:\t(X[{3},{4}], T[{5}, {6}])\t->\t(X[{7},{8}], {9})",
                    row[1], row[0] == "XHD" ? "True" : "False", onWall ? "True" : "False",
                    row[4], row[5], row[2], row[3], row[8], row[9], T(row, 6)));
            }
            sb.AppendLine();
        }

        /// <summary>LCO_CTRL 轨道id 子节点序号 T X 起点种类 → 同一子节点的控制点合成一行 CurveControlPoint</summary>
        private static void WriteCurves(StringBuilder sb, IEnumerable<string[]> rows)
        {
            foreach (var child in rows.Where(p => p[0] == "LCO_CTRL").GroupBy(p => Tuple.Create(p[1], p[7], p[2])))
            {
                sb.Append(string.Format("CurveControlPoint\t:\t{0}\t:\t{1}\t:\t{2}\t:\t{3}\t:\t", child.Key.Item1, child.Key.Item2, child.Key.Item3, CurvePrecision));
                sb.Append(string.Join("\t...\t", child.Select(p => string.Format("({0},X[{1},{2}])", T(p, 3), p[5], p[6]))));
                sb.AppendLine();
            }
            sb.AppendLine();
        }

        #endregion

        #region 名称 / 坐标

        private static string ShooterName(string code)
        {
            switch (code)
            {
                case "CEN": return "Center";
                case "ENE": return "Enemy";
                default: return "TargetHead";
            }
        }

        private static string BulletTypeName(string code)
        {
            switch (code)
            {
                case "SQR": return "Square";
                case "NDL": return "Needle";
                default: return "Circle";
            }
        }

        private static string DamageName(string code)
        {
            switch (code)
            {
                case "STR": return "Hard";
                case "DNG": return "Danger";
                default: return "Normal";
            }
        }

        private static string WaveName(string code)
        {
            switch (code)
            {
                case "WAVE1": return "Wave1";
                case "WAVE2": return "Wave2";
                default: return "Boss";
            }
        }

        /// <summary>OGKR 行里从 index 起的两个字段（小节、格）→ T[u,g]</summary>
        private static string T(string[] row, int index)
        {
            return "T[" + row[index] + "," + row[index + 1] + "]";
        }

        private static string T(long totalGrid)
        {
            const int resolution = 1920;
            long unit = (long)Math.Floor(totalGrid / (double)resolution);
            return "T[" + unit.ToString(CultureInfo.InvariantCulture) + "," + (totalGrid - unit * resolution).ToString(CultureInfo.InvariantCulture) + "]";
        }

        private static long TotalGrid(string[] row, int index)
        {
            return long.Parse(row[index], CultureInfo.InvariantCulture) * 1920 + long.Parse(row[index + 1], CultureInfo.InvariantCulture);
        }

        private static string Format(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        #endregion
    }
}
