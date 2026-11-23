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
        private const int StandalonePhase = 40;

        private sealed class C2sNoteLine
        {
            public int Tick { get; set; }
            public string Text { get; set; }
            public INotePosition Parent { get; set; }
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

            // 去重逻辑: Flick > ExTap > Tap
            var occupiedPositions = new HashSet<Tuple<int, int, int>>();
            
            // FLK
            foreach (var f in score.Notes.Flicks)
            {
                var key = Tuple.Create(f.Tick, f.LaneIndex, f.Width);
                if (occupiedPositions.Add(key))
                    AddNoteLine(noteLines, f.Tick, string.Format("FLK\t{0}\t{1}\t{2}\tL", this.ConvMath(f.Tick, false), f.LaneIndex, f.Width), f, ParentLinePhase);
            }
            // CHR
            foreach (var e in score.Notes.ExTaps)
            {
                var key = Tuple.Create(e.Tick, e.LaneIndex, e.Width);
                if (occupiedPositions.Add(key))
                    AddNoteLine(noteLines, e.Tick, string.Format("CHR\t{0}\t{1}\t{2}\tUP", this.ConvMath(e.Tick, false), e.LaneIndex, e.Width), e, ParentLinePhase);
            }
            // TAP
            foreach (var t in score.Notes.Taps)
            {
                var key = Tuple.Create(t.Tick, t.LaneIndex, t.Width);
                if (occupiedPositions.Add(key))
                    AddNoteLine(noteLines, t.Tick, string.Format("TAP\t{0}\t{1}\t{2}", this.ConvMath(t.Tick, false), t.LaneIndex, t.Width), t, ParentLinePhase);
            }
            // MNE (DAMAGE / 地雷)
            foreach (var d in score.Notes.Damages)
            {
                var key = Tuple.Create(d.Tick, d.LaneIndex, d.Width);
                AddNoteLine(noteLines, d.Tick, string.Format("MNE\t{0}\t{1}\t{2}", this.ConvMath(d.Tick, false), d.LaneIndex, d.Width), d, ParentLinePhase);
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
            }

            // SLD / SXD / SLC / SXC (修复：改用debug相邻段格式，保留SXD扩展)
            foreach (var slide in score.Notes.Slides)
            {
                // 激光不是 C2S 的 Slide：只写入图片用 C2S，由 MarisaChartImageExporter 识别
                if (slide.IsBeam && !imageColors) continue;
                // 彩色线（CLS）不是 C2S 的 Slide
                if (slide.IsColorful) continue;
                var steps = slide.StepNotes.OrderBy(s => s.TickOffset).ToList();
                int tempTick = slide.StartTick;
                int tempLaneIndex = slide.StartLaneIndex;
                int tempWidth = slide.StartWidth;
                INotePosition segmentStartParent = slide.StartNote;
                bool isCharm = slide.IsExStart;
                Color centerlineColor = slide.CenterlineColor;
                bool lacksGreen = slide.Variant == SlideVariant.Normal && !slide.HasLine(LineKind.Green);
                string centerlineToken = lacksGreen || (!centerlineColor.IsEmpty && centerlineColor.A == 0)
                    ? "NCL"
                    : imageColors ? ToImageColor(centerlineColor, "SLD") : "SLD";
                // 变体仅写入图片用 C2S，由 MarisaChartImageExporter 识别
                if (imageColors && slide.Variant == SlideVariant.Field)
                    centerlineToken = Ched.UI.MarisaChartImageExporter.FieldPinkPurpleToken;
                else if (imageColors && slide.IsBeam)
                    centerlineToken = Ched.UI.MarisaChartImageExporter.BeamToken;
                // 缺少的红/蓝线（场地 Slide 为缺少的左/右墙）无法用 C2S 表达，仅在图片用 C2S 末尾追加一列，由 MarisaChartImageExporter 识别
                string missingSuffix = imageColors && (slide.Variant == SlideVariant.Normal || slide.IsField) && slide.MissingColor != SlideMissingColor.None
                    ? "\t" + Ched.UI.MarisaChartImageExporter.ToMissingColorToken(slide.MissingColor)
                    : "";
                // 倾斜激光的发射偏移(XUnit)同样写在第 9 列
                if (imageColors && slide.IsBeam && slide.BeamShootOffset != 0)
                    missingSuffix = "\t" + slide.BeamShootOffset.ToString(System.Globalization.CultureInfo.InvariantCulture);

                foreach (var step in steps)
                {
                    int absTick = slide.StartTick + step.TickOffset;
                    int time = absTick - tempTick;
                    
                    // 用绝对 position 差算 duration，消除独立 rounding 导致的间隙
                    int startC2sPos = ToC2sPosition(tempTick);
                    int endC2sPos = ToC2sPosition(absTick);
                    int durC2s = endC2sPos - startC2sPos;
                    
                    // 图片用 C2S 不画 Slide 的中继点：只有最后一个可见节点写成 SLD/SXD（终点标记），其余一律写成不可见的 SLC/SXC
                    bool drawNode = step.IsVisible && (!imageColors || step == steps[steps.Count - 1]);
                    string tag = drawNode ? (isCharm ? "SXD" : "SLD") : (isCharm ? "SXC" : "SLC");
                    // 末列为中线参数：透明色强制写 NCL；默认色写 SLD；图片可写扩展颜色。
                    string centerlineSuffix = "\t" + centerlineToken + missingSuffix;
                    
                    AddNoteLine(noteLines, tempTick, string.Format("{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}{7}",
                        tag, this.ConvMath(tempTick, false), tempLaneIndex, tempWidth,
                        durC2s, step.LaneIndex, step.Width, centerlineSuffix), segmentStartParent, ParentLinePhase);


                    tempTick = absTick;
                    tempLaneIndex = step.LaneIndex;
                    tempWidth = step.Width;
                    segmentStartParent = step;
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
            INotePosition parent, int phase, int segmentIndex = 0)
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
                if (slide.IsFit)
                {
                    BakeFitZigzag(book.Score.Notes.Slides, slide);
                }
                else if (slide.IsRgbSplit)
                {
                    // RGB 手柄：拆成红 / 绿 / 蓝单色 Slide，绑定音符随之改绑
                    var generated = slide.BakeRgbStrands();
                    if (generated.Count == 0) continue;
                    var op = new ConvertRgbSlideOperation(book.Score.Notes, slide, generated);
                    if (operationManager != null) operationManager.InvokeAndPush(op);
                    else op.Redo();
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

        #region C2S Check 辅助方法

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
