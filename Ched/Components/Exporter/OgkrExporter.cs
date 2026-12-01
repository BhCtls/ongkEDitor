using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

using Ched.Components.Ongeki;
using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;
using Ched.Core.Ongeki;

namespace Ched.Components.Exporter
{
    /// <summary>
    /// OGKR (Ongeki) 导出。格式参照 OngekiFumenEditor 的 DefaultOngekiFumenFormatter。
    ///
    /// 坐标：TGrid = (tick / 4拍, 1920 分之几)；XGrid = 2 × lane 位置 − 24（游戏区 0〜24 对应 −24〜24）。
    /// 轨道来自 <see cref="LaneFlattener"/> 压平后的折线；CHIP / LONG 引用其所在宿主线被合并进的轨道。
    /// 目前写出：头部、子弹模板(BPL)、轨道（红绿蓝/墙/彩色）、exside(LBK)、BPM / MET / SFL / EST(BOSS WAVE)、
    /// 子弹(BLT)、激光(BMS/OBS)、BELL、FLICK、CHIP(TAP/XTP)、LONG(HLD/XHD)、SLA(ISF，写在 COMPOSITION 段)。
    /// 尚未写出：普通 Tap / Hold（没有轨道）。
    /// <see cref="KeepCurves"/> 为 true 时（OngekiFumenEditor 用）曲线不烘焙，写成 #[CURVE] 段的 LCO_CTRL 控制点。
    /// </summary>
    public class OgkrExporter
    {
        private const int TResolution = 1920;
        private const int XResolution = 4096;
        private const double ProgJudgeBpm = 240;

        private readonly List<string> warnings = new List<string>();
        private readonly List<string> curveRows = new List<string>();
        private int ticksPerBar;
        private int roundedPoints;

        public string FormatName { get { return "OGKR"; } }

        /// <summary>
        /// 保留曲线控制点（OngekiFumenEditor 的 OGKR 方言：轨道只写非曲线节点，控制点写在 #[CURVE] 段的 LCO_CTRL 里）。
        /// 游戏不认识控制点，给游戏用的 OGKR 必须为 false（全部烘焙成折线）。
        /// </summary>
        public bool KeepCurves { get; set; }

        /// <summary>最近一次导出产生的警告。</summary>
        public IReadOnlyList<string> Warnings { get { return warnings; } }

        public void Export(string path, ScoreBook book)
        {
            File.WriteAllText(path, ExportToString(book), new UTF8Encoding(false));
        }

        public void Export(Stream stream, ScoreBook book)
        {
            var bytes = new UTF8Encoding(false).GetBytes(ExportToString(book));
            stream.Write(bytes, 0, bytes.Length);
        }

        public string ExportToString(ScoreBook book)
        {
            if (book == null) throw new ArgumentNullException(nameof(book));
            if (book.Score.TicksPerBeat <= 0) throw new ArgumentOutOfRangeException("TicksPerBeat");

            warnings.Clear();
            curveRows.Clear();
            roundedPoints = 0;

            // 烘焙会改动谱面，只在副本上做
            var copy = book.Clone();
            var preprocessor = new OngekiChartPreprocessor();
            preprocessor.BakeAllSlides(copy, KeepCurves);
            preprocessor.RemoveDuplicatedShortNotes(copy);

            var score = copy.Score;
            ticksPerBar = score.TicksPerBeat * 4;
            var notes = score.Notes;
            var flat = LaneFlattener.Flatten(notes, KeepCurves);
            warnings.AddRange(flat.Warnings);

            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                var sb = new StringBuilder();
                WriteHeader(sb, copy, OngekiStatistics.Calculate(notes, score.TicksPerBeat));
                var palettes = WriteBulletPalettes(sb, notes);
                WriteComposition(sb, score);
                WriteLanes(sb, flat);
                WriteExSides(sb, notes, flat);
                WriteBullets(sb, notes, palettes);
                WriteBeams(sb, notes);
                WriteBells(sb, notes);
                WriteFlicks(sb, notes);
                WriteNotes(sb, notes, flat);
                if (KeepCurves)
                    WriteCurves(sb);

                if (notes.Taps.Count > 0 || notes.Holds.Any(p => p.Variant == HoldVariant.Normal))
                    warnings.Add("普通 TAP / HOLD 没有轨道，无法导出；请改用 CHIP / LONG。");
                if (roundedPoints > 0)
                    warnings.Add(string.Format("{0} 个坐标不是整数 XGrid，已四舍五入。", roundedPoints));

                return sb.ToString();
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        #region 坐标

        private int ToGrid(int tick)
        {
            return (int)Math.Round(tick * (double)TResolution / ticksPerBar);
        }

        /// <summary>TGrid 的两个字段：小节序号（从 0 起）与小节内的格。</summary>
        private string T(int tick)
        {
            int grid = ToGrid(tick);
            int unit = (int)Math.Floor(grid / (double)TResolution);
            return unit + "\t" + (grid - unit * TResolution);
        }

        private static double ToX(float lanePosition)
        {
            return 2.0 * lanePosition - Constants.LanesCount;
        }

        /// <summary>只写整数 unit 的行（轨道 / BEL / FLK）。</summary>
        private int XUnit(float lanePosition)
        {
            double x = ToX(lanePosition);
            int rounded = (int)Math.Round(x);
            if (Math.Abs(x - rounded) > 1e-3) roundedPoints++;
            return rounded;
        }

        /// <summary>unit 与 grid 两个字段（NOTES）。</summary>
        private static string X(float lanePosition)
        {
            double x = ToX(lanePosition);
            int unit = (int)Math.Floor(x + 1e-6);
            int grid = (int)Math.Round((x - unit) * XResolution);
            if (grid >= XResolution) { unit++; grid = 0; }
            if (grid < 0) grid = 0;
            return unit + "\t" + grid;
        }

        #endregion

        #region 各段

        private void WriteHeader(StringBuilder sb, ScoreBook book, OngekiStatistics stats)
        {
            var score = book.Score;
            var bpms = score.Events.BpmChangeEvents.OrderBy(p => p.Tick).ToList();
            double first = bpms.Count > 0 ? bpms[0].Bpm : 120;
            double max = bpms.Count > 0 ? bpms.Max(p => p.Bpm) : first;
            double min = bpms.Count > 0 ? bpms.Min(p => p.Bpm) : first;
            double common = first;
            if (bpms.Count > 1)
            {
                // 持续时间最长的 BPM
                int end = Math.Max(score.Notes.GetLastTick(), bpms[bpms.Count - 1].Tick + ticksPerBar);
                common = Enumerable.Range(0, bpms.Count)
                    .GroupBy(i => bpms[i].Bpm)
                    .OrderByDescending(g => g.Sum(i => (i + 1 < bpms.Count ? bpms[i + 1].Tick : end) - bpms[i].Tick))
                    .First().Key;
            }

            var met = score.Events.TimeSignatureChangeEvents.OrderBy(p => p.Tick).FirstOrDefault();
            int bunshi = met == null ? 4 : met.Numerator;
            int bunbo = met == null ? 4 : (met.RawDenominator > 0 ? met.RawDenominator : met.Denominator);

            sb.Append("[HEADER]\n");
            sb.Append("VERSION\t1\t7\t0\n");
            sb.Append("CREATOR\t").Append(string.IsNullOrEmpty(book.NotesDesignerName) ? "Unknown" : book.NotesDesignerName).Append('\n');
            sb.AppendFormat("BPM_DEF\t{0:0.000}\t{1:0.000}\t{2:0.000}\t{3:0.000}\n", first, common, max, min);
            sb.AppendFormat("MET_DEF\t{0}\t{1}\n", bunshi, bunbo);
            sb.AppendFormat("TRESOLUTION\t{0}\n", TResolution);
            sb.AppendFormat("XRESOLUTION\t{0}\n", XResolution);
            sb.AppendFormat("CLK_DEF\t{0}\n", TResolution);
            sb.AppendFormat("PROGJUDGE_BPM\t{0:0.000}\n", ProgJudgeBpm);
            sb.Append("TUTORIAL\t0\n");
            sb.Append("BULLET_DAMAGE\t1.000\n");
            sb.Append("HARDBULLET_DAMAGE\t2.000\n");
            sb.Append("DANGERBULLET_DAMAGE\t3.000\n");
            sb.Append("BEAM_DAMAGE\t2.000\n");
            sb.AppendFormat("T_TOTAL\t{0}\n", stats.Total);
            sb.AppendFormat("T_TAP\t{0}\n", stats.Tap);
            sb.AppendFormat("T_HOLD\t{0}\n", stats.Hold);
            sb.AppendFormat("T_SIDE\t{0}\n", stats.Side);
            sb.AppendFormat("T_SHOLD\t{0}\n", stats.SideHold);
            sb.AppendFormat("T_FLICK\t{0}\n", stats.Flick);
            sb.AppendFormat("T_BELL\t{0}\n\n", stats.Bell);
        }

        private void WriteComposition(StringBuilder sb, Score score)
        {
            sb.Append("[COMPOSITION]\n");
            foreach (var bpm in score.Events.BpmChangeEvents.OrderBy(p => p.Tick).Where(p => p.Tick > 0))
                sb.AppendFormat("BPM\t{0}\t{1:0.000000}\n", T(bpm.Tick), bpm.Bpm);

            foreach (var met in score.Events.TimeSignatureChangeEvents.OrderBy(p => p.Tick).Skip(1))
            {
                int bunbo = met.RawDenominator > 0 ? met.RawDenominator : met.Denominator;
                sb.AppendFormat("MET\t{0}\t{1}\t{2}\n", T(met.Tick), met.Numerator, bunbo);
            }

            // SFL：每个 Group 内，每个事件持续到同组下一个事件（最后一个持续到谱面末尾，至少一小节）
            int lastTick = Math.Max(score.Notes.GetLastTick(), 0);
            var writtenGroups = new HashSet<int>();
            foreach (var group in score.Events.HighSpeedChangeEvents.GroupBy(p => p.Group))
            {
                var events = group.OrderBy(p => p.Tick).ToList();
                for (int i = 0; i < events.Count; i++)
                {
                    if (events[i].SpeedRatio == 1m) continue;
                    int endTick = i + 1 < events.Count ? events[i + 1].Tick : Math.Max(lastTick, events[i].Tick + ticksPerBar);
                    int length = Math.Max(1, ToGrid(endTick) - ToGrid(events[i].Tick));
                    sb.AppendFormat("SFL\t{0}\t{1}\t{2:0.000000}\t{3}\n", T(events[i].Tick), length, events[i].SpeedRatio, events[i].Group);
                    writtenGroups.Add(events[i].Group);
                }
            }

            // 游戏只把写了 SFL 的变速组（外加固定的 0 组）放进字典，ISF 引用了没有 SFL 的组时会 KeyNotFoundException。
            // ISF 引用的组一行 SFL 都没写出（只有 ISF，或组内只有 1.00x）时，补一行从 0 到谱面末尾的 1.00x。
            int fullLength = Math.Max(1, ToGrid(Math.Max(lastTick, ticksPerBar)));
            foreach (int channel in score.Notes.Slas.Select(p => p.Channel).Where(p => p != 0 && !writtenGroups.Contains(p)).Distinct().OrderBy(p => p))
                sb.AppendFormat("SFL\t{0}\t{1}\t{2:0.000000}\t{3}\n", T(0), fullLength, 1m, channel);

            // ISF（SLA 区域变速）：ISF T 中心X 时长(grid) 宽度(XGrid) 变速组。区域内物件强制使用该变速组（与 SFL 的组号对应）
            foreach (var sla in score.Notes.Slas.OrderBy(p => p.StartTick))
            {
                int length = Math.Max(1, ToGrid(sla.EndTick) - ToGrid(sla.StartTick));
                sb.AppendFormat("ISF\t{0}\t{1}\t{2}\t{3}\t{4}\n", T(sla.StartTick), XUnit(sla.LaneIndex + sla.Width / 2f), length, 2 * sla.Width, sla.Channel);
            }

            // EST（BOSS WAVE）：有事件时 0 时刻固定写 WAVE1，时间上最后一个为 BOSS，其余为 WAVE2。
            // 没有事件时不写，游戏会默认在谱面中间进入 BOSS 战。
            var waves = score.Events.BossWaveEvents.Where(p => p.Tick > 0).OrderBy(p => p.Tick).ToList();
            if (waves.Count > 0)
            {
                sb.AppendFormat("EST\t{0}\tWAVE1\n", T(0));
                for (int i = 0; i < waves.Count; i++)
                    sb.AppendFormat("EST\t{0}\t{1}\n", T(waves[i].Tick), i == waves.Count - 1 ? "BOSS" : "WAVE2");
            }
            sb.Append('\n');
        }

        private static string[] LaneTags(FlatLaneType type)
        {
            switch (type)
            {
                case FlatLaneType.Left: return new[] { "LLS", "LLN", "LLE" };
                case FlatLaneType.Center: return new[] { "LCS", "LCN", "LCE" };
                case FlatLaneType.Right: return new[] { "LRS", "LRN", "LRE" };
                case FlatLaneType.WallLeft: return new[] { "WLS", "WLN", "WLE" };
                case FlatLaneType.WallRight: return new[] { "WRS", "WRN", "WRE" };
                default: return new[] { "CLS", "CLN", "CLE" };
            }
        }

        private void WriteLanes(StringBuilder sb, LaneFlattenResult flat)
        {
            sb.Append("[LANE]\n");
            foreach (var lane in flat.Lanes)
            {
                var tags = LaneTags(lane.Type);
                for (int i = 0; i < lane.Points.Count; i++)
                {
                    string tag = i == 0 ? tags[0] : i == lane.Points.Count - 1 ? tags[2] : tags[1];
                    var point = lane.Points[i];
                    int colorId = lane.Type == FlatLaneType.Colorful ? lane.ColorId : 0;
                    int brightness = lane.Type == FlatLaneType.Colorful ? lane.Brightness : 0;
                    sb.AppendFormat("{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t0\n", tag, lane.RecordId, T(point.Tick), XUnit(point.Position), colorId, brightness);

                    LinePoint control;
                    if (i > 0 && lane.Controls.TryGetValue(point.Tick, out control))
                        AddCurveRow(lane.RecordId, i - 1, control, tags[0]);
                }
                sb.Append('\n');
            }
        }

        /// <summary>
        /// exside：场地 Slide / Pattern 的某一侧墙在一段时间内写成 LBK（LaneBlock），
        /// GroupId 用该墙被压平进的轨道 RecordId。
        /// </summary>
        private void WriteExSides(StringBuilder sb, NoteCollection notes, LaneFlattenResult flat)
        {
            sb.Append("[LANE_BLOCK]\n");
            var lines = new List<KeyValuePair<int, string>>();

            void addHost(IExSideHost host)
            {
                foreach (var side in new[] { LineKind.LeftSide, LineKind.RightSide })
                {
                    FlatLane lane;
                    if (!flat.TryGetLane(host, side, 0, out lane)) continue;
                    var wallTicks = host.GetLineBreakTicks().ToList();
                    if (wallTicks.Count == 0) continue;
                    int wallStart = wallTicks.Min(), wallEnd = wallTicks.Max();
                    foreach (var range in host.GetExSideRanges(side))
                    {
                        // 超出墙的部分截到墙的首尾；与墙完全不相交的才忽略
                        int startTick = Math.Max(range.StartTick, wallStart);
                        int endTick = Math.Min(range.EndTick, wallEnd);
                        float startPos, endPos;
                        if (startTick >= endTick
                            || !host.TryGetLinePosition(side, 0, startTick, out startPos) || !host.TryGetLinePosition(side, 0, endTick, out endPos))
                        {
                            warnings.Add(string.Format("EXSIDE 不在所在墙的时间范围内，已忽略（tick {0}-{1}）", range.StartTick, range.EndTick));
                            continue;
                        }
                        if (startTick != range.StartTick || endTick != range.EndTick)
                            warnings.Add(string.Format("EXSIDE 超出所在墙的时间范围，已截为墙的长度（tick {0}-{1} → {2}-{3}）", range.StartTick, range.EndTick, startTick, endTick));
                        lines.Add(new KeyValuePair<int, string>(startTick,
                            string.Format("LBK\t{0}\t{1}\t{2}\t{3}\t{4}", lane.RecordId, T(startTick), X(startPos), T(endTick), X(endPos))));
                    }
                }
            }

            foreach (var slide in notes.Slides.Where(p => p.IsField && !p.IsBindingDisabled))
                addHost(slide);
            foreach (var hold in notes.Holds.Where(p => p.Variant != HoldVariant.Normal))
                addHost(hold);

            foreach (var line in lines.OrderBy(p => p.Key))
                sb.Append(line.Value).Append('\n');
            sb.Append('\n');
        }

        private static string ShooterCode(BulletShooter shooter)
        {
            switch (shooter)
            {
                case BulletShooter.Center: return "CEN";
                case BulletShooter.Snow: return "ENE";
                default: return "UPS";
            }
        }

        private static string BulletTypeCode(BulletShape shape)
        {
            switch (shape)
            {
                case BulletShape.Trapezoid: return "SQR";
                case BulletShape.Needle: return "NDL";
                default: return "CIR";
            }
        }

        private static string BulletDamageCode(BulletColor color)
        {
            switch (color)
            {
                case BulletColor.Purple: return "STR";
                case BulletColor.Orange: return "DNG";
                default: return "NML";
            }
        }

        /// <summary>BPL 的 strID：A0〜Z9，之后 AA0〜。</summary>
        private static string PaletteId(int index)
        {
            string prefix = "";
            for (int letters = index / 10; letters >= 0; letters = letters / 26 - 1)
                prefix = (char)('A' + letters % 26) + prefix;
            return prefix + (index % 10);
        }

        /// <summary>
        /// 子弹模板。BPL 的参数来自 Damage(发射位置/偏移/规则/Size/随机偏移) 与子弹自身(形状/速度)，
        /// 参数完全相同的子弹共用一个 BPL。返回每颗子弹引用的 strID；没有绑定 Damage 的子弹不在其中。
        /// </summary>
        private Dictionary<Bullet, string> WriteBulletPalettes(StringBuilder sb, NoteCollection notes)
        {
            var damages = new HashSet<Damage>(notes.Damages);
            var ids = new Dictionary<string, string>();
            var res = new Dictionary<Bullet, string>();
            int orphans = 0;

            sb.Append("[B_PALETTE]\n");
            foreach (var bullet in notes.Bullets.OrderBy(p => p.Tick).ThenBy(p => p.LaneIndex))
            {
                var damage = bullet.Damage;
                if (damage == null || !damages.Contains(damage))
                {
                    orphans++;
                    continue;
                }
                // 速度同官方谱面写六位小数（0.830000）
                string body = string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2}\t{3:0.000000}\t{4}\t{5}\t{6}",
                    ShooterCode(damage.Shooter), damage.PlaceOffset, damage.Target == BulletTarget.Player ? "PLR" : "FIX",
                    bullet.Speed, damage.Size == BulletSize.Large ? "L" : "N",
                    BulletTypeCode(BulletVariants.GetShape(bullet.Variant)), damage.RandomOffset);
                string id;
                if (!ids.TryGetValue(body, out id))
                {
                    id = PaletteId(ids.Count);
                    ids.Add(body, id);
                    sb.AppendFormat("BPL\t{0}\t{1}\n", id, body);
                }
                res.Add(bullet, id);
            }
            sb.Append('\n');

            if (orphans > 0)
                warnings.Add(string.Format("{0} 个 BULLET 没有所绑定的 DAMAGE，已忽略。", orphans));
            return res;
        }

        private void WriteBullets(StringBuilder sb, NoteCollection notes, Dictionary<Bullet, string> palettes)
        {
            sb.Append("[BULLET]\n");
            // 子弹与 BELL 一样，位置是它所在 lane 的左边界
            foreach (var bullet in notes.Bullets.Where(palettes.ContainsKey).OrderBy(p => p.Tick).ThenBy(p => p.LaneIndex))
                sb.AppendFormat("BLT\t{0}\t{1}\t{2}\t{3}\n", palettes[bullet], T(bullet.Tick), XUnit(bullet.LaneIndex),
                    BulletDamageCode(BulletVariants.GetColor(bullet.Variant)));
            sb.Append('\n');
        }

        /// <summary>
        /// 激光：每条 Beam Slide 写成 BMS/BMN/BME；发射偏移不为 0 的写成倾斜激光 OBS/OBN/OBE。recordId 为激光自己的序号。
        /// 位置为各点的水平中心；widthID 取自各点宽度，不在档位表（<see cref="BeamWidths"/>）中的取最接近的档位。
        /// 倾斜激光只有起点的发射偏移生效，中间点与终点照写同一值。
        /// </summary>
        private void WriteBeams(StringBuilder sb, NoteCollection notes)
        {
            sb.Append("[BEAM]\n");
            int recordId = 0;
            int invalidWidths = 0;
            int bakedSegments = 0;
            foreach (var slide in notes.Slides.Where(p => p.IsBeam && p.StepNotes.Count > 0).OrderBy(p => p.StartTick).ThenBy(p => p.StartLaneIndex))
            {
                bool oblique = slide.BeamShootOffset != 0;
                var tags = oblique ? new[] { "OBS", "OBN", "OBE" } : new[] { "BMS", "BMN", "BME" };
                // 激光的位置是各点的水平中心（保留曲线时控制点也取中心）
                List<CurveNode> points;
                if (KeepCurves && slide.HasCurveHandles)
                {
                    int baked;
                    points = LaneFlattener.GetCurveNodes(slide, LineKind.Green, out baked);
                    bakedSegments += baked;
                }
                else
                {
                    points = new Slide.TapBase[] { slide.StartNote }.Concat(slide.StepNotes.OrderBy(p => p.TickOffset))
                        .Select(p => new CurveNode { Tick = p.Tick, Position = p.LaneIndex + p.Width / 2f, Width = p.Width })
                        .ToList();
                }
                for (int i = 0; i < points.Count; i++)
                {
                    string tag = i == 0 ? tags[0] : i == points.Count - 1 ? tags[2] : tags[1];
                    int tick = points[i].Tick, width = points[i].Width;
                    if (!BeamWidths.IsValidWidth(width)) invalidWidths++;
                    sb.AppendFormat("{0}\t{1}\t{2}\t{3}\t{4}", tag, recordId, T(tick), XUnit(points[i].Position), BeamWidths.NearestWidthId(width));
                    if (oblique) sb.Append('\t').Append(slide.BeamShootOffset);
                    sb.Append('\n');
                    if (i > 0 && points[i].Control.HasValue)
                        AddCurveRow(recordId, i - 1, points[i].Control.Value, tags[0]);
                }
                sb.Append('\n');
                recordId++;
            }
            if (recordId == 0) sb.Append('\n');

            if (invalidWidths > 0)
                warnings.Add(string.Format("{0} 个激光点的宽度不是 {1} 之一，已按最接近的 widthID 导出。",
                    invalidWidths, string.Join("/", BeamWidths.LaneWidths)));
            if (bakedSegments > 0)
                warnings.Add(string.Format("{0} 段激光曲线无法用一个控制点精确表示，已按烘焙后的折线导出。", bakedSegments));
        }

        /// <summary>
        /// LCO_CTRL 轨道id 子节点序号 T X 起点种类：轨道上第 childIndex 个子节点（起点之后的节点，从 0 起）
        /// 与它前一个节点之间那一段的贝塞尔控制点（OngekiFumenEditor 的 OGKR 方言）。
        /// </summary>
        private void AddCurveRow(int recordId, int childIndex, LinePoint control, string startTag)
        {
            curveRows.Add(string.Format("LCO_CTRL\t{0}\t{1}\t{2}\t{3}\t{4}", recordId, childIndex, T(control.Tick), X(control.Position), startTag));
        }

        /// <summary>OngekiFumenEditor 的曲线段：段名前的 # 让游戏把它当作注释。</summary>
        private void WriteCurves(StringBuilder sb)
        {
            sb.Append("#[CURVE]\n");
            foreach (var row in curveRows)
                sb.Append(row).Append('\n');
            sb.Append('\n');
        }

        private void WriteBells(StringBuilder sb, NoteCollection notes)
        {
            sb.Append("[BELL]\n");
            // BELL 的位置是它所在 lane 的左边界（与编辑器里向左偏半格显示一致）
            foreach (var bell in notes.ExTaps.OrderBy(p => p.Tick).ThenBy(p => p.LaneIndex))
                sb.AppendFormat("BEL\t{0}\t{1}\t--\n", T(bell.Tick), XUnit(bell.LaneIndex));
            sb.Append('\n');
        }

        private void WriteFlicks(StringBuilder sb, NoteCollection notes)
        {
            sb.Append("[FLICK]\n");
            foreach (var flick in notes.Flicks.OrderBy(p => p.Tick).ThenBy(p => p.LaneIndex))
                sb.AppendFormat("FLK\t{0}\t{1}\t{2}\n", T(flick.Tick), XUnit(flick.LaneIndex + flick.Width / 2f),
                    flick.Direction == FlickDirection.Left ? "L" : "R");
            sb.Append('\n');
        }

        private void WriteNotes(StringBuilder sb, NoteCollection notes, LaneFlattenResult flat)
        {
            var lines = new List<KeyValuePair<int, string>>();

            foreach (var chip in notes.LineChips)
            {
                FlatLane lane;
                float position;
                if (!flat.TryGetLane(chip.Host, chip.Color, chip.Ordinal, out lane) || !chip.TryGetPosition(chip.Tick, out position))
                {
                    warnings.Add(string.Format("CHIP 不在所绑定的线上，已忽略（tick {0}）", chip.Tick));
                    continue;
                }
                lines.Add(new KeyValuePair<int, string>(chip.Tick,
                    string.Format("{0}\t{1}\t{2}\t{3}", chip.IsEx ? "XTP" : "TAP", lane.RecordId, T(chip.Tick), X(position))));
            }

            foreach (var lineLong in notes.LineLongs)
            {
                FlatLane lane;
                float startPosition, endPosition;
                if (!flat.TryGetLane(lineLong.Host, lineLong.Color, lineLong.Ordinal, out lane)
                    || !lineLong.TryGetPosition(lineLong.StartTick, out startPosition)
                    || !lineLong.TryGetPosition(lineLong.EndTick, out endPosition))
                {
                    warnings.Add(string.Format("LONG 不在所绑定的线上，已忽略（tick {0}-{1}）", lineLong.StartTick, lineLong.EndTick));
                    continue;
                }
                lines.Add(new KeyValuePair<int, string>(lineLong.StartTick,
                    string.Format("{0}\t{1}\t{2}\t{3}\t{4}\t{5}", lineLong.IsEx ? "XHD" : "HLD", lane.RecordId, T(lineLong.StartTick), X(startPosition), T(lineLong.EndTick), X(endPosition))));
            }

            sb.Append("[NOTES]\n");
            foreach (var line in lines.OrderBy(p => p.Key))
                sb.Append(line.Value).Append('\n');
            sb.Append('\n');
        }

        #endregion
    }
}
