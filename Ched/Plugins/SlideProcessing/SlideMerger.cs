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
    public class SlideMerger : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideMerger;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            bool modified = false;
            int startTick = range.Duration < 0 ? range.StartTick + range.Duration : range.StartTick;
            int endTick = range.Duration < 0 ? range.StartTick : range.StartTick + range.Duration;
            var endStepDic = score.Notes.Slides.ToDictionary(p => p, p => p.StepNotes.OrderByDescending(q => q.TickOffset).First());
            var startDic = score.Notes.Slides.Where(p => p.StartTick >= startTick && p.StartTick <= endTick)
                .Select(p => new { Position = Tuple.Create(p.StartTick, p.StartLaneIndex, p.StartWidth), Note = p })
                .GroupBy(p => p.Position)
                .ToDictionary(p => p.Key, p => p.Select(q => q.Note).ToList());
            var endDic = score.Notes.Slides.Where(p => endStepDic[p].Tick >= startTick && endStepDic[p].Tick <= endTick)
                .Select(p => new { Position = Tuple.Create(endStepDic[p].Tick, endStepDic[p].LaneIndex, endStepDic[p].Width), Note = p })
                .GroupBy(p => p.Position)
                .ToDictionary(p => p.Key, p => p.Select(q => q.Note).ToList());

            while (endDic.Count > 0)
            {
                var pos = endDic.First().Key;
                if (endDic[pos].Count == 0 || !startDic.ContainsKey(pos) || startDic[pos].Count == 0)
                {
                    endDic.Remove(pos);
                    continue;
                }

                if (startDic[pos].Count > 0)
                {
                    var heading = endDic[pos][0];
                    // 缺少的颜色不同的 Slide 线不连续，不合并
                    var trailing = startDic[pos].FirstOrDefault(p => p.MissingColor == heading.MissingColor);
                    if (trailing == null)
                    {
                        endDic[pos].Remove(heading);
                        continue;
                    }
                    foreach (var p in trailing.StepNotes.OrderBy(q => q.TickOffset).ToList())
                    {
                        heading.AddStep(p.Tick - heading.StartTick, p.LaneIndex, p.Width, p.IsVisible, p.CurveType);
                    }

                    var trailingNewEndStep = heading.StepNotes[heading.StepNotes.Count - 1];
                    endStepDic[heading] = trailingNewEndStep;

                    // trailing 即将被移除，绑定音符与 exside 区间都转到 heading
                    SlideEditHelper.Rebind(score, trailing, heading);
                    SlideEditHelper.MergeExSide(trailing, heading);

                    score.Notes.Slides.Remove(trailing);
                    startDic[pos].Remove(trailing);
                    var trailingEndPos = Tuple.Create(endStepDic[trailing].Tick, endStepDic[trailing].LaneIndex, endStepDic[trailing].Width);
                    if (endDic.ContainsKey(trailingEndPos)) endDic[trailingEndPos].Remove(trailing);
                    endDic[pos].Remove(heading);
                    if (!endDic.ContainsKey(trailingEndPos)) endDic.Add(trailingEndPos, new[] { heading }.ToList());
                    else endDic[trailingEndPos].Add(heading);
                    modified = true;
                }
            }
            if (modified) args.UpdateScore(score);
        }
    }
}
