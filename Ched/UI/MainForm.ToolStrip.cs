using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

using Ched.Core.Notes;
using Ched.Localization;
using Ched.Properties;
using Ched.UI.Shortcuts;

namespace Ched.UI
{
    /// <summary>
    /// 主工具栏与音符类型工具栏的构建。
    /// </summary>
    public partial class MainForm : Form
    {
        private ToolStrip CreateMainToolStrip(NoteView noteView)
        {
            var shortcutItemBuilder = new ToolStripButtonBuilder(ShortcutManager);

            var newFileButton = shortcutItemBuilder.BuildItem(Commands.NewFile, MainFormStrings.NewFile, Resources.NewFileIcon);
            var openFileButton = shortcutItemBuilder.BuildItem(Commands.OpenFile, MainFormStrings.OpenFile, Resources.OpenFileIcon);
            var saveFileButton = shortcutItemBuilder.BuildItem(Commands.Save, MainFormStrings.SaveFile, Resources.SaveFileIcon);
            var exportButton = shortcutItemBuilder.BuildItem(Commands.ReExport, MainFormStrings.Export, Resources.ExportIcon);

            var cutButton = shortcutItemBuilder.BuildItem(Commands.Cut, MainFormStrings.Cut, Resources.CutIcon);
            var copyButton = shortcutItemBuilder.BuildItem(Commands.Copy, MainFormStrings.Copy, Resources.CopyIcon);
            var pasteButton = shortcutItemBuilder.BuildItem(Commands.Paste, MainFormStrings.Paste, Resources.PasteIcon);

            var undoButton = shortcutItemBuilder.BuildItem(Commands.Undo, MainFormStrings.Undo, Resources.UndoIcon);
            undoButton.Enabled = false;
            var redoButton = shortcutItemBuilder.BuildItem(Commands.Redo, MainFormStrings.Redo, Resources.RedoIcon);
            redoButton.Enabled = false;

            var penButton = shortcutItemBuilder.BuildItem(Commands.SelectPen, MainFormStrings.Pen, Resources.EditIcon);
            var selectionButton = shortcutItemBuilder.BuildItem(Commands.SelectSelection, MainFormStrings.Selection, Resources.SelectionIcon);
            var eraserButton = shortcutItemBuilder.BuildItem(Commands.SelectEraser, MainFormStrings.Eraser, Resources.EraserIcon);

            var zoomInButton = shortcutItemBuilder.BuildItem(Commands.ZoomIn, MainFormStrings.ZoomIn, Resources.ZoomInIcon);
            zoomInButton.Enabled = CanZoomIn;

            var zoomOutButton = shortcutItemBuilder.BuildItem(Commands.ZoomOut, MainFormStrings.ZoomOut, Resources.ZoomOutIcon);
            var c2sCheckButton = shortcutItemBuilder.BuildItem(Commands.C2SCheck, "Ongeki Check", Resources.InformationIcon);
            zoomOutButton.Enabled = CanZoomOut;

            NoteView.UnitBeatHeightChanged += (s, e) =>
            {
                zoomOutButton.Enabled = CanZoomOut;
                zoomInButton.Enabled = CanZoomIn;
            };

            OperationManager.OperationHistoryChanged += (s, e) =>
            {
                undoButton.Enabled = OperationManager.CanUndo;
                redoButton.Enabled = OperationManager.CanRedo;
            };

            noteView.EditModeChanged += (s, e) =>
            {
                selectionButton.Checked = noteView.EditMode == EditMode.Select;
                penButton.Checked = noteView.EditMode == EditMode.Edit;
                eraserButton.Checked = noteView.EditMode == EditMode.Erase;
            };

            return new ToolStrip(new ToolStripItem[]
            {
                newFileButton, openFileButton, saveFileButton, exportButton, new ToolStripSeparator(),
                cutButton, copyButton, pasteButton, new ToolStripSeparator(),
                undoButton, redoButton, new ToolStripSeparator(),
                penButton, selectionButton, eraserButton, new ToolStripSeparator(),
                zoomInButton, zoomOutButton, new ToolStripSeparator(),
                c2sCheckButton
            });
        }

        private ToolStrip CreateNewNoteTypeToolStrip(NoteView noteView)
        {
            var shortcutItemBuilder = new ToolStripButtonBuilder(ShortcutManager);

            var tapButton = shortcutItemBuilder.BuildItem(Commands.SelectTap, "TAP", Resources.TapIcon);
            // ExTAP は BELL として扱う（幅 1 固定）
            var exTapButton = shortcutItemBuilder.BuildItem(Commands.SelectExTap, "BELL", CreateBellIcon());
            var holdButton = shortcutItemBuilder.BuildItem(Commands.SelectHold, "HOLD", Resources.HoldIcon);
            var slideButton = shortcutItemBuilder.BuildItem(Commands.SelectSlide, "SLIDE", Resources.SlideIcon);
            var slideStepButton = shortcutItemBuilder.BuildItem(Commands.SelectSlideStep, MainFormStrings.SlideStep, Resources.SlideStepIcon);
            var slideCurveKind = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            slideCurveKind.Text = "SLIDE-Curve";
            slideCurveKind.Click += (s, e) => noteView.SetSlideCurveMode(false);
            slideCurveKind.DropDown.Items.AddRange(new ToolStripItem[]
            {
                new ToolStripMenuItem("SLIDE-Curve", Resources.SlideCurveIcon, (s, e) => noteView.SetSlideCurveMode(false)),
                new ToolStripMenuItem("SLIDE-Fit", Resources.SlideFitIcon, (s, e) => noteView.SetSlideCurveMode(true))
            });
            slideCurveKind.Image = Resources.SlideCurveIcon;
            ShortcutManager.ShortcutUpdated += (s, e) =>
            {
                if (ShortcutManager.ResolveShortcutKey(Commands.SelectSlideCurve, out Keys key))
                {
                    slideCurveKind.Text = $"SLIDE-Curve ({key.ToShortcutChar()})";
                    return;
                }
                slideCurveKind.Text = "SLIDE-Curve";
            };
            // LINE(場地境界・赤/緑/青の線など)。CRUSHの位置に置く。ドロップダウンから種類を選んで作成する
            var lineButton = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            Action<LineKind, Color?> selectLine = (kind, color) =>
            {
                noteView.NewNoteType = NoteType.Line;
                noteView.NewLineKind = kind;
                if (color.HasValue) noteView.NewLineColor = color.Value;
                lineButton.Text = "LINE-" + kind;
            };
            var lastLineKind = LineKind.Red;
            lineButton.Text = "LINE-Red";
            lineButton.Image = Resources.SlideIcon;
            lineButton.Click += (s, e) => selectLine(lastLineKind, null);
            Action<string, LineKind> addLineItem = (title, kind) =>
                lineButton.DropDown.Items.Add(new ToolStripMenuItem(title, Resources.SlideIcon, (s, e) =>
                {
                    lastLineKind = kind;
                    selectLine(kind, null);
                }));
            addLineItem("LINE-Left side (左边界)", LineKind.LeftSide);
            addLineItem("LINE-Right side (右边界)", LineKind.RightSide);
            addLineItem("LINE-Red (红)", LineKind.Red);
            addLineItem("LINE-Green (绿)", LineKind.Green);
            addLineItem("LINE-Blue (蓝)", LineKind.Blue);
            lineButton.DropDown.Items.Add(new ToolStripMenuItem("LINE-Other (自定义颜色)...", Resources.SlideIcon, (s, e) =>
            {
                using (var dialog = new ColorDialog { Color = noteView.NewLineColor, FullOpen = true })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    lastLineKind = LineKind.Other;
                    selectLine(LineKind.Other, dialog.Color);
                }
            }));

            // CHIP / LONG（绑定在 Slide / PATTERN / LINE 的线上的音符）
            var lineChipButton = new ToolStripButton("CHIP", Resources.ChipIcon, (s, e) => noteView.NewNoteType = NoteType.LineChip)
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            var lineLongButton = new ToolStripButton("LONG", Resources.LongIcon, (s, e) => noteView.NewNoteType = NoteType.LineLong)
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };

            // HOLD変体(N-key段落)。ドロップダウンから 3/4/5/6key を選んで作成する
            var holdVariantKind = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            Action<HoldVariant> selectHoldVariant = variant =>
            {
                if (!HoldVariants.IsAvailable(variant))
                {
                    MessageBox.Show(this, HoldVariants.DisplayName(variant) + " 段落目前不可用。", "Ongeki", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                noteView.NewNoteType = NoteType.Hold;
                noteView.NewHoldVariant = variant;
                holdVariantKind.Text = HoldVariants.DisplayName(variant);
            };
            var lastHoldVariant = HoldVariant.Key3;
            holdVariantKind.Text = "3key";
            holdVariantKind.Image = Resources.HoldIcon;
            holdVariantKind.Click += (s, e) => selectHoldVariant(lastHoldVariant);
            foreach (var variant in new[] { HoldVariant.Key3, HoldVariant.Key4, HoldVariant.Key5, HoldVariant.Key6 })
            {
                var captured = variant;
                holdVariantKind.DropDown.Items.Add(new ToolStripMenuItem(
                    HoldVariants.DisplayName(captured) + (HoldVariants.IsAvailable(captured) ? "" : " (不可用)"),
                    Resources.HoldIcon,
                    (s, e) =>
                    {
                        if (HoldVariants.IsAvailable(captured)) lastHoldVariant = captured;
                        selectHoldVariant(captured);
                    }));
            }

            // SLIDE変体(場地Slide等)。ドロップダウンから変体を選んで作成する
            var slideVariantKind = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            Action<SlideVariant> selectSlideVariant = variant =>
            {
                bool isCurve = noteView.IsNewSlideStepCurve;
                bool isFit = noteView.IsNewSlideStepFit;
                noteView.NewNoteType = isFit ? NoteType.SlideCurve : NoteType.Slide;
                noteView.IsNewSlideStepVisible = true;
                // NewNoteType の変更で変体が Normal に戻るため、選択中の曲線モードと変体を復元する
                noteView.IsNewSlideStepCurve = isCurve;
                noteView.IsNewSlideStepFit = isFit;
                noteView.NewSlideVariant = variant;
                slideVariantKind.Text = "SLIDE-" + variant;
            };
            var lastSlideVariant = SlideVariant.PinkPurpleField;
            slideVariantKind.Text = "SLIDE-Field";
            slideVariantKind.Image = Resources.SlideIcon;
            slideVariantKind.Click += (s, e) => selectSlideVariant(lastSlideVariant);
            slideVariantKind.DropDown.Items.Add(new ToolStripMenuItem("SLIDE-Field (Pink/Purple)", Resources.SlideIcon, (s, e) =>
            {
                lastSlideVariant = SlideVariant.PinkPurpleField;
                selectSlideVariant(lastSlideVariant);
            }));
            var airActionButton = shortcutItemBuilder.BuildItem(Commands.SelectAirAction, "AIR-ACTION", Resources.AirActionIcon);
            // FLICK（幅固定、左右方向）。ドロップダウンで方向を選ぶ
            var flickLeftIcon = CreateFlickIcon(FlickDirection.Left);
            var flickRightIcon = CreateFlickIcon(FlickDirection.Right);
            var flickButton = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                Text = "FLICK",
                Image = flickLeftIcon
            };
            Action<FlickDirection> selectFlick = direction =>
            {
                noteView.NewNoteType = NoteType.Flick;
                noteView.NewFlickDirection = direction;
            };
            flickButton.Click += (s, e) => selectFlick(noteView.NewFlickDirection);
            flickButton.DropDown.Items.AddRange(new ToolStripItem[]
            {
                new ToolStripMenuItem("FLICK ← (左)", flickLeftIcon, (s, e) => selectFlick(FlickDirection.Left)),
                new ToolStripMenuItem("FLICK → (右)", flickRightIcon, (s, e) => selectFlick(FlickDirection.Right))
            });
            ShortcutManager.ShortcutUpdated += (s, e) =>
            {
                if (ShortcutManager.ResolveShortcutKey(Commands.SelectFlick, out Keys key))
                {
                    flickButton.Text = $"FLICK ({key.ToShortcutChar()})";
                    return;
                }
                flickButton.Text = "FLICK";
            };

            // 复制/粘贴/镜像必须经由手持过滤，只作用于手上的种类（物件 / 轨道）。默认关闭，关闭时这些操作不执行
            var handFilterButton = new ToolStripButton("按手上种类复制/粘贴/镜像")
            {
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                Text = "手持过滤",
                ToolTipText = "复制/剪切/粘贴/镜像必须经由手持过滤。\n开启：手上是物件(CHIP/LONG/BELL/FLICK)时只操作物件，手上是轨道(HOLD/SLIDE/LINE)时只操作轨道。\n关闭：这些操作不执行（意图不明确）。",
                CheckOnClick = true,
                Checked = noteView.FilterOperationsByHand
            };
            handFilterButton.CheckedChanged += (s, e) => noteView.FilterOperationsByHand = handFilterButton.Checked;
            var damageButton = shortcutItemBuilder.BuildItem(Commands.SelectDamage, "DAMAGE", Resources.DamgeIcon);
            var airSlideButton = shortcutItemBuilder.BuildItem(Commands.SelectAirSlide, "AIR-SLIDE", Resources.AirSlideIcon);
            var slaButton = shortcutItemBuilder.BuildItem(Commands.SelectSla, "SLA", Resources.SlaIcon);

            // CRUSH：下拉选择快速变体
            var crushButton = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            crushButton.Text = "CRUSH";
            crushButton.Click += (s, e) => ShortcutManager.CommandSource.ExecuteCommand(Commands.SelectCrush);
            var crushVariantUnchanged = new ToolStripMenuItem("Crush", Resources.CrushIcon, (s, e) => SetCrushVariant(noteView, CrushVariantKind.Unchanged));
            var crushVariantA = new ToolStripMenuItem("快捷Crush键", null, (s, e) => SetCrushVariant(noteView, CrushVariantKind.A));
            var crushVariantB = new ToolStripMenuItem("快捷Crush壁", null, (s, e) => SetCrushVariant(noteView, CrushVariantKind.B));
            var crushVariantC = new ToolStripMenuItem("快捷Crush线", null, (s, e) => SetCrushVariant(noteView, CrushVariantKind.C));
            crushButton.DropDown.Items.AddRange(new ToolStripItem[]
            {
                crushVariantUnchanged,
                crushVariantA,
                crushVariantB,
                crushVariantC
            });
            crushButton.Image = Resources.CrushIcon;
            void SetCrushVariant(NoteView view, CrushVariantKind kind)
            {
                view.NewNoteType = NoteType.Crush;
                view.CrushVariant = kind;
            }
            void UpdateCrushVariantMenu()
            {
                crushVariantUnchanged.Checked = noteView.CrushVariant == CrushVariantKind.Unchanged;
                crushVariantA.Checked = noteView.CrushVariant == CrushVariantKind.A;
                crushVariantB.Checked = noteView.CrushVariant == CrushVariantKind.B;
                crushVariantC.Checked = noteView.CrushVariant == CrushVariantKind.C;
            }
            ShortcutManager.ShortcutUpdated += (s, e) =>
            {
                if (ShortcutManager.ResolveShortcutKey(Commands.SelectCrush, out Keys key))
                {
                    crushButton.Text = $"CRUSH ({key.ToShortcutChar()})";
                    return;
                }
                crushButton.Text = "CRUSH";
            };

            var airKind = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            airKind.Text = "AIR";
            airKind.Click += (s, e) => noteView.NewNoteType = NoteType.Air;
            airKind.DropDown.Items.AddRange(new ToolStripItem[]
            {
                new ToolStripMenuItem(MainFormStrings.AirUp, Resources.AirUpIcon, (s, e) => noteView.AirDirection = new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Center)),
                new ToolStripMenuItem(MainFormStrings.AirLeftUp, Resources.AirLeftUpIcon, (s, e) => noteView.AirDirection = new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Left)),
                new ToolStripMenuItem(MainFormStrings.AirRightUp, Resources.AirRightUpIcon, (s, e) => noteView.AirDirection = new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Right)),
                new ToolStripMenuItem(MainFormStrings.AirDown, Resources.AirDownIcon, (s, e) => noteView.AirDirection = new AirDirection(VerticalAirDirection.Down, HorizontalAirDirection.Center)),
                new ToolStripMenuItem(MainFormStrings.AirLeftDown, Resources.AirLeftDownIcon, (s, e) => noteView.AirDirection = new AirDirection(VerticalAirDirection.Down, HorizontalAirDirection.Left)),
                new ToolStripMenuItem(MainFormStrings.AirRightDown, Resources.AirRightDownIcon, (s, e) => noteView.AirDirection = new AirDirection(VerticalAirDirection.Down, HorizontalAirDirection.Right)),
                new ToolStripSeparator(),
                new ToolStripMenuItem(MainFormStrings.SmartAir, Resources.AirUpIcon, (s, e) => ShortcutManager.CommandSource.ExecuteCommand(Commands.SelectSmartAir))
            });
            airKind.Image = Resources.AirUpIcon;
            ShortcutManager.ShortcutUpdated += (s, e) =>
            {
                UpdateAirKindText();
            };

            var quantizeTicks = new int[]
            {
                4, 8, 12, 16, 24, 32, 48, 64, 96, 128, 192
            };
            var quantizeComboBox = new ToolStripComboBox("量化")
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                AutoSize = false,
                Width = 80
            };
            quantizeComboBox.Items.AddRange(quantizeTicks.Select(p => p + MainFormStrings.Division).ToArray());
            quantizeComboBox.Items.Add(MainFormStrings.Custom);
            quantizeComboBox.SelectedIndexChanged += (s, e) =>
            {
                if (quantizeComboBox.SelectedIndex == quantizeComboBox.Items.Count - 1)
                {
                    // 用户自定义
                    var form = new CustomQuantizeSelectionForm(ScoreBook.Score.TicksPerBeat * 4);
                    if (form.ShowDialog(this) == DialogResult.OK)
                    {
                        noteView.QuantizeTick = form.QuantizeTick;
                    }
                }
                else
                {
                    noteView.QuantizeTick = noteView.UnitBeatTick * 4 / quantizeTicks[quantizeComboBox.SelectedIndex];
                }
                noteView.Focus();
            };
            quantizeComboBox.SelectedIndex = 1;

            noteView.NewNoteTypeChanged += (s, e) =>
            {
                tapButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Tap);
                exTapButton.Checked = noteView.NewNoteType.HasFlag(NoteType.ExTap);
                holdButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Hold) && noteView.NewHoldVariant == HoldVariant.Normal;
                holdVariantKind.Checked = noteView.NewNoteType.HasFlag(NoteType.Hold) && noteView.NewHoldVariant != HoldVariant.Normal;
                slideButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Slide) && !noteView.IsNewSlideStepVisible && noteView.NewSlideVariant == SlideVariant.Normal;
                slideStepButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Slide) && noteView.IsNewSlideStepVisible && !noteView.IsNewSlideStepCurve && noteView.NewSlideVariant == SlideVariant.Normal;
                slideVariantKind.Checked = (noteView.NewNoteType.HasFlag(NoteType.Slide) || noteView.NewNoteType.HasFlag(NoteType.SlideCurve)) && noteView.NewSlideVariant != SlideVariant.Normal;
                slideCurveKind.Checked = (noteView.NewNoteType.HasFlag(NoteType.Slide) && noteView.IsNewSlideStepCurve) || (noteView.NewNoteType.HasFlag(NoteType.SlideCurve) && noteView.IsNewSlideStepFit);
                slideCurveKind.Image = noteView.IsNewSlideStepFit ? Resources.SlideFitIcon : Resources.SlideCurveIcon;
                airKind.Checked = noteView.NewNoteType.HasFlag(NoteType.Air) || noteView.NewNoteType.HasFlag(NoteType.SmartAir);
                UpdateAirKindText();
                UpdateAirKindImage();
                airActionButton.Checked = noteView.NewNoteType.HasFlag(NoteType.AirAction);
                flickButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Flick);
                flickButton.Image = noteView.NewFlickDirection == FlickDirection.Left ? flickLeftIcon : flickRightIcon;
                damageButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Damage);
                lineButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Line);
                lineChipButton.Checked = noteView.NewNoteType.HasFlag(NoteType.LineChip);
                lineLongButton.Checked = noteView.NewNoteType.HasFlag(NoteType.LineLong);
                airSlideButton.Checked = noteView.NewNoteType.HasFlag(NoteType.AirSlide);
                slaButton.Checked = noteView.NewNoteType.HasFlag(NoteType.SlaNote);
                UpdateCrushVariantMenu();
            };

            noteView.AirDirectionChanged += (s, e) =>
            {
                UpdateAirKindImage();
            };

            noteView.CrushVariantChanged += (s, e) =>
            {
                UpdateCrushVariantMenu();
            };

            void UpdateAirKindText()
            {
                bool isSmart = noteView.NewNoteType == NoteType.SmartAir;
                string command = isSmart ? Commands.SelectSmartAir : Commands.SelectAir;
                string text = isSmart ? MainFormStrings.SmartAir : "AIR";
                if (ShortcutManager.ResolveShortcutKey(command, out Keys key))
                    text += $" ({key.ToShortcutChar()})";
                airKind.Text = text;
            }

            void UpdateAirKindImage()
            {
                if (noteView.NewNoteType == NoteType.SmartAir)
                {
                    airKind.Image = Resources.AirUpIcon;
                    return;
                }

                switch (noteView.AirDirection.HorizontalDirection)
                {
                    case HorizontalAirDirection.Center:
                        airKind.Image = noteView.AirDirection.VerticalDirection == VerticalAirDirection.Up ? Resources.AirUpIcon : Resources.AirDownIcon;
                        break;

                    case HorizontalAirDirection.Left:
                        airKind.Image = noteView.AirDirection.VerticalDirection == VerticalAirDirection.Up ? Resources.AirLeftUpIcon : Resources.AirLeftDownIcon;
                        break;

                    case HorizontalAirDirection.Right:
                        airKind.Image = noteView.AirDirection.VerticalDirection == VerticalAirDirection.Up ? Resources.AirRightUpIcon : Resources.AirRightDownIcon;
                        break;
                }
            }

            // Chip,Long,lines&stages
            return new ToolStrip(new ToolStripItem[]
            {
                 lineChipButton, lineLongButton, exTapButton, flickButton, holdVariantKind, slideButton, slideCurveKind, slideVariantKind, damageButton, lineButton,tapButton,holdButton, slaButton,
                quantizeComboBox, new ToolStripSeparator(), handFilterButton
            });
        }

        /// <summary>BELL のアイコン（黄色い丸）。</summary>
        private static Bitmap CreateBellIcon()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            using (var brush = new SolidBrush(Color.FromArgb(255, 220, 40)))
            using (var edge = new Pen(Color.FromArgb(150, 110, 0), 1.5f))
            using (var shine = new SolidBrush(Color.FromArgb(220, 255, 255, 230)))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(brush, 2, 2, 12, 12);
                g.DrawEllipse(edge, 2, 2, 12, 12);
                g.FillEllipse(shine, 5, 4, 4, 3);
            }
            return bmp;
        }

        /// <summary>FLICK のアイコン（方向を指す矢印）。</summary>
        private static Bitmap CreateFlickIcon(FlickDirection direction)
        {
            var bmp = new Bitmap(16, 16);
            float d = direction == FlickDirection.Left ? -1 : 1;
            var arrow = new[]
            {
                new PointF(8 + d * 7, 8),
                new PointF(8 + d * 1, 2),
                new PointF(8 + d * 1, 5.5f),
                new PointF(8 - d * 7, 5.5f),
                new PointF(8 - d * 7, 10.5f),
                new PointF(8 + d * 1, 10.5f),
                new PointF(8 + d * 1, 14)
            };
            var color = direction == FlickDirection.Left ? Color.FromArgb(255, 90, 200) : Color.FromArgb(80, 190, 255);
            using (var g = Graphics.FromImage(bmp))
            using (var brush = new SolidBrush(color))
            using (var edge = new Pen(Color.FromArgb(80, 80, 80), 1))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillPolygon(brush, arrow);
                g.DrawPolygon(edge, arrow);
            }
            return bmp;
        }
    }
}
