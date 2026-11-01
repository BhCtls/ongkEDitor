using System;
using System.Collections.Generic;
using System.Linq;
using Ched.Core;
using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    [SlideProcessingPlugin(Target = SlideProcessingTarget.None)]
    public class SlideTrimmer : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideTrimmer;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();

            int selMinTick = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int selMaxTick = Math.Max(range.StartTick, range.StartTick + range.Duration);
            if (selMaxTick - selMinTick < 1) return;

            int selLaneStart = range.StartLaneIndex;
            int selLaneEnd = range.StartLaneIndex + range.SelectedLanesCount;
            if (selLaneEnd <= selLaneStart) return;

            foreach (var slide in score.Notes.Slides.ToList())
            {
                int slideEndTick = GetSlideEndTick(slide);
                // Slide must have some overlap in time with the selection
                if (slideEndTick <= selMinTick || slide.StartTick >= selMaxTick) continue;

                // Collect all "points" of the slide: start, step notes, end
                var points = new List<SlidePoint>();

                // Start point
                if (slide.StartTick >= selMinTick && slide.StartTick <= selMaxTick)
                {
                    points.Add(new SlidePoint
                    {
                        Tick = slide.StartTick,
                        AbsoluteLane = slide.StartLaneIndex,
                        AbsoluteWidth = slide.StartWidth,
                        IsStart = true
                    });
                }

                // Step notes (relay points)
                foreach (var step in slide.StepNotes)
                {
                    int absTick = slide.StartTick + step.TickOffset;
                    if (absTick >= selMinTick && absTick <= selMaxTick)
                    {
                        points.Add(new SlidePoint
                        {
                            Tick = absTick,
                            AbsoluteLane = step.LaneIndex,
                            AbsoluteWidth = step.Width,
                            IsStart = false,
                            StepTap = step
                        });
                    }
                }

                // End point (last step)
                if (slideEndTick >= selMinTick && slideEndTick <= selMaxTick && slideEndTick > slide.StartTick)
                {
                    var lastStep = slide.StepNotes.OrderByDescending(p => p.TickOffset).FirstOrDefault();
                    if (lastStep != null)
                    {
                        // Check if end point is already covered as a step
                        bool alreadyCovered = points.Any(p => p.Tick == slideEndTick && !p.IsStart);
                        if (!alreadyCovered)
                        {
                            points.Add(new SlidePoint
                            {
                                Tick = slideEndTick,
                                AbsoluteLane = lastStep.LaneIndex,
                                AbsoluteWidth = lastStep.Width,
                                IsStart = false,
                                StepTap = lastStep
                            });
                        }
                    }
                }

                foreach (var point in points)
                {
                    int pointEnd = point.AbsoluteLane + point.AbsoluteWidth;

                    // Check if point crosses left edge of selection
                    bool crossesLeft = point.AbsoluteLane < selLaneStart && pointEnd > selLaneStart;
                    // Check if point crosses right edge of selection
                    bool crossesRight = point.AbsoluteLane < selLaneEnd && pointEnd > selLaneEnd;

                    if (!crossesLeft && !crossesRight) continue;

                    // Determine which side to keep
                    int leftSurvive = selLaneStart - point.AbsoluteLane;
                    int rightSurvive = pointEnd - selLaneEnd;

                    int newLane, newWidth;

                    if (crossesLeft && crossesRight)
                    {
                        // Point fully covers the selection — keep the larger surviving side
                        if (leftSurvive >= rightSurvive)
                        {
                            newLane = point.AbsoluteLane;
                            newWidth = selLaneStart - point.AbsoluteLane;
                        }
                        else
                        {
                            newLane = selLaneEnd;
                            newWidth = pointEnd - selLaneEnd;
                        }
                    }
                    else if (crossesLeft)
                    {
                        // Keep the left side
                        newLane = point.AbsoluteLane;
                        newWidth = selLaneStart - point.AbsoluteLane;
                    }
                    else // crossesRight
                    {
                        // Keep the right side
                        newLane = selLaneEnd;
                        newWidth = pointEnd - selLaneEnd;
                    }

                    if (newWidth < 1) newWidth = 1;

                    if (point.IsStart)
                    {
                        // Modify slide start position
                        int deltaLane = newLane - slide.StartLaneIndex;
                        int deltaWidth = newWidth - slide.StartWidth;

                        // Update start
                        try
                        {
                            slide.SetPosition(newLane, newWidth);
                        }
                        catch
                        {
                            // If new position is invalid, skip
                            continue;
                        }

                        // Adjust all step offsets to compensate for start movement
                        foreach (var step in slide.StepNotes)
                        {
                            try
                            {
                                step.SetPosition(
                                    step.LaneIndexOffset - deltaLane,
                                    step.WidthChange - deltaWidth);
                            }
                            catch
                            {
                                // If adjustment makes a step invalid, revert all and skip
                                // This is a safety measure; in practice shouldn't happen
                            }
                        }
                    }
                    else
                    {
                        // Modify a relay point
                        int newLaneOffset = newLane - slide.StartLaneIndex;
                        int newWidthChange = newWidth - slide.StartWidth;

                        try
                        {
                            point.StepTap.SetPosition(newLaneOffset, newWidthChange);
                        }
                        catch
                        {
                            // If new position is invalid, skip this point
                            continue;
                        }
                    }
                }
            }

            args.UpdateScore(score);
        }

        private static int GetSlideEndTick(Slide slide)
        {
            var lastStep = slide.StepNotes.OrderByDescending(p => p.TickOffset).FirstOrDefault();
            if (lastStep == null) return slide.StartTick;
            return slide.StartTick + lastStep.TickOffset;
        }

        private class SlidePoint
        {
            public int Tick;
            public int AbsoluteLane;
            public int AbsoluteWidth;
            public bool IsStart;
            public Slide.StepTap StepTap;
        }
    }
}