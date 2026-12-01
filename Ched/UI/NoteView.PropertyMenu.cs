using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

using Ched.Core;
using Ched.Core.Notes;
using Ched.Core.Ongeki;
using Ched.Drawing;
using Ched.Plugins;
using Ched.UI.Operations;

namespace Ched.UI
{
    // 编辑模式下的右键属性菜单：手上持有某种音符时，右键同类音符弹出级联菜单修改属性。
    partial class NoteView
    {
        /// <summary>当前弹出的属性菜单里用到的图标，菜单关闭时释放。</summary>
        private readonly List<Image> propertyMenuImages = new List<Image>();

        /// <summary>可出现在右键菜单「插件」项里的处理插件。</summary>
        public IList<IScorePlugin> ContextPlugins { get; set; } = new List<IScorePlugin>();

        /// <summary>
        /// 运行插件（由主窗体提供，与主菜单运行插件相同）。为 null 时不显示「插件」项。
        /// 参数：插件、范围、右键的目标 Slide、右键的目标 Damage（没有时为 null）。
        /// </summary>
        public Action<IScorePlugin, SelectionRange, IList<Slide>, IList<Damage>> RunContextPlugin { get; set; }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            // Rx 的 mouseUp 依赖基类触发事件
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Right || !Editable || EditMode != EditMode.Edit) return;

            var scorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(e.Location);
            var menu = BuildPropertyMenu(scorePos);
            if (menu == null) return;
            menu.Closed += (s, args) => BeginInvoke(new Action(() =>
            {
                menu.Dispose();
                foreach (var image in propertyMenuImages) image.Dispose();
                propertyMenuImages.Clear();
            }));
            menu.Show(this, e.Location);
        }

        /// <summary>手上那一类音符在 scorePos 处命中时构建属性菜单；没有命中或没有可编辑属性时返回 null。</summary>
        private ContextMenuStrip BuildPropertyMenu(PointF scorePos)
        {
            var menu = new ContextMenuStrip();
            bool built;
            switch (NewNoteType)
            {
                case NoteType.Tap: built = BuildTapMenu(menu, scorePos); break;
                case NoteType.Crush: built = BuildCrushMenu(menu, scorePos); break;
                case NoteType.ExTap: built = BuildExTapMenu(menu, scorePos); break;
                case NoteType.Flick: built = BuildFlickMenu(menu, scorePos); break;
                case NoteType.Damage: built = BuildDamageMenu(menu, scorePos); break;
                case NoteType.Bullet: built = BuildBulletMenu(menu, scorePos); break;
                case NoteType.SlaNote: built = BuildSlaMenu(menu, scorePos); break;
                case NoteType.LineChip:
                case NoteType.LineLong: built = BuildLineBoundMenu(menu, scorePos); break;
                case NoteType.Line: built = BuildLineMenu(menu, scorePos); break;
                case NoteType.Hold: built = BuildHoldMenu(menu, scorePos); break;
                case NoteType.Slide: built = BuildSlideMenu(menu, scorePos); break;
                default: built = false; break;
            }

            if (!built || menu.Items.Count == 0)
            {
                menu.Dispose();
                foreach (var image in propertyMenuImages) image.Dispose();
                propertyMenuImages.Clear();
                return null;
            }

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Cancel"));
            return menu;
        }

        #region 各类音符的菜单

        /// <summary>TAP 没有可编辑的属性，只有「复制」。</summary>
        private bool BuildTapMenu(ContextMenuStrip menu, PointF scorePos)
        {
            var note = Notes.Taps.Reverse().FirstOrDefault(p => GetClickableRectFromNotePosition(p.Tick, p.LaneIndex, p.Width).Contains(scorePos));
            if (note == null) return false;
            var targets = ResolveTargets(note, GetSelectedNotes().Taps, null);
            AddCopyItem(menu, targets, (n, t) => n.Taps.AddRange(t), p => p.Tick);
            return true;
        }

        /// <summary>CRUSH 没有可编辑的属性，只有「复制」。点中起点或终点（第一条 lane 的两端，同拖动的判定）。</summary>
        private bool BuildCrushMenu(ContextMenuStrip menu, PointF scorePos)
        {
            var note = Notes.Crushes.Reverse().FirstOrDefault(p => p.CrushLanes.Count > 0
                && (GetClickableRectFromNotePosition(p.CrushLanes[0].StartTick, p.CrushLanes[0].StartLaneIndex, p.CrushLanes[0].StartWidth).Contains(scorePos)
                    || GetClickableRectFromNotePosition(p.CrushLanes[0].EndTick, p.CrushLanes[0].EndLaneIndex, p.CrushLanes[0].EndWidth).Contains(scorePos)));
            if (note == null) return false;
            var targets = ResolveTargets(note, GetSelectedNotes().Crushes, null);
            AddCopyItem(menu, targets, (n, t) => n.Crushes.AddRange(t), p => p.StartTick);
            return true;
        }

        private bool BuildExTapMenu(ContextMenuStrip menu, PointF scorePos)
        {
            var note = Notes.ExTaps.Reverse().FirstOrDefault(p => GetClickableRectFromNotePosition(p).Contains(scorePos));
            if (note == null) return false;
            var selected = GetSelectedNotes();
            var targets = ResolveTargets(note, selected.ExTaps, null);

            AddEnumItem(menu, "(&T) Type", targets, p => p.ExTapType, (p, v) => p.ExTapType = v,
                Enum.GetValues(typeof(ExTapType)).Cast<ExTapType>(), v => v.ToString(), "修改 BELL Type");
            AddMirrorItem(menu, targets, (n, t) => n.ExTaps.AddRange(t));
            AddCopyItem(menu, targets, (n, t) => n.ExTaps.AddRange(t), p => p.Tick);
            return true;
        }

        private bool BuildFlickMenu(ContextMenuStrip menu, PointF scorePos)
        {
            var note = Notes.Flicks.Reverse().FirstOrDefault(p => GetClickableRectFromNotePosition(p.Tick, p.LaneIndex, p.Width).Contains(scorePos));
            if (note == null) return false;
            var targets = ResolveTargets(note, GetSelectedNotes().Flicks, null);

            AddEnumItem(menu, "(&D) 方向", targets, p => p.Direction, (p, v) => p.Direction = v,
                Enum.GetValues(typeof(FlickDirection)).Cast<FlickDirection>(), v => v.ToString(), "修改 FLICK 方向");
            AddMirrorItem(menu, targets, (n, t) => n.Flicks.AddRange(t));
            AddCopyItem(menu, targets, (n, t) => n.Flicks.AddRange(t), p => p.Tick);
            return true;
        }

        private bool BuildDamageMenu(ContextMenuStrip menu, PointF scorePos)
        {
            var note = EditableDamages.Reverse().FirstOrDefault(p => GetClickableRectFromNotePosition(p.Tick, p.LaneIndex, p.Width).Contains(scorePos));
            if (note == null) return false;
            var targets = ResolveTargets(note, GetSelectedNotes().Damages, null);

            AddEnumItem(menu, "(&S) Shooter", targets, p => p.Shooter, (p, v) => p.Shooter = v,
                Enum.GetValues(typeof(BulletShooter)).Cast<BulletShooter>(), v => v.ToString(), "修改 DAMAGE Shooter");
            AddEnumItem(menu, "(&T) Target", targets, p => p.Target, (p, v) => p.Target = v,
                Enum.GetValues(typeof(BulletTarget)).Cast<BulletTarget>(), v => v.ToString(), "修改 DAMAGE Target");
            AddEnumItem(menu, "(&Z) Size", targets, p => p.Size, (p, v) => p.Size = v,
                Enum.GetValues(typeof(BulletSize)).Cast<BulletSize>(), v => v.ToString(), "修改 DAMAGE Size");
            AddNumberItem(menu, "(&P) PlaceOffset", targets, p => p.PlaceOffset,
                v => ApplyProperty("修改 DAMAGE PlaceOffset", targets, p => p.PlaceOffset, (p, x) => p.PlaceOffset = x, (int)Math.Round(v)));
            AddNumberItem(menu, "(&R) RandomOffset", targets, p => p.RandomOffset,
                v => ApplyProperty("修改 DAMAGE RandomOffset", targets, p => p.RandomOffset, (p, x) => p.RandomOffset = x, (int)Math.Round(v)));
            AddMirrorItem(menu, targets, (n, t) => n.Damages.AddRange(t));
            AddCopyItem(menu, targets, (n, t) => n.Damages.AddRange(t), p => p.Tick);
            // 插件（差速 / 发射位置镜像复制等）处理这些 Damage 上的子弹；&P 已被 PlaceOffset 占用
            AddPluginItem(menu, SlideProcessingTarget.Damage, note, targets, GetSelectedNotes().Damages,
                p => new[] { (p.Tick, p.LaneIndex, p.Width) }, note.Tick, text: "(&U) 插件");
            return true;
        }

        private bool BuildBulletMenu(ContextMenuStrip menu, PointF scorePos)
        {
            var note = HitTestBullet(scorePos);
            if (note == null) return false;
            var targets = ResolveTargets(note, GetSelectedNotes().Bullets, null);

            AddEnumItem(menu, "(&S) 样式", targets, p => p.Variant, null,
                BulletVariants.All, BulletVariants.DisplayName, "修改 BULLET 样式",
                null, v => CreatePropertyMenuBulletIcon(v),
                v => ApplyBulletChange("修改 BULLET 样式", targets, p => p.Variant = v));
            AddNumberItem(menu, "(&P) Speed", targets, p => p.Speed,
                v => ApplyBulletChange("修改 BULLET Speed", targets, p => p.Speed = v));
            AddNumberItem(menu, "(&O) Offset", targets, p => p.LaneOffset,
                v => ApplyBulletChange("修改 BULLET Offset", targets, p => p.LaneOffset = (int)Math.Round(v)));
            AddMirrorItem(menu, targets, (n, t) => n.Bullets.AddRange(t));
            AddCopyItem(menu, targets, (n, t) => n.Bullets.AddRange(t), p => p.Tick);
            return true;
        }

        private bool BuildSlaMenu(ContextMenuStrip menu, PointF scorePos)
        {
            var note = Notes.Slas.Reverse().FirstOrDefault(p =>
                GetClickableRectFromNotePosition(p.StartTick, p.LaneIndex, p.Width).Contains(scorePos)
                || GetClickableRectFromNotePosition(p.EndTick, p.LaneIndex, p.Width).Contains(scorePos));
            if (note == null) return false;
            var targets = ResolveTargets(note, GetSelectedNotes().Slas, null);

            AddEnumItem(menu, "(&C) Channel", targets, p => p.Channel, (p, v) => p.Channel = v,
                Enumerable.Range(0, 15), v => GetSlaChannelName(v), "修改 SLA Channel");
            AddCopyItem(menu, targets, (n, t) => n.Slas.AddRange(t), p => p.StartTick);
            return true;
        }

        private bool BuildLineBoundMenu(ContextMenuStrip menu, PointF scorePos)
        {
            LineBoundNote note = null;
            if (NewNoteType == NoteType.LineChip)
            {
                note = Notes.LineChips.Reverse().FirstOrDefault(p =>
                {
                    RectangleF rect;
                    return TryGetLineBoundRect(p, p.Tick, out rect) && rect.Contains(scorePos);
                });
            }
            else
            {
                note = Notes.LineLongs.Reverse().FirstOrDefault(p =>
                {
                    RectangleF startRect, endRect;
                    return (TryGetLineBoundRect(p, p.StartTick, out startRect) && startRect.Contains(scorePos))
                        || (TryGetLineBoundRect(p, p.EndTick, out endRect) && endRect.Contains(scorePos));
                });
            }
            if (note == null) return false;

            var selected = GetSelectedNotes();
            IEnumerable<LineBoundNote> selectedSameKind = NewNoteType == NoteType.LineChip
                ? selected.LineChips.Cast<LineBoundNote>()
                : selected.LineLongs.Cast<LineBoundNote>();
            var targets = ResolveTargets(note, selectedSameKind, null);

            AddEnumItem(menu, "(&X) EX化", targets, p => p.IsEx, (p, v) => p.IsEx = v,
                new[] { true, false }, v => v ? "开" : "关", "修改 EX化");
            AddMirrorItem(menu, targets, (n, t) =>
            {
                n.LineChips.AddRange(t.OfType<LineChip>());
                n.LineLongs.AddRange(t.OfType<LineLong>());
            });
            AddCopyItem(menu, targets, (n, t) =>
            {
                n.LineChips.AddRange(t.OfType<LineChip>());
                n.LineLongs.AddRange(t.OfType<LineLong>());
            }, q => q is LineLong l ? l.StartTick : ((LineChip)q).Tick);
            // 插件（静音等）处理这些 CHIP / LONG 所在的 Slide
            IEnumerable<(int Tick, int LaneIndex, int Width)> boundNodes(LineBoundNote q)
            {
                var ticks = q is LineLong l ? new[] { l.StartTick, l.EndTick } : new[] { ((LineChip)q).Tick };
                foreach (int t in ticks)
                {
                    float position;
                    if (q.TryGetPosition(t, out position)) yield return (t, (int)Math.Floor(position), 1);
                }
            }
            if (targets.All(q => boundNodes(q).Any()))
            {
                AddPluginItem(menu, SlideProcessingTarget.LineBound, note, targets, selectedSameKind, boundNodes,
                    GetTickFromYPosition(scorePos.Y), t => t.Select(q => q.Host).OfType<Slide>().Distinct().ToList());
            }
            return true;
        }

        private bool BuildLineMenu(ContextMenuStrip menu, PointF scorePos)
        {
            int tick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), 0);
            LineRef found;
            if (!LineHostHelper.TryFindNearestLine(Notes.Lines.Cast<ILineHost>(), tick, scorePos.X / (UnitLaneWidth + BorderThickness), 1.5f, out found)) return false;
            var line = found.Host as Line;
            if (line == null) return false;

            var targets = ResolveTargets(line, GetSelectedLines(), null);
            var parent = new ToolStripMenuItem("(&K) 种类");
            int index = 0;
            foreach (LineKind kind in Enum.GetValues(typeof(LineKind)))
            {
                var value = kind;
                if (kind == LineKind.Other)
                {
                    // 彩色线：颜色只能从 OngekiColors 的 20 色中选（所见即导出）；彩色线不能绑定 CHIP / LONG
                    var other = new ToolStripMenuItem("(&" + GetMnemonic(index++) + ") Colorful",
                        CreatePropertyMenuSwatch(GetLineKindColor(kind, targets[0].OtherColor)));
                    other.Checked = targets.All(p => p.Kind == LineKind.Other);
                    other.Enabled = targets.All(p => p.Kind == LineKind.Other || !Notes.GetBoundNotes(p).Any());
                    for (int id = 0; id < OngekiColors.Count; id++)
                    {
                        var color = OngekiColors.GetColor(id);
                        var colorItem = new ToolStripMenuItem(string.Format("{0}. {1}", id, OngekiColors.GetName(id)),
                            CreatePropertyMenuSwatch(color), (s, e) => OnLineKindSelected(targets, LineKind.Other, color));
                        colorItem.Checked = targets.All(p => p.Kind == LineKind.Other && OngekiColors.NearestColorId(p.OtherColor) == OngekiColors.NearestColorId(color));
                        other.DropDownItems.Add(colorItem);
                    }
                    parent.DropDownItems.Add(other);
                    continue;
                }
                var item = new ToolStripMenuItem("(&" + GetMnemonic(index++) + ") " + kind.ToString().Replace("&", "&&"),
                    CreatePropertyMenuSwatch(GetLineKindColor(kind, targets[0].OtherColor)),
                    (s, e) => OnLineKindSelected(targets, value, null));
                item.Checked = targets.All(p => p.Kind == kind);
                parent.DropDownItems.Add(item);
            }
            menu.Items.Add(parent);
            if (targets.All(p => p.Kind == LineKind.Other))
            {
                AddNumberItem(menu, "(&B) 亮度", targets, p => p.Brightness,
                    v => ApplyProperty("修改彩色线亮度", targets, p => p.Brightness, (p, x) => p.Brightness = x, (int)Math.Round(v)));
            }
            AddMirrorItem(menu, targets, (n, t) => n.Lines.AddRange(t));
            AddCopyItem(menu, targets, (n, t) => n.Lines.AddRange(t), p => p.StartTick);
            return true;
        }

        private void OnLineKindSelected(IList<Line> targets, LineKind kind, Color? color)
        {
            const string description = "修改 LINE 种类";
            var ops = new List<IOperation>();
            foreach (var line in targets)
            {
                var target = line;
                bool kindChanges = target.Kind != kind;
                bool colorChanges = color.HasValue && target.OtherColor.ToArgb() != color.Value.ToArgb();
                if (!kindChanges && !colorChanges) continue;

                if (colorChanges)
                    ops.Add(new ChangeNotePropertyOperation<Color>(description, target.OtherColor, color.Value, v => target.OtherColor = v));
                if (!kindChanges) continue;

                ops.Add(new ChangeNotePropertyOperation<LineKind>(description, target.Kind, kind, v => target.Kind = v));
                // 绑在这条线上的 CHIP / LONG 一并改绑（线的种类变了，绑定的颜色要跟着变，否则位置取不到）
                foreach (var note in Notes.GetBoundNotes(target).ToList())
                {
                    var before = note.CaptureState();
                    note.Bind(target, kind, note.Ordinal);
                    var after = note.CaptureState();
                    note.RestoreState(before);
                    ops.Add(new ChangeLineBoundNoteOperation(note, before, after, description));
                }
            }
            CommitPropertyOperations(description, ops);
        }

        private bool BuildHoldMenu(ContextMenuStrip menu, PointF scorePos)
        {
            var note = Notes.Holds.Reverse().FirstOrDefault(p => p.Variant == NewHoldVariant
                && (GetClickableRectFromNotePosition(p.StartTick, p.LaneIndex, p.Width).Contains(scorePos)
                    || GetClickableRectFromNotePosition(p.EndNote.Tick, p.LaneIndex, p.Width).Contains(scorePos)));
            if (note == null) return false;
            var variant = note.Variant;
            var targets = ResolveTargets(note, GetSelectedNotes().Holds, p => p.Variant == variant);

            // 宽度不合法的段落、会让绑定音符脱绑（key 数变化）的段落不可选
            bool isEnabled(HoldVariant v) => HoldVariants.IsAvailable(v) && targets.All(p =>
                HoldVariants.IsValidWidth(v, p.Width)
                && (HoldVariants.KeyCount(v) == HoldVariants.KeyCount(p.Variant) || !Notes.GetBoundNotes(p).Any()));

            AddEnumItem(menu, "(&V) 段落", targets, p => p.Variant, (p, v) => p.Variant = v,
                Enum.GetValues(typeof(HoldVariant)).Cast<HoldVariant>(), HoldVariants.DisplayName, "修改 HOLD 段落", isEnabled);
            AddMirrorItem(menu, targets, (n, t) => n.Holds.AddRange(t));
            AddCopyItem(menu, targets, (n, t) => n.Holds.AddRange(t), p => p.StartTick);
            return true;
        }

        private bool BuildSlideMenu(ContextMenuStrip menu, PointF scorePos)
        {
            var variant = NewSlideVariant;
            var note = Notes.Slides.Reverse().FirstOrDefault(p => p.Variant == variant && HitTestSlide(p, scorePos));
            if (note == null) return false;
            var targets = ResolveTargets(note, GetSelectedNotes().Slides, p => p.Variant == variant);

            if (variant == SlideVariant.Normal)
            {
                // 会让带 CHIP / LONG 的线消失的缺色不可选
                bool isEnabled(SlideMissingColor v) => targets.All(p => !Notes.GetBoundNotes(p).Any(q => SlideMissingColors.Lacks(v, q.Color)));
                AddEnumItem(menu, "(&M) 缺少颜色", targets, p => p.MissingColor, (p, v) => p.MissingColor = v,
                    SlideMissingColors.All, SlideMissingColors.DisplayName, "修改 SLIDE 缺少颜色", isEnabled,
                    v => CreatePropertyMenuMissingColorIcon(v));
            }
            if (variant == SlideVariant.Field)
            {
                // 墙上有 CHIP / LONG 或 EX 墙区间时不能去掉这面墙
                bool isEnabled(SlideMissingColor v) => targets.All(p =>
                    !Notes.GetBoundNotes(p).Any(q => SlideMissingColors.Lacks(v, q.Color))
                    && ExSideHelper.Walls.All(side => !SlideMissingColors.Lacks(v, side) || p.GetExSideRanges(side).Count == 0));
                AddEnumItem(menu, "(&M) 缺少墙", targets, p => p.MissingColor, (p, v) => p.MissingColor = v,
                    SlideMissingColors.FieldValues, SlideMissingColors.WallDisplayName, "修改场地 SLIDE 缺少墙", isEnabled);
            }
            if (variant == SlideVariant.Beam)
            {
                AddNumberItem(menu, "(&O) ShootOffset", targets, p => p.BeamShootOffset,
                    v => ApplyProperty("修改 BEAM ShootOffset", targets, p => p.BeamShootOffset, (p, x) => p.BeamShootOffset = x, (int)Math.Round(v)));
            }
            if (variant == SlideVariant.Colorful)
            {
                AddColorfulColorItem(menu, targets);
                // 亮度只对预设颜色有效（自定义颜色的亮度由 R/G/B 分量决定）
                if (targets.All(p => !p.IsColorfulCustom))
                {
                    AddEnumItem(menu, "(&B) 亮度", targets, p => p.ColorfulBrightness, (p, v) => p.ColorfulBrightness = v,
                        Enumerable.Range(OngekiColors.MinBrightness, OngekiColors.MaxBrightness - OngekiColors.MinBrightness + 1),
                        v => v.ToString(CultureInfo.InvariantCulture), "修改彩色线亮度");
                }
            }
            AddMirrorItem(menu, targets, (n, t) => n.Slides.AddRange(t));
            AddCopyItem(menu, targets, (n, t) => n.Slides.AddRange(t), p => p.StartTick);
            if (variant == SlideVariant.Normal || variant == SlideVariant.Field)
            {
                AddPluginItem(menu, SlideProcessingTarget.Slide, note, targets, GetSelectedNotes().Slides,
                    q => new Slide.TapBase[] { q.StartNote }.Concat(q.StepNotes).Select(r => (r.Tick, r.LaneIndex, r.Width)),
                    GetTickFromYPosition(scorePos.Y));
            }
            return true;
        }

        /// <summary>彩色线的「颜色」：彩色（预设 20 色）/ 自定义颜色（任意颜色，导出时用 R/G/B 三条线混合）。</summary>
        private void AddColorfulColorItem(ContextMenuStrip menu, IList<Slide> targets)
        {
            var parent = new ToolStripMenuItem("(&C) 颜色", CreatePropertyMenuSwatch(targets[0].ColorfulDisplayColor));

            var presets = new ToolStripMenuItem("(&0) 彩色 (Colorful)");
            presets.Checked = targets.All(p => !p.IsColorfulCustom);
            for (int id = 0; id < OngekiColors.Count; id++)
            {
                int colorId = id;
                var item = new ToolStripMenuItem(string.Format("{0}. {1}", id, OngekiColors.GetName(id)),
                    CreatePropertyMenuSwatch(OngekiColors.GetColor(id)), (s, e) => OnColorfulColorSelected(targets, colorId, null));
                item.Checked = targets.All(p => !p.IsColorfulCustom && p.ColorfulColorId == colorId);
                presets.DropDownItems.Add(item);
            }
            parent.DropDownItems.Add(presets);

            var custom = new ToolStripMenuItem("(&1) 自定义颜色 (Custom)...",
                targets[0].IsColorfulCustom ? CreatePropertyMenuSwatch(targets[0].ColorfulCustomColor) : null, (s, e) =>
                {
                    using (var dialog = new ColorDialog { Color = targets[0].IsColorfulCustom ? targets[0].ColorfulCustomColor : targets[0].ColorfulDisplayColor, FullOpen = true })
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        OnColorfulColorSelected(targets, OngekiColors.CustomColorId, dialog.Color);
                    }
                });
            custom.Checked = targets.All(p => p.IsColorfulCustom);
            parent.DropDownItems.Add(custom);

            menu.Items.Add(parent);
        }

        private void OnColorfulColorSelected(IList<Slide> targets, int colorId, Color? customColor)
        {
            const string description = "修改彩色线颜色";
            var ops = new List<IOperation>();
            foreach (var slide in targets)
            {
                var target = slide;
                if (customColor.HasValue && target.ColorfulCustomColor.ToArgb() != Color.FromArgb(255, customColor.Value).ToArgb())
                    ops.Add(new ChangeNotePropertyOperation<Color>(description, target.ColorfulCustomColor, customColor.Value, v => target.ColorfulCustomColor = v));
                if (target.ColorfulColorId != colorId)
                    ops.Add(new ChangeNotePropertyOperation<int>(description, target.ColorfulColorId, colorId, v => target.ColorfulColorId = v));
            }
            CommitPropertyOperations(description, ops);
        }

        /// <summary>起点、可见节点矩形，再测本体（同加中继点的判定：有曲线时按画面上的曲线，不必点到曲线手柄）。</summary>
        private bool HitTestSlide(Slide slide, PointF scorePos)
        {
            if (GetClickableRectFromNotePosition(slide.StartTick, slide.StartLaneIndex, slide.StartWidth).Contains(scorePos)) return true;
            foreach (var step in slide.StepNotes.Where(q => !IsHiddenJoint(q)))
            {
                if (GetClickableRectFromNotePosition(step.Tick, step.LaneIndex, step.Width).Contains(scorePos)) return true;
            }

            return SlideBodyContains(slide, scorePos);
        }

        #endregion

        #region 菜单构建与提交

        /// <summary>
        /// 被右键的 note 在当前选区内时返回选区内所有满足 match 的同类 note，否则只返回这一个。
        /// </summary>
        private List<T> ResolveTargets<T>(T note, IEnumerable<T> selectedNotes, Func<T, bool> match) where T : class
        {
            if (SelectedRange.SelectedLanesCount <= 0) return new List<T> { note };
            var items = selectedNotes.Where(p => match == null || match(p)).ToList();
            return items.Contains(note) ? items : new List<T> { note };
        }

        private static string GetMnemonic(int index)
        {
            return index < 10 ? index.ToString() : ((char)('A' + index - 10)).ToString();
        }

        private static string GetSlaChannelName(int channel)
        {
            return channel >= 0 && channel <= 9 ? "Ch" + channel
                : channel >= 10 && channel <= 14 ? "Ch" + (char)('A' + channel - 10)
                : "Unknown";
        }

        /// <summary>
        /// 一级菜单项（属性），二级菜单列出全部候选值。所有目标的值相同时勾选该值。
        /// apply 为 null 时用 get / set 直接修改并记录撤销。
        /// </summary>
        private void AddEnumItem<TNote, TValue>(ContextMenuStrip menu, string text, IList<TNote> targets,
            Func<TNote, TValue> get, Action<TNote, TValue> set,
            IEnumerable<TValue> values, Func<TValue, string> name, string description,
            Func<TValue, bool> isEnabled = null, Func<TValue, Image> icon = null, Action<TValue> apply = null)
        {
            var parent = new ToolStripMenuItem(text);
            int index = 0;
            foreach (var value in values)
            {
                var v = value;
                var item = new ToolStripMenuItem("(&" + GetMnemonic(index++) + ") " + name(v).Replace("&", "&&"), icon == null ? null : icon(v),
                    (s, e) =>
                    {
                        if (apply != null) apply(v);
                        else ApplyProperty(description, targets, get, set, v);
                    });
                item.Checked = targets.All(p => EqualityComparer<TValue>.Default.Equals(get(p), v));
                item.Enabled = isEnabled == null || isEnabled(v);
                parent.DropDownItems.Add(item);
            }
            menu.Items.Add(parent);
        }

        /// <summary>
        /// 一级菜单项（数值属性），二级菜单第一项是只用于显示的当前值（目标值不同时为“(混合)”），第二项弹框输入。
        /// </summary>
        private void AddNumberItem<TNote>(ContextMenuStrip menu, string text, IList<TNote> targets, Func<TNote, decimal> get, Action<decimal> apply)
        {
            var parent = new ToolStripMenuItem(text);
            decimal first = get(targets[0]);
            bool same = targets.All(p => get(p) == first);
            parent.DropDownItems.Add(new ToolStripMenuItem(same ? FormatNumber(first) : "(混合)") { Checked = same });
            parent.DropDownItems.Add(new ToolStripMenuItem("(&I) 输入…", null, (s, e) =>
            {
                string input;
                if (!EditorDialogUi.TryPromptText(this, "修改属性", "设置 " + text.Substring(text.IndexOf(')') + 1).Trim() + "（" + targets.Count + " 个音符）：", FormatNumber(first), out input)) return;
                decimal value;
                if (!TryParseNumber(input, out value))
                {
                    MessageBox.Show(this, "请输入数字。", Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                apply(value);
            }));
            menu.Items.Add(parent);
        }

        /// <summary>
        /// 一级菜单项「插件」，二级菜单列出 target 类的处理插件。没有可用插件时不添加。
        /// 被右键的 note 在选区内时用选区运行（同主菜单）；否则用包住 targets 全部节点的范围。
        /// 切点类插件（分割）切在被右键的 note 上离点击位置最近的节点。
        /// </summary>
        private void AddPluginItem<TNote>(ContextMenuStrip menu, SlideProcessingTarget target, TNote note, IList<TNote> targets,
            IEnumerable<TNote> selectedNotes, Func<TNote, IEnumerable<(int Tick, int LaneIndex, int Width)>> nodes, int clickTick,
            Func<IList<TNote>, IList<Slide>> contextSlides = null, string text = "(&P) 插件")
        {
            if (RunContextPlugin == null) return;
            var plugins = ContextPlugins.Where(p => ScorePluginCategories.GetContextTarget(p) == target).ToList();
            if (plugins.Count == 0) return;

            bool inSelection = SelectedRange.SelectedLanesCount > 0 && selectedNotes.Contains(note);
            var all = targets.SelectMany(nodes).ToList();
            int minTick = Math.Max(all.Min(p => p.Tick), 0);
            int maxTick = Math.Max(all.Max(p => p.Tick), minTick);
            int minLane = Math.Min(Math.Max(all.Min(p => p.LaneIndex), Constants.LaneMin), Constants.LaneMaxExclusive - 1);
            int maxLane = Math.Max(Math.Min(all.Max(p => p.LaneIndex + p.Width), Constants.LaneMaxExclusive), minLane);
            int cutTick = Math.Max(nodes(note).OrderBy(p => Math.Abs(p.Tick - clickTick)).First().Tick, 0);

            var parent = new ToolStripMenuItem(text);
            int index = 0;
            foreach (var plugin in plugins)
            {
                var p = plugin;
                parent.DropDownItems.Add(new ToolStripMenuItem("(&" + GetMnemonic(index++) + ") " + p.DisplayName.Replace("&", "&&"), null, (s, e) =>
                {
                    SelectionRange range;
                    if (ScorePluginCategories.RunsAtCursor(p))
                        range = new SelectionRange { StartTick = cutTick, Duration = 0, StartLaneIndex = minLane, SelectedLanesCount = maxLane - minLane };
                    else if (inSelection)
                        range = SelectedRange;
                    else
                        range = new SelectionRange { StartTick = minTick, Duration = maxTick - minTick, StartLaneIndex = minLane, SelectedLanesCount = maxLane - minLane };
                    var damages = targets.OfType<Damage>().ToList();
                    RunContextPlugin(p, range, contextSlides != null ? contextSlides(targets) : targets.OfType<Slide>().ToList(),
                        damages.Count > 0 ? damages : null);
                }));
            }
            menu.Items.Add(parent);
        }

        /// <summary>
        /// 一级菜单项「镜像」：与 Ctrl+M（<see cref="FlipSelectedNotes"/>）相同，按手上的种类执行。
        /// 物件（CHIP / LONG / BULLET）只做配置镜像、宿主不动；轨道则完整镜像，宿主上的 CHIP / LONG、子弹一起镜像。
        /// fill 把 targets 放进 NoteCollection 里对应的集合。
        /// </summary>
        private void AddMirrorItem<TNote>(ContextMenuStrip menu, IList<TNote> targets, Action<Core.NoteCollection, IList<TNote>> fill)
        {
            menu.Items.Add(new ToolStripMenuItem("(&F) 镜像", null, (s, e) =>
            {
                var notes = new Core.NoteCollection();
                fill(notes, targets);
                bool isObject = CurrentHand == HandKind.Object;
                if (!isObject) AddRiders(notes);
                // FlipNotes / MirrorObjects 会立即修改音符，返回的操作只入栈、不再执行一次
                var op = isObject ? MirrorObjects(notes) : FlipNotes(notes);
                if (op == null) return;
                OperationManager.Push(op);
                Invalidate();
            }));
        }

        /// <summary>
        /// 一级菜单项「复制」：把 targets 复制到剪贴板（与 Ctrl+C 相同的格式，轨道上的 CHIP / LONG、Damage 上的子弹一并复制）。
        /// 粘贴时以 targets 中最早的 tick 对齐光标。fill 把 targets 放进 NoteCollection 里对应的集合。
        /// </summary>
        private void AddCopyItem<TNote>(ContextMenuStrip menu, IList<TNote> targets, Action<Core.NoteCollection, IList<TNote>> fill, Func<TNote, int> tickOf)
        {
            // &C 已被 SLA Channel / 彩色线颜色占用
            menu.Items.Add(new ToolStripMenuItem("(&Y) 复制", null, (s, e) =>
            {
                if (targets.Count == 0) return;
                var notes = new Core.NoteCollection();
                fill(notes, targets);
                CopyNotesToClipboard(notes, targets.Min(tickOf));
            }));
        }

        private static bool TryParseNumber(string text, out decimal value)
        {
            return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
                || decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value);
        }

        private static string FormatNumber(decimal value)
        {
            return value.ToString(value == decimal.Truncate(value) ? "0" : "0.######", CultureInfo.InvariantCulture);
        }

        /// <summary>把 targets 的属性改成 value。只收录值实际变化的目标，没有变化就不入栈。</summary>
        private void ApplyProperty<TNote, TValue>(string description, IEnumerable<TNote> targets,
            Func<TNote, TValue> get, Action<TNote, TValue> set, TValue value)
        {
            var ops = new List<IOperation>();
            foreach (var t in targets)
            {
                var target = t;
                var before = get(target);
                if (EqualityComparer<TValue>.Default.Equals(before, value)) continue;
                ops.Add(new ChangeNotePropertyOperation<TValue>(description, before, value, v => set(target, v)));
            }
            CommitPropertyOperations(description, ops);
        }

        /// <summary>
        /// 子弹的属性修改：用状态快照记录（Speed / Offset 的 clamp 在 setter 里，快照里是 clamp 后的值）。
        /// </summary>
        private void ApplyBulletChange(string description, IEnumerable<Bullet> targets, Action<Bullet> mutate)
        {
            var ops = new List<IOperation>();
            foreach (var bullet in targets)
            {
                var before = bullet.CaptureState();
                mutate(bullet);
                var after = bullet.CaptureState();
                bullet.RestoreState(before);
                if (before.SameAs(after)) continue;
                ops.Add(new ChangeBulletOperation(bullet, before, after, description));
            }
            CommitPropertyOperations(description, ops);
        }

        private void CommitPropertyOperations(string description, List<IOperation> ops)
        {
            if (ops.Count == 0) return;
            OperationManager.InvokeAndPush(new CompositeOperation(description, ops));
            Invalidate();
        }

        #endregion

        #region 菜单图标

        private Image CreatePropertyMenuSwatch(Color color)
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            using (var brush = new SolidBrush(color))
            using (var pen = new Pen(Color.FromArgb(120, 120, 120)))
            {
                g.FillRectangle(brush, 2, 2, 12, 12);
                g.DrawRectangle(pen, 2, 2, 12, 12);
            }
            propertyMenuImages.Add(bmp);
            return bmp;
        }

        /// <summary>缺少颜色的图标：红绿蓝三条线，缺少的画成灰色。</summary>
        private Image CreatePropertyMenuMissingColorIcon(SlideMissingColor missing)
        {
            var bmp = new Bitmap(16, 16);
            var kinds = new[] { LineKind.Red, LineKind.Green, LineKind.Blue };
            var colors = new[] { ColorProfile.SlideLeftEdgeColor, ColorProfile.SlideLineColor, ColorProfile.SlideRightEdgeColor };
            using (var g = Graphics.FromImage(bmp))
            {
                for (int i = 0; i < kinds.Length; i++)
                {
                    var color = SlideMissingColors.Lacks(missing, kinds[i]) ? Color.FromArgb(150, 150, 150) : colors[i];
                    using (var brush = new SolidBrush(color))
                        g.FillRectangle(brush, 2 + i * 4, 2, 3, 12);
                }
            }
            propertyMenuImages.Add(bmp);
            return bmp;
        }

        /// <summary>BULLET 样式的图标（谱面上同样的形状与颜色）。</summary>
        private Image CreatePropertyMenuBulletIcon(BulletVariant variant)
        {
            var bmp = new Bitmap(16, 16);
            var size = NoteGraphics.GetBulletSize(variant, 1);
            float width = Math.Min(13 / size.Width, 13 / size.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.DrawBullet(new PointF(8, 8), width, variant, false);
            }
            propertyMenuImages.Add(bmp);
            return bmp;
        }

        #endregion
    }
}
