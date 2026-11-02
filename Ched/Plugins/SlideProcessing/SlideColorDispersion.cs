using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    /// <summary>
    /// slide 色散：把普通 Slide 拆成几何完全相同的红 / 绿 / 蓝单色 Slide（原本缺少的颜色不生成），
    /// 绑定在各色线上的 CHIP / LONG 跟着改绑到对应颜色的那一条。
    /// </summary>
    [SlideProcessingPlugin]
    public class SlideColorDispersion : IScorePlugin
    {
        private static readonly (LineKind Kind, SlideMissingColor OnlyThis)[] Colors =
        {
            (LineKind.Red, SlideMissingColor.GreenBlue),
            (LineKind.Green, SlideMissingColor.RedBlue),
            (LineKind.Blue, SlideMissingColor.RedGreen)
        };

        public string DisplayName => PluginStrings.SlideColorDispersion;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            var targets = SlideEditHelper.SelectTargets(args, score, p => SlideEditHelper.IsFullyInRange(p, range))
                .Where(p => p.Variant == SlideVariant.Normal)
                .Where(p => Colors.Count(c => p.HasLine(c.Kind)) >= 2)
                .ToList();
            if (targets.Count == 0) return;

            foreach (var slide in targets)
            {
                var bound = SlideEditHelper.GetBoundNotes(score, slide);
                foreach (var color in Colors.Where(c => slide.HasLine(c.Kind)))
                {
                    var copy = slide.Clone();
                    copy.MissingColor = color.OnlyThis;
                    foreach (var note in bound.Where(p => p.Color == color.Kind))
                    {
                        note.Bind(copy, note.Color, note.Ordinal);
                    }
                    score.Notes.Slides.Add(copy);
                }
                score.Notes.Slides.Remove(slide);
            }
            args.UpdateScore(score);
        }
    }
}
