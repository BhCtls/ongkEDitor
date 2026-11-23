using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

using Ched.Core.Events;
using Ched.Core.Notes;
using Ched.Configuration;
using Ched.Localization;
using Ched.UI.Operations;
using Ched.UI.Shortcuts;
using Ched.UI.Windows;

namespace Ched.UI
{
    /// <summary>
    /// 快捷键命令的注册与设置。
    /// </summary>
    public partial class MainForm : Form
    {
        private void SetupCommands(ShortcutCommandSource commandSource)
        {
            commandSource.RegisterCommand(Commands.NewFile, MainFormStrings.NewFile, ClearFile);
            commandSource.RegisterCommand(Commands.OpenFile, MainFormStrings.OpenFile, OpenFile);
            commandSource.RegisterCommand(Commands.Save, MainFormStrings.SaveFile, SaveFile);
            commandSource.RegisterCommand(Commands.SaveAs, MainFormStrings.SaveAs, SaveAs);
            commandSource.RegisterCommand(Commands.ReExport, MainFormStrings.Export, () =>
            {
                if (!ExportManager.CanReExport)
                {
                    if (PluginManager.ScoreBookExportPlugins.Count() == 1)
                    {
                        ExportAs(PluginManager.ScoreBookExportPlugins.Single());
                        return;
                    }
                    MessageBox.Show(this, ErrorStrings.NotExported, Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                HandleExport(ScoreBook, ExportManager.PrepareReExport());
            });
            commandSource.RegisterCommand(Commands.ExportChartImage, MainFormStrings.ExportChartImage, ExportChartImage);
            commandSource.RegisterCommand(Commands.ShowScoreBookProperties, MainFormStrings.BookProperty, () =>
            {
                var vm = new BookPropertiesWindowViewModel(ScoreBook, CurrentMusicSource);
                var window = new BookPropertiesWindow() { DataContext = vm };
                window.ShowDialog(this);
            });
            commandSource.RegisterCommand(Commands.ShowShortcutSettings, MainFormStrings.KeyboardShortcuts, () => ConfigureKeyboardShortcut());

            commandSource.RegisterCommand(Commands.Undo, MainFormStrings.Undo, () => { if (OperationManager.CanUndo) OperationManager.Undo(); });
            commandSource.RegisterCommand(Commands.Redo, MainFormStrings.Redo, () => { if (OperationManager.CanRedo) OperationManager.Redo(); });

            commandSource.RegisterCommand(Commands.Cut, MainFormStrings.Cut, () => NoteView.CutSelectedNotes());
            commandSource.RegisterCommand(Commands.Copy, MainFormStrings.Copy, () => NoteView.CopySelectedNotes());
            commandSource.RegisterCommand(Commands.Paste, MainFormStrings.Paste, () => NoteView.PasteNotes());
            commandSource.RegisterCommand(Commands.PasteFlip, MainFormStrings.PasteFlipped, () => NoteView.PasteFlippedNotes());

            commandSource.RegisterCommand(Commands.SelectAll, MainFormStrings.SelectAll, () => NoteView.SelectAll());
            commandSource.RegisterCommand(Commands.SelectToBegin, MainFormStrings.SelectToBeginning, () => NoteView.SelectToBeginning());
            commandSource.RegisterCommand(Commands.SelectToEnd, MainFormStrings.SelectToEnd, () => NoteView.SelectToEnd());

            commandSource.RegisterCommand(Commands.FlipSelectedNotes, MainFormStrings.FlipSelectedNotes, () => NoteView.FlipSelectedNotes());
            commandSource.RegisterCommand(Commands.RemoveSelectedNotes, MainFormStrings.RemoveSelectedNotes, () => NoteView.RemoveSelectedNotes());
            commandSource.RegisterCommand(Commands.RemoveSelectedEvents, MainFormStrings.RemoveEvents, () => NoteView.RemoveSelectedEvents());

            commandSource.RegisterCommand(Commands.WidenLaneWidth, MainFormStrings.WidenLaneWidth, () =>
            {
                if (!CanWidenLaneWidth) return;
                NoteView.UnitLaneWidth += 4;
                ApplicationSettings.Default.UnitLaneWidth = NoteView.UnitLaneWidth;
            });
            commandSource.RegisterCommand(Commands.NarrowLaneWidth, MainFormStrings.NarrowLaneWidth, () =>
            {
                if (!CanNarrowLaneWidth) return;
                NoteView.UnitLaneWidth -= 4;
                ApplicationSettings.Default.UnitLaneWidth = NoteView.UnitLaneWidth;
            });

            commandSource.RegisterCommand(Commands.InsertBpmChange, "BPM", () =>
            {
                var form = new BpmSelectionForm()
                {
                    Bpm = NoteView.ScoreEvents.BpmChangeEvents.OrderBy(p => p.Tick).LastOrDefault(p => p.Tick <= NoteView.CurrentTick)?.Bpm ?? 120
                };
                if (form.ShowDialog(this) != DialogResult.OK) return;

                var item = new BpmChangeEvent()
                {
                    Tick = NoteView.CurrentTick,
                    Bpm = form.Bpm
                };
                UpdateEvent(NoteView.ScoreEvents.BpmChangeEvents, item);
            });
            commandSource.RegisterCommand(Commands.InsertHighSpeedChange, MainFormStrings.HighSpeed, () =>
            {
                var form = new HighSpeedSelectionForm()
                {
                    SpeedRatio = NoteView.ScoreEvents.HighSpeedChangeEvents.OrderBy(p => p.Tick).LastOrDefault(p => p.Tick <= NoteView.CurrentTick)?.SpeedRatio ?? 1.0m
                };
                if (form.ShowDialog(this) != DialogResult.OK) return;

                var item = new HighSpeedChangeEvent()
                {
                    Tick = NoteView.CurrentTick,
                    SpeedRatio = form.SpeedRatio,
                    Group = form.Group
                };
                UpdateEvent(NoteView.ScoreEvents.HighSpeedChangeEvents, item);
            });
            commandSource.RegisterCommand(Commands.InsertTimeSignatureChange, MainFormStrings.TimeSignature, () =>
            {
                var current = NoteView.ScoreEvents.TimeSignatureChangeEvents.OrderBy(p => p.Tick).LastOrDefault(p => p.Tick <= NoteView.CurrentTick);
                var form = new TimeSignatureSelectionForm()
                {
                    Numerator = current?.Numerator ?? 4,
                    DenominatorExponent = current?.DenominatorExponent ?? 2
                };
                if (form.ShowDialog(this) != DialogResult.OK) return;

                var item = new TimeSignatureChangeEvent()
                {
                    Tick = NoteView.CurrentTick,
                    Numerator = form.Numerator,
                    DenominatorExponent = form.DenominatorExponent
                };
                UpdateEvent(NoteView.ScoreEvents.TimeSignatureChangeEvents, item);
            });
            commandSource.RegisterCommand(Commands.InsertBossWave, "BOSS WAVE", () =>
            {
                // 0 时刻导出时固定写 WAVE1，不能放置
                if (NoteView.CurrentTick == 0)
                {
                    MessageBox.Show(this, "0 时刻固定为 WAVE1，不能放置 BOSS WAVE。", Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                UpdateEvent(NoteView.ScoreEvents.BossWaveEvents, new BossWaveEvent() { Tick = NoteView.CurrentTick });
            });

            void UpdateEvent<T>(List<T> list, T item) where T : EventBase
            {
                var prev = list.SingleOrDefault(p => p.Tick == item.Tick);

                var insertOp = new InsertEventOperation<T>(list, item);
                if (prev == null)
                {
                    OperationManager.InvokeAndPush(insertOp);
                }
                else
                {
                    var removeOp = new RemoveEventOperation<T>(list, prev);
                    OperationManager.InvokeAndPush(new CompositeOperation(insertOp.Description, new IOperation[] { removeOp, insertOp }));
                }
                NoteView.Invalidate();
            }

            commandSource.RegisterCommand(Commands.PlayPreview, MainFormStrings.Play, () => PlayPreview(true));
            commandSource.RegisterCommand(Commands.PlayPreviewKeepPosition, MainFormStrings.PlayKeepPosition, () => PlayPreview(false));

            commandSource.RegisterCommand(Commands.ShowHelp, MainFormStrings.Help, () => System.Diagnostics.Process.Start("https://github.com/paralleltree/Ched/wiki"));

            commandSource.RegisterCommand(Commands.SelectPen, MainFormStrings.Pen, () => NoteView.EditMode = EditMode.Edit);
            commandSource.RegisterCommand(Commands.SelectSelection, MainFormStrings.Selection, () => NoteView.EditMode = EditMode.Select);
            commandSource.RegisterCommand(Commands.SelectEraser, MainFormStrings.Eraser, () => NoteView.EditMode = EditMode.Erase);

            commandSource.RegisterCommand(Commands.ZoomIn, MainFormStrings.ZoomIn, () =>
            {
                if (!CanZoomIn) return;
                NoteView.UnitBeatHeight *= 2;
                ApplicationSettings.Default.UnitBeatHeight = (int)NoteView.UnitBeatHeight;
                UpdateThumbHeight();
            });
            commandSource.RegisterCommand(Commands.ZoomOut, MainFormStrings.ZoomOut, () =>
            {
                if (!CanZoomOut) return;
                NoteView.UnitBeatHeight /= 2;
                ApplicationSettings.Default.UnitBeatHeight = (int)NoteView.UnitBeatHeight;
                UpdateThumbHeight();
            });

            commandSource.RegisterCommand(Commands.SelectTap, "TAP", () => NoteView.NewNoteType = NoteType.Tap);
            commandSource.RegisterCommand(Commands.SelectExTap, "BELL", () => NoteView.NewNoteType = NoteType.ExTap);
            commandSource.RegisterCommand(Commands.SelectHold, "HOLD", () => NoteView.NewNoteType = NoteType.Hold);
            commandSource.RegisterCommand(Commands.SelectSlide, "SLIDE", () => NoteView.SelectSlideTool(SlideStepMode.Hidden));
            commandSource.RegisterCommand(Commands.SelectSlideStep, MainFormStrings.SlideStep, () => NoteView.SelectSlideTool(SlideStepMode.Visible));
            // 曲线制御点は Ongeki Check で烘焙されて初めて曲線になる。選択中の変体（場地 / 激光）は保持する
            commandSource.RegisterCommand(Commands.SelectSlideCurve, "SLIDE-Curve", () => NoteView.SelectSlideTool(SlideStepMode.Curve, NoteView.NewSlideVariant));
            // RGB 手柄：单击切换弯曲的颜色（普通 Slide 红绿蓝各自弯曲，场地 Slide 只弯曲一侧墙）
            commandSource.RegisterCommand(Commands.SelectSlideRgb, "SLIDE-RGB", () => NoteView.SelectSlideTool(SlideStepMode.Rgb, NoteView.NewSlideVariant));
            commandSource.RegisterCommand(Commands.SelectFlick, "FLICK", () => NoteView.NewNoteType = NoteType.Flick);
            commandSource.RegisterCommand(Commands.SelectDamage, "DAMAGE", () => NoteView.NewNoteType = NoteType.Damage);
            commandSource.RegisterCommand(Commands.SelectBullet, "BULLET", () => NoteView.NewNoteType = NoteType.Bullet);
            commandSource.RegisterCommand(Commands.SelectExTool, "EX", () => NoteView.NewNoteType = NoteType.ExTool);
            commandSource.RegisterCommand(Commands.ToggleExSelection, "EX化选区", () => NoteView.ToggleExForSelection());
            // CRUSH 的添加功能已停用（工具栏位置由 LINE 取代）
            commandSource.RegisterCommand(Commands.SelectCrush, "CRUSH", () => { });
            commandSource.RegisterCommand(Commands.SelectSla, "SLA", () => NoteView.NewNoteType = NoteType.SlaNote);
            commandSource.RegisterCommand(Commands.SelectLineChip, "CHIP", () => NoteView.NewNoteType = NoteType.LineChip);
            commandSource.RegisterCommand(Commands.SelectLineLong, "LONG", () => NoteView.NewNoteType = NoteType.LineLong);
            // ColorfulLine：沿用上次选择的颜色（NewColorfulColorId 不随 NewNoteType 重置）
            commandSource.RegisterCommand(Commands.SelectLine, "ColorfulLine", () => SelectColorfulLineTool());
            commandSource.RegisterCommand(Commands.SelectHoldKey3, "3key", () => SelectHoldVariant(HoldVariant.Key3));
            commandSource.RegisterCommand(Commands.SelectHoldKey4, "4key", () => SelectHoldVariant(HoldVariant.Key4));
            commandSource.RegisterCommand(Commands.SelectHoldKey5, "5key", () => SelectHoldVariant(HoldVariant.Key5));
            commandSource.RegisterCommand(Commands.SelectHoldKey6, "6key", () => SelectHoldVariant(HoldVariant.Key6));
            commandSource.RegisterCommand(Commands.SelectSlideField, "SLIDE-Field", () => SelectSlideVariant(SlideVariant.Field));
            commandSource.RegisterCommand(Commands.SelectBeam, "BEAM", () => SelectSlideVariant(SlideVariant.Beam));
            commandSource.RegisterCommand(Commands.C2SCheck, "Ongeki Check", () => C2SCheckSilent());

        }

        /// <summary>HOLD 变体（N-key 段落）。工具栏与快捷键共用。</summary>
        private void SelectHoldVariant(HoldVariant variant)
        {
            if (!HoldVariants.IsAvailable(variant))
            {
                MessageBox.Show(this, HoldVariants.DisplayName(variant) + " 段落目前不可用。", "Ongeki", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            NoteView.NewNoteType = NoteType.Hold;
            NoteView.NewHoldVariant = variant;
        }

        /// <summary>SLIDE 变体（场地 Slide / 激光）。工具栏与快捷键共用。</summary>
        private void SelectSlideVariant(SlideVariant variant)
        {
            // 曲線制御点 / RGB 手柄の追加状態は保持する
            var mode = NoteView.IsNewSlideStepCurve || NoteView.IsNewSlideStepRgb ? NoteView.NewSlideStepMode : SlideStepMode.Visible;
            NoteView.SelectSlideTool(mode, variant);
        }

        /// <summary>彩色线（Colorful 变体的 Slide），颜色沿用上次选择的。工具栏与快捷键共用。</summary>
        private void SelectColorfulLineTool()
        {
            SelectSlideVariant(SlideVariant.Colorful);
        }

        private UserShortcutKeySource LoadUserShortcutKeySource()
        {
            if (File.Exists(UserShortcutKeySourcePath))
            {
                return new UserShortcutKeySource(File.ReadAllText(UserShortcutKeySourcePath));
            }
            return new UserShortcutKeySource();
        }

        private void ConfigureKeyboardShortcut()
        {
            var vm = new ShortcutSettingsWindowViewModel(ShortcutManagerHost);
            var window = new ShortcutSettingsWindow() { DataContext = vm };
            window.ShowDialog(this);
            ShortcutManager.NotifyUpdateShortcut();
        }
    }
}
