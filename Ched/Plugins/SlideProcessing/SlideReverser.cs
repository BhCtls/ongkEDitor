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
    public class SlideReverser : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideReverser;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            int startTick = range.Duration < 0 ? range.StartTick + range.Duration : range.StartTick;
            int endTick = range.Duration < 0 ? range.StartTick : range.StartTick + range.Duration;
            var targets = score.Notes.Slides
                .Where(p => p.StartTick >= startTick && p.StartTick + p.GetDuration() <= endTick)
                .Where(p => p.StartLaneIndex >= range.StartLaneIndex && p.StartLaneIndex + p.StartWidth <= range.StartLaneIndex + range.SelectedLanesCount)
                .Where(p => p.StepNotes.All(q => q.IsCurve || q.LaneIndex >= range.StartLaneIndex && q.LaneIndex + q.Width <= range.StartLaneIndex + range.SelectedLanesCount))
                .ToList();
            if (targets.Count == 0) return;

            // 选区内时间翻转：tick -> startTick + endTick - tick
            int Mirror(int tick) => startTick + endTick - tick;

            foreach (var p in targets)
            {
                var ordered = p.StepNotes.OrderByDescending(q => q.TickOffset).ToList();
                var res = p.CloneWithoutSteps();
                res.StartTick = Mirror(ordered[0].Tick);
                res.SetPosition(ordered[0].LaneIndex, ordered[0].Width);
                foreach (var q in ordered.Skip(1))
                {
                    res.AddStep(Mirror(q.Tick) - res.StartTick, q.LaneIndex, q.Width, q.IsVisible, q.CurveType);
                }
                res.AddStep(Mirror(p.StartTick) - res.StartTick, p.StartLaneIndex, p.StartWidth, true);
                SlideEditHelper.MapExSide(p, res, r => new ExSideRange(Mirror(r.EndTick), Mirror(r.StartTick)));

                // 绑定音符跟着改绑并同样翻转时间
                foreach (var chip in score.Notes.LineChips.Where(q => q.Host == p).ToList())
                {
                    int tick = Mirror(chip.Tick);
                    chip.Bind(res, chip.Color, chip.Ordinal);
                    chip.Tick = tick;
                }
                foreach (var lineLong in score.Notes.LineLongs.Where(q => q.Host == p).ToList())
                {
                    int newStart = Mirror(lineLong.EndTick);
                    int newEnd = Mirror(lineLong.StartTick);
                    lineLong.Bind(res, lineLong.Color, lineLong.Ordinal);
                    lineLong.StartTick = newStart;
                    lineLong.EndTick = newEnd;
                }

                score.Notes.Slides.Remove(p);
                score.Notes.Slides.Add(res);
            }
            args.UpdateScore(score);
        }
    }
}
