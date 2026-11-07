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
        /// 检查激光：每条激光所有节点（起点与各中继点）的宽度必须一致，且是 widthID 档位之一。
        /// 应在曲线烘焙之后调用（曲线控制点不算节点）。不合法时返回 error 文本。
        /// </summary>
        public string CheckBeamWidths(Core.NoteCollection notes)
        {
            var errors = new List<string>();
            string validWidths = string.Join("/", BeamWidths.LaneWidths);
            foreach (var slide in notes.Slides.Where(s => s.IsBeam).OrderBy(s => s.StartTick))
            {
                var widths = new[] { slide.StartWidth }.Concat(slide.StepNotes.Where(p => !p.IsCurve).Select(p => p.Width)).Distinct().ToList();
                if (widths.Count > 1)
                    errors.Add(string.Format("激光宽度不一致：BEAM at tick {0}（各节点宽度 {1}）", slide.StartTick, string.Join("/", widths)));
                else if (!BeamWidths.IsValidWidth(widths[0]))
                    errors.Add(string.Format("激光宽度不合法：BEAM at tick {0}（宽度 {1}，应为 {2}）", slide.StartTick, widths[0], validWidths));
            }
            return errors.Count > 0 ? string.Join("\n", errors) : null;
        }

        /// <summary>
        /// 检查场地（变体 Slide）：同一时间内只能有一个场地。时间区间相交时返回 warning 文本。
        /// 只有一侧墙的场地 Slide 不构成场地，不参与检查。
        /// </summary>
        public List<string> CheckFieldOverlap()
        {
            var warnings = new List<string>();
            var fields = NoteView.Notes.Slides
                .Where(s => s.IsField && !s.IsSingleWall && s.StepNotes.Count > 0)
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
        /// 删除不在线上的 chip / long（可撤销）：宿主已不在谱面上（脱绑），
        /// 或时间落到宿主的线外（宿主被缩短、改线等情况）。
        /// </summary>
        private List<string> RemoveInvalidLineBoundNotes()
        {
            var messages = new List<string>();
            var notes = NoteView.Notes;
            var hosts = new HashSet<ILineHost>(notes.Slides.Cast<ILineHost>().Concat(notes.Holds).Concat(notes.Lines));
            var operations = new List<Operations.IOperation>();
            int removedChip = 0, removedLong = 0;

            // 曲线 Slide 的线位置取自烘焙后的曲线（与烘焙结果相同），按普通宿主判断即可
            bool isOnLine(LineBoundNote note, int tick)
            {
                if (note.Host == null || !hosts.Contains(note.Host)) return false;
                return note.TryGetPosition(tick, out _);
            }

            foreach (var chip in notes.LineChips.ToList())
            {
                if (isOnLine(chip, chip.Tick)) continue;
                operations.Add(new Operations.RemoveLineChipOperation(notes, chip));
                messages.Add(string.Format("已删除不在线上的 CHIP（tick {0}）", chip.Tick));
                removedChip++;
            }
            foreach (var lineLong in notes.LineLongs.ToList())
            {
                if (isOnLine(lineLong, lineLong.StartTick) && isOnLine(lineLong, lineLong.EndTick)) continue;
                operations.Add(new Operations.RemoveLineLongOperation(notes, lineLong));
                messages.Add(string.Format("已删除时间超出线的 LONG（tick {0}-{1}）", lineLong.StartTick, lineLong.EndTick));
                removedLong++;
            }

            if (operations.Count > 0)
            {
                OperationManager.InvokeAndPush(new Operations.CompositeOperation("删除不在线上的 CHIP/LONG", operations));
                CommitChanges();
                messages.Insert(0, string.Format("Removed {0} CHIP/LONG off their lines (CHIP:{1}, LONG:{2}).",
                    operations.Count, removedChip, removedLong));
            }
            return messages;
        }

        /// <summary>
        /// 把 exside 区间裁剪到宿主（场地 Slide / Pattern）的时间范围内，去掉完全落在外面的区间并合并相接的区间（可撤销）。
        /// v2.3 以前区间以绝对 tick 保存，移动 / 粘贴宿主后会留在原处，导出时被忽略且无法用 EX 工具点掉。
        /// </summary>
        private List<string> CleanExSideRanges()
        {
            var messages = new List<string>();
            var notes = NoteView.Notes;
            var operations = new List<Operations.IOperation>();
            int changed = 0;

            var hosts = notes.Slides.Where(s => s.StepNotes.Count > 0)
                .Select(s => Tuple.Create((IExSideHost)s, s.StartTick + s.GetDuration()))
                .Concat(notes.Holds.Select(h => Tuple.Create((IExSideHost)h, h.StartTick + h.Duration)));
            foreach (var item in hosts)
            {
                var host = item.Item1;
                foreach (var side in ExSideHelper.Walls)
                {
                    var before = host.GetExSideRanges(side);
                    if (before.Count == 0) continue;
                    var after = ExSideHelper.Clip(before, host.StartTick, item.Item2);
                    int stale = before.Count(r => !after.Any(p => p.StartTick == r.StartTick && p.EndTick == r.EndTick));
                    if (stale == 0 && after.Count == before.Count) continue;
                    changed += stale;
                    operations.Add(new Operations.ChangeExSideOperation(host, side, before, after, "清理失效的 EX 墙"));
                }
            }

            if (operations.Count > 0)
            {
                OperationManager.InvokeAndPush(new Operations.CompositeOperation("清理失效的 EX 墙", operations));
                CommitChanges();
                messages.Add(string.Format("清理了 {0} 段失效的 EX 墙（超出所在墙的时间范围）。", changed));
            }
            return messages;
        }

        /// <summary>
        /// 把变体 HOLD 替换为一条覆盖它的场地 Slide 和若干普通 Slide（红绿蓝线，可撤销）。
        /// 宽度不合法、位置超出游戏区的 HOLD 会保留原样并给出提示。
        /// 4key 段落替换为两条缺色 Slide（缺蓝 + 缺红）。
        /// </summary>
        private List<string> ReplaceHoldVariants()
        {
            var messages = new List<string>();
            var notes = NoteView.Notes;
            var operations = new List<Operations.IOperation>();

            foreach (var hold in notes.Holds.Where(h => h.Variant != HoldVariant.Normal).ToList())
            {
                string name = HoldVariants.DisplayName(hold.Variant);
                if (!HoldVariants.IsAvailable(hold.Variant))
                {
                    messages.Add(string.Format("{0} 段落目前不可用，已保留 HOLD（tick {1}）", name, hold.StartTick));
                    continue;
                }
                if (!HoldVariants.IsValidWidth(hold.Variant, hold.Width))
                {
                    messages.Add(string.Format("{0} 多k段落未渲染（宽 {1}，应为 {2} 的倍数且不超过 {3}），已保留 HOLD（tick {4}）",
                        name, hold.Width, HoldVariants.WidthUnit(hold.Variant), Core.Constants.LanesCount, hold.StartTick));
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
                foreach (var side in ExSideHelper.Walls)
                    result.Field.SetExSideRanges(side, hold.GetExSideRanges(side));

                // 绑定在 PATTERN 上的 chip / long 改绑到生成的场地(墙)与 Slide(红绿蓝)上。
                // 必须排在删除 HOLD 之前，否则会被当作 HOLD 的附属音符一起移走。
                // 按线的位置找目标 Slide：4key 的蓝线序号为 0，却落在第 1 条（缺红）Slide 上。
                foreach (var bound in notes.GetBoundNotes(hold).ToList())
                {
                    ILineHost target = HoldVariants.FindCompiledSlide(hold, result, bound.Color, bound.Ordinal);
                    if (target == null) continue;
                    var before = bound.CaptureState();
                    bound.Bind(target, bound.Color, 0);
                    operations.Add(new Operations.ChangeLineBoundNoteOperation(bound, before, bound.CaptureState(), "改绑到场地/Slide"));
                }

                operations.Add(new Operations.RemoveHoldOperation(notes, hold));
                operations.Add(new Operations.InsertSlideOperation(notes, result.Field));
                foreach (var slide in result.Slides)
                    operations.Add(new Operations.InsertSlideOperation(notes, slide));
            }

            if (operations.Count > 0)
            {
                OperationManager.InvokeAndPush(new Operations.CompositeOperation("替换段落 HOLD", operations));
                CommitChanges();
            }
            return messages;
        }

        /// <summary>
        /// 没有任何子弹的 DAMAGE 在它自己的 LaneIndex 处生成一颗默认子弹（常规·圆形，默认速度），
        /// 避免导出一个没有子弹的空弹幕组。
        /// </summary>
        private void GenerateDefaultBullets()
        {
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
            }
        }

        /// <summary>
        /// Ongeki 检查：包括曲线烘焙、重复去除，以及场地重叠 / 绑定音符 warning。
        /// </summary>
        public bool C2SCheck()
        {
            // 先清理失效的 exside 区间（排在 HOLD 替换之前：替换会把 Pattern 的区间原样带到场地 Slide 上）
            var exSideMessages = CleanExSideRanges();
            // 再替换段落 HOLD（经由视图操作，可撤销），再同步到 ScoreBook
            var variantMessages = ReplaceHoldVariants();
            // 没有子弹的 DAMAGE 补一颗默认子弹（不产生提示消息）
            GenerateDefaultBullets();
            // 删除不在线上的 chip / long（排在 HOLD 替换之后：替换会先把它们改绑到新 Slide 上）
            var lineBoundMessages = RemoveInvalidLineBoundNotes();

            var score = ScoreBook.Score;
            var preprocessor = new Components.Ongeki.OngekiChartPreprocessor { OperationManager = OperationManager };

            // 1. 烘焙 Slide 的贝塞尔曲线控制点 / Slide-Fit（均记录为可撤销操作，不产生提示消息）
            if (score.Notes.Slides.Any(s => s.StepNotes.Any(p => p.IsCurve)))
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

            // 构建提示消息（曲线烘焙、默认子弹补充、多 key 段落替换均不再提示）
            var messages = new List<string>();
            if (removedTotal > 0)
                messages.Add(string.Format("Removed {0} duplicate note(s) (Tap:{1}, Bell:{2}, Flick:{3}).",
                    removedTotal, removedTap, removedBell, removedFlick));

            var errors = CheckIllegalPos();
            if (!string.IsNullOrEmpty(errors))
                messages.Add(errors);
            // 激光宽度（烘焙后检查）不合法时检查不通过
            var beamErrors = CheckBeamWidths(score.Notes);
            if (!string.IsNullOrEmpty(beamErrors))
            {
                messages.Add(beamErrors);
                errors = string.IsNullOrEmpty(errors) ? beamErrors : errors + "\n" + beamErrors;
            }

            messages.InsertRange(0, lineBoundMessages);
            messages.InsertRange(0, variantMessages);
            messages.InsertRange(0, exSideMessages);

            // 场地重叠仅为 warning，不阻止检查通过
            messages.AddRange(CheckFieldOverlap());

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
                NoteView.SelectSlideTool(SlideStepMode.Visible);  // 回到普通 Slide 模式
            }
        }
    }
}
