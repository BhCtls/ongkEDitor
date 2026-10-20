using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

using Ched.Core;
using Ched.Core.Notes;

namespace Ched.Plugins
{
    public sealed class ImageToSlidePlugin : IScorePlugin
    {
        public string DisplayName => "图片转 Slide(Beta)";

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            var scoreArgs = args as ScorePluginArgs;
            int startTick = scoreArgs != null
                ? Math.Max(0, scoreArgs.CurrentTick)
                : Math.Max(0, Math.Min(range.StartTick, range.StartTick + range.Duration));
            int selectedDuration = Math.Abs(range.Duration);

            int columns = IsSupportedColumnCount(range.SelectedLanesCount)
                ? range.SelectedLanesCount
                : Constants.LanesCount;
            int startLane = range.SelectedLanesCount > 0
                ? range.StartLaneIndex
                : (Constants.LanesCount - columns) / 2;

            using (var form = new ImageToSlideForm(
                startTick,
                startLane,
                columns,
                selectedDuration))
            {
                if (form.ShowDialog() != DialogResult.OK) return;

                var slides = ImageToSlideConverter.CreateSlides(
                    form.BinaryCells,
                    form.StartTick,
                    form.StartLane,
                    form.SlideWidth);

                score.Notes.Slides.AddRange(slides);
                args.UpdateScore(score);

                MessageBox.Show(
                    string.Format("已生成 {0} 条 Slide。", slides.Count),
                    DisplayName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private static bool IsSupportedColumnCount(int value)
        {
            return value == 8 || value == 12 || value == 16;
        }
    }

    internal sealed class ImageToSlideForm : Form
    {
        private readonly ComboBox columnBox;
        private readonly NumericUpDown rowBox;
        private readonly NumericUpDown slideWidthBox;
        private readonly NumericUpDown startTickBox;
        private readonly NumericUpDown startLaneBox;
        private readonly TrackBar thresholdBar;
        private readonly Label thresholdValueLabel;
        private readonly CheckBox invertBox;
        private readonly Label fileLabel;
        private readonly TextBox fontTextBox;
        private readonly Label statusLabel;
        private readonly Button createButton;
        private readonly BinaryImagePreview preview;
        private readonly ToolTip toolTip;

        private Bitmap sourceImage;
        private PrivateFontCollection importedFonts;
        private FontStyle importedFontStyle;
        private string importedFontPath;
        private bool fontSourceActive;
        private bool[,] binaryCells;
        private bool updatingControls;

        public bool[,] BinaryCells { get { return binaryCells; } }
        public int SlideWidth { get { return Decimal.ToInt32(slideWidthBox.Value); } }
        public int StartTick { get { return Decimal.ToInt32(startTickBox.Value); } }
        public int StartLane { get { return Decimal.ToInt32(startLaneBox.Value); } }

        public ImageToSlideForm(
            int startTick,
            int startLane,
            int columns,
            int selectedDuration)
        {
            Text = "图片转 Slide";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(920, 620);
            MinimumSize = new Size(740, 500);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = SystemFonts.MessageBoxFont;

            toolTip = new ToolTip();

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0),
                BackColor = SystemColors.Control
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 306F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            var sidebar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(14, 14, 10, 14)
            };
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 105F));
            sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));

            var openButton = new Button
            {
                Text = "选择图片...",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 4, 4)
            };
            openButton.Click += OpenButton_Click;

            var openFontButton = new Button
            {
                Text = "导入字体...",
                Dock = DockStyle.Fill,
                Margin = new Padding(4, 0, 0, 4)
            };
            openFontButton.Click += OpenFontButton_Click;

            fileLabel = new Label
            {
                Text = "未选择图片或字体",
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(2, 0, 2, 2)
            };

            fontTextBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Enabled = false,
                MaxLength = 32,
                Margin = new Padding(0, 2, 0, 0)
            };
            fontTextBox.TextChanged += FontTextBox_TextChanged;

            var textPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Margin = new Padding(0)
            };
            textPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42F));
            textPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            textPanel.Controls.Add(new Label
            {
                Text = "文字",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(2, 2, 4, 0)
            }, 0, 0);
            textPanel.Controls.Add(fontTextBox, 1, 0);

            var sourcePanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Margin = new Padding(0)
            };
            sourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            sourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            sourcePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            sourcePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 35F));
            sourcePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            sourcePanel.Controls.Add(openButton, 0, 0);
            sourcePanel.Controls.Add(openFontButton, 1, 0);
            sourcePanel.Controls.Add(fileLabel, 0, 1);
            sourcePanel.SetColumnSpan(fileLabel, 2);
            sourcePanel.Controls.Add(textPanel, 0, 2);
            sourcePanel.SetColumnSpan(textPanel, 2);

            var settings = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                Margin = new Padding(0)
            };
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82F));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            columnBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill
            };
            columnBox.Items.AddRange(new object[] { "16", "12", "8" });
            columnBox.SelectedItem = columns.ToString();
            if (columnBox.SelectedIndex < 0) columnBox.SelectedIndex = 0;

            int initialRows = selectedDuration > 0
                ? Math.Max(1, Math.Min(512, selectedDuration / ImageToSlideConverter.FittingTick))
                : 16;

            rowBox = CreateNumericBox(1, 512, initialRows);
            slideWidthBox = CreateNumericBox(1, columns, 1);
            startTickBox = CreateNumericBox(0, int.MaxValue, startTick);
            startLaneBox = CreateNumericBox(Constants.LaneMin, Constants.LaneMaxExclusive - columns, startLane);

            thresholdBar = new TrackBar
            {
                Minimum = 0,
                Maximum = 255,
                Value = 128,
                TickFrequency = 32,
                SmallChange = 1,
                LargeChange = 16,
                Dock = DockStyle.Fill,
                AutoSize = false,
                Height = 34,
                Margin = new Padding(0)
            };
            thresholdValueLabel = new Label
            {
                Text = "128",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Padding = new Padding(0, 0, 3, 0)
            };
            var thresholdPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Height = 36,
                ColumnCount = 2,
                Margin = new Padding(0)
            };
            thresholdPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            thresholdPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            thresholdPanel.Controls.Add(thresholdBar, 0, 0);
            thresholdPanel.Controls.Add(thresholdValueLabel, 1, 0);

            AddSettingRow(settings, "横向份数", columnBox, 30F);
            AddSettingRow(settings, "二值阈值", thresholdPanel, 40F);
            AddSettingRow(settings, "纵向行数", rowBox, 30F);
            AddSettingRow(settings, "每格 Tick", CreateReadOnlyValue("5"), 30F);
            AddSettingRow(settings, "最低宽度", slideWidthBox, 30F);
            AddSettingRow(settings, "起始 Tick", startTickBox, 30F);
            AddSettingRow(settings, "起始轨道", startLaneBox, 30F);

            invertBox = new CheckBox
            {
                Text = "反色",
                Dock = DockStyle.Fill,
                Margin = new Padding(84, 3, 0, 0)
            };
            statusLabel = new Label
            {
                Text = "",
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                ForeColor = SystemColors.GrayText,
                Padding = new Padding(2, 10, 2, 2)
            };

            createButton = new Button
            {
                Text = "生成",
                Enabled = false,
                Size = new Size(82, 30),
                Margin = new Padding(0, 7, 0, 0)
            };
            var cancelButton = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Size = new Size(82, 30),
                Margin = new Padding(0, 7, 0, 0)
            };
            var buttonPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                Margin = new Padding(0)
            };
            buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82F));
            buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8F));
            buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82F));
            buttonPanel.Controls.Add(createButton, 1, 0);
            buttonPanel.Controls.Add(cancelButton, 3, 0);

            preview = new BinaryImagePreview
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(10, 14, 14, 14),
                BorderStyle = BorderStyle.FixedSingle
            };

            sidebar.Controls.Add(sourcePanel, 0, 0);
            sidebar.Controls.Add(settings, 0, 1);
            sidebar.Controls.Add(invertBox, 0, 2);
            sidebar.Controls.Add(statusLabel, 0, 3);
            sidebar.Controls.Add(buttonPanel, 0, 4);
            root.Controls.Add(sidebar, 0, 0);
            root.Controls.Add(preview, 1, 0);
            Controls.Add(root);

            AcceptButton = createButton;
            CancelButton = cancelButton;

            columnBox.SelectedIndexChanged += ConversionSettingChanged;
            rowBox.ValueChanged += ConversionSettingChanged;
            thresholdBar.ValueChanged += ConversionSettingChanged;
            invertBox.CheckedChanged += ConversionSettingChanged;
            slideWidthBox.ValueChanged += OutputSettingChanged;
            preview.CellsChanged += Preview_CellsChanged;
            createButton.Click += CreateButton_Click;

            UpdateLaneBounds();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (sourceImage != null) sourceImage.Dispose();
                if (importedFonts != null) importedFonts.Dispose();
                toolTip.Dispose();
            }
            base.Dispose(disposing);
        }

        private static NumericUpDown CreateNumericBox(int minimum, int maximum, int value)
        {
            return new NumericUpDown
            {
                Minimum = minimum,
                Maximum = maximum,
                Value = Math.Max(minimum, Math.Min(maximum, value)),
                Dock = DockStyle.Fill,
                ThousandsSeparator = true,
                TextAlign = HorizontalAlignment.Right
            };
        }

        private static TextBox CreateReadOnlyValue(string value)
        {
            return new TextBox
            {
                Text = value,
                ReadOnly = true,
                TabStop = false,
                Dock = DockStyle.Fill,
                TextAlign = HorizontalAlignment.Right
            };
        }

        private static void AddSettingRow(TableLayoutPanel table, string labelText, Control control, float height)
        {
            int row = table.RowCount;
            table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, height));

            var label = new Label
            {
                Text = labelText,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(2, 0, 4, 2)
            };
            control.Margin = new Padding(0, 2, 0, 3);
            table.Controls.Add(label, 0, row);
            table.Controls.Add(control, 1, row);
        }

        private int ColumnCount
        {
            get { return int.Parse((string)columnBox.SelectedItem); }
        }

        private int RowCount
        {
            get { return Decimal.ToInt32(rowBox.Value); }
        }

        private void OpenButton_Click(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "选择图片",
                Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|所有文件|*.*",
                CheckFileExists = true,
                Multiselect = false,
                RestoreDirectory = true
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    var image = LoadBitmap(dialog.FileName);
                    fontSourceActive = false;
                    SetSourceImage(image, Path.GetFileName(dialog.FileName), dialog.FileName);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is OutOfMemoryException)
                {
                    MessageBox.Show(
                        this,
                        "无法读取该图片。\r\n" + ex.Message,
                        Text,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        private void OpenFontButton_Click(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "导入字体",
                Filter = "字体文件|*.ttf;*.otf|TrueType 字体|*.ttf|OpenType 字体|*.otf|所有文件|*.*",
                CheckFileExists = true,
                Multiselect = false,
                RestoreDirectory = true
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                PrivateFontCollection fonts = null;
                try
                {
                    fonts = new PrivateFontCollection();
                    fonts.AddFontFile(dialog.FileName);
                    if (fonts.Families.Length == 0)
                    {
                        throw new ArgumentException("字体文件中没有可用的字体系列。");
                    }

                    var family = fonts.Families[0];
                    FontStyle style;
                    if (!TryGetAvailableStyle(family, out style))
                    {
                        throw new ArgumentException("字体文件中没有可用的字形样式。");
                    }

                    if (importedFonts != null) importedFonts.Dispose();
                    importedFonts = fonts;
                    fonts = null;
                    importedFontStyle = style;
                    importedFontPath = dialog.FileName;
                    fontSourceActive = true;
                    fontTextBox.Enabled = true;
                    fileLabel.Text = string.Format("{0} ({1})", Path.GetFileName(dialog.FileName), family.Name);
                    fileLabel.ForeColor = SystemColors.ControlText;
                    toolTip.SetToolTip(fileLabel, dialog.FileName);
                    RenderFontText();
                    fontTextBox.Focus();
                    fontTextBox.SelectAll();
                }
                catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is OutOfMemoryException)
                {
                    MessageBox.Show(
                        this,
                        "无法读取该字体。\r\n" + ex.Message,
                        Text,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                finally
                {
                    if (fonts != null) fonts.Dispose();
                }
            }
        }

        private static bool TryGetAvailableStyle(FontFamily family, out FontStyle style)
        {
            var candidates = new[]
            {
                FontStyle.Regular,
                FontStyle.Bold,
                FontStyle.Italic,
                FontStyle.Bold | FontStyle.Italic
            };
            foreach (var candidate in candidates)
            {
                if (!family.IsStyleAvailable(candidate)) continue;
                style = candidate;
                return true;
            }
            style = FontStyle.Regular;
            return false;
        }

        private void FontTextBox_TextChanged(object sender, EventArgs e)
        {
            if (importedFonts == null) return;
            fontSourceActive = true;
            RenderFontText();
        }

        private void RenderFontText()
        {
            if (!fontSourceActive || importedFonts == null) return;

            string text = fontTextBox.Text;
            var family = importedFonts.Families[0];
            fileLabel.Text = string.Format("{0} ({1})", Path.GetFileName(importedFontPath), family.Name);
            fileLabel.ForeColor = SystemColors.ControlText;
            toolTip.SetToolTip(fileLabel, importedFontPath);

            if (string.IsNullOrWhiteSpace(text))
            {
                SetSourceImage(null, fileLabel.Text, importedFontPath);
                return;
            }

            try
            {
                var image = FontTextRenderer.Render(text, family, importedFontStyle);
                SetSourceImage(image, fileLabel.Text, importedFontPath);
            }
            catch (ArgumentException ex)
            {
                SetSourceImage(null, fileLabel.Text, importedFontPath);
                statusLabel.Text = ex.Message;
            }
        }

        private void SetSourceImage(Bitmap image, string label, string tooltip)
        {
            if (sourceImage != null) sourceImage.Dispose();
            sourceImage = image;
            fileLabel.Text = label;
            fileLabel.ForeColor = SystemColors.ControlText;
            toolTip.SetToolTip(fileLabel, tooltip);
            RefreshConversion();
        }

        private static Bitmap LoadBitmap(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var image = Image.FromStream(stream, true, true))
            {
                ApplyExifOrientation(image);
                return new Bitmap(image);
            }
        }

        private static void ApplyExifOrientation(Image image)
        {
            const int OrientationPropertyId = 0x0112;
            if (!image.PropertyIdList.Contains(OrientationPropertyId)) return;

            int orientation = image.GetPropertyItem(OrientationPropertyId).Value[0];
            switch (orientation)
            {
                case 2: image.RotateFlip(RotateFlipType.RotateNoneFlipX); break;
                case 3: image.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                case 4: image.RotateFlip(RotateFlipType.Rotate180FlipX); break;
                case 5: image.RotateFlip(RotateFlipType.Rotate90FlipX); break;
                case 6: image.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                case 7: image.RotateFlip(RotateFlipType.Rotate270FlipX); break;
                case 8: image.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
            }
        }

        private void ConversionSettingChanged(object sender, EventArgs e)
        {
            if (updatingControls) return;

            if (sender == columnBox)
            {
                UpdateLaneBounds();
            }

            thresholdValueLabel.Text = thresholdBar.Value.ToString();
            RefreshConversion();
        }

        private void OutputSettingChanged(object sender, EventArgs e)
        {
            if (updatingControls) return;
            UpdateStatus();
        }

        private void Preview_CellsChanged(object sender, EventArgs e)
        {
            binaryCells = preview.Cells;
            UpdateStatus();
        }

        private void UpdateLaneBounds()
        {
            int maximum = Constants.LaneMaxExclusive - ColumnCount;
            updatingControls = true;
            try
            {
                startLaneBox.Maximum = maximum;
                if (startLaneBox.Value > maximum) startLaneBox.Value = maximum;
                slideWidthBox.Maximum = ColumnCount;
                if (slideWidthBox.Value > ColumnCount) slideWidthBox.Value = ColumnCount;
            }
            finally
            {
                updatingControls = false;
            }
        }

        private void RefreshConversion()
        {
            if (sourceImage == null)
            {
                binaryCells = null;
                preview.Cells = null;
                createButton.Enabled = false;
                statusLabel.Text = "";
                return;
            }

            binaryCells = ImageToSlideConverter.Binarize(
                sourceImage,
                ColumnCount,
                RowCount,
                thresholdBar.Value,
                invertBox.Checked);
            preview.Cells = binaryCells;

            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (binaryCells == null)
            {
                createButton.Enabled = false;
                statusLabel.Text = "";
                return;
            }

            int occupiedCells = ImageToSlideConverter.CountOccupiedCells(binaryCells);
            var paths = ImageToSlideConverter.BuildPaths(binaryCells, SlideWidth);
            int auxiliaryCount = paths.Count(path => path.UsesAuxiliary);
            statusLabel.Text = string.Format(
                "{0} x {1} 网格\r\n黑格：{2}\r\n需要 Slide：{3}\r\n含辅助路径：{4}\r\n时长：{5:N0} Tick",
                ColumnCount,
                RowCount,
                occupiedCells,
                paths.Count,
                auxiliaryCount,
                (RowCount + 2) * ImageToSlideConverter.FittingTick);
            createButton.Enabled = occupiedCells > 0;
        }

        private void CreateButton_Click(object sender, EventArgs e)
        {
            if (binaryCells == null || ImageToSlideConverter.CountOccupiedCells(binaryCells) == 0)
            {
                MessageBox.Show(this, "二值化结果中没有可生成的区域。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            long endTick = (long)StartTick + (RowCount + 2) * ImageToSlideConverter.FittingTick;
            if (endTick > int.MaxValue)
            {
                MessageBox.Show(this, "生成结果的结束 Tick 超出允许范围。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int slideCount = ImageToSlideConverter.BuildPaths(binaryCells, SlideWidth).Count;
            if (slideCount > 1000)
            {
                var result = MessageBox.Show(
                    this,
                    string.Format("将生成 {0} 条 Slide，是否继续？", slideCount),
                    Text,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (result != DialogResult.Yes) return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal static class FontTextRenderer
    {
        private const float EmSize = 160F;
        private const float Padding = 12F;
        private const int MaximumBitmapDimension = 4096;

        public static Bitmap Render(string text, FontFamily family, FontStyle style)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("请输入要转换的文字。", "text");
            if (family == null) throw new ArgumentNullException("family");

            using (var path = new GraphicsPath())
            using (var format = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                path.AddString(text, family, (int)style, EmSize, PointF.Empty, format);
                RectangleF bounds = path.GetBounds();
                if (bounds.Width < 1F || bounds.Height < 1F)
                {
                    throw new ArgumentException("该字体无法渲染输入的文字。", "text");
                }

                float paddedWidth = bounds.Width + Padding * 2F;
                float paddedHeight = bounds.Height + Padding * 2F;
                float scale = Math.Min(
                    1F,
                    Math.Min(
                        MaximumBitmapDimension / paddedWidth,
                        MaximumBitmapDimension / paddedHeight));
                int width = Math.Max(1, (int)Math.Ceiling(paddedWidth * scale));
                int height = Math.Max(1, (int)Math.Ceiling(paddedHeight * scale));
                using (var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb))
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    using (var brush = new SolidBrush(Color.Black))
                    {
                        graphics.Clear(Color.White);
                        graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        graphics.ScaleTransform(scale, scale);
                        graphics.TranslateTransform(Padding - bounds.Left, Padding - bounds.Top);
                        graphics.FillPath(brush, path);
                    }
                    return TrimWhiteSpace(bitmap);
                }
            }
        }

        private static Bitmap TrimWhiteSpace(Bitmap source)
        {
            var rectangle = new Rectangle(0, 0, source.Width, source.Height);
            BitmapData data = source.LockBits(rectangle, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                var pixels = new byte[stride * data.Height];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);

                int left = source.Width;
                int top = source.Height;
                int right = -1;
                int bottom = -1;
                for (int y = 0; y < source.Height; y++)
                {
                    int rowOffset = data.Stride >= 0
                        ? y * stride
                        : (source.Height - y - 1) * stride;
                    for (int x = 0; x < source.Width; x++)
                    {
                        int offset = rowOffset + x * 4;
                        if (pixels[offset] == 255
                            && pixels[offset + 1] == 255
                            && pixels[offset + 2] == 255)
                        {
                            continue;
                        }

                        left = Math.Min(left, x);
                        top = Math.Min(top, y);
                        right = Math.Max(right, x);
                        bottom = Math.Max(bottom, y);
                    }
                }

                if (right < left || bottom < top)
                {
                    throw new ArgumentException("该字体无法渲染输入的文字。", "text");
                }

                var contentBounds = Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
                return source.Clone(contentBounds, PixelFormat.Format32bppArgb);
            }
            finally
            {
                source.UnlockBits(data);
            }
        }
    }

    internal static class ImageToSlideConverter
    {
        public const int FittingTick = 5;

        public static bool[,] Binarize(Bitmap source, int columns, int rows, int threshold, bool invert)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (columns <= 0) throw new ArgumentOutOfRangeException("columns");
            if (rows <= 0) throw new ArgumentOutOfRangeException("rows");
            if (threshold < 0 || threshold > 255) throw new ArgumentOutOfRangeException("threshold");

            var cells = new bool[rows, columns];
            using (var sampled = new Bitmap(columns, rows))
            using (var graphics = Graphics.FromImage(sampled))
            {
                graphics.Clear(Color.White);
                graphics.CompositingQuality = CompositingQuality.HighQuality;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(source, new Rectangle(0, 0, columns, rows));

                for (int row = 0; row < rows; row++)
                {
                    for (int column = 0; column < columns; column++)
                    {
                        Color color = sampled.GetPixel(column, row);
                        int luminance = (299 * color.R + 587 * color.G + 114 * color.B + 500) / 1000;
                        bool occupied = luminance <= threshold;
                        cells[row, column] = invert ? !occupied : occupied;
                    }
                }
            }
            return cells;
        }

        public static int CountOccupiedCells(bool[,] cells)
        {
            if (cells == null) return 0;
            int count = 0;
            for (int row = 0; row < cells.GetLength(0); row++)
            {
                for (int column = 0; column < cells.GetLength(1); column++)
                {
                    if (cells[row, column]) count++;
                }
            }
            return count;
        }

        public static List<ImageSlidePath> BuildPaths(bool[,] cells, int slideWidth)
        {
            if (cells == null) throw new ArgumentNullException("cells");

            int rows = cells.GetLength(0);
            int columns = cells.GetLength(1);
            if (slideWidth <= 0 || slideWidth > columns) throw new ArgumentOutOfRangeException("slideWidth");

            // A widened slide can cover one complete black run. Path count is
            // therefore based on connected runs, not on minimum-width tiles.
            var paths = new List<ImageSlidePath>();
            for (int timeRow = 0; timeRow < rows; timeRow++)
            {
                int imageRow = rows - timeRow - 1;
                var remainingSegments = BuildRowSegments(cells, imageRow, slideWidth);

                var continuingPaths = paths
                    .Where(path => path.Assignments[path.Assignments.Count - 1].Row == timeRow - 1)
                    .ToList();
                var donorCandidates = continuingPaths.ToList();
                var matches = MatchSegments(
                    continuingPaths,
                    remainingSegments,
                    timeRow,
                    slideWidth);

                // Paths which lose a one-to-one match at a convergence point
                // turn into a continuing main path and share its real endpoint.
                foreach (var endingPath in continuingPaths)
                {
                    var mergeTarget = matches
                        .OrderBy(match => GetLaneDistance(
                            endingPath.GetLastAssignment(),
                            match.Assignment))
                        .ThenByDescending(match => match.Path.Assignments.Count)
                        .ThenBy(match => GetCenterDistance(
                            endingPath.GetLastAssignment(),
                            match.Assignment))
                        .FirstOrDefault();
                    if (mergeTarget != null)
                    {
                        endingPath.MergeTarget = mergeTarget.Assignment;
                        endingPath.MergeTargetPath = mergeTarget.Path;
                    }
                }

                foreach (var segment in remainingSegments)
                {
                    var donor = donorCandidates
                        .OrderBy(path => GetLaneDistance(path.GetLastAssignment(), segment))
                        .ThenBy(path => GetCenterDistance(path.GetLastAssignment(), segment))
                        .ThenBy(path => path.Assignments.Count)
                        .FirstOrDefault();
                    var newPath = new ImageSlidePath(columns - slideWidth, slideWidth)
                    {
                        Donor = timeRow > 0 ? donor : null
                    };
                    newPath.Assignments.Add(new ImageSlideAssignment(timeRow, segment));
                    paths.Add(newPath);
                }
            }

            return paths;
        }

        private static List<ImageSlideSegment> BuildRowSegments(bool[,] cells, int row, int slideWidth)
        {
            int columns = cells.GetLength(1);
            var segments = new List<ImageSlideSegment>();
            int column = 0;
            while (column < columns)
            {
                if (!cells[row, column])
                {
                    column++;
                    continue;
                }

                int runStart = column;
                while (column < columns && cells[row, column]) column++;
                int runLength = column - runStart;
                int expandedWidth = Math.Max(runLength, slideWidth);
                int expandedLane = runLength >= slideWidth
                    ? runStart
                    : Math.Max(0, Math.Min(
                        columns - slideWidth,
                        runStart - (slideWidth - runLength) / 2));
                int anchorLane = expandedLane + (expandedWidth - slideWidth) / 2;
                segments.Add(new ImageSlideSegment(
                    anchorLane,
                    expandedLane,
                    expandedWidth,
                    runStart,
                    runLength));
            }
            return segments;
        }

        private static List<ImageSlideMatch> MatchSegments(
            List<ImageSlidePath> candidatePaths,
            List<ImageSlideSegment> remainingSegments,
            int timeRow,
            int maximumLaneShift)
        {
            var matches = new List<ImageSlideMatch>();
            while (candidatePaths.Count > 0 && remainingSegments.Count > 0)
            {
                ImageSlidePath bestPath = null;
                ImageSlideSegment bestSegment = null;
                int bestDistance = int.MaxValue;
                int bestCenterDistance = int.MaxValue;

                foreach (var path in candidatePaths)
                {
                    foreach (var segment in remainingSegments)
                    {
                        int distance = GetLaneDistance(path.GetLastAssignment(), segment);
                        if (distance > maximumLaneShift) continue;
                        int centerDistance = GetCenterDistance(path.GetLastAssignment(), segment);
                        if (distance > bestDistance) continue;
                        if (distance == bestDistance && centerDistance >= bestCenterDistance) continue;
                        bestDistance = distance;
                        bestCenterDistance = centerDistance;
                        bestPath = path;
                        bestSegment = segment;
                    }
                }

                if (bestPath == null) break;
                var assignment = new ImageSlideAssignment(timeRow, bestSegment);
                bestPath.Assignments.Add(assignment);
                matches.Add(new ImageSlideMatch(bestPath, assignment));
                candidatePaths.Remove(bestPath);
                remainingSegments.Remove(bestSegment);
            }
            return matches;
        }

        private static int GetLaneDistance(
            ImageSlideAssignment previous,
            ImageSlideSegment current)
        {
            return GetLaneDistance(
                previous.SourceLane,
                previous.SourceWidth,
                current.SourceLane,
                current.SourceWidth);
        }

        private static int GetLaneDistance(
            ImageSlideAssignment previous,
            ImageSlideAssignment current)
        {
            return GetLaneDistance(
                previous.SourceLane,
                previous.SourceWidth,
                current.SourceLane,
                current.SourceWidth);
        }

        private static int GetLaneDistance(
            int firstLane,
            int firstWidth,
            int secondLane,
            int secondWidth)
        {
            int firstRight = firstLane + firstWidth - 1;
            int secondRight = secondLane + secondWidth - 1;
            if (firstRight < secondLane) return secondLane - firstRight;
            if (secondRight < firstLane) return firstLane - secondRight;
            return 0;
        }

        private static int GetCenterDistance(
            ImageSlideAssignment previous,
            ImageSlideSegment current)
        {
            return Math.Abs(
                previous.SourceLane * 2 + previous.SourceWidth
                - current.SourceLane * 2 - current.SourceWidth);
        }

        private static int GetCenterDistance(
            ImageSlideAssignment previous,
            ImageSlideAssignment current)
        {
            return Math.Abs(
                previous.SourceLane * 2 + previous.SourceWidth
                - current.SourceLane * 2 - current.SourceWidth);
        }

        public static List<Slide> CreateSlides(
            bool[,] cells,
            int startTick,
            int startLane,
            int slideWidth)
        {
            if (cells == null) throw new ArgumentNullException("cells");
            if (startTick < 0) throw new ArgumentOutOfRangeException("startTick");

            var paths = BuildPaths(cells, slideWidth);
            var pointCache = new Dictionary<ImageSlidePath, List<ImageSlideTimedPoint>>();
            var slides = new List<Slide>();
            int canvasWidth = cells.GetLength(1);
            foreach (var path in paths)
            {
                var points = BuildTimedPoints(path, pointCache);
                if (points.Count < 2) continue;

                var slide = new Slide
                {
                    StartTick = startTick,
                    CenterlineColorName = "Transparent"
                };
                slide.SetPosition(startLane, canvasWidth);

                var fullWidthHead = new Slide.StepTap(slide)
                {
                    TickOffset = FittingTick,
                    IsVisible = false
                };
                fullWidthHead.SetPosition(0, 0);
                slide.StepNotes.Add(fullWidthHead);

                for (int index = 0; index < points.Count; index++)
                {
                    var step = new Slide.StepTap(slide)
                    {
                        TickOffset = points[index].Tick + FittingTick * 2,
                        IsVisible = index == points.Count - 1
                    };
                    step.SetPosition(
                        points[index].Lane,
                        points[index].Width - canvasWidth);
                    slide.StepNotes.Add(step);
                }
                slides.Add(slide);
            }
            return slides;
        }

        private static List<ImageSlideTimedPoint> BuildTimedPoints(
            ImageSlidePath path,
            Dictionary<ImageSlidePath, List<ImageSlideTimedPoint>> cache)
        {
            List<ImageSlideTimedPoint> cached;
            if (cache.TryGetValue(path, out cached)) return cached;

            var points = new List<ImageSlideTimedPoint>();
            var first = path.Assignments[0];
            int firstTick = GetBoundaryTick(first.Row);
            if (first.Row == 0)
            {
                AddPoint(points, 0, first.Lane, first.Width);
            }
            else
            {
                // Follow a connected donor (or the right edge) until the last
                // five ticks, then turn into an otherwise isolated rectangle.
                int turnTick = Math.Max(0, firstTick - 5);
                if (path.Donor != null)
                {
                    var donorPoints = BuildTimedPoints(path.Donor, cache);
                    foreach (var point in donorPoints.Where(point => point.Tick < turnTick))
                    {
                        AddPoint(points, point.Tick, point.Lane, point.Width);
                    }
                    var donorPoint = EvaluatePoint(donorPoints, turnTick);
                    AddPoint(points, turnTick, donorPoint.Lane, donorPoint.Width);
                }
                else
                {
                    AddPoint(points, 0, path.SupportLane, path.SupportWidth);
                    AddPoint(points, turnTick, path.SupportLane, path.SupportWidth);
                }
                AddPoint(points, firstTick, first.Lane, first.Width);
            }

            for (int index = 1; index < path.Assignments.Count; index++)
            {
                var previous = path.Assignments[index - 1];
                var current = path.Assignments[index];
                int currentTick = GetBoundaryTick(current.Row);

                if (current.Row == previous.Row + 1)
                {
                    AddPoint(points, currentTick, current.Lane, current.Width);
                }
                else
                {
                    int previousEndTick = GetBoundaryTick(previous.Row + 1);
                    int turnTick = Math.Max(previousEndTick, currentTick - 5);
                    AddPoint(points, previousEndTick, previous.Lane, previous.Width);
                    AddPoint(points, turnTick, previous.Lane, previous.Width);
                    AddPoint(points, currentTick, current.Lane, current.Width);
                }
            }

            var last = path.Assignments[path.Assignments.Count - 1];
            if (path.MergeTargetPath != null
                && path.MergeTarget != null
                && path.MergeTarget.Row == last.Row + 1)
            {
                AppendContinuationPoints(
                    points,
                    path.MergeTargetPath,
                    path.MergeTarget.Row,
                    new HashSet<ImageSlidePath> { path });
            }
            else
            {
                AddPoint(points, GetBoundaryTick(last.Row + 1), last.Lane, last.Width);
            }
            cached = RemoveRedundantPoints(points);
            cache.Add(path, cached);
            return cached;
        }

        private static void AppendContinuationPoints(
            List<ImageSlideTimedPoint> points,
            ImageSlidePath path,
            int firstRow,
            HashSet<ImageSlidePath> visitedPaths)
        {
            if (!visitedPaths.Add(path)) return;

            var continuation = path.Assignments
                .Where(assignment => assignment.Row >= firstRow)
                .ToList();
            if (continuation.Count == 0) return;

            foreach (var assignment in continuation)
            {
                AddPoint(
                    points,
                    GetBoundaryTick(assignment.Row),
                    assignment.Lane,
                    assignment.Width);
            }

            var last = continuation[continuation.Count - 1];
            if (path.MergeTargetPath != null
                && path.MergeTarget != null
                && path.MergeTarget.Row == last.Row + 1)
            {
                AppendContinuationPoints(
                    points,
                    path.MergeTargetPath,
                    path.MergeTarget.Row,
                    visitedPaths);
                return;
            }

            AddPoint(points, GetBoundaryTick(last.Row + 1), last.Lane, last.Width);
        }

        private static int GetBoundaryTick(int row)
        {
            return checked(row * FittingTick);
        }

        private static ImageSlideTimedPoint EvaluatePoint(List<ImageSlideTimedPoint> points, int tick)
        {
            if (tick <= points[0].Tick) return points[0];
            for (int index = 1; index < points.Count; index++)
            {
                if (tick > points[index].Tick) continue;
                var previous = points[index - 1];
                var current = points[index];
                if (current.Tick == previous.Tick) return current;
                double rate = (tick - previous.Tick) / (double)(current.Tick - previous.Tick);
                int lane = (int)Math.Round(
                    previous.Lane + (current.Lane - previous.Lane) * rate,
                    MidpointRounding.AwayFromZero);
                int width = (int)Math.Round(
                    previous.Width + (current.Width - previous.Width) * rate,
                    MidpointRounding.AwayFromZero);
                return new ImageSlideTimedPoint(tick, lane, width);
            }
            return points[points.Count - 1];
        }

        private static void AddPoint(List<ImageSlideTimedPoint> points, int tick, int lane, int width)
        {
            if (points.Count > 0 && points[points.Count - 1].Tick == tick)
            {
                points[points.Count - 1] = new ImageSlideTimedPoint(tick, lane, width);
                return;
            }
            points.Add(new ImageSlideTimedPoint(tick, lane, width));
        }

        private static List<ImageSlideTimedPoint> RemoveRedundantPoints(List<ImageSlideTimedPoint> points)
        {
            if (points.Count < 3) return points;

            var result = new List<ImageSlideTimedPoint> { points[0] };
            for (int index = 1; index < points.Count - 1; index++)
            {
                if (points[index - 1].Lane == points[index].Lane
                    && points[index].Lane == points[index + 1].Lane
                    && points[index - 1].Width == points[index].Width
                    && points[index].Width == points[index + 1].Width)
                {
                    continue;
                }
                result.Add(points[index]);
            }
            result.Add(points[points.Count - 1]);
            return result;
        }
    }

    internal sealed class ImageSlidePath
    {
        public List<ImageSlideAssignment> Assignments { get; private set; }
        public ImageSlidePath Donor { get; set; }
        public ImageSlideAssignment MergeTarget { get; set; }
        public ImageSlidePath MergeTargetPath { get; set; }
        public int SupportLane { get; private set; }
        public int SupportWidth { get; private set; }

        public bool UsesAuxiliary
        {
            get
            {
                if (Assignments[0].Row > 0) return true;
                return Assignments.Zip(Assignments.Skip(1), (previous, current) => current.Row - previous.Row)
                    .Any(gap => gap > 1);
            }
        }

        public ImageSlidePath(int supportLane, int supportWidth)
        {
            SupportLane = supportLane;
            SupportWidth = supportWidth;
            Assignments = new List<ImageSlideAssignment>();
        }

        public ImageSlideAssignment GetLastAssignment()
        {
            return Assignments[Assignments.Count - 1];
        }
    }

    internal sealed class ImageSlideMatch
    {
        public ImageSlidePath Path { get; private set; }
        public ImageSlideAssignment Assignment { get; private set; }

        public ImageSlideMatch(ImageSlidePath path, ImageSlideAssignment assignment)
        {
            Path = path;
            Assignment = assignment;
        }
    }

    internal sealed class ImageSlideSegment
    {
        public int AnchorLane { get; private set; }
        public int Lane { get; set; }
        public int Width { get; set; }
        public int SourceLane { get; private set; }
        public int SourceWidth { get; private set; }

        public ImageSlideSegment(
            int anchorLane,
            int lane,
            int width,
            int sourceLane,
            int sourceWidth)
        {
            AnchorLane = anchorLane;
            Lane = lane;
            Width = width;
            SourceLane = sourceLane;
            SourceWidth = sourceWidth;
        }
    }

    internal sealed class ImageSlideAssignment
    {
        public int Row { get; private set; }
        public int AnchorLane { get; private set; }
        public int Lane { get; private set; }
        public int Width { get; private set; }
        public int SourceLane { get; private set; }
        public int SourceWidth { get; private set; }

        public ImageSlideAssignment(int row, ImageSlideSegment segment)
        {
            Row = row;
            AnchorLane = segment.AnchorLane;
            Lane = segment.Lane;
            Width = segment.Width;
            SourceLane = segment.SourceLane;
            SourceWidth = segment.SourceWidth;
        }
    }

    internal struct ImageSlideTimedPoint
    {
        public int Tick { get; private set; }
        public int Lane { get; private set; }
        public int Width { get; private set; }

        public ImageSlideTimedPoint(int tick, int lane, int width)
        {
            Tick = tick;
            Lane = lane;
            Width = width;
        }
    }

    internal sealed class BinaryImagePreview : UserControl
    {
        private const float CellHeightRatio = 0.4F;
        private bool[,] cells;

        public event EventHandler CellsChanged;

        public bool[,] Cells
        {
            get { return cells; }
            set
            {
                cells = value;
                Invalidate();
            }
        }

        public BinaryImagePreview()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(242, 243, 245);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || cells == null) return;

            RectangleF gridBounds;
            float cellWidth;
            float cellHeight;
            if (!TryGetGridBounds(out gridBounds, out cellWidth, out cellHeight) || !gridBounds.Contains(e.Location)) return;

            int column = (int)((e.X - gridBounds.Left) / cellWidth);
            int row = (int)((e.Y - gridBounds.Top) / cellHeight);
            if (row < 0 || row >= cells.GetLength(0) || column < 0 || column >= cells.GetLength(1)) return;

            cells[row, column] = !cells[row, column];
            Invalidate();
            var handler = CellsChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(BackColor);

            if (cells == null)
            {
                TextRenderer.DrawText(
                    e.Graphics,
                    "请选择图片",
                    Font,
                    ClientRectangle,
                    SystemColors.GrayText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                return;
            }

            int rows = cells.GetLength(0);
            int columns = cells.GetLength(1);
            RectangleF gridBounds;
            float cellWidth;
            float cellHeight;
            if (!TryGetGridBounds(out gridBounds, out cellWidth, out cellHeight)) return;
            float width = gridBounds.Width;
            float height = gridBounds.Height;
            float left = gridBounds.Left;
            float top = gridBounds.Top;

            using (var whiteBrush = new SolidBrush(Color.White))
            using (var blackBrush = new SolidBrush(Color.FromArgb(30, 34, 40)))
            using (var borderPen = new Pen(Color.FromArgb(120, 124, 130)))
            {
                e.Graphics.FillRectangle(whiteBrush, left, top, width, height);
                for (int row = 0; row < rows; row++)
                {
                    for (int column = 0; column < columns; column++)
                    {
                        if (!cells[row, column]) continue;
                        e.Graphics.FillRectangle(
                            blackBrush,
                            left + column * cellWidth,
                            top + row * cellHeight,
                            cellWidth + 0.25F,
                            cellHeight + 0.25F);
                    }
                }
                e.Graphics.DrawRectangle(borderPen, left, top, width, height);

                if (cellWidth >= 6F && cellHeight >= 3F)
                {
                    using (var gridPen = new Pen(Color.FromArgb(45, 90, 94, 100)))
                    {
                        for (int column = 1; column < columns; column++)
                        {
                            float x = left + column * cellWidth;
                            e.Graphics.DrawLine(gridPen, x, top, x, top + height);
                        }
                        for (int row = 1; row < rows; row++)
                        {
                            float y = top + row * cellHeight;
                            e.Graphics.DrawLine(gridPen, left, y, left + width, y);
                        }
                    }
                }
            }
        }

        private bool TryGetGridBounds(out RectangleF bounds, out float cellWidth, out float cellHeight)
        {
            bounds = RectangleF.Empty;
            cellWidth = 0F;
            cellHeight = 0F;
            if (cells == null) return false;

            int rows = cells.GetLength(0);
            int columns = cells.GetLength(1);
            var available = Rectangle.Inflate(ClientRectangle, -18, -18);
            if (available.Width <= 0 || available.Height <= 0) return false;

            cellWidth = Math.Min(
                available.Width / (float)columns,
                available.Height / (rows * CellHeightRatio));
            cellHeight = cellWidth * CellHeightRatio;
            float width = columns * cellWidth;
            float height = rows * cellHeight;
            bounds = new RectangleF(
                available.Left + (available.Width - width) / 2F,
                available.Top + (available.Height - height) / 2F,
                width,
                height);
            return cellWidth > 0F && cellHeight > 0F;
        }
    }
}
