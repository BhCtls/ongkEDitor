using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;

namespace Ched.Components.Importer
{
    /// <summary>
    /// MA2 格式导入器。
    /// 将 .ma2 文件（maimai DX 谱面格式）解析为 Ched 的 ScoreBook。
    /// 兼容 MA2 格式的主要谱面元素：
    ///   NMTAP, NMTTP, EXTAP, BRTAP, NMHLD, NMTHO, BXHLD
    ///   NMSTR, EXSTR, NMSI_, NMSCR, NMSCL, NMSV_,
    ///   NMSXL, NMSXR, NMSLL, NMSLR, NMSUL, NMSUR,
    ///   BRSCL, BRSCR, BRSI_, BRSUR, BXTAP, BRSF_,
    ///   CNSI_, CNSXL, CNSXR
    /// </summary>
    public class Ma2Importer
    {
        /// <summary>
        /// MA2 固定分辨率（384 每拍），与 C2S 相同。
        /// </summary>
        private const int Ma2TicksPerBeat = 384;

        /// <summary>
        /// Ched 内部分辨率（1920 每拍）。
        /// </summary>
        private const int ChedTicksPerBeat = 1920;

        /// <summary>
        /// MA2 轨道转换为 Ched 轨道的乘数。MA2 轨道 0-7，Ched 轨道范围 -16~31。
        /// 默认映射：laneIndex = ma2Lane * 2。
        /// </summary>
        private const int LaneMultiplier = 2;

        /// <summary>
        /// MA2 音符在 Ched 中的轨道宽度。
        /// </summary>
        private const int NoteWidth = 2;

        /// <summary>
        /// 从 MA2 文件路径导入谱面。
        /// </summary>
        public ScoreBook Import(string path)
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            return ImportLines(lines);
        }

        /// <summary>
        /// 从 MA2 文本流导入谱面。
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

            // --- 将行分类 ---
            var headerLines = new List<string>();
            var timeEventLines = new List<string>();
            var bodyLines = new List<string>();

            foreach (var rawLine in lines)
            {
                string line = rawLine.Trim();
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("//") || line.StartsWith("#"))
                    continue;

                // 统计行（以 T_ 开头）跳过
                if (line.StartsWith("T_"))
                    continue;

                // 不认识的字段名跳过
                if (!char.IsLetter(line[0]))
                    continue;

                string rawType = line.Split('\t')[0];
                // 老谱面（FES_MODE 0）省略 NM/BR/BX 前缀，只剩 3 个字母，
                // 规范化后再匹配音符类型；header/BPM/MET 用原始类型判断，
                // 避免把 "BPM"/"MET" 误规范化。
                string type = CanonicalizeType(rawType);

                if (IsHeaderKey(rawType))
                    headerLines.Add(line);
                else if (rawType == "BPM" || rawType == "MET")
                    timeEventLines.Add(line);
                else if (IsNoteType(type))
                    bodyLines.Add(line);
                // 其他未知类型跳过
            }

            // --- 解析 Header ---
            var header = ParseHeader(headerLines);

            // 默认 BPM 和拍号
            double defaultBpm = 120;
            if (header.TryGetValue("BPM_DEF", out string bpmDefStr))
            {
                var parts = bpmDefStr.Split('\t');
                if (parts.Length >= 1 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double b))
                    defaultBpm = b;
            }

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

            // MA2 使用 0-based measure，position → Ched tick 公式：
            // measure × TicksPerSection + position × (TicksPerSection / 384)
            int ticksPerSection = ChedTicksPerBeat * 4; // 7680

            // --- 解析 BPM/MET 事件 ---
            var bpmList = new List<Tuple<int, int, double>>();
            var metList = new List<Tuple<int, int, int, int>>();

            foreach (var line in timeEventLines)
            {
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
                        int.TryParse(parts[3], out int num) &&
                        int.TryParse(parts[4], out int den))
                    {
                        metList.Add(Tuple.Create(m, p, num, den));
                    }
                }
            }

            if (bpmList.Count == 0)
                bpmList.Add(Tuple.Create(0, 0, defaultBpm));
            if (metList.Count == 0)
                metList.Add(Tuple.Create(0, 0, metNum, metDen));

            // 内联转换: MA2 使用 0-based measure
            int ToChedTick(int measure, int position) =>
                (int)Math.Round(measure * (double)ticksPerSection + position * (double)ticksPerSection / 384);

            // --- 将 BPM/MET 事件写入 Score ---
            foreach (var (m, p, num, den) in metList.OrderBy(t => t.Item1).ThenBy(t => t.Item2))
            {
                int chedTick = ToChedTick(m, p);
                if (chedTick >= 0 && !score.Events.TimeSignatureChangeEvents.Any(ev => ev.Tick == chedTick))
                {
                    score.Events.TimeSignatureChangeEvents.Add(new TimeSignatureChangeEvent
                    {
                        Tick = chedTick,
                        Numerator = num,
                        DenominatorExponent = GetDenominatorExponent(den)
                    });
                }
            }

            foreach (var (m, p, bpm) in bpmList.OrderBy(t => t.Item1).ThenBy(t => t.Item2))
            {
                int chedTick = ToChedTick(m, p);
                if (chedTick >= 0 && !score.Events.BpmChangeEvents.Any(ev => ev.Tick == chedTick))
                {
                    score.Events.BpmChangeEvents.Add(new BpmChangeEvent
                    {
                        Tick = chedTick,
                        Bpm = (float)bpm
                    });
                }
            }

            if (score.Events.BpmChangeEvents.Count == 0)
                score.Events.BpmChangeEvents.Add(new BpmChangeEvent { Tick = 0, Bpm = (float)defaultBpm });
            if (score.Events.TimeSignatureChangeEvents.Count == 0)
                score.Events.TimeSignatureChangeEvents.Add(new TimeSignatureChangeEvent { Tick = 0, Numerator = 4, DenominatorExponent = 2 });

            // --- 解析 Body 音符行 ---
            // Tap 类
            var tapLines = new List<Ma2RawLine>();        // NMTAP
            var ttpLines = new List<Ma2RawLine>();        // NMTTP → Flick
            var exTapLines = new List<Ma2RawLine>();      // EXTAP
            var brTapLines = new List<Ma2RawLine>();      // BRTAP → ExTap
            var hldLines = new List<Ma2RawLine>();        // NMHLD

            // Slide 起点
            var slideStartLines = new List<Ma2RawLine>(); // NMSTR, EXSTR

            // Slide 段
            var slideSegLines = new List<Ma2SlideSegLine>(); // NMSI_, NMSCR, NMSCL, NMSV_, 等 + BR* + CNS* 变体

            foreach (var line in bodyLines)
            {
                var parts = line.Split('\t');
                if (parts.Length < 2) continue;

                // 老谱面省略前缀（如 XTP/STR/TAP），规范化到标准类型
                string type = CanonicalizeType(parts[0]);

                try
                {
                    switch (type)
                    {
                        case "NMTAP":
                            if (parts.Length >= 4)
                                tapLines.Add(ParseMa2RawLine(parts));
                            break;
                        case "NMTTP":
                            if (parts.Length >= 7)
                            {
                                var raw = ParseMa2RawLine(parts);
                                raw.Extra1 = parts[4]; // type letter (A/B/C/D/E)
                                ttpLines.Add(raw);
                            }
                            break;
                        case "EXTAP":
                            if (parts.Length >= 4)
                                exTapLines.Add(ParseMa2RawLine(parts));
                            break;
                        case "BRTAP":
                            if (parts.Length >= 4)
                                brTapLines.Add(ParseMa2RawLine(parts));
                            break;
                        case "NMHLD":
                        case "NMTHO":
                        case "BXHLD":
                        case "BRHLD":
                            if (parts.Length >= 5)
                            {
                                var raw = ParseMa2RawLine(parts);
                                raw.Duration = int.Parse(parts[4]);
                                hldLines.Add(raw);
                            }
                            break;
                        case "NMSTR":
                        case "EXSTR":
                        case "BXSTR":
                            if (parts.Length >= 4)
                            {
                                var raw = ParseMa2RawLine(parts);
                                raw.RawType = type;
                                slideStartLines.Add(raw);
                            }
                            break;
                        case "NMSI_":
                        case "NMSCR":
                        case "NMSCL":
                        case "NMSV_":
                        case "NMSXL":
                        case "NMSXR":
                        case "NMSLL":
                        case "NMSLR":
                        case "NMSUL":
                        case "NMSUR":
                        case "BRSCL":
                        case "BRSCR":
                        case "BRSI_":
                        case "BRSUR":
                        case "CNSI_":
                        case "CNSXL":
                        case "CNSXR":
                            if (parts.Length >= 7)
                                slideSegLines.Add(ParseMa2SlideSegLine(parts, type));
                            break;
                    }
                }
                catch
                {
                    // 跳过无法解析的行
                }
            }

            void ConvertTick(Ma2RawLine n)
            {
                n.AbsoluteTick = ToChedTick(n.Measure, n.Position);
            }

            tapLines.ForEach(ConvertTick);
            ttpLines.ForEach(ConvertTick);
            exTapLines.ForEach(ConvertTick);
            brTapLines.ForEach(ConvertTick);
            hldLines.ForEach(ConvertTick);
            slideStartLines.ForEach(ConvertTick);

            foreach (var sl in slideSegLines)
                sl.AbsoluteTick = ToChedTick(sl.Measure, sl.Position);

            // --- 创建音符对象 ---
            var taps = new List<Tap>();
            var flicks = new List<Flick>();
            var exTaps = new List<ExTap>();
            var holds = new List<Hold>();
            var slides = new List<Slide>();

            // 1. NMTAP → Tap
            foreach (var n in tapLines)
            {
                var tap = new Tap();
                tap.Tick = n.AbsoluteTick;
                tap.SetPosition(n.LaneIndex * LaneMultiplier, NoteWidth);
                taps.Add(tap);
            }

            // 2. NMTTP → Flick
            foreach (var n in ttpLines)
            {
                var flick = new Flick();
                flick.Tick = n.AbsoluteTick;
                flick.SetPosition(n.LaneIndex * LaneMultiplier, NoteWidth);
                flicks.Add(flick);
            }

            // 3. EXTAP → ExTap
            foreach (var n in exTapLines)
            {
                var extap = new ExTap();
                extap.Tick = n.AbsoluteTick;
                extap.SetPosition(n.LaneIndex * LaneMultiplier, NoteWidth);
                // 默认方向
                extap.ExTapType = ExTapType.Up;
                exTaps.Add(extap);
            }

            // 4. BRTAP → ExTap (Break tap)
            foreach (var n in brTapLines)
            {
                var extap = new ExTap();
                extap.Tick = n.AbsoluteTick;
                extap.SetPosition(n.LaneIndex * LaneMultiplier, NoteWidth);
                extap.ExTapType = ExTapType.Center;
                exTaps.Add(extap);
            }

            // 5. NMHLD → Hold
            foreach (var n in hldLines)
            {
                var hold = new Hold();
                hold.StartTick = n.AbsoluteTick;
                hold.SetPosition(n.LaneIndex * LaneMultiplier, NoteWidth);
                // MA2 duration 是 position 单位（1=4 ticks），需 *4 转 384 TPB tick
                hold.Duration = Math.Max(1, Ma2TickToChedTick(n.Duration * 4));
                holds.Add(hold);
            }

            // 6. Slide 分组构建（NMSTR 产生的 Tap 也会被添加进 taps）
            GroupMai2Slides(slideStartLines, slideSegLines, slides, taps);

            // --- 存入 NoteCollection ---
            var notes = new NoteCollection();
            notes.Taps = taps;
            notes.Flicks = flicks;
            notes.ExTaps = exTaps;
            notes.Holds = holds;
            notes.Slides = slides;
            score.Notes = notes;

            return scoreBook;
        }

        #region Header 解析

        /// <summary>
        /// 判断是否为 MA2 header 关键字。
        /// </summary>
        private static readonly HashSet<string> HeaderKeys = new HashSet<string>
        {
            "VERSION", "FES_MODE", "BPM_DEF", "MET_DEF", "RESOLUTION", "CLK_DEF", "COMPATIBLE_CODE"
        };

        private static bool IsHeaderKey(string type) => HeaderKeys.Contains(type);

        /// <summary>
        /// 规范化谱面元素类型令牌，兼容老谱面（FES_MODE 0）的简写写法。
        /// 老谱面会省略 NM/BR/BX 前缀，只剩 3 个字母；此处为其补上 "NM" 再匹配。
        /// 老谱面中 extap 写作 xtp（即 "XTP"），故须将补前缀后的 "NMXTP" 手动映射回 "EXTAP"。
        /// 对已带前缀的标准类型及非音符类型（如 BPM/MET/header）原样返回，无需额外判定老谱面。
        /// </summary>
        private static string CanonicalizeType(string rawType)
        {
            if (rawType.Length == 3)
                rawType = "NM" + rawType;
            if (rawType == "NMXTP")
                return "EXTAP";
            return rawType;
        }

        /// <summary>
        /// 判断是否为已知的 MA2 note 类型（传入时应已规范化）。
        /// </summary>
        private static bool IsNoteType(string type)
        {
            switch (type)
            {
                case "NMTAP":
                case "NMTTP":
                case "EXTAP":
                case "BRTAP":
                case "NMHLD":
                case "NMSTR":
                case "EXSTR":
                case "NMSI_":
                case "NMSCR":
                case "NMSCL":
                case "NMSV_":
                case "NMSXL":
                case "NMSXR":
                case "NMSLL":
                case "NMSLR":
                case "NMSUL":
                case "NMSUR":
                case "BRSCL":
                case "BRSCR":
                case "BRSI_":
                case "BRSUR":
                case "CNSI_":
                case "CNSXL":
                case "CNSXR":
                case "BXSTR":
                case "NMTHO":
                case "BRSF_":
                case "BXHLD":
                case "BRHLD":
                    return true;
                default:
                    return false;
            }
        }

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

        /// <summary>
        /// 将 MA2 tick（384 TPB）转换为 Ched tick（1920 TPB）。
        /// </summary>
        private int Ma2TickToChedTick(int ma2Tick)
        {
            return (int)Math.Round(ma2Tick * (double)ChedTicksPerBeat / Ma2TicksPerBeat);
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

        private class Ma2RawLine
        {
            public string RawType { get; set; }
            public int Measure { get; set; }
            public int Position { get; set; }
            public int LaneIndex { get; set; }
            public int Width { get; set; } = NoteWidth;
            public int Duration { get; set; } // Hold 等用
            public int AbsoluteTick { get; set; }
            public string Extra1 { get; set; } // NMTTP type letter 等
        }

        /// <summary>
        /// Slide 段行数据。格式：measure, position, startLane, offset, duration, endLane
        /// 其中 offset 是起始偏移，duration 是持续时长，均为 384 TPB 下的 tick 值。
        /// </summary>
        private class Ma2SlideSegLine
        {
            public string RawType { get; set; }
            public int Measure { get; set; }
            public int Position { get; set; }
            public int StartLane { get; set; }
            public int Offset { get; set; }       // MA2 tick 值
            public int Duration { get; set; }     // MA2 tick 值
            public int EndLane { get; set; }
            public int AbsoluteTick { get; set; } // 转换后的 Ched tick
        }

        private Ma2RawLine ParseMa2RawLine(string[] parts)
        {
            var n = new Ma2RawLine();
            n.RawType = parts[0];
            n.Measure = int.Parse(parts[1]);
            n.Position = int.Parse(parts[2]);
            n.LaneIndex = int.Parse(parts[3]);
            return n;
        }

        private Ma2SlideSegLine ParseMa2SlideSegLine(string[] parts, string type)
        {
            var sl = new Ma2SlideSegLine();
            sl.RawType = type;
            sl.Measure = int.Parse(parts[1]);
            sl.Position = int.Parse(parts[2]);
            sl.StartLane = int.Parse(parts[3]);
            sl.Offset = int.Parse(parts[4]);
            sl.Duration = int.Parse(parts[5]);
            sl.EndLane = int.Parse(parts[6]);
            return sl;
        }

        #endregion

        #region Slide 分组

        /// <summary>
        /// 将 MA2 的 Slide 起点行（NMSTR/EXSTR）和 Slide 段行（NMSI_/NMSCR 等）分组为 Slide 对象。
        /// 
        /// 匹配规则：段行的 (measure, position, startLane) 与起点行的 (measure, position, lane) 匹配。
        /// 若同一位置有多个段行（如 NMSUL+NMSUR），则为每个段行创建一个 Slide。
        /// 未匹配起点行的段行（如 CNSI_）创建自包含的 Slide。
        /// 
        /// MA2 的 offset 和 duration 是 position 单位（1=4 ticks），需先 *4 再转 Ched tick。
        /// 对于有 NMSTR 起点的首个 segment：先在原地出一个 Tap，Slide 在 offset*4 时间后开始，
        /// StepTap 的 TickOffset = ChedTick(duration * 4)。
        /// </summary>
        private void GroupMai2Slides(
            List<Ma2RawLine> slideStartLines,
            List<Ma2SlideSegLine> slideSegLines,
            List<Slide> slides,
            List<Tap> taps)
        {
            if (slideSegLines.Count == 0) return;

            // 构建起点查找表：key = (measure, position, lane) → Queue of NMSTR RawLines
            // 使用 Queue 以支持同一位置多个 Slide（NMSUL+NMSUR 并行）
            var pendingStarts = new Dictionary<Tuple<int, int, int>, Queue<Ma2RawLine>>();

            foreach (var start in slideStartLines)
            {
                var key = Tuple.Create(start.Measure, start.Position, start.LaneIndex);
                if (!pendingStarts.ContainsKey(key))
                    pendingStarts[key] = new Queue<Ma2RawLine>();
                pendingStarts[key].Enqueue(start);
            }

            // 处理每个段行
            foreach (var seg in slideSegLines)
            {
                var key = Tuple.Create(seg.Measure, seg.Position, seg.StartLane);

                // MA2 offset/duration 是 position 单位，*4 转为 384 TPB tick
                int offsetMa2Ticks = seg.Offset * 4;
                int durationMa2Ticks = seg.Duration * 4;
                int chedOffsetTicks = Ma2TickToChedTick(offsetMa2Ticks);
                int chedDurationTicks = Ma2TickToChedTick(durationMa2Ticks);
                if (chedDurationTicks < 1) chedDurationTicks = 1;

                int laneIndexOffset = (seg.EndLane - seg.StartLane) * LaneMultiplier;

                Slide slide;
                if (pendingStarts.ContainsKey(key) && pendingStarts[key].Count > 0)
                {
                    // ---- 匹配到 NMSTR 起点 ----
                    var startLine = pendingStarts[key].Dequeue();

                    // 在 NMSTR 位置创建一个 Tap
                    var tap = new Tap();
                    tap.Tick = startLine.AbsoluteTick;
                    tap.SetPosition(startLine.LaneIndex * LaneMultiplier, NoteWidth);
                    taps.Add(tap);

                    // 创建 Slide，起点在 NMSTR 位置 + offset*4 时间后
                    slide = new Slide();
                    slide.StartTick = startLine.AbsoluteTick + chedOffsetTicks;
                    slide.StartLaneIndex = startLine.LaneIndex * LaneMultiplier;
                    slide.StartWidth = NoteWidth;
                    slide.IsExStart = (startLine.RawType == "EXSTR");
                    slide.IsFitCurve = false;
                }
                else
                {
                    // ---- 无匹配起点（如 CNSI_/CNSXL/CNSXR 连接段）→ 自包含 Slide，无需额外 Tap ----
                    slide = new Slide();
                    slide.StartTick = seg.AbsoluteTick + chedOffsetTicks;
                    slide.StartLaneIndex = seg.StartLane * LaneMultiplier;
                    slide.StartWidth = NoteWidth;
                    slide.IsExStart = false;
                    slide.IsFitCurve = false;
                }

                // 创建 StepTap
                try
                {
                    if (chedDurationTicks < 1) chedDurationTicks = 1;

                    var stepTap = new Slide.StepTap(slide);
                    stepTap.TickOffset = chedDurationTicks;
                    stepTap.SetPosition(laneIndexOffset, 0);
                    stepTap.IsVisible = true; // 用户要求所有 StepTap 可见
                    stepTap.IsCurve = false;
                    slide.StepNotes.Add(stepTap);
                }
                catch
                {
                    // 跳过无效段，添加一个最小 StepTap 确保 Slide 有效
                    try
                    {
                        var fallback = new Slide.StepTap(slide);
                        fallback.TickOffset = 1;
                        fallback.SetPosition(0, 0);
                        fallback.IsVisible = true;
                        fallback.IsCurve = false;
                        slide.StepNotes.Add(fallback);
                    }
                    catch { }
                }

                slides.Add(slide);
            }

            // 处理未匹配的起点行（有起点无段行 → 添加一个最小 Slide）
            foreach (var kv in pendingStarts)
            {
                while (kv.Value.Count > 0)
                {
                    var orphanStart = kv.Value.Dequeue();

                    // 未匹配段行的 NMSTR 也出 Tap
                    var tap = new Tap();
                    tap.Tick = orphanStart.AbsoluteTick;
                    tap.SetPosition(orphanStart.LaneIndex * LaneMultiplier, NoteWidth);
                    taps.Add(tap);

                    var orphanSlide = new Slide();
                    orphanSlide.StartTick = orphanStart.AbsoluteTick;
                    orphanSlide.StartLaneIndex = orphanStart.LaneIndex * LaneMultiplier;
                    orphanSlide.StartWidth = NoteWidth;
                    orphanSlide.IsExStart = (orphanStart.RawType == "EXSTR");
                    orphanSlide.IsFitCurve = false;
                    try
                    {
                        var minTap = new Slide.StepTap(orphanSlide);
                        minTap.TickOffset = 1;
                        minTap.SetPosition(0, 0);
                        minTap.IsVisible = true;
                        minTap.IsCurve = false;
                        orphanSlide.StepNotes.Add(minTap);
                    }
                    catch { }
                    slides.Add(orphanSlide);
                }
            }
        }

        #endregion
    }
}
