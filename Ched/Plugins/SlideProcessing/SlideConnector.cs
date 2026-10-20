using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    public class SlideConnector : IScorePlugin
    {
        private const int ConnectorResolution = 384;

        public string DisplayName => PluginStrings.SlideConnector;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            int startTick = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int endTick = Math.Max(range.StartTick, range.StartTick + range.Duration);
            int connectorDuration = Math.Max(1, score.TicksPerBeat * 4 / ConnectorResolution);

            var slides = score.Notes.Slides.Where(p => p.StepNotes.Count > 0).ToList();
            var startGroups = slides
                .Where(p => p.StartTick >= startTick && p.StartTick <= endTick)
                .GroupBy(p => p.StartTick)
                .ToDictionary(p => p.Key, p => p.ToList());
            var endGroups = slides
                .Where(p => GetEndTick(p) >= startTick && GetEndTick(p) <= endTick)
                .GroupBy(GetEndTick)
                .ToDictionary(p => p.Key, p => p.ToList());

            bool modified = false;
            while (endGroups.Count > 0)
            {
                int connectionTick = endGroups.Keys.Min();
                var headings = endGroups[connectionTick];
                List<Slide> trailings;

                // 同一时间必须是唯一的 A -> B；任一侧有多个 Slide 时无法确定对应关系。
                if (headings.Count != 1
                    || !startGroups.TryGetValue(connectionTick, out trailings)
                    || trailings.Count != 1)
                {
                    endGroups.Remove(connectionTick);
                    continue;
                }

                var heading = headings[0];
                var trailing = trailings[0];
                if (ReferenceEquals(heading, trailing)
                    || !TryConnect(score, heading, trailing, connectionTick, connectorDuration))
                {
                    endGroups.Remove(connectionTick);
                    continue;
                }

                int trailingEndTick = GetEndTick(trailing);
                endGroups.Remove(connectionTick);
                startGroups.Remove(connectionTick);
                score.Notes.Slides.Remove(trailing);

                // 让已经合并的 heading 继续参与选区内后续时刻的一对一连接。
                List<Slide> trailingEndGroup;
                if (trailingEndTick >= startTick && trailingEndTick <= endTick
                    && endGroups.TryGetValue(trailingEndTick, out trailingEndGroup))
                {
                    trailingEndGroup.Remove(trailing);
                    trailingEndGroup.Add(heading);
                }

                modified = true;
            }

            if (modified) args.UpdateScore(score);
        }

        private static bool TryConnect(
            Ched.Core.Score score,
            Slide heading,
            Slide trailing,
            int connectionTick,
            int connectorDuration)
        {
            var headingEndStep = heading.StepNotes.OrderByDescending(p => p.TickOffset).First();
            int shortenedEndOffset = headingEndStep.TickOffset - connectorDuration;
            int previousEndOffset = heading.StepNotes
                .Where(p => !ReferenceEquals(p, headingEndStep))
                .Select(p => p.TickOffset)
                .DefaultIfEmpty(0)
                .Max();

            // 终点挂载物不能跟着提前；末段不足 1/384 小节时也不能安全构造辅助段。
            if (HasAttachments(score, headingEndStep)
                || shortenedEndOffset <= previousEndOffset
                || heading.StartTick + headingEndStep.TickOffset != connectionTick)
            {
                return false;
            }

            var trailingSteps = trailing.StepNotes.OrderBy(p => p.TickOffset).ToList();
            if (trailingSteps.Count == 0) return false;

            headingEndStep.TickOffset = shortenedEndOffset;

            // 该隐藏段在 1/384 小节内从 heading 旧终点连接到 trailing 起点。
            var connectorStep = new Slide.StepTap(heading)
            {
                TickOffset = connectionTick - heading.StartTick,
                IsVisible = false
            };
            connectorStep.SetPosition(
                trailing.StartLaneIndex - heading.StartLaneIndex,
                trailing.StartWidth - heading.StartWidth);
            heading.StepNotes.Add(connectorStep);

            var copiedSteps = new Dictionary<Slide.StepTap, Slide.StepTap>();
            foreach (var oldStep in trailingSteps)
            {
                var newStep = new Slide.StepTap(heading)
                {
                    TickOffset = oldStep.Tick - heading.StartTick,
                    IsVisible = oldStep.IsVisible,
                    IsCurve = oldStep.IsCurve
                };
                newStep.SetPosition(
                    oldStep.LaneIndex - heading.StartLaneIndex,
                    oldStep.Width - heading.StartWidth);
                heading.StepNotes.Add(newStep);
                copiedSteps.Add(oldStep, newStep);
            }

            MoveAttachments(score, trailing.StartNote, connectorStep);
            foreach (var pair in copiedSteps)
            {
                MoveAttachments(score, pair.Key, pair.Value);
            }

            return true;
        }

        private static int GetEndTick(Slide slide)
        {
            return slide.StartTick + slide.StepNotes.Max(p => p.TickOffset);
        }

        private static bool HasAttachments(Ched.Core.Score score, IAirable parent)
        {
            return score.Notes.Airs.Any(p => ReferenceEquals(p.ParentNote, parent))
                || score.Notes.AirActions.Any(p => ReferenceEquals(p.ParentNote, parent))
                || score.Notes.AirSlides.Any(p => ReferenceEquals(p.ParentNote, parent));
        }

        private static void MoveAttachments(Ched.Core.Score score, IAirable oldParent, IAirable newParent)
        {
            foreach (var oldAir in score.Notes.Airs
                .Where(p => ReferenceEquals(p.ParentNote, oldParent)).ToList())
            {
                score.Notes.Airs.Add(new Air(newParent)
                {
                    VerticalDirection = oldAir.VerticalDirection,
                    HorizontalDirection = oldAir.HorizontalDirection,
                    LaneColor = oldAir.LaneColor,
                    LaneColorName = oldAir.LaneColorName
                });
                score.Notes.Airs.Remove(oldAir);
            }

            foreach (var oldAction in score.Notes.AirActions
                .Where(p => ReferenceEquals(p.ParentNote, oldParent)).ToList())
            {
                var newAction = new AirAction(newParent) { IsExStart = oldAction.IsExStart };
                newAction.ActionNotes.AddRange(oldAction.ActionNotes.Select(p =>
                    new AirAction.ActionNote(newAction) { Offset = p.Offset }));
                score.Notes.AirActions.Add(newAction);
                score.Notes.AirActions.Remove(oldAction);
            }

            foreach (var airSlide in score.Notes.AirSlides
                .Where(p => ReferenceEquals(p.ParentNote, oldParent)).ToList())
            {
                airSlide.RebindParent(newParent);
            }
        }
    }
}
