using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using Ched.Core;

namespace Ched.Components.Importer
{
    /// <summary>
    /// OngekiFumenEditor 的 .nyageki 导入。逐行翻译成同样含义的 OGKR 行（曲线控制点为 OngekiFumenEditor 的 #[CURVE] / LCO_CTRL），
    /// 再交给 <see cref="OgkrImporter"/> 处理，所以音符的对应关系与 OGKR 导入完全相同。
    ///
    /// 每行是 “命令 : 参数 : …”，参数里的值写成 Key[值]；格式参照 OngekiFumenEditor 的 DefaultNyagekiFumenFormatter。
    /// 不支持的：SvgPrefab、Comment、KeyframeSoflan（忽略并提示行数），ClickSE（忽略）；InterpolatableSoflan 按起点速度的 Soflan 导入。
    /// </summary>
    public class NyagekiImporter
    {
        private const int DefaultTResolution = 1920;
        private const int DefaultXResolution = 4096;

        /// <summary>OngekiFumenEditor 的 ColorIdConst（彩色线的颜色名，按 Id 排列）。</summary>
        private static readonly string[] ColorNames =
        {
            "Akari", "Yuzu", "Rio", "Riku", "Tsubaki", "Ayaka", "Kaede", "Saki", "Koboshi", "Alice",
            "Mia", "Chinatsu", "Tsumugi", "Setsuna", "Brown", "Haruna", "Black", "Akane", "LaneG", "Aoi"
        };

        private static readonly Regex ValuePattern = new Regex(@"(\w+)\s*\[([^\]]*)\]", RegexOptions.Compiled);

        private readonly List<OgkrRow> rows = new List<OgkrRow>();
        private readonly SortedDictionary<string, int> ignored = new SortedDictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> customPalettes = new Dictionary<string, string>();
        /// <summary>墙（WL / WR）的 id 与时间范围（总 grid），LaneBlock 没有写轨道 id，按时间找所在的墙。</summary>
        private readonly List<Tuple<string, int, long, long>> walls = new List<Tuple<string, int, long, long>>();
        private readonly List<Tuple<int, string, string, long, long>> laneBlocks = new List<Tuple<int, string, string, long, long>>();
        private Action<string> reportWarning;
        private int tResolution;
        private int xResolution;
        private int lineNumber;
        private string sourceText;
        private int approximatedSoflans;

        public ScoreBook Import(Stream stream, Action<string> reportWarning = null)
        {
            this.reportWarning = reportWarning;
            rows.Clear();
            ignored.Clear();
            customPalettes.Clear();
            walls.Clear();
            laneBlocks.Clear();
            tResolution = DefaultTResolution;
            xResolution = DefaultXResolution;
            approximatedSoflans = 0;

            var header = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var reader = new StreamReader(stream, Encoding.UTF8, true, 4096, leaveOpen: true))
            {
                string line;
                lineNumber = 0;
                while ((line = reader.ReadLine()) != null)
                {
                    lineNumber++;
                    sourceText = line;
                    int colon = line.IndexOf(':');
                    if (colon < 0) continue;
                    string command = line.Substring(0, colon).Trim();
                    string body = line.Substring(colon + 1);
                    if (command.StartsWith("Header.", StringComparison.Ordinal))
                    {
                        ReadHeader(command.Substring("Header.".Length), body.Trim(), header);
                        continue;
                    }
                    try
                    {
                        Translate(command, body);
                    }
                    catch (FormatException)
                    {
                        Warn("格式不正确，已忽略：" + line);
                    }
                    catch (IndexOutOfRangeException)
                    {
                        Warn("格式不正确，已忽略：" + line);
                    }
                    catch (KeyNotFoundException)
                    {
                        Warn("格式不正确，已忽略：" + line);
                    }
                }
            }

            AddHeaderRows(header);
            ResolveLaneBlocks();
            if (approximatedSoflans > 0)
                reportWarning?.Invoke(string.Format("{0} 个 InterpolatableSoflan（区间内渐变的变速）已按起点速度导入为普通变速。", approximatedSoflans));
            foreach (var pair in ignored)
                reportWarning?.Invoke(string.Format("已忽略 {0} 行 {1}（尚不支持）。", pair.Value, pair.Key));

            return new OgkrImporter().Import(rows, reportWarning);
        }

        #region 头部

        private void ReadHeader(string name, string value, Dictionary<string, string> header)
        {
            header[name] = value;
            int parsed;
            if (name == "TRESOLUTION" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) && parsed > 0)
                tResolution = parsed;
            if (name == "XRESOLUTION" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) && parsed > 0)
                xResolution = parsed;
        }

        private void AddHeaderRows(Dictionary<string, string> header)
        {
            string value;
            if (header.TryGetValue("Creator", out value))
                AddRow("HEADER", "CREATOR", value);
            AddRow("HEADER", "TRESOLUTION", tResolution.ToString(CultureInfo.InvariantCulture));
            AddRow("HEADER", "XRESOLUTION", xResolution.ToString(CultureInfo.InvariantCulture));

            string first;
            if (header.TryGetValue("FirstBpm", out first))
            {
                string get(string key) => header.TryGetValue(key, out value) ? value : first;
                AddRow("HEADER", "BPM_DEF", first, get("CommonBpm"), get("MaximumBpm"), get("MinimumBpm"));
            }
            // Meter：“分子 / 分母”
            if (header.TryGetValue("Meter", out value))
            {
                var parts = value.Split('/');
                if (parts.Length == 2)
                    AddRow("HEADER", "MET_DEF", parts[0].Trim(), parts[1].Trim());
            }
        }

        #endregion

        #region 各命令

        private void Translate(string command, string body)
        {
            var data = body.Split(':').Select(p => p.Trim()).ToArray();
            switch (command)
            {
                case "BpmChange":
                    // BpmChange : bpm : T[u,g]
                    AddRow("COMPOSITION", new[] { "BPM" }.Concat(T(data[1])).Concat(new[] { data[0] }).ToArray());
                    break;

                case "MeterChange":
                    // MeterChange : 分子/分母 : T[u,g]
                    var meter = data[0].Split('/');
                    AddRow("COMPOSITION", new[] { "MET" }.Concat(T(data[1])).Concat(new[] { meter[0].Trim(), meter[1].Trim() }).ToArray());
                    break;

                case "Soflan":
                case "InterpolatableSoflan":
                    // Soflan : speed : (T[s]) -> (T[e]) : …SoflanGroup[g]
                    // InterpolatableSoflan 的速度在区间内渐变，OGKR 的 SFL 没有渐变，按起点速度导入
                    if (command == "InterpolatableSoflan") approximatedSoflans++;
                    var range = data[1].Split(new[] { "->" }, StringSplitOptions.None);
                    long start = TotalGrid(Value(range[0], "T")), end = TotalGrid(Value(range[1], "T"));
                    string group = Values(body).TryGetValue("SoflanGroup", out var g) ? g : "0";
                    AddRow("COMPOSITION", new[] { "SFL" }.Concat(T(Value(range[0], "T")))
                        .Concat(new[] { (end - start).ToString(CultureInfo.InvariantCulture), data[0], group }).ToArray());
                    break;

                case "IndividualSoflanArea":
                    // IndividualSoflanArea : (T[s]) -> (T[e]) : (X[a]) -> (X[b]) : SoflanGroup[g]
                    var ticks = data[0].Split(new[] { "->" }, StringSplitOptions.None);
                    var xs = data[1].Split(new[] { "->" }, StringSplitOptions.None);
                    double a = XUnit(Value(xs[0], "X")), b = XUnit(Value(xs[1], "X"));
                    long length = TotalGrid(Value(ticks[1], "T")) - TotalGrid(Value(ticks[0], "T"));
                    AddRow("COMPOSITION", new[] { "ISF" }.Concat(T(Value(ticks[0], "T"))).Concat(new[]
                    {
                        Format((a + b) / 2), length.ToString(CultureInfo.InvariantCulture), Format(Math.Abs(b - a)), Values(data[2])["SoflanGroup"]
                    }).ToArray());
                    break;

                case "EnemySet":
                    // EnemySet : Wave1 | Wave2 | Boss : T[u,g]
                    AddRow("COMPOSITION", new[] { "EST" }.Concat(T(data[1])).Concat(new[] { data[0].ToUpperInvariant() }).ToArray());
                    break;

                case "ClickSE":
                    break;

                case "BulletPallete":
                    TranslatePalette(data[0], Values(data[1]));
                    break;

                case "Bullet":
                case "CustomBullet":
                    TranslateBullet(command, data);
                    break;

                case "Bell":
                case "CustomBell":
                    // Bell : 子弹模板 : X[..], T[..]；BELL 不使用子弹模板
                    var bell = Values(command == "Bell" ? data[1] : data[0]);
                    AddRow("BELL", new[] { "BEL" }.Concat(T(bell["T"])).Concat(new[] { Format(XUnit(bell["X"])) }).ToArray());
                    break;

                case "Flick":
                    // Flick : X[..], T[..], C[critical], D[Left|Right]
                    var flick = Values(data[0]);
                    string direction = flick.TryGetValue("D", out var d) && d.Trim() == "Right" ? "R" : "L";
                    AddRow("FLICK", new[] { IsTrue(flick, "C") ? "CFK" : "FLK" }.Concat(T(flick["T"])).Concat(new[] { Format(XUnit(flick["X"])), direction }).ToArray());
                    break;

                case "Lane":
                    // Lane : id : (…) -> (…)
                    TranslateLane(data[0], body.Substring(body.IndexOf(':') + 1));
                    break;

                case "Beam":
                    // Beam : id:(…) -> (…)（id 后面的冒号前没有制表符）
                    TranslateBeam(data[0], body.Substring(body.IndexOf(':') + 1));
                    break;

                case "LaneBlock":
                    // LaneBlock : Left|Right : (T[s]) -> (T[e])；没有轨道 id，读完全部轨道后按时间找墙
                    var block = data[1].Split(new[] { "->" }, StringSplitOptions.None);
                    laneBlocks.Add(Tuple.Create(lineNumber, sourceText, data[0], TotalGrid(Value(block[0], "T")), TotalGrid(Value(block[1], "T"))));
                    break;

                case "Tap":
                    // Tap : 轨道id : X[u,g], T[u,g], C[critical]（没有轨道时 id 为 −1）
                    var tap = Values(data[1]);
                    AddRow("NOTES", new[] { IsTrue(tap, "C") ? "CTP" : "TAP", data[0] }.Concat(T(tap["T"])).Concat(XUnitGrid(tap["X"])).ToArray());
                    break;

                case "Hold":
                    TranslateHold(data[0], data[1]);
                    break;

                case "CurveControlPoint":
                    // CurveControlPoint : 轨道id : 起点种类 : 子节点序号 : 精度 : (T[..],X[..]) ... (T[..],X[..])
                    foreach (var control in data[4].Split(new[] { "..." }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var values = Values(control);
                        AddRow("CURVE", new[] { "LCO_CTRL", data[0], data[2] }.Concat(T(values["T"])).Concat(XUnitGrid(values["X"])).Concat(new[] { data[1] }).ToArray());
                    }
                    break;

                default:
                    Ignore(command);
                    break;
            }
        }

        /// <summary>BulletPallete : id : Target[..], Size[..], Type[..], Speed[..], RandomOffsetRange[..], PlaceOffset[..], Shooter[..]</summary>
        private void TranslatePalette(string id, Dictionary<string, string> values)
        {
            AddRow("B_PALETTE", "BPL", id, ShooterCode(values["Shooter"]), Get(values, "PlaceOffset", "0"), TargetCode(values["Target"]),
                values["Speed"], SizeCode(values["Size"]), TypeCode(values["Type"]), Get(values, "RandomOffsetRange", "0"));
        }

        /// <summary>
        /// Bullet : 子弹模板 : X[..], T[..], D[伤害]；CustomBullet 把子弹模板的参数直接写在行里，这里按参数生成（共用）一个子弹模板。
        /// </summary>
        private void TranslateBullet(string command, string[] data)
        {
            string palette;
            Dictionary<string, string> values;
            if (command == "Bullet")
            {
                palette = data[0];
                values = Values(data[1]);
            }
            else
            {
                values = Values(data[0]);
                var fields = new[]
                {
                    ShooterCode(values["ShooterValue"]), Get(values, "PlaceOffset", "0"), TargetCode(values["TargetValue"]),
                    values["Speed"], SizeCode(values["SizeValue"]), TypeCode(values["TypeValue"]), Get(values, "RandomOffsetRange", "0")
                };
                string key = string.Join("\t", fields);
                if (!customPalettes.TryGetValue(key, out palette))
                {
                    palette = "CUSTOM" + customPalettes.Count.ToString(CultureInfo.InvariantCulture);
                    customPalettes.Add(key, palette);
                    AddRow("B_PALETTE", new[] { "BPL", palette }.Concat(fields).ToArray());
                }
            }
            AddRow("BULLET", new[] { "BLT", palette }.Concat(T(values["T"])).Concat(new[] { Format(XUnit(values["X"])), DamageCode(Get(values, "D", "Normal")) }).ToArray());
        }

        /// <summary>
        /// Lane : id : (Type[LLS], X[u,g], IsTransparent[..] , T[u,g][, C[颜色名,亮度]]) -> (…) …
        /// 起点的种类决定整条线（中间点 / 终点的 N / E 按位置补上）。彩色线的颜色名换成 Id。
        /// </summary>
        private void TranslateLane(string id, string points)
        {
            var nodes = points.Split(new[] { "->" }, StringSplitOptions.RemoveEmptyEntries).Select(Values).ToList();
            if (nodes.Count == 0) return;
            string startType = nodes[0]["Type"].Trim();
            bool standard = startType.Length == 3 && startType[2] == 'S';
            string family = standard ? startType.Substring(0, 2) : startType;
            if (!standard)
            {
                // ENS（敌人轨道）、[APFS]（自动播放推子）等：OGKR 导入同样不支持，原样交给它统计
                Ignore(startType);
                return;
            }

            string colorId = "0", brightness = "0";
            string color;
            if (nodes[0].TryGetValue("C", out color))
            {
                var parts = color.Split(',');
                int index = Array.IndexOf(ColorNames, parts[0].Trim());
                colorId = Math.Max(0, index).ToString(CultureInfo.InvariantCulture);
                if (parts.Length > 1) brightness = parts[1].Trim();
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                string tag = family + (i == 0 ? "S" : i == nodes.Count - 1 ? "E" : "N");
                AddRow("LANE", new[] { tag, id }.Concat(T(nodes[i]["T"])).Concat(new[] { Format(XUnit(nodes[i]["X"])), colorId, brightness, "0" }).ToArray());
            }
            if (family == "WL" || family == "WR")
                walls.Add(Tuple.Create(family, int.Parse(id, CultureInfo.InvariantCulture), TotalGrid(nodes[0]["T"]), TotalGrid(nodes[nodes.Count - 1]["T"])));
        }

        /// <summary>
        /// Beam : id:(Type[..], X[u,g], T[u,g], W[宽度id][, OX[u,g]]) -> (…)。有 OX（发射位置偏移）的是倾斜激光 OBS/OBN/OBE。
        /// </summary>
        private void TranslateBeam(string id, string points)
        {
            var nodes = points.Split(new[] { "->" }, StringSplitOptions.RemoveEmptyEntries).Select(Values).ToList();
            bool oblique = nodes.Any(p => p.ContainsKey("OX"));
            string family = oblique ? "OB" : "BM";
            for (int i = 0; i < nodes.Count; i++)
            {
                string tag = family + (i == 0 ? "S" : i == nodes.Count - 1 ? "E" : "N");
                var fields = new List<string> { tag, id.Trim() };
                fields.AddRange(T(nodes[i]["T"]));
                fields.Add(Format(XUnit(nodes[i]["X"])));
                fields.Add(nodes[i]["W"].Trim());
                if (oblique)
                    fields.Add(((int)Math.Round(nodes[i].TryGetValue("OX", out var ox) ? XUnit(ox) : 0)).ToString(CultureInfo.InvariantCulture));
                AddRow("BEAM", fields.ToArray());
            }
        }

        /// <summary>Hold : 轨道id, critical, 是否墙上 : (X[u,g], T[u, g]) -> (X[u,g], T[u,g])</summary>
        private void TranslateHold(string head, string points)
        {
            var info = head.Split(',').Select(p => p.Trim()).ToArray();
            var nodes = points.Split(new[] { "->" }, StringSplitOptions.RemoveEmptyEntries).Select(Values).ToList();
            if (nodes.Count < 2)
            {
                Warn("HOLD 没有终点，已忽略：" + sourceText);
                return;
            }
            bool critical = info.Length > 1 && bool.TryParse(info[1], out var c) && c;
            AddRow("NOTES", new[] { critical ? "CHD" : "HLD", info[0] }
                .Concat(T(nodes[0]["T"])).Concat(XUnitGrid(nodes[0]["X"]))
                .Concat(T(nodes[1]["T"])).Concat(XUnitGrid(nodes[1]["X"])).ToArray());
        }

        /// <summary>LaneBlock 在指定一侧、起点时间落在其范围内的墙上（首尾都覆盖的优先）。</summary>
        private void ResolveLaneBlocks()
        {
            foreach (var block in laneBlocks)
            {
                string family = block.Item3 == "Right" ? "WR" : "WL";
                var wall = walls.Where(p => p.Item1 == family && p.Item3 <= block.Item4 && block.Item4 < p.Item4)
                    .OrderByDescending(p => p.Item4 >= block.Item5)
                    .FirstOrDefault();
                if (wall == null)
                {
                    reportWarning?.Invoke(string.Format("Line {0}: LaneBlock 的时间范围内没有{1}墙，已忽略：{2}", block.Item1, block.Item3 == "Right" ? "右" : "左", block.Item2));
                    continue;
                }
                rows.Add(new OgkrRow
                {
                    Section = "LANE_BLOCK",
                    Fields = new[] { "LBK", wall.Item2.ToString(CultureInfo.InvariantCulture) }.Concat(T(block.Item4)).Concat(new[] { "0" })
                        .Concat(T(block.Item5)).Concat(new[] { "0" }).ToArray(),
                    LineNumber = block.Item1,
                    SourceText = block.Item2
                });
            }
        }

        #endregion

        #region 子弹参数（OngekiFumenEditor 的枚举名 → OGKR 代码）

        private static string ShooterCode(string shooter)
        {
            switch (shooter.Trim())
            {
                case "Center": return "CEN";
                case "Enemy": return "ENE";
                default: return "UPS";
            }
        }

        private static string TargetCode(string target)
        {
            return target.Trim() == "Player" ? "PLR" : "FIX";
        }

        private static string SizeCode(string size)
        {
            return size.Trim() == "Large" ? "L" : "N";
        }

        private static string TypeCode(string type)
        {
            switch (type.Trim())
            {
                case "Square": return "SQR";
                case "Needle": return "NDL";
                default: return "CIR";
            }
        }

        private static string DamageCode(string damage)
        {
            switch (damage.Trim())
            {
                case "Hard": return "STR";
                case "Danger": return "DNG";
                default: return "NML";
            }
        }

        #endregion

        #region 解析

        /// <summary>文本中所有 Key[值]（同名的取第一个）。</summary>
        private static Dictionary<string, string> Values(string text)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match match in ValuePattern.Matches(text))
            {
                if (!result.ContainsKey(match.Groups[1].Value))
                    result.Add(match.Groups[1].Value, match.Groups[2].Value);
            }
            return result;
        }

        private static string Value(string text, string key)
        {
            return Values(text)[key];
        }

        private static string Get(Dictionary<string, string> values, string key, string fallback)
        {
            string value;
            return values.TryGetValue(key, out value) ? value.Trim() : fallback;
        }

        private static bool IsTrue(Dictionary<string, string> values, string key)
        {
            string value;
            bool result;
            return values.TryGetValue(key, out value) && bool.TryParse(value.Trim(), out result) && result;
        }

        /// <summary>“u,g” → TGrid 的两个字段（小节、格）。</summary>
        private static string[] T(string value)
        {
            var parts = value.Split(',');
            return new[] { ParseInt(parts[0]).ToString(CultureInfo.InvariantCulture), ParseInt(parts[1]).ToString(CultureInfo.InvariantCulture) };
        }

        private string[] T(long totalGrid)
        {
            long unit = (long)Math.Floor(totalGrid / (double)tResolution);
            return new[] { unit.ToString(CultureInfo.InvariantCulture), (totalGrid - unit * tResolution).ToString(CultureInfo.InvariantCulture) };
        }

        private long TotalGrid(string value)
        {
            var parts = value.Split(',');
            return (long)ParseInt(parts[0]) * tResolution + ParseInt(parts[1]);
        }

        /// <summary>“u,g” → XGrid 的 unit（含小数部分 g / XRESOLUTION）。</summary>
        private double XUnit(string value)
        {
            var parts = value.Split(',');
            return ParseDouble(parts[0]) + (parts.Length > 1 ? ParseInt(parts[1]) / (double)xResolution : 0);
        }

        /// <summary>“u,g” → NOTES 等行的 unit 与 grid 两个字段（unit 可能带小数）。</summary>
        private string[] XUnitGrid(string value)
        {
            var parts = value.Split(',');
            return new[] { Format(ParseDouble(parts[0])), (parts.Length > 1 ? ParseInt(parts[1]) : 0).ToString(CultureInfo.InvariantCulture) };
        }

        private static int ParseInt(string text)
        {
            return int.Parse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        /// <summary>OngekiFumenEditor 用当前区域设置写小数，先按 InvariantCulture、失败再按当前区域设置读。</summary>
        private static double ParseDouble(string text)
        {
            double value;
            if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return value;
            return double.Parse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture);
        }

        private static string Format(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        #endregion

        private void AddRow(string section, params string[] fields)
        {
            rows.Add(new OgkrRow { Section = section, Fields = fields, LineNumber = lineNumber, SourceText = sourceText });
        }

        private void Ignore(string command)
        {
            int count;
            ignored.TryGetValue(command, out count);
            ignored[command] = count + 1;
        }

        private void Warn(string message)
        {
            reportWarning?.Invoke("Line " + lineNumber + ": " + message);
        }
    }
}
