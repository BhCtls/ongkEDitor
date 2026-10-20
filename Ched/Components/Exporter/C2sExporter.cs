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
using Ched.UI.Operations;

namespace Ched.Components.Exporter
{
    public class C2sExporter
    {
        private const int ParentLinePhase = 0;
        private const int AirPhase = 10;
        private const int AirActionPhase = 20;
        private const int AirSlidePhase = 30;
        private const int StandalonePhase = 40;

        private sealed class C2sNoteLine
        {
            public int Tick { get; set; }
            public string Text { get; set; }
            public IAirable Parent { get; set; }
            public int Phase { get; set; }
            public int SegmentIndex { get; set; }
            public int StableOrder { get; set; }
        }

        public string FormatName { get { return "C2S"; } }
        public C2sArgs CustomArgs { get; set; }
        public OperationManager operationManager { get; set; }
        public int TicksPerBeat { get; set; } = 480;

        public C2sExporter()
        {
            CustomArgs = new C2sArgs();
        }

        public void Export(string path, ScoreBook book)
        {
            // 使用 ScoreBook 的 TicksPerBeat 以保证与导入器一致
            TicksPerBeat = book.Score.TicksPerBeat;
            using (var writer = new StreamWriter(path, false, Encoding.UTF8))
            {
                WriteC2sFormat(writer, book);
            }
        }

        /// <summary>
        /// 为图片渲染生成带扩展颜色参数的 C2S 内存文本。
        /// 复用文件导出的烘焙与序列化流程，所有处理仅作用于谱面副本。
        /// </summary>
        public string ExportToString(ScoreBook book)
        {
            if (book == null) throw new ArgumentNullException(nameof(book));
            if (book.Score.TicksPerBeat <= 0) throw new ArgumentOutOfRangeException(nameof(book.Score.TicksPerBeat));
            var snapshot = book.Clone();
            var exporter = new C2sExporter { TicksPerBeat = snapshot.Score.TicksPerBeat };
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                // Existing C2S formatting uses string.Format; keep decimal points portable.
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                using (var writer = new StringWriter(CultureInfo.InvariantCulture))
                {
                    exporter.WriteC2sFormat(writer, snapshot, imageColors: true);
                    return writer.ToString();
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        private void WriteC2sFormat(TextWriter writer, ScoreBook book, bool imageColors = false)
        {
            var score = book.Score;
            // 烘焙曲线
            BakeAllSlides(book);
            BakeAllAirSlides(book);
            RemoveDuplicatedAir(book);
            ValidateAirParentNotes(book);


            // --- Header ---
            var bpms = score.Events.BpmChangeEvents.OrderBy(e => e.Tick).ToList();
            var mets = score.Events.TimeSignatureChangeEvents.OrderBy(e => e.Tick).ToList();
            var sfls = score.Events.HighSpeedChangeEvents.OrderByDescending(e => e.Tick).ToList();

            double defBpm = bpms.Count > 0 ? bpms[0].Bpm : 120;
            double maxBpm = bpms.Count > 0 ? bpms.Max(e => e.Bpm) : defBpm;
            double minBpm = bpms.Count > 0 ? bpms.Min(e => e.Bpm) : defBpm;

            string header = string.Concat(new string[]
            {
                "VERSION\t1.08.00\t1.08.00\nMUSIC\t0\nSEQUENCEID\t0\nDIFFICULT\t00\nLEVEL\t0.0\nCREATOR\t",
                string.IsNullOrEmpty(book.NotesDesignerName) ? "Unknown" : book.NotesDesignerName,
                "\nBPM_DEF\t",
                string.Format("{0:0.000}", defBpm), "\t", string.Format("{0:0.000}", defBpm), "\t",
                string.Format("{0:0.000}", maxBpm), "\t", string.Format("{0:0.000}", minBpm),
                "\nMET_DEF\t4\t4\nRESOLUTION\t384\nCLK_DEF\t384\nPROGJUDGE_BPM\t240.000\nPROGJUDGE_AER\t0.999\nTUTORIAL\t0"
            });
            writer.WriteLine(header);
            writer.WriteLine("");

            // --- BPM ---
            writer.WriteLine("BPM\t0\t0\t" + string.Format("{0:0.000}", defBpm));
            foreach (var bpm in bpms)
            {
                if (bpm.Tick != 0)
                {
                    writer.WriteLine(string.Format("BPM\t{0}\t{1:0.000}", this.ConvMath(bpm.Tick, false), bpm.Bpm));
                }
            }

            // --- MET（格式：小节 位置 分母 分子）---
            foreach (var met in mets)
            {
                int den = met.RawDenominator > 0 ? met.RawDenominator : met.Denominator;
                if (met.Tick == 0)
                    writer.WriteLine(string.Format("MET\t0\t0\t{0}\t{1}", den, met.Numerator));
                else
                    writer.WriteLine(string.Format("MET\t{0}\t{1}\t{2}", this.ConvMath(met.Tick, false), den, met.Numerator));
            }

            // --- SFL / SLP (HighSpeedChangeEvent 导出) ---
            // Group=0 的事件导出为 SFL（向后兼容），Group≠0 的事件导出为 SLP
            if (sfls.Count > 0)
            {
                var SFLs = new Dictionary<int, string>();
                int tempTick = sfls.First().Tick + this.TicksPerBeat * 4;
                foreach (var sfl in sfls)
                {
                    string duration = this.ConvMath(tempTick - sfl.Tick, true);
                    tempTick = sfl.Tick;
                    if (sfl.SpeedRatio != 1m)
                    {
                        string res;
                        if (sfl.Group == 0)
                        {
                            res = string.Format("SFL\t{0}\t{1}\t{2:0.000}",
                                this.ConvMath(sfl.Tick, false), duration, sfl.SpeedRatio);
                        }
                        else
                        {
                            res = string.Format("SLP\t{0}\t{1}\t{2:0.000000}\t{3}",
                                this.ConvMath(sfl.Tick, false), duration, sfl.SpeedRatio, sfl.Group);
                        }
                        int key = sfl.Tick * 100;
                        while (SFLs.ContainsKey(key)) { key++; }
                        SFLs.Add(key, res);
                    }
                }
                foreach (var kvp in SFLs.OrderBy(q => q.Key))
                    writer.WriteLine(kvp.Value);
            }
            writer.WriteLine("");

            // --- Notes ---
            var noteLines = new List<C2sNoteLine>();

            // C2S does not carry an object id for AIR-family parent notes.  Keep the
            // order of the actual IAirable instances so equal-position parents and
            // their children are serialized in the same occurrence order.
            var parentOrders = new Dictionary<IAirable, int>();
            int nextParentOrder = 0;
            foreach (var parent in score.Notes.GetAirables()
                .Where(p => p != null)
                .Select((parent, index) => new { Parent = parent, Index = index })
                .OrderBy(p => p.Parent.Tick)
                .ThenBy(p => p.Index))
            {
                if (!parentOrders.ContainsKey(parent.Parent))
                    parentOrders.Add(parent.Parent, nextParentOrder++);
            }

            // 构建 AirSlide 父音符查找表；实际输出顺序由 Parent/Phase 元数据统一决定。
            var airSlideParents = new Dictionary<IAirable, List<AirSlide>>();
            var emittedAirSlides = new HashSet<AirSlide>();
            foreach (var airSlide in score.Notes.AirSlides)
            {
                if (airSlide.ParentNote != null)
                {
                    if (!airSlideParents.ContainsKey(airSlide.ParentNote))
                        airSlideParents[airSlide.ParentNote] = new List<AirSlide>();
                    airSlideParents[airSlide.ParentNote].Add(airSlide);
                }
            }

            // 去重逻辑: Flick > ExTap > Tap
            var occupiedPositions = new HashSet<Tuple<int, int, int>>();
            
            // FLK
            foreach (var f in score.Notes.Flicks)
            {
                var key = Tuple.Create(f.Tick, f.LaneIndex, f.Width);
                if (occupiedPositions.Add(key))
                    AddNoteLine(noteLines, f.Tick, string.Format("FLK\t{0}\t{1}\t{2}\tL", this.ConvMath(f.Tick, false), f.LaneIndex, f.Width), f, ParentLinePhase);
                // 登记挂在此 FLK 上的 AirSlide
                if (airSlideParents.TryGetValue(f, out var flkAirSlides))
                {
                    foreach (var asl in flkAirSlides)
                    {
                        EmitAirSlideLines(asl, score, noteLines, imageColors);
                        emittedAirSlides.Add(asl);
                    }
                }
            }
            // CHR
            foreach (var e in score.Notes.ExTaps)
            {
                var key = Tuple.Create(e.Tick, e.LaneIndex, e.Width);
                if (occupiedPositions.Add(key))
                    AddNoteLine(noteLines, e.Tick, string.Format("CHR\t{0}\t{1}\t{2}\tUP", this.ConvMath(e.Tick, false), e.LaneIndex, e.Width), e, ParentLinePhase);
                // 登记挂在此 CHR 上的 AirSlide
                if (airSlideParents.TryGetValue(e, out var chrAirSlides))
                {
                    foreach (var asl in chrAirSlides)
                    {
                        EmitAirSlideLines(asl, score, noteLines, imageColors);
                        emittedAirSlides.Add(asl);
                    }
                }
            }
            // TAP
            foreach (var t in score.Notes.Taps)
            {
                var key = Tuple.Create(t.Tick, t.LaneIndex, t.Width);
                if (occupiedPositions.Add(key))
                    AddNoteLine(noteLines, t.Tick, string.Format("TAP\t{0}\t{1}\t{2}", this.ConvMath(t.Tick, false), t.LaneIndex, t.Width), t, ParentLinePhase);
                // 登记挂在此 TAP 上的 AirSlide
                if (airSlideParents.TryGetValue(t, out var tapAirSlides))
                {
                    foreach (var asl in tapAirSlides)
                    {
                        EmitAirSlideLines(asl, score, noteLines, imageColors);
                        emittedAirSlides.Add(asl);
                    }
                }
            }
            // MNE (DAMAGE / 地雷)
            foreach (var d in score.Notes.Damages)
            {
                var key = Tuple.Create(d.Tick, d.LaneIndex, d.Width);
                AddNoteLine(noteLines, d.Tick, string.Format("MNE\t{0}\t{1}\t{2}", this.ConvMath(d.Tick, false), d.LaneIndex, d.Width), d, ParentLinePhase);
                // 登记挂在此 MNE 上的 AirSlide
                if (airSlideParents.TryGetValue(d, out var dmgAirSlides))
                {
                    foreach (var asl in dmgAirSlides)
                    {
                        EmitAirSlideLines(asl, score, noteLines, imageColors);
                        emittedAirSlides.Add(asl);
                    }
                }
            }

            // HLD / HXD (保留扩展)
            foreach (var h in score.Notes.Holds)
            {
                if (h.IsExStart)
                {
                    AddNoteLine(noteLines, h.StartTick, string.Format("HXD\t{0}\t{1}\t{2}\t{3}\tUP",
                        this.ConvMath(h.StartTick, false), h.LaneIndex, h.Width, this.ConvMath(h.Duration, true)), h.StartNote, ParentLinePhase);
                }
                else
                {
                    AddNoteLine(noteLines, h.StartTick, string.Format("HLD\t{0}\t{1}\t{2}\t{3}",
                        this.ConvMath(h.StartTick, false), h.LaneIndex, h.Width, this.ConvMath(h.Duration, true)), h.StartNote, ParentLinePhase);
                }
                // 登记挂在此 HLD 的 StartNote (StartTap) 上的 AirSlide
                if (airSlideParents.TryGetValue(h.StartNote, out var snAirSlides))
                {
                    foreach (var asl in snAirSlides)
                    {
                        EmitAirSlideLines(asl, score, noteLines);
                        emittedAirSlides.Add(asl);
                    }
                }
            }

            // SLD / SXD / SLC / SXC (修复：改用debug相邻段格式，保留SXD扩展)
            foreach (var slide in score.Notes.Slides)
            {
                var steps = slide.StepNotes.OrderBy(s => s.TickOffset).ToList();
                int tempTick = slide.StartTick;
                int tempLaneIndex = slide.StartLaneIndex;
                int tempWidth = slide.StartWidth;
                IAirable segmentStartParent = slide.StartNote;
                bool isCharm = slide.IsExStart;
                Color centerlineColor = slide.CenterlineColor;
                string centerlineToken = !centerlineColor.IsEmpty && centerlineColor.A == 0
                    ? "NCL"
                    : imageColors ? ToImageColor(centerlineColor, "SLD") : "SLD";
                // 变体仅写入图片用 C2S，由 MarisaChartImageExporter 识别
                if (imageColors && slide.Variant == SlideVariant.PinkPurpleField)
                    centerlineToken = Ched.UI.MarisaChartImageExporter.FieldPinkPurpleToken;

                foreach (var step in steps)
                {
                    int absTick = slide.StartTick + step.TickOffset;
                    int time = absTick - tempTick;
                    
                    // 用绝对 position 差算 duration，消除独立 rounding 导致的间隙
                    int startC2sPos = ToC2sPosition(tempTick);
                    int endC2sPos = ToC2sPosition(absTick);
                    int durC2s = endC2sPos - startC2sPos;
                    
                    string tag = step.IsVisible ? (isCharm ? "SXD" : "SLD") : (isCharm ? "SXC" : "SLC");
                    // 末列为中线参数：透明色强制写 NCL；默认色写 SLD；图片可写扩展颜色。
                    string centerlineSuffix = "\t" + centerlineToken;
                    
                    AddNoteLine(noteLines, tempTick, string.Format("{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}{7}",
                        tag, this.ConvMath(tempTick, false), tempLaneIndex, tempWidth,
                        durC2s, step.LaneIndex, step.Width, centerlineSuffix), segmentStartParent, ParentLinePhase);

                    // 登记挂在此 StepTap 上的 AirSlide
                    if (airSlideParents.TryGetValue(step, out var stepAirSlides))
                    {
                        foreach (var asl in stepAirSlides)
                        {
                            EmitAirSlideLines(asl, score, noteLines, imageColors);
                            emittedAirSlides.Add(asl);
                        }
                    }

                    tempTick = absTick;
                    tempLaneIndex = step.LaneIndex;
                    tempWidth = step.Width;
                    segmentStartParent = step;
                }
                // 登记挂在 StartNote 上的 AirSlide
                if (airSlideParents.TryGetValue(slide.StartNote, out var startAirSlides))
                {
                    foreach (var asl in startAirSlides)
                    {
                        EmitAirSlideLines(asl, score, noteLines, imageColors);
                        emittedAirSlides.Add(asl);
                    }
                }
            }

            // Air (使用 LaneColor 进行颜色转换)
            foreach (var air in score.Notes.Airs)
            {
                string type = GetAirTag(air.VerticalDirection, air.HorizontalDirection);
                string parentType = GetAirParentType(air.ParentNote, score.Notes);
                string colorCode = imageColors ? ToImageColor(air.LaneColor) : LaneColorHelper.ToC2sCode(air.LaneColor);
                AddNoteLine(noteLines, air.Tick, string.Format("{0}\t{1}\t{2}\t{3}\t{4}\t{5}",
                    type, this.ConvMath(air.Tick, false), air.LaneIndex, air.Width, parentType, colorCode), air.ParentNote, AirPhase);
            }

            // AHD (修复：首个真实parentType，后续AHD，全加\tDEF)
            foreach (var action in score.Notes.AirActions)
            {
                var actions = action.ActionNotes.OrderBy(a => a.Offset).ToList();
                if (actions.Count == 0) continue;
                
                var firstAction = actions.First();
                int tempOffset = firstAction.Offset;
                int tempTick = action.StartTick + tempOffset;
                string parentType = GetAirParentType(action.ParentNote, score.Notes);
                
                int firstC2sEnd = ToC2sPosition(action.StartTick + firstAction.Offset);
                int firstC2sStart = ToC2sPosition(action.StartTick);
                int firstDurC2s = firstC2sEnd - firstC2sStart;
                string firstTag = action.IsExStart && actions.Count == 1 ? "AHX" : "AHD";
                AddNoteLine(noteLines, action.StartTick, string.Format("{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}",
                    firstTag,
                    this.ConvMath(action.StartTick, false), action.ParentNote.LaneIndex, action.ParentNote.Width, 
                    parentType, firstDurC2s, "DEF"), action.ParentNote, AirActionPhase, 0);
                    
                foreach (var actionNote in actions.Skip(1))
                {
                    int time = actionNote.Offset - tempOffset;
                    int prevC2sPos = ToC2sPosition(action.StartTick + tempOffset);
                    int curC2sPos = ToC2sPosition(action.StartTick + actionNote.Offset);
                    int durC2s = curC2sPos - prevC2sPos;
                    AddNoteLine(noteLines, tempTick, string.Format("AHD\t{0}\t{1}\t{2}\tAHD\t{3}\t{4}",
                        this.ConvMath(tempTick, false), action.ParentNote.LaneIndex, action.ParentNote.Width, 
                        durC2s, "DEF"), action.ParentNote, AirActionPhase, actions.IndexOf(actionNote));
                    tempOffset = actionNote.Offset;
                    tempTick = action.StartTick + tempOffset;
                }
            }

            // AirSlide (保留：ASD / ASC 扩展功能) — 补充尚未登记的对象
            foreach (var airSlide in score.Notes.AirSlides)
            {
                if (emittedAirSlides.Contains(airSlide)) continue;
                var sortedNotes = airSlide.AirSlideNotes.OrderBy(n => n.Tick).ToList();
                if (sortedNotes.Count == 0) continue;
                
                string baseParentType = GetAirParentType(airSlide.ParentNote, score.Notes);
                string prevTag = "ASD";
                
                for (int i = 0; i < sortedNotes.Count; i++)
                {
                    var note = sortedNotes[i];
                    int fromTick = (i == 0) ? airSlide.StartTick : sortedNotes[i - 1].Tick;
                    int toTick = note.Tick;
                    int durTicks = toTick - fromTick;
                    
                    int fromLane = (i == 0) ? airSlide.StartLaneIndex : sortedNotes[i - 1].LaneIndex;
                    int toLane = note.LaneIndex;
                    int fromWidth = (i == 0) ? airSlide.StartWidth : sortedNotes[i - 1].Width;
                    int toWidth = note.Width;
                    float fromHeight = (i == 0) ? airSlide.StartHeight : sortedNotes[i - 1].Height;
                    float toHeight = note.Height;
                    
                    string tag = note.Visible ? "ASD" : "ASC";
                    string parentType = (i == 0) ? baseParentType : prevTag;
                    string colorCode = (i == 0) ? (imageColors ? ToImageColor(airSlide.LaneColor) : LaneColorHelper.ToC2sCode(airSlide.LaneColor)) : "DEF";
                    
                    int fromC2sPos = ToC2sPosition(fromTick);
                    int toC2sPos = ToC2sPosition(toTick);
                    int durC2s = toC2sPos - fromC2sPos;
                    AddNoteLine(noteLines, fromTick, string.Format("{0}\t{1}\t{2}\t{3}\t{4}\t{5:F1}\t{6}\t{7}\t{8}\t{9:F1}\t{10}",
                        tag, this.ConvMath(fromTick, false), fromLane, fromWidth, parentType, 
                        fromHeight, durC2s, toLane, toWidth, toHeight, colorCode), airSlide.ParentNote, AirSlidePhase, i);
                    prevTag = tag;
                }
            }

            // Crush (保留：ALD 扩展功能及颜色)
            foreach (var crush in score.Notes.Crushes)
            {
                foreach (var lane in crush.CrushLanes)
                {
                    int durChed = lane.EndTick - lane.StartTick;
                    string colorName = imageColors ? ToImageColor(lane.LaneColor) : LaneColorHelper.ToC2sCode(lane.LaneColor);
                    int quantize = crush.QuantizeTick > 0 ? int.Parse(this.ConvMath(crush.QuantizeTick, true)) : 0;
                    if (quantize < 1 && crush.QuantizeTick > 0) quantize = 1;
                    
                    AddNoteLine(noteLines, lane.StartTick, string.Format("ALD\t{0}\t{1}\t{2}\t{3}\t{4:F1}\t{5}\t{6}\t{7}\t{8:F1}\t{9}",
                        this.ConvMath(lane.StartTick, false), 
                        lane.StartLaneIndex, lane.StartWidth, 
                        quantize, lane.StartHeight, 
                        this.ConvMath(durChed, true), 
                        lane.EndLaneIndex, lane.EndWidth, 
                        lane.EndHeight, colorName), null, StandalonePhase);
                }
            }

            // Sort by the logical timeline first.  At the same tick, keep every
            // AIR-family line with the occurrence order of its actual parent.
            // This preserves duplicate Slide/Hold endpoints without globally
            // moving AHD/AHX/ASD/ASC/ALD to separate type blocks.
            foreach (var group in noteLines
                .OrderBy(n => n.Tick)
                .ThenBy(n => GetParentOrder(n.Parent, parentOrders))
                .ThenBy(n => n.Phase)
                .ThenBy(n => n.SegmentIndex)
                .ThenBy(n => n.StableOrder))
            {
                writer.WriteLine(group.Text);
            }

            // SLA (必须在所有音符之后、Footer 之前单独输出)
            foreach (var sla in score.Notes.Slas.OrderBy(s => s.StartTick))
            {
                writer.WriteLine(string.Format("SLA\t{0}\t{1}\t{2}\t{3}\t{4}",
                    this.ConvMath(sla.StartTick, false),
                    sla.LaneIndex, sla.Width,
                    this.ConvMath(sla.Duration, true),
                    sla.Channel));
            }

            writer.WriteLine();

            // --- Footer 统计 (保留) ---
            WriteFooter(writer, book, noteLines);
        }

        private static void AddNoteLine(List<C2sNoteLine> noteLines, int tick, string text,
            IAirable parent, int phase, int segmentIndex = 0)
        {
            noteLines.Add(new C2sNoteLine
            {
                Tick = tick,
                Text = text,
                Parent = parent,
                Phase = phase,
                SegmentIndex = segmentIndex,
                StableOrder = noteLines.Count
            });
        }

        private static int GetParentOrder(IAirable parent, Dictionary<IAirable, int> parentOrders)
        {
            if (parent == null) return int.MaxValue;
            if (parentOrders.TryGetValue(parent, out int order)) return order;

            // A detached-but-valid parent should not normally reach this path,
            // but retaining a deterministic order is safer than string sorting.
            order = parentOrders.Count;
            parentOrders[parent] = order;
            return order;
        }

        private void WriteFooter(TextWriter writer, ScoreBook book, List<C2sNoteLine> noteLines)
        {
            int CountLines(string prefix) => noteLines.Count(n => n.Text.StartsWith(prefix + "\t"));
            int CountLinesMulti(params string[] prefixes) => noteLines.Count(n => prefixes.Any(p => n.Text.StartsWith(p + "\t")));

            int recTap = CountLines("TAP");
            int recChr = CountLines("CHR");
            int recFlk = CountLines("FLK");
            int recMne = CountLines("MNE");
            int recHld = CountLinesMulti("HLD", "HXD");
            int recSld = CountLinesMulti("SLD", "SXD", "SLC", "SXC");
            int recAir = CountLinesMulti("AIR", "AUL", "AUR");
            int recAhd = CountLinesMulti("AHD", "AHX");
            int recAll = noteLines.Count;

            writer.WriteLine("T_REC_TAP\t" + recTap);
            writer.WriteLine("T_REC_CHR\t" + recChr);
            writer.WriteLine("T_REC_FLK\t" + recFlk);
            writer.WriteLine("T_REC_MNE\t" + recMne);
            writer.WriteLine("T_REC_HLD\t" + recHld);
            writer.WriteLine("T_REC_SLD\t" + recSld);
            writer.WriteLine("T_REC_AIR\t" + recAir);
            writer.WriteLine("T_REC_AHD\t" + recAhd);
            writer.WriteLine("T_REC_ALL\t" + recAll);

            writer.WriteLine("T_NOTE_TAP\t" + recTap);
            writer.WriteLine("T_NOTE_CHR\t" + recChr);
            writer.WriteLine("T_NOTE_FLK\t" + recFlk);
            writer.WriteLine("T_NOTE_MNE\t" + recMne);
            writer.WriteLine("T_NOTE_HLD\t" + recHld);
            writer.WriteLine("T_NOTE_SLD\t" + book.Score.Notes.Slides.Count);
            writer.WriteLine("T_NOTE_AIR\t" + recAir);
            writer.WriteLine("T_NOTE_AHD\t" + recAhd);
            writer.WriteLine("T_NOTE_ALL\t" + (recTap + recChr + recFlk + recMne + recHld + recSld + recAir + recAhd));

            writer.WriteLine("T_NUM_TAP\t" + recTap);
            writer.WriteLine("T_NUM_CHR\t" + recChr);
            writer.WriteLine("T_NUM_FLK\t" + recFlk);
            writer.WriteLine("T_NUM_MNE\t" + recMne);
            writer.WriteLine("T_NUM_HLD\t" + recHld);
            writer.WriteLine("T_NUM_SLD\t" + recSld);
            writer.WriteLine("T_NUM_AIR\t" + recAir);
            writer.WriteLine("T_NUM_AHD\t" + recAhd);
            writer.WriteLine("T_NUM_AAC\t0");

            writer.WriteLine("T_CHRTYPE_UP\t" + recChr);
            writer.WriteLine("T_CHRTYPE_DW\t0");
            writer.WriteLine("T_CHRTYPE_CE\t0");
            writer.WriteLine("T_CHRTYPE_RC\t0");
            writer.WriteLine("T_CHRTYPE_LC\t0");
            writer.WriteLine("T_CHRTYPE_RS\t0");
            writer.WriteLine("T_CHRTYPE_LS\t0");
            writer.WriteLine("T_CHRTYPE_BS\t0");

            long lenHld = 0, lenSld = 0, lenAhd = 0;
            foreach (var hold in book.Score.Notes.Holds)
                lenHld += long.Parse(this.ConvMath(hold.Duration, true));
            foreach (var slide in book.Score.Notes.Slides)
                lenSld += long.Parse(this.ConvMath(slide.GetDuration(), true));
            writer.WriteLine("T_LEN_HLD\t" + lenHld);
            writer.WriteLine("T_LEN_SLD\t" + lenSld);
            writer.WriteLine("T_LEN_AHD\t" + lenAhd);
            writer.WriteLine("T_LEN_ALL\t" + (lenHld + lenSld + lenAhd));

            writer.WriteLine("T_JUDGE_TAP\t" + recTap);
            writer.WriteLine("T_JUDGE_HLD\t" + recHld);
            writer.WriteLine("T_JUDGE_SLD\t" + recSld);
            writer.WriteLine("T_JUDGE_AIR\t" + recAir);
            writer.WriteLine("T_JUDGE_FLK\t" + recFlk);
            writer.WriteLine("T_JUDGE_ALL\t" + (recTap + recHld + recSld + recAir + recFlk));

            int allTicks = noteLines.Any() ? noteLines.Max(n => n.Tick) : 0;
            long msecFirst = 0, msecFinal = 0;
            if (noteLines.Any())
            {
                msecFirst = TickToMsec(noteLines.Min(n => n.Tick), book);
                msecFinal = TickToMsec(noteLines.Max(n => n.Tick), book);
            }
            writer.WriteLine("T_FIRST_MSEC\t" + msecFirst);
            writer.WriteLine("T_FIRST_RES\t" + (noteLines.Any() ? int.Parse(this.ConvMath(noteLines.Min(n => n.Tick), false).Split('\t')[1]) : 0));
            writer.WriteLine("T_FINAL_MSEC\t" + msecFinal);
            writer.WriteLine("T_FINAL_RES\t" + int.Parse(this.ConvMath(allTicks, false).Split('\t')[1]));

            int totalJudge = recTap + recHld + recSld + recAir + recFlk;
            int perBin = Math.Max(1, totalJudge / 20);
            for (int i = 0; i < 20; i++)
            {
                int val = (i == 19) ? totalJudge - perBin * 19 : perBin;
                writer.WriteLine(string.Format("T_PROG_{0:D2}\t{1}", i * 5, Math.Max(0, val)));
            }
            writer.WriteLine();
        }

        private long TickToMsec(int tick, ScoreBook book)
        {
            double msec = 0;
            int lastTick = 0;
            double lastBpm = 120;
            var bpms = book.Score.Events.BpmChangeEvents.OrderBy(e => e.Tick).ToList();
            foreach (var bpm in bpms)
            {
                if (bpm.Tick >= tick) break;
                msec += (bpm.Tick - lastTick) * 60000.0 / (lastBpm * book.Score.TicksPerBeat);
                lastTick = bpm.Tick;
                lastBpm = bpm.Bpm;
            }
            msec += (tick - lastTick) * 60000.0 / (lastBpm * book.Score.TicksPerBeat);
            return (long)Math.Round(msec);
        }

        /// <summary>
        /// 将 Ched tick 转换为绝对 C2S position（基于 384 分辨率），
        /// 确保每个 tick 只经过一次 rounding，消除相邻段间的精度间隙。
        /// </summary>
        private int ToC2sPosition(int tick)
        {
            int TPS = this.TicksPerBeat * 4;
            int measurePos = (int)Math.Round((float)(tick % TPS) / (float)TPS * 384f);
            return tick / TPS * 384 + measurePos;
        }

        public string ConvMath(int req, bool? mode = null)
        {
            int TicksPerSection = this.TicksPerBeat * 4;
            bool value = mode.HasValue ? mode.Value : false;
            string res;
            if (value) // Duration mode
            {
                // 使用 Math.Round 代替 (int) 截断，避免 C2S 384 精度下累计误差超过 ±2 Ched tick 容差
                // 每个 C2S position 单位 = 5 Ched ticks，四舍五入后最坏误差 ±2.5 Ched ticks
                res = ((int)Math.Round((float)req / (float)TicksPerSection * 384f)).ToString();
            }
            else // Measure & Position mode
            {
                // 同样使用 Math.Round 避免截断误差导致 segment 间出现 5 tick 间隙
                res = (req / TicksPerSection + 1).ToString() + "\t" + ((int)Math.Round((float)(req % TicksPerSection) / (float)TicksPerSection * 384f)).ToString();
            }
            return res;
        }

        private static string GetAirTag(VerticalAirDirection vert, HorizontalAirDirection horiz)
        {
            if (vert == VerticalAirDirection.Up)
            {
                switch (horiz)
                {
                    case HorizontalAirDirection.Center: return "AIR";
                    case HorizontalAirDirection.Left: return "AUL";
                    case HorizontalAirDirection.Right: return "AUR";
                }
            }
            else
            {
                switch (horiz)
                {
                    case HorizontalAirDirection.Center: return "ADW";
                    case HorizontalAirDirection.Left: return "ADL";
                    case HorizontalAirDirection.Right: return "ADR";
                }
            }
            return "AIR";
        }

        private string GetAirParentType(IAirable parent, NoteCollection notes)
        {
            if (parent == null) return "???"; // should be caught by ValidateAirParentNotes
            if (parent is ExTap) return "CHR";
            if (parent is Tap) return "TAP";
            if (parent is Flick) return "FLK";
            if (parent is Hold.StartTap || parent is Hold.EndTap || parent is Hold) return "HLD";
            if (parent is Slide.StartTap || parent is Slide.StepTap || parent is Slide) return "SLD";
            // 官方格式允许把 AirSlide 写在 DAMAGE（地雷, MNE）上
            if (parent is Damage) return "MNE";
            return "???";
        }

        public ScoreBook RemoveDuplicatedAir(ScoreBook book)
        {
            var airs = book.Score.Notes.Airs;
            var airholds = book.Score.Notes.AirActions;
            var airslides = book.Score.Notes.AirSlides;
            // 收集所有 AirAction 和 AirSlide 的父音符
            var parentNoteSet = new HashSet<IAirable>(
                from airhold in airholds select airhold.ParentNote);
            foreach (var airslide in airslides)
            {
                if (airslide.ParentNote != null)
                    parentNoteSet.Add(airslide.ParentNote);
            }

            // 移除与 AirAction 或 AirSlide 共享父音符的短 Air
            airs.RemoveAll(air => parentNoteSet.Contains(air.ParentNote));
            return book;
        }


        private void ValidateAirParentNotes(ScoreBook book)
        {
            var errors = new System.Collections.Generic.List<string>();
            var notes = book.Score.Notes;

            foreach (var air in notes.Airs)
                if (air.ParentNote == null)
                    errors.Add(string.Format("Air Tick={0} LaneIndex={1} Width={2}: ParentNote is null",
                        air.Tick, air.LaneIndex, air.Width));
            foreach (var action in notes.AirActions)
                if (action.ParentNote == null)
                    errors.Add(string.Format("AirAction StartTick={0}: ParentNote is null",
                        action.StartTick));
            foreach (var slide in notes.AirSlides)
                if (slide.ParentNote == null)
                    errors.Add(string.Format("AirSlide StartTick={0}: ParentNote is null",
                        slide.StartTick));

            if (errors.Count > 0)
                throw new System.InvalidOperationException(
                    "C2S Export failed: the following Air/AirAction/AirSlide have null ParentNote:\n" +
                    string.Join("\n", errors));
        }

        /// <summary>
        /// 将单个 AirSlide 的所有 ASD/ASC 段加入 noteLines，并保留父实例与段序号。
        /// 最终输出仍按时间线排序，因此中间时刻可正常插入其他音符。
        /// </summary>
        private void EmitAirSlideLines(AirSlide airSlide, Score score, List<C2sNoteLine> noteLines, bool imageColors = false)
        {
            var sortedNotes = airSlide.AirSlideNotes.OrderBy(n => n.Tick).ToList();
            if (sortedNotes.Count == 0) return;

            string baseParentType = GetAirParentType(airSlide.ParentNote, score.Notes);
            string prevTag = "ASD";

            for (int i = 0; i < sortedNotes.Count; i++)
            {
                var note = sortedNotes[i];
                int fromTick = (i == 0) ? airSlide.StartTick : sortedNotes[i - 1].Tick;
                int toTick = note.Tick;
                int durTicks = toTick - fromTick;

                int fromLane = (i == 0) ? airSlide.StartLaneIndex : sortedNotes[i - 1].LaneIndex;
                int toLane = note.LaneIndex;
                int fromWidth = (i == 0) ? airSlide.StartWidth : sortedNotes[i - 1].Width;
                int toWidth = note.Width;
                float fromHeight = (i == 0) ? airSlide.StartHeight : sortedNotes[i - 1].Height;
                float toHeight = note.Height;

                string tag = note.Visible ? "ASD" : "ASC";
                string parentType = (i == 0) ? baseParentType : prevTag;
                string colorCode = (i == 0) ? (imageColors ? ToImageColor(airSlide.LaneColor) : LaneColorHelper.ToC2sCode(airSlide.LaneColor)) : "DEF";

                int fromC2sPos = ToC2sPosition(fromTick);
                int toC2sPos = ToC2sPosition(toTick);
                int durC2s = toC2sPos - fromC2sPos;
                AddNoteLine(noteLines, fromTick, string.Format("{0}\t{1}\t{2}\t{3}\t{4}\t{5:F1}\t{6}\t{7}\t{8}\t{9:F1}\t{10}",
                    tag, this.ConvMath(fromTick, false), fromLane, fromWidth, parentType,
                    fromHeight, durC2s, toLane, toWidth, toHeight, colorCode), airSlide.ParentNote, AirSlidePhase, i);
                prevTag = tag;
            }
        }

        private static string ToImageColor(Color color, string defaultToken = "DEF")
        {
            if (color.IsEmpty) return defaultToken;
            if (color.A == 0) return "NON";
            string code = LaneColorHelper.ToC2sCode(color);
            if (code != "DEF") return code;
            return "#" + (color.A == 255 ? "" : color.A.ToString("X2"))
                + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        private void BakeAllSlides(ScoreBook book)
        {
            foreach (var slide in book.Score.Notes.Slides.ToList())
            {
                if (slide.IsFitCurve)
                {
                    BakeFitZigzag(book.Score.Notes.Slides, slide);
                }
                else if (slide.StepNotes.Any(p => p.IsCurve))
                {
                    BakeSlideCurves(slide);
                }
            }
        }

        private void BakeFitZigzag(List<Slide> slides, Slide source)
        {
            var generated = source.BakeFitZigzag();
            if (generated.Count == 0) return;

            if (operationManager != null)
            {
                operationManager.InvokeAndPush(new ConvertFitSlideOperation(slides, source, generated));
            }
            else
            {
                int sourceIndex = slides.IndexOf(source);
                slides.Remove(source);
                slides.InsertRange(Math.Max(0, sourceIndex), generated);
            }
        }

        private void BakeSlideCurves(Slide slide)
        {
            var originalStepTaps = slide.StepNotes.ToList();
            if (originalStepTaps.Count == 0) return;

            List<Slide.StepTap> bakedStepTaps = slide.BakeCurves();

            if (operationManager != null)
            {
                var op = new ConvertBezierSlideOperation(slide, originalStepTaps, bakedStepTaps);
                operationManager.InvokeAndPush(op);
            }
            else
            {
                slide.StepNotes.Clear();
                slide.StepNotes.AddRange(bakedStepTaps);
            }
        }

        public void BakeAllAirSlides(ScoreBook book)
        {
            foreach (var airSlide in book.Score.Notes.AirSlides)
            {
                if (airSlide.IsFitCurve || airSlide.AirSlideNotes.Any(p => p.IsCurve))
                {
                    BakeAirSlideCurves(airSlide);
                }
            }
        }

        private void BakeAirSlideCurves(AirSlide airSlide)
        {
            var originalNotes = airSlide.AirSlideNotes.ToList();
            if (originalNotes.Count == 0) return;

            List<AirSlideNote> bakedNotes;
            if (airSlide.IsFitCurve)
            {
                bakedNotes = airSlide.BakeFitCurve();
            }
            else
            {
                bakedNotes = airSlide.BakeCurves();
            }

            if (operationManager != null)
            {
                var op = new ConvertBezierAirSlideOperation(airSlide, originalNotes, bakedNotes);
                operationManager.InvokeAndPush(op);
            }
            else
            {
                airSlide.AirSlideNotes.Clear();
                airSlide.AirSlideNotes.AddRange(bakedNotes);
                if (airSlide.IsFitCurve)
                {
                    airSlide.IsFitCurve = false;
                }
            }
        }

        #region C2S Check 辅助方法

        /// <summary>
        /// 烘焙滑条和AirSlide的贝塞尔曲线控制点，并返回音符字典。
        /// </summary>
        public Dictionary<int, string> ConvertNotes(ScoreBook book)
        {
            BakeAllSlides(book);
            BakeAllAirSlides(book);
            return new Dictionary<int, string>();
        }

        /// <summary>
        /// 去除重复的短音符（Tap/ExTap/Flick），在同一 tick/lane/width 下只保留一个。
        /// </summary>
        public void RemoveDuplicatedShortNotes(ScoreBook book)
        {
            var notes = book.Score.Notes;

            // 去重 Tap
            var tapDups = notes.Taps
                .GroupBy(t => new { t.Tick, t.LaneIndex, t.Width })
                .Where(g => g.Count() > 1)
                .SelectMany(g => g.Skip(1))
                .ToList();
            notes.Taps.RemoveAll(t => tapDups.Contains(t));

            // 去重 ExTap
            var exTapDups = notes.ExTaps
                .GroupBy(t => new { t.Tick, t.LaneIndex, t.Width })
                .Where(g => g.Count() > 1)
                .SelectMany(g => g.Skip(1))
                .ToList();
            notes.ExTaps.RemoveAll(t => exTapDups.Contains(t));

            // 去重 Flick
            var flickDups = notes.Flicks
                .GroupBy(t => new { t.Tick, t.LaneIndex, t.Width })
                .Where(g => g.Count() > 1)
                .SelectMany(g => g.Skip(1))
                .ToList();
            notes.Flicks.RemoveAll(t => flickDups.Contains(t));
        }

        /// <summary>
        /// Marks legacy ExTap-overlap long notes as EX start without removing the ExTap.
        /// </summary>
        public List<string> GetHxdHoldInfos(ScoreBook book)
        {
            var score = book.Score;
            var result = new List<string>();

            // 收集 ExTap 位置
            var exTapPositions = new HashSet<Tuple<int, int, int>>();
            foreach (var e in score.Notes.ExTaps)
                exTapPositions.Add(Tuple.Create(e.Tick, e.LaneIndex, e.Width));

            foreach (var hold in score.Notes.Holds)
            {
                var key = Tuple.Create(hold.StartTick, hold.LaneIndex, hold.Width);
                if (exTapPositions.Contains(key) && !hold.IsExStart)
                {
                    hold.IsExStart = true;
                    result.Add(string.Format("EXStart Hold at Tick={0}, Lane={1}, Width={2}, Duration={3}",
                        hold.StartTick, hold.LaneIndex, hold.Width, hold.Duration));
                }
            }

            foreach (var slide in score.Notes.Slides)
            {
                var key = Tuple.Create(slide.StartTick, slide.StartLaneIndex, slide.StartWidth);
                if (exTapPositions.Contains(key) && !slide.IsExStart)
                {
                    slide.IsExStart = true;
                    result.Add(string.Format("EXStart Slide at Tick={0}, Lane={1}, Width={2}, Duration={3}",
                        slide.StartTick, slide.StartLaneIndex, slide.StartWidth, slide.GetDuration()));
                }
            }

            return result;
        }

        /// <summary>
        /// 以 C2S 格式导出到指定文件路径（委托给 Export 方法）。
        /// </summary>
        public void ExportC2sFormat(string path, ScoreBook book)
        {
            Export(path, book);
        }

        #endregion

    }
}
