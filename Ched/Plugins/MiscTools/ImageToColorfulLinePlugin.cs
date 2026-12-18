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
    /// <summary>
    /// 图片/文字转彩色线：把图片、字体文字或空白画布上手绘的点阵画成彩色线（Slide 的 Colorful 变体，纯装饰，不影响判定）。
    /// <list type="bullet">
    /// <item>描边：沿黑格区域的边界画线（推荐，线条少、字形清楚）。</item>
    /// <item>填充：每列每段连续黑格画一条竖线。</item>
    /// </list>
    /// 彩色线只能随时间向前，所以边界被拆成若干段“时间单调”的折线，每段一条彩色线；横向的边用 1 tick 的斜线表示。
    /// 线的位置取到半 lane（宽度 1 时中心在 x.5，宽度 2 时中心在整数 lane）。
    /// </summary>
    public sealed class ImageToColorfulLinePlugin : IScorePlugin
    {
        public string DisplayName => "图片/文字转彩色线";

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            var scoreArgs = args as ScorePluginArgs;
            int startTick = scoreArgs != null
                ? Math.Max(0, scoreArgs.CurrentTick)
                : Math.Max(0, Math.Min(range.StartTick, range.StartTick + range.Duration));
            int selectedDuration = Math.Abs(range.Duration);

            // 有选区时，画在选区的横向范围内；否则铺满 0〜24
            int totalWidth = range.SelectedLanesCount > 0 ? range.SelectedLanesCount : Constants.LanesCount;
            int startLane = range.SelectedLanesCount > 0 ? range.StartLaneIndex : 0;

            using (var form = new ImageGridForm(
                ImageGridOutput.ColorfulLine,
                startTick,
                startLane,
                ImageGridForm.DefaultColorfulColumns,
                selectedDuration,
                totalWidth))
            {
                if (form.ShowDialog() != DialogResult.OK) return;

                var slides = ColorfulLineConverter.CreateSlides(
                    form.BinaryCells,
                    form.Outline,
                    form.StartTick,
                    form.TickPerRow,
                    form.StartLane,
                    form.TotalWidth,
                    form.ColorId,
                    form.Brightness);

                score.Notes.Slides.AddRange(slides);
                args.UpdateScore(score);

                MessageBox.Show(
                    string.Format("已生成 {0} 条彩色线。", slides.Count),
                    DisplayName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }
    }

    /// <summary>图片转换对话框的输出类型。</summary>
    internal enum ImageGridOutput
    {
        /// <summary>图片/文字转彩色线。</summary>
        ColorfulLine,
        /// <summary>图片/文字转子弹：一个黑格 = 一颗子弹。</summary>
        Bullet
    }

    /// <summary>图片/文字转点阵的对话框，彩色线与子弹两个插件共用。</summary>
    internal sealed class ImageGridForm : Form
    {
        /// <summary>「每格 Tick」的默认值。</summary>
        public const int DefaultTickPerRow = 40;
        /// <summary>彩色线模式默认的横向份数（48 份铺满 24 lane = 每格半 lane）。</summary>
        public const int DefaultColorfulColumns = 48;

        private readonly ImageGridOutput output;
        private readonly NumericUpDown tickPerRowBox;
        private readonly ComboBox variantBox;
        private readonly NumericUpDown speedBox;
        private readonly CheckBox largeBox;
        private readonly ComboBox columnBox;
        private readonly NumericUpDown rowBox;
        private readonly NumericUpDown totalWidthBox;
        private readonly ComboBox colorBox;
        private readonly NumericUpDown brightnessBox;
        private readonly ComboBox styleBox;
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
        /// <summary>空白画布模式：网格不来自图片/字体，由用户点击格子绘制。</summary>
        private bool blankCanvas;

        public bool[,] BinaryCells { get { return binaryCells; } }
        /// <summary>彩色线：点阵铺开的总宽度（lane）。</summary>
        public int TotalWidth { get { return Decimal.ToInt32(totalWidthBox.Value); } }
        public int ColorId { get { return Math.Max(0, colorBox.SelectedIndex); } }
        public int Brightness { get { return Decimal.ToInt32(brightnessBox.Value); } }
        /// <summary>彩色线：true = 描边，false = 竖线填充。</summary>
        public bool Outline { get { return styleBox.SelectedIndex != 1; } }
        public int StartTick { get { return Decimal.ToInt32(startTickBox.Value); } }
        public int StartLane { get { return Decimal.ToInt32(startLaneBox.Value); } }
        public int TickPerRow { get { return Decimal.ToInt32(tickPerRowBox.Value); } }
        public BulletVariant BulletVariant { get { return BulletVariants.All[Math.Max(0, variantBox.SelectedIndex)]; } }
        public decimal BulletSpeed { get { return speedBox.Value; } }
        public BulletSize BulletSize { get { return largeBox.Checked ? BulletSize.Large : BulletSize.Normal; } }

        public ImageGridForm(
            ImageGridOutput output,
            int startTick,
            int startLane,
            int columns,
            int selectedDuration,
            int totalWidth = 24)
        {
            this.output = output;
            bool bulletMode = output == ImageGridOutput.Bullet;
            Text = bulletMode ? "图片/文字转子弹" : "图片/文字转彩色线";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(920, 720);
            MinimumSize = new Size(740, 640);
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
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 140F));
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

            var blankButton = new Button
            {
                Text = "空白画布（点击格子绘制）",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 4)
            };
            blankButton.Click += BlankButton_Click;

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
                RowCount = 4,
                Margin = new Padding(0)
            };
            sourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            sourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            sourcePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            sourcePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            sourcePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 35F));
            sourcePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            sourcePanel.Controls.Add(openButton, 0, 0);
            sourcePanel.Controls.Add(openFontButton, 1, 0);
            sourcePanel.Controls.Add(blankButton, 0, 1);
            sourcePanel.SetColumnSpan(blankButton, 2);
            sourcePanel.Controls.Add(fileLabel, 0, 2);
            sourcePanel.SetColumnSpan(fileLabel, 2);
            sourcePanel.Controls.Add(textPanel, 0, 3);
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
            // 子弹模式的列是 lane 边界：25 列 = 边界 0〜24 全覆盖；彩色线模式的列均分「总宽度」
            columnBox.Items.AddRange(bulletMode
                ? new object[] { "25", "24", "16", "12", "8" }
                : new object[] { "48", "36", "24", "16", "12", "8" });
            columnBox.SelectedItem = columns.ToString();
            if (columnBox.SelectedIndex < 0) columnBox.SelectedIndex = 0;

            int initialRows = selectedDuration > 0
                ? Math.Max(1, Math.Min(512, selectedDuration / DefaultTickPerRow))
                : (bulletMode ? 16 : 24);

            rowBox = CreateNumericBox(1, 512, initialRows);
            // 彩色线的横向边用 1 tick 的斜线表示，所以每格至少 2 tick
            tickPerRowBox = CreateNumericBox(bulletMode ? 1 : 2, 1920, DefaultTickPerRow);
            totalWidthBox = CreateNumericBox(1, Constants.LaneExtCount, Math.Max(1, totalWidth));
            colorBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill
            };
            for (int i = 0; i < Core.Ongeki.OngekiColors.Count; i++)
                colorBox.Items.Add(string.Format("{0} {1}", i, Core.Ongeki.OngekiColors.GetName(i)));
            colorBox.SelectedIndex = 0;
            brightnessBox = CreateNumericBox(Core.Ongeki.OngekiColors.MinBrightness, Core.Ongeki.OngekiColors.MaxBrightness,
                Core.Ongeki.OngekiColors.DefaultBrightness);
            styleBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill
            };
            styleBox.Items.AddRange(new object[] { "描边", "竖线填充" });
            styleBox.SelectedIndex = 0;
            variantBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill
            };
            variantBox.Items.AddRange(BulletVariants.All.Select(p => (object)BulletVariants.DisplayName(p)).ToArray());
            variantBox.SelectedIndex = 0;
            speedBox = new NumericUpDown
            {
                Minimum = 0.01m,
                Maximum = Bullet.MaxSpeed,
                DecimalPlaces = 2,
                Increment = 0.1m,
                Value = Bullet.DefaultSpeed,
                Dock = DockStyle.Fill,
                TextAlign = HorizontalAlignment.Right
            };
            largeBox = new CheckBox
            {
                Text = "扩大",
                Dock = DockStyle.Fill
            };
            startTickBox = CreateNumericBox(0, int.MaxValue, startTick);
            startLaneBox = CreateNumericBox(Constants.LaneMin, Constants.LaneMaxExclusive - 1, startLane);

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
            AddSettingRow(settings, "每格 Tick", tickPerRowBox, 30F);
            if (bulletMode)
            {
                AddSettingRow(settings, "子弹样式", variantBox, 30F);
                AddSettingRow(settings, "速度", speedBox, 30F);
                AddSettingRow(settings, "大小", largeBox, 30F);
            }
            else
            {
                AddSettingRow(settings, "总宽度", totalWidthBox, 30F);
                AddSettingRow(settings, "绘制方式", styleBox, 30F);
                AddSettingRow(settings, "颜色", colorBox, 30F);
                AddSettingRow(settings, "亮度", brightnessBox, 30F);
            }
            AddSettingRow(settings, "起始 Tick", startTickBox, 30F);
            AddSettingRow(settings, bulletMode ? "起始边界" : "左端 lane", startLaneBox, 30F);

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
            tickPerRowBox.ValueChanged += OutputSettingChanged;
            totalWidthBox.ValueChanged += TotalWidthChanged;
            styleBox.SelectedIndexChanged += OutputSettingChanged;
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

        private void BlankButton_Click(object sender, EventArgs e)
        {
            blankCanvas = true;
            fontSourceActive = false;
            if (sourceImage != null) sourceImage.Dispose();
            sourceImage = null;
            binaryCells = new bool[RowCount, ColumnCount];
            fileLabel.Text = "空白画布：点击右侧格子绘制";
            fileLabel.ForeColor = SystemColors.ControlText;
            toolTip.SetToolTip(fileLabel, null);
            RefreshConversion();
        }

        /// <summary>改变行列数时保留已画的格子（按左上角对齐）。</summary>
        private static bool[,] ResizeCells(bool[,] cells, int rows, int columns)
        {
            if (cells != null && cells.GetLength(0) == rows && cells.GetLength(1) == columns) return cells;
            var resized = new bool[rows, columns];
            if (cells == null) return resized;
            int copyRows = Math.Min(rows, cells.GetLength(0));
            int copyColumns = Math.Min(columns, cells.GetLength(1));
            for (int row = 0; row < copyRows; row++)
            {
                for (int column = 0; column < copyColumns; column++)
                {
                    resized[row, column] = cells[row, column];
                }
            }
            return resized;
        }

        private void SetSourceImage(Bitmap image, string label, string tooltip)
        {
            blankCanvas = false;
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

        private void TotalWidthChanged(object sender, EventArgs e)
        {
            if (updatingControls) return;
            UpdateLaneBounds();
            UpdateStatus();
        }

        private void UpdateLaneBounds()
        {
            // 子弹：列 = 边界，最右列在 起始 + 列数 - 1；彩色线：点阵铺在 起始〜起始 + 总宽度
            int span = output == ImageGridOutput.Bullet ? ColumnCount : TotalWidth;
            int maximum = Math.Max(Constants.LaneMin, Constants.LaneMaxExclusive - span);
            updatingControls = true;
            try
            {
                startLaneBox.Maximum = maximum;
                if (startLaneBox.Value > maximum) startLaneBox.Value = maximum;
            }
            finally
            {
                updatingControls = false;
            }
        }

        private void RefreshConversion()
        {
            if (blankCanvas)
            {
                binaryCells = ResizeCells(binaryCells, RowCount, ColumnCount);
                preview.Cells = binaryCells;
                UpdateStatus();
                return;
            }

            if (sourceImage == null)
            {
                binaryCells = null;
                preview.Cells = null;
                createButton.Enabled = false;
                statusLabel.Text = "";
                return;
            }

            binaryCells = ImageGridConverter.Binarize(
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

            int occupiedCells = ImageGridConverter.CountOccupiedCells(binaryCells);
            if (output == ImageGridOutput.Bullet)
            {
                statusLabel.Text = string.Format(
                    "{0} x {1} 网格\r\n子弹：{2}\r\n弹幕组：{3}\r\n时长：{4:N0} Tick",
                    ColumnCount,
                    RowCount,
                    occupiedCells,
                    ImageToBulletConverter.CountOccupiedRows(binaryCells),
                    (long)(RowCount - 1) * TickPerRow);
                createButton.Enabled = occupiedCells > 0;
                return;
            }

            int lines = ColorfulLineConverter.BuildChains(binaryCells, Outline).Count;
            statusLabel.Text = string.Format(
                "{0} x {1} 网格（每格 {2:0.##} lane）\r\n黑格：{3}\r\n彩色线：{4}\r\n时长：{5:N0} Tick",
                ColumnCount,
                RowCount,
                TotalWidth / (double)ColumnCount,
                occupiedCells,
                lines,
                (long)RowCount * TickPerRow);
            createButton.Enabled = occupiedCells > 0;
        }

        private void CreateButton_Click(object sender, EventArgs e)
        {
            if (binaryCells == null || ImageGridConverter.CountOccupiedCells(binaryCells) == 0)
            {
                MessageBox.Show(this, "二值化结果中没有可生成的区域。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (output == ImageGridOutput.Bullet)
            {
                long bulletEndTick = (long)StartTick + (long)(RowCount - 1) * TickPerRow;
                if (bulletEndTick > int.MaxValue)
                {
                    MessageBox.Show(this, "生成结果的结束 Tick 超出允许范围。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                int bulletCount = ImageGridConverter.CountOccupiedCells(binaryCells);
                if (bulletCount > ImageToBulletConverter.ConfirmBulletCount)
                {
                    var confirm = MessageBox.Show(
                        this,
                        string.Format("将生成 {0} 颗子弹，是否继续？", bulletCount),
                        Text,
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning);
                    if (confirm != DialogResult.Yes) return;
                }

                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            long endTick = (long)StartTick + (long)RowCount * TickPerRow;
            if (endTick > int.MaxValue)
            {
                MessageBox.Show(this, "生成结果的结束 Tick 超出允许范围。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int lineCount = ColorfulLineConverter.BuildChains(binaryCells, Outline).Count;
            if (lineCount > ColorfulLineConverter.ConfirmLineCount)
            {
                var result = MessageBox.Show(
                    this,
                    string.Format("将生成 {0} 条彩色线，是否继续？", lineCount),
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

    /// <summary>图片 → 布尔点阵（彩色线与子弹两个插件共用）。</summary>
    internal static class ImageGridConverter
    {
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
    }

    /// <summary>
    /// 点阵 → 彩色线（Slide 的 Colorful 变体）。
    /// 点阵坐标：X 为列方向（0〜列数，格子边界为整数），Y 为图像行方向（0〜行数，向下增大 = 时间更早）。
    /// </summary>
    internal static class ColorfulLineConverter
    {
        /// <summary>超过这个条数时生成前要求确认。</summary>
        public const int ConfirmLineCount = 1000;

        /// <summary>要画的折线（点阵坐标），每条沿 Y 单调，对应一条彩色线。</summary>
        public static List<List<PointF>> BuildChains(bool[,] cells, bool outline)
        {
            if (cells == null) throw new ArgumentNullException("cells");
            return outline ? BuildOutlineChains(cells) : BuildFillChains(cells);
        }

        /// <summary>竖线填充：每列每段连续黑格一条竖线，位于格子中央。</summary>
        private static List<List<PointF>> BuildFillChains(bool[,] cells)
        {
            int rows = cells.GetLength(0);
            int columns = cells.GetLength(1);
            var chains = new List<List<PointF>>();
            for (int column = 0; column < columns; column++)
            {
                int row = 0;
                while (row < rows)
                {
                    if (!cells[row, column])
                    {
                        row++;
                        continue;
                    }
                    int start = row;
                    while (row < rows && cells[row, column]) row++;
                    chains.Add(new List<PointF> { new PointF(column + 0.5F, start), new PointF(column + 0.5F, row) });
                }
            }
            return chains;
        }

        /// <summary>
        /// 描边：黑白交界的单位边连成折线（在鞍点——四条边交汇的顶点——断开），
        /// 再按 Y 方向拆成单调段。闭合环从最上方的顶点开始，减少多余的断点。
        /// </summary>
        private static List<List<PointF>> BuildOutlineChains(bool[,] cells)
        {
            int rows = cells.GetLength(0);
            int columns = cells.GetLength(1);
            Func<int, int, bool> black = (r, c) => r >= 0 && r < rows && c >= 0 && c < columns && cells[r, c];
            int stride = columns + 1;

            // 单位边：两端顶点编号（顶点 (x, y) 的编号 = y * stride + x）
            var edges = new List<int[]>();
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x <= columns; x++)
                {
                    if (black(y, x - 1) != black(y, x)) edges.Add(new[] { y * stride + x, (y + 1) * stride + x });
                }
            }
            for (int y = 0; y <= rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    if (black(y - 1, x) != black(y, x)) edges.Add(new[] { y * stride + x, y * stride + x + 1 });
                }
            }

            var adjacency = new Dictionary<int, List<int>>();
            for (int i = 0; i < edges.Count; i++)
            {
                foreach (int vertex in edges[i])
                {
                    List<int> list;
                    if (!adjacency.TryGetValue(vertex, out list))
                    {
                        list = new List<int>();
                        adjacency.Add(vertex, list);
                    }
                    list.Add(i);
                }
            }

            var used = new bool[edges.Count];
            var polylines = new List<List<int>>();
            // 先从鞍点出发走开放折线，再处理剩下的闭合环
            foreach (var pair in adjacency.Where(p => p.Value.Count != 2).OrderBy(p => p.Key).ToList())
            {
                foreach (int edge in pair.Value)
                {
                    if (!used[edge]) polylines.Add(Walk(pair.Key, edge, edges, adjacency, used));
                }
            }
            for (int edge = 0; edge < edges.Count; edge++)
            {
                if (!used[edge]) polylines.Add(Walk(edges[edge][0], edge, edges, adjacency, used));
            }

            var chains = new List<List<PointF>>();
            foreach (var polyline in polylines)
            {
                var points = polyline.Select(v => new PointF(v % stride, v / stride)).ToList();
                if (points.Count > 2 && points[0] == points[points.Count - 1]) points = RotateLoop(points);
                chains.AddRange(SplitMonotone(Simplify(points)));
            }
            return chains;
        }

        private static List<int> Walk(int start, int firstEdge, List<int[]> edges, Dictionary<int, List<int>> adjacency, bool[] used)
        {
            var result = new List<int> { start };
            int current = start;
            int edge = firstEdge;
            while (true)
            {
                used[edge] = true;
                current = edges[edge][0] == current ? edges[edge][1] : edges[edge][0];
                result.Add(current);
                var around = adjacency[current];
                if (around.Count != 2) break;
                int next = around[0] == edge ? around[1] : around[0];
                if (used[next]) break;
                edge = next;
            }
            return result;
        }

        /// <summary>闭合环（首尾相同）改为从最上方（Y 最小，其次 X 最小）的顶点开始。</summary>
        private static List<PointF> RotateLoop(List<PointF> loop)
        {
            var ring = loop.Take(loop.Count - 1).ToList();
            int best = 0;
            for (int i = 1; i < ring.Count; i++)
            {
                if (ring[i].Y < ring[best].Y || (ring[i].Y == ring[best].Y && ring[i].X < ring[best].X)) best = i;
            }
            var rotated = ring.Skip(best).Concat(ring.Take(best)).ToList();
            rotated.Add(rotated[0]);
            return rotated;
        }

        /// <summary>去掉共线的中间点。</summary>
        private static List<PointF> Simplify(List<PointF> points)
        {
            if (points.Count < 3) return points;
            var result = new List<PointF> { points[0] };
            for (int i = 1; i < points.Count - 1; i++)
            {
                var a = result[result.Count - 1];
                var b = points[i];
                var c = points[i + 1];
                bool collinear = (a.X == b.X && b.X == c.X) || (a.Y == b.Y && b.Y == c.Y);
                if (!collinear) result.Add(b);
            }
            result.Add(points[points.Count - 1]);
            return result;
        }

        /// <summary>按 Y 方向拆成单调段：竖边方向反转处断开，横边跟随前一段。</summary>
        private static IEnumerable<List<PointF>> SplitMonotone(List<PointF> points)
        {
            var chain = new List<PointF> { points[0] };
            int direction = 0;
            for (int i = 1; i < points.Count; i++)
            {
                int dy = Math.Sign(points[i].Y - points[i - 1].Y);
                if (dy != 0 && direction != 0 && dy != direction)
                {
                    yield return chain;
                    chain = new List<PointF> { points[i - 1] };
                }
                if (dy != 0) direction = dy;
                chain.Add(points[i]);
            }
            if (chain.Count >= 2) yield return chain;
        }

        public static List<Slide> CreateSlides(
            bool[,] cells,
            bool outline,
            int startTick,
            int tickPerRow,
            int startLane,
            int totalWidth,
            int colorId,
            int brightness)
        {
            if (cells == null) throw new ArgumentNullException("cells");
            if (tickPerRow < 2) throw new ArgumentOutOfRangeException("tickPerRow");

            int rows = cells.GetLength(0);
            double laneScale = totalWidth / (double)cells.GetLength(1);
            var slides = new List<Slide>();
            foreach (var chain in BuildChains(cells, outline))
            {
                // 点阵坐标 → (tick, 半 lane 位置)；图像上方 = 较晚
                var points = chain.Select(p => new TimedPoint(
                    startTick + (int)Math.Round((rows - p.Y) * tickPerRow),
                    RoundHalf(startLane + p.X * laneScale))).ToList();
                if (points[0].Tick > points[points.Count - 1].Tick) points.Reverse();

                // 横向的边（同一 tick）改成 1 tick 的斜线；位置也相同的重复点去掉
                var timed = new List<TimedPoint>();
                foreach (var point in points)
                {
                    if (timed.Count > 0)
                    {
                        var last = timed[timed.Count - 1];
                        if (point.Tick <= last.Tick)
                        {
                            if (point.Position == last.Position) continue;
                            timed.Add(new TimedPoint(last.Tick + 1, point.Position));
                            continue;
                        }
                    }
                    timed.Add(point);
                }
                if (timed.Count < 2) continue;
                slides.Add(CreateSlide(timed, colorId, brightness));
            }
            return slides;
        }

        private static Slide CreateSlide(List<TimedPoint> points, int colorId, int brightness)
        {
            int startLane, startWidth;
            ToLane(points[0].Position, out startLane, out startWidth);
            var slide = new Slide
            {
                StartTick = points[0].Tick,
                Variant = SlideVariant.Colorful,
                ColorfulColorId = colorId,
                ColorfulBrightness = brightness
            };
            slide.SetPosition(startLane, startWidth);
            for (int i = 1; i < points.Count; i++)
            {
                int lane, width;
                ToLane(points[i].Position, out lane, out width);
                var step = new Slide.StepTap(slide)
                {
                    TickOffset = points[i].Tick - points[0].Tick,
                    IsVisible = i == points.Count - 1
                };
                step.SetPosition(lane - startLane, width - startWidth);
                slide.StepNotes.Add(step);
            }
            return slide;
        }

        /// <summary>取到半 lane，并留在 Slide 允许的范围内。</summary>
        private static double RoundHalf(double position)
        {
            double rounded = Math.Round(position * 2, MidpointRounding.AwayFromZero) / 2;
            return Math.Max(Constants.LaneMin + 0.5, Math.Min(Constants.LaneMaxExclusive - 0.5, rounded));
        }

        /// <summary>彩色线的位置是 Slide 的水平中心：整数位置用宽度 2，半 lane 位置用宽度 1。</summary>
        private static void ToLane(double position, out int lane, out int width)
        {
            int twice = (int)Math.Round(position * 2);
            if (twice % 2 == 0)
            {
                lane = twice / 2 - 1;
                width = 2;
            }
            else
            {
                lane = (int)Math.Floor(position);
                width = 1;
            }
        }

        private struct TimedPoint
        {
            public readonly int Tick;
            public readonly double Position;

            public TimedPoint(int tick, double position)
            {
                Tick = tick;
                Position = position;
            }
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
