using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    [SlideProcessingPlugin(AtCursor = true)]
    public class SlideSplitter : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideSplitter;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            int cutTick = range.StartTick;
            bool modified = false;
            var targets = score.Notes.Slides.Where(p => p.StartTick < cutTick && SlideEditHelper.GetEndTick(p) > cutTick);
            foreach (var slide in targets.ToList())
            {
                // カーソル位置に中継点が存在しなければ処理しない（曲線制御点は端点にできない）
                int offset = cutTick - slide.StartTick;
                var atCut = slide.StepNotes.Where(p => p.TickOffset == offset).ToList();
                if (atCut.Count == 0 || atCut.Any(p => p.IsCurve)) continue;
                var cutStep = atCut[0];
                // 分割后的起点宽度必须 >= 1
                if (cutStep.Width < 1) continue;

                var ordered = slide.StepNotes.OrderBy(p => p.TickOffset).ToList();

                var first = slide.CloneWithoutSteps();
                foreach (var p in ordered.TakeWhile(q => q.TickOffset <= offset))
                {
                    first.AddStep(p.TickOffset, p.LaneIndex, p.Width, p.IsVisible, p.CurveType);
                }
                first.StepNotes[first.StepNotes.Count - 1].IsVisible = true;
                SlideEditHelper.ClipExSide(slide, first, first.StartTick, cutTick);

                var second = slide.CloneWithoutSteps();
                second.StartTick = cutTick;
                second.IsExStart = false;
                second.SetPosition(cutStep.LaneIndex, cutStep.Width);
                foreach (var p in ordered.Where(q => q.TickOffset > offset))
                {
                    second.AddStep(p.TickOffset - offset, p.LaneIndex, p.Width, p.IsVisible, p.CurveType);
                }
                SlideEditHelper.ClipExSide(slide, second, cutTick, SlideEditHelper.GetEndTick(slide));

                SlideEditHelper.SplitBoundNotes(score, slide, first, second, cutTick);

                score.Notes.Slides.Add(first);
                score.Notes.Slides.Add(second);
                score.Notes.Slides.Remove(slide);
                modified = true;
            }
            if (modified) args.UpdateScore(score);
        }
    }
}
