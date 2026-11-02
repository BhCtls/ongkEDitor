using System;
using System.Collections.Generic;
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
    /// <summary>
    /// OGKR (Ongeki) 导入。坐标与各行的字段顺序与 <see cref="Exporter.OgkrExporter"/> 互逆。
    ///
    /// 轨道：同一时间起始（且同一时间结束）的红、绿、蓝线各一条合成一条完整 Slide（绿线取红蓝正中）；
    /// 其余红/绿/蓝线各自成为缺少另两色的 Slide。左右墙同理合成场地 Slide，落单的墙与彩色线导入为 Line。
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

        private Action<string> reportWarning;
        private int tResolution;
        private int xResolution;
        private int roundedPoints;
        private int droppedLaneNodes;
        private readonly Dictionary<int, LineRef> laneHosts = new Dictionary<int, LineRef>();
        private readonly SortedDictionary<string, int> ignoredRows = new SortedDictionary<string, int>(StringComparer.Ordinal);

        public ScoreBook Import(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                return Import(stream);
            }
        }

        public ScoreBook Import(Stream stream, Action<string> reportWarning = null)
        {
            this.reportWarning = reportWarning;
            tResolution = DefaultTResolution;
            xResolution = DefaultXResolution;
            roundedPoints = 0;
            droppedLaneNodes = 0;
            laneHosts.Clear();
            ignoredRows.Clear();

            var sections = SplitSections(ReadLines(stream));

            var scoreBook = new ScoreBook();
            var score = scoreBook.Score;
            score.TicksPerBeat = TicksPerBeat;

            var header = ApplyHeader(scoreBook, sections);
            ImportComposition(sections, score.Events, header);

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

                if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal) && trimmed.Length > 2)
                {
                    string name = trimmed.Substring(1, trimmed.Length - 2).Trim();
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

                int recordId, tick, colorId = 0;
                float position;
                if (!TryGetInt(row, 1, out recordId) || !TryGetTick(row, 2, out tick, true) || !TryGetX(row, 4, -1, out position))
                {
                    WarnMalformed(row);
                    continue;
                }
                if (type == FlatLaneType.Colorful && row.Fields.Length > 5)
                    TryGetInt(row, 5, out colorId);

                LaneRecord record;
                if (!records.TryGetValue(recordId, out record))
                {
                    record = new LaneRecord { RecordId = recordId, Type = type, ColorId = colorId, Source = row.Source };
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
                // 起点与终点保留（仍按四舍五入取整）
                if (record.Type == FlatLaneType.Left || record.Type == FlatLaneType.Center || record.Type == FlatLaneType.Right)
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
                result.Add(record);
            }
            return result;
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

            foreach (var record in records.Where(p => !used.Contains(p)).OrderBy(p => p.StartTick).ThenBy(p => p.RecordId))
            {
                var kind = ToLineKind(record.Type);
                if (kind == LineKind.Red || kind == LineKind.Green || kind == LineKind.Blue)
                {
                    var slide = TryCreateSingleColorSlide(record, kind);
                    if (slide != null)
                    {
                        notes.Slides.Add(slide);
                        Register(record, slide, kind, used);
                        continue;
                    }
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

        /// <summary>只有 kind 一色的 Slide（缺少另两色），宽度固定为 <see cref="SingleColorSlideWidth"/>。</summary>
        private Slide TryCreateSingleColorSlide(LaneRecord record, LineKind kind)
        {
            int offset;
            SlideMissingColor missing;
            switch (kind)
            {
                case LineKind.Red: offset = 0; missing = SlideMissingColor.GreenBlue; break;
                case LineKind.Green: offset = SingleColorSlideWidth / 2; missing = SlideMissingColor.RedBlue; break;
                default: offset = SingleColorSlideWidth; missing = SlideMissingColor.RedGreen; break;
            }

            int rounded = 0;
            var lanes = record.Points.Select(p => RoundLane(p.Position, ref rounded) - offset).ToList();

            var slide = new Slide { StartTick = record.StartTick, MissingColor = missing };
            try
            {
                slide.SetPosition(lanes[0], SingleColorSlideWidth);
                for (int i = 1; i < lanes.Count; i++)
                    AddStep(slide, record.Points[i].Tick, lanes[i], SingleColorSlideWidth);
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }

            roundedPoints += rounded;
            return slide;
        }

        private static void AddStep(Slide slide, int tick, int lane, int width)
        {
            var step = new Slide.StepTap(slide) { TickOffset = tick - slide.StartTick, IsVisible = true };
            step.SetPosition(lane - slide.StartLaneIndex, width - slide.StartWidth);
            slide.StepNotes.Add(step);
        }

        private static Line CreateLine(LaneRecord record, LineKind kind)
        {
            var start = record.Points[0];
            var line = new Line { StartTick = start.Tick, Position = start.Position, Kind = kind };
            if (kind == LineKind.Other)
                line.OtherColor = OngekiColors.GetColor(record.ColorId);
            foreach (var point in record.Points.Skip(1))
                line.Steps.Add(new LineStep { TickOffset = point.Tick - start.Tick, PositionOffset = point.Position - start.Position });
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
                    Warn(row.Source, string.Format("LBK 所在的轨道 {0} 没有并入场地 SLIDE（找不到同时起止的另一侧墙），已忽略。", laneId));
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
                        AddStep(slide, points[i].Tick, lanes[i], widths[i]);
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

        #endregion

        #region BELL / FLICK / NOTES

        private void ImportBells(Dictionary<string, List<Row>> sections, NoteCollection notes)
        {
            foreach (var row in GetRows(sections, "BELL"))
            {
                if (row.Tag != "BEL")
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

        /// <summary>一条 OGKR 轨道（按 tick 升序、tick 不重复的折线）。</summary>
        private class LaneRecord
        {
            public int RecordId;
            public FlatLaneType Type;
            public int ColorId;
            public SourceLine Source;
            public List<LinePoint> Points = new List<LinePoint>();

            public int StartTick { get { return Points[0].Tick; } }
            public int EndTick { get { return Points[Points.Count - 1].Tick; } }
            public float StartPosition { get { return Points[0].Position; } }

            /// <summary>tick 处的位置（线性插值，tick 须在首尾之间）。</summary>
            public float GetPosition(int tick)
            {
                for (int i = 1; i < Points.Count; i++)
                {
                    if (tick > Points[i].Tick) continue;
                    var a = Points[i - 1];
                    var b = Points[i];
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
        }

        #endregion
    }
}
