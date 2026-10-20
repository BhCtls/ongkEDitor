using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    public class SlideKnitter : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideKnitter;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            int selMin = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int selMax = Math.Max(range.StartTick, range.StartTick + range.Duration);
            var slides = score.Notes.Slides
                .Where(p => p.StartTick < selMax && p.StartTick + p.GetDuration() > selMin);

            foreach (var slide in slides)
            {
                KnitSlide(slide);
            }

            var airSlides = score.Notes.AirSlides
                .Where(p => p.StartTick < selMax && p.StartTick + p.GetDuration() > selMin);

            foreach (var airSlide in airSlides)
            {
                KnitAirSlide(airSlide);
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

        private static void KnitAirSlide(AirSlide airSlide)
        {
            var notes = airSlide.AirSlideNotes.OrderBy(p => p.Tick).ToList();
            if (notes.Count < 2) return;

            int initInterval = notes[0].Tick - airSlide.StartTick;
            if (initInterval <= 0) return;

            int cycleStepCount = 0;
            for (int i = 0; i < notes.Count; i++)
            {
                if (notes[i].Tick != airSlide.StartTick + initInterval * (i + 1)) break;
                cycleStepCount++;
            }
            if (cycleStepCount == 0) return;

            var cycleSteps = notes.Take(cycleStepCount).Select(p =>
                new AirSlideStepTemplate(p.LaneIndex, p.Width, p.Height, p.Visible)).ToList();

            int duration = notes[notes.Count - 1].Tick - airSlide.StartTick;
            var existingTicks = new HashSet<int>(notes.Select(p => p.Tick));
            for (int pos = initInterval * (cycleStepCount + 1); pos < duration; pos += initInterval)
            {
                int tick = airSlide.StartTick + pos;
                if (existingTicks.Contains(tick)) continue;

                var template = cycleSteps[(pos / initInterval - 1) % cycleSteps.Count];
                var note = new AirSlideNote
                {
                    Tick = tick,
                    Height = template.Height,
                    Visible = template.IsVisible
                };
                note.SetPosition(template.LaneIndex, template.Width);
                airSlide.AirSlideNotes.Add(note);
                existingTicks.Add(tick);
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

        private class AirSlideStepTemplate
        {
            public int LaneIndex { get; }

            public int Width { get; }

            public float Height { get; }

            public bool IsVisible { get; }

            public AirSlideStepTemplate(int laneIndex, int width, float height, bool isVisible)
            {
                LaneIndex = laneIndex;
                Width = width;
                Height = height;
                IsVisible = isVisible;
            }
        }
    }
}
