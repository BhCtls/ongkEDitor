using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

using Ched.Configuration;
using Ched.Core.Notes;

namespace Ched.UI
{
    /// <summary>Ongeki Check 可单独开关的步骤（帮助 → Ongeki Check 偏好）。</summary>
    [Flags]
    internal enum OngekiCheckSteps
    {
        None = 0,
        CleanExSide = 1 << 0,
        ReplaceHoldVariants = 1 << 1,
        DefaultBullets = 1 << 2,
        RemoveOffLineNotes = 1 << 3,
        BakeCurves = 1 << 4,
        RemoveDuplicates = 1 << 5,
        CheckBeamWidths = 1 << 6,
        FieldOverlapWarning = 1 << 7,
        FieldCrossingWarning = 1 << 8
    }

    /// <summary>
    /// Ongeki 检查。
    /// </summary>
    public partial class MainForm : Form
    {
        /// <summary>偏好菜单中的步骤（按执行顺序）：步骤、显示名、说明。</summary>
        private static readonly Tuple<OngekiCheckSteps, string, string>[] OngekiCheckStepItems =
        {
            Tuple.Create(OngekiCheckSteps.CleanExSide, "清理失效的 EX 墙", "把 exside 区间裁剪到所在墙的时间范围内，去掉落在墙外的区间。"),
            Tuple.Create(OngekiCheckSteps.ReplaceHoldVariants, "替换段落 HOLD", "把变体 HOLD 替换为场地 Slide + 红绿蓝 Slide。"),
            Tuple.Create(OngekiCheckSteps.DefaultBullets, "为空弹幕组生成默认子弹", "没有子弹的 DAMAGE 在自身位置补一颗默认子弹。"),
            Tuple.Create(OngekiCheckSteps.RemoveOffLineNotes, "删除不在线上的 CHIP/LONG", "宿主已不存在、或时间超出宿主的 CHIP/LONG 会被删除。"),
            Tuple.Create(OngekiCheckSteps.BakeCurves, "烘焙曲线 / Slide-Fit", "把 Slide 的贝塞尔控制点烘焙为折线。"),
            Tuple.Create(OngekiCheckSteps.RemoveDuplicates, "去除重复的短音符", "删除位置完全相同的重复 Tap / BELL / Flick。"),
            Tuple.Create(OngekiCheckSteps.CheckBeamWidths, "检查激光宽度", "激光各节点宽度不一致或不是 widthID 档位时报错（报错时检查不通过）。"),
            Tuple.Create(OngekiCheckSteps.FieldOverlapWarning, "场地重叠警告", "同一侧的两面墙时间区间相交时给出警告。"),
            Tuple.Create(OngekiCheckSteps.FieldCrossingWarning, "场地与渲染不符警告", "左右墙在一段中间交叉时给出警告。")
        };

        private static bool IsOngekiCheckStepEnabled(OngekiCheckSteps step)
            => (ApplicationSettings.Default.DisabledOngekiCheckSteps & (int)step) == 0;

        private static void SetOngekiCheckStepEnabled(OngekiCheckSteps step, bool enabled)
        {
            int disabled = ApplicationSettings.Default.DisabledOngekiCheckSteps;
            ApplicationSettings.Default.DisabledOngekiCheckSteps = enabled ? disabled & ~(int)step : disabled | (int)step;
        }

        /// <summary>帮助菜单中的“Ongeki Check 偏好”：逐项勾选 Ongeki Check 执行哪些步骤。勾选时菜单不关闭，方便连续设置。</summary>
        private ToolStripMenuItem CreateOngekiCheckPreferenceMenu()
        {
            var items = OngekiCheckStepItems.Select(p =>
            {
                var item = CreateSettingToggle(p.Item2, () => IsOngekiCheckStepEnabled(p.Item1), value => SetOngekiCheckStepEnabled(p.Item1, value));
                item.ToolTipText = p.Item3;
                return (ToolStripItem)item;
            }).ToArray();
            var menu = new ToolStripMenuItem("Ongeki Check 偏好", null, items);
            menu.DropDown.Closing += (s, e) =>
            {
                if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true;
            };
            return menu;
        }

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

        /// <summary>一面墙（场地 Slide 的一侧，或种类为左 / 右墙的 LINE）的折线，position 为 lane 坐标。</summary>
        private sealed class WallPath
        {
            public int Start;
            public int End;
            public List<Tuple<int, float>> Points = new List<Tuple<int, float>>();

            /// <summary>tick 处的位置（tick 须在 [Start, End] 内）。</summary>
            public float At(int tick)
            {
                for (int i = 0; i < Points.Count - 1; i++)
                {
                    var a = Points[i];
                    var b = Points[i + 1];
                    if (tick < a.Item1 || tick > b.Item1) continue;
                    if (b.Item1 == a.Item1) return b.Item2;
                    return a.Item2 + (b.Item2 - a.Item2) * (tick - a.Item1) / (float)(b.Item1 - a.Item1);
                }
                return Points[Points.Count - 1].Item2;
            }
        }

        /// <summary>
        /// 收集左墙 / 右墙：场地 Slide 的左右边界（缺少的那一侧除外）与种类为 LeftSide / RightSide 的 LINE。
        /// 应在曲线烘焙、段落 HOLD 替换之后调用。
        /// </summary>
        private Dictionary<LineKind, List<WallPath>> CollectWalls()
        {
            var walls = new Dictionary<LineKind, List<WallPath>>
            {
                { LineKind.LeftSide, new List<WallPath>() },
                { LineKind.RightSide, new List<WallPath>() }
            };
            var notes = NoteView.Notes;
            foreach (var slide in notes.Slides.Where(s => s.IsField && s.StepNotes.Count > 0))
            {
                foreach (var side in walls.Keys)
                {
                    if (!slide.HasLine(side)) continue;
                    var path = new WallPath();
                    foreach (int tick in slide.GetLineBreakTicks().Distinct().OrderBy(p => p))
                    {
                        float x;
                        if (slide.TryGetLinePosition(side, 0, tick, out x)) path.Points.Add(Tuple.Create(tick, x));
                    }
                    if (path.Points.Count < 2) continue;
                    path.Start = path.Points[0].Item1;
                    path.End = path.Points[path.Points.Count - 1].Item1;
                    walls[side].Add(path);
                }
            }
            foreach (var line in notes.Lines.Where(l => l.Kind == LineKind.LeftSide || l.Kind == LineKind.RightSide))
            {
                var path = new WallPath();
                path.Points.AddRange(line.GetPoints().Select(p => Tuple.Create(p.Tick, p.Position)));
                if (path.Points.Count < 2) continue;
                path.Start = path.Points[0].Item1;
                path.End = path.Points[path.Points.Count - 1].Item1;
                walls[line.Kind].Add(path);
            }
            foreach (var list in walls.Values) list.Sort((a, b) => a.Start.CompareTo(b.Start));
            return walls;
        }

        /// <summary>tick 的显示位置：小节号（与编辑器左侧相同，从 001 起）+ 小节内 tick。</summary>
        private string FormatTickPosition(int tick)
        {
            var score = ScoreBook.Score;
            try
            {
                var position = new Core.BarIndexCalculator(score.TicksPerBeat, score.Events.TimeSignatureChangeEvents).GetBarPositionFromTick(tick);
                return string.Format("tick {0}（小节 {1:000} + {2}）", tick, position.BarIndex + 1, position.TickOffset);
            }
            catch (InvalidOperationException)
            {
                // 0 tick 处没有拍子事件时取不到小节位置
                return string.Format("tick {0}", tick);
            }
        }

        /// <summary>条数过多时只保留前 limit 条，末尾注明省略了几条。</summary>
        private static List<string> Truncate(List<string> messages, int limit = 20)
        {
            if (messages.Count <= limit) return messages;
            var res = messages.Take(limit).ToList();
            res.Add(string.Format("……另有 {0} 处同类警告未列出。", messages.Count - limit));
            return res;
        }

        /// <summary>
        /// 场地重叠：同一侧的两面墙时间区间相交（只差 1 tick 也算）。
        /// 渲染器只在“前一面墙的尾与后一面墙的头严格在同一时刻”时才能正确接上场地，
        /// 重叠时黑色场地区域会偏离墙（墙画对了，场地没跟上）。返回 warning 文本，含位置与重叠 tick 数。
        /// </summary>
        private List<string> CheckFieldOverlap(Dictionary<LineKind, List<WallPath>> walls)
        {
            var warnings = new List<string>();
            foreach (var pair in walls)
            {
                string side = pair.Key == LineKind.LeftSide ? "左墙" : "右墙";
                var list = pair.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    for (int j = i + 1; j < list.Count && list[j].Start < list[i].End; j++)
                    {
                        int overlapEnd = Math.Min(list[i].End, list[j].End);
                        warnings.Add(string.Format("场地重叠：{0} tick {1}-{2} 与 tick {3}-{4} 重叠 {5} tick，从 {6} 起（重叠处位置 {7:0.##} / {8:0.##} lane）",
                            side, list[i].Start, list[i].End, list[j].Start, list[j].End,
                            overlapEnd - list[j].Start, FormatTickPosition(list[j].Start),
                            list[i].At(list[j].Start), list[j].At(list[j].Start)));
                    }
                }
            }
            return Truncate(warnings);
        }

        /// <summary>
        /// 场地与渲染不符：左右墙在某一段的中间交叉（右墙 − 左墙 在段内由正变负或由负变正）。
        /// 渲染器把每一段场地画成一个四边形并按固定对角线切成两个三角形，交叉不在节点上时会多画出一块楔形。
        /// 段由左右两侧全部墙节点的时刻划分；没有墙的一侧按默认边缘（lane 0 / LanesCount）计算，与渲染器一致。
        /// 交叉恰好落在节点上（该处左右 X 相同）时不报。
        /// </summary>
        private List<string> CheckFieldCrossing(Dictionary<LineKind, List<WallPath>> walls)
        {
            var warnings = new List<string>();
            var ticks = walls.Values.SelectMany(p => p).SelectMany(p => p.Points.Select(q => q.Item1)).Distinct().OrderBy(p => p).ToList();

            // 段 (t0, t1) 内覆盖该侧的墙；没有则为 null（取默认边缘）
            WallPath covering(LineKind side, int t0, int t1) => walls[side].LastOrDefault(p => p.Start <= t0 && p.End >= t1);

            for (int i = 0; i < ticks.Count - 1; i++)
            {
                int t0 = ticks[i], t1 = ticks[i + 1];
                var left = covering(LineKind.LeftSide, t0, t1);
                var right = covering(LineKind.RightSide, t0, t1);
                if (left == null && right == null) continue;

                float l0 = left == null ? 0 : left.At(t0), l1 = left == null ? 0 : left.At(t1);
                float r0 = right == null ? Core.Constants.LanesCount : right.At(t0), r1 = right == null ? Core.Constants.LanesCount : right.At(t1);
                float d0 = r0 - l0, d1 = r1 - l1;
                if (Math.Abs(d0) < 1e-4 || Math.Abs(d1) < 1e-4 || (d0 > 0) == (d1 > 0)) continue;

                int cross = t0 + (int)Math.Round((t1 - t0) * d0 / (d0 - d1));
                warnings.Add(string.Format("场地与渲染不符：tick {0}-{1} 。请在大约{2}处为墙壁slide增加0宽中继点",
                    t0, t1, FormatTickPosition(cross)));
            }
            return Truncate(warnings);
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
        /// 各步骤可在“帮助 → Ongeki Check 偏好”中单独关闭（见 <see cref="OngekiCheckSteps"/>）。
        /// </summary>
        public bool C2SCheck()
        {
            var none = new List<string>();
            // 先清理失效的 exside 区间（排在 HOLD 替换之前：替换会把 Pattern 的区间原样带到场地 Slide 上）
            var exSideMessages = IsOngekiCheckStepEnabled(OngekiCheckSteps.CleanExSide) ? CleanExSideRanges() : none;
            // 再替换段落 HOLD（经由视图操作，可撤销），再同步到 ScoreBook
            var variantMessages = IsOngekiCheckStepEnabled(OngekiCheckSteps.ReplaceHoldVariants) ? ReplaceHoldVariants() : none;
            // 没有子弹的 DAMAGE 补一颗默认子弹（不产生提示消息）
            if (IsOngekiCheckStepEnabled(OngekiCheckSteps.DefaultBullets))
                GenerateDefaultBullets();
            // 删除不在线上的 chip / long（排在 HOLD 替换之后：替换会先把它们改绑到新 Slide 上）
            var lineBoundMessages = IsOngekiCheckStepEnabled(OngekiCheckSteps.RemoveOffLineNotes) ? RemoveInvalidLineBoundNotes() : none;

            var score = ScoreBook.Score;
            var preprocessor = new Components.Ongeki.OngekiChartPreprocessor { OperationManager = OperationManager };

            // 1. 烘焙 Slide 的贝塞尔曲线控制点 / Slide-Fit（均记录为可撤销操作，不产生提示消息）
            if (IsOngekiCheckStepEnabled(OngekiCheckSteps.BakeCurves) && score.Notes.Slides.Any(s => s.StepNotes.Any(p => p.IsCurve)))
                preprocessor.BakeAllSlides(ScoreBook);

            // 构建提示消息（曲线烘焙、默认子弹补充、多 key 段落替换均不再提示）
            var messages = new List<string>();

            // 2. 去除重复的短音符（Tap/BELL/Flick）
            if (IsOngekiCheckStepEnabled(OngekiCheckSteps.RemoveDuplicates))
            {
                int beforeTap = score.Notes.Taps.Count;
                int beforeBell = score.Notes.ExTaps.Count;
                int beforeFlick = score.Notes.Flicks.Count;
                preprocessor.RemoveDuplicatedShortNotes(ScoreBook);
                int removedTap = beforeTap - score.Notes.Taps.Count;
                int removedBell = beforeBell - score.Notes.ExTaps.Count;
                int removedFlick = beforeFlick - score.Notes.Flicks.Count;
                int removedTotal = removedTap + removedBell + removedFlick;
                if (removedTotal > 0)
                    messages.Add(string.Format("Removed {0} duplicate note(s) (Tap:{1}, Bell:{2}, Flick:{3}).",
                        removedTotal, removedTap, removedBell, removedFlick));
            }

            var errors = CheckIllegalPos();
            if (!string.IsNullOrEmpty(errors))
                messages.Add(errors);
            // 激光宽度（烘焙后检查）不合法时检查不通过
            if (IsOngekiCheckStepEnabled(OngekiCheckSteps.CheckBeamWidths))
            {
                var beamErrors = CheckBeamWidths(score.Notes);
                if (!string.IsNullOrEmpty(beamErrors))
                {
                    messages.Add(beamErrors);
                    errors = string.IsNullOrEmpty(errors) ? beamErrors : errors + "\n" + beamErrors;
                }
            }

            messages.InsertRange(0, lineBoundMessages);
            messages.InsertRange(0, variantMessages);
            messages.InsertRange(0, exSideMessages);

            // 场地重叠 / 场地与渲染不符仅为 warning，不阻止检查通过
            bool checkOverlap = IsOngekiCheckStepEnabled(OngekiCheckSteps.FieldOverlapWarning);
            bool checkCrossing = IsOngekiCheckStepEnabled(OngekiCheckSteps.FieldCrossingWarning);
            if (checkOverlap || checkCrossing)
            {
                var walls = CollectWalls();
                if (checkOverlap) messages.AddRange(CheckFieldOverlap(walls));
                if (checkCrossing) messages.AddRange(CheckFieldCrossing(walls));
            }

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
