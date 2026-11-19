using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    /// <summary>
    /// 静音（非通知设定）：把 CHIP / LONG 所在的普通 Slide 缩成只剩这个音符的那一小段，宽度与路径不变。
    /// - 只有 CHIP 且都在同一 tick：Slide 截为 [tick, tick + 5]，只保留这些 CHIP 的颜色。
    /// - 只有 LONG 且起止完全相同：Slide 截为 LONG 的 [起点, 终点]，只保留这些 LONG 的颜色。
    /// 其他情况（非同时的多个 CHIP、CHIP 与 LONG 混在一起、起止不同的多个 LONG、没有绑定音符）不处理。
    /// 从 CHIP / LONG 的右键菜单运行时处理它们所在的 Slide；从主菜单运行时处理绑定音符全部落在选区时间内的 Slide。
    /// </summary>
    [SlideProcessingPlugin(Target = SlideProcessingTarget.LineBound)]
    public class SlideMute : IScorePlugin
    {
        /// <summary>CHIP 静音后 Slide 的长度（tick）。</summary>
        private const int ChipLength = 5;

        private static readonly LineKind[] Colors = { LineKind.Red, LineKind.Green, LineKind.Blue };

        public string DisplayName => PluginStrings.SlideMute;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            int minTick = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int maxTick = Math.Max(range.StartTick, range.StartTick + range.Duration);

            bool inRange(Slide slide)
            {
                var bound = SlideEditHelper.GetBoundNotes(score, slide);
                return bound.Count > 0 && bound.All(p => p is LineChip chip
                    ? chip.Tick >= minTick && chip.Tick <= maxTick
                    : ((LineLong)p).StartTick >= minTick && ((LineLong)p).EndTick <= maxTick);
            }

            var targets = SlideEditHelper.SelectTargets(args, score, inRange)
                .Where(p => p.Variant == SlideVariant.Normal && !p.IsBindingDisabled)
                .ToList();

            bool modified = false;
            foreach (var slide in targets)
            {
                var bound = SlideEditHelper.GetBoundNotes(score, slide);
                if (bound.Count == 0 || bound.Any(p => !Colors.Contains(p.Color))) continue;

                int fromTick, toTick;
                var chips = bound.OfType<LineChip>().ToList();
                var longs = bound.OfType<LineLong>().ToList();
                if (longs.Count == 0)
                {
                    // 非同时的多个 CHIP 不处理
                    if (chips.Select(p => p.Tick).Distinct().Count() != 1) continue;
                    fromTick = chips[0].Tick;
                    toTick = fromTick + ChipLength;
                }
                else if (chips.Count == 0)
                {
                    if (longs.Select(p => (p.StartTick, p.EndTick)).Distinct().Count() != 1) continue;
                    fromTick = longs[0].StartTick;
                    toTick = longs[0].EndTick;
                }
                else
                {
                    continue;
                }

                var muted = SlideEditHelper.TrimToRange(slide, fromTick, toTick);
                if (muted == null) continue;
                muted.MissingColor = SlideEditHelper.MissingColorKeeping(bound.Select(p => p.Color).Distinct().ToList());

                foreach (var note in bound)
                    note.Bind(muted, note.Color, note.Ordinal);
                score.Notes.Slides.Add(muted);
                score.Notes.Slides.Remove(slide);
                modified = true;
            }
            if (modified) args.UpdateScore(score);
        }
    }
}
