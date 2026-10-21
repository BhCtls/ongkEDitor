using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

using Ched.Core.Notes;

namespace Ched.UI
{
    /// <summary>
    /// Ongeki 检查。
    /// </summary>
    public partial class MainForm : Form
    {
        /// <summary>
        /// 检查音符宽度的合法性。
        /// </summary>
        public string CheckIllegalPos()
        {
            return null;
            // 这是音击写谱器，和中二无关
            var errors = new List<string>();
            var notes = NoteView.Notes;
            foreach (var tap in notes.Taps)
            {
                if (tap.Width > Core.Constants.LanesCount)
                    errors.Add(string.Format("不支持的宽度：tick {0}", tap.Tick));
            }
            foreach (var slide in notes.Slides)
            {
                if (slide.StartWidth > Core.Constants.LanesCount)
                    errors.Add(string.Format("不建议的宽度：SLIDE at tick {0}", slide.StartTick));
                if (slide.StepNotes.Any(n => n.Width > Core.Constants.LanesCount))
                    errors.Add(string.Format("不建议的宽度：SLIDE at tick {0}", slide.StepNotes.First(n => n.Width > Core.Constants.LanesCount).Tick));
            }
            return errors.Count > 0 ? string.Join("\n", errors) : null;
        }

        /// <summary>
        /// 检查场地（变体 Slide）：同一时间内只能有一个场地。时间区间相交时返回 warning 文本。
        /// </summary>
        public List<string> CheckFieldOverlap()
        {
            var warnings = new List<string>();
            var fields = NoteView.Notes.Slides
                .Where(s => s.Variant != SlideVariant.Normal && s.StepNotes.Count > 0)
                .Select(s => new { Slide = s, Start = s.StartTick, End = s.StartTick + s.GetDuration() })
                .OrderBy(p => p.Start)
                .ToList();
            for (int i = 0; i < fields.Count; i++)
                for (int j = i + 1; j < fields.Count && fields[j].Start < fields[i].End; j++)
                    warnings.Add(string.Format("场地重叠：tick {0}-{1} 与 tick {2}-{3}",
                        fields[i].Start, fields[i].End, fields[j].Start, fields[j].End));
            return warnings;
        }

        /// <summary>
        /// 检查 chip / long 是否还落在宿主的线上（宿主被改成曲线、缩短等情况下会失效）。
        /// </summary>
        public List<string> CheckLineBoundNotes()
        {
            var warnings = new List<string>();
            var notes = NoteView.Notes;
            foreach (var chip in notes.LineChips)
            {
                if (!chip.TryGetPosition(chip.Tick, out _))
                    warnings.Add(string.Format("CHIP 不在所绑定的线上（tick {0}）", chip.Tick));
            }
            foreach (var lineLong in notes.LineLongs)
            {
                if (!lineLong.TryGetPosition(lineLong.StartTick, out _) || !lineLong.TryGetPosition(lineLong.EndTick, out _))
                    warnings.Add(string.Format("LONG 时间超出所绑定的线（tick {0}-{1}）", lineLong.StartTick, lineLong.EndTick));
            }
            return warnings;
        }

        /// <summary>
        /// 把变体 HOLD 替换为一条覆盖它的场地 Slide 和若干普通 Slide（红绿蓝线，可撤销）。
        /// 宽度不合法、位置超出游戏区的 HOLD 会保留原样并给出提示。
        /// 4key 段落刻意不替换（不提示）。
        /// </summary>
        private List<string> ReplaceHoldVariants()
        {
            var messages = new List<string>();
            var notes = NoteView.Notes;
            var operations = new List<Operations.IOperation>();
            int replaced = 0;

            foreach (var hold in notes.Holds.Where(h => h.Variant != HoldVariant.Normal).ToList())
            {
                // 替换是为了让段落的线变成 Slide、写谱时能与其他 Slide 合并；4key 不需要合并，保留 PATTERN 本身
                if (hold.Variant == HoldVariant.Key4) continue;

                string name = HoldVariants.DisplayName(hold.Variant);
                if (!HoldVariants.IsAvailable(hold.Variant))
                {
                    messages.Add(string.Format("{0} 段落目前不可用，已保留 HOLD（tick {1}）", name, hold.StartTick));
                    continue;
                }
                if (!HoldVariants.IsValidWidth(hold.Variant, hold.Width))
                {
                    messages.Add(string.Format("{0} 多k段落未渲染",
                        name, HoldVariants.WidthUnit(hold.Variant), hold.Width, hold.StartTick, Core.Constants.LanesCount));
                    continue;
                }
                if (hold.LaneIndex < 0 || hold.LaneIndex + hold.Width > Core.Constants.LanesCount)
                {
                    messages.Add(string.Format("{0} 段落的墙必须位于游戏区 0-{1} 内（当前 lane {2}，宽 {3}），已保留 HOLD（tick {4}）",
                        name, Core.Constants.LanesCount, hold.LaneIndex, hold.Width, hold.StartTick));
                    continue;
                }
                var result = HoldVariants.Compile(hold);

                // Pattern 墙上的 exside 原样带到生成的场地 Slide 上（同样是 LeftSide/RightSide 两侧墙）。
                // result.Field 是刚创建、尚未加入谱面的新对象，这里直接赋值不需要可撤销操作。
                foreach (var side in new[] { LineKind.LeftSide, LineKind.RightSide })
                    foreach (var range in hold.GetExSideRanges(side))
                        result.Field.ToggleExSide(side, range.StartTick, range.EndTick);

                // 绑定在 PATTERN 上的 chip / long 改绑到生成的场地(墙)与 Slide(红绿蓝)上。
                // 必须排在删除 HOLD 之前，否则会被当作 HOLD 的附属音符一起移走。
                foreach (var bound in notes.GetBoundNotes(hold).ToList())
                {
                    ILineHost target = bound.IsSide ? result.Field
                        : bound.Ordinal < result.Slides.Count ? result.Slides[bound.Ordinal] : null;
                    if (target == null) continue;
                    var before = bound.CaptureState();
                    bound.Bind(target, bound.Color, 0);
                    operations.Add(new Operations.ChangeLineBoundNoteOperation(bound, before, bound.CaptureState(), "改绑到场地/Slide"));
                }

                operations.Add(new Operations.RemoveHoldOperation(notes, hold));
                operations.Add(new Operations.InsertSlideOperation(notes, result.Field));
                foreach (var slide in result.Slides)
                    operations.Add(new Operations.InsertSlideOperation(notes, slide));
                replaced++;
            }

            if (operations.Count > 0)
            {
                OperationManager.InvokeAndPush(new Operations.CompositeOperation("替换段落 HOLD", operations));
                CommitChanges();
                messages.Insert(0, string.Format("Replaced {0} section HOLD(s) with field + slides.", replaced));
            }
            return messages;
        }

        /// <summary>
        /// 没有任何子弹的 DAMAGE 在它自己的 LaneIndex 处生成一颗默认子弹（常规·圆形，默认速度），
        /// 避免导出一个没有子弹的空弹幕组。
        /// </summary>
        private List<string> GenerateDefaultBullets()
        {
            var messages = new List<string>();
            var notes = NoteView.Notes;
            var hasBullet = new HashSet<Damage>(notes.Bullets.Select(p => p.Damage));
            var operations = new List<Operations.IOperation>();

            foreach (var damage in notes.Damages.Where(d => !hasBullet.Contains(d)))
            {
                var bullet = new Bullet(damage, 0) { Variant = BulletVariant.NormalCircle };
                operations.Add(new Operations.InsertBulletOperation(notes, bullet));
            }

            if (operations.Count > 0)
            {
                OperationManager.InvokeAndPush(new Operations.CompositeOperation("为空弹幕组生成默认子弹", operations));
                CommitChanges();
                messages.Add(string.Format("Generated {0} default bullet(s) for DAMAGE without BULLET.", operations.Count));
            }
            return messages;
        }

        /// <summary>
        /// Ongeki 检查：包括曲线烘焙、重复去除，以及场地重叠 / 绑定音符 warning。
        /// </summary>
        public bool C2SCheck()
        {
            // 先替换段落 HOLD（经由视图操作，可撤销），再同步到 ScoreBook
            var variantMessages = ReplaceHoldVariants();
            // 没有子弹的 DAMAGE 补一颗默认子弹
            var bulletMessages = GenerateDefaultBullets();

            var score = ScoreBook.Score;
            var preprocessor = new Components.Ongeki.OngekiChartPreprocessor { OperationManager = OperationManager };

            // 1. 烘焙 Slide 的贝塞尔曲线控制点 / Slide-Fit（均记录为可撤销操作）
            bool hasCurve = score.Notes.Slides.Any(s => s.StepNotes.Any(p => p.IsCurve) || s.IsFitCurve);
            if (hasCurve)
                preprocessor.BakeAllSlides(ScoreBook);

            // 2. 去除重复的短音符（Tap/BELL/Flick）
            int beforeTap = score.Notes.Taps.Count;
            int beforeBell = score.Notes.ExTaps.Count;
            int beforeFlick = score.Notes.Flicks.Count;
            preprocessor.RemoveDuplicatedShortNotes(ScoreBook);
            int removedTap = beforeTap - score.Notes.Taps.Count;
            int removedBell = beforeBell - score.Notes.ExTaps.Count;
            int removedFlick = beforeFlick - score.Notes.Flicks.Count;
            int removedTotal = removedTap + removedBell + removedFlick;

            // 构建提示消息
            var messages = new List<string>();
            if (hasCurve)
                messages.Add("Slides Curves baked.");
            if (removedTotal > 0)
                messages.Add(string.Format("Removed {0} duplicate note(s) (Tap:{1}, Bell:{2}, Flick:{3}).",
                    removedTotal, removedTap, removedBell, removedFlick));

            var errors = CheckIllegalPos();
            if (!string.IsNullOrEmpty(errors))
                messages.Add(errors);

            messages.InsertRange(0, bulletMessages);
            messages.InsertRange(0, variantMessages);

            // 场地重叠仅为 warning，不阻止检查通过
            messages.AddRange(CheckFieldOverlap());
            messages.AddRange(CheckLineBoundNotes());

            if (messages.Count > 0)
            {
                MessageBox.Show(this, string.Join(Environment.NewLine, messages), "Ongeki Check", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            return string.IsNullOrEmpty(errors);
        }

        /// <summary>
        /// 静默执行C2S检查（仅在出错时弹出提示）。
        /// 调用 C2SCheck 进行包含烘培处理的完整检查。
        /// </summary>
        public void C2SCheckSilent()
        {
            CommitChanges();
            if (C2SCheck())
            {
                NoteView.RefreshFromScore(ScoreBook.Score);
                NoteView.IsNewSlideStepCurve = false;
                NoteView.IsNewSlideStepFit = false;
                NoteView.NewNoteType = NoteType.Slide;  // 回到普通 Slide 模式
                NoteView.IsNewSlideStepVisible = true;
            }
        }
    }
}
