using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    /// <summary>
    /// 在当前光标所在 tick 处切割 AIR-SLIDE。切点必须有可作为后半段父音符的 IAirable。
    /// </summary>
    public class AirSlideSplitter : IScorePlugin
    {
        public string DisplayName => PluginStrings.AirSlideSplitter;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            int cutTick = range.StartTick;

            // 跨过游标、且在游标刻度上有中继点的 AIR-SLIDE 才能拆。
            var targets = score.Notes.AirSlides
                .Where(p => p.AirSlideNotes.Count > 0)
                .Where(p => p.StartTick < cutTick && p.EndTick > cutTick)
                .Where(p => p.AirSlideNotes.Any(n => n.Tick == cutTick))
                .ToList();
            if (targets.Count == 0) return;

            var airables = score.Notes.GetAirables().ToList();
            bool modified = false;
            foreach (var airSlide in targets)
            {
                var cutNode = airSlide.AirSlideNotes.First(n => n.Tick == cutTick);

                // 后半段从切点开始，父音符必须与切点完全重合且未挂载其他 AIR-SLIDE。
                var parent = airables
                    .Where(p => p.Tick == cutNode.Tick
                             && p.LaneIndex == cutNode.LaneIndex
                             && p.Width == cutNode.Width)
                    .FirstOrDefault(p => !score.Notes.AirSlides.Any(s => ReferenceEquals(s.ParentNote, p)));
                if (parent == null) continue;

                var second = new AirSlide(parent) { IsFitCurve = airSlide.IsFitCurve };

                // 切点之后的中继点整体搬给后半段（对象不克隆，挂在其上的附着物引用自然随行）。
                var trailing = airSlide.AirSlideNotes.Where(n => n.Tick > cutTick).ToList();
                foreach (var note in trailing)
                {
                    airSlide.AirSlideNotes.Remove(note);
                    second.AirSlideNotes.Add(note);
                }
                second.AirSlideNotes.Sort((a, b) => a.Tick.CompareTo(b.Tick));

                score.Notes.AirSlides.Add(second);
                modified = true;
            }

            if (modified) args.UpdateScore(score);
        }
    }
}
