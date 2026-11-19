using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;
using Ched.Core.Ongeki;

namespace Ched.Components.Importer
{
    /// <summary>其他格式（.nyageki）翻译成的一行 OGKR：段名与字段（字段 0 为行名），以及原文件的行号和原文。</summary>
    internal class OgkrRow
    {
        public string Section;
        public string[] Fields;
        public int LineNumber;
        public string SourceText;
    }

    /// <summary>
    /// OGKR (Ongeki) 导入。坐标与各行的字段顺序与 <see cref="Exporter.OgkrExporter"/> 互逆。
    ///
    /// 轨道：同一时间起始（且同一时间结束）的红、绿、蓝线各一条合成一条完整 Slide（绿线取红蓝正中）；
    /// 其余红/绿/蓝线各自成为缺少另两色的 Slide。左右墙同理合成场地 Slide，落单的墙成为宽 1、缺少另一侧墙的场地 Slide，彩色线导入为 Line。
    /// 曲线：OngekiFumenEditor 的 #[CURVE] 段（LCO_CTRL）。一段一个控制点就是 SLIDE-Curve 的控制点（中心 → 控制点中心 → 中心）；
    /// 一段有多个控制点时在相邻控制点的中点插入不可见节点，拆成多段；无法表示的（左右线不对应等）按折线采样。
    /// 子弹：先按 BPL 取得速度等参数；同一时间、BPL 只有速度不同的子弹放进同一个 Damage。
    /// 其余：BPM / MET / SFL / EST(BOSS WAVE)、ISF(SLA)、LBK(exside)、激光(BMS/OBS)、BELL、FLICK、TAP/HLD（绑定为 CHIP / LONG）。
    /// </summary>
    public class OgkrImporter
    {
        private const int TicksPerBeat = 480;
        private const int TicksPerBar = TicksPerBeat * 4;
        private const int DefaultTResolution = 1920;
        private const int DefaultXResolution = 4096;
        /// <summary>缺少两色的 Slide 的宽度：红线在左端、绿线在 +1、蓝线在 +2。</summary>
        private const int SingleColorSlideWidth = 2;
        /// <summary>CHIP / LONG 引用的轨道不存在时，就近绑定的最大距离（lane）。</summary>
        private const float MaxSnapDistance = 1f;
        /// <summary>无法用控制点表示的曲线段按这个间隔（tick）采样成折线。</summary>
        private const int CurveSampleInterval = 30;

        private Action<string> reportWarning;
        private int tResolution;
        private int xResolution;
        private int roundedPoints;
        private int droppedLaneNodes;
        private int splitCurveSegments;
        private int sampledCurveSegments;
        private int ignoredBeamCurves;
        private readonly Dictionary<int, LineRef> laneHosts = new Dictionary<int, LineRef>();
        private readonly SortedDictionary<string, int> ignoredRows = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>(是否激光, 轨道 id) → 子节点序号 → 控制点（按文件中的顺序）。</summary>
        private readonly Dictionary<Tuple<bool, int>, Dictionary<int, List<LinePoint>>> curveControls = new Dictionary<Tuple<bool, int>, Dictionary<int, List<LinePoint>>>();

        public ScoreBook Import(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                return Import(stream);
            }
        }

        public ScoreBook Import(Stream stream, Action<string> reportWarning = null)
        {
            return Import(SplitSections(ReadLines(stream)), reportWarning);
        }

        /// <summary>
        /// 从其他格式翻译成的 OGKR 行导入（<see cref="NyagekiImporter"/>）。警告里显示原文件的行号与原文。
        /// </summary>
        internal ScoreBook Import(IEnumerable<OgkrRow> rows, Action<string> reportWarning)
        {
            var sections = new Dictionary<string, List<Row>>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                List<Row> section;
                if (!sections.TryGetValue(row.Section, out section))
                    sections[row.Section] = section = new List<Row>();
                section.Add(new Row
                {
                    Source = new SourceLine(row.LineNumber, row.SourceText),
                    Tag = row.Fields[0].ToUpperInvariant(),
                    Fields = row.Fields
                });
            }
            return Import(sections, reportWarning);
        }

        /// <summary>从“段名 → 行”的结构导入。</summary>
        private ScoreBook Import(Dictionary<string, List<Row>> sections, Action<string> reportWarning)
        {
            this.reportWarning = reportWarning;
            tResolution = DefaultTResolution;
            xResolution = DefaultXResolution;
            roundedPoints = 0;
            droppedLaneNodes = 0;
            splitCurveSegments = 0;
            sampledCurveSegments = 0;
            ignoredBeamCurves = 0;
            laneHosts.Clear();
            ignoredRows.Clear();
            curveControls.Clear();

            var scoreBook = new ScoreBook();
            var score = scoreBook.Score;
            score.TicksPerBeat = TicksPerBeat;

            var header = ApplyHeader(scoreBook, sections);
            ImportComposition(sections, score.Events, header);
            ReadCurveControls(sections);

            var notes = new NoteCollection();
            ImportLanes(sections, notes);
            ImportLaneBlocks(sections);
            ImportBullets(sections, notes);
            ImportBeams(sections, notes);
            ImportBells(sections, notes);
            ImportFlicks(sections, notes);
            ImportNotes(sections, notes);
            ImportSoflanAreas(sections, notes);
            score.Notes = notes;

            if (droppedLaneNodes > 0)
                Warn(null, string.Format("{0} 个红/绿/蓝线的中间节点 XUnit 为奇数（不在整数 lane 上），已丢弃（不完全导入）。", droppedLaneNodes));
            if (splitCurveSegments > 0)
                Warn(null, string.Format("{0} 段曲线有多个控制点，已在相邻控制点的中点插入不可见节点，拆成多段 SLIDE-Curve。", splitCurveSegments));
            if (sampledCurveSegments > 0)
                Warn(null, string.Format("{0} 段曲线无法用 SLIDE 的曲线控制点表示（左右线的控制点不对应等），已按折线导入（不可见节点）。", sampledCurveSegments));
            if (ignoredBeamCurves > 0)
                Warn(null, string.Format("{0} 段激光曲线无法表示（前后宽度不同等），已按直线导入。", ignoredBeamCurves));
            if (roundedPoints > 0)
                Warn(null, string.Format("{0} 个坐标不是整数 lane（轨道起点/终点、BELL、FLICK 等），已四舍五入。", roundedPoints));
            foreach (var ignored in ignoredRows)
                Warn(null, string.Format("已忽略 {0} 行 {1}（尚不支持）。", ignored.Value, ignored.Key));

            return scoreBook;
        }

        #region 读取

        private static List<SourceLine> ReadLines(Stream stream)
        {
            var result = new List<SourceLine>();
            using (var reader = new StreamReader(stream, Encoding.UTF8, true, 4096, leaveOpen: true))
            {
                string line;
                int number = 0;
                while ((line = reader.ReadLine()) != null)
                {
                    number++;
                    result.Add(new SourceLine(number, line));
                }
            }
            return result;
        }

        private static Dictionary<string, List<Row>> SplitSections(List<SourceLine> lines)
        {
            var sections = new Dictionary<string, List<Row>>(StringComparer.OrdinalIgnoreCase);
            List<Row> current = null;

            foreach (var sourceLine in lines)
            {
                string trimmed = sourceLine.Text.Trim();
                if (trimmed.Length == 0)
                    continue;

                // OngekiFumenEditor 把曲线段写成 #[CURVE]（游戏把它当作注释）
                string sectionHeader = trimmed.StartsWith("#[", StringComparison.Ordinal) ? trimmed.Substring(1) : trimmed;
                if (sectionHeader.StartsWith("[", StringComparison.Ordinal) && sectionHeader.EndsWith("]", StringComparison.Ordinal) && sectionHeader.Length > 2)
                {
                    string name = sectionHeader.Substring(1, sectionHeader.Length - 2).Trim();
                    if (!sections.TryGetValue(name, out current))
                    {
                        current = new List<Row>();
                        sections[name] = current;
                    }
                    continue;
                }

                if (current == null)
                    continue;

                var fields = trimmed.Split('\t').Select(p => p.Trim()).ToArray();
                current.Add(new Row
                {
                    Source = sourceLine,
                    Tag = fields[0].ToUpperInvariant(),
                    Fields = fields
                });
            }

            return sections;
        }

        private static IEnumerable<Row> GetRows(Dictionary<string, List<Row>> sections, string name)
        {
            List<Row> rows;
            return sections.TryGetValue(name, out rows) ? rows : Enumerable.Empty<Row>();
        }

        #endregion

        #region 头部 / COMPOSITION

        private Dictionary<string, string[]> ApplyHeader(ScoreBook scoreBook, Dictionary<string, List<Row>> sections)
        {
            var header = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in GetRows(sections, "HEADER"))
            {
                if (row.Fields.Length >= 2)
                    header[row.Tag] = row.Fields;
            }

            string[] fields;
            if (header.TryGetValue("CREATOR", out fields))
                scoreBook.NotesDesignerName = string.Join("\t", fields.Skip(1));

            int parsed;
            if (header.TryGetValue("TRESOLUTION", out fields) && TryParseInt(fields[1], out parsed) && parsed > 0)
                tResolution = parsed;
            if (header.TryGetValue("XRESOLUTION", out fields) && TryParseInt(fields[1], out parsed) && parsed > 0)
                xResolution = parsed;

            return header;
        }

        private void ImportComposition(Dictionary<string, List<Row>> sections, EventCollection events, Dictionary<string, string[]> header)
        {
            var bpms = new SortedDictionary<int, double>();
            var mets = new SortedDictionary<int, Tuple<int, int>>();
            var sfls = new List<Tuple<int, int, decimal, int>>();
            var waves = new SortedDictionary<int, string>();

            // BPM_DEF / MET_DEF 是 tick 0 的初始值，COMPOSITION 里 tick 0 的 BPM / MET 优先
            string[] fields;
            double bpm;
            bpms[0] = header.TryGetValue("BPM_DEF", out fields) && TryParseDouble(fields[1], out bpm) && bpm > 0 ? bpm : 120;
            int numerator, denominator;
            mets[0] = header.TryGetValue("MET_DEF", out fields) && fields.Length >= 3
                && TryParseInt(fields[1], out numerator) && TryParseInt(fields[2], out denominator) && numerator > 0 && denominator > 0
                ? Tuple.Create(numerator, denominator) : Tuple.Create(4, 4);

            foreach (var row in GetRows(sections, "COMPOSITION"))
            {
                int tick;
                switch (row.Tag)
                {
                    case "BPM":
                        if (!TryGetTick(row, 1, out tick) || !TryGetDouble(row, 3, out bpm) || bpm <= 0)
                        {
                            WarnMalformed(row);
                            continue;
                        }
                        bpms[tick] = bpm;
                        break;

                    case "MET":
                        if (!TryGetTick(row, 1, out tick) || !TryGetInt(row, 3, out numerator) || !TryGetInt(row, 4, out denominator)
                            || numerator <= 0 || denominator <= 0)
                        {
                            WarnMalformed(row);
                            continue;
                        }
                        mets[tick] = Tuple.Create(numerator, denominator);
                        break;

                    case "SFL":
                        int length, group = 0;
                        decimal speed;
                        if (!TryGetTick(row, 1, out tick) || !TryGetInt(row, 3, out length) || !TryGetDecimal(row, 4, out speed) || length <= 0
                            || (row.Fields.Length > 5 && !TryGetInt(row, 5, out group)))
                        {
                            WarnMalformed(row);
                            continue;
                        }
                        if (group < 0 || group > 14)
                        {
                            Warn(row.Source, "SFL 的 Group 不在 0〜14 之间，已忽略：" + row.Source.Text);
                            continue;
                        }
                        int endTick = ToTick(0, ToGrid(tick) + length);
                        sfls.Add(Tuple.Create(tick, endTick, speed, group));
                        break;

                    case "CLK":
                        break;

                    case "ISF":
                        // 由 ImportSoflanAreas 处理
                        break;

                    case "EST":
                        string wave = row.Fields.Length > 3 ? row.Fields[3].Trim().ToUpperInvariant() : null;
                        if (!TryGetTick(row, 1, out tick) || (wave != "WAVE1" && wave != "WAVE2" && wave != "BOSS"))
                        {
                            WarnMalformed(row);
                            continue;
                        }
                        // 0 时刻的 WAVE1 在导出时自动写出，不作为事件导入
                        if (tick == 0) continue;
                        waves[tick] = wave;
                        break;

                    default:
                        Ignore(row);
                        break;
                }
            }

            // BOSS WAVE 的种类由时间顺序决定（最后一个为 BOSS），与文件不一致时提示
            if (waves.Count > 0 && waves.Values.Take(waves.Count - 1).Contains("BOSS"))
                Warn(null, "EST 的 BOSS 不是时间上最后一个；导入后将以最后一个 EST 作为 BOSS 导出。");
            foreach (var pair in waves)
                events.BossWaveEvents.Add(new BossWaveEvent { Tick = pair.Key });

            foreach (var pair in bpms)
                events.BpmChangeEvents.Add(new BpmChangeEvent { Tick = pair.Key, Bpm = pair.Value });

            foreach (var pair in mets)
            {
                int bunbo = pair.Value.Item2;
                events.TimeSignatureChangeEvents.Add(new TimeSignatureChangeEvent
                {
                    Tick = pair.Key,
                    Numerator = pair.Value.Item1,
                    DenominatorExponent = GetDenominatorExponent(bunbo),
                    RawDenominator = IsPowerOfTwo(bunbo) ? 0 : bunbo
                });
            }

            // SFL 是一段区间：起点设为该速度，终点（同组没有别的 SFL 从这里开始时）回到 1
            foreach (var group in sfls.GroupBy(p => p.Item4))
            {
                var speeds = new SortedDictionary<int, decimal>();
                foreach (var sfl in group)
                    speeds[sfl.Item1] = sfl.Item3;
                foreach (var sfl in group.Where(p => !speeds.ContainsKey(p.Item2)))
                    speeds[sfl.Item2] = 1m;
                foreach (var pair in speeds)
                    events.HighSpeedChangeEvents.Add(new HighSpeedChangeEvent { Tick = pair.Key, SpeedRatio = pair.Value, Group = group.Key });
            }
        }

        #endregion

        #region 轨道

        private static bool TryGetLaneType(string tag, out FlatLaneType type)
        {
            type = FlatLaneType.Colorful;
            if (tag.Length != 3 || "SNE".IndexOf(tag[2]) < 0) return false;
            switch (tag.Substring(0, 2))
            {
                case "LL": type = FlatLaneType.Left; return true;
                case "LC": type = FlatLaneType.Center; return true;
                case "LR": type = FlatLaneType.Right; return true;
                case "WL": type = FlatLaneType.WallLeft; return true;
                case "WR": type = FlatLaneType.WallRight; return true;
                case "CL": type = FlatLaneType.Colorful; return true;
                default: return false;
            }
        }

        private static LineKind ToLineKind(FlatLaneType type)
        {
            switch (type)
            {
                case FlatLaneType.Left: return LineKind.Red;
                case FlatLaneType.Center: return LineKind.Green;
                case FlatLaneType.Right: return LineKind.Blue;
                case FlatLaneType.WallLeft: return LineKind.LeftSide;
                case FlatLaneType.WallRight: return LineKind.RightSide;
                default: return LineKind.Other;
            }
        }

        /// <summary>
        /// #[CURVE] 段：LCO_CTRL 轨道id 子节点序号 T X 起点种类。子节点序号是起点之后的第几个节点（从 0 起），
        /// 控制点属于该节点与前一个节点之间的那一段。LCO_PREC（曲线精度）只影响 OngekiFumenEditor 自己的插值，忽略。
        /// </summary>
        private void ReadCurveControls(Dictionary<string, List<Row>> sections)
        {
            foreach (var row in GetRows(sections, "CURVE"))
            {
                if (row.Tag == "LCO_PREC") continue;
                if (row.Tag != "LCO_CTRL")
                {
                    Ignore(row);
                    continue;
                }

                int recordId, childIndex, tick;
                float position;
                string startTag = Field(row, 7);
                FlatLaneType unused;
                bool isBeam = startTag.StartsWith("BM", StringComparison.Ordinal) || startTag.StartsWith("OB", StringComparison.Ordinal);
                if (!TryGetInt(row, 1, out recordId) || !TryGetInt(row, 2, out childIndex) || childIndex < 0
                    || !TryGetTick(row, 3, out tick, true) || !TryGetX(row, 5, 6, out position)
                    || (!isBeam && !TryGetLaneType(startTag, out unused)))
                {
                    WarnMalformed(row);
                    continue;
                }

                var key = Tuple.Create(isBeam, recordId);
                Dictionary<int, List<LinePoint>> children;
                if (!curveControls.TryGetValue(key, out children))
                    curveControls[key] = children = new Dictionary<int, List<LinePoint>>();
                List<LinePoint> controls;
                if (!children.TryGetValue(childIndex, out controls))
                    children[childIndex] = controls = new List<LinePoint>();
                controls.Add(new LinePoint(tick, position));
            }
        }

        /// <summary>
        /// 一段有 N ≥ 2 个控制点（OngekiFumenEditor 的 N+1 阶贝塞尔）时，在相邻两个控制点的正中（tick 与位置各取中点）插入节点，
        /// 拆成 N 段各有一个控制点的二次贝塞尔，即 SLIDE-Curve 的一个控制点。返回 N−1 个中点；
        /// 控制点与中点在 (t0, t1) 内不按时间严格递增时返回 null（这一段无法这样拆开）。
        /// </summary>
        private static List<LinePoint> GetControlMidpoints(int t0, List<LinePoint> controls, int t1)
        {
            var mids = new List<LinePoint>();
            for (int j = 0; j + 1 < controls.Count; j++)
                mids.Add(new LinePoint((controls[j].Tick + controls[j + 1].Tick) / 2, (controls[j].Position + controls[j + 1].Position) / 2));
            int last = t0;
            for (int j = 0; j < controls.Count; j++)
            {
                if (controls[j].Tick <= last) return null;
                last = controls[j].Tick;
                int next = j < mids.Count ? mids[j].Tick : t1;
                if (next <= last) return null;
                last = next;
            }
            return mids;
        }

        /// <summary>
        /// OngekiFumenEditor 的曲线：[前一节点, 控制点…, 本节点] 的贝塞尔（de Casteljau，(tick, 位置) 坐标）在 tick 处的位置。
        /// 按参数 t 采样后在相邻采样点间线性插值。
        /// </summary>
        private static float EvaluateCurve(LinePoint start, List<LinePoint> controls, LinePoint end, int tick)
        {
            const int samples = 256;
            var points = new List<LinePoint> { start };
            points.AddRange(controls);
            points.Add(end);
            var xs = new double[points.Count];
            var ys = new double[points.Count];
            double prevTick = start.Tick, prevPos = start.Position;
            for (int s = 1; s <= samples; s++)
            {
                double t = s / (double)samples;
                for (int i = 0; i < points.Count; i++)
                {
                    ys[i] = points[i].Tick;
                    xs[i] = points[i].Position;
                }
                for (int depth = 1; depth < points.Count; depth++)
                {
                    for (int i = 0; i < points.Count - depth; i++)
                    {
                        ys[i] += (ys[i + 1] - ys[i]) * t;
                        xs[i] += (xs[i + 1] - xs[i]) * t;
                    }
                }
                if (ys[0] >= tick)
                {
                    if (ys[0] - prevTick < 1e-9) return (float)xs[0];
                    return (float)(prevPos + (xs[0] - prevPos) * (tick - prevTick) / (ys[0] - prevTick));
                }
                prevTick = ys[0];
                prevPos = xs[0];
            }
            return end.Position;
        }

        private List<LaneRecord> ReadLanes(Dictionary<string, List<Row>> sections)
        {
            var records = new Dictionary<int, LaneRecord>();
            foreach (var row in GetRows(sections, "LANE"))
            {
                FlatLaneType type;
                if (!TryGetLaneType(row.Tag, out type))
                {
                    Ignore(row);
                    continue;
                }

                int recordId, tick, colorId = 0, brightness = Line.DefaultBrightness;
                float position;
                if (!TryGetInt(row, 1, out recordId) || !TryGetTick(row, 2, out tick, true) || !TryGetX(row, 4, -1, out position))
                {
                    WarnMalformed(row);
                    continue;
                }
                if (type == FlatLaneType.Colorful && row.Fields.Length > 5)
                    TryGetInt(row, 5, out colorId);
                // CLS 的 brightness 列（tag recordId T T X colorId brightness …）
                if (type == FlatLaneType.Colorful && row.Fields.Length > 6 && !TryGetInt(row, 6, out brightness))
                    brightness = Line.DefaultBrightness;

                LaneRecord record;
                if (!records.TryGetValue(recordId, out record))
                {
                    record = new LaneRecord { RecordId = recordId, Type = type, ColorId = colorId, Brightness = brightness, Source = row.Source };
                    records.Add(recordId, record);
                }
                else if (record.Type != type)
                {
                    Warn(row.Source, string.Format("轨道 {0} 混有不同种类的点，已忽略：{1}", recordId, row.Source.Text));
                    continue;
                }
                record.Points.Add(new LinePoint(tick, position));
            }

            var result = new List<LaneRecord>();
            foreach (var record in records.Values)
            {
                // 曲线控制点按子节点序号（文件中起点之后的第几个点）挂到该节点上，以节点的 tick 为键
                Dictionary<int, List<LinePoint>> children;
                if (curveControls.TryGetValue(Tuple.Create(false, record.RecordId), out children))
                {
                    foreach (var child in children)
                    {
                        if (child.Key + 1 < record.Points.Count)
                            record.Controls[record.Points[child.Key + 1].Tick] = child.Value;
                        else
                            Warn(record.Source, string.Format("轨道 {0} 没有第 {1} 个子节点，曲线控制点已忽略。", record.RecordId, child.Key));
                    }
                }

                // 同一 tick 的点只保留最后一个（OrderBy 是稳定排序，保持文件中的先后）
                var points = record.Points.OrderBy(p => p.Tick).GroupBy(p => p.Tick).Select(g => g.Last()).ToList();

                // 从小节 −1 开始的轨道：截掉 tick 0 之前的部分，在 tick 0 处插值补一个起点
                int first = points.FindIndex(p => p.Tick >= 0);
                if (first > 0)
                {
                    var before = points[first - 1];
                    var after = points[first];
                    if (after.Tick > 0)
                        points[first - 1] = new LinePoint(0, before.Position + (after.Position - before.Position) * -before.Tick / (after.Tick - before.Tick));
                    points.RemoveRange(0, after.Tick > 0 ? first - 1 : first);
                }
                else if (first < 0)
                {
                    points.Clear();
                }

                // 导入为不完全导入：红绿蓝线的中间节点(Next)不在整数 lane 上（XUnit 为奇数）时直接丢弃，不四舍五入；
                // 起点与终点保留（仍按四舍五入取整）。带曲线控制点的轨道的节点是曲线的端点，丢掉会改变曲线，保留（取整）
                if ((record.Type == FlatLaneType.Left || record.Type == FlatLaneType.Center || record.Type == FlatLaneType.Right)
                    && record.Controls.Count == 0)
                {
                    int lastIndex = points.Count - 1;
                    var kept = points.Where((p, i) => i == 0 || i == lastIndex || Math.Abs(p.Position - Math.Round(p.Position)) < 1e-3f).ToList();
                    droppedLaneNodes += points.Count - kept.Count;
                    points = kept;
                }

                if (points.Count < 2)
                {
                    Warn(record.Source, string.Format("轨道 {0} 不足两个点，已忽略。", record.RecordId));
                    continue;
                }
                record.Points.Clear();
                record.Points.AddRange(points);
                // 起点被截掉（tick 0 之前）时，以新起点为终点的段不再有控制点
                foreach (int tick in record.Controls.Keys.Where(t => t <= record.StartTick || !record.Points.Any(p => p.Tick == t)).ToList())
                    record.Controls.Remove(tick);
                SplitMultiControlSegments(record);
                result.Add(record);
            }
            return result;
        }

        /// <summary>有多个控制点的段在相邻控制点的中点插入不可见节点（<see cref="GetControlMidpoints"/>），每段只留一个控制点。</summary>
        private void SplitMultiControlSegments(LaneRecord record)
        {
            for (int i = record.Points.Count - 1; i >= 1; i--)
            {
                var controls = record.GetControls(record.Points[i].Tick);
                if (controls == null || controls.Count < 2) continue;
                int t1 = record.Points[i].Tick;
                var mids = GetControlMidpoints(record.Points[i - 1].Tick, controls, t1);
                if (mids == null) continue;

                record.Points.InsertRange(i, mids);
                for (int j = 0; j < mids.Count; j++)
                {
                    record.HiddenTicks.Add(mids[j].Tick);
                    record.Controls[mids[j].Tick] = new List<LinePoint> { controls[j] };
                }
                record.Controls[t1] = new List<LinePoint> { controls[controls.Count - 1] };
                splitCurveSegments++;
            }
        }

        private void ImportLanes(Dictionary<string, List<Row>> sections, NoteCollection notes)
        {
            var records = ReadLanes(sections);
            var used = new HashSet<LaneRecord>();
            int greenOffCenter = 0;

            // 红绿蓝：同一时间起止的三条合成完整 Slide
            foreach (var red in records.Where(p => p.Type == FlatLaneType.Left).OrderBy(p => p.StartTick).ThenBy(p => p.StartPosition))
            {
                var green = FindPartner(records, used, red, FlatLaneType.Center, p => true);
                var blue = FindPartner(records, used, red, FlatLaneType.Right, p => p.StartPosition > red.StartPosition);
                if (green == null || blue == null) continue;

                var slide = TryCreatePairedSlide(red, blue, SlideVariant.Normal);
                if (slide == null) continue;

                if (green.Points.Any(p => { float pos; return slide.TryGetLinePosition(LineKind.Green, 0, p.Tick, out pos) && Math.Abs(pos - p.Position) > 0.5f; }))
                    greenOffCenter++;

                notes.Slides.Add(slide);
                Register(red, slide, LineKind.Red, used);
                Register(green, slide, LineKind.Green, used);
                Register(blue, slide, LineKind.Blue, used);
            }

            // 左右墙：同一时间起止的两条合成场地 Slide
            foreach (var left in records.Where(p => p.Type == FlatLaneType.WallLeft).OrderBy(p => p.StartTick).ThenBy(p => p.StartPosition))
            {
                var right = FindPartner(records, used, left, FlatLaneType.WallRight, p => p.StartPosition > left.StartPosition);
                if (right == null) continue;

                var slide = TryCreatePairedSlide(left, right, SlideVariant.Field);
                if (slide == null) continue;

                notes.Slides.Add(slide);
                Register(left, slide, LineKind.LeftSide, used);
                Register(right, slide, LineKind.RightSide, used);
            }

            // 彩色线 → Colorful 变体的 Slide。同一路径上的 R/G/B（colorId 17/18/19）几条合成一条自定义颜色，其余每条一个预设颜色
            var colorfulGroups = records
                .Where(p => p.Type == FlatLaneType.Colorful && !used.Contains(p))
                .OrderBy(p => p.StartTick).ThenBy(p => p.RecordId)
                .GroupBy(GetPathKey);
            foreach (var group in colorfulGroups)
            {
                var members = group.ToList();
                Color custom;
                if (OngekiColors.TryComposeCustomColor(members.Select(p => Tuple.Create(p.ColorId, p.Brightness)).ToList(), out custom))
                {
                    var mixed = TryCreateColorfulSlide(members[0], OngekiColors.CustomColorId, OngekiColors.DefaultBrightness, custom);
                    if (mixed != null)
                    {
                        notes.Slides.Add(mixed);
                        foreach (var member in members) Register(member, mixed, LineKind.Other, used);
                        continue;
                    }
                }
                foreach (var member in members)
                {
                    var slide = TryCreateColorfulSlide(member, member.ColorId, member.Brightness, Color.White);
                    if (slide == null) continue; // 超出范围的退回旧的 Line
                    notes.Slides.Add(slide);
                    Register(member, slide, LineKind.Other, used);
                }
            }

            foreach (var record in records.Where(p => !used.Contains(p)).OrderBy(p => p.StartTick).ThenBy(p => p.RecordId))
            {
                var kind = ToLineKind(record.Type);
                Slide single = null;
                if (kind == LineKind.Red || kind == LineKind.Green || kind == LineKind.Blue)
                    single = TryCreateSingleColorSlide(record, kind);
                else if (kind == LineKind.LeftSide || kind == LineKind.RightSide)
                    single = TryCreateSingleWallSlide(record, kind);
                if (single != null)
                {
                    notes.Slides.Add(single);
                    Register(record, single, kind, used);
                    continue;
                }

                var line = CreateLine(record, kind);
                notes.Lines.Add(line);
                Register(record, line, kind, used);
            }

            if (greenOffCenter > 0)
                Warn(null, string.Format("{0} 条完整 SLIDE 的绿线不在红蓝线正中，已改为红蓝线的中线。", greenOffCenter));
        }

        /// <summary>与 anchor 同时起止、尚未使用的 type 轨道中，起点离 anchor 最近的一条。</summary>
        private static LaneRecord FindPartner(List<LaneRecord> records, HashSet<LaneRecord> used, LaneRecord anchor, FlatLaneType type, Func<LaneRecord, bool> predicate)
        {
            return records
                .Where(p => p.Type == type && !used.Contains(p) && p.StartTick == anchor.StartTick && p.EndTick == anchor.EndTick && predicate(p))
                .OrderBy(p => Math.Abs(p.StartPosition - anchor.StartPosition))
                .FirstOrDefault();
        }

        private void Register(LaneRecord record, ILineHost host, LineKind kind, HashSet<LaneRecord> used)
        {
            laneHosts[record.RecordId] = new LineRef(host, kind, 0);
            used.Add(record);
        }

        /// <summary>
        /// 以 left 为左端、right 为右端合成一条 Slide（两条线的转折点合并，各点取整到 lane）。
        /// 宽度不足 1 或超出轨道范围时返回 null。
        /// </summary>
        private Slide TryCreatePairedSlide(LaneRecord left, LaneRecord right, SlideVariant variant)
        {
            if (left.HasCurves || right.HasCurves)
                return TryCreateCurvedPairedSlide(left, right, variant);

            var ticks = left.Points.Select(p => p.Tick).Union(right.Points.Select(p => p.Tick)).OrderBy(p => p).ToList();
            int rounded = 0;
            var lefts = ticks.Select(t => RoundLane(left.GetPosition(t), ref rounded)).ToList();
            var rights = ticks.Select(t => RoundLane(right.GetPosition(t), ref rounded)).ToList();

            var slide = new Slide { StartTick = ticks[0], Variant = variant };
            try
            {
                slide.SetPosition(lefts[0], rights[0] - lefts[0]);
                for (int i = 1; i < ticks.Count; i++)
                    AddStep(slide, ticks[i], lefts[i], rights[i] - lefts[i]);
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }

            roundedPoints += rounded;
            return slide;
        }

        /// <summary>
        /// 至少一条线带曲线控制点时合成 Slide。两条线的节点合并后逐段处理（每段至多一个控制点，见 <see cref="SplitMultiControlSegments"/>）：
        /// 左右的控制点在同一 tick、平移关系（宽度不变）→ SLIDE-Curve；以轨道中心左右对称 → Symmetry；
        /// 只有一侧弯曲 → Edge（另一侧走直线）；其余（控制点不对应、曲线段被另一条线的节点切开等）按折线采样。
        /// </summary>
        private Slide TryCreateCurvedPairedSlide(LaneRecord left, LaneRecord right, SlideVariant variant)
        {
            var ticks = left.Points.Select(p => p.Tick).Union(right.Points.Select(p => p.Tick)).OrderBy(p => p).ToList();
            int rounded = 0, unused = 0;
            int lanes = Constants.LanesCount;

            var slide = new Slide { StartTick = ticks[0], Variant = variant };
            try
            {
                int prevLeft = RoundLane(left.GetPosition(ticks[0]), ref rounded);
                int prevRight = RoundLane(right.GetPosition(ticks[0]), ref rounded);
                slide.SetPosition(prevLeft, prevRight - prevLeft);
                for (int i = 1; i < ticks.Count; i++)
                {
                    int t0 = ticks[i - 1], t1 = ticks[i];
                    int nextLeft = RoundLane(left.GetPosition(t1), ref rounded);
                    int nextRight = RoundLane(right.GetPosition(t1), ref rounded);
                    bool leftSplit, rightSplit;
                    var lc = left.GetSegmentControls(t0, t1, out leftSplit);
                    var rc = right.GetSegmentControls(t0, t1, out rightSplit);
                    bool inSegment(List<LinePoint> c) => c.Count == 1 && c[0].Tick > t0 && c[0].Tick < t1;

                    bool handled = false;
                    if (!leftSplit && !rightSplit)
                    {
                        if (lc == null && rc == null)
                        {
                            handled = true;
                        }
                        else if (lc != null && rc != null && inSegment(lc) && inSegment(rc) && lc[0].Tick == rc[0].Tick)
                        {
                            int cl = RoundLane(lc[0].Position, ref unused), cr = RoundLane(rc[0].Position, ref unused);
                            int width = prevRight - prevLeft;
                            if (cr - cl == width && nextRight - nextLeft == width)
                            {
                                slide.AddStep(lc[0].Tick - slide.StartTick, cl, width, true, SlideCurveType.Curve);
                                handled = true;
                            }
                            else if (cl + cr == lanes && prevLeft + prevRight == lanes && nextLeft + nextRight == lanes)
                            {
                                slide.AddStep(lc[0].Tick - slide.StartTick, cl, cr - cl, true, SlideCurveType.Symmetry);
                                handled = true;
                            }
                        }
                        else if (lc == null ? inSegment(rc) : rc == null && inSegment(lc))
                        {
                            // Edge：手柄在起点右侧时弯曲右边，控制点 = 手柄的右缘；在左侧时弯曲左边，控制点 = 手柄的左缘
                            var c = (lc ?? rc)[0];
                            int cx = RoundLane(c.Position, ref unused);
                            if (rc != null)
                            {
                                int handleLane = slide.StartLaneIndex + 1;
                                slide.AddStep(c.Tick - slide.StartTick, handleLane, cx - handleLane, true, SlideCurveType.Edge);
                                handled = true;
                            }
                            else if (cx < slide.StartLaneIndex)
                            {
                                slide.AddStep(c.Tick - slide.StartTick, cx, 1, true, SlideCurveType.Edge);
                                handled = true;
                            }
                        }
                    }
                    if (!handled)
                    {
                        SampleCurveSegment(slide, left.GetPosition, right.GetPosition, t0, t1);
                        sampledCurveSegments++;
                    }

                    slide.AddStep(t1 - slide.StartTick, nextLeft, nextRight - nextLeft, left.IsVisibleNode(t1) || right.IsVisibleNode(t1));
                    prevLeft = nextLeft;
                    prevRight = nextRight;
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }

            roundedPoints += rounded;
            return slide;
        }

        /// <summary>
        /// 无法用控制点表示的曲线段：在 (t0, t1) 内每隔 <see cref="CurveSampleInterval"/> tick 采样一次，
        /// 左右缘取整后与上一个采样点不同时加一个不可见节点（宽度不足 1 的采样点跳过）。
        /// </summary>
        private static void SampleCurveSegment(Slide slide, Func<int, float> leftAt, Func<int, float> rightAt, int t0, int t1)
        {
            int unused = 0, lastLeft = int.MinValue, lastRight = int.MinValue;
            for (int t = t0 + CurveSampleInterval; t < t1; t += CurveSampleInterval)
            {
                int left = RoundLane(leftAt(t), ref unused), right = RoundLane(rightAt(t), ref unused);
                if (right - left < 1 || (left == lastLeft && right == lastRight)) continue;
                slide.AddStep(t - slide.StartTick, left, right - left, false);
                lastLeft = left;
                lastRight = right;
            }
        }

        /// <summary>只有 kind 一色的 Slide（缺少另两色），宽度固定为 <see cref="SingleColorSlideWidth"/>。</summary>
        private Slide TryCreateSingleColorSlide(LaneRecord record, LineKind kind)
        {
            switch (kind)
            {
                case LineKind.Red: return TryCreateSingleLineSlide(record, 0, SingleColorSlideWidth, SlideVariant.Normal, SlideMissingColor.GreenBlue);
                case LineKind.Green: return TryCreateSingleLineSlide(record, SingleColorSlideWidth / 2, SingleColorSlideWidth, SlideVariant.Normal, SlideMissingColor.RedBlue);
                default: return TryCreateSingleLineSlide(record, SingleColorSlideWidth, SingleColorSlideWidth, SlideVariant.Normal, SlideMissingColor.RedGreen);
            }
        }

        /// <summary>落单的墙：宽 1 的场地 Slide，缺少另一侧的墙（场地 Slide 用 Red / Blue 表示缺少左 / 右墙）。</summary>
        private Slide TryCreateSingleWallSlide(LaneRecord record, LineKind kind)
        {
            return kind == LineKind.RightSide
                ? TryCreateSingleLineSlide(record, 1, 1, SlideVariant.Field, SlideMissingColor.Red)
                : TryCreateSingleLineSlide(record, 0, 1, SlideVariant.Field, SlideMissingColor.Blue);
        }

        /// <summary>
        /// 只有一条线的 Slide：线在 Slide 左缘 + offset 处，宽度固定为 width。
        /// 一段一个控制点时写成 SLIDE-Curve 的控制点（宽度不变，就是这条线自己的曲线）；其余曲线段按折线采样。
        /// </summary>
        private Slide TryCreateSingleLineSlide(LaneRecord record, int offset, int width, SlideVariant variant, SlideMissingColor missing)
        {
            int rounded = 0, unused = 0;
            var slide = new Slide { StartTick = record.StartTick, Variant = variant, MissingColor = missing };
            try
            {
                slide.SetPosition(RoundLane(record.Points[0].Position, ref rounded) - offset, width);
                for (int i = 1; i < record.Points.Count; i++)
                {
                    int t0 = record.Points[i - 1].Tick, t1 = record.Points[i].Tick;
                    var controls = record.GetControls(t1);
                    if (controls != null)
                    {
                        if (controls.Count == 1 && controls[0].Tick > t0 && controls[0].Tick < t1)
                        {
                            slide.AddStep(controls[0].Tick - slide.StartTick, RoundLane(controls[0].Position, ref unused) - offset, width, true, SlideCurveType.Curve);
                        }
                        else
                        {
                            SampleCurveSegment(slide, t => record.GetPosition(t) - offset, t => record.GetPosition(t) - offset + width, t0, t1);
                            sampledCurveSegments++;
                        }
                    }
                    slide.AddStep(t1 - slide.StartTick, RoundLane(record.Points[i].Position, ref rounded) - offset, width, record.IsVisibleNode(t1));
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }

            roundedPoints += rounded;
            return slide;
        }

        /// <summary>彩色线：宽 <see cref="SingleColorSlideWidth"/> 的 Colorful Slide，线在中心。超出轨道范围时返回 null。</summary>
        private Slide TryCreateColorfulSlide(LaneRecord record, int colorId, int brightness, Color customColor)
        {
            var slide = TryCreateSingleLineSlide(record, SingleColorSlideWidth / 2, SingleColorSlideWidth, SlideVariant.Colorful, SlideMissingColor.None);
            if (slide == null) return null;
            slide.ColorfulColorId = colorId;
            slide.ColorfulBrightness = brightness;
            slide.ColorfulCustomColor = customColor;
            return slide;
        }

        /// <summary>轨道的路径（节点与控制点）。路径相同的彩色线才可能是同一条自定义颜色拆出来的。</summary>
        private static string GetPathKey(LaneRecord record)
        {
            string format(LinePoint p) => p.Tick.ToString(CultureInfo.InvariantCulture) + ":" + p.Position.ToString("R", CultureInfo.InvariantCulture);
            return string.Join(";", record.Points.Select(p =>
            {
                var controls = record.GetControls(p.Tick);
                return format(p) + (controls == null ? "" : "[" + string.Join(",", controls.Select(format)) + "]");
            }));
        }

        private static void AddStep(Slide slide, int tick, int lane, int width)
        {
            var step = new Slide.StepTap(slide) { TickOffset = tick - slide.StartTick, IsVisible = true };
            step.SetPosition(lane - slide.StartLaneIndex, width - slide.StartWidth);
            slide.StepNotes.Add(step);
        }

        /// <summary>彩色线（以及无法合成 Slide 的线）：Line 没有曲线控制点，曲线段按 <see cref="CurveSampleInterval"/> 采样成折线。</summary>
        private static Line CreateLine(LaneRecord record, LineKind kind)
        {
            var start = record.Points[0];
            var line = new Line { StartTick = start.Tick, Position = start.Position, Kind = kind };
            if (kind == LineKind.Other)
            {
                line.OtherColor = OngekiColors.GetColor(record.ColorId);
                line.Brightness = record.Brightness;
            }
            for (int i = 1; i < record.Points.Count; i++)
            {
                var point = record.Points[i];
                if (record.GetControls(point.Tick) != null)
                {
                    for (int t = record.Points[i - 1].Tick + CurveSampleInterval; t < point.Tick; t += CurveSampleInterval)
                        line.Steps.Add(new LineStep { TickOffset = t - start.Tick, PositionOffset = record.GetPosition(t) - start.Position });
                }
                line.Steps.Add(new LineStep { TickOffset = point.Tick - start.Tick, PositionOffset = point.Position - start.Position });
            }
            return line;
        }

        /// <summary>LBK：墙上的 exside 区间。只有并入场地 Slide 的墙能标记。</summary>
        private void ImportLaneBlocks(Dictionary<string, List<Row>> sections)
        {
            foreach (var row in GetRows(sections, "LANE_BLOCK"))
            {
                if (row.Tag != "LBK")
                {
                    Ignore(row);
                    continue;
                }

                // LBK id T X T X；X 带 grid 时共 10 个字段
                int laneId, startTick, endTick;
                if (!TryGetInt(row, 1, out laneId) || !TryGetTick(row, 2, out startTick, true)
                    || !TryGetTick(row, row.Fields.Length >= 10 ? 6 : 5, out endTick, true) || endTick <= startTick)
                {
                    WarnMalformed(row);
                    continue;
                }
                // 墙在 tick 0 处被截断，区间也一样
                startTick = Math.Max(0, startTick);
                if (endTick <= startTick) continue;

                LineRef wall;
                var host = laneHosts.TryGetValue(laneId, out wall) ? wall.Host as IExSideHost : null;
                if (host == null || (wall.Color != LineKind.LeftSide && wall.Color != LineKind.RightSide))
                {
                    Warn(row.Source, string.Format("LBK 所在的轨道 {0} 不是导入为场地 SLIDE 的墙，已忽略。", laneId));
                    continue;
                }
                if (!ExSideHelper.Contains(host.GetExSideRanges(wall.Color), startTick, endTick))
                    host.ToggleExSide(wall.Color, startTick, endTick);
            }
        }

        #endregion

        #region 子弹 / 激光

        private Dictionary<string, BulletPalette> ReadBulletPalettes(Dictionary<string, List<Row>> sections)
        {
            var palettes = new Dictionary<string, BulletPalette>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in GetRows(sections, "B_PALETTE"))
            {
                if (row.Tag != "BPL")
                {
                    Ignore(row);
                    continue;
                }
                if (row.Fields.Length < 2 || row.Fields[1].Length == 0)
                {
                    WarnMalformed(row);
                    continue;
                }

                // BPL id shooter placeOffset target speed size type randomOffset；缺少的字段取默认值
                var palette = new BulletPalette();
                string shooter = Field(row, 2);
                palette.Shooter = shooter == "CEN" ? BulletShooter.Center : shooter == "ENE" ? BulletShooter.Snow : BulletShooter.Straight;
                TryGetInt(row, 3, out palette.PlaceOffset);
                palette.Target = Field(row, 4) == "PLR" ? BulletTarget.Player : BulletTarget.Fixed;
                if (!TryGetDecimal(row, 5, out palette.Speed))
                    palette.Speed = Bullet.DefaultSpeed;
                palette.Size = Field(row, 6).StartsWith("L", StringComparison.Ordinal) ? BulletSize.Large : BulletSize.Normal;
                string shape = Field(row, 7);
                palette.Shape = shape == "SQR" ? BulletShape.Trapezoid : shape == "NDL" ? BulletShape.Needle : BulletShape.Circle;
                TryGetInt(row, 8, out palette.RandomOffset);

                palettes[row.Fields[1]] = palette;
            }
            return palettes;
        }

        /// <summary>
        /// BLT 按 (时间, BPL 中除速度以外的参数) 分组，每组一个 Damage；速度、颜色、形状留在各颗子弹上。
        /// 子弹的位置是 lane 边界，Damage 取覆盖全部子弹的最小范围。
        /// </summary>
        private void ImportBullets(Dictionary<string, List<Row>> sections, NoteCollection notes)
        {
            var palettes = ReadBulletPalettes(sections);
            var pending = new List<PendingBullet>();

            foreach (var row in GetRows(sections, "BULLET"))
            {
                if (row.Tag != "BLT")
                {
                    Ignore(row);
                    continue;
                }

                int tick;
                float position;
                if (row.Fields.Length < 5 || !TryGetTick(row, 2, out tick) || !TryGetX(row, 4, -1, out position))
                {
                    WarnMalformed(row);
                    continue;
                }

                BulletPalette palette;
                if (!palettes.TryGetValue(row.Fields[1], out palette))
                {
                    Warn(row.Source, "BLT 引用的 BPL 不存在，已忽略：" + row.Source.Text);
                    continue;
                }

                string damage = Field(row, 5);
                var color = damage == "STR" ? BulletColor.Purple : damage == "DNG" ? BulletColor.Orange : BulletColor.Normal;
                pending.Add(new PendingBullet
                {
                    Tick = tick,
                    Lane = RoundLane(position, ref roundedPoints),
                    Palette = palette,
                    Variant = (BulletVariant)((int)color * 3 + (int)palette.Shape)
                });
            }

            foreach (var group in pending.GroupBy(p => Tuple.Create(p.Tick, p.Palette.DamageKey)).OrderBy(g => g.Key.Item1))
            {
                var first = group.First().Palette;
                int left = group.Min(p => p.Lane), max = group.Max(p => p.Lane);
                var damage = new Damage
                {
                    Tick = group.Key.Item1,
                    Shooter = first.Shooter,
                    PlaceOffset = first.PlaceOffset,
                    Target = first.Target,
                    Size = first.Size,
                    RandomOffset = first.RandomOffset
                };
                damage.SetPosition(left, Math.Max(1, Math.Min(Constants.LaneExtCount, max - left)));
                notes.Damages.Add(damage);

                foreach (var bullet in group)
                {
                    notes.Bullets.Add(new Bullet(damage, bullet.Lane - left)
                    {
                        Speed = bullet.Palette.Speed,
                        Variant = bullet.Variant
                    });
                }
            }
        }

        /// <summary>BMS/BMN/BME（倾斜激光 OBS/OBN/OBE 多一个发射偏移）：每个 recordId 一条激光 Slide。</summary>
        private void ImportBeams(Dictionary<string, List<Row>> sections, NoteCollection notes)
        {
            var beams = new Dictionary<int, List<BeamPoint>>();
            foreach (var row in GetRows(sections, "BEAM"))
            {
                bool oblique = row.Tag == "OBS" || row.Tag == "OBN" || row.Tag == "OBE";
                if (!oblique && row.Tag != "BMS" && row.Tag != "BMN" && row.Tag != "BME")
                {
                    Ignore(row);
                    continue;
                }

                int recordId, tick, widthId, shootOffset = 0;
                float center;
                if (!TryGetInt(row, 1, out recordId) || !TryGetTick(row, 2, out tick) || !TryGetX(row, 4, -1, out center)
                    || !TryGetInt(row, 5, out widthId) || (oblique && !TryGetInt(row, 6, out shootOffset)))
                {
                    WarnMalformed(row);
                    continue;
                }

                List<BeamPoint> points;
                if (!beams.TryGetValue(recordId, out points))
                {
                    points = new List<BeamPoint>();
                    beams.Add(recordId, points);
                }
                points.Add(new BeamPoint { Tick = tick, Center = center, WidthId = widthId, ShootOffset = shootOffset, Source = row.Source });
            }

            // 曲线控制点按子节点序号（文件中起点之后的第几个点）挂到该点上
            foreach (var beam in beams)
            {
                Dictionary<int, List<LinePoint>> children;
                if (!curveControls.TryGetValue(Tuple.Create(true, beam.Key), out children)) continue;
                foreach (var child in children.Where(p => p.Key + 1 < beam.Value.Count))
                    beam.Value[child.Key + 1].Controls = child.Value;
            }

            foreach (var beam in beams.OrderBy(p => p.Key))
            {
                var points = beam.Value.OrderBy(p => p.Tick).GroupBy(p => p.Tick).Select(g => g.Last()).ToList();
                if (points.Count < 2)
                {
                    Warn(beam.Value[0].Source, string.Format("激光 {0} 不足两个点，已忽略。", beam.Key));
                    continue;
                }

                int rounded = 0;
                var widths = points.Select(p => BeamWidths.LaneWidths[Math.Max(1, Math.Min(BeamWidths.LaneWidths.Length, p.WidthId)) - 1]).ToList();
                var lanes = points.Select((p, i) => RoundLane(p.Center - widths[i] / 2f, ref rounded)).ToList();

                var slide = new Slide { StartTick = points[0].Tick, Variant = SlideVariant.Beam, BeamShootOffset = points[0].ShootOffset };
                try
                {
                    slide.SetPosition(lanes[0], widths[0]);
                    for (int i = 1; i < points.Count; i++)
                    {
                        if (points[i].Controls != null)
                            AddBeamCurve(slide, points[i - 1].Tick, points[i].Tick, points[i].Controls, widths[i - 1], widths[i]);
                        AddStep(slide, points[i].Tick, lanes[i], widths[i]);
                    }
                }
                catch (ArgumentOutOfRangeException)
                {
                    Warn(points[0].Source, string.Format("激光 {0} 超出轨道范围，已忽略。", beam.Key));
                    continue;
                }

                roundedPoints += rounded;
                notes.Slides.Add(slide);
            }
        }

        /// <summary>
        /// 激光的曲线：控制点是激光中心的位置。前后宽度相同时写成 SLIDE-Curve 的控制点（多个控制点同样在中点插入不可见节点拆开）；
        /// 宽度不同或控制点不在这一段内时忽略，按直线导入。
        /// </summary>
        private void AddBeamCurve(Slide slide, int t0, int t1, List<LinePoint> controls, int width, int nextWidth)
        {
            var mids = GetControlMidpoints(t0, controls, t1);
            if (width != nextWidth || mids == null)
            {
                ignoredBeamCurves++;
                return;
            }
            int unused = 0;
            for (int j = 0; j < controls.Count; j++)
            {
                slide.AddStep(controls[j].Tick - slide.StartTick, RoundLane(controls[j].Position - width / 2f, ref unused), width, true, SlideCurveType.Curve);
                if (j < mids.Count)
                    slide.AddStep(mids[j].Tick - slide.StartTick, RoundLane(mids[j].Position - width / 2f, ref unused), width, false);
            }
            if (mids.Count > 0) splitCurveSegments++;
        }

        #endregion

        #region BELL / FLICK / NOTES

        private void ImportBells(Dictionary<string, List<Row>> sections, NoteCollection notes)
        {
            foreach (var row in GetRows(sections, "BELL"))
            {
                // OngekiFumenEditor 把带自定义子弹参数的 BELL 写成 [CUSTOM_BEL] T X 参数…，时间与位置的字段与 BEL 相同（参数不导入）
                if (row.Tag != "BEL" && row.Tag != "[CUSTOM_BEL]" && row.Tag != "CUSTOM_BEL")
                {
                    Ignore(row);
                    continue;
                }

                int tick;
                float position;
                if (!TryGetTick(row, 1, out tick) || !TryGetX(row, 3, -1, out position))
                {
                    WarnMalformed(row);
                    continue;
                }

                // BELL 的位置是它所在 lane 的左边界
                var bell = new ExTap { Tick = tick, ExTapType = ExTapType.Up };
                bell.SetPosition(RoundLane(position, ref roundedPoints), 1);
                notes.ExTaps.Add(bell);
            }
        }

        private void ImportFlicks(Dictionary<string, List<Row>> sections, NoteCollection notes)
        {
            foreach (var row in GetRows(sections, "FLICK"))
            {
                if (row.Tag != "FLK" && row.Tag != "CFK")
                {
                    Ignore(row);
                    continue;
                }

                int tick;
                float position;
                if (!TryGetTick(row, 1, out tick) || !TryGetX(row, 3, -1, out position))
                {
                    WarnMalformed(row);
                    continue;
                }

                // FLICK 的位置是宽 1 的音符的中心
                var flick = new Flick { Tick = tick, Direction = Field(row, 4) == "R" ? FlickDirection.Right : FlickDirection.Left };
                flick.SetPosition(RoundLane(position - 0.5f, ref roundedPoints), 1);
                notes.Flicks.Add(flick);
            }
        }

        /// <summary>
        /// TAP/CTP/XTP → CHIP，HLD/CHD/XHD → LONG，绑定在 laneId 对应的线上；
        /// 该轨道不存在或不覆盖音符的时间时，就近绑定到 <see cref="MaxSnapDistance"/> 以内的线。
        /// </summary>
        private void ImportNotes(Dictionary<string, List<Row>> sections, NoteCollection notes)
        {
            var hosts = notes.Slides.Cast<ILineHost>().Concat(notes.Lines).ToList();

            foreach (var row in GetRows(sections, "NOTES"))
            {
                // ISF 由 ImportSoflanAreas 处理
                if (row.Tag == "ISF") continue;
                bool isTap = row.Tag == "TAP" || row.Tag == "CTP" || row.Tag == "XTP";
                bool isHold = row.Tag == "HLD" || row.Tag == "CHD" || row.Tag == "XHD";
                if (!isTap && !isHold)
                {
                    Ignore(row);
                    continue;
                }

                // TAP id T X / HLD id T X T X；X 带 grid 时各多一个字段
                int laneId, startTick, endTick = 0;
                float position;
                bool hasXGrid = isTap ? row.Fields.Length >= 6 : row.Fields.Length >= 10;
                if (!TryGetInt(row, 1, out laneId) || !TryGetTick(row, 2, out startTick) || !TryGetX(row, 4, hasXGrid ? 5 : -1, out position)
                    || (isHold && (!TryGetTick(row, hasXGrid ? 6 : 5, out endTick) || endTick <= startTick)))
                {
                    WarnMalformed(row);
                    continue;
                }

                LineRef line;
                if (!TryResolveLine(hosts, laneId, startTick, isHold ? endTick : startTick, position, out line))
                {
                    Warn(row.Source, string.Format("{0} 不在任何轨道上，已忽略：{1}", isTap ? "CHIP" : "LONG", row.Source.Text));
                    continue;
                }

                bool isEx = row.Tag != "TAP" && row.Tag != "HLD";
                if (isTap)
                    notes.LineChips.Add(new LineChip(line.Host, line.Color, line.Ordinal, startTick) { IsEx = isEx });
                else
                    notes.LineLongs.Add(new LineLong(line.Host, line.Color, line.Ordinal, startTick, endTick) { IsEx = isEx });
            }
        }

        /// <summary>
        /// ISF（区域变速）→ SLA：ISF T 中心X 时长(grid) 宽度(XGrid) 变速组。
        /// 标准位置是 COMPOSITION 段；旧版本导出过写在 NOTES 段的，两边都读。
        /// </summary>
        private void ImportSoflanAreas(Dictionary<string, List<Row>> sections, NoteCollection notes)
        {
            foreach (var row in GetRows(sections, "NOTES").Concat(GetRows(sections, "COMPOSITION")).Where(p => p.Tag == "ISF"))
            {
                int startTick, length, channel;
                double centerX, areaWidth;
                if (!TryGetTick(row, 1, out startTick) || !TryGetDouble(row, 3, out centerX) || !TryGetInt(row, 4, out length)
                    || !TryGetDouble(row, 5, out areaWidth) || !TryGetInt(row, 6, out channel) || length <= 0 || areaWidth <= 0)
                {
                    WarnMalformed(row);
                    continue;
                }
                if (channel < 0 || channel > 14)
                {
                    Warn(row.Source, "ISF 的变速组不在 0〜14 之间，已忽略：" + row.Source.Text);
                    continue;
                }

                int rounded = 0;
                int width = Math.Max(1, Math.Min(Constants.LaneExtCount, RoundLane((float)(areaWidth / 2), ref rounded)));
                int lane = RoundLane(ToLane(centerX - areaWidth / 2, 0), ref rounded);
                int clamped = Math.Max(Constants.LaneMin, Math.Min(Constants.LaneMaxExclusive - width, lane));
                if (clamped != lane)
                    Warn(row.Source, "ISF 超出编辑器的轨道范围，已移到范围内：" + row.Source.Text);
                roundedPoints += rounded;

                int endTick = ToTick(0, ToGrid(startTick) + length);
                var sla = new SlaNote { StartTick = startTick, Duration = Math.Max(1, endTick - startTick), Channel = channel };
                sla.SetPosition(clamped, width);
                notes.Slas.Add(sla);
            }
        }

        private bool TryResolveLine(List<ILineHost> hosts, int laneId, int startTick, int endTick, float position, out LineRef line)
        {
            if (laneHosts.TryGetValue(laneId, out line) && Covers(line, startTick, endTick))
                return true;
            return LineHostHelper.TryFindNearestLine(hosts, startTick, position, MaxSnapDistance, out line) && Covers(line, startTick, endTick);
        }

        private static bool Covers(LineRef line, int startTick, int endTick)
        {
            float unused;
            return line.Host.TryGetLinePosition(line.Color, line.Ordinal, startTick, out unused)
                && line.Host.TryGetLinePosition(line.Color, line.Ordinal, endTick, out unused);
        }

        #endregion

        #region 坐标 / 解析

        private int ToGrid(int tick)
        {
            return (int)Math.Round(tick * (double)tResolution / TicksPerBar);
        }

        private int ToTick(int tUnit, int tGrid)
        {
            return (int)Math.Round((tUnit * (double)tResolution + tGrid) * TicksPerBar / tResolution);
        }

        /// <summary>XGrid → lane 坐标（OGKR 的 −24〜24 对应 lane 0〜24）。</summary>
        private float ToLane(double xUnit, int xGrid)
        {
            return (float)((xUnit + xGrid / (double)xResolution + Constants.LanesCount) / 2.0);
        }

        private static int RoundLane(float position, ref int rounded)
        {
            int result = (int)Math.Round(position, MidpointRounding.AwayFromZero);
            if (Math.Abs(position - result) > 1e-3f) rounded++;
            return result;
        }

        /// <summary>轨道与 LBK 可以从小节 −1 开始（allowNegative），由调用方截到 tick 0；其余音符的负 tick 视为格式错误。</summary>
        private bool TryGetTick(Row row, int unitIndex, out int tick, bool allowNegative = false)
        {
            int unit, grid;
            tick = 0;
            if (!TryGetInt(row, unitIndex, out unit) || !TryGetInt(row, unitIndex + 1, out grid)) return false;
            tick = ToTick(unit, grid);
            return allowNegative || tick >= 0;
        }

        /// <summary>gridIndex 为 −1 表示只有整数 unit。</summary>
        private bool TryGetX(Row row, int unitIndex, int gridIndex, out float position)
        {
            double unit;
            int grid = 0;
            position = 0;
            if (!TryGetDouble(row, unitIndex, out unit) || (gridIndex >= 0 && !TryGetInt(row, gridIndex, out grid))) return false;
            position = ToLane(unit, grid);
            return true;
        }

        private static string Field(Row row, int index)
        {
            return index < row.Fields.Length ? row.Fields[index].ToUpperInvariant() : "";
        }

        private static bool TryGetInt(Row row, int index, out int value)
        {
            value = 0;
            return index < row.Fields.Length && TryParseInt(row.Fields[index], out value);
        }

        private static bool TryGetDouble(Row row, int index, out double value)
        {
            value = 0;
            return index < row.Fields.Length && TryParseDouble(row.Fields[index], out value);
        }

        private static bool TryGetDecimal(Row row, int index, out decimal value)
        {
            value = 0;
            return index < row.Fields.Length && decimal.TryParse(row.Fields[index], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryParseInt(string text, out int value)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryParseDouble(string text, out double value)
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool IsPowerOfTwo(int value)
        {
            return value > 0 && (value & (value - 1)) == 0;
        }

        private static int GetDenominatorExponent(int denominator)
        {
            if (denominator <= 0)
                return 2;

            int exp = 0;
            int value = denominator;
            while (value > 1)
            {
                value >>= 1;
                exp++;
            }
            return exp;
        }

        #endregion

        #region 警告

        private void Warn(SourceLine line, string message)
        {
            if (reportWarning == null)
                return;

            if (line != null)
                reportWarning("Line " + line.LineNumber + ": " + message);
            else
                reportWarning(message);
        }

        private void WarnMalformed(Row row)
        {
            Warn(row.Source, "格式不正确，已忽略：" + row.Source.Text);
        }

        private void Ignore(Row row)
        {
            int count;
            ignoredRows.TryGetValue(row.Tag, out count);
            ignoredRows[row.Tag] = count + 1;
        }

        #endregion

        #region 内部类型

        private class SourceLine
        {
            public int LineNumber { get; private set; }
            public string Text { get; private set; }

            public SourceLine(int lineNumber, string text)
            {
                LineNumber = lineNumber;
                Text = text;
            }
        }

        private class Row
        {
            public SourceLine Source;
            public string Tag;
            public string[] Fields;
        }

        /// <summary>一条 OGKR 轨道（按 tick 升序、tick 不重复的折线，可带曲线控制点）。</summary>
        private class LaneRecord
        {
            public int RecordId;
            public FlatLaneType Type;
            public int ColorId;
            /// <summary>彩色线（CLS）起点行的 brightness 列。</summary>
            public int Brightness = Line.DefaultBrightness;
            public SourceLine Source;
            public List<LinePoint> Points = new List<LinePoint>();
            /// <summary>段终点的 tick → 该段的曲线控制点（拆分后每段至多一个，无法拆分的保持原样）。</summary>
            public Dictionary<int, List<LinePoint>> Controls = new Dictionary<int, List<LinePoint>>();
            /// <summary>拆分多控制点的段时插入的中点（导入为不可见节点）。</summary>
            public HashSet<int> HiddenTicks = new HashSet<int>();

            public int StartTick { get { return Points[0].Tick; } }
            public int EndTick { get { return Points[Points.Count - 1].Tick; } }
            public float StartPosition { get { return Points[0].Position; } }
            public bool HasCurves { get { return Controls.Count > 0; } }

            /// <summary>以 endTick 为终点的段的控制点；直线段为 null。</summary>
            public List<LinePoint> GetControls(int endTick)
            {
                List<LinePoint> controls;
                return Controls.TryGetValue(endTick, out controls) ? controls : null;
            }

            /// <summary>tick 处有这条轨道自己的（不是拆分时插入的）节点。</summary>
            public bool IsVisibleNode(int tick)
            {
                return !HiddenTicks.Contains(tick) && Points.Any(p => p.Tick == tick);
            }

            /// <summary>
            /// [t0, t1] 所在的那一段的控制点。[t0, t1] 正好是这条轨道的一段时返回它的控制点（直线段为 null）；
            /// 只是曲线段的一部分（被另一条线的节点切开）时 split 为 true，返回 null。
            /// </summary>
            public List<LinePoint> GetSegmentControls(int t0, int t1, out bool split)
            {
                split = false;
                for (int i = 1; i < Points.Count; i++)
                {
                    if (t1 > Points[i].Tick) continue;
                    var controls = GetControls(Points[i].Tick);
                    if (controls == null) return null;
                    split = Points[i - 1].Tick != t0 || Points[i].Tick != t1;
                    return split ? null : controls;
                }
                return null;
            }

            /// <summary>tick 处的位置（tick 须在首尾之间）：直线段线性插值，曲线段按贝塞尔求值。</summary>
            public float GetPosition(int tick)
            {
                for (int i = 1; i < Points.Count; i++)
                {
                    if (tick > Points[i].Tick) continue;
                    var a = Points[i - 1];
                    var b = Points[i];
                    var controls = GetControls(b.Tick);
                    if (controls != null) return EvaluateCurve(a, controls, b, tick);
                    return a.Position + (b.Position - a.Position) * (tick - a.Tick) / (b.Tick - a.Tick);
                }
                return Points[Points.Count - 1].Position;
            }
        }

        private class BulletPalette
        {
            public BulletShooter Shooter;
            public int PlaceOffset;
            public BulletTarget Target;
            public decimal Speed;
            public BulletSize Size;
            public BulletShape Shape;
            public int RandomOffset;

            /// <summary>除速度以外的全部参数：相同的子弹可以放进同一个 Damage。</summary>
            public string DamageKey
            {
                get { return string.Join("|", Shooter, PlaceOffset, Target, Size, Shape, RandomOffset); }
            }
        }

        private class PendingBullet
        {
            public int Tick;
            public int Lane;
            public BulletPalette Palette;
            public BulletVariant Variant;
        }

        private class BeamPoint
        {
            public int Tick;
            public float Center;
            public int WidthId;
            public int ShootOffset;
            public SourceLine Source;
            /// <summary>这个点与前一个点之间那一段的曲线控制点（激光中心的位置）；直线段为 null。</summary>
            public List<LinePoint> Controls;
        }

        #endregion
    }
}
