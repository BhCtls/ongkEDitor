using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    /// <summary>
    /// 选区内的每条蓝条保持首节点、尾节点与总时长不变，
    /// 按用户所选的分音（每小节等分数）网格重新生成隐藏中继点，得到左右严格交替摆动的噪音轨迹。
    /// </summary>
    [SlideProcessingPlugin]
    public class SlideNoiseKnitter : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideNoiseKnitter;

        /// <summary>
        /// 未获取到用户所选分音时的默认网格密度（每小节等分数）。
        /// </summary>
        private const int DefaultDivisionsPerMeasure = 128;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            int selMin = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int selMax = Math.Max(range.StartTick, range.StartTick + range.Duration);

            // 网格步长优先采用用户在工具栏所选的分音（量化）Tick 数，
            // 与添加 note/crush 使用的量化一致；取不到时回退到每小节 128 等分。
            var scoreArgs = args as ScorePluginArgs;
            int gridTick = scoreArgs != null && scoreArgs.QuantizeTick > 0
                ? (int)Math.Round(scoreArgs.QuantizeTick)
                : Math.Max(1, score.TicksPerBeat * 4 / DefaultDivisionsPerMeasure);
            var random = new Random();

            // 右键时只处理被右键的 Slide，主菜单时处理与选区时间重叠的 Slide
            var slides = SlideEditHelper.SelectTargets(args, score,
                    p => p.StartTick < selMax && p.StartTick + p.GetDuration() > selMin)
                .Where(p => p.StepNotes.Count > 0)
                .ToList();

            foreach (var slide in slides)
            {
                KnitNoise(slide, gridTick, random);
            }

            args.UpdateScore(score);
        }

        /// <summary>
        /// 重建单条蓝条的噪音轨迹。
        /// 起点、尾节点、用户手动放置的可见节点与曲线控制点原样保留，
        /// 其余隐藏中继点被网格上的新噪音节点替换。
        /// </summary>
        private static void KnitNoise(Slide slide, int gridTick, Random random)
        {
            var steps = slide.StepNotes.OrderBy(p => p.TickOffset).ToList();
            var tail = steps[steps.Count - 1];

            var kept = steps.Where(p => p == tail || p.IsVisible || p.IsCurve).ToList();
            slide.StepNotes.Clear();
            slide.StepNotes.AddRange(kept);

            // 曲线控制点可以位于轨道范围之外，不参与位置插值
            var anchors = new List<Anchor> { new Anchor(0, slide.StartLaneIndex, slide.StartWidth) };
            anchors.AddRange(kept.Where(p => !p.IsCurve).Select(p => new Anchor(p.TickOffset, p.LaneIndex, p.Width)));
            if (anchors.Count < 2) return;

            // 摆动范围默认为游戏内轨道，锚点超出时按锚点扩展
            int rangeMin = 0;
            int rangeMaxExclusive = Constants.LanesCount;
            foreach (var anchor in anchors)
            {
                rangeMin = Math.Min(rangeMin, anchor.Lane);
                rangeMaxExclusive = Math.Max(rangeMaxExclusive, anchor.Lane + anchor.Width);
            }
            rangeMin = Math.Max(rangeMin, Constants.LaneMin);
            rangeMaxExclusive = Math.Min(rangeMaxExclusive, Constants.LaneMaxExclusive);
            if (rangeMaxExclusive - rangeMin < 1) return;

            int duration = tail.TickOffset;
            var occupied = new HashSet<int>(kept.Select(p => p.TickOffset));

            // 网格按小节（绝对 tick）对齐，蓝条起点未必落在网格上
            int firstOffset = (slide.StartTick / gridTick + 1) * gridTick - slide.StartTick;

            int direction = random.Next(2) == 0 ? 1 : -1;
            int anchorIndex = 0;
            int prevLane = anchors[0].Lane;

            for (int offset = firstOffset; offset < duration; offset += gridTick)
            {
                // 越过锚点后以锚点位置作为新的摆动起点
                while (anchorIndex + 1 < anchors.Count && anchors[anchorIndex + 1].TickOffset <= offset)
                {
                    anchorIndex++;
                    prevLane = anchors[anchorIndex].Lane;
                }
                if (occupied.Contains(offset)) continue;

                int width = Math.Min(InterpolateWidth(anchors, offset), rangeMaxExclusive - rangeMin);
                int maxLane = rangeMaxExclusive - width;
                if (maxLane < rangeMin) continue;
                prevLane = Math.Max(rangeMin, Math.Min(maxLane, prevLane));

                int lane = NextZigzagLane(random, ref direction, prevLane, rangeMin, maxLane);

                var step = new Slide.StepTap(slide)
                {
                    TickOffset = offset,
                    IsVisible = false
                };
                step.SetPosition(lane - slide.StartLaneIndex, width - slide.StartWidth);
                slide.StepNotes.Add(step);

                occupied.Add(offset);
                prevLane = lane;
            }
        }

        /// <summary>
        /// 取得下一个噪音节点的轨道编号。
        /// 方向严格左右交替（"綺麗なジグザグ"），只有贴到边界无法继续时才提前翻转，
        /// 因此不会出现连续两次同向的位移。
        /// </summary>
        private static int NextZigzagLane(Random random, ref int direction, int prevLane, int minLane, int maxLane)
        {
            bool canRight = prevLane < maxLane;
            bool canLeft = prevLane > minLane;
            if (!canRight && !canLeft) return prevLane;

            if (direction > 0 && !canRight) direction = -1;
            else if (direction < 0 && !canLeft) direction = 1;

            int lane = direction > 0
                ? random.Next(prevLane + 1, maxLane + 1)
                : random.Next(minLane, prevLane);

            direction = -direction;
            return lane;
        }

        /// <summary>
        /// 在相邻锚点之间线性插值宽度，保证首尾宽度不变。
        /// </summary>
        private static int InterpolateWidth(List<Anchor> anchors, int tickOffset)
        {
            var before = anchors[0];
            var after = anchors[anchors.Count - 1];
            foreach (var anchor in anchors)
            {
                if (anchor.TickOffset <= tickOffset) before = anchor;
                if (anchor.TickOffset >= tickOffset)
                {
                    after = anchor;
                    break;
                }
            }

            int span = after.TickOffset - before.TickOffset;
            if (span <= 0) return before.Width;

            double t = (double)(tickOffset - before.TickOffset) / span;
            return Math.Max(1, (int)Math.Round(before.Width + (after.Width - before.Width) * t));
        }

        /// <summary>
        /// 参与插值的固定节点位置。
        /// </summary>
        private class Anchor
        {
            public int TickOffset { get; }
            public int Lane { get; }
            public int Width { get; }

            public Anchor(int tickOffset, int lane, int width)
            {
                TickOffset = tickOffset;
                Lane = lane;
                Width = width;
            }
        }
    }
}
