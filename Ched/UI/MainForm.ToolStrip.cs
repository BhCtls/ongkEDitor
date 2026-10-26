using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

using Ched.Core.Notes;
using Ched.Drawing;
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
            // 分裂按钮的下拉项（显示快捷键）
            var menuItemBuilder = new ToolStripMenuItemBuilder(ShortcutManager);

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
            var ColorfulLineButton = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            Action updateLineButtonText = () =>
                ColorfulLineButton.Text = "ColorfulLine-" + noteView.NewLineKind
                    + (ShortcutManager.ResolveShortcutKey(Commands.SelectLine, out Keys key) ? $" ({key.ToShortcutChar()})" : "");
            ShortcutManager.ShortcutUpdated += (s, e) => updateLineButtonText();
            Action<LineKind, Color?> selectLine = (kind, color) =>
            {
                noteView.NewNoteType = NoteType.Line;
                noteView.NewLineKind = kind;
                if (color.HasValue) noteView.NewLineColor = color.Value;
                updateLineButtonText();
            };
            var lastLineKind = LineKind.Red;
            ColorfulLineButton.Text = "ColorfulLine-Red";
            ColorfulLineButton.Image = Resources.SlideIcon;
            ColorfulLineButton.Click += (s, e) => selectLine(lastLineKind, null);
            Action<string, LineKind> addLineItem = (title, kind) =>
                ColorfulLineButton.DropDown.Items.Add(new ToolStripMenuItem(title, Resources.SlideIcon, (s, e) =>
                {
                    lastLineKind = kind;
                    selectLine(kind, null);
                }));
            addLineItem("ColorfulLine-Blue (蓝)", LineKind.Blue);
            ColorfulLineButton.DropDown.Items.Add(new ToolStripMenuItem("ColorfulLine-Other (自定义颜色)...", Resources.SlideIcon, (s, e) =>
            {
                using (var dialog = new ColorDialog { Color = noteView.NewLineColor, FullOpen = true })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    lastLineKind = LineKind.Other;
                    selectLine(LineKind.Other, dialog.Color);
                }
            }));

            // CHIP / LONG（绑定在 Slide / PATTERN / LINE 的线上的音符）
            var lineChipButton = shortcutItemBuilder.BuildItem(Commands.SelectLineChip, "CHIP", Resources.ChipIcon);
            var lineLongButton = shortcutItemBuilder.BuildItem(Commands.SelectLineLong, "LONG", Resources.LongIcon);

            // HOLD変体(N-key段落)。ドロップダウンから 3/4/5/6key を選んで作成する
            var holdVariantKind = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            // 按钮沿用上次选择的变体；按钮文字与“上次选择”在 NewNoteTypeChanged 里同步（快捷键选择时也一样）
            var lastHoldVariant = HoldVariant.Key3;
            holdVariantKind.Text = "3key";
            holdVariantKind.Image = Resources.HoldIcon;
            holdVariantKind.Click += (s, e) => SelectHoldVariant(lastHoldVariant);
            var holdVariantCommands = new[]
            {
                Tuple.Create(HoldVariant.Key3, Commands.SelectHoldKey3),
                Tuple.Create(HoldVariant.Key4, Commands.SelectHoldKey4),
                Tuple.Create(HoldVariant.Key5, Commands.SelectHoldKey5),
                Tuple.Create(HoldVariant.Key6, Commands.SelectHoldKey6)
            };
            foreach (var item in holdVariantCommands)
            {
                var menuItem = menuItemBuilder.BuildItem(item.Item2, HoldVariants.DisplayName(item.Item1) + (HoldVariants.IsAvailable(item.Item1) ? "" : " (不可用)"));
                menuItem.Image = Resources.HoldIcon;
                holdVariantKind.DropDown.Items.Add(menuItem);
            }

            // SLIDE変体(場地Slide等)。ドロップダウンから変体を選んで作成する
            var slideVariantKind = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image
            };
            // 按钮沿用上次选择的变体；按钮文字与“上次选择”在 NewNoteTypeChanged 里同步（快捷键选择时也一样）
            var lastSlideVariant = SlideVariant.Field;
            slideVariantKind.Text = "SLIDE-Field";
            slideVariantKind.Image = Resources.SlideFieldIcon;
            slideVariantKind.Click += (s, e) => SelectSlideVariant(lastSlideVariant);
            var slideFieldItem = menuItemBuilder.BuildItem(Commands.SelectSlideField, "SLIDE-Field");
            slideFieldItem.Image = Resources.SlideFieldIcon;
            // 激光（BMS/BMN/BME）。宽度取 widthID 档位；发射偏移默认 0，在 Note Property Manager 中修改（不为 0 即倾斜激光）
            var beamItem = menuItemBuilder.BuildItem(Commands.SelectBeam, "BEAM");
            beamItem.Image = Resources.SlideCurveIcon;
            slideVariantKind.DropDown.Items.AddRange(new ToolStripItem[] { slideFieldItem, beamItem });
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
                new ToolStripMenuItem("Left", flickLeftIcon, (s, e) => selectFlick(FlickDirection.Left)),
                new ToolStripMenuItem("Right", flickRightIcon, (s, e) => selectFlick(FlickDirection.Right))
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

            var damageButton = shortcutItemBuilder.BuildItem(Commands.SelectDamage, "DAMAGE", Resources.DamgeIcon);

            // BULLET
            var bulletIcons = BulletVariants.All.ToDictionary(p => p, p => CreateBulletIcon(p));
            var bulletButton = new CheckableToolStripSplitButton()
            {
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                Text = "BULLET",
                Image = bulletIcons[noteView.NewBulletVariant]
            };
            Action<BulletVariant> selectBullet = variant =>
            {
                noteView.NewNoteType = NoteType.Bullet;
                noteView.NewBulletVariant = variant;
            };
            bulletButton.Click += (s, e) => selectBullet(noteView.NewBulletVariant);
            bulletButton.DropDown.Items.AddRange(BulletVariants.All
                .Select(p => (ToolStripItem)new ToolStripMenuItem(BulletVariants.DisplayName(p), bulletIcons[p], (s, e) => selectBullet(p)))
                .ToArray());
            ShortcutManager.ShortcutUpdated += (s, e) =>
            {
                if (ShortcutManager.ResolveShortcutKey(Commands.SelectBullet, out Keys key))
                {
                    bulletButton.Text = $"BULLET ({key.ToShortcutChar()})";
                    return;
                }
                bulletButton.Text = "BULLET";
            };

            // EX 工具：点击 CHIP/LONG 切换 EX化(XTP/XHD)；点击场地 Slide / Pattern 的墙，
            // 切换点击处前后两个节点之间那段的 exside(LBK)。
            var exToolButton = shortcutItemBuilder.BuildItem(Commands.SelectExTool, "EX", Resources.ExTapIcon);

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

            var quantizeTicks = new int[]
            {
                4, 8, 12, 16, 24, 32, 48, 64, 96, 128, 192
            };
            var quantizeComboBox = new ToolStripComboBox("量化")
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                AutoSize = false,
                Width = 67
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
                flickButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Flick);
                flickButton.Image = noteView.NewFlickDirection == FlickDirection.Left ? flickLeftIcon : flickRightIcon;
                damageButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Damage);
                bulletButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Bullet);
                bulletButton.Image = bulletIcons[noteView.NewBulletVariant];
                ColorfulLineButton.Checked = noteView.NewNoteType.HasFlag(NoteType.Line);
                lineChipButton.Checked = noteView.NewNoteType.HasFlag(NoteType.LineChip);
                lineLongButton.Checked = noteView.NewNoteType.HasFlag(NoteType.LineLong);
                exToolButton.Checked = noteView.NewNoteType.HasFlag(NoteType.ExTool);
                slaButton.Checked = noteView.NewNoteType.HasFlag(NoteType.SlaNote);
                UpdateCrushVariantMenu();

                if (noteView.NewNoteType.HasFlag(NoteType.Hold) && noteView.NewHoldVariant != HoldVariant.Normal)
                {
                    lastHoldVariant = noteView.NewHoldVariant;
                    holdVariantKind.Text = HoldVariants.DisplayName(lastHoldVariant);
                }
                if (noteView.NewSlideVariant != SlideVariant.Normal)
                {
                    lastSlideVariant = noteView.NewSlideVariant;
                    slideVariantKind.Text = lastSlideVariant == SlideVariant.Beam ? "BEAM" : "SLIDE-" + lastSlideVariant;
                }
            };

            noteView.CrushVariantChanged += (s, e) =>
            {
                UpdateCrushVariantMenu();
            };

            // Chip,Long,lines&stages
            return new ToolStrip(new ToolStripItem[]
            {
                slideVariantKind,slideButton,slideCurveKind,holdVariantKind,lineChipButton,lineLongButton,exToolButton,exTapButton,flickButton,damageButton,bulletButton,ColorfulLineButton,slaButton,quantizeComboBox
            });
        }

        /// <summary>BELL のアイコン（与 BULLET 相同画法の黄色圆形子弹）。</summary>
        private static Bitmap CreateBellIcon()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.DrawBullet(new PointF(8, 8), 13, BulletShape.Circle, NoteGraphics.BellColor, false);
            }
            return bmp;
        }

        /// <summary>BULLET のアイコン（谱面上と同じ形・色）。</summary>
        private static Bitmap CreateBulletIcon(BulletVariant variant)
        {
            var bmp = new Bitmap(16, 16);
            var size = NoteGraphics.GetBulletSize(variant, 1);
            float width = Math.Min(13 / size.Width, 13 / size.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.DrawBullet(new PointF(8, 8), width, variant, false);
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
