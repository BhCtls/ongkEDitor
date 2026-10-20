using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ched.Core;
using Ched.Core.Notes;

namespace Ched.Plugins
{
    /// <summary>
    /// Note 属性编辑器表单。
    /// 按类别分 Tab 页显示 ExTap、Air、AirSlide（含 AirSlideNote）、Crush（含 CrushLane）。
    /// </summary>
    public class NotePropertyForm : Form
    {
        private TabControl tabControl;
        private DataGridView dgvExTap;
        private DataGridView dgvAir;
        private DataGridView dgvAirAction;
        private DataGridView dgvAirSlide;
        private DataGridView dgvCrush;
        private DataGridView dgvSlide;
        private DataGridView dgvSla;
        private Button okButton;
        private Button cancelButton;
        private Label summaryLabel;
        private Score score;
        private int selMinTick, selMaxTick, selLaneStart, selLaneEnd;

        // 颜色列表
        private static readonly string[] ColorNames = new string[]
        {
            "Normal", "Red", "Orange", "Yellow", "Grass", "Green",
            "Sky", "Sky blue", "Cobalt blue", "Blue",
            "Violet", "Purple", "Pink", "White", "Black", "Transparent"
        };

        // 数据存储
        private List<NoteRow> extapRows = new List<NoteRow>();
        private List<NoteRow> airRows = new List<NoteRow>();
        private List<NoteRow> airactionRows = new List<NoteRow>();
        private List<NoteRow> airslideRows = new List<NoteRow>();
        private List<NoteRow> crushRows = new List<NoteRow>();
        private List<NoteRow> slideRows = new List<NoteRow>();
        private List<NoteRow> slaRows = new List<NoteRow>();

        public NotePropertyForm(Score score, int selMinTick, int selMaxTick, int selLaneStart, int selLaneEnd)
        {
            this.score = score;
            this.selMinTick = selMinTick;
            this.selMaxTick = selMaxTick;
            this.selLaneStart = selLaneStart;
            this.selLaneEnd = selLaneEnd;
            InitializeComponent();
            LoadNotes();
        }

        private const int HeaderHeight = 58;
        private static readonly Color HeaderBackColor = Color.FromArgb(248, 250, 252);
        private static readonly Color EditableBackColor = Color.FromArgb(255, 252, 224);
        private static readonly Color ReadOnlyBackColor = Color.FromArgb(242, 244, 247);
        private static readonly Color ChildRowBackColor = Color.FromArgb(232, 240, 248);
        private static readonly Color AirSlideStartRowBackColor = Color.FromArgb(240, 248, 244);
        private static readonly Color AirSlideRelayRowBackColor = Color.FromArgb(232, 240, 248);

        // Ctrl+Z 单级撤销快照
        private Dictionary<NoteRow, Snapshot> undoSnapshot;

        /// <summary>
        /// 撤销快照：保存单个 NoteRow 的编辑前状态。
        /// </summary>
        private struct Snapshot
        {
            public int Tick, Lane, Width, Height;
            public int EndTick, EndLane, EndWidth, EndHeight;
            public string ExTapType, AirV, AirH, ColorStr;
            public bool Visible, IsFitCurve, IsExStart;
            public string SlideVariantStr;
            public int QuantizeTick;
            public int Channel;
        }

        private void CaptureSnapshot()
        {
            undoSnapshot = new Dictionary<NoteRow, Snapshot>();
            foreach (var rows in new[] { extapRows, airRows, airactionRows, airslideRows, crushRows, slideRows, slaRows })
                foreach (var r in rows)
                    undoSnapshot[r] = Snap(r);
        }

        private static Snapshot Snap(NoteRow r) => new Snapshot
        {
            Tick = r.Tick, Lane = r.Lane, Width = r.Width, Height = r.Height,
            EndTick = r.EndTick, EndLane = r.EndLane, EndWidth = r.EndWidth, EndHeight = r.EndHeight,
            ExTapType = r.ExTapType, AirV = r.AirV, AirH = r.AirH, ColorStr = r.ColorStr,
            Visible = r.Visible, IsFitCurve = r.IsFitCurve, IsExStart = r.IsExStart, SlideVariantStr = r.SlideVariantStr,
            QuantizeTick = r.QuantizeTick, Channel = r.Channel
        };  

        private void RestoreFromSnapshot()
        {
            if (undoSnapshot == null) return;
            foreach (var kv in undoSnapshot)
                Restore(kv.Key, kv.Value);
            undoSnapshot = null;
            RefillAllGrids();
        }

        private static void Restore(NoteRow r, Snapshot s)
        {
            r.Tick = s.Tick; r.Lane = s.Lane; r.Width = s.Width; r.Height = s.Height;
            r.EndTick = s.EndTick; r.EndLane = s.EndLane; r.EndWidth = s.EndWidth; r.EndHeight = s.EndHeight;
            r.ExTapType = s.ExTapType; r.AirV = s.AirV; r.AirH = s.AirH; r.ColorStr = s.ColorStr;
            r.Visible = s.Visible; r.IsFitCurve = s.IsFitCurve; r.IsExStart = s.IsExStart; r.SlideVariantStr = s.SlideVariantStr;
            r.QuantizeTick = s.QuantizeTick; r.Channel = s.Channel;
        }

        private void RefillAllGrids()
        {
            FillExTapGrid();
            FillAirGrid();
            FillAirActionGrid();
            FillAirSlideGrid();
            FillCrushGrid();
            FillSlideGrid();
            FillSlaGrid();
        }

        /// <summary>
        /// 键盘快捷键：Ctrl+S 保存 / Ctrl+Z 撤销 / Escape 取消。
        /// </summary>
        private void Form_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.S)
            {
                e.SuppressKeyPress = true;
                SaveChanges();
            }
            else if (e.Control && e.KeyCode == Keys.Z)
            {
                e.SuppressKeyPress = true;
                RestoreFromSnapshot();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            }
        }

        private void InitializeComponent()
        {
            EditorDialogUi.ConfigureFixedDialog(
                this,
                "Note Property Manager",
                new Size(450, 550),
                new Size(450, 300));
            this.KeyDown += Form_KeyDown;

            tabControl = new TabControl
            {
                Dock = DockStyle.Fill
            };

            // ===== Tab 1: ExTap =====
            dgvExTap = CreateDataGridView();
            AddColumn(dgvExTap, "Tick", "Tick", 4, true);
            AddColumn(dgvExTap, "Lane", "Lane", 4, true);
            AddColumn(dgvExTap, "Width", "Width", 4, true);
            AddColumn(dgvExTap, "ExTapType", "ExTapType", 25, false);
            SetupComboBoxForGrid(dgvExTap, "ExTapType", "ExTapType", 25, Enum.GetNames(typeof(ExTapType)));
            ApplyGridStyle(dgvExTap);
            tabControl.TabPages.Add(CreateTabPage("ExTap", dgvExTap));

            // ===== Tab 2: Air =====
            dgvAir = CreateDataGridView();
            AddColumn(dgvAir, "Tick", "Tick", 4, true);
            AddColumn(dgvAir, "Lane", "Lane", 4, true);
            AddColumn(dgvAir, "Width", "Width", 4, true);
            AddColumn(dgvAir, "AirColor", "Color", 22, false);
            SetupComboBoxForGrid(dgvAir, "AirColor", "Color", 22, ColorNames);
            ApplyGridStyle(dgvAir);
            tabControl.TabPages.Add(CreateTabPage("Air", dgvAir));

            // ===== Tab 3: AirAction =====
            dgvAirAction = CreateDataGridView();
            AddColumn(dgvAirAction, "Tick", "Tick", 4, true);
            AddColumn(dgvAirAction, "Lane", "Lane", 4, true);
            AddColumn(dgvAirAction, "Width", "Width", 4, true);
            AddColumn(dgvAirAction, "Duration", "Duration", 15, true);
            AddColumn(dgvAirAction, "IsExStart", "ExStart", 12, false);
            ApplyGridStyle(dgvAirAction);
            tabControl.TabPages.Add(CreateTabPage("AirAction", dgvAirAction));

            // ===== Tab 3: AirSlide (+ children) =====
            dgvAirSlide = CreateDataGridView();
            AddColumn(dgvAirSlide, "Tick", "Tick", 4, true);
            AddColumn(dgvAirSlide, "Lane", "Lane", 4, true);
            AddColumn(dgvAirSlide, "Width", "Width", 4, true);
            AddColumn(dgvAirSlide, "Height", "Height", 10, false);
            AddColumn(dgvAirSlide, "Color", "Color", 12, false);
            SetupComboBoxForGrid(dgvAirSlide, "Color", "Color", 12, ColorNames);
            AddColumn(dgvAirSlide, "Visible", "Visible", 8, false);
            ApplyGridStyle(dgvAirSlide);
            tabControl.TabPages.Add(CreateTabPage("AirSlide", dgvAirSlide));

            // ===== Tab 4: Crush (+ children) =====
            dgvCrush = CreateDataGridView();
            AddColumn(dgvCrush, "Tick", "Tick", 4, true);
            AddColumn(dgvCrush, "Lane", "Lane", 4, true);
            AddColumn(dgvCrush, "Width", "Width", 4, true);
            AddColumn(dgvCrush, "Height", "Height", 7, false);
            AddColumn(dgvCrush, "EndTick", "EndTick", 8, false);
            AddColumn(dgvCrush, "EndLane", "EndLane", 6, false);
            AddColumn(dgvCrush, "EndWidth", "EndWidth", 6, false);
            AddColumn(dgvCrush, "EndHeight", "EndHeight", 7, false);
            AddColumn(dgvCrush, "Color", "Color", 10, false);
            SetupComboBoxForGrid(dgvCrush, "Color", "Color", 10, ColorNames);
            AddColumn(dgvCrush, "QuantizeTick", "QuantTick", 8, false);
            ApplyGridStyle(dgvCrush);
            tabControl.TabPages.Add(CreateTabPage("Crush", dgvCrush));

            // ===== Tab 5: Slide =====
            dgvSlide = CreateDataGridView();
            AddColumn(dgvSlide, "Tick", "Tick", 4, true);
            AddColumn(dgvSlide, "Lane", "Lane", 4, true);
            AddColumn(dgvSlide, "Width", "Width", 4, true);
            AddColumn(dgvSlide, "IsExStart", "ExStart", 12, false);
            AddColumn(dgvSlide, "CenterlineColor", "Color", 15, false);
            SetupComboBoxForGrid(dgvSlide, "CenterlineColor", "Color", 15, ColorNames);
            AddColumn(dgvSlide, "Variant", "Variant", 15, false);
            SetupComboBoxForGrid(dgvSlide, "Variant", "Variant", 15, Enum.GetNames(typeof(SlideVariant)));
            ApplyGridStyle(dgvSlide);
            tabControl.TabPages.Add(CreateTabPage("Slide", dgvSlide));

            // ===== Tab 6: SLA =====
            dgvSla = CreateDataGridView();
            AddColumn(dgvSla, "Tick", "Tick", 4, true);
            AddColumn(dgvSla, "Lane", "Lane", 4, true);
            AddColumn(dgvSla, "Width", "Width", 4, true);
            AddColumn(dgvSla, "EndTick", "EndTick", 12, false);
            AddColumn(dgvSla, "Channel", "Channel", 12, false);
            SetupComboBoxForGrid(dgvSla, "Channel", "Channel", 12, new string[] { "0","1","2","3","4","5","6","7","8","9","10","11","12","13","14" });
            ApplyGridStyle(dgvSla);
            tabControl.TabPages.Add(CreateTabPage("SLA", dgvSla));

            // ===== 按钮 =====
            okButton = EditorDialogUi.CreateDialogButton("OK");
            okButton.Click += OkButton_Click;

            cancelButton = EditorDialogUi.CreateDialogButton("Cancel");
            var bottomPanel = EditorDialogUi.CreateAcceptCancelButtonPanel(this, okButton, cancelButton);

            summaryLabel = new Label
            {
                Text = "Drag / Shift+Click to multi-select, then edit one cell — or right-click.",
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(4, 19, 0, 0)
            };
            bottomPanel.Controls.Add(summaryLabel);

            this.Controls.Add(tabControl);
            this.Controls.Add(bottomPanel);
        }

        // ===== 批量编辑 =====

        /// <summary>批量写入期间置位，避免 CellValueChanged 递归触发。</summary>
        private bool isBatchApplying;

        /// <summary>以 True/False 文本保存的列名。</summary>
        private static readonly HashSet<string> BooleanColumnNames =
            new HashSet<string> { "IsExStart", "Visible" };

        /// <summary>
        /// 为表格挂接批量编辑：多选后修改其中一个单元格，其余选中行跟随；
        /// 右键则按所在列弹出批量操作菜单。
        /// </summary>
        private void AttachBatchEditing(DataGridView dgv)
        {
            // ComboBox 选中后立即提交，保证 CellValueChanged 在选区仍然有效时触发
            dgv.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (dgv.IsCurrentCellDirty && dgv.CurrentCell is DataGridViewComboBoxCell)
                    dgv.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            dgv.CellValueChanged += Grid_CellValueChanged;
            dgv.CellClick += Grid_CellClick;
            dgv.MouseDown += Grid_MouseDown;
            // 无效值（例如不在候选表内的下拉值）静默忽略，不弹出异常对话框
            dgv.DataError += (s, e) => { e.ThrowException = false; e.Cancel = true; };
        }

        /// <summary>
        /// 修改一个单元格后，把新值同步到该列所有被选中的行。
        /// </summary>
        private void Grid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (isBatchApplying) return;
            if (!(sender is DataGridView dgv)) return;
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (dgv.Columns[e.ColumnIndex].ReadOnly) return;

            var targets = GetTargetRowIndexes(dgv, e.ColumnIndex, e.RowIndex);
            if (targets.Count <= 1) return;

            ApplyBatchValue(dgv, e.ColumnIndex, targets, dgv.Rows[e.RowIndex].Cells[e.ColumnIndex].Value);
        }

        /// <summary>
        /// 单击下拉列时直接展开候选表（补回 EditOnEnter 的手感）。
        /// 按住修饰键或已有多选时不介入，以免打断选区的构建。
        /// </summary>
        private void Grid_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (!(sender is DataGridView dgv)) return;
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (Control.ModifierKeys != Keys.None) return;
            if (dgv.SelectedCells.Count > 1) return;

            var column = dgv.Columns[e.ColumnIndex];
            if (column.ReadOnly || !(column is DataGridViewComboBoxColumn)) return;
            if (dgv.Rows[e.RowIndex].Cells[e.ColumnIndex].ReadOnly) return;

            dgv.BeginEdit(true);
            if (dgv.EditingControl is ComboBox editingCombo) editingCombo.DroppedDown = true;
        }

        /// <summary>
        /// 右键：选区外的单元格先折叠选中，然后弹出批量操作菜单。
        /// </summary>
        private void Grid_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            if (!(sender is DataGridView dgv)) return;

            var hit = dgv.HitTest(e.X, e.Y);
            if (hit.Type != DataGridViewHitTestType.Cell || hit.RowIndex < 0 || hit.ColumnIndex < 0) return;

            CommitGridEdit(dgv);
            var clicked = dgv.Rows[hit.RowIndex].Cells[hit.ColumnIndex];
            if (!clicked.Selected) dgv.CurrentCell = clicked;

            // 目标行在此刻确定，之后的选区变化不影响菜单项的行为
            var targets = GetTargetRowIndexes(dgv, hit.ColumnIndex, hit.RowIndex);
            BuildBatchMenu(dgv, hit.ColumnIndex, targets).Show(dgv, e.Location);
        }

        /// <summary>
        /// 收集指定列中被选中的行号（含右键锚点行）。
        /// </summary>
        private static List<int> GetTargetRowIndexes(DataGridView dgv, int columnIndex, int anchorRowIndex)
        {
            var indexes = new SortedSet<int>();
            foreach (DataGridViewCell cell in dgv.SelectedCells)
                if (cell.ColumnIndex == columnIndex) indexes.Add(cell.RowIndex);
            foreach (DataGridViewRow row in dgv.SelectedRows)
                indexes.Add(row.Index);
            if (anchorRowIndex >= 0) indexes.Add(anchorRowIndex);
            return indexes.ToList();
        }

        /// <summary>
        /// 按列类型（下拉 / 布尔 / 数值）构建右键批量操作菜单。
        /// </summary>
        private ContextMenuStrip BuildBatchMenu(DataGridView dgv, int columnIndex, List<int> targets)
        {
            var column = dgv.Columns[columnIndex];
            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem($"{column.HeaderText} — {targets.Count} row(s)") { Enabled = false });
            menu.Items.Add(new ToolStripSeparator());

            if (column.ReadOnly)
            {
                menu.Items.Add(new ToolStripMenuItem("Read-only column") { Enabled = false });
            }
            else if (column is DataGridViewComboBoxColumn combo)
            {
                var setItem = new ToolStripMenuItem("Set all to");
                foreach (string candidate in EnumerateComboValues(combo))
                {
                    string value = candidate;
                    setItem.DropDownItems.Add(new ToolStripMenuItem(value, null,
                        (s, e) => ApplyBatchValue(dgv, columnIndex, targets, value)));
                }
                menu.Items.Add(setItem);
            }
            else if (BooleanColumnNames.Contains(column.Name))
            {
                menu.Items.Add(new ToolStripMenuItem("Set all to True", null,
                    (s, e) => ApplyBatchValue(dgv, columnIndex, targets, true)));
                menu.Items.Add(new ToolStripMenuItem("Set all to False", null,
                    (s, e) => ApplyBatchValue(dgv, columnIndex, targets, false)));
                menu.Items.Add(new ToolStripMenuItem("Toggle", null,
                    (s, e) => ApplyBatchCore(dgv, columnIndex, targets, v => !ToBool(v))));
            }
            else
            {
                menu.Items.Add(new ToolStripMenuItem("Set all to value...", null,
                    (s, e) => PromptSetValue(dgv, columnIndex, targets)));
                menu.Items.Add(new ToolStripMenuItem("Add offset...", null,
                    (s, e) => PromptAddOffset(dgv, columnIndex, targets)));
            }

            if (!column.ReadOnly)
            {
                menu.Items.Add(new ToolStripMenuItem("Copy first row's value to all", null,
                    (s, e) => ApplyBatchValue(dgv, columnIndex, targets, dgv.Rows[targets[0]].Cells[columnIndex].Value)));
            }

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Select entire column", null, (s, e) => SelectColumn(dgv, columnIndex)));
            menu.Items.Add(new ToolStripMenuItem("Select all cells", null, (s, e) => dgv.SelectAll()));
            return menu;
        }

        private static IEnumerable<string> EnumerateComboValues(DataGridViewComboBoxColumn column)
        {
            if (column.DataSource is IEnumerable<string> source) return source;
            return column.Items.Cast<object>().Select(o => o?.ToString() ?? "");
        }

        /// <summary>
        /// 弹出输入框，将整数值统一写入目标行。
        /// </summary>
        private void PromptSetValue(DataGridView dgv, int columnIndex, List<int> targets)
        {
            var column = dgv.Columns[columnIndex];
            string initial = dgv.Rows[targets[0]].Cells[columnIndex].Value?.ToString() ?? "";
            if (!EditorDialogUi.TryPromptText(this, "Batch Edit",
                $"Set '{column.HeaderText}' of {targets.Count} row(s) to:", initial, out string input)) return;
            if (!int.TryParse(input, out int value))
            {
                MessageBox.Show("Value must be an integer.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ApplyBatchValue(dgv, columnIndex, targets, value);
        }

        /// <summary>
        /// 弹出输入框，对目标行的当前值统一加上一个增量（可为负）。
        /// </summary>
        private void PromptAddOffset(DataGridView dgv, int columnIndex, List<int> targets)
        {
            var column = dgv.Columns[columnIndex];
            if (!EditorDialogUi.TryPromptText(this, "Batch Edit",
                $"Add offset to '{column.HeaderText}' of {targets.Count} row(s):", "0", out string input)) return;
            if (!int.TryParse(input, out int delta))
            {
                MessageBox.Show("Offset must be an integer.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (delta == 0) return;
            ApplyBatchCore(dgv, columnIndex, targets,
                v => int.TryParse(v?.ToString(), out int current) ? (object)(current + delta) : null);
        }

        private void ApplyBatchValue(DataGridView dgv, int columnIndex, IEnumerable<int> rowIndexes, object value)
        {
            ApplyBatchCore(dgv, columnIndex, rowIndexes, _ => value);
        }

        /// <summary>
        /// 对目标行的指定列逐个求值并写回。selector 返回 null 表示跳过该行。
        /// </summary>
        private void ApplyBatchCore(DataGridView dgv, int columnIndex, IEnumerable<int> rowIndexes, Func<object, object> selector)
        {
            if (dgv.Columns[columnIndex].ReadOnly) return;
            if (undoSnapshot == null) CaptureSnapshot();

            var combo = dgv.Columns[columnIndex] as DataGridViewComboBoxColumn;
            isBatchApplying = true;
            try
            {
                foreach (int rowIndex in rowIndexes)
                {
                    if (rowIndex < 0 || rowIndex >= dgv.Rows.Count) continue;
                    var cell = dgv.Rows[rowIndex].Cells[columnIndex];
                    if (cell.ReadOnly) continue;

                    object newValue = selector(cell.Value);
                    if (newValue == null) continue;
                    if (combo != null && !IsComboValue(combo, newValue)) continue;
                    if (Equals(cell.Value, newValue)) continue;
                    cell.Value = newValue;
                }
            }
            finally
            {
                isBatchApplying = false;
            }
            dgv.InvalidateColumn(columnIndex);
        }

        private static bool IsComboValue(DataGridViewComboBoxColumn column, object value)
        {
            string text = value?.ToString();
            return text != null && EnumerateComboValues(column).Contains(text);
        }

        private static bool ToBool(object value)
        {
            if (value is bool b) return b;
            bool.TryParse(value?.ToString(), out bool result);
            return result;
        }

        private static void SelectColumn(DataGridView dgv, int columnIndex)
        {
            dgv.ClearSelection();
            foreach (DataGridViewRow row in dgv.Rows)
                row.Cells[columnIndex].Selected = true;
        }

        private DataGridView CreateDataGridView()
        {
            var dgv = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToOrderColumns = false,
                ReadOnly = false,
                RowHeadersVisible = false,
                MultiSelect = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                // EditOnEnter 会在鼠标按下时立刻进入编辑，导致拖动无法框选多个单元格，
                // 故改为 EditOnKeystrokeOrF2；下拉列的单击编辑由 Grid_CellClick 补回。
                EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2
            };
            dgv.CellBeginEdit += (s, e) => { if (undoSnapshot == null) CaptureSnapshot(); };
            AttachBatchEditing(dgv);
            return dgv;
        }

        private TabPage CreateTabPage(string title, DataGridView dgv)
        {
            var page = new TabPage(title);
            page.Controls.Add(dgv);
            return page;
        }

        private void AddColumn(DataGridView dgv, string name, string header, int fillWeight, bool readOnly)
        {
            var col = new DataGridViewTextBoxColumn
            {
                HeaderText = header,
                Name = name,
                ReadOnly = readOnly,
                FillWeight = fillWeight
            };
            dgv.Columns.Add(col);
        }

        private void SetupComboBoxForGrid(DataGridView dgv, string columnName, string header, int fillWeight, string[] items)
        {
            var col = dgv.Columns[columnName];
            if (col == null) return;
            int idx = col.Index;
            bool readOnly = col.ReadOnly;
            dgv.Columns.RemoveAt(idx);

            var comboCol = new DataGridViewComboBoxColumn
            {
                HeaderText = header,
                Name = columnName,
                DataSource = items.ToList(),
                FlatStyle = FlatStyle.Flat,
                FillWeight = fillWeight,
                ReadOnly = readOnly
            };
            dgv.Columns.Insert(idx, comboCol);
        }

        private static void ApplyGridStyle(DataGridView dgv)
        {
            dgv.EnableHeadersVisualStyles = false;
            dgv.ColumnHeadersDefaultCellStyle.BackColor = HeaderBackColor;
            dgv.ColumnHeadersDefaultCellStyle.ForeColor = SystemColors.ControlText;

            foreach (DataGridViewColumn column in dgv.Columns)
            {
                column.DefaultCellStyle.BackColor = column.ReadOnly ? ReadOnlyBackColor : EditableBackColor;
                column.DefaultCellStyle.ForeColor = column.ReadOnly ? SystemColors.GrayText : SystemColors.ControlText;
                column.DefaultCellStyle.SelectionBackColor = column.ReadOnly ? SystemColors.ControlDark : SystemColors.Highlight;
                column.DefaultCellStyle.SelectionForeColor = column.ReadOnly ? SystemColors.ControlText : SystemColors.HighlightText;
            }
        }

        private static void ApplyRowBackColor(DataGridViewRow row, Color backColor)
        {
            foreach (DataGridViewCell cell in row.Cells)
            {
                cell.Style.BackColor = backColor;
                cell.Style.ForeColor = SystemColors.ControlText;
                cell.Style.SelectionBackColor = ControlPaint.Dark(backColor);
                cell.Style.SelectionForeColor = SystemColors.ControlText;
            }
        }

        /// <summary>
        /// 判断是否在选区内。
        /// </summary>
        private bool InSelection(int tick, int lane, int width)
        {
            if (tick < selMinTick || tick > selMaxTick) return false;
            int end = lane + width;
            if (end <= selLaneStart || lane >= selLaneEnd) return false;
            return true;
        }

        /// <summary>
        /// 判断长音符（SLA 等有持续时间）是否与选区有重叠。
        /// </summary>
        private bool InSelectionRange(int startTick, int endTick, int lane, int width)
        {
            if (endTick < selMinTick || startTick > selMaxTick) return false;
            int end = lane + width;
            if (end <= selLaneStart || lane >= selLaneEnd) return false;
            return true;
        }

        /// <summary>
        /// 加载数据。
        /// </summary>
        private void LoadNotes()
        {
            // ExTap
            foreach (var note in score.Notes.ExTaps)
            {
                if (!InSelection(note.Tick, note.LaneIndex, note.Width)) continue;
                extapRows.Add(new NoteRow
                {
                    Type = "ExTap",
                    NoteObject = note,
                    Tick = note.Tick,
                    Lane = note.LaneIndex,
                    Width = note.Width,
                    ExTapType = note.ExTapType.ToString()
                });
            }

            // Air
            foreach (var note in score.Notes.Airs)
            {
                if (!InSelection(note.Tick, note.LaneIndex, note.Width)) continue;
                airRows.Add(new NoteRow
                {
                    Type = "Air",
                    NoteObject = note,
                    Tick = note.Tick,
                    Lane = note.LaneIndex,
                    Width = note.Width,
                    AirV = note.VerticalDirection.ToString(),
                    AirH = note.HorizontalDirection.ToString(),
                    ColorStr = note.LaneColorName
                });
            }

            // AirAction
            foreach (var action in score.Notes.AirActions)
            {
                if (action.ParentNote == null) continue;
                if (!InSelection(action.StartTick, action.ParentNote.LaneIndex, action.ParentNote.Width)) continue;
                airactionRows.Add(new NoteRow
                {
                    Type = "AirAction",
                    NoteObject = action,
                    Tick = action.StartTick,
                    Lane = action.ParentNote.LaneIndex,
                    Width = action.ParentNote.Width,
                    EndTick = action.ActionNotes.Count > 0 ? action.GetDuration() : 0,
                    IsExStart = action.IsExStart
                });
            }

            // AirSlide + children
            foreach (var airSlide in score.Notes.AirSlides)
            {
                if (!InSelection(airSlide.StartTick, airSlide.StartLaneIndex, airSlide.StartWidth)) continue;

                var parentRow = new NoteRow
                {
                    Type = "AirSlide",
                    NoteObject = airSlide,
                    Tick = airSlide.StartTick,
                    Lane = airSlide.StartLaneIndex,
                    Width = airSlide.StartWidth,
                    Height = (int)airSlide.StartHeight,
                    IsFitCurve = airSlide.IsFitCurve,
                    ColorStr = airSlide.LaneColorName
                };
                airslideRows.Add(parentRow);

                foreach (var child in airSlide.AirSlideNotes)
                {
                    var childRow = new NoteRow
                    {
                        Type = "  → AirSlideNote",
                        NoteObject = child,
                        Tick = child.Tick,
                        Lane = child.LaneIndex,
                        Width = child.Width,
                        Height = (int)child.Height,
                        Visible = child.Visible,
                        ColorStr = airSlide.LaneColorName
                    };
                    parentRow.ChildRows.Add(childRow);
                    airslideRows.Add(childRow);
                }
            }

            // Crush + children（Crush 始终只有 1 个 CrushLane，折叠为单行显示）
            foreach (var crush in score.Notes.Crushes)
            {
                if (crush.CrushLanes.Count == 0) continue;
                var lane = crush.CrushLanes[0];
                if (!InSelection(lane.StartTick, lane.StartLaneIndex, lane.StartWidth)) continue;

                var parentRow = new NoteRow
                {
                    Type = "Crush",
                    NoteObject = crush,
                    Tick = lane.StartTick,
                    Lane = lane.StartLaneIndex,
                    Width = lane.StartWidth,
                    Height = (int)lane.StartHeight,
                    EndTick = lane.EndTick,
                    EndLane = lane.EndLaneIndex,
                    EndWidth = lane.EndWidth,
                    EndHeight = (int)lane.EndHeight,
                    ColorStr = lane.LaneColorName,
                    QuantizeTick = crush.QuantizeTick
                };
                // 子行不加入 crushRows，仅挂在 ChildRows 供写回
                parentRow.ChildRows.Add(new NoteRow { NoteObject = lane });
                crushRows.Add(parentRow);
            }

            // Slide
            foreach (var slide in score.Notes.Slides)
            {
                if (!InSelection(slide.StartTick, slide.StartLaneIndex, slide.StartWidth)) continue;
                slideRows.Add(new NoteRow
                {
                    Type = "Slide",
                    NoteObject = slide,
                    Tick = slide.StartTick,
                    Lane = slide.StartLaneIndex,
                    Width = slide.StartWidth,
                    IsFitCurve = slide.StepNotes.Any(p => p.IsCurve) || slide.IsFitCurve,
                    IsExStart = slide.IsExStart,
                    ColorStr = slide.CenterlineColorName,
                    SlideVariantStr = slide.Variant.ToString()
                });
            }

            // SLA
            foreach (var sla in score.Notes.Slas)
            {
                if (!InSelectionRange(sla.StartTick, sla.EndTick, sla.LaneIndex, sla.Width)) continue;
                slaRows.Add(new NoteRow
                {
                    Type = "SLA",
                    NoteObject = sla,
                    Tick = sla.StartTick,
                    Lane = sla.LaneIndex,
                    Width = sla.Width,
                    EndTick = sla.EndTick,
                    Channel = sla.Channel,
                    ColorStr = GetSlaChannelDisplayName(sla.Channel)
                });
            }

            // 填充各个表格
            FillExTapGrid();
            FillAirGrid();
            FillAirActionGrid();
            FillAirSlideGrid();
            FillCrushGrid();
            FillSlideGrid();
            FillSlaGrid();
        }

        private void FillExTapGrid()
        {
            dgvExTap.Rows.Clear();
            foreach (var row in extapRows)
            {
                int idx = dgvExTap.Rows.Add(row.Tick, row.Lane, row.Width, row.ExTapType);
                dgvExTap.Rows[idx].Tag = row;
            }
        }

        private void FillAirGrid()
        {
            dgvAir.Rows.Clear();
            foreach (var row in airRows)
            {
                int idx = dgvAir.Rows.Add(row.Tick, row.Lane, row.Width, row.ColorStr);
                dgvAir.Rows[idx].Tag = row;
            }
        }

        private void FillAirActionGrid()
        {
            dgvAirAction.Rows.Clear();
            foreach (var row in airactionRows)
            {
                int idx = dgvAirAction.Rows.Add(row.Tick, row.Lane, row.Width, row.EndTick, row.IsExStart);
                dgvAirAction.Rows[idx].Tag = row;
            }
        }

        private void FillAirSlideGrid()
        {
            dgvAirSlide.Rows.Clear();
            foreach (var row in airslideRows)
            {
                int idx = dgvAirSlide.Rows.Add(
                    row.Tick, row.Lane, row.Width, row.Height,
                    row.ColorStr, row.Visible);
                dgvAirSlide.Rows[idx].Tag = row;
                ApplyRowBackColor(
                    dgvAirSlide.Rows[idx],
                    row.Type.StartsWith("  →") ? AirSlideRelayRowBackColor : AirSlideStartRowBackColor);
            }
        }

        private void FillCrushGrid()
        {
            dgvCrush.Rows.Clear();
            foreach (var row in crushRows)
            {
                int idx = dgvCrush.Rows.Add(
                    row.Tick, row.Lane, row.Width, row.Height,
                    row.EndTick, row.EndLane, row.EndWidth, row.EndHeight,
                    row.ColorStr, row.QuantizeTick);
                dgvCrush.Rows[idx].Tag = row;

                if (row.Type.StartsWith("  →"))
                    dgvCrush.Rows[idx].DefaultCellStyle.BackColor = ChildRowBackColor;
            }
        }

        private void FillSlideGrid()
        {
            dgvSlide.Rows.Clear();
            foreach (var row in slideRows)
            {
                int idx = dgvSlide.Rows.Add(
                    row.Tick, row.Lane, row.Width, row.IsExStart, row.ColorStr, row.SlideVariantStr);
                dgvSlide.Rows[idx].Tag = row;
            }
        }

        private void FillSlaGrid()
        {
            dgvSla.Rows.Clear();
            foreach (var row in slaRows)
            {
                int idx = dgvSla.Rows.Add(
                    row.Tick, row.Lane, row.Width, row.EndTick, row.Channel.ToString());
                dgvSla.Rows[idx].Tag = row;
            }
        }

        /// <summary>
        /// OK 按钮：从各表格读取并写回 score。
        /// </summary>
        private void OkButton_Click(object sender, EventArgs e)
        {
            SaveChanges();
        }

        /// <summary>
        /// 提交网格编辑、读取、写回 score 并关闭表单。
        /// </summary>
        private void SaveChanges()
        {
            // 结束所有编辑 — 需要先 CommitEdit 确保当前单元格的值已写入
            CommitGridEdit(dgvExTap);
            CommitGridEdit(dgvAir);
            CommitGridEdit(dgvAirAction);
            CommitGridEdit(dgvAirSlide);
            CommitGridEdit(dgvCrush);
            CommitGridEdit(dgvSlide);
            CommitGridEdit(dgvSla);

            // 1. 从各表格读取
            ReadExTapGrid();
            ReadAirGrid();
            ReadAirActionGrid();
            ReadAirSlideGrid();
            ReadCrushGrid();
            ReadSlideGrid();
            ReadSlaGrid();

            // 2. 写回 ExTap
            foreach (var row in extapRows)
            {
                if (row.NoteObject is ExTap extap)
                {
                    extap.LaneIndex = row.Lane;
                    extap.Width = row.Width;
                    if (Enum.TryParse<ExTapType>(row.ExTapType, out var et))
                        extap.ExTapType = et;
                }
            }

            // 3. 写回 Air
            foreach (var row in airRows)
            {
                if (row.NoteObject is Air air)
                {
                    if (Enum.TryParse<VerticalAirDirection>(row.AirV, out var v))
                        air.VerticalDirection = v;
                    if (Enum.TryParse<HorizontalAirDirection>(row.AirH, out var h))
                        air.HorizontalDirection = h;
                    if (!string.IsNullOrEmpty(row.ColorStr))
                        LaneColorHelper.SetNoteColor(air, LaneColorHelper.FromDisplayName(row.ColorStr));
                }
            }

            // 4. 写回 AirSlide + children
            foreach (var row in airactionRows)
            {
                if (row.NoteObject is AirAction action)
                {
                    action.IsExStart = row.IsExStart;
                }
            }

            foreach (var parentRow in airslideRows.Where(r => r.Type == "AirSlide"))
            {
                if (parentRow.NoteObject is AirSlide airSlide)
                {
                    airSlide.StartLaneIndex = parentRow.Lane;
                    airSlide.StartWidth = parentRow.Width;
                    airSlide.StartHeight = parentRow.Height;
                    airSlide.IsFitCurve = parentRow.IsFitCurve;
                    if (!string.IsNullOrEmpty(parentRow.ColorStr))
                        LaneColorHelper.SetNoteColor(airSlide, LaneColorHelper.FromDisplayName(parentRow.ColorStr));

                    foreach (var childRow in parentRow.ChildRows)
                    {
                        if (childRow.NoteObject is AirSlideNote note)
                        {
                            note.LaneIndex = childRow.Lane;
                            note.Width = childRow.Width;
                            note.Height = childRow.Height;
                            note.Visible = childRow.Visible;
                        }
                        // 颜色同步到子行的 NoteRow 数据（刷新 UI 显示）
                        childRow.ColorStr = parentRow.ColorStr;
                    }
                }
            }

            // 5. 写回 Slide
            foreach (var row in slideRows)
            {
                if (row.NoteObject is Slide slide)
                {
                    slide.IsExStart = row.IsExStart;
                    slide.CenterlineColorName = row.ColorStr;
                    SlideVariant variant;
                    slide.Variant = Enum.TryParse(row.SlideVariantStr, out variant) ? variant : SlideVariant.Normal;
                }
            }

            // 6. 写回 Crush + children（折叠模式：父行数据写入子行）
            foreach (var row in crushRows.Where(r => r.Type == "Crush"))
            {
                if (row.NoteObject is Crush crush)
                {
                    crush.QuantizeTick = row.QuantizeTick;

                    foreach (var childRow in row.ChildRows)
                    {
                        if (childRow.NoteObject is CrushLane lane)
                        {
                            lane.StartTick = row.Tick;
                            lane.StartLaneIndex = row.Lane;
                            lane.StartWidth = row.Width;
                            lane.StartHeight = row.Height;
                            lane.EndTick = row.EndTick;
                            lane.EndLaneIndex = row.EndLane;
                            lane.EndWidth = row.EndWidth;
                            lane.EndHeight = row.EndHeight;
                            if (!string.IsNullOrEmpty(row.ColorStr))
                                LaneColorHelper.SetNoteColor(lane, LaneColorHelper.FromDisplayName(row.ColorStr));
                        }
                    }
                    crush.RegenerateNotes();
                }
            }

            // 7. 写回 SLA
            foreach (var row in slaRows)
            {
                if (row.NoteObject is SlaNote sla)
                {
                    sla.LaneIndex = row.Lane;
                    sla.Width = row.Width;
                    sla.Duration = row.EndTick - sla.StartTick;
                    if (sla.Duration <= 0) sla.Duration = 1;
                    sla.Channel = row.Channel;
                    row.ColorStr = GetSlaChannelDisplayName(row.Channel);
                }
            }

            this.DialogResult = DialogResult.OK;
        }

        /// <summary>
        /// 从 ExTap DataGridView 读取数据到 extapRows。
        /// </summary>
        private void ReadExTapGrid()
        {
            for (int i = 0; i < dgvExTap.Rows.Count; i++)
            {
                var dgvRow = dgvExTap.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.Tick = GetIntCell(dgvRow, "Tick", i);
                row.Lane = GetIntCell(dgvRow, "Lane", i);
                row.Width = GetIntCell(dgvRow, "Width", i);
                row.ExTapType = GetComboCellValue(dgvRow, "ExTapType");
            }
        }

        /// <summary>
        /// 从 Air DataGridView 读取数据到 airRows。
        /// </summary>
        private void ReadAirGrid()
        {
            for (int i = 0; i < dgvAir.Rows.Count; i++)
            {
                var dgvRow = dgvAir.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.Tick = GetIntCell(dgvRow, "Tick", i);
                row.Lane = GetIntCell(dgvRow, "Lane", i);
                row.Width = GetIntCell(dgvRow, "Width", i);
                row.ColorStr = GetComboCellValue(dgvRow, "AirColor");
            }
        }

        /// <summary>
        /// Reads AirAction DataGridView data into airactionRows.
        /// </summary>
        private void ReadAirActionGrid()
        {
            for (int i = 0; i < dgvAirAction.Rows.Count; i++)
            {
                var dgvRow = dgvAirAction.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.IsExStart = GetBoolCell(dgvRow, "IsExStart");
            }
        }

        /// <summary>
        /// Reads AirSlide DataGridView data into airslideRows.
        /// </summary>
        private void ReadAirSlideGrid()
        {
            for (int i = 0; i < dgvAirSlide.Rows.Count; i++)
            {
                var dgvRow = dgvAirSlide.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.Tick = GetIntCell(dgvRow, "Tick", i);
                row.Lane = GetIntCell(dgvRow, "Lane", i);
                row.Width = GetIntCell(dgvRow, "Width", i);
                row.Height = GetIntCell(dgvRow, "Height", i, false);
                row.ColorStr = GetComboCellValue(dgvRow, "Color");
                row.Visible = GetBoolCell(dgvRow, "Visible");
            }
        }

        /// <summary>
        /// 从 Crush DataGridView 读取数据到 crushRows。
        /// </summary>
        private void ReadCrushGrid()
        {
            for (int i = 0; i < dgvCrush.Rows.Count; i++)
            {
                var dgvRow = dgvCrush.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.Tick = GetIntCell(dgvRow, "Tick", i);
                row.Lane = GetIntCell(dgvRow, "Lane", i);
                row.Width = GetIntCell(dgvRow, "Width", i);
                row.Height = GetIntCell(dgvRow, "Height", i, false);
                row.EndTick = GetIntCell(dgvRow, "EndTick", i, false);
                row.EndLane = GetIntCell(dgvRow, "EndLane", i, false);
                row.EndWidth = GetIntCell(dgvRow, "EndWidth", i, false);
                row.EndHeight = GetIntCell(dgvRow, "EndHeight", i, false);
                row.ColorStr = GetComboCellValue(dgvRow, "Color");
                row.QuantizeTick = GetIntCell(dgvRow, "QuantizeTick", i, false);
            }
        }

        /// <summary>
        /// 从 Slide DataGridView 读取数据到 slideRows。
        /// </summary>
        private void ReadSlideGrid()
        {
            for (int i = 0; i < dgvSlide.Rows.Count; i++)
            {
                var dgvRow = dgvSlide.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.IsExStart = GetBoolCell(dgvRow, "IsExStart");
                row.ColorStr = GetComboCellValue(dgvRow, "CenterlineColor");
                row.SlideVariantStr = GetComboCellValue(dgvRow, "Variant");
            }
        }

        /// <summary>
        /// 从 SLA DataGridView 读取数据到 slaRows。
        /// </summary>
        private void ReadSlaGrid()
        {
            for (int i = 0; i < dgvSla.Rows.Count; i++)
            {
                var dgvRow = dgvSla.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.Lane = GetIntCell(dgvRow, "Lane", i);
                row.Width = GetIntCell(dgvRow, "Width", i);
                row.EndTick = GetIntCell(dgvRow, "EndTick", i);
                string chStr = GetComboCellValue(dgvRow, "Channel");
                if (int.TryParse(chStr, out int ch) && ch >= 0 && ch <= 14)
                    row.Channel = ch;
            }
        }

        /// <summary>
        /// SLA チャンネルに対応する表示名を返します。
        /// </summary>
        private static string GetSlaChannelDisplayName(int channel)
        {
            return channel >= 0 && channel <= 9 ? "Ch" + channel.ToString() :
                   channel >= 10 && channel <= 14 ? "Ch" + ((char)('A' + channel - 10)).ToString() :
                   "Unknown";
        }

        private int GetIntCell(DataGridViewRow row, string colName, int rowIndex, bool required = true)
        {
            var cell = row.Cells[colName];
            if (cell == null) return 0;
            var val = cell.Value;
            if (val == null || string.IsNullOrEmpty(val.ToString()))
            {
                if (required)
                {
                    MessageBox.Show($"Row {rowIndex + 1}: '{colName}' cannot be empty.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return 0;
            }
            if (int.TryParse(val.ToString(), out int result)) return result;
            if (required)
            {
                MessageBox.Show($"Row {rowIndex + 1}: '{colName}' must be an integer.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return 0;
        }

        private string GetComboCellValue(DataGridViewRow row, string colName)
        {
            var cell = row.Cells[colName];
            if (cell == null) return "";
            var val = cell.Value;
            return val?.ToString() ?? "";
        }

        private bool GetBoolCell(DataGridViewRow row, string colName)
        {
            var cell = row.Cells[colName];
            if (cell == null) return false;
            var val = cell.Value;
            if (val is bool b) return b;
            if (val != null && bool.TryParse(val.ToString(), out bool result)) return result;
            return false;
        }

        /// <summary>
        /// 强制提交 DataGridView 当前单元格的编辑，
        /// 确保 EndEdit + CommitEdit 正确将值写入 Cell.Value。
        /// </summary>
        private static void CommitGridEdit(DataGridView dgv)
        {
            if (dgv.CurrentCell != null && dgv.IsCurrentCellInEditMode)
            {
                dgv.EndEdit();
                dgv.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        }

        /// <summary>
        /// 内部行数据。
        /// </summary>
        private class NoteRow
        {
            public string Type { get; set; }
            public object NoteObject { get; set; }
            /// <summary>
            /// 子行列表。AirSlide 中为 AirSlideNotes，Crush 中为 CrushLanes。
            /// </summary>
            public List<NoteRow> ChildRows { get; set; } = new List<NoteRow>();

            public int Tick { get; set; }
            public int Lane { get; set; }
            public int Width { get; set; }
            public int Height { get; set; }

            public int EndTick { get; set; }
            public int EndLane { get; set; }
            public int EndWidth { get; set; }
            public int EndHeight { get; set; }

            public string ExTapType { get; set; }
            public string AirV { get; set; }
            public string AirH { get; set; }
            public string ColorStr { get; set; }
            public bool Visible { get; set; } = true;
            public bool IsFitCurve { get; set; }
            public bool IsExStart { get; set; }
            public string SlideVariantStr { get; set; }
            public int QuantizeTick { get; set; }
            public int Channel { get; set; }
        }
    }
}
