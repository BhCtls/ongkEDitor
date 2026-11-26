using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    [SlideProcessingPlugin]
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

            bool modified = false;

            // 墙（场地）与线（普通 / 激光 / 彩色线）分开判定：只在同一种类内要求“唯一的尾首相接”，
            // 不同种类的 Slide 互不影响，也不会被连成一条
            var kinds = score.Notes.Slides
                .Where(p => p.StepNotes.Count > 0)
                .GroupBy(GetConnectKind)
                .Select(p => p.ToList())
                .ToList();
            foreach (var slides in kinds)
            {
                if (ConnectWithin(score, slides, startTick, endTick, connectorDuration)) modified = true;
            }

            if (modified) args.UpdateScore(score);
        }

        /// <summary>
        /// 连接的种类：变体 + 缺少的线（完整场地 / 单左墙 / 单右墙、各种缺色的普通 Slide 各自独立）；
        /// 彩色线还要颜色与亮度相同。
        /// </summary>
        private static string GetConnectKind(Slide slide)
        {
            string key = slide.Variant + "/" + slide.MissingColor;
            if (slide.IsColorful)
            {
                key += slide.IsColorfulCustom
                    ? "/custom/" + slide.ColorfulCustomColor.ToArgb()
                    : "/" + slide.ColorfulColorId + "/" + slide.ColorfulBrightness;
            }
            return key;
        }

        private static bool ConnectWithin(Ched.Core.Score score, List<Slide> slides, int startTick, int endTick, int connectorDuration)
        {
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

            return modified;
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

            // 末段不足 1/384 小节时不能安全构造辅助段。
            if (shortenedEndOffset <= previousEndOffset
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

            foreach (var oldStep in trailingSteps)
            {
                heading.AddStep(oldStep.Tick - heading.StartTick, oldStep.LaneIndex, oldStep.Width, oldStep.IsVisible, oldStep.CurveType);
            }

            // trailing 即将被移除，绑定音符与 exside 区间都转到 heading
            SlideEditHelper.Rebind(score, trailing, heading);
            SlideEditHelper.MergeExSide(trailing, heading);

            return true;
        }

        private static int GetEndTick(Slide slide)
        {
            return slide.StartTick + slide.StepNotes.Max(p => p.TickOffset);
        }

    }
}
