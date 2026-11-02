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
    public class SlideToDamageConverter : IScorePlugin
    {
        public string DisplayName => PluginStrings.SlideToDamageConverter;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();

            // 计算框选的实际tick范围（Duration可为负）
            int minTick = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int maxTick = Math.Max(range.StartTick, range.StartTick + range.Duration);

            // 找出所有完整的slide：起始点和结束点都在框选范围内的slide
            var targets = score.Notes.Slides
                .Where(p =>
                {
                    // slide终止点 (= StartTick + 最后一个StepTap的TickOffset)
                    var endStep = p.StepNotes.OrderByDescending(q => q.TickOffset).FirstOrDefault();
                    if (endStep == null) return false;
                    int endTick = p.StartTick + endStep.TickOffset;
                    // 头部和尾部都在框选范围内
                    return p.StartTick >= minTick && p.StartTick <= maxTick
                        && endTick >= minTick && endTick <= maxTick;
                })
                .ToList();

            bool modified = false;
            foreach (var slide in targets)
            {
                // 将起始点转换为Damage
                score.Notes.Damages.Add(new Damage()
                {
                    Tick = slide.StartTick,
                    LaneIndex = slide.StartLaneIndex,
                    Width = slide.StartWidth
                });

                // 将所有中继点/结束点转换为Damage
                foreach (var step in slide.StepNotes)
                {
                    score.Notes.Damages.Add(new Damage()
                    {
                        Tick = slide.StartTick + step.TickOffset,
                        LaneIndex = slide.StartLaneIndex + step.LaneIndexOffset,
                        Width = slide.StartWidth + step.WidthChange
                    });
                }

                // 删除原始slide（绑定在上面的 CHIP / LONG 失去宿主，一并删除）
                SlideEditHelper.RemoveBoundNotes(score, slide);
                score.Notes.Slides.Remove(slide);
                modified = true;
            }

            if (modified) args.UpdateScore(score);
        }
    }
}