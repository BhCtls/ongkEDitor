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
    /// UGC 格式导入器。
    /// 将 .ugc 文件解析为 Ched 的 ScoreBook。
    /// </summary>
    public class UgcImporter
    {
        /// <summary>
        /// UGC 固定分辨率。
        /// </summary>
        private const int UgcTicksPerBeat = 480;

        /// <summary>
        /// 从 UGC 文本流导入谱面。
        /// </summary>
        public ScoreBook Import(Stream stream)
        {
            var lines = new List<string>();
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length > 0) lines.Add(line);
                }
            }

            var scoreBook = new ScoreBook();
            var score = scoreBook.Score;
            score.TicksPerBeat = UgcTicksPerBeat;

            // 解析头部
            var header = new Dictionary<string, string>();
            var dataLines = new List<string>();
            bool inHead = true;
            foreach (var l in lines)
            {
                if (inHead)
                {
                    if (l.Equals("@ENDHEAD", StringComparison.OrdinalIgnoreCase))
                    {
                        inHead = false;
                        continue;
                    }
                    if (l.StartsWith("@"))
                    {
                        int tabIdx = l.IndexOf('\t');
                        if (tabIdx >= 0)
                        {
                            string key = l.Substring(0, tabIdx).Trim();
                            string val = l.Substring(tabIdx + 1).Trim();
                            header[key.ToUpperInvariant()] = val;
                        }
                        continue;
                    }
                    // 不以下划线或@开头的行是注释或其他格式标记，跳过
                    if (l.StartsWith("`") || l.StartsWith("_") || l.StartsWith("#") || l.StartsWith("//") || l.StartsWith("'"))
                    {
                        continue;
                    }
                    // 如果头部结束标记缺失，第一次遇到非@行即为数据
                    inHead = false;
                }
                dataLines.Add(l);
            }

            // 设置元数据
            if (header.TryGetValue("@TITLE", out string title)) scoreBook.Title = title;
            if (header.TryGetValue("@ARTIST", out string artist)) scoreBook.ArtistName = artist;
            if (header.TryGetValue("@DESIGN", out string designer)) scoreBook.NotesDesignerName = designer;

            // @BGMOFS {offset:0.00000} → 保存为音源延迟(秒)，供 UGC 导出时原样带回
            if (header.TryGetValue("@BGMOFS", out string bgmOfs) &&
                double.TryParse(bgmOfs, NumberStyles.Float, CultureInfo.InvariantCulture, out double bgmOffset))
            {
                scoreBook.ExportArgs[Exporter.UgcExporter.BgmOffsetExportArgKey] =
                    bgmOffset.ToString(CultureInfo.InvariantCulture);
            }

            // 解析头部中的 @BEAT 事件构建拍号分段
            var metEvents = new List<MetronomeEntry>();
            var bpmEvents = new List<BpmEntry>();
            var tilEvents = new List<TilEntry>();

            // @BEAT {measure} {numerator} {denominator}
            foreach (var kv in header)
            {
                if (kv.Key == "@BEAT")
                {
                    var parts = kv.Value.Split(new[] { '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3 &&
                        int.TryParse(parts[0], out int beatMeasure) &&
                        int.TryParse(parts[1], out int num) &&
                        int.TryParse(parts[2], out int den))
                    {
                        metEvents.Add(new MetronomeEntry { Measure = beatMeasure, Numerator = num, Denominator = den });
                    }
                }
            }

            // @BPM {measure}'{tick} {bpm:0.00000}
            foreach (var kv in header)
            {
                if (kv.Key == "@BPM")
                {
                    var parts = kv.Value.Split(new[] { '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 &&
                        TryParseMeasureTick(parts[0], out int bpmMeasure, out int bpmTickInMeasure) &&
                        double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm))
                    {
                        bpmEvents.Add(new BpmEntry { Measure = bpmMeasure, TickInMeasure = bpmTickInMeasure, Bpm = bpm });
                    }
                }
            }

            // @TIL {0} {measure}'{tick} {speed:0.00000}
            foreach (var kv in header)
            {
                if (kv.Key == "@TIL")
                {
                    var parts = kv.Value.Split(new[] { '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3 &&
                        TryParseMeasureTick(parts[1], out int tilMeasure, out int tilTickInMeasure) &&
                        double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double speed))
                    {
                        tilEvents.Add(new TilEntry { Measure = tilMeasure, TickInMeasure = tilTickInMeasure, Speed = speed });
                    }
                }
            }

            // 构建测量→tick 转换表
            var measureMap = BuildMeasureMap(metEvents);

            // 将事件转换为 tick
            foreach (var e in metEvents.OrderBy(e => e.Measure))
            {
                int tick = MeasureToTick(measureMap, e.Measure, 0);
                if (tick >= 0)
                {
                    score.Events.TimeSignatureChangeEvents.Add(new TimeSignatureChangeEvent
                    {
                        Tick = tick,
                        Numerator = e.Numerator,
                        DenominatorExponent = GetDenominatorExponent(e.Denominator)
                    });
                }
            }

            foreach (var e in bpmEvents.OrderBy(e => e.Measure).ThenBy(e => e.TickInMeasure))
            {
                int tick = MeasureToTick(measureMap, e.Measure, e.TickInMeasure);
                if (tick >= 0)
                {
                    score.Events.BpmChangeEvents.Add(new BpmChangeEvent
                    {
                        Tick = tick,
                        Bpm = (float)e.Bpm
                    });
                }
            }

            foreach (var e in tilEvents.OrderBy(e => e.Measure).ThenBy(e => e.TickInMeasure))
            {
                int tick = MeasureToTick(measureMap, e.Measure, e.TickInMeasure);
                if (tick >= 0)
                {
                    score.Events.HighSpeedChangeEvents.Add(new HighSpeedChangeEvent
                    {
                        Tick = tick,
                        SpeedRatio = (decimal)e.Speed
                    });
                }
            }

            // 如果没有 BPM 事件，默认 120
            if (score.Events.BpmChangeEvents.Count == 0)
                score.Events.BpmChangeEvents.Add(new BpmChangeEvent { Tick = 0, Bpm = 120 });

            // 如果没有拍号事件，默认 4/4
            if (score.Events.TimeSignatureChangeEvents.Count == 0)
                score.Events.TimeSignatureChangeEvents.Add(new TimeSignatureChangeEvent { Tick = 0, Numerator = 4, DenominatorExponent = 2 });

            // 解析数据行
            var noteDataLines = new List<NoteDataLine>();
            int lineIndex = 0;
            foreach (var dl in dataLines)
            {
                var nd = ParseNoteDataLine(dl);
                if (nd != null)
                {
                    nd.OriginalIndex = lineIndex;
                    noteDataLines.Add(nd);
                }
                lineIndex++;
            }

            // 先计算每个头部行对应的 tick（中继行使用相对偏移，稍后基于头部计算）
            foreach (var nd in noteDataLines)
            {
                if (nd.IsHead)
                {
                    nd.AbsoluteTick = MeasureToTick(measureMap, nd.Measure, nd.TickInMeasure);
                }
            }

            // 第一遍：收集初始音符
            // 所有带 '（节拍指示符，非 > 偏移指示符）的行是音符头部
            var headLines = noteDataLines.Where(n => n.IsHead).ToList();

            // 构建音符
            var taps = new List<Tap>();
            var exTaps = new List<ExTap>();
            var flicks = new List<Flick>();
            var holds = new List<Hold>();
            var slides = new List<Slide>();
            var airs = new List<Air>();
            var airActions = new List<AirAction>();
            var crushes = new List<Crush>();
            var airSlides = new List<AirSlide>();

            // 记录未绑定的 Air 行，第二次匹配
            var unboundAirLines = new List<NoteDataLine>();
            // 需要延迟到 Slide relay 绑定后创建的 AirAction/AirSlide
            var deferredAirActionLines = new List<NoteDataLine>();
            var deferredAirSlideLines = new List<NoteDataLine>();
            // 记录 Slide relay 行，按所属 slide 分组
            var slideRelays = new Dictionary<object, List<NoteDataLine>>(); // key = slide instance
            // 记录 Hold end 行
            var holdEnds = new Dictionary<Hold, int>(); // hold → duration
            // 记录 AirSlide relay 行
            var airSlideRelays = new Dictionary<AirSlide, List<NoteDataLine>>();
            // 记录 Crush end relay
            var crushEndRelays = new Dictionary<CrushLane, NoteDataLine>();

            // 按 tick 顺序处理（稳定排序）
            var sortedHeads = headLines.OrderBy(n => n.AbsoluteTick).ThenBy(n => n.OriginalIndex).ToList();

            foreach (var nd in sortedHeads)
            {
                string type = nd.NoteType;
                int tick = nd.AbsoluteTick;

                if (type == "t") // Tap
                {
                    // 格式: :t{LL}{WW}
                    int lane = DecodeLane(nd.Params1);
                    int width = DecodeWidth(nd.Params2);
                    var tap = new Tap();
                    tap.Tick = tick;
                    tap.SetPosition(lane, width);
                    taps.Add(tap);
                }
                else if (type == "x") // ExTap 或 ExTap 起始的 Slide
                {
                    // 格式: :x{LL}{WW}U
                    int lane = DecodeLane(nd.Params1);
                    int width = DecodeWidth(nd.Params2);
                    // Check if this is followed by relay lines (thus a Slide with ExTap start)
                    bool hasRelay = GetFollowingRelayLines(noteDataLines, nd).Count > 0;
                    if (hasRelay)
                    {
                        var slide = new Slide();
                        slide.StartTick = tick;
                        slide.StartLaneIndex = lane;
                        slide.StartWidth = width;
                        slide.IsExStart = true;
                        slides.Add(slide);
                        slideRelays[slide] = GetFollowingRelayLines(noteDataLines, nd);
                    }
                    else
                    {
                        var extap = new ExTap();
                        extap.Tick = tick;
                        extap.SetPosition(lane, width);
                        exTaps.Add(extap);
                    }
                }
                else if (type == "f") // Flick
                {
                    // 格式: :f{LL}{WW}A
                    int lane = DecodeLane(nd.Params1);
                    int width = DecodeWidth(nd.Params2);
                    var flick = new Flick();
                    flick.Tick = tick;
                    flick.SetPosition(lane, width);
                    flicks.Add(flick);
                }
                else if (type == "h") // Hold
                {
                    // 格式: :h{LL}{WW} 或 :h{LL}{WW}U (EX Hold)
                    int lane = DecodeLane(nd.Params1);
                    int width = DecodeWidth(nd.Params2);
                    var hold = new Hold();
                    hold.StartTick = tick;
                    hold.SetPosition(lane, width);
                    hold.IsExStart = nd.IsEx;
                    // 需要找结束标记
                    holds.Add(hold);
                    // 记录 hold 结束标记
                    var endLine = GetEndLine(noteDataLines, nd);
                    if (endLine != null)
                    {
                        holdEnds[hold] = endLine.RelayOffset;
                    }
                }
                else if (type == "s" && !nd.HasHeight) // Slide (不包含高度的是 Slide)
                {
                    // 格式: :s{LL}{WW} 或 :s{LL}{WW}U (EX Slide)
                    int lane = DecodeLane(nd.Params1);
                    int width = DecodeWidth(nd.Params2);
                    var slide = new Slide();
                    slide.StartTick = tick;
                    slide.StartLaneIndex = lane;
                    slide.StartWidth = width;
                    slide.IsExStart = nd.IsEx;
                    slides.Add(slide);
                    slideRelays[slide] = GetFollowingRelayLines(noteDataLines, nd);
                }
                else if (type == "H") // AirAction
                {
                    // 格式: :H{LL}{WW}N
                    deferredAirActionLines.Add(nd);
                }
                else if (type == "a") // Air
                {
                    // 格式: :a{LL}{WW}A???N
                    unboundAirLines.Add(nd);
                }
                else if (type == "C") // Crush
                {
                    // 格式: :C{LL}{WW}{HH}{CC},{TT}
                    int lane = DecodeLane(nd.Params1);
                    int width = DecodeWidth(nd.Params2);
                    int height = DecodeHeight(nd.Params3);
                    int quantize = nd.QuantizeTick;
                    float startHeight = height / 16.0f;

                    var crushLane = new CrushLane();
                    crushLane.StartTick = tick;
                    crushLane.StartLaneIndex = lane;
                    crushLane.StartWidth = width;
                    crushLane.StartHeight = startHeight;
                    crushLane.EndTick = tick;
                    crushLane.EndLaneIndex = lane;
                    crushLane.EndWidth = width;
                    crushLane.EndHeight = startHeight;

                    // 设置颜色（UGC Crush 颜色码：单个 hex 字符 0-9, A-F, Z）
                    if (!string.IsNullOrEmpty(nd.Params4))
                    {
                        var crushColor = LaneColorHelper.FromUgcHex(nd.Params4[0]);
                        LaneColorHelper.SetNoteColor(crushLane, crushColor);
                    }

                    var crush = new Crush();
                    crush.QuantizeTick = quantize;
                    crush.CrushLanes.Add(crushLane);
                    crushes.Add(crush);

                    // 检查是否有结束中继点
                    var endRelay = GetCrushEndRelay(noteDataLines, nd);
                    if (endRelay != null)
                    {
                        crushEndRelays[crushLane] = endRelay;
                    }
                }
                else if (type == "S") // AirSlide
                {
                    deferredAirSlideLines.Add(nd);
                }
            }

            // 第二遍：绑定 Slide 中继点（必须先于 Air 绑定，因为 Slide 终点 StepTap 需要先创建）
            foreach (var slide in slides)
            {
                if (!slideRelays.TryGetValue(slide, out var relayLines)) continue;
                foreach (var rl in relayLines)
                {
                    int offset = rl.RelayOffset;
                    if (offset <= 0) continue;

                    int relayLane = DecodeLane(rl.Params1);
                    int relayWidth = DecodeWidth(rl.Params2);

                    var relType = rl.RelayType;
                    bool isVisible = (relType == "s");
                    bool isCurve = false;

                    int lo = relayLane - slide.StartLaneIndex;
                    int wc = relayWidth - slide.StartWidth;

                    var stepTap = new Slide.StepTap(slide);
                    try
                    {
                        stepTap.SetPosition(lo, wc);
                        stepTap.TickOffset = offset;
                        stepTap.IsVisible = isVisible;
                        stepTap.IsCurve = isCurve;
                        slide.StepNotes.Add(stepTap);
                    }
                    catch
                    {
                        // 无效中继点，跳过
                    }
                }
            }

            // 设置 Hold 时长（必须在绑定 AirAction/AirSlide/Air 之前完成，
            // 因为 Hold.EndNote 的位置依赖 Duration，否则终点上的 Air/AirAction 无法匹配父音符）
            foreach (var hold in holds)
            {
                if (holdEnds.TryGetValue(hold, out int duration))
                {
                    hold.Duration = Math.Max(1, duration);
                }
            }

            // 第三遍：处理延后的 AirAction 和 AirSlide（此时 Slide StepTap 与 Hold 时长均已就绪）
            // 辅助函数：从所有音符中按 (tick, lane, width) 查找 IAirable 父音符
            IAirable FindParentNoteAll(int tick, int lane, int width)
            {
                // 检查 Tap
                var tap = taps.FirstOrDefault(t => t.Tick == tick && t.LaneIndex == lane && t.Width == width);
                if (tap != null) return tap;
                // 检查 ExTap
                var extap = exTaps.FirstOrDefault(t => t.Tick == tick && t.LaneIndex == lane && t.Width == width);
                if (extap != null) return extap;
                // 检查 Flick
                var flick = flicks.FirstOrDefault(t => t.Tick == tick && t.LaneIndex == lane && t.Width == width);
                if (flick != null) return flick;
                // 检查 Slide.StartNote
                var slide = slides.FirstOrDefault(s => s.StartTick == tick && s.StartLaneIndex == lane && s.StartWidth == width);
                if (slide != null) return slide.StartNote;
                // 检查 Slide.StepTap（所有中继点）
                var step = slides.SelectMany(s => s.StepNotes).FirstOrDefault(st => st.Tick == tick && st.LaneIndex == lane && st.Width == width);
                if (step != null) return step;
                // 检查 Hold.EndNote
                var hold = holds.FirstOrDefault(h => h.EndNote.Tick == tick && h.EndNote.LaneIndex == lane && h.EndNote.Width == width);
                if (hold != null) return hold.EndNote;
                return null;
            }

            // 处理延迟的 AirAction
            foreach (var nd in deferredAirActionLines)
            {
                int tick = nd.AbsoluteTick;
                int lane = DecodeLane(nd.Params1);
                int width = DecodeWidth(nd.Params2);
                var parentNote = FindParentNoteAll(tick, lane, width);
                if (parentNote != null)
                {
                    var action = new AirAction(parentNote);
                    airActions.Add(action);
                    // AirAction 的每个无参数 >s 都是节点，偏移均相对于头部。
                    int headIndex = noteDataLines.IndexOf(nd);
                    foreach (var relay in noteDataLines.Skip(headIndex + 1).TakeWhile(line => !line.IsHead))
                    {
                        if (relay.RelayType != "s" || !string.IsNullOrEmpty(relay.Params1)) break;
                        action.ActionNotes.Add(new AirAction.ActionNote(action) { Offset = relay.RelayOffset });
                    }
                }
            }

            // 处理延迟的 AirSlide
            foreach (var nd in deferredAirSlideLines)
            {
                int tick = nd.AbsoluteTick;
                int lane = DecodeLane(nd.Params1);
                int width = DecodeWidth(nd.Params2);
                int height = DecodeHeight(nd.Params3);
                float startHeight = height / 16.0f;
                var parentNote = FindParentNoteAll(tick, lane, width);
                var airSlide = new AirSlide(parentNote);
                airSlide.StartTick = tick;
                airSlide.StartHeight = startHeight;
                if (parentNote == null)
                {
                    airSlide.StartLaneIndex = lane;
                    airSlide.StartWidth = width;
                }
                airSlides.Add(airSlide);
                // 收集 AirSlide 中继点
                var relayLines = GetFollowingRelayLines(noteDataLines, nd);
                airSlideRelays[airSlide] = relayLines;
            }

            // 第四遍：绑定 Air 到父音符 + 绑定 Hold 时长
            // 构建所有 IAirable 父音符的查找表（按 tick + lane + width 精确匹配）
            var allAirables = new List<IAirable>();
            allAirables.AddRange(taps);
            allAirables.AddRange(exTaps);
            allAirables.AddRange(flicks);
            allAirables.AddRange(slides.Select(s => s.StartNote));
            // 加入所有 Slide 的 StepTap（终点可以绑 Air）
            foreach (var slide in slides)
            {
                foreach (var step in slide.StepNotes)
                {
                    if (!allAirables.Any(p => p.Tick == step.Tick && p.LaneIndex == step.LaneIndex && p.Width == step.Width))
                        allAirables.Add(step);
                }
            }
            // 加入 Hold.EndNote（终点可以绑 Air）
            foreach (var hold in holds)
            {
                if (!allAirables.Any(p => p.Tick == hold.EndNote.Tick && p.LaneIndex == hold.EndNote.LaneIndex && p.Width == hold.EndNote.Width))
                    allAirables.Add(hold.EndNote);
            }

            foreach (var nd in unboundAirLines)
            {
                int airTick = nd.AbsoluteTick;
                int airLane = DecodeLane(nd.Params1);
                int airWidth = DecodeWidth(nd.Params2);
                var matched = allAirables.FirstOrDefault(p =>
                    p.Tick == airTick && p.LaneIndex == airLane && p.Width == airWidth);
                if (matched != null)
                {
                    var air = new Air(matched);
                    air.VerticalDirection = nd.AirVertical;
                    air.HorizontalDirection = nd.AirHorizontal;
                    airs.Add(air);
                }
            }

            // 第六遍：设置 AirSlide 中继点
            foreach (var airSlide in airSlides)
            {
                if (!airSlideRelays.TryGetValue(airSlide, out var relayLines)) continue;
                foreach (var rl in relayLines)
                {
                    int offset = rl.RelayOffset;
                    if (offset <= 0) continue;
                    int absTick = airSlide.StartTick + offset;

                    int relayLane = DecodeLane(rl.Params1);
                    int relayWidth = DecodeWidth(rl.Params2);
                    int relayHeightCode = 10; // 默认 1.0
                    if (!string.IsNullOrEmpty(rl.Params3) && rl.Params3.Length >= 2)
                    {
                        relayHeightCode = DecodeHeight(rl.Params3);
                    }
                    float relayHeight = relayHeightCode / 16.0f;

                    var note = new AirSlideNote();
                    note.Tick = absTick;
                    note.LaneIndex = relayLane;
                    note.Width = relayWidth;
                    note.Height = relayHeight;
                    note.Visible = (rl.RelayType == "s");

                    airSlide.AirSlideNotes.Add(note);
                }
            }

            // 第七遍：设置 Crush 结束点
            foreach (var kv in crushEndRelays)
            {
                var crushLane = kv.Key;
                var relayLine = kv.Value;
                int endTick = crushLane.StartTick + relayLine.RelayOffset;
                int endLane = DecodeLane(relayLine.Params1);
                int endWidth = DecodeWidth(relayLine.Params2);
                int endHeightCode = DecodeHeight(relayLine.Params3);
                float endHeight = DecodeHeight(relayLine.Params3) / 16.0f;

                crushLane.EndTick = endTick;
                crushLane.EndLaneIndex = endLane;
                crushLane.EndWidth = endWidth;
                crushLane.EndHeight = endHeight;
            }

            // 重生成 CrushNotes
            foreach (var crush in crushes)
            {
                crush.RegenerateNotes();
            }

            // 将所有音符放入 NoteCollection
            var notes = new NoteCollection();
            notes.Taps = taps;
            notes.ExTaps = exTaps;
            notes.Holds = holds;
            notes.Slides = slides;
            notes.Flicks = flicks;
            notes.Airs = airs;
            notes.AirActions = airActions;
            notes.Crushes = crushes;
            notes.AirSlides = airSlides;
            score.Notes = notes;

            return scoreBook;
        }

        #region UGC 行解析

        private class NoteDataLine
        {
            public int OriginalIndex { get; set; }
            public string RawLine { get; set; }
            public int Measure { get; set; }
            public int TickInMeasure { get; set; }
            public bool IsHead { get; set; } // true if has ' (apostrophe), false if has > (relay)
            public string NoteType { get; set; } // t, x, f, h, s, H, a, C, S, etc.
            public string Params1 { get; set; } // lane/height 等
            public string Params2 { get; set; } // width/color 等
            public string Params3 { get; set; } // height (for Crush, AirSlide)
            public string Params4 { get; set; } // color code (for Crush, 1 hex char)
            public int QuantizeTick { get; set; } // for Crush
            public bool HasHeight { get; set; } // true if note type includes height
            public bool IsEx { get; set; } // true if head line has trailing 'U' (EX Slide / EX Hold)
            public int RelayOffset { get; set; } // for relay lines (> 格式)
            public string RelayType { get; set; } // s or c (for relay lines)
            public VerticalAirDirection AirVertical { get; set; }
            public HorizontalAirDirection AirHorizontal { get; set; }
            public int AbsoluteTick { get; set; } // 计算后填充
        }

        // Crush 头部: :C{LL}{WW}{HH}{CC},{TT}，其中 LL/WW/CC 各 1 字符，HH 为 2 字符（base-36 高度码）。
        // 必须使用固定宽度，否则贪心匹配会把 LL/WW/HH/CC 相互吞并导致宽度/高度解析错误。
        private static readonly Regex HeadCrushRegex = new Regex(@"^#(\d+)'(\d+):C([0-9a-zA-Z])([0-9a-zA-Z])([0-9a-zA-Z]{2})([0-9a-zA-Z]),(\d+)$");

        private NoteDataLine ParseNoteDataLine(string line)
        {
            // Head lines with : (apostrophe format)
            // Try Crush first (has most params)
            var m = HeadCrushRegex.Match(line);
            if (m.Success)
            {
                return new NoteDataLine
                {
                    RawLine = line,
                    Measure = int.Parse(m.Groups[1].Value),
                    TickInMeasure = int.Parse(m.Groups[2].Value),
                    IsHead = true,
                    NoteType = "C",
                    Params1 = m.Groups[3].Value, // LL (lane)
                    Params2 = m.Groups[4].Value, // WW (width)
                    Params3 = m.Groups[5].Value, // HH (height)
                    Params4 = m.Groups[6].Value, // CC (color code, 1 hex char)
                    QuantizeTick = int.Parse(m.Groups[7].Value),
                    HasHeight = true
                };
            }

            // AirSlide : S{LL}{WW}{HH}N (LL=1char hex, WW=1char, HH=2chars height)
            m = Regex.Match(line, @"^#(\d+)'(\d+):S([0-9a-zA-Z])([0-9a-zA-Z])([0-9a-zA-Z]{2})N");
            if (m.Success)
            {
                return new NoteDataLine
                {
                    RawLine = line,
                    Measure = int.Parse(m.Groups[1].Value),
                    TickInMeasure = int.Parse(m.Groups[2].Value),
                    IsHead = true,
                    NoteType = "S",
                    Params1 = m.Groups[3].Value,
                    Params2 = m.Groups[4].Value,
                    Params3 = m.Groups[5].Value,
                    HasHeight = true
                };
            }

            // AirAction : H{LL}{WW}N (LL=1char hex, WW=1char)
            m = Regex.Match(line, @"^#(\d+)'(\d+):H([0-9a-zA-Z])([0-9a-zA-Z])N");
            if (m.Success)
            {
                return new NoteDataLine
                {
                    RawLine = line,
                    Measure = int.Parse(m.Groups[1].Value),
                    TickInMeasure = int.Parse(m.Groups[2].Value),
                    IsHead = true,
                    NoteType = "H",
                    Params1 = m.Groups[3].Value,
                    Params2 = m.Groups[4].Value,
                };
            }

            // Air : a{LL}{WW}[D/U][C/L/R]N
            m = Regex.Match(line, @"^#(\d+)'(\d+):a([0-9a-zA-Z]+)([0-9a-zA-Z]+)([UD])([CLR])N");
            if (m.Success)
            {
                string vertStr = m.Groups[5].Value;
                string horizStr = m.Groups[6].Value;
                return new NoteDataLine
                {
                    RawLine = line,
                    Measure = int.Parse(m.Groups[1].Value),
                    TickInMeasure = int.Parse(m.Groups[2].Value),
                    IsHead = true,
                    NoteType = "a",
                    Params1 = m.Groups[3].Value,
                    Params2 = m.Groups[4].Value,
                    AirVertical = vertStr == "U" ? VerticalAirDirection.Up : VerticalAirDirection.Down,
                    AirHorizontal = horizStr == "C" ? HorizontalAirDirection.Center :
                                     horizStr == "L" ? HorizontalAirDirection.Left :
                                     HorizontalAirDirection.Right
                };
            }

            // Other head lines: t, x, f, h, s (LL=1char hex, WW=1char)
            // 可选尾部 'U'：ExTap(:x..U)、EX Slide(:s..U)、EX Hold(:h..U) 的 EX 标记
            m = Regex.Match(line, @"^#(\d+)'(\d+):([txfhs])([0-9a-zA-Z])([0-9a-zA-Z])(U?)");
            if (m.Success)
            {
                string type = m.Groups[3].Value;
                string lane = m.Groups[4].Value;
                string width = m.Groups[5].Value;
                bool isEx = m.Groups[6].Success;
                return new NoteDataLine
                {
                    RawLine = line,
                    Measure = int.Parse(m.Groups[1].Value),
                    TickInMeasure = int.Parse(m.Groups[2].Value),
                    IsHead = true,
                    NoteType = type,
                    Params1 = lane,   // lane (1 char)
                    Params2 = width,  // width (1 char)
                    IsEx = isEx,
                };
            }

            // Relay lines: #{offset}>{type}{params} (params can be empty for end markers like #1920>s)
            m = Regex.Match(line, @"^#(\d+)>([a-zA-Z])([0-9a-zA-Z]*)$");
            if (m.Success)
            {
                int offset = int.Parse(m.Groups[1].Value);
                string rtype = m.Groups[2].Value;
                string prms = m.Groups[3].Value;
                // 解析参数
                string p1 = "", p2 = "", p3 = "";
                if (rtype == "s" || rtype == "c")
                {
                    if (prms.Length >= 2)
                    {
                        p1 = prms.Substring(0, 1); // lane
                        p2 = prms.Substring(1, 1); // width
                        if (prms.Length >= 3) p3 = prms.Substring(2); // height (for Crush end relay)
                    }
                }
                return new NoteDataLine
                {
                    RawLine = line,
                    IsHead = false,
                    NoteType = rtype,
                    Params1 = p1,
                    Params2 = p2,
                    Params3 = p3,
                    RelayOffset = offset,
                    RelayType = rtype
                };
            }

            return null;
        }

        private bool TryParseMeasureTick(string s, out int measure, out int tickInMeasure)
        {
            measure = 0;
            tickInMeasure = 0;
            var parts = s.Split('\'');
            if (parts.Length != 2) return false;
            return int.TryParse(parts[0], out measure) && int.TryParse(parts[1], out tickInMeasure);
        }

        #endregion

        #region 编码/解码

        private int DecodeLane(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            return Convert.ToInt32(s[0].ToString(), 16);
        }

        private int DecodeWidth(string s)
        {
            if (string.IsNullOrEmpty(s)) return 1;
            char c = s[0];
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'A' && c <= 'G') return c - 'A' + 10;
            if (c >= 'a' && c <= 'g') return c - 'a' + 10;
            return 1;
        }

        private int DecodeHeight(string s)
        {
            // 两个字符：第一个 0-A (0~10)，第二个 0-Z (0~35)
            if (string.IsNullOrEmpty(s) || s.Length < 2) return 10; // 默认 1.0
            int CharValue(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'A' && c <= 'Z') return c - 'A' + 10;
                if (c >= 'a' && c <= 'z') return c - 'a' + 10;
                return 0;
            }
            int first = CharValue(s[0]);
            int second = CharValue(s[1]);
            return first * 36 + second;
        }

        /// <summary>
        /// 解码 UGC Crush 颜色码（单个 hex 字符 0-9, A-F）。
        /// 0=默认紫, 1=红, 2=橙, 3=黄, 4=草绿, 5=绿, 6=天蓝, 7=浅天蓝, 8=钴蓝, 9=蓝, A=紫罗兰, B=紫, C=粉, D=白, E=黑, Z=透明
        /// 已迁移至 LaneColorHelper.FromUgcHex()。
        /// </summary>
        [Obsolete("Use LaneColorHelper.FromUgcHex() instead.")]
        private Color? DecodeCrushColor(char colorCode)
        {
            return LaneColorHelper.FromUgcHex(colorCode);
        }

        #endregion

        #region 拍号/Measure 计算

        private class MeasureMapEntry
        {
            public int Measure { get; set; }
            public int StartTick { get; set; }
            public int TicksPerMeasure { get; set; }
        }

        /// <summary>
        /// 从 @BEAT 事件构建测量→tick 映射。
        /// </summary>
        private List<MeasureMapEntry> BuildMeasureMap(List<MetronomeEntry> metEvents)
        {
            var sorted = metEvents.OrderBy(e => e.Measure).ToList();
            var map = new List<MeasureMapEntry>();
            int currentTick = 0;
            int lastMeasure = 0;
            int lastTicksPerMeasure = 4 * UgcTicksPerBeat; // 默认 4/4

            foreach (var e in sorted)
            {
                // 填充从 lastMeasure 到 e.Measure 之间的 gap
                if (e.Measure > lastMeasure)
                {
                    int measureGap = e.Measure - lastMeasure;
                    currentTick += measureGap * lastTicksPerMeasure;
                }
                int num = e.Numerator;
                int den = e.Denominator;
                int ticksPerMeasure = UgcTicksPerBeat * num * 4 / den;

                map.Add(new MeasureMapEntry
                {
                    Measure = e.Measure,
                    StartTick = currentTick,
                    TicksPerMeasure = ticksPerMeasure
                });

                lastMeasure = e.Measure + 1; // 当前测量占用的下一个
                lastTicksPerMeasure = ticksPerMeasure;
                currentTick += ticksPerMeasure;
            }

            // 如果没有 @BEAT 事件，添加默认
            if (map.Count == 0)
            {
                map.Add(new MeasureMapEntry
                {
                    Measure = 0,
                    StartTick = 0,
                    TicksPerMeasure = 4 * UgcTicksPerBeat
                });
            }

            return map;
        }

        /// <summary>
        /// 将 (measure, tickInMeasure) 转换为绝对 tick。
        /// </summary>
        private int MeasureToTick(List<MeasureMapEntry> map, int measure, int tickInMeasure)
        {
            // 找到 measure 对应的段
            var entry = map.LastOrDefault(e => e.Measure <= measure);
            if (entry == null)
            {
                // 使用第一个
                entry = map[0];
            }

            int measureDelta = measure - entry.Measure;
            return entry.StartTick + measureDelta * entry.TicksPerMeasure + tickInMeasure;
        }

        private int GetDenominatorExponent(int denominator)
        {
            // denominator is actual value (e.g., 4, 8, 16)
            // exponent = log2(denominator)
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

        #region 辅助方法

        private class MetronomeEntry
        {
            public int Measure { get; set; }
            public int Numerator { get; set; }
            public int Denominator { get; set; }
        }

        private class BpmEntry
        {
            public int Measure { get; set; }
            public int TickInMeasure { get; set; }
            public double Bpm { get; set; }
        }

        private class TilEntry
        {
            public int Measure { get; set; }
            public int TickInMeasure { get; set; }
            public double Speed { get; set; }
        }

        /// <summary>
        /// 查找同 (tick, lane, width) 的父音符（实现了 IAirable 的）。
        /// </summary>
        private IAirable FindParentNote(int tick, int lane, int width,
            List<Tap> taps, List<ExTap> exTaps, List<Flick> flicks, List<Slide> slides)
        {
            // Tap, ExTap, Flick 直接匹配
            var tap = taps.FirstOrDefault(t => t.Tick == tick && t.LaneIndex == lane && t.Width == width);
            if (tap != null) return tap;
            var extap = exTaps.FirstOrDefault(t => t.Tick == tick && t.LaneIndex == lane && t.Width == width);
            if (extap != null) return extap;
            var flick = flicks.FirstOrDefault(t => t.Tick == tick && t.LaneIndex == lane && t.Width == width);
            if (flick != null) return flick;
            // Slide 的 StartTap
            var slide = slides.FirstOrDefault(s => s.StartTick == tick && s.StartLaneIndex == lane && s.StartWidth == width);
            if (slide != null) return slide.StartNote;
            return null;
        }

        /// <summary>
        /// 查找同 (tick, lane, width) 的任意音符。
        /// </summary>
        private object FindAnyNote(int tick, int lane, int width,
            List<Tap> taps, List<ExTap> exTaps, List<Flick> flicks, List<Slide> slides)
        {
            var tap = taps.FirstOrDefault(t => t.Tick == tick && t.LaneIndex == lane && t.Width == width);
            if (tap != null) return tap;
            var extap = exTaps.FirstOrDefault(t => t.Tick == tick && t.LaneIndex == lane && t.Width == width);
            if (extap != null) return extap;
            var flick = flicks.FirstOrDefault(t => t.Tick == tick && t.LaneIndex == lane && t.Width == width);
            if (flick != null) return flick;
            var slide = slides.FirstOrDefault(s => s.StartTick == tick && s.StartLaneIndex == lane && s.StartWidth == width);
            if (slide != null) return slide;
            return null;
        }

        /// <summary>
        /// 获取某个头部行之后的中继点行列表（直到遇到下一个头部行）。
        /// </summary>
        private List<NoteDataLine> GetFollowingRelayLines(List<NoteDataLine> allLines, NoteDataLine headLine)
        {
            var result = new List<NoteDataLine>();
            int idx = allLines.IndexOf(headLine);
            if (idx < 0) return result;
            for (int i = idx + 1; i < allLines.Count; i++)
            {
                var line = allLines[i];
                if (line.IsHead) break;
                if (!line.IsHead && (line.NoteType == "s" || line.NoteType == "c"))
                {
                    // 排除 end marker (offset > 0 且 type 为 s 且只有 lane+width 无 height 且紧跟着的)
                    // s 中继点有 lane+width，而 end marker 是 >s
                    // 但实际上 end marker 也是 s type，需要按内容区分
                    // end marker 通常只有 >s 没有参数（或参数为空？）
                    // 有些 end marker 有 >s 后无参数
                    // 我们需要检查是否参数为空
                    if (string.IsNullOrEmpty(line.Params1) && string.IsNullOrEmpty(line.Params2))
                    {
                        // 这是 end marker，停止收集
                        break;
                    }
                    result.Add(line);
                }
                else if (!line.IsHead && line.NoteType == "c")
                {
                    result.Add(line);
                }
                else
                {
                    break; // 未知类型，停止
                }
            }
            return result;
        }

        /// <summary>
        /// 获取头部行之后的结束标记行。
        /// </summary>
        private NoteDataLine GetEndLine(List<NoteDataLine> allLines, NoteDataLine headLine)
        {
            int idx = allLines.IndexOf(headLine);
            if (idx < 0) return null;
            for (int i = idx + 1; i < allLines.Count; i++)
            {
                var line = allLines[i];
                if (line.IsHead) return null; // 遇到下一个头部还没找到结束标记
                if (!line.IsHead && line.RelayType == "s" && string.IsNullOrEmpty(line.Params1))
                {
                    return line;
                }
                if (!line.IsHead && line.NoteType != "s" && line.NoteType != "c")
                    return null;
            }
            return null;
        }

        /// <summary>
        /// 获取 Crush 头部行之后的结束中继点行（类型为 c 且有参数的）。
        /// </summary>
        private NoteDataLine GetCrushEndRelay(List<NoteDataLine> allLines, NoteDataLine headLine)
        {
            int idx = allLines.IndexOf(headLine);
            if (idx < 0) return null;
            for (int i = idx + 1; i < allLines.Count; i++)
            {
                var line = allLines[i];
                if (line.IsHead) return null;
                if (!line.IsHead && line.RelayType == "c" && !string.IsNullOrEmpty(line.Params1))
                {
                    return line;
                }
                if (!line.IsHead && line.NoteType != "s" && line.NoteType != "c")
                    return null;
            }
            return null;
        }

        #endregion
    }
}
