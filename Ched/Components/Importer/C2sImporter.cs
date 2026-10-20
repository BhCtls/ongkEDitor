using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;

namespace Ched.Components.Importer
{
    /// <summary>
    /// C2S 格式导入器。
    /// 将 .c2s 文件解析为 Ched 的 ScoreBook。
    /// 支持 v1.08.00 ~ v1.13.00 格式。
    /// </summary>
    public class C2sImporter
    {
        /// <summary>
        /// C2S 固定分辨率（384 每拍）。
        /// </summary>
        private const int C2sTicksPerBeat = 384;

        /// <summary>
        /// Ched 内部分辨率（480 每拍）。
        /// </summary>
        private const int ChedTicksPerBeat = 480;

        /// <summary>
        /// 从 C2S 文件路径导入谱面。
        /// </summary>
        public ScoreBook Import(string path)
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            return ImportLines(lines);
        }

        /// <summary>
        /// 从 C2S 文本流导入谱面。
        /// </summary>
        public ScoreBook Import(Stream stream)
        {
            var lines = new List<string>();
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    lines.Add(line);
                }
            }
            return ImportLines(lines.ToArray());
        }

        private ScoreBook ImportLines(string[] lines)
        {
            var scoreBook = new ScoreBook();
            var score = scoreBook.Score;
            score.TicksPerBeat = ChedTicksPerBeat;

            // 分割为三个区域：Header / BPM-MET / Body / Footer
            var regions = SplitRegions(lines);
            var headerLines = regions[0];
            var timeEventLines = regions[1];
            var bodyLines = regions[2];

            // --- 解析 Header ---
            var header = ParseHeader(headerLines);

            // 设置元数据
            if (header.TryGetValue("CREATOR", out string creator))
                scoreBook.NotesDesignerName = creator;

            // 解析 BPM/MET 事件
            double defaultBpm = 120;
            if (header.TryGetValue("BPM_DEF", out string bpmDefStr))
            {
                var parts = bpmDefStr.Split('\t');
                if (parts.Length >= 1 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double b))
                    defaultBpm = b;
            }

            // CLK_DEF：时钟定义，影响 position → tick 转换
            int clkDef = C2sTicksPerBeat; // 默认等于 RESOLUTION
            if (header.TryGetValue("CLK_DEF", out string clkDefStr))
            {
                var parts = clkDefStr.Split('\t');
                if (parts.Length >= 1 && int.TryParse(parts[0], out int c))
                    clkDef = c;
            }

            // 默认拍号
            int metNum = 4, metDen = 4;
            if (header.TryGetValue("MET_DEF", out string metDefStr))
            {
                var parts = metDefStr.Split('\t');
                if (parts.Length >= 2 && int.TryParse(parts[0], out int n) && int.TryParse(parts[1], out int d))
                {
                    metNum = n;
                    metDen = d;
                }
            }

            // CLK_DEF：不影响位置计算，仅用于 header 输出
            // position → Ched tick 使用固定常数 384（= 每小节 position 单元数）
            // 公式: (measure - 1) × TicksPerSection + position × (TicksPerSection / 384)
            int ticksPerSection = ChedTicksPerBeat * 4; // 1920

            // SLP 事件暂存（需先声明，在 time event 循环和 body 区域中都会用到）
            var slpEntries = new List<SlpEntry>();

            // --- 解析 BPM/MET 事件 ---
            // 使用简单元组暂存，不依赖外部数据类
            var bpmList = new List<Tuple<int, int, double>>(); // (measure, position, bpm)
            var metList = new List<Tuple<int, int, int, int>>(); // (measure, position, num, den)

            foreach (var line in timeEventLines)
            {
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("//") || line.StartsWith("#"))
                    continue;

                var parts = line.Split('\t');
                if (parts.Length < 2) continue;

                string type = parts[0];
                if (type == "BPM" && parts.Length >= 4)
                {
                    if (int.TryParse(parts[1], out int m) &&
                        int.TryParse(parts[2], out int p) &&
                        double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm))
                    {
                        bpmList.Add(Tuple.Create(m, p, bpm));
                    }
                }
                else if (type == "MET" && parts.Length >= 5)
                {
                    if (int.TryParse(parts[1], out int m) &&
                        int.TryParse(parts[2], out int p) &&
                        int.TryParse(parts[3], out int den) &&
                        int.TryParse(parts[4], out int num))
                    {
                        metList.Add(Tuple.Create(m, p, num, den));
                    }
                }
                else if (type == "SLP" && parts.Length >= 6)
                {
                    if (int.TryParse(parts[1], out int slpM) &&
                        int.TryParse(parts[2], out int slpP) &&
                        int.TryParse(parts[3], out int slpDur) &&
                        decimal.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal slpVal) &&
                        int.TryParse(parts[5], out int slpCh) && slpCh >= 0 && slpCh <= 14)
                    {
                        slpEntries.Add(new SlpEntry
                        {
                            Measure = slpM,
                            Position = slpP,
                            Duration = slpDur,
                            Value = slpVal,
                            Channel = slpCh
                        });
                    }
                }
            }

            // 确保有默认事件
            if (bpmList.Count == 0)
                bpmList.Add(Tuple.Create(0, 0, defaultBpm));
            if (metList.Count == 0)
                metList.Add(Tuple.Create(0, 0, metNum, metDen));

            // 内联转换函数: (measure, position) → Ched tick
            // measure 是文件中 1-based 的值，position 范围 0~383
            int ToChedTick(int measure, int position) =>
                (int)Math.Round((measure - 1) * (double)ticksPerSection + position * (double)ticksPerSection / 384);

            // 将 BPM/MET 事件转换为 Ched tick
            foreach (var (m, p, num, den) in metList.OrderBy(t => t.Item1).ThenBy(t => t.Item2))
            {
                if (num < 1) continue;
                int chedTick = ToChedTick(m == 0 ? 1 : m, p); // measure 0 → section 1
                if (chedTick >= 0 && !score.Events.TimeSignatureChangeEvents.Any(ev => ev.Tick == chedTick))
                {
                    var metEvent = new TimeSignatureChangeEvent
                    {
                        Tick = chedTick,
                        Numerator = num,
                        DenominatorExponent = GetDenominatorExponent(den)
                    };
                    if (!IsPowerOfTwo(den))
                        metEvent.RawDenominator = den;
                    score.Events.TimeSignatureChangeEvents.Add(metEvent);
                }
            }

            foreach (var (m, p, bpm) in bpmList.OrderBy(t => t.Item1).ThenBy(t => t.Item2))
            {
                int chedTick = ToChedTick(m == 0 ? 1 : m, p);
                if (chedTick >= 0 && !score.Events.BpmChangeEvents.Any(ev => ev.Tick == chedTick))
                {
                    score.Events.BpmChangeEvents.Add(new BpmChangeEvent
                    {
                        Tick = chedTick,
                        Bpm = (float)bpm
                    });
                }
            }

            // 处理 SLP 事件
            foreach (var e in slpEntries.OrderBy(e => e.Measure).ThenBy(e => e.Position))
            {
                int chedTick = ToChedTick(e.Measure, e.Position);
                if (chedTick >= 0 && !score.Events.HighSpeedChangeEvents.Any(ev => ev.Tick == chedTick))
                {
                    score.Events.HighSpeedChangeEvents.Add(new HighSpeedChangeEvent
                    {
                        Tick = chedTick,
                        SpeedRatio = e.Value,
                        Group = e.Channel
                    });
                }
            }

            // 确保至少有一个 BPM 和 MET
            if (score.Events.BpmChangeEvents.Count == 0)
                score.Events.BpmChangeEvents.Add(new BpmChangeEvent { Tick = 0, Bpm = (float)defaultBpm });
            if (score.Events.TimeSignatureChangeEvents.Count == 0)
                score.Events.TimeSignatureChangeEvents.Add(new TimeSignatureChangeEvent { Tick = 0, Numerator = 4, DenominatorExponent = 2 });

            // --- 解析 Body 音符行 ---
            var tapLines = new List<NoteRawLine>();
            var chrLines = new List<NoteRawLine>();
            var flkLines = new List<NoteRawLine>();
            var mneLines = new List<NoteRawLine>();
            var hldLines = new List<NoteRawLine>();
            var hxdLines = new List<NoteRawLine>();
            var slideLines = new List<SlideRawLine>();
            var airLines = new List<NoteRawLine>();
            var airDirLines = new List<NoteRawLine>(); // AUL/AUR/ADW/ADL/ADR
            var ahdLines = new List<NoteRawLine>();
            var airSlideLines = new List<SlideRawLine>(); // ASD/ASC
            var aldLines = new List<SlideRawLine>(); // ALD
            var slaLines = new List<string[]>(); // SLA

            int sourceOrder = 0;
            foreach (var line in bodyLines)
            {
                int currentSourceOrder = sourceOrder++;
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("//") || line.StartsWith("#"))
                    continue;

                var parts = line.Split('\t');
                if (parts.Length < 2) continue;

                string type = parts[0];

                try
                {
                    switch (type)
                    {
                        case "TAP":
                            if (parts.Length >= 5)
                                tapLines.Add(ParseNoteRawLine(parts, currentSourceOrder));
                            break;
                        case "CHR":
                            if (parts.Length >= 6)
                                chrLines.Add(ParseNoteRawLine(parts, currentSourceOrder));
                            break;
                        case "FLK":
                            if (parts.Length >= 6)
                                flkLines.Add(ParseNoteRawLine(parts, currentSourceOrder));
                            break;
                        case "MNE":
                            if (parts.Length >= 5)
                                mneLines.Add(ParseNoteRawLine(parts, currentSourceOrder));
                            break;
                        case "HLD":
                            if (parts.Length >= 6)
                                hldLines.Add(ParseNoteRawLine(parts, currentSourceOrder));
                            break;
                        case "HXD":
                            if (parts.Length >= 7)
                                hxdLines.Add(ParseNoteRawLine(parts, currentSourceOrder));
                            break;
                        case "SLD":
                        case "SXD":
                        case "SLC":
                        case "SXC":
                            slideLines.Add(ParseSlideRawLine(parts, type, line, currentSourceOrder));
                            break;
                        case "AIR":
                            if (parts.Length >= 7)
                                airLines.Add(ParseNoteRawLine(parts, currentSourceOrder));
                            break;
                        case "AUL":
                        case "AUR":
                        case "ADW":
                        case "ADL":
                        case "ADR":
                            if (parts.Length >= 7)
                                airDirLines.Add(ParseNoteRawLine(parts, currentSourceOrder));
                            break;
                        case "AHD":
                        case "AHX":
                            if (parts.Length >= 8)
                                ahdLines.Add(ParseNoteRawLine(parts, currentSourceOrder));
                            break;
                        case "ASD":
                        case "ASC":
                            airSlideLines.Add(ParseSlideRawLine(parts, type, line, currentSourceOrder));
                            break;
                        case "ALD":
                            aldLines.Add(ParseSlideRawLine(parts, type, line, currentSourceOrder));
                            break;
                        case "SLA":
                            slaLines.Add(parts);
                            break;
                    }
                }
                catch
                {
                    // 跳过无法解析的行
                }
            }

            void ConvertNotePosition(NoteRawLine n)
            {
                n.AbsoluteTick = ToChedTick(n.Measure, n.Position);
            }

            tapLines.ForEach(ConvertNotePosition);
            chrLines.ForEach(ConvertNotePosition);
            flkLines.ForEach(ConvertNotePosition);
            mneLines.ForEach(ConvertNotePosition);
            hldLines.ForEach(ConvertNotePosition);
            hxdLines.ForEach(ConvertNotePosition);
            airLines.ForEach(ConvertNotePosition);
            airDirLines.ForEach(ConvertNotePosition);
            ahdLines.ForEach(ConvertNotePosition);

            foreach (var sl in slideLines)
                sl.AbsoluteTick = ToChedTick(sl.Measure, sl.Position);
            foreach (var sl in airSlideLines)
                sl.AbsoluteTick = ToChedTick(sl.Measure, sl.Position);
            foreach (var sl in aldLines)
                sl.AbsoluteTick = ToChedTick(sl.Measure, sl.Position);

            // --- 创建音符对象 ---
            var taps = new List<Tap>();
            var exTaps = new List<ExTap>();
            var flicks = new List<Flick>();
            var damages = new List<Damage>();
            var holds = new List<Hold>();
            var slides = new List<Slide>();
            var airs = new List<Air>();
            var airActions = new List<AirAction>();
            var airSlides = new List<AirSlide>();

            // 1. 短音符
            foreach (var n in tapLines)
            {
                var tap = new Tap();
                tap.Tick = n.AbsoluteTick;
                tap.SetPosition(n.LaneIndex, n.Width);
                taps.Add(tap);
            }

            foreach (var n in chrLines)
            {
                var extap = new ExTap();
                extap.Tick = n.AbsoluteTick;
                extap.SetPosition(n.LaneIndex, n.Width);
                exTaps.Add(extap);
            }

            foreach (var n in flkLines)
            {
                var flick = new Flick();
                flick.Tick = n.AbsoluteTick;
                flick.SetPosition(n.LaneIndex, n.Width);
                flicks.Add(flick);
            }

            foreach (var n in mneLines)
            {
                var damage = new Damage();
                damage.Tick = n.AbsoluteTick;
                damage.SetPosition(n.LaneIndex, n.Width);
                damages.Add(damage);
            }

            // 2. Hold
            foreach (var n in hldLines)
            {
                var hold = new Hold();
                hold.StartTick = n.AbsoluteTick;
                hold.SetPosition(n.LaneIndex, n.Width);
                hold.Duration = Math.Max(1, C2sTickToChedTick(n.Duration * 4));
                holds.Add(hold);
            }

            // HXD → Hold + ExTap 在同一位置
            foreach (var n in hxdLines)
            {
                var hold = new Hold();
                hold.StartTick = n.AbsoluteTick;
                hold.SetPosition(n.LaneIndex, n.Width);
                hold.Duration = Math.Max(1, C2sTickToChedTick(n.Duration * 4));
                hold.IsExStart = true;
                holds.Add(hold);
            }

            // 3. Slide 分组重建
            GroupSlides(slideLines, slides);

            // 4. Air
            // 先构建父音符查找表
            var allAirables = new List<IAirable>();
            allAirables.AddRange(taps);
            allAirables.AddRange(exTaps);
            allAirables.AddRange(flicks);
            // 官方格式允许 AirSlide 写在 DAMAGE（地雷）上，因此地雷也作为父音符候选。
            allAirables.AddRange(damages);
            allAirables.AddRange(holds.Select(h => h.StartNote));
            allAirables.AddRange(holds.Select(h => h.EndNote));
            allAirables.AddRange(slides.Select(s => s.StartNote));
            // 也加入 Slide 的 StepTap（中继点/结尾点），
            // 因为 Air 可能附着在 Slide 路径的中间或结尾位置
            foreach (var slide in slides)
            {
                foreach (var step in slide.StepNotes)
                {
                    allAirables.Add(step);
                }
            }

            var airParentResolver = new ParentAssignmentResolver(allAirables);
            foreach (var n in airLines.Concat(airDirLines).OrderBy(n => n.SourceOrder))
            {
                var match = airParentResolver.Assign(n.Extra1, n.AbsoluteTick, n.LaneIndex, n.Width);
                if (match != null)
                {
                    var air = new Air(match);
                    air.VerticalDirection = VerticalAirDirection.Up;
                    air.HorizontalDirection = HorizontalAirDirection.Center;
                    switch (n.RawType)
                    {
                        case "AUL":
                            air.VerticalDirection = VerticalAirDirection.Up;
                            air.HorizontalDirection = HorizontalAirDirection.Left;
                            break;
                        case "AUR":
                            air.VerticalDirection = VerticalAirDirection.Up;
                            air.HorizontalDirection = HorizontalAirDirection.Right;
                            break;
                        case "ADW":
                            air.VerticalDirection = VerticalAirDirection.Down;
                            air.HorizontalDirection = HorizontalAirDirection.Center;
                            break;
                        case "ADL":
                            air.VerticalDirection = VerticalAirDirection.Down;
                            air.HorizontalDirection = HorizontalAirDirection.Left;
                            break;
                        case "ADR":
                            air.VerticalDirection = VerticalAirDirection.Down;
                            air.HorizontalDirection = HorizontalAirDirection.Right;
                            break;
                    }
                    airs.Add(air);
                }
            }

            // 5. AirAction (AHD、AHX)
            var actionParentResolver = new ParentAssignmentResolver(allAirables);
            var continuingActions = new Dictionary<string, Queue<AirAction>>();

            Action<AirAction, int> enqueueContinuation = (action, tick) =>
            {
                string key = MakePositionKey(tick, action.ParentNote.LaneIndex, action.ParentNote.Width);
                if (!continuingActions.TryGetValue(key, out var queue))
                {
                    queue = new Queue<AirAction>();
                    continuingActions.Add(key, queue);
                }
                queue.Enqueue(action);
            };

            foreach (var n in ahdLines.OrderBy(n => n.SourceOrder))
            {
                int duration = Math.Max(1, C2sTickToChedTick(n.Duration * 4));

                // AHD-parent rows continue the matching active AirAction chain.
                if (string.Equals(n.Extra1, "AHD", StringComparison.OrdinalIgnoreCase))
                {
                    string key = MakePositionKey(n.AbsoluteTick, n.LaneIndex, n.Width);
                    if (!continuingActions.TryGetValue(key, out var queue) || queue.Count == 0)
                        continue;

                    var action = queue.Dequeue();
                    int previousOffset = action.ActionNotes.Max(note => note.Offset);
                    var continuation = new AirAction.ActionNote(action)
                    {
                        Offset = previousOffset + duration
                    };
                    action.ActionNotes.Add(continuation);
                    enqueueContinuation(action, action.StartTick + continuation.Offset);
                    continue;
                }

                var match = actionParentResolver.Assign(n.Extra1, n.AbsoluteTick, n.LaneIndex, n.Width);
                if (match == null) continue;

                var newAction = new AirAction(match)
                {
                    IsExStart = (n.RawType == "AHX")
                };
                var actionNote = new AirAction.ActionNote(newAction) { Offset = duration };
                newAction.ActionNotes.Add(actionNote);
                airActions.Add(newAction);
                enqueueContinuation(newAction, newAction.StartTick + duration);
            }

            // 6. AirSlide 分组 (ASD/ASC)
            GroupAirSlides(airSlideLines, airSlides, allAirables);

            // 7. ALD → Crush
            var crushes = new List<Crush>();
            GroupAldLinesToCrushes(aldLines, crushes);

            // 8. SLA 处理
            var slas = new List<SlaNote>();
            ProcessSlaLines(slaLines, slas, ToChedTick);

            // --- 存入 NoteCollection ---
            var notes = new NoteCollection();
            notes.Taps = taps;
            notes.ExTaps = exTaps;
            notes.Flicks = flicks;
            notes.Damages = damages;
            notes.Holds = holds;
            notes.Slides = slides;
            notes.Airs = airs;
            notes.AirActions = airActions;
            notes.AirSlides = airSlides;
            notes.Crushes = crushes;
            notes.Slas = slas;
            score.Notes = notes;

            return scoreBook;
        }

        #region 区域分割

        /// <summary>
        /// 将 C2S 文件分割为 4 个区域：Header / TimeEvents / Body / Footer。
        /// 空行作为分割符。
        /// </summary>
        private List<string>[] SplitRegions(string[] lines)
        {
            var regions = new List<string>[4];
            for (int i = 0; i < 4; i++) regions[i] = new List<string>();

            int region = 0;

            foreach (var line in lines)
            {
                string trimmed = line.Trim();

                // 空行：切换到下一区域（注释行不触发区域切换）
                if (string.IsNullOrEmpty(trimmed))
                {
                    if (region == 0) region = 1;
                    else if (region == 1) region = 2;
                    else if (region == 2 && regions[2].Count > 0) region = 3;
                    continue;
                }

                // 注释行跳过
                if (trimmed.StartsWith("//") || trimmed.StartsWith("#") || trimmed.StartsWith("`"))
                    continue;

                // 中文等非字段行（注释）跳过
                // 实际字段行以字母开头（VERSION, TAP, BPM 等）
                if (!char.IsLetter(trimmed[0]) && trimmed[0] != '\t')
                    continue;

                if (region < 4)
                    regions[region].Add(trimmed);
            }

            return regions;
        }

        #endregion

        #region Header 解析

        private Dictionary<string, string> ParseHeader(List<string> headerLines)
        {
            var header = new Dictionary<string, string>();

            foreach (var line in headerLines)
            {
                int tabIdx = line.IndexOf('\t');
                if (tabIdx < 0) continue;

                string key = line.Substring(0, tabIdx).Trim();
                string val = line.Substring(tabIdx + 1).Trim();
                header[key] = val;
            }

            return header;
        }

        #endregion

        #region MeasureMap

        private class SlpEntry
        {
            public int Measure { get; set; }
            public int Position { get; set; }
            public int Duration { get; set; }
            public decimal Value { get; set; }
            public int Channel { get; set; }
        }

        /// <summary>
        /// 将 C2S tick（384 TPB）转换为 Ched tick（480 TPB）。
        /// </summary>
        private int C2sTickToChedTick(int c2sTick)
        {
            // C2S 384 → Ched 480
            return (int)Math.Round(c2sTick * (double)ChedTicksPerBeat / C2sTicksPerBeat);
        }

        private static bool IsPowerOfTwo(int x)
        {
            return x > 0 && (x & (x - 1)) == 0;
        }

        private static int GetDenominatorExponent(int denominator)
        {
            if (denominator <= 0) return 2;
            int exp = 0;
            int val = denominator;
            while (val > 1)
            {
                val >>= 1;
                exp++;
            }
            return exp;
        }

        #endregion

        #region 行解析

        private class NoteRawLine
        {
            public int SourceOrder { get; set; }
            public string RawType { get; set; }
            public int Measure { get; set; }
            public int Position { get; set; }
            public int LaneIndex { get; set; }
            public int Width { get; set; }
            public int Duration { get; set; } // Hold 持续时间（C2S ticks）
            public int AbsoluteTick { get; set; } // 转换后的 Ched tick
            public string Extra1 { get; set; } // CHR方向 / FLK方向 / AIR父类型
            public string Extra2 { get; set; } // AIR颜色标记等
        }

        private class SlideRawLine
        {
            public int SourceOrder { get; set; }
            public string RawType { get; set; } // SLD/SXD/SLC/SXC/ASD/ASC/ALD
            public int Measure { get; set; }
            public int Position { get; set; }
            public int StartLane { get; set; }
            public int StartWidth { get; set; }
            public int Duration { get; set; } // C2S ticks
            public int EndLane { get; set; }
            public int EndWidth { get; set; }
            public int AbsoluteTick { get; set; } // 转换后的 Ched tick
            public float StartHeight { get; set; } // AirSlide/ALD 用
            public float EndHeight { get; set; } // AirSlide/ALD 用
            public bool IsCharm { get; set; } // SXD
            public bool IsVisible { get; set; } // SLD/SXD/ASD 为 true，SLC/SXC/ASC 为 false
            public string Direction { get; set; } // SXD 方向
            public int QuantizeTick { get; set; } // ALD 用：每多少个 position 渲染一个 crush 块
            public string ColorName { get; set; } // ALD 用：颜色标记 (DEF/GRY/ORN 等)
            public string ParentType { get; set; } // ASD/ASC first-segment parent type
        }

        private NoteRawLine ParseNoteRawLine(string[] parts, int sourceOrder)
        {
            var n = new NoteRawLine();
            n.SourceOrder = sourceOrder;
            n.RawType = parts[0];
            n.Measure = int.Parse(parts[1]);
            n.Position = int.Parse(parts[2]);
            n.LaneIndex = int.Parse(parts[3]);
            n.Width = int.Parse(parts[4]);

            // 第6个及之后的字段——根据类型解析
            if (parts.Length >= 6)
            {
                if (n.RawType == "HLD")
                {
                    // HLD: measure pos lane width duration
                    n.Duration = int.Parse(parts[5]);
                }
                else if (n.RawType == "HXD")
                {
                    // HXD: measure pos lane width duration direction
                    n.Duration = int.Parse(parts[5]);
                }
                else if (n.RawType == "AHD" || n.RawType == "AHX")
                {
                    // AHD: measure pos lane width parentType duration [DEF]
                    n.Extra1 = parts[5]; // parentType
                }
                else if (n.RawType == "CHR" || n.RawType == "FLK")
                {
                    // CHR: measure pos lane width direction; FLK: measure pos lane width direction
                    n.Extra1 = parts[5]; // direction
                }
                else if (n.RawType == "AIR" || n.RawType == "AUL" || n.RawType == "AUR" ||
                         n.RawType == "ADW" || n.RawType == "ADL" || n.RawType == "ADR")
                {
                    // AIR/AUL/AUR/ADW/ADL/ADR: measure pos lane width parentType DEF
                    n.Extra1 = parts[5]; // 父类型
                }
            }
            if (parts.Length >= 7)
            {
                if (n.RawType == "HXD")
                {
                    // HXD 第7字段是方向
                    n.Extra1 = parts[6];
                }
                else if (n.RawType == "AHD" || n.RawType == "AHX")
                {
                    // AHD 第7字段是 duration
                    n.Duration = int.Parse(parts[6]);
                }
                else if (n.RawType == "AIR" || n.RawType == "AUL" || n.RawType == "AUR" ||
                         n.RawType == "ADW" || n.RawType == "ADL" || n.RawType == "ADR")
                {
                    // 颜色标记
                    n.Extra2 = parts[6];
                }
            }
            if (parts.Length >= 8 && (n.RawType == "AHD" || n.RawType == "AHX"))
            {
                // AHD 额外有一个 DEF 字段
                n.Extra2 = parts[7];
            }

            return n;
        }

        private SlideRawLine ParseSlideRawLine(string[] parts, string type, string rawLine, int sourceOrder)
        {
            var sl = new SlideRawLine();
            sl.SourceOrder = sourceOrder;
            sl.RawType = type;
            sl.Measure = int.Parse(parts[1]);
            sl.Position = int.Parse(parts[2]);
            sl.StartLane = int.Parse(parts[3]);
            sl.StartWidth = int.Parse(parts[4]);
            sl.IsCharm = (type == "SXD" || type == "SXC");
            sl.IsVisible = (type == "SLD" || type == "SXD" || type == "ASD");

            if (type == "ASD" || type == "ASC")
            {
                // ASD/ASC format:
                // ASD	<measure>	<pos>	<startLane>	<startWidth>	<parentType>	<startHeight>	<duration>	<endLane>	<endWidth>	<endHeight>	[DEF]
                // parts[5] = parentType (string, ignore)
                // parts[6] = startHeight (float)
                // parts[7] = duration (int, C2S position unit)
                // parts[8] = endLane (int)
                // parts[9] = endWidth (int)
                // parts[10] = endHeight (float)
                if (parts.Length >= 11)
                {
                    sl.ParentType = parts[5];
                    if (float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float sh))
                        sl.StartHeight = sh;
                    sl.Duration = int.Parse(parts[7]);
                    sl.EndLane = int.Parse(parts[8]);
                    sl.EndWidth = int.Parse(parts[9]);
                    if (float.TryParse(parts[10], NumberStyles.Float, CultureInfo.InvariantCulture, out float eh))
                        sl.EndHeight = eh;
                }
                return sl;
            }

            if (type == "ALD")
            {
                // ALD format:
                // ALD	<measure>	<pos>	<startLane>	<startWidth>	<quantizeTick>	<startHeight>	<duration>	<endLane>	<endWidth>	<endHeight>	<color>
                // parts[5] = quantizeTick (int, Crush 的轨道变化间隔，0=不渲染)
                // parts[6] = startHeight (float)
                // parts[7] = duration (int, C2S position 单位)
                // parts[8] = endLane (int)
                // parts[9] = endWidth (int)
                // parts[10] = endHeight (float)
                // parts[11] = colorName (optional, e.g. DEF/GRY/ORN)
                if (parts.Length >= 11)
                {
                    sl.QuantizeTick = int.Parse(parts[5]);
                    if (float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float sh))
                        sl.StartHeight = sh;
                    sl.Duration = int.Parse(parts[7]);
                    sl.EndLane = int.Parse(parts[8]);
                    sl.EndWidth = int.Parse(parts[9]);
                    if (float.TryParse(parts[10], NumberStyles.Float, CultureInfo.InvariantCulture, out float eh))
                        sl.EndHeight = eh;
                    if (parts.Length >= 12)
                        sl.ColorName = parts[11];
                }
                return sl;
            }

            // SLD/SXD/SLC/SXC format:
            // type measure pos startLane startWidth duration endLane endWidth [SLD] [direction]
            string direction = "";

            if (parts.Length >= 9 && parts[8] == "SLD")
            {
                sl.Duration = int.Parse(parts[5]);
                sl.EndLane = int.Parse(parts[6]);
                sl.EndWidth = int.Parse(parts[7]);
                if (parts.Length >= 10) direction = parts[9];
            }
            else if (parts.Length >= 8)
            {
                sl.Duration = int.Parse(parts[5]);
                sl.EndLane = int.Parse(parts[6]);
                sl.EndWidth = int.Parse(parts[7]);
            }
            else if (parts.Length >= 7)
            {
                sl.Duration = int.Parse(parts[5]);
                sl.EndLane = int.Parse(parts[6]);
                sl.EndWidth = int.Parse(parts[5]); // 简单的 fallback
            }

            sl.Direction = direction;
            return sl;
        }

        #endregion

        #region Slide 分组

        /// <summary>
        /// 将连续的 SLD/SXD/SLC/SXC 行分组为 Slide 对象。
        /// 处理交错并列的 Parallel Slide 链。
        /// 
        /// 算法：用多条活跃链（active chains）管理，
        /// 每行根据 (startLane, startWidth) 与各链尾的 (endLane, endWidth) 匹配加入对应链，
        /// 不匹配则创建新链。
        /// 
        /// 注意：C2S 的 position 以 4 tick 为单位（pos × 4 = tick），而 duration 以 1 tick 为单位。
        /// </summary>
        private void GroupSlides(List<SlideRawLine> slideLines, List<Slide> slides)
        {
            if (slideLines.Count == 0) return;

            var sorted = slideLines.OrderBy(s => s.AbsoluteTick)
                .ThenBy(s => s.Measure)
                .ThenBy(s => s.Position)
                .ThenBy(s => s.SourceOrder)
                .ToList();

            // 计算 SlideRawLine 的结束 Ched tick
            // Duration 单位为 C2S position（1 = 4 ticks），需先 ×4 再转 Ched tick
            int GetSegmentEndChedTick(SlideRawLine seg)
            {
                return seg.AbsoluteTick + C2sTickToChedTick(seg.Duration * 4);
            }

            // 多条活跃链，每链跟踪其最后一段的 (endLane, endWidth)
            // 以及最后被更新的 (measure, position)（防止并行 Slide 被合并）
            var groups = new List<List<SlideRawLine>>();
            var chainLastPos = new List<Tuple<int, int>>(); // (measure, position) per chain

            foreach (var row in sorted)
            {
                bool added = false;

                // 尝试匹配已有链：需要同时满足空间连续性和时间连续性：
                // 1. row.startLane == chain.lastEndLane && row.startWidth == chain.lastEndWidth
                // 2. row 的起始 tick ≈ 链尾 segment 的结束 tick（时间上连续）
                // 3. 同一 (measure, position) 不能重复匹配同一链（并行 Slide 保护）
                int rowStartChedTick = row.AbsoluteTick;
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    var chain = groups[gi];
                    var lastSeg = chain[chain.Count - 1];

                    // 检查并行保护：当前行与链的最后一次更新的 (measure, position) 相同则跳过
                    if (chainLastPos[gi].Item1 == row.Measure && chainLastPos[gi].Item2 == row.Position)
                        continue;

                    // 检查空间连续性
                    if (row.StartLane != lastSeg.EndLane || row.StartWidth != lastSeg.EndWidth)
                        continue;

                    // 检查时间连续性：当前行的起始 tick 必须接近链尾的结束 tick
                    // 允许 ±6 Ched tick 的舍入误差（C2S 384 精度下最坏情况约 5 ticks）
                    int prevEndChedTick = GetSegmentEndChedTick(lastSeg);
                    int timeDelta = Math.Abs(rowStartChedTick - prevEndChedTick);
                    if (timeDelta > 6)
                        continue;

                    chain.Add(row);
                    chainLastPos[gi] = Tuple.Create(row.Measure, row.Position);
                    added = true;
                    break;
                }

                if (!added)
                {
                    // 无匹配链，创建新链
                    groups.Add(new List<SlideRawLine> { row });
                    chainLastPos.Add(Tuple.Create(row.Measure, row.Position));
                }
            }

            // 第二遍：每个组创建 Slide 对象
            foreach (var group in groups)
            {
                if (group.Count == 0) continue;

                var head = group[0];
                var slide = new Slide();
                slide.StartTick = head.AbsoluteTick;
                slide.StartLaneIndex = head.StartLane;
                slide.StartWidth = head.StartWidth;
                slide.IsExStart = head.IsCharm;
                slide.IsFitCurve = false;

                int baseLane = head.StartLane;
                int baseWidth = head.StartWidth;

                // Slide 系列的 duration 是 position 单位（1 = 4 ticks），需先 ×4 再转 Ched tick
                foreach (var seg in group)
                {
                    // Use the absolute source endpoint.  A tolerated one-position
                    // gap between segments must not shift an implicit Slide tail
                    // away from the tick referenced by AIR-family children.
                    int endpointOffset = Math.Max(1,
                        GetSegmentEndChedTick(seg) - head.AbsoluteTick);
                    int endLane = seg.EndLane;
                    int endWidth = seg.EndWidth;

                    int laneOffset = endLane - baseLane;
                    int widthChange = endWidth - baseWidth;

                    try
                    {
                        var stepTap = new Slide.StepTap(slide);
                        stepTap.TickOffset = endpointOffset;
                        stepTap.SetPosition(laneOffset, widthChange);
                        stepTap.IsVisible = seg.IsVisible;
                        stepTap.IsCurve = false;
                        slide.StepNotes.Add(stepTap);
                    }
                    catch
                    {
                        // 跳过无效的中继点，但创建一个默认的可见中继点以确保 Slide 有效
                        try
                        {
                            var fallbackTap = new Slide.StepTap(slide);
                            fallbackTap.TickOffset = endpointOffset;
                            // 限制 laneOffset/widthChange 到安全范围内
                            int safeLaneOffset = Math.Max(-8, Math.Min(24 - baseWidth, laneOffset));
                            int safeWidthChange = Math.Max(1 - baseWidth, Math.Min(24 - baseLane - safeLaneOffset - baseWidth, widthChange));
                            fallbackTap.SetPosition(safeLaneOffset, safeWidthChange);
                            fallbackTap.IsVisible = true; // fallback 中继点设为可见
                            fallbackTap.IsCurve = false;
                            slide.StepNotes.Add(fallbackTap);
                        }
                        catch
                        {
                            // 最终 fallback：创建一个最小可见中继点
                        }
                    }
                }

                // 如果所有段都失败，确保至少有一个最小可见中继点
                if (slide.StepNotes.Count == 0)
                {
                    var minTap = new Slide.StepTap(slide);
                    minTap.TickOffset = 1;
                    minTap.SetPosition(0, 0);
                    minTap.IsVisible = true;
                    minTap.IsCurve = false;
                    slide.StepNotes.Add(minTap);
                }

                slides.Add(slide);
            }

            // TickOffset 已按源文件的绝对端点换算；这里只补足可见端点。
            foreach (var slide in slides)
            {
                if (slide.StepNotes.Count == 0) continue;

                var steps = slide.StepNotes.ToList();
                // 确保至少有一个可见 StepTap（DrawSlideBackground 要求 visibleSteps 非空）
                if (!steps.Any(s => s.IsVisible))
                {
                    if (steps.Count > 0)
                    {
                        steps.Last().IsVisible = true;
                    }
                }
            }
        }

        /// <summary>
        /// 将 ASD/ASC 行分组为 AirSlide 对象。
        /// </summary>
        private void GroupAirSlides(List<SlideRawLine> airSlideLines, List<AirSlide> airSlides, List<IAirable> allAirables)
        {
            if (airSlideLines.Count == 0) return;

            var sorted = airSlideLines.OrderBy(s => s.AbsoluteTick)
                .ThenBy(s => s.Measure)
                .ThenBy(s => s.Position)
                .ThenBy(s => s.SourceOrder)
                .ToList();

            // 计算 AirSlide segment 的结束 Ched tick
            int GetAirSlideEndChedTick(SlideRawLine seg)
            {
                // ASD/ASC duration 是 position 单位（1 = 4 ticks），需先 ×4
                return seg.AbsoluteTick + C2sTickToChedTick(seg.Duration * 4);
            }

            // 父音符分配：同一 (tick,lane,width) 上可能出现多个同位置音符（例如地雷 MNE 或
            // Slide 终点为扇臂重复出现）。C2S 没有路径 ID，原文件里每条扇臂都配有自己的那个
            // 重复父音符；据此按出现顺序把尚未被占用的同位置候选分给下一条 AirSlide，
            // 避免把所有扇臂的父音符塌缩到同一个 $ref（否则无法原样导出）。
            var parentResolver = new ParentAssignmentResolver(allAirables);

            // 使用多条活跃链处理同一时刻交错出现的并行 AirSlide。
            // 对于多个前驱和后继共享同一端点的情况，C2S 没有路径 ID，
            // 因此依靠同一 (measure, position) 内稳定保留的原文件行序进行配对。
            var groups = new List<List<SlideRawLine>>();
            var chainLastPos = new List<Tuple<int, int>>();

            foreach (var row in sorted)
            {
                bool added = false;

                for (int gi = 0; gi < groups.Count; gi++)
                {
                    var chain = groups[gi];
                    var lastSeg = chain[chain.Count - 1];

                    // 同一时刻的第二条并行线不能再次写入刚更新过的链。
                    if (chainLastPos[gi].Item1 == row.Measure && chainLastPos[gi].Item2 == row.Position)
                        continue;

                    if (row.StartLane != lastSeg.EndLane || row.StartWidth != lastSeg.EndWidth)
                        continue;

                    // 允许 ±6 Ched tick 的 C2S → Ched 换算舍入误差。
                    int previousEndTick = GetAirSlideEndChedTick(lastSeg);
                    if (Math.Abs(row.AbsoluteTick - previousEndTick) > 6)
                        continue;

                    chain.Add(row);
                    chainLastPos[gi] = Tuple.Create(row.Measure, row.Position);
                    added = true;
                    break;
                }

                if (!added)
                {
                    groups.Add(new List<SlideRawLine> { row });
                    chainLastPos.Add(Tuple.Create(row.Measure, row.Position));
                }
            }

            foreach (var group in groups)
            {
                if (group.Count == 0) continue;

                var head = group[0];

                // 找父音符（同位置多条扇臂时按出现顺序分配各自的父音符）。
                IAirable parent = parentResolver.Assign(head.ParentType,
                    head.AbsoluteTick, head.StartLane, head.StartWidth);

                var airSlide = new AirSlide(parent);
                airSlide.StartTick = head.AbsoluteTick;
                airSlide.StartLaneIndex = head.StartLane;
                airSlide.StartWidth = head.StartWidth;
                airSlide.StartHeight = head.StartHeight;

                // 创建中继点
                // ASD/ASC duration 也是 position 单位（同 SLD），需先 ×4
                foreach (var seg in group)
                {
                    int currentTick = GetAirSlideEndChedTick(seg);
                    int currentLane = seg.EndLane;
                    int currentWidth = seg.EndWidth;
                    float currentHeight = seg.EndHeight;

                    var note = new AirSlideNote();
                    note.Tick = currentTick;
                    note.LaneIndex = currentLane;
                    note.Width = currentWidth;
                    note.Height = currentHeight;
                    note.Visible = seg.IsVisible;
                    note.IsCurve = false;
                    airSlide.AirSlideNotes.Add(note);
                }

                airSlides.Add(airSlide);
            }
        }

        /// <summary>
        /// 将 ALD 行分组为 Crush 对象。
        /// 多段连续的 ALD（空间和时间连续）归入同一个 Crush 的多个 CrushLane。
        /// ALD 的 quantizeTick 存储在 Crush.QuantizeTick 上。
        /// ALD 的 color 存储在 CrushLane.LaneColorName 上。
        /// </summary>
        private void GroupAldLinesToCrushes(List<SlideRawLine> aldLines, List<Crush> crushes)
        {
            if (aldLines.Count == 0) return;

            var sorted = aldLines.OrderBy(s => s.AbsoluteTick).ThenBy(s => s.Measure).ThenBy(s => s.Position).ToList();

            // 分组：连续（空间+时间）的 ALD 行归入同一 Crush
            var groups = new List<List<SlideRawLine>>();
            var currentGroup = new List<SlideRawLine> { sorted[0] };

            for (int i = 1; i < sorted.Count; i++)
            {
                var prev = sorted[i - 1];
                var curr = sorted[i];

                // 检查空间连续性：当前行的 startLane/startWidth 必须接近前一行 endLane/endWidth
                bool spaceMatch = (curr.StartLane == prev.EndLane) &&
                                  (curr.StartWidth == prev.EndWidth);

                // 检查时间连续性（允许 ±6 Ched tick 的舍入误差）
                int prevEndTick = prev.AbsoluteTick + C2sTickToChedTick(prev.Duration * 4);
                int currStartTick = curr.AbsoluteTick;
                bool timeMatch = Math.Abs(currStartTick - prevEndTick) <= 6;

                if (spaceMatch && timeMatch)
                {
                    currentGroup.Add(curr);
                }
                else
                {
                    if (currentGroup.Count > 0)
                        groups.Add(currentGroup);
                    currentGroup = new List<SlideRawLine> { curr };
                }
            }
            if (currentGroup.Count > 0)
                groups.Add(currentGroup);

            foreach (var group in groups)
            {
                if (group.Count == 0) continue;

                var crush = new Crush();
                var firstSeg = group[0];

                // 设置 QuantizeTick（使用第一段的 quantizeTick 代表整个 Crush）
                // quantizeTick 是 C2S position 单位（1 = 4 ticks），需转换到 Ched tick
                int chedQuantize = C2sTickToChedTick(firstSeg.QuantizeTick * 4);
                crush.QuantizeTick = Math.Max(0, chedQuantize);

                // 每段创建一个 CrushLane
                foreach (var seg in group)
                {
                    var lane = new CrushLane();
                    lane.StartTick = seg.AbsoluteTick;
                    lane.StartLaneIndex = seg.StartLane;
                    lane.StartWidth = seg.StartWidth;
                    lane.StartHeight = seg.StartHeight;
                    lane.EndTick = seg.AbsoluteTick + C2sTickToChedTick(seg.Duration * 4);
                    lane.EndLaneIndex = seg.EndLane;
                    lane.EndWidth = seg.EndWidth;
                    lane.EndHeight = seg.EndHeight;

                    // 设置颜色（ALD 颜色缩写映射）
                    if (!string.IsNullOrEmpty(seg.ColorName))
                    {
                        var aldColor = LaneColorHelper.FromC2sCode(seg.ColorName);
                        LaneColorHelper.SetNoteColor(lane, aldColor);
                    }

                    crush.CrushLanes.Add(lane);
                }

                // 重新生成 Crush 中间块
                crush.RegenerateNotes();

                crushes.Add(crush);
            }
        }

        /// <summary>
        /// 处理 SLA 行，创建 SlaNote 对象。
        /// 格式：SLA &lt;measure&gt; &lt;pos&gt; &lt;lane&gt; &lt;width&gt; &lt;duration&gt; &lt;channel&gt;
        /// </summary>
        private void ProcessSlaLines(List<string[]> slaLines, List<SlaNote> slas, Func<int, int, int> toChedTick)
        {
            foreach (var parts in slaLines)
            {
                if (parts.Length < 7) continue;

                if (int.TryParse(parts[1], out int measure) &&
                    int.TryParse(parts[2], out int position) &&
                    int.TryParse(parts[3], out int lane) &&
                    int.TryParse(parts[4], out int width) &&
                    int.TryParse(parts[5], out int duration) &&
                    int.TryParse(parts[6], out int channel))
                {
                    if (channel < 0 || channel > 14) continue;
                    if (lane < Constants.LaneMin || lane + width > Constants.LaneMaxExclusive) continue;
                    if (width < 1 || width > Constants.LaneExtCount) continue;

                    int chedTick = toChedTick(measure, position);
                    if (chedTick < 0) continue;

                    // duration 在 C2S 中是 position 单位（1 pos = 4 ticks），转换成 Ched tick
                    int chedDuration = C2sTickToChedTick(duration * 4);
                    if (chedDuration <= 0) chedDuration = 1;

                    var sla = new SlaNote
                    {
                        StartTick = chedTick,
                        LaneIndex = lane,
                        Width = width,
                        Duration = chedDuration,
                        Channel = channel
                    };
                    slas.Add(sla);
                }
            }
        }

        #endregion

        #region 辅助方法

        private sealed class ParentAssignmentResolver
        {
            private readonly Dictionary<string, List<IAirable>> typedCandidates =
                new Dictionary<string, List<IAirable>>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, List<IAirable>> positionCandidates =
                new Dictionary<string, List<IAirable>>(StringComparer.Ordinal);
            private readonly Dictionary<string, int> cursors =
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            public ParentAssignmentResolver(IEnumerable<IAirable> parents)
            {
                foreach (var parent in parents.Where(parent => parent != null))
                {
                    string positionKey = MakePositionKey(parent.Tick, parent.LaneIndex, parent.Width);
                    AddCandidate(positionCandidates, positionKey, parent);

                    string typedKey = MakeTypedParentKey(GetImportedParentType(parent),
                        parent.Tick, parent.LaneIndex, parent.Width);
                    AddCandidate(typedCandidates, typedKey, parent);
                }
            }

            public IAirable Assign(string parentType, int tick, int lane, int width)
            {
                string typedKey = MakeTypedParentKey(parentType, tick, lane, width);
                if (!string.IsNullOrEmpty(parentType) &&
                    typedCandidates.TryGetValue(typedKey, out var typed) && typed.Count > 0)
                    return TakeNext(typedKey, typed);

                // Legacy/malformed files sometimes omit or mislabel parentType.
                // Keep a deterministic positional fallback without collapsing
                // equal-position parent instances.
                string positionKey = MakePositionKey(tick, lane, width);
                if (positionCandidates.TryGetValue(positionKey, out var positional) && positional.Count > 0)
                    return TakeNext("*\t" + positionKey, positional);

                return null;
            }

            private IAirable TakeNext(string key, List<IAirable> candidates)
            {
                cursors.TryGetValue(key, out int cursor);
                var result = candidates[cursor % candidates.Count];
                cursors[key] = cursor + 1;
                return result;
            }

            private static void AddCandidate(Dictionary<string, List<IAirable>> dictionary,
                string key, IAirable parent)
            {
                if (!dictionary.TryGetValue(key, out var list))
                {
                    list = new List<IAirable>();
                    dictionary.Add(key, list);
                }
                list.Add(parent);
            }
        }

        private static string MakePositionKey(int tick, int lane, int width)
        {
            return tick + "\t" + lane + "\t" + width;
        }

        private static string MakeTypedParentKey(string parentType, int tick, int lane, int width)
        {
            return (parentType ?? string.Empty).ToUpperInvariant() + "\t" +
                MakePositionKey(tick, lane, width);
        }

        private static string GetImportedParentType(IAirable parent)
        {
            if (parent is ExTap) return "CHR";
            if (parent is Tap) return "TAP";
            if (parent is Flick) return "FLK";
            if (parent is Hold.StartTap || parent is Hold.EndTap || parent is Hold) return "HLD";
            if (parent is Slide.StartTap || parent is Slide.StepTap || parent is Slide) return "SLD";
            if (parent is Damage) return "MNE";
            return string.Empty;
        }

        /// <summary>
        /// 解码 C2S ALD 颜色缩写为 System.Drawing.Color。
        /// 已迁移至 LaneColorHelper.FromC2sCode()。
        /// </summary>
        [Obsolete("Use LaneColorHelper.FromC2sCode() instead.")]
        private static Color? DecodeAldColorName(string name)
        {
            return LaneColorHelper.FromC2sCode(name);
        }

        #endregion
    }
}
