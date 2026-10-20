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
            commandSource.RegisterCommand(Commands.ExportChartImage, "纵条图导出(&I)", ExportChartImage);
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
                var form = new TimeSignatureSelectionForm();
                if (form.ShowDialog(this) != DialogResult.OK) return;

                var item = new TimeSignatureChangeEvent()
                {
                    Tick = NoteView.CurrentTick,
                    Numerator = form.Numerator,
                    DenominatorExponent = form.DenominatorExponent
                };
                UpdateEvent(NoteView.ScoreEvents.TimeSignatureChangeEvents, item);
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
            commandSource.RegisterCommand(Commands.SelectExTap, "ExTAP", () => NoteView.NewNoteType = NoteType.ExTap);
            commandSource.RegisterCommand(Commands.SelectHold, "HOLD", () => NoteView.NewNoteType = NoteType.Hold);
            commandSource.RegisterCommand(Commands.SelectSlide, "SLIDE", () =>
            {
                NoteView.NewNoteType = NoteType.Slide;
                NoteView.IsNewSlideStepVisible = false;
                NoteView.IsNewSlideStepCurve = false;
                NoteView.IsNewSlideStepFit = false;
            });
            commandSource.RegisterCommand(Commands.SelectSlideStep, MainFormStrings.SlideStep, () =>
            {
                NoteView.NewNoteType = NoteType.Slide;
                NoteView.IsNewSlideStepVisible = true;
                NoteView.IsNewSlideStepCurve = false;
                NoteView.IsNewSlideStepFit = false;
            });
            commandSource.RegisterCommand(Commands.SelectSlideCurve, "SLIDE-Curve", () =>
            {
                NoteView.NewNoteType = NoteType.Slide;
                NoteView.IsNewSlideStepVisible = true;
                NoteView.IsNewSlideStepCurve = true;
            });
            commandSource.RegisterCommand(Commands.SelectSlideFitCurve, "SLIDE-FitCurve", () =>
            {
                NoteView.NewNoteType = NoteType.SlideCurve;
                NoteView.IsNewSlideStepVisible = true;
                NoteView.IsNewSlideStepFit = true;
            });
            commandSource.RegisterCommand(Commands.SelectAir, "AIR", () =>
            {
                if (NoteView.NewNoteType != NoteType.Air)
                {
                    NoteView.NewNoteType = NoteType.Air;
                    return;
                }
                if (NoteView.AirDirection.HorizontalDirection == HorizontalAirDirection.Left)
                {
                    NoteView.AirDirection = new AirDirection(
                        NoteView.AirDirection.VerticalDirection == VerticalAirDirection.Up ? VerticalAirDirection.Down : VerticalAirDirection.Up,
                        GetNextHorizontalDirection(NoteView.AirDirection.HorizontalDirection));
                    return;
                }
                HandleHorizontalAirDirection(NoteView.AirDirection.VerticalDirection);
            });
            commandSource.RegisterCommand(Commands.SelectSmartAir, MainFormStrings.SmartAir, () => NoteView.NewNoteType = NoteType.SmartAir);
            commandSource.RegisterCommand(Commands.SelectAirUp, MainFormStrings.AirUp, () => HandleHorizontalAirDirection(VerticalAirDirection.Up));
            commandSource.RegisterCommand(Commands.SelectAirDown, MainFormStrings.AirDown, () => HandleHorizontalAirDirection(VerticalAirDirection.Down));
            commandSource.RegisterCommand(Commands.SelectAirAction, "AIR-ACTION", () => NoteView.NewNoteType = NoteType.AirAction);
            commandSource.RegisterCommand(Commands.SelectFlick, "FLICK", () => NoteView.NewNoteType = NoteType.Flick);
            commandSource.RegisterCommand(Commands.SelectDamage, "DAMAGE", () => NoteView.NewNoteType = NoteType.Damage);
            // CRUSH 的添加功能已停用（工具栏位置由 LINE 取代）
            commandSource.RegisterCommand(Commands.SelectCrush, "CRUSH", () => { });
            commandSource.RegisterCommand(Commands.SelectAirSlide, "AIR-SLIDE", () => NoteView.NewNoteType = NoteType.AirSlide);
            commandSource.RegisterCommand(Commands.SelectSla, "SLA", () => NoteView.NewNoteType = NoteType.SlaNote);
            commandSource.RegisterCommand(Commands.C2SCheck, "Ongeki Check", () => C2SCheckSilent());

            void HandleHorizontalAirDirection(VerticalAirDirection verticalDirection)
            {
                if (NoteView.NewNoteType != NoteType.Air)
                {
                    NoteView.NewNoteType = NoteType.Air;
                    NoteView.AirDirection = new AirDirection(verticalDirection, NoteView.AirDirection.HorizontalDirection);
                    return;
                }
                var horizontalDirection = NoteView.AirDirection.HorizontalDirection;
                if (verticalDirection == NoteView.AirDirection.VerticalDirection)
                    horizontalDirection = GetNextHorizontalDirection(horizontalDirection);
                NoteView.AirDirection = new AirDirection(verticalDirection, horizontalDirection);
            }

            HorizontalAirDirection GetNextHorizontalDirection(HorizontalAirDirection direction)
            {
                switch (direction)
                {
                    case HorizontalAirDirection.Center:
                        return HorizontalAirDirection.Right;

                    case HorizontalAirDirection.Right:
                        return HorizontalAirDirection.Left;

                    case HorizontalAirDirection.Left:
                        return HorizontalAirDirection.Center;
                }
                throw new ArgumentException();
            }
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
