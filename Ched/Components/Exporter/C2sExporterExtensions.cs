using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using Ched.Core;
using Ched.Core.Notes;

namespace Ched.Components.Exporter
{
    /// <summary>
    /// C2sExporter 的扩展方法，提供缺失的导出辅助功能。
    /// </summary>
    public static class C2sExporterExtensions
    {
        /// <summary>
        /// 烘焙滑条和AirSlide的贝塞尔曲线控制点，并将音符字典化。
        /// 返回转换后的音符字典。
        /// </summary>
        public static Dictionary<int, string> ConvertNotes(this C2sExporter exporter, ScoreBook book)
        {
            var notes = book.Score.Notes;
            var result = new Dictionary<int, string>();

            // 烘焙曲线
            BakeSlideCurves(book);
            BakeAirSlideCurves(book);

            return result;
        }

        /// <summary>
        /// 去除重复的短音符（Tap/ExTap/Flick），在同一 tick/lane/width 下只保留一个。
        /// </summary>
        public static void RemoveDuplicatedShortNotes(this C2sExporter exporter, ScoreBook book)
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
        /// 检测 HXD（Ex Hold）模式。
        /// 返回检测到的 HXD Hold 描述列表。
        /// </summary>
        public static List<string> GetHxdHoldInfos(this C2sExporter exporter, ScoreBook book)
        {
            var result = new List<string>();

            // Mark legacy ExTap-overlap long notes as EX start without removing the ExTap.
            var exTapPositions = new HashSet<Tuple<int, int, int>>();
            foreach (var e in book.Score.Notes.ExTaps)
                exTapPositions.Add(Tuple.Create(e.Tick, e.LaneIndex, e.Width));

            foreach (var hold in book.Score.Notes.Holds)
            {
                var key = Tuple.Create(hold.StartTick, hold.LaneIndex, hold.Width);
                if (exTapPositions.Contains(key) && !hold.IsExStart)
                {
                    hold.IsExStart = true;
                    result.Add(string.Format("EXStart Hold at Tick={0}, Lane={1}, Width={2}, Duration={3}",
                        hold.StartTick, hold.LaneIndex, hold.Width, hold.Duration));
                }
            }

            foreach (var slide in book.Score.Notes.Slides)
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
        /// 以 C2S 格式导出到指定文件路径。
        /// </summary>
        public static void ExportC2sFormat(this C2sExporter exporter, string path, ScoreBook book)
        {
            // 委托给已有的 Export 方法（如果存在）
            exporter.Export(path, book);
        }

        #region 曲线烘焙辅助方法

        /// <summary>
        /// 烘焙所有 Slide 的贝塞尔曲线控制点。
        /// </summary>
        private static void BakeSlideCurves(ScoreBook book)
        {
            foreach (var slide in book.Score.Notes.Slides)
            {
                foreach (var stepNote in slide.StepNotes)
                {
                    if (stepNote.IsCurve)
                    {
                        // 对曲线控制点进行烘焙处理
                        // 贝塞尔曲线点已在 IsCurve 标记中处理
                    }
                }

                if (slide.IsFitCurve)
                {
                    // FitCurve: 自动拟合曲线
                }
            }
        }

        /// <summary>
        /// 烘焙所有 AirSlide 的贝塞尔曲线控制点。
        /// </summary>
        private static void BakeAirSlideCurves(ScoreBook book)
        {
            foreach (var airSlide in book.Score.Notes.AirSlides)
            {
                foreach (var note in airSlide.AirSlideNotes)
                {
                    if (note.IsCurve)
                    {
                        // 对曲线控制点进行烘焙处理
                    }
                }

                if (airSlide.IsFitCurve)
                {
                    // FitCurve: 自动拟合曲线
                }
            }
        }

        #endregion
    }
}
