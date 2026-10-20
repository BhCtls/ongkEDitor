using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;

namespace Ched.Components.Exporter
{
    /// <summary>
    /// UGC 格式导出器。
    /// UGC 是 CHUNITHM 社区使用的谱面交换格式，
    /// 使用 @KEY=VALUE 格式的头部和数据行格式。
    /// 
    /// measure/tick 计算方式：
    /// 1. UGC 固定分辨率 @TICKS 480（每拍 480 tick）
    /// 2. 按拍号分段计算 measure：每段的 ticksPerMeasure = 480 * numerator * 4 / denominator
    ///    例如 4/4 → 1920，7/4 → 3360，3/4 → 1440
    /// 3. tickInMeasure 是 0 ~ ticksPerMeasure-1 范围
    /// 4. 中继点/结束标记使用相对 tick（基于 480 分辨率）
    /// </summary>
    public class UgcExporter
    {
        public string FormatName { get { return "UGC"; } }

        /// <summary>
        /// UGC fixed resolution: ticks per beat.
        /// </summary>
        private const int UgcTicksPerBeat = 480;

        /// <summary>
        /// 用于在谱面文件(exportArgs)中保存/读取 @BGMOFS(音源延迟) 的键名。
        /// 由导出的头信息、导入器及插件共同使用，便于 @BGMOFS 在文件中往返保留。
        /// </summary>
        public const string BgmOffsetExportArgKey = "UgcExportPlugin.BgmOffsetSeconds";

        /// <summary>
        /// 音源（BGM）的延迟偏移，单位：秒。
        /// 对应 UGC 头部中的 @BGMOFS 字段。
        /// 默认 0，可在「谱面属性 → 音源信息 → 偏移」中设置。
        /// </summary>
        public double BgmOffsetSeconds { get; set; } = 0;

        /// <summary>
        /// 将谱面导出为 UGC 格式（写入文件）。
        /// </summary>
        public void Export(string path, ScoreBook book)
        {
            using (var writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                WriteUgcFormat(writer, book);
            }
        }

        /// <summary>
        /// 将谱面导出为 UGC 格式（写入流）。
        /// </summary>
        public void Export(Stream stream, ScoreBook book)
        {
            using (var writer = new StreamWriter(stream, Encoding.UTF8, 4096, leaveOpen: true))
            {
                WriteUgcFormat(writer, book);
            }
        }

        private void WriteUgcFormat(StreamWriter writer, ScoreBook book)
        {
            var score = book.Score;
            int ticksPerBeatSrc = score.TicksPerBeat; // Ched 内部 tick

            // UGC tick 换算
            int ToUgcTick(int tick) => (int)((long)tick * UgcTicksPerBeat / ticksPerBeatSrc);

            // 构建拍号分段表
            var mets = score.Events.TimeSignatureChangeEvents.OrderBy(e => e.Tick).ToList();
            var segments = BuildTimeSignatureSegments(mets, ToUgcTick);

            // 按分段表将 ugcTick 转换为 (measure, tickInMeasure)
            int ToMeasure(int tick)
            {
                int ugcTick = ToUgcTick(tick);
                int measure = 0;
                foreach (var seg in segments)
                {
                    if (ugcTick < seg.EndUgcTick)
                    {
                        measure += (ugcTick - seg.StartUgcTick) / seg.TicksPerMeasure;
                        return measure;
                    }
                    measure += (seg.EndUgcTick - seg.StartUgcTick) / seg.TicksPerMeasure;
                }
                // 超出最后一个段的范围: 使用最后一段的拍子继续
                var lastSeg = segments[segments.Count - 1];
                measure += (ugcTick - lastSeg.StartUgcTick) / lastSeg.TicksPerMeasure;
                return measure;
            }

            int ToTickInMeasure(int tick)
            {
                int ugcTick = ToUgcTick(tick);
                foreach (var seg in segments)
                {
                    if (ugcTick < seg.EndUgcTick)
                    {
                        return (ugcTick - seg.StartUgcTick) % seg.TicksPerMeasure;
                    }
                }
                var lastSeg = segments[segments.Count - 1];
                return (ugcTick - lastSeg.StartUgcTick) % lastSeg.TicksPerMeasure;
            }

            // 辅助函数: lane/width 编码为单个 hex 字符
            string EncodeLane(int lane) => lane.ToString("x");
            string EncodeWidth(int width)
            {
                // 宽度 1-16 → hex: 1-9, A-G(10-16)
                if (width <= 9) return width.ToString();
                return ((char)('A' + width - 10)).ToString();
            }

            // 辅助函数: height 编码为两个字符
            // 第一个字符 0-A (0~10), 第二个字符 0-Z (0~35)
            string EncodeHeight(int height)
            {
                if (height < 0) height = 0;
                if (height > 395) height = 395;
                int firstDigit = height / 36;  // 0-10
                int secondDigit = height % 36; // 0-35
                string Char(int val)
                {
                    if (val <= 9) return val.ToString();
                    return ((char)('A' + val - 10)).ToString();
                }
                return Char(firstDigit) + Char(secondDigit);
            }

            // 辅助函数: 如果父音符有绑定的 Air，返回 Air 行；否则返回 null
            string GetAirLine(IAirable parent, Dictionary<IAirable, Air> lookup)
            {
                if (lookup.TryGetValue(parent, out var air))
                {
                    int m = ToMeasure(air.Tick);
                    int tm = ToTickInMeasure(air.Tick);
                    string dirCode = GetAirDirectionCode(air.VerticalDirection, air.HorizontalDirection);
                    return string.Format("#{0}'{1}:a{2}{3}{4}",
                        m, tm, EncodeLane(air.LaneIndex), EncodeWidth(air.Width), dirCode);
                }
                return null;
            }

            // 辅助函数: 将父音符的所有 AirAction 行追加到 lines 列表
            void AddAirActionLines(IAirable parent, List<string> lines, Dictionary<IAirable, List<AirAction>> lookup)
            {
                if (!lookup.TryGetValue(parent, out var actions)) return;
                foreach (var action in actions)
                {
                    int startM = ToMeasure(action.StartTick);
                    int startTm = ToTickInMeasure(action.StartTick);
                    int startUgcTick = ToUgcTick(action.StartTick);
                    lines.Add(string.Format("#{0}'{1}:H{2}{3}N",
                        startM, startTm, EncodeLane(action.ParentNote.LaneIndex), EncodeWidth(action.ParentNote.Width)));
                    var sortedActions = action.ActionNotes.OrderBy(a => a.Offset).ToList();
                    foreach (var note in sortedActions)
                    {
                        int endTick = action.StartTick + note.Offset;
                        int endUgcTick = ToUgcTick(endTick);
                        int offset = endUgcTick - startUgcTick;
                        lines.Add(string.Format("#{0}>s", offset));
                    }
                }
            }

            // 辅助函数: 将父音符的所有 AirSlide 行（头部 + 中继点）追加到 lines 列表
            // 返回 true 表示有 AirSlide 被输出，false 表示没有
            bool AddAirSlideLines(IAirable parent, List<string> lines, Dictionary<IAirable, List<AirSlide>> lookup, HashSet<AirSlide> emitted)
            {
                if (!lookup.TryGetValue(parent, out var airSlides)) return false;
                bool any = false;
                foreach (var airSlide in airSlides)
                {
                    if (emitted.Contains(airSlide)) continue;
                    emitted.Add(airSlide);
                    any = true;

                    int startM = ToMeasure(airSlide.StartTick);
                    int startTm = ToTickInMeasure(airSlide.StartTick);
                    int startUgcTick = ToUgcTick(airSlide.StartTick);
                    int startHeight = (int)Math.Round(airSlide.StartHeight * 16);
                    if (startHeight < 0) startHeight = 0;
                    if (startHeight > 360) startHeight = 360;

                    lines.Add(string.Format("#{0}'{1}:S{2}{3}{4}N",
                        startM, startTm, EncodeLane(airSlide.StartLaneIndex), EncodeWidth(airSlide.StartWidth), EncodeHeight(startHeight)));

                    var airSlideNotes = airSlide.AirSlideNotes.OrderBy(s => s.Tick).ToList();
                    foreach (var note in airSlideNotes)
                    {
                        int absTick = note.Tick;
                        int absUgcTick = ToUgcTick(absTick);
                        int offset = absUgcTick - startUgcTick;

                        int absLane = note.LaneIndex;
                        int absWidth = note.Width;
                        if (absLane < 0) absLane = 0;
                        if (absLane + absWidth > Constants.LanesCount) absWidth = Constants.LanesCount - absLane;
                        if (absWidth < 1) absWidth = 1;

                        int relayHeight = (int)Math.Round(note.Height * 16);
                        if (relayHeight < 0) relayHeight = 0;
                        if (relayHeight > 360) relayHeight = 360;

                        string relayType = note.Visible ? "s" : "c";
                        lines.Add(string.Format("#{0}>{1}{2}{3}{4}",
                            offset, relayType, EncodeLane(absLane), EncodeWidth(absWidth), EncodeHeight(relayHeight)));
                    }
                }
                return any;
            }

            // Bake Slides (贝塞尔曲线处理)
            BakeAllSlides(book);
            // Bake AirSlides (贝塞尔曲线处理)
            BakeAllAirSlides(book);

            // 构建 Air 父音符查找表
            var airLookup = new Dictionary<IAirable, Air>();
            foreach (var air in score.Notes.Airs)
            {
                airLookup[air.ParentNote] = air;
            }

            // 构建 AirAction 父音符查找表
            var airActionLookup = new Dictionary<IAirable, List<AirAction>>();
            foreach (var action in score.Notes.AirActions)
            {
                if (!airActionLookup.TryGetValue(action.ParentNote, out var list))
                {
                    list = new List<AirAction>();
                    airActionLookup[action.ParentNote] = list;
                }
                list.Add(action);
            }

            // 构建 AirSlide 父音符查找表，先收集所有 null parent 一次性报告
            var airSlideLookup = new Dictionary<IAirable, List<AirSlide>>();
            var nullParentErrors = new List<string>();
            foreach (var airSlide in score.Notes.AirSlides)
            {
                var parent = airSlide.ParentNote;
                if (parent == null)
                {
                    nullParentErrors.Add(string.Format(
                        "AirSlide 缺少父音符：Tick={0}, Lane={1}, Width={2}, StartHeight={3:F2}",
                        airSlide.StartTick, airSlide.StartLaneIndex, airSlide.StartWidth, airSlide.StartHeight));
                    continue;
                }
                if (!airSlideLookup.TryGetValue(parent, out var list))
                {
                    list = new List<AirSlide>();
                    airSlideLookup[parent] = list;
                }
                list.Add(airSlide);
            }
            if (nullParentErrors.Count > 0)
            {
                throw new InvalidOperationException(
                    "发现 " + nullParentErrors.Count + " 个 AirSlide 缺少父音符，无法导出：\n" +
                    string.Join("\n", nullParentErrors) + "\n" +
                    "请先执行 Ongeki Check 尝试自动修复，或手动检查谱面。");
            }

            // 记录已通过父音符 Group 内联输出的 AirSlide，避免独立循环重复
            var emittedAirSlides = new HashSet<AirSlide>();

            // 所有音符分组：每个元素为一个 (startTick, lines) 分组
            // 同组内行顺序固定，不被全局排序打乱
            var groups = new List<Tuple<int, List<string>>>();

            // --- TAP: #{m}'{tm}:t{LL}{WW} [Air] ---
            foreach (var tap in score.Notes.Taps)
            {
                var lines = new List<string>();
                int m = ToMeasure(tap.Tick);
                int tm = ToTickInMeasure(tap.Tick);
                lines.Add(string.Format("#{0}'{1}:t{2}{3}",
                    m, tm, EncodeLane(tap.LaneIndex), EncodeWidth(tap.Width)));

                // 输出顺序：AirAction → AirSlide → Air
                AddAirActionLines(tap, lines, airActionLookup);
                AddAirSlideLines(tap, lines, airSlideLookup, emittedAirSlides);
                string airLine = GetAirLine(tap, airLookup);
                if (airLine != null) lines.Add(airLine);

                groups.Add(Tuple.Create(tap.Tick, lines));
            }

            // --- ExTAP: #{m}'{tm}:x{LL}{WW}U [Air] ---
            foreach (var extap in score.Notes.ExTaps)
            {
                var lines = new List<string>();
                int m = ToMeasure(extap.Tick);
                int tm = ToTickInMeasure(extap.Tick);
                lines.Add(string.Format("#{0}'{1}:x{2}{3}U",
                    m, tm, EncodeLane(extap.LaneIndex), EncodeWidth(extap.Width)));

                // 输出顺序：AirAction → AirSlide → Air
                AddAirActionLines(extap, lines, airActionLookup);
                AddAirSlideLines(extap, lines, airSlideLookup, emittedAirSlides);
                string airLine = GetAirLine(extap, airLookup);
                if (airLine != null) lines.Add(airLine);

                groups.Add(Tuple.Create(extap.Tick, lines));
            }

            // --- Flick: #{m}'{tm}:f{LL}{WW}A [Air] ---
            foreach (var flick in score.Notes.Flicks)
            {
                var lines = new List<string>();
                int m = ToMeasure(flick.Tick);
                int tm = ToTickInMeasure(flick.Tick);
                lines.Add(string.Format("#{0}'{1}:f{2}{3}A",
                    m, tm, EncodeLane(flick.LaneIndex), EncodeWidth(flick.Width)));

                // 输出顺序：AirAction → AirSlide → Air
                AddAirActionLines(flick, lines, airActionLookup);
                AddAirSlideLines(flick, lines, airSlideLookup, emittedAirSlides);
                string airLine = GetAirLine(flick, airLookup);
                if (airLine != null) lines.Add(airLine);

                groups.Add(Tuple.Create(flick.Tick, lines));
            }

            // --- Slide: #{m}'{tm}:s{LL}{WW} [Air] + relay steps ---
            foreach (var slide in score.Notes.Slides)
            {
                var lines = new List<string>();
                int startM = ToMeasure(slide.StartTick);
                int startTm = ToTickInMeasure(slide.StartTick);
                int startUgcTick = ToUgcTick(slide.StartTick);

                // UGC 中 Slide 一律使用 's' 字母，isExStart 不影响字母，
                // EX 起始通过尾部 'U' 标记（:s{LL}{WW}U）。
                lines.Add(string.Format("#{0}'{1}:s{2}{3}{4}",
                    startM, startTm, EncodeLane(slide.StartLaneIndex), EncodeWidth(slide.StartWidth),
                    slide.IsExStart ? "U" : ""));

                // 输出顺序：AirAction → AirSlide → Air
                AddAirActionLines(slide.StartNote, lines, airActionLookup);
                AddAirSlideLines(slide.StartNote, lines, airSlideLookup, emittedAirSlides);
                string airLine = GetAirLine(slide.StartNote, airLookup);
                if (airLine != null) lines.Add(airLine);

                // Slide 中继点
                var steps = slide.StepNotes.OrderBy(s => s.TickOffset).ToList();
                foreach (var step in steps)
                {
                    int absTick = slide.StartTick + step.TickOffset;
                    int absUgcTick = ToUgcTick(absTick);
                    int offset = absUgcTick - startUgcTick;

                    int absLane = slide.StartLaneIndex + step.LaneIndexOffset;
                    int absWidth = slide.StartWidth + step.WidthChange;
                    if (absLane < 0) absLane = 0;
                    if (absLane + absWidth > Constants.LanesCount) absWidth = Constants.LanesCount - absLane;
                    if (absWidth < 1) absWidth = 1;

                    string relayType = step.IsVisible ? "s" : "c";
                    lines.Add(string.Format("#{0}>{1}{2}{3}",
                        offset, relayType, EncodeLane(absLane), EncodeWidth(absWidth)));

                    // 中继点上的 AirAction、AirSlide、Air
                    AddAirActionLines(step, lines, airActionLookup);
                    AddAirSlideLines(step, lines, airSlideLookup, emittedAirSlides);
                    string stepAirLine = GetAirLine(step, airLookup);
                    if (stepAirLine != null) lines.Add(stepAirLine);
                }

                groups.Add(Tuple.Create(slide.StartTick, lines));
            }

            // --- Hold: #{m}'{tm}:h{LL}{WW} [Air] ... #{offset}>s ---
            foreach (var hold in score.Notes.Holds)
            {
                var lines = new List<string>();
                int startM = ToMeasure(hold.StartTick);
                int startTm = ToTickInMeasure(hold.StartTick);
                // EX Hold 使用 'h' 字母 + 尾部 'U' 标记（:h{LL}{WW}U）
                lines.Add(string.Format("#{0}'{1}:h{2}{3}{4}",
                    startM, startTm, EncodeLane(hold.LaneIndex), EncodeWidth(hold.Width),
                    hold.IsExStart ? "U" : ""));

                // 输出顺序：AirAction → AirSlide → Air
                AddAirActionLines(hold.StartNote, lines, airActionLookup);
                AddAirSlideLines(hold.StartNote, lines, airSlideLookup, emittedAirSlides);
                string airLine = GetAirLine(hold.StartNote, airLookup);
                if (airLine != null) lines.Add(airLine);

                int duration = ToUgcTick(hold.StartTick + hold.Duration) - ToUgcTick(hold.StartTick);
                lines.Add(string.Format("#{0}>s", duration));

                // Hold 终点上的 AirAction 和 Air
                AddAirActionLines(hold.EndNote, lines, airActionLookup);
                string endAirLine = GetAirLine(hold.EndNote, airLookup);
                if (endAirLine != null) lines.Add(endAirLine);

                groups.Add(Tuple.Create(hold.StartTick, lines));
            }

            // --- Crush: #{m}'{tm}:C{LL}{WW}{HH}{CC},{TT} (head) + end relay ---
            foreach (var crush in score.Notes.Crushes)
            {
                foreach (var lane in crush.CrushLanes)
                {
                    var lines = new List<string>();
                    int startM = ToMeasure(lane.StartTick);
                    int startTm = ToTickInMeasure(lane.StartTick);
                    int startHeight = (int)Math.Round(lane.StartHeight * 16);
                    if (startHeight < 0) startHeight = 0;
                    if (startHeight > 360) startHeight = 360;

                    // QuantizeTick 也需要换算到 480 分辨率
                    int quantize = ToUgcTick(lane.StartTick + crush.QuantizeTick) - ToUgcTick(lane.StartTick);

                    // 颜色代码: 从 LaneColor 转换到 UGC hex 字符
                    string colorCode = LaneColorHelper.ToUgcHex(lane.LaneColor).ToString();

                    lines.Add(string.Format("#{0}'{1}:C{2}{3}{4}{5},{6}",
                        startM, startTm,
                        EncodeLane(lane.StartLaneIndex), EncodeWidth(lane.StartWidth),
                        EncodeHeight(startHeight),
                        colorCode,
                        quantize));

                    // Crush 结束中继点（如果 duration > 0）
                    if (lane.Duration > 0)
                    {
                        int startUgcTick = ToUgcTick(lane.StartTick);
                        int endUgcTick = ToUgcTick(lane.EndTick);
                        int offset = endUgcTick - startUgcTick;

                        int endHeight = (int)Math.Round(lane.EndHeight * 16);
                        if (endHeight < 0) endHeight = 0;
                        if (endHeight > 395) endHeight = 395;

                        lines.Add(string.Format("#{0}>c{1}{2}{3}",
                            offset,
                            EncodeLane(lane.EndLaneIndex),
                            EncodeWidth(lane.EndWidth),
                            EncodeHeight(endHeight)));
                    }

                    groups.Add(Tuple.Create(lane.StartTick, lines));
                }
            }

            // --- 写入 Header ---
            WriteHeader(writer, book, segments, ToUgcTick);

            // --- 按原始 tick 排序写入所有分组（保持各组内顺序） ---
            // OrderBy 是稳定排序，同 tick 保留插入顺序：Tap→ExTap→Flick→Slide→Hold→AirSlide→Crush
            // AirAction 行绑定到其父音符的 Group 中，不再作为独立 Group
            foreach (var group in groups.OrderBy(g => g.Item1))
            {
                foreach (var line in group.Item2)
                {
                    writer.WriteLine(line);
                }
            }
        }

        /// <summary>
        /// 拍号分段信息。
        /// </summary>
        private class TimeSignatureSegment
        {
            /// <summary>该段起始 UGC tick（inclusive）</summary>
            public int StartUgcTick { get; set; }
            /// <summary>该段结束 UGC tick（exclusive）</summary>
            public int EndUgcTick { get; set; }
            /// <summary>拍号分子</summary>
            public int Numerator { get; set; }
            /// <summary>拍号分母（实际值，非指数）</summary>
            public int Denominator { get; set; }
            /// <summary>一小节有多少 UGC tick</summary>
            public int TicksPerMeasure => UgcTicksPerBeat * Numerator * 4 / Denominator;
        }

        /// <summary>
        /// 根据时间签名事件列表构建分段表。
        /// 最后一个分段延伸到 int.MaxValue。
        /// </summary>
        private static List<TimeSignatureSegment> BuildTimeSignatureSegments(
            List<TimeSignatureChangeEvent> mets, Func<int, int> toUgcTick)
        {
            var segments = new List<TimeSignatureSegment>();
            if (mets.Count == 0)
            {
                // 无拍号事件，默认 4/4
                segments.Add(new TimeSignatureSegment
                {
                    StartUgcTick = 0,
                    EndUgcTick = int.MaxValue,
                    Numerator = 4,
                    Denominator = 4
                });
                return segments;
            }

            for (int i = 0; i < mets.Count; i++)
            {
                int segStart = toUgcTick(mets[i].Tick);
                int segEnd = (i + 1 < mets.Count) ? toUgcTick(mets[i + 1].Tick) : int.MaxValue;
                int num = mets[i].Numerator;
                int den = 1 << mets[i].DenominatorExponent;

                segments.Add(new TimeSignatureSegment
                {
                    StartUgcTick = segStart,
                    EndUgcTick = segEnd,
                    Numerator = num,
                    Denominator = den
                });
            }

            return segments;
        }

        /// <summary>
        /// 将 ugcTick 转换为 (measure, tickInMeasure)。
        /// </summary>
        private static void TickToMeasureAndTickInMeasure(
            int ugcTick, List<TimeSignatureSegment> segments,
            out int measure, out int tickInMeasure)
        {
            measure = 0;
            foreach (var seg in segments)
            {
                if (ugcTick < seg.EndUgcTick)
                {
                    int rel = ugcTick - seg.StartUgcTick;
                    measure += rel / seg.TicksPerMeasure;
                    tickInMeasure = rel % seg.TicksPerMeasure;
                    return;
                }
                measure += (seg.EndUgcTick - seg.StartUgcTick) / seg.TicksPerMeasure;
            }
            // fallback: 使用最后一段
            var lastSeg = segments[segments.Count - 1];
            int rel2 = ugcTick - lastSeg.StartUgcTick;
            measure += rel2 / lastSeg.TicksPerMeasure;
            tickInMeasure = rel2 % lastSeg.TicksPerMeasure;
        }

        /// <summary>
        /// 写入 UGC 文件头部元信息（@KEY=VALUE 格式）。
        /// </summary>
        private void WriteHeader(StreamWriter writer, ScoreBook book,
            List<TimeSignatureSegment> segments, Func<int, int> toUgcTick)
        {
            var score = book.Score;
            var bpms = score.Events.BpmChangeEvents.OrderBy(e => e.Tick).ToList();
            var mets = score.Events.TimeSignatureChangeEvents.OrderBy(e => e.Tick).ToList();
            var highs = score.Events.HighSpeedChangeEvents.OrderBy(e => e.Tick).ToList();

            // 基础头信息
            writer.WriteLine("'ched 323 export this UGC file");
            writer.WriteLine("@VER\t8");
            writer.WriteLine("@EXVER\t1");
            writer.WriteLine("@TITLE\t" + (string.IsNullOrEmpty(book.Title) ? "Untitled" : book.Title));
            writer.WriteLine("@SORT\t");
            writer.WriteLine("@ARTIST\t" + (string.IsNullOrEmpty(book.ArtistName) ? "" : book.ArtistName));
            writer.WriteLine("@GENRE\t5");
            writer.WriteLine("@DESIGN\t" + (string.IsNullOrEmpty(book.NotesDesignerName) ? "" : book.NotesDesignerName));
            writer.WriteLine("@DIFF\t0");
            writer.WriteLine("@LEVEL\t");
            writer.WriteLine("@CONST\t0.00000");
            writer.WriteLine("@SONGID\t" + Guid.NewGuid().ToString("N").ToUpper());
            writer.WriteLine("@BGM\ttrack.mp3");
            writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "@BGMOFS\t{0:F5}", BgmOffsetSeconds));
            writer.WriteLine("@BGMPRV\t0.00000\t0.00000");
            writer.WriteLine("@JACKET\tbase.jpg");
            writer.WriteLine("@BGIMG\t");
            writer.WriteLine("@BGMODE\tPASSIVE\tFALSE");
            writer.WriteLine("@FLDCOL\t-1");
            writer.WriteLine("@FLDIMG\t");
            writer.WriteLine("@FLAG\tDIFFTTL\tFALSE");
            writer.WriteLine("@FLAG\tSOFFSET\tTRUE");
            writer.WriteLine("@FLAG\tCLICK\tTRUE");
            writer.WriteLine("@FLAG\tEXLONG\tFALSE");
            writer.WriteLine("@FLAG\tBGMWCMP\tFALSE");
            writer.WriteLine("@FLAG\tHIPRECISION\tTRUE");
            writer.WriteLine("@ATINFO\tAUTHORS\t");
            writer.WriteLine("@ATINFO\tSITES\t");
            writer.WriteLine("@DLURL\t");
            writer.WriteLine("@COPYRIGHT\t");
            writer.WriteLine("@LICENSE\t\t");

            // @TICKS 固定为 480
            writer.WriteLine("@TICKS\t{0}", UgcTicksPerBeat);

            // 拍号变更 @BEAT {measure} {numerator} {denominator}
            // measure 号通过分段表计算
            foreach (var met in mets)
            {
                int ugcTick = toUgcTick(met.Tick);
                int measure, tickInMeasure;
                TickToMeasureAndTickInMeasure(ugcTick, segments, out measure, out tickInMeasure);
                writer.WriteLine(string.Format("@BEAT\t{0}\t{1}\t{2}",
                    measure, met.Numerator, 1 << met.DenominatorExponent));
            }

            // BPM 变更 @BPM {measure}'{tick} {bpm:0.00000}
            foreach (var bpm in bpms)
            {
                int ugcTick = toUgcTick(bpm.Tick);
                int measure, tickInMeasure;
                TickToMeasureAndTickInMeasure(ugcTick, segments, out measure, out tickInMeasure);
                writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "@BPM\t{0}'{1}\t{2:F5}", measure, tickInMeasure, bpm.Bpm));
            }

            // HiSpeed 变更 @TIL {0} {measure}'{tick} {speed:0.00000}
            foreach (var hi in highs)
            {
                int ugcTick = toUgcTick(hi.Tick);
                int measure, tickInMeasure;
                TickToMeasureAndTickInMeasure(ugcTick, segments, out measure, out tickInMeasure);
                writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "@TIL\t0\t{0}'{1}\t{2:F5}", measure, tickInMeasure, hi.SpeedRatio));
            }

            writer.WriteLine("@MAINTIL\t0");
            writer.WriteLine("@ENDHEAD");
        }

        /// <summary>
        /// 获取 Air 的方向代码组合。
        /// UGC 格式: A + U/D + L/R/C + N
        /// </summary>
        private static string GetAirDirectionCode(VerticalAirDirection vert, HorizontalAirDirection horiz)
        {
            string vertCode = vert == VerticalAirDirection.Up ? "U" : "D";
            string horizCode;

            switch (horiz)
            {
                case HorizontalAirDirection.Center:
                    horizCode = "C";
                    break;
                case HorizontalAirDirection.Left:
                    horizCode = "L";
                    break;
                case HorizontalAirDirection.Right:
                    horizCode = "R";
                    break;
                default:
                    horizCode = "C";
                    break;
            }

            return vertCode + horizCode + "N";
        }

        /// <summary>
        /// 对所有 Slide 进行曲线烘焙。
        /// </summary>
        private void BakeAllSlides(ScoreBook book)
        {
            var slides = book.Score.Notes.Slides;
            foreach (var slide in slides.ToList())
            {
                if (slide.IsFitCurve)
                {
                    var generated = slide.BakeFitZigzag();
                    if (generated.Count == 0) continue;

                    int sourceIndex = slides.IndexOf(slide);
                    slides.Remove(slide);
                    slides.InsertRange(Math.Max(0, sourceIndex), generated);
                }
                else if (slide.StepNotes.Any(p => p.IsCurve))
                {
                    BakeSlideCurves(slide);
                }
            }
        }

        private void BakeSlideCurves(Slide slide)
        {
            var originalStepTaps = slide.StepNotes.ToList();
            if (originalStepTaps.Count == 0) return;

            List<Slide.StepTap> bakedStepTaps = slide.BakeCurves();

            slide.StepNotes.Clear();
            slide.StepNotes.AddRange(bakedStepTaps);
        }

        private void BakeAllAirSlides(ScoreBook book)
        {
            foreach (var airSlide in book.Score.Notes.AirSlides)
            {
                if (airSlide.IsFitCurve)
                {
                    var baked = airSlide.BakeFitCurve();
                    airSlide.AirSlideNotes.Clear();
                    airSlide.AirSlideNotes.AddRange(baked);
                    airSlide.IsFitCurve = false;
                }
                else if (airSlide.AirSlideNotes.Any(p => p.IsCurve))
                {
                    BakeAirSlideCurves(airSlide);
                }
            }
        }

        private void BakeAirSlideCurves(AirSlide airSlide)
        {
            var originalNotes = airSlide.AirSlideNotes.ToList();
            if (originalNotes.Count == 0) return;

            var bakedNotes = airSlide.BakeCurves();

            airSlide.AirSlideNotes.Clear();
            airSlide.AirSlideNotes.AddRange(bakedNotes);
        }
    }
}
