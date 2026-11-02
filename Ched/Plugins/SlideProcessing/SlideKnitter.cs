using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    [SlideProcessingPlugin]
    public class SlideKnitter : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideKnitter;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            int selMin = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int selMax = Math.Max(range.StartTick, range.StartTick + range.Duration);
            // 右键时只处理被右键的 Slide，主菜单时处理与选区时间重叠的 Slide
            var slides = SlideEditHelper.SelectTargets(args, score,
                p => p.StartTick < selMax && p.StartTick + p.GetDuration() > selMin);

            foreach (var slide in slides)
            {
                KnitSlide(slide);
            }

            args.UpdateScore(score);
        }

        private static void KnitSlide(Slide slide)
        {
            var steps = slide.StepNotes.OrderBy(p => p.TickOffset).ToList();
            if (steps.Count < 2) return;

            int initInterval = steps[0].TickOffset;
            if (initInterval <= 0) return;

            int cycleStepCount = 0;
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].TickOffset != initInterval * (i + 1)) break;
                cycleStepCount++;
            }
            if (cycleStepCount == 0) return;

            // 起点只负责连接第一段，后续循环从第一个台阶点重新开始。
            var cycleSteps = steps.Take(cycleStepCount).Select(p =>
                new StepTemplate(p.LaneIndexOffset, p.WidthChange, p.IsVisible)).ToList();

            int duration = steps[steps.Count - 1].TickOffset;
            var existingTicks = new HashSet<int>(steps.Select(p => p.TickOffset));
            for (int pos = initInterval * (cycleStepCount + 1); pos < duration; pos += initInterval)
            {
                if (existingTicks.Contains(pos)) continue;

                var template = cycleSteps[(pos / initInterval - 1) % cycleSteps.Count];
                var step = new Slide.StepTap(slide)
                {
                    TickOffset = pos,
                    IsVisible = template.IsVisible
                };
                step.SetPosition(template.LaneIndexOffset, template.WidthChange);
                slide.StepNotes.Add(step);
                existingTicks.Add(pos);
            }
        }

        private class StepTemplate
        {
            public int LaneIndexOffset { get; }

            public int WidthChange { get; }

            public bool IsVisible { get; }

            public StepTemplate(int laneIndexOffset, int widthChange, bool isVisible)
            {
                LaneIndexOffset = laneIndexOffset;
                WidthChange = widthChange;
                IsVisible = isVisible;
            }
        }

    }
}
