using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

using Ched.Core.Notes;

namespace Ched.UI
{
    /// <summary>
    /// C2SCheck。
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
        /// 宽度不合法、位置超出游戏区、或挂有 AIR 的 HOLD 会保留原样并给出提示。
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
                bool hasAir = new IAirable[] { hold.StartNote, hold.EndNote }.Any(p =>
                    notes.GetReferencedAir(p).Any() || notes.GetReferencedAirAction(p).Any() || notes.AirSlides.Any(a => a.ParentNote == p));
                if (hasAir)
                {
                    messages.Add(string.Format("段落 HOLD 上挂有 AIR，这是什么游戏", hold.StartTick));
                    continue;
                }

                var result = HoldVariants.Compile(hold);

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
        /// Ongeki 检查：包括AirSlide烘培、重复去除、HXD（ex hold）检测，以及场地重叠 warning。
        /// </summary>
        public bool C2SCheck()
        {
            
            // 先替换段落 HOLD（经由视图操作，可撤销），再同步到 ScoreBook
            var variantMessages = ReplaceHoldVariants();

            var score = ScoreBook.Score;
            var exporter = new Components.Exporter.C2sExporter()
            {
                operationManager = OperationManager,
                TicksPerBeat = score.TicksPerBeat
            };

            // 1. 烘焙滑条 & AirSlide 的贝塞尔曲线控制点
            bool hasCurve = score.Notes.Slides.Any(s => s.StepNotes.Any(p => p.IsCurve) || s.IsFitCurve)
                         || score.Notes.AirSlides.Any(s => s.AirSlideNotes.Any(p => p.IsCurve) || s.IsFitCurve);
            if (hasCurve)
            {
                exporter.ConvertNotes(ScoreBook);
                // ConvertNotes 遍历所有滑条和 AirSlide：普通曲线替换中继点，
                // Slide-Fit 则替换为两条 zigzag Slide；所有变更均记录为可撤销操作。
            }

            // 3. 收集 C2S 可以实际输出的 Air 父音符。
            // Damage(MNE) 也能作为父音符：官方格式允许把 AirSlide/其他挂在 DAMAGE（地雷）上
            //（见 MNE 行 + ASC/ASD 相邻写法，父类型列为 MNE）。
            var c2sAirParents = new HashSet<IAirable>(
                score.Notes.Taps.Cast<IAirable>()
                    .Concat(score.Notes.ExTaps)
                    .Concat(score.Notes.Flicks)
                    .Concat(score.Notes.Damages)
                    .Concat(score.Notes.Holds.SelectMany(h => new IAirable[] { h.StartNote, h.EndNote }))
                    .Concat(score.Notes.Slides
                        .Where(s => s.StepNotes.Count > 0)
                        .SelectMany(s => new IAirable[] { s.StartNote }.Concat(s.StepNotes))));

            // 自动修复 AirSlide 脱离绑定的父音符。
            // 曲线烘焙会替换 Slide 的台阶对象；此处同时处理仍指向旧台阶/不存在对象的 AirSlide。
            int reboundAirSlideCount = 0;
            var invalidAirSlides = new List<AirSlide>();
            foreach (var airSlide in score.Notes.AirSlides)
            {
                if (airSlide.AirSlideNotes.Count == 0)
                {
                    invalidAirSlides.Add(airSlide);
                    continue;
                }

                if (c2sAirParents.Contains(airSlide.ParentNote)) continue;

                // 按 tick/lane/width 查找唯一的、C2S 可输出的 IAirable 父音符。
                // C2S 无法表达没有父音符的 AirSlide，因此找不到唯一匹配时只能丢弃。
                // 备注：绑定已随修复 1 持久化进谱面文件；此处仅处理仍游离/指向已移除对象的
                // 旧数据或烘焙替换后的情况。
                if (airSlide.TryRebindParent(c2sAirParents))
                {
                    reboundAirSlideCount++;
                }
                else
                {
                    invalidAirSlides.Add(airSlide);
                }
            }
            score.Notes.AirSlides.RemoveAll(invalidAirSlides.Contains);

            // Air 和 AirAction 无法在不改变其语义的情况下重新绑定；
            // 对无效父引用或空动作序列，直接移除，避免 C2S 导出写出 ??? 父类型或抛异常。
            var invalidAirs = score.Notes.Airs
                .Where(air => !c2sAirParents.Contains(air.ParentNote))
                .ToList();
            score.Notes.Airs.RemoveAll(invalidAirs.Contains);

            var invalidAirActions = score.Notes.AirActions
                .Where(action => !c2sAirParents.Contains(action.ParentNote)
                    || action.ActionNotes.Count == 0
                    || action.ActionNotes.Any(note => note.Offset <= 0))
                .ToList();
            score.Notes.AirActions.RemoveAll(invalidAirActions.Contains);

            // 4. 去除重复的短音符（Tap/ExTap/Flick）
            int beforeTap = score.Notes.Taps.Count;
            int beforeExTap = score.Notes.ExTaps.Count;
            int beforeFlick = score.Notes.Flicks.Count;
            exporter.RemoveDuplicatedShortNotes(ScoreBook);
            int removedTap = beforeTap - score.Notes.Taps.Count;
            int removedExTap = beforeExTap - score.Notes.ExTaps.Count;
            int removedFlick = beforeFlick - score.Notes.Flicks.Count;
            int removedTotal = removedTap + removedExTap + removedFlick;

            // 4. 检测旧式 EXStart（ExTap 与 Hold/Slide 起点重叠）
            var hxdInfos = exporter.GetHxdHoldInfos(ScoreBook);
            int hxdCount = hxdInfos.Count;

            // 构建提示消息
            var messages = new List<string>();
            if (hasCurve)
                messages.Add("Slides Curves baked.");
            if (reboundAirSlideCount > 0)
                messages.Add(string.Format("Auto rebound {0} AirSlide to parent note.", reboundAirSlideCount));
            int removedInvalidAirTotal = invalidAirs.Count + invalidAirActions.Count + invalidAirSlides.Count;
            if (removedInvalidAirTotal > 0)
                messages.Add(string.Format(
                    "Deleted Buggy Airs.This message is not supposed to appear.",
                    removedInvalidAirTotal, invalidAirs.Count, invalidAirActions.Count, invalidAirSlides.Count));
            if (removedTotal > 0)
                messages.Add(string.Format("Removed {0} duplicate note(s) (Tap:{1}, ExTap:{2}, Flick:{3}).",
                    removedTotal, removedTap, removedExTap, removedFlick));
            if (hxdCount > 0)
                messages.Add(string.Format("ExHold set.", hxdCount));

            var errors = CheckIllegalPos();
            if (!string.IsNullOrEmpty(errors))
                messages.Add(errors);

            messages.InsertRange(0, variantMessages);

            // 场地重叠仅为 warning，不阻止检查通过
            messages.AddRange(CheckFieldOverlap());
            messages.AddRange(CheckLineBoundNotes());

            if (messages.Count > 0)
            {
                MessageBox.Show(this, string.Join("\n", messages), "Ongeki Check", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            if (!string.IsNullOrEmpty(errors))
                return false;

            return true;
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
