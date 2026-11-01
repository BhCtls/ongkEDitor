using System;
using System.Collections.Generic;
using System.Linq;
using Ched.Core;
using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    [SlideProcessingPlugin(Target = SlideProcessingTarget.None)]
    public class SlideHolePuncher : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideHolePuncher;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();

            int selMinTick = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int selMaxTick = Math.Max(range.StartTick, range.StartTick + range.Duration);
            bool isPointSelection = selMaxTick == selMinTick;
            if (selMaxTick - selMinTick < 2 && !isPointSelection) return;

            int selLaneStart = range.StartLaneIndex;
            int selLaneEnd = range.StartLaneIndex + range.SelectedLanesCount;
            if (selLaneEnd <= selLaneStart) return;

            const int pad = 5;

            foreach (var slide in score.Notes.Slides.ToList())
            {
                int slideEndTick = GetSlideEndTick(slide);
                if (slideEndTick <= selMinTick || slide.StartTick >= selMaxTick) continue;

                // Compute 4 timestamps
                int t1 = Math.Max(slide.StartTick + 5, selMinTick - pad);
                int t2 = Math.Max(slide.StartTick + 5, selMinTick);
                int t3 = Math.Min(slideEndTick - 5, selMaxTick);
                int t4 = Math.Min(slideEndTick - 5, selMaxTick + pad);
                if (t2 > t3 || (t2 == t3 && !isPointSelection)) continue;

                // Get slide's lane position at t2 (selection start) for validation
                var t2Pos = InterpolateSlidePosition(slide, t2);
                if (t2Pos == null) continue;
                int slideLane2 = t2Pos.Item1;
                int slideWidth2 = t2Pos.Item2;
                int slideLaneEnd2 = slideLane2 + slideWidth2;

                // Must have some overlap
                if (slideLaneEnd2 <= selLaneStart || slideLane2 >= selLaneEnd) continue;
                // Selection must NOT fully contain the slide
                if (slideLane2 >= selLaneStart && slideLaneEnd2 <= selLaneEnd) continue;

                // Determine surviving side: compute overlap at t2
                int leftSurvive2 = selLaneStart - slideLane2;
                int rightSurvive2 = slideLaneEnd2 - selLaneEnd;
                // Keep the larger surviving side; if both ≥ 1, cut the smaller side
                if (leftSurvive2 <= 0 && rightSurvive2 <= 0) continue;
                bool cutLeft = leftSurvive2 >= rightSurvive2;

                // Interpolate all positions
                var t1Pos = InterpolateSlidePosition(slide, t1);
                var t3Pos = InterpolateSlidePosition(slide, t3);
                var t4Pos = InterpolateSlidePosition(slide, t4);
                if (t1Pos == null || t3Pos == null || t4Pos == null) continue;

                // Compute cut positions at each boundary using that boundary's natural position
                var t2Cut = CutLaneRange(t2Pos.Item1, t2Pos.Item2, selLaneStart, selLaneEnd, cutLeft);
                var t3Cut = CutLaneRange(t3Pos.Item1, t3Pos.Item2, selLaneStart, selLaneEnd, cutLeft);

                var existingTicks = new HashSet<int>(slide.StepNotes.Select(p => p.TickOffset));
                var newSteps = new List<Slide.StepTap>();

                void AddStep(int absTick, int laneIndex, int width)
                {
                    int relTick = absTick - slide.StartTick;
                    if (relTick <= 0) return;
                    if (!existingTicks.Add(relTick)) return;

                    int laneOff = laneIndex - slide.StartLaneIndex;
                    int wc = width - slide.StartWidth;

                    // Validate bounds
                    int actualLane = slide.StartLaneIndex + laneOff;
                    int actualWidth = slide.StartWidth + wc;
                    if (actualLane < 0 || actualLane + actualWidth > Constants.LanesCount) return;
                    if (actualWidth < 1) return;

                    newSteps.Add(new Slide.StepTap(slide)
                    {
                        TickOffset = relTick,
                        LaneIndexOffset = laneOff,
                        WidthChange = wc,
                        IsVisible = false // all 4 nodes are invisible
                    });
                }

                AddStep(t1, t1Pos.Item1, t1Pos.Item2);
                AddStep(t2, t2Cut.Item1, t2Cut.Item2);
                AddStep(t3, t3Cut.Item1, t3Cut.Item2);
                AddStep(t4, t4Pos.Item1, t4Pos.Item2);

                foreach (var step in newSteps.OrderBy(p => p.TickOffset))
                {
                    slide.StepNotes.Add(step);
                }
            }

            args.UpdateScore(score);
        }

        /// <summary>
        /// Returns the surviving (laneIndex, width) after cutting out the selection.
        /// cutLeft=true: keep the left side, cut right. false: keep the right side, cut left.
        /// </summary>
        private static Tuple<int, int> CutLaneRange(int slideLane, int slideWidth,
            int selStart, int selEnd, bool cutLeft)
        {
            int slideEnd = slideLane + slideWidth;
            if (cutLeft)
            {
                // Survive on the left: keep [slideLane, selStart)
                int newLane = slideLane;
                int newWidth = selStart - slideLane;
                if (newWidth < 1) newWidth = 1;
                return Tuple.Create(newLane, newWidth);
            }
            else
            {
                // Survive on the right: keep [selEnd, slideEnd)
                int newLane = selEnd;
                int newWidth = slideEnd - selEnd;
                if (newWidth < 1)
                {
                    newWidth = 1;
                    newLane = slideEnd - 1;
                }
                return Tuple.Create(newLane, newWidth);
            }
        }

        private static int GetSlideEndTick(Slide slide)
        {
            var lastStep = slide.StepNotes.OrderByDescending(p => p.TickOffset).FirstOrDefault();
            if (lastStep == null) return slide.StartTick;
            return slide.StartTick + lastStep.TickOffset;
        }

        /// <summary>
        /// Linearly interpolates the slide's absolute (LaneIndex, Width) at absTick.
        /// </summary>
        private static Tuple<int, int> InterpolateSlidePosition(Slide slide, int absTick)
        {
            int slideEnd = GetSlideEndTick(slide);
            if (absTick < slide.StartTick || absTick > slideEnd) return null;

            int relTick = absTick - slide.StartTick;
            var visibleAnchors = slide.StepNotes
                .Where(p => p.IsVisible && !p.IsCurve)
                .OrderBy(p => p.TickOffset)
                .ToList();

            int beforeOff = 0, beforeLane = 0, beforeWidth = 0;
            int afterOff = slideEnd - slide.StartTick;
            int afterLane = 0, afterWidth = 0;

            if (visibleAnchors.Count > 0)
            {
                var last = visibleAnchors.Last();
                afterOff = last.TickOffset;
                afterLane = last.LaneIndexOffset;
                afterWidth = last.WidthChange;
            }

            foreach (var step in visibleAnchors)
            {
                if (step.TickOffset <= relTick)
                {
                    beforeOff = step.TickOffset;
                    beforeLane = step.LaneIndexOffset;
                    beforeWidth = step.WidthChange;
                }
                if (step.TickOffset >= relTick)
                {
                    afterOff = step.TickOffset;
                    afterLane = step.LaneIndexOffset;
                    afterWidth = step.WidthChange;
                    break;
                }
            }

            float span = afterOff - beforeOff;
            float t = span > 0 ? (relTick - beforeOff) / span : 0;
            t = Math.Max(0, Math.Min(1, t));

            int absLane = slide.StartLaneIndex + (int)Math.Round(beforeLane + (afterLane - beforeLane) * t);
            int absWidth = slide.StartWidth + (int)Math.Round(beforeWidth + (afterWidth - beforeWidth) * t);

            return Tuple.Create(absLane, absWidth);
        }
    }
}
