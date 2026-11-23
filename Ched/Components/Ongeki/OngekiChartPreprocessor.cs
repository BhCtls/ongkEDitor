using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Core.Notes;
using Ched.UI.Operations;

namespace Ched.Components.Ongeki
{
    /// <summary>
    /// Ongeki 检查与导出前的预处理：烘焙 Slide 曲线 / Fit，去除重复的短音符。
    /// </summary>
    public class OngekiChartPreprocessor
    {
        /// <summary>给定时，烘焙结果以可撤销操作的形式记录；为 null 时直接修改谱面。</summary>
        public OperationManager OperationManager { get; set; }

        /// <summary>
        /// 烘焙所有曲线 Slide（普通曲线替换中继点，Slide-Fit 替换为 zigzag Slide）。
        /// keepCurves 为 true 时只烘焙 Fit，曲线控制点保留给导出（OngekiFumenEditor 格式写成曲线控制点）。
        /// </summary>
        public void BakeAllSlides(ScoreBook book, bool keepCurves = false)
        {
            foreach (var slide in book.Score.Notes.Slides.ToList())
            {
                if (slide.IsFit)
                    BakeFitZigzag(book.Score.Notes.Slides, slide);
                else if (!keepCurves && slide.IsRgbSplit)
                    BakeRgbStrands(book.Score.Notes, slide);
                else if (!keepCurves && slide.StepNotes.Any(p => p.IsCurve))
                    BakeSlideCurves(slide);
            }
        }

        /// <summary>有 RGB 手柄的普通 Slide 拆成红 / 绿 / 蓝单色 Slide，绑定音符随之改绑。</summary>
        private void BakeRgbStrands(NoteCollection notes, Slide source)
        {
            var generated = source.BakeRgbStrands();
            if (generated.Count == 0) return;

            var operation = new ConvertRgbSlideOperation(notes, source, generated);
            if (OperationManager != null)
                OperationManager.InvokeAndPush(operation);
            else
                operation.Redo();
        }

        private void BakeFitZigzag(List<Slide> slides, Slide source)
        {
            var generated = source.BakeFitZigzag();
            if (generated.Count == 0) return;

            if (OperationManager != null)
            {
                OperationManager.InvokeAndPush(new ConvertFitSlideOperation(slides, source, generated));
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

            if (OperationManager != null)
            {
                OperationManager.InvokeAndPush(new ConvertBezierSlideOperation(slide, originalStepTaps, bakedStepTaps));
            }
            else
            {
                slide.StepNotes.Clear();
                slide.StepNotes.AddRange(bakedStepTaps);
            }
        }

        /// <summary>
        /// 去除重复的短音符（Tap / ExTap(BELL) / Flick），同一 tick/lane/width 只保留一个。
        /// </summary>
        public void RemoveDuplicatedShortNotes(ScoreBook book)
        {
            var notes = book.Score.Notes;
            RemoveDuplicates(notes.Taps);
            RemoveDuplicates(notes.ExTaps);
            RemoveDuplicates(notes.Flicks);
        }

        private static void RemoveDuplicates<T>(List<T> list) where T : TappableBase
        {
            var seen = new HashSet<Tuple<int, int, int>>();
            list.RemoveAll(p => !seen.Add(Tuple.Create(p.Tick, p.LaneIndex, p.Width)));
        }
    }
}
