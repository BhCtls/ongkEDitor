using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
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
    /// 按类别分 Tab 页显示 Bell、Damage、Bullet、SLA、Slide、Beam
    /// </summary>
    public class NotePropertyForm : Form
    {
        private TabControl tabControl;
        private DataGridView dgvBell;
        private DataGridView dgvDamage;
        private DataGridView dgvBullet;
        private DataGridView dgvSla;
        private DataGridView dgvSlide;
        private DataGridView dgvBeam;
        private Button okButton;
        private Button cancelButton;
        private Label summaryLabel;
        private Score score;
        private int selMinTick, selMaxTick, selLaneStart, selLaneEnd;

        // 下拉候选值
        private static readonly string[] ExTapTypeNames = Enum.GetNames(typeof(ExTapType));
        private static readonly string[] ShooterNames = Enum.GetNames(typeof(BulletShooter));
        private static readonly string[] TargetNames = Enum.GetNames(typeof(BulletTarget));
        private static readonly string[] SizeNames = Enum.GetNames(typeof(BulletSize));
        private static readonly string[] ChannelNames = Enumerable.Range(0, 15).Select(GetSlaChannelDisplayName).ToArray();

        /// <summary>Bullet 样式下拉的显示名，与 <see cref="BulletVariantNames"/> 一一对应。</summary>
        private static readonly BulletVariant[] BulletVariantValues = BulletVariants.All.ToArray();
        private static readonly string[] BulletVariantNames = BulletVariantValues.Select(BulletVariants.DisplayName).ToArray();

        /// <summary>Slide 缺少颜色下拉的显示名，与 <see cref="SlideMissingColorNames"/> 一一对应。</summary>
        private static readonly SlideMissingColor[] SlideMissingColorValues = SlideMissingColors.All;
        private static readonly string[] SlideMissingColorNames = SlideMissingColorValues.Select(SlideMissingColors.DisplayName).ToArray();


        // 数据存储
        private List<NoteRow> bellRows = new List<NoteRow>();
        private List<NoteRow> damageRows = new List<NoteRow>();
        private List<NoteRow> bulletRows = new List<NoteRow>();
        private List<NoteRow> slaRows = new List<NoteRow>();
        private List<NoteRow> slideRows = new List<NoteRow>();
        private List<NoteRow> beamRows = new List<NoteRow>();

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

        private static readonly Color HeaderBackColor = Color.FromArgb(248, 250, 252);
        private static readonly Color EditableBackColor = Color.FromArgb(255, 252, 224);
        private static readonly Color ReadOnlyBackColor = Color.FromArgb(242, 244, 247);

        // Ctrl+Z 单级撤销快照
        private Dictionary<NoteRow, Snapshot> undoSnapshot;

        /// <summary>
        /// 撤销快照：保存单个 NoteRow 的可编辑字段的编辑前状态。
        /// </summary>
        private struct Snapshot
        {
            public string ExTapTypeStr;
            public string ShooterStr;
            public int PlaceOffset;
            public string TargetStr;
            public string SizeStr;
            public int RandomOffset;
            public int LaneOffset;
            public decimal Speed;
            public int VariantIndex;
            public int EndTick;
            public int Channel;
            public int MissingColorIndex;
            public int ShootOffset;
        }

        private void CaptureSnapshot()
        {
            undoSnapshot = new Dictionary<NoteRow, Snapshot>();
            foreach (var rows in new[] { bellRows, damageRows, bulletRows, slaRows, slideRows, beamRows })
                foreach (var r in rows)
                    undoSnapshot[r] = Snap(r);
        }

        private static Snapshot Snap(NoteRow r) => new Snapshot
        {
            ExTapTypeStr = r.ExTapTypeStr,
            ShooterStr = r.ShooterStr, PlaceOffset = r.PlaceOffset,
            TargetStr = r.TargetStr, SizeStr = r.SizeStr, RandomOffset = r.RandomOffset,
            LaneOffset = r.LaneOffset, Speed = r.Speed, VariantIndex = r.VariantIndex,
            EndTick = r.EndTick, Channel = r.Channel, MissingColorIndex = r.MissingColorIndex,
            ShootOffset = r.ShootOffset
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
            r.ExTapTypeStr = s.ExTapTypeStr;
            r.ShooterStr = s.ShooterStr; r.PlaceOffset = s.PlaceOffset;
            r.TargetStr = s.TargetStr; r.SizeStr = s.SizeStr; r.RandomOffset = s.RandomOffset;
            r.LaneOffset = s.LaneOffset; r.Speed = s.Speed; r.VariantIndex = s.VariantIndex;
            r.EndTick = s.EndTick; r.Channel = s.Channel; r.MissingColorIndex = s.MissingColorIndex;
            r.ShootOffset = s.ShootOffset;
        }

        private void RefillAllGrids()
        {
            FillBellGrid();
            FillDamageGrid();
            FillBulletGrid();
            FillSlaGrid();
            FillSlideGrid();
            FillBeamGrid();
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
                new Size(560, 560),
                new Size(480, 300));
            this.KeyDown += Form_KeyDown;

            tabControl = new TabControl
            {
                Dock = DockStyle.Fill
            };

            // ===== Tab 1: Bell (ExTap) =====
            dgvBell = CreateDataGridView();
            AddPositionColumns(dgvBell);
            AddColumn(dgvBell, "Type", "Type", 18, false);
            SetupComboBoxForGrid(dgvBell, "Type", "Type", 18, ExTapTypeNames);
            ApplyGridStyle(dgvBell);
            tabControl.TabPages.Add(CreateTabPage("Bell", dgvBell));

            // ===== Tab 2: Damage (弹幕组，含共用发射参数) =====
            dgvDamage = CreateDataGridView();
            AddPositionColumns(dgvDamage);
            AddColumn(dgvDamage, "Shooter", "Shooter", 14, false);
            SetupComboBoxForGrid(dgvDamage, "Shooter", "Shooter", 14, ShooterNames);
            AddColumn(dgvDamage, "PlaceOffset", "PlaceOffset", 11, false);
            AddColumn(dgvDamage, "Target", "Target", 12, false);
            SetupComboBoxForGrid(dgvDamage, "Target", "Target", 12, TargetNames);
            AddColumn(dgvDamage, "Size", "Size", 10, false);
            SetupComboBoxForGrid(dgvDamage, "Size", "Size", 10, SizeNames);
            AddColumn(dgvDamage, "RandomOffset", "RandomOffset", 12, false);
            ApplyGridStyle(dgvDamage);
            tabControl.TabPages.Add(CreateTabPage("Damage", dgvDamage));

            // ===== Tab 3: Bullet =====
            dgvBullet = CreateDataGridView();
            AddPositionColumns(dgvBullet);
            AddColumn(dgvBullet, "Offset", "Offset", 10, false);
            AddColumn(dgvBullet, "Speed", "Speed", 10, false);
            AddColumn(dgvBullet, "Variant", "Variant", 22, false);
            SetupComboBoxForGrid(dgvBullet, "Variant", "Variant", 22, BulletVariantNames);
            ApplyGridStyle(dgvBullet);
            tabControl.TabPages.Add(CreateTabPage("Bullet", dgvBullet));

            // ===== Tab 4: SLA =====
            dgvSla = CreateDataGridView();
            AddPositionColumns(dgvSla);
            AddColumn(dgvSla, "EndTick", "EndTick", 12, false);
            AddColumn(dgvSla, "Channel", "Channel", 12, false);
            SetupComboBoxForGrid(dgvSla, "Channel", "Channel", 12, ChannelNames);
            ApplyGridStyle(dgvSla);
            tabControl.TabPages.Add(CreateTabPage("SLA", dgvSla));

            // ===== Tab 5: Slide（缺少的颜色，仅普通 Slide） =====
            dgvSlide = CreateDataGridView();
            AddPositionColumns(dgvSlide);
            AddColumn(dgvSlide, "EndTick", "EndTick", 12, true);
            AddColumn(dgvSlide, "Missing", "Missing", 18, false);
            SetupComboBoxForGrid(dgvSlide, "Missing", "Missing", 18, SlideMissingColorNames);
            ApplyGridStyle(dgvSlide);
            tabControl.TabPages.Add(CreateTabPage("Slide", dgvSlide));

            // ===== Tab 6: Beam（发射偏移 XUnit，0 为普通激光、不为 0 即倾斜激光；宽度即 widthID 档位，在谱面上编辑） =====
            dgvBeam = CreateDataGridView();
            AddPositionColumns(dgvBeam);
            AddColumn(dgvBeam, "EndTick", "EndTick", 12, true);
            AddColumn(dgvBeam, "ShootOffset", "ShootOffset", 12, false);
            ApplyGridStyle(dgvBeam);
            tabControl.TabPages.Add(CreateTabPage("Beam", dgvBeam));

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

        /// <summary>
        /// Tick / Lane / Width 属于位置信息，只读显示。
        /// </summary>
        private void AddPositionColumns(DataGridView dgv)
        {
            AddColumn(dgv, "Tick", "Tick", 4, true);
            AddColumn(dgv, "Lane", "Lane", 4, true);
            AddColumn(dgv, "Width", "Width", 4, true);
        }

        // ===== 批量编辑 =====

        /// <summary>批量写入期间置位，避免 CellValueChanged 递归触发。</summary>
        private bool isBatchApplying;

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
        /// 按列类型（下拉 / 数值）构建右键批量操作菜单。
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
        /// 弹出输入框，将数值统一写入目标行（支持小数，如 Bullet 的 Speed）。
        /// </summary>
        private void PromptSetValue(DataGridView dgv, int columnIndex, List<int> targets)
        {
            var column = dgv.Columns[columnIndex];
            string initial = dgv.Rows[targets[0]].Cells[columnIndex].Value?.ToString() ?? "";
            if (!EditorDialogUi.TryPromptText(this, "Batch Edit",
                $"Set '{column.HeaderText}' of {targets.Count} row(s) to:", initial, out string input)) return;
            if (!TryParseNumber(input, out decimal value))
            {
                MessageBox.Show("Value must be a number.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ApplyBatchValue(dgv, columnIndex, targets, FormatNumber(value));
        }

        /// <summary>
        /// 弹出输入框，对目标行的当前值统一加上一个增量（可为负）。
        /// </summary>
        private void PromptAddOffset(DataGridView dgv, int columnIndex, List<int> targets)
        {
            var column = dgv.Columns[columnIndex];
            if (!EditorDialogUi.TryPromptText(this, "Batch Edit",
                $"Add offset to '{column.HeaderText}' of {targets.Count} row(s):", "0", out string input)) return;
            if (!TryParseNumber(input, out decimal delta))
            {
                MessageBox.Show("Offset must be a number.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (delta == 0) return;
            ApplyBatchCore(dgv, columnIndex, targets,
                v => TryParseNumber(v?.ToString(), out decimal current) ? (object)FormatNumber(current + delta) : null);
        }

        private static bool TryParseNumber(string text, out decimal value)
        {
            return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
                || decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value);
        }

        /// <summary>整数值不显示多余的小数位，其余按原值显示。</summary>
        private static string FormatNumber(decimal value)
        {
            return value.ToString(value == decimal.Truncate(value) ? "0" : "0.####", CultureInfo.InvariantCulture);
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
        /// 加载选区内各类型的note，只读取可编辑字段（Tick/Lane/Width 仅作位置参考）。
        /// </summary>
        private void LoadNotes()
        {
            // Bell (ExTap)
            foreach (var bell in score.Notes.ExTaps)
            {
                if (!InSelection(bell.Tick, bell.LaneIndex, bell.Width)) continue;
                bellRows.Add(new NoteRow
                {
                    NoteObject = bell,
                    Tick = bell.Tick,
                    Lane = bell.LaneIndex,
                    Width = bell.Width,
                    ExTapTypeStr = bell.ExTapType.ToString()
                });
            }

            // Damage（弹幕组：子弹共用的发射参数）
            foreach (var damage in score.Notes.Damages)
            {
                if (!InSelection(damage.Tick, damage.LaneIndex, damage.Width)) continue;
                damageRows.Add(new NoteRow
                {
                    NoteObject = damage,
                    Tick = damage.Tick,
                    Lane = damage.LaneIndex,
                    Width = damage.Width,
                    ShooterStr = damage.Shooter.ToString(),
                    PlaceOffset = damage.PlaceOffset,
                    TargetStr = damage.Target.ToString(),
                    SizeStr = damage.Size.ToString(),
                    RandomOffset = damage.RandomOffset
                });
            }

            // Bullet（子弹：时间继承所在的 Damage，位置相对 Damage 保存）
            foreach (var bullet in score.Notes.Bullets)
            {
                if (bullet.Damage == null) continue;
                if (!InSelection(bullet.Tick, bullet.LaneIndex, bullet.Width)) continue;
                bulletRows.Add(new NoteRow
                {
                    NoteObject = bullet,
                    Tick = bullet.Tick,
                    Lane = bullet.LaneIndex,
                    Width = bullet.Width,
                    LaneOffset = bullet.LaneOffset,
                    Speed = bullet.Speed,
                    VariantIndex = Array.IndexOf(BulletVariantValues, bullet.Variant)
                });
            }

            // SLA
            foreach (var sla in score.Notes.Slas)
            {
                if (!InSelectionRange(sla.StartTick, sla.EndTick, sla.LaneIndex, sla.Width)) continue;
                slaRows.Add(new NoteRow
                {
                    NoteObject = sla,
                    Tick = sla.StartTick,
                    Lane = sla.LaneIndex,
                    Width = sla.Width,
                    EndTick = sla.EndTick,
                    Channel = sla.Channel
                });
            }

            // Slide（仅普通 Slide；场地 Slide 没有红绿蓝线）
            foreach (var slide in score.Notes.Slides)
            {
                if (slide.Variant != SlideVariant.Normal || slide.StepNotes.Count == 0) continue;
                int endTick = slide.StartTick + slide.GetDuration();
                if (!InSelectionRange(slide.StartTick, endTick, slide.StartLaneIndex, slide.StartWidth)) continue;
                slideRows.Add(new NoteRow
                {
                    NoteObject = slide,
                    Tick = slide.StartTick,
                    Lane = slide.StartLaneIndex,
                    Width = slide.StartWidth,
                    EndTick = endTick,
                    MissingColorIndex = Array.IndexOf(SlideMissingColorValues, slide.MissingColor)
                });
            }

            // 激光 Slide）
            foreach (var slide in score.Notes.Slides)
            {
                if (!slide.IsBeam || slide.StepNotes.Count == 0) continue;
                int endTick = slide.StartTick + slide.GetDuration();
                if (!InSelectionRange(slide.StartTick, endTick, slide.StartLaneIndex, slide.StartWidth)) continue;
                beamRows.Add(new NoteRow
                {
                    NoteObject = slide,
                    Tick = slide.StartTick,
                    Lane = slide.StartLaneIndex,
                    Width = slide.StartWidth,
                    EndTick = endTick,
                    ShootOffset = slide.BeamShootOffset
                });
            }

            // 填充各个表格
            RefillAllGrids();
        }

        private void FillBellGrid()
        {
            dgvBell.Rows.Clear();
            foreach (var row in bellRows)
            {
                int idx = dgvBell.Rows.Add(row.Tick, row.Lane, row.Width, row.ExTapTypeStr);
                dgvBell.Rows[idx].Tag = row;
            }
        }

        private void FillDamageGrid()
        {
            dgvDamage.Rows.Clear();
            foreach (var row in damageRows)
            {
                int idx = dgvDamage.Rows.Add(
                    row.Tick, row.Lane, row.Width,
                    row.ShooterStr, row.PlaceOffset, row.TargetStr, row.SizeStr, row.RandomOffset);
                dgvDamage.Rows[idx].Tag = row;
            }
        }

        private void FillBulletGrid()
        {
            dgvBullet.Rows.Clear();
            foreach (var row in bulletRows)
            {
                int idx = dgvBullet.Rows.Add(
                    row.Tick, row.Lane, row.Width,
                    row.LaneOffset, row.Speed.ToString("0.0", CultureInfo.InvariantCulture), GetVariantName(row.VariantIndex));
                dgvBullet.Rows[idx].Tag = row;
            }
        }

        private void FillSlaGrid()
        {
            dgvSla.Rows.Clear();
            foreach (var row in slaRows)
            {
                int idx = dgvSla.Rows.Add(
                    row.Tick, row.Lane, row.Width, row.EndTick, GetSlaChannelDisplayName(row.Channel));
                dgvSla.Rows[idx].Tag = row;
            }
        }

        private void FillSlideGrid()
        {
            dgvSlide.Rows.Clear();
            foreach (var row in slideRows)
            {
                string missing = row.MissingColorIndex >= 0 && row.MissingColorIndex < SlideMissingColorNames.Length
                    ? SlideMissingColorNames[row.MissingColorIndex]
                    : SlideMissingColorNames[0];
                int idx = dgvSlide.Rows.Add(row.Tick, row.Lane, row.Width, row.EndTick, missing);
                dgvSlide.Rows[idx].Tag = row;
            }
        }

        private void FillBeamGrid()
        {
            dgvBeam.Rows.Clear();
            foreach (var row in beamRows)
            {
                int idx = dgvBeam.Rows.Add(row.Tick, row.Lane, row.Width, row.EndTick, row.ShootOffset);
                dgvBeam.Rows[idx].Tag = row;
            }
        }

        /// <summary>Bullet 样式在网格中以显示名（如“紫色圆形”）呈现。</summary>
        private static string GetVariantName(int variantIndex)
        {
            return variantIndex >= 0 && variantIndex < BulletVariantNames.Length
                ? BulletVariantNames[variantIndex]
                : BulletVariantNames[0];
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
            CommitGridEdit(dgvBell);
            CommitGridEdit(dgvDamage);
            CommitGridEdit(dgvBullet);
            CommitGridEdit(dgvSla);
            CommitGridEdit(dgvSlide);
            CommitGridEdit(dgvBeam);

            // 1. 从各表格读取
            ReadBellGrid();
            ReadDamageGrid();
            ReadBulletGrid();
            ReadSlaGrid();
            ReadSlideGrid();
            ReadBeamGrid();

            // 2. 写回 Bell（ExTap）
            foreach (var row in bellRows)
            {
                if (row.NoteObject is ExTap bell)
                    bell.ExTapType = ParseEnum(row.ExTapTypeStr, bell.ExTapType);
            }

            // 3. 写回 Damage（Tick/Lane/Width 只读，位置保持不变）
            foreach (var row in damageRows)
            {
                if (!(row.NoteObject is Damage damage)) continue;
                damage.Shooter = ParseEnum(row.ShooterStr, damage.Shooter);
                damage.PlaceOffset = row.PlaceOffset;
                damage.Target = ParseEnum(row.TargetStr, damage.Target);
                damage.Size = ParseEnum(row.SizeStr, damage.Size);
                damage.RandomOffset = row.RandomOffset;
            }

            // 4. 写回 Bullet
            foreach (var row in bulletRows)
            {
                if (!(row.NoteObject is Bullet bullet)) continue;
                bullet.LaneOffset = row.LaneOffset;
                bullet.Speed = row.Speed;
                if (row.VariantIndex >= 0 && row.VariantIndex < BulletVariantValues.Length)
                    bullet.Variant = BulletVariantValues[row.VariantIndex];
            }

            // 5. 写回 SLA
            foreach (var row in slaRows)
            {
                if (!(row.NoteObject is SlaNote sla)) continue;
                sla.Duration = Math.Max(1, row.EndTick - sla.StartTick);
                sla.Channel = row.Channel;
            }

            // 6. 写回 Slide 缺少的颜色
            foreach (var row in slideRows)
            {
                if (!(row.NoteObject is Slide slide)) continue;
                if (row.MissingColorIndex >= 0 && row.MissingColorIndex < SlideMissingColorValues.Length)
                    slide.MissingColor = SlideMissingColorValues[row.MissingColorIndex];
            }

            // 7. 写回激光的发射偏移（0 为普通激光）
            foreach (var row in beamRows)
            {
                if (!(row.NoteObject is Slide slide)) continue;
                slide.BeamShootOffset = row.ShootOffset;
            }

            this.DialogResult = DialogResult.OK;
        }

        private static T ParseEnum<T>(string text, T fallback) where T : struct
        {
            return Enum.TryParse(text, out T result) && Enum.IsDefined(typeof(T), result) ? result : fallback;
        }

        /// <summary>
        /// 从 Bell DataGridView 读取数据到 bellRows。
        /// </summary>
        private void ReadBellGrid()
        {
            for (int i = 0; i < dgvBell.Rows.Count; i++)
            {
                var dgvRow = dgvBell.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.ExTapTypeStr = GetComboCellValue(dgvRow, "Type");
            }
        }

        /// <summary>
        /// 从 Damage DataGridView 读取数据到 damageRows。
        /// </summary>
        private void ReadDamageGrid()
        {
            for (int i = 0; i < dgvDamage.Rows.Count; i++)
            {
                var dgvRow = dgvDamage.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.ShooterStr = GetComboCellValue(dgvRow, "Shooter");
                row.PlaceOffset = GetIntCell(dgvRow, "PlaceOffset", i, false);
                row.TargetStr = GetComboCellValue(dgvRow, "Target");
                row.SizeStr = GetComboCellValue(dgvRow, "Size");
                row.RandomOffset = GetIntCell(dgvRow, "RandomOffset", i, false);
            }
        }

        /// <summary>
        /// 从 Bullet DataGridView 读取数据到 bulletRows。
        /// </summary>
        private void ReadBulletGrid()
        {
            for (int i = 0; i < dgvBullet.Rows.Count; i++)
            {
                var dgvRow = dgvBullet.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.LaneOffset = GetIntCell(dgvRow, "Offset", i, false);
                row.Speed = GetDecimalCell(dgvRow, "Speed", i);
                row.VariantIndex = Array.IndexOf(BulletVariantNames, GetComboCellValue(dgvRow, "Variant"));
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
                row.EndTick = GetIntCell(dgvRow, "EndTick", i);
                int channel = Array.IndexOf(ChannelNames, GetComboCellValue(dgvRow, "Channel"));
                if (channel >= 0) row.Channel = channel;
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
                row.MissingColorIndex = Array.IndexOf(SlideMissingColorNames, GetComboCellValue(dgvRow, "Missing"));
            }
        }

        /// <summary>
        /// 从 Beam DataGridView 读取数据到 beamRows。
        /// </summary>
        private void ReadBeamGrid()
        {
            for (int i = 0; i < dgvBeam.Rows.Count; i++)
            {
                var dgvRow = dgvBeam.Rows[i];
                if (!(dgvRow.Tag is NoteRow row)) continue;
                row.ShootOffset = GetIntCell(dgvRow, "ShootOffset", i, false);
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
            // 允许输入形如 "3.0" 的值，避免批量编辑写入小数时被静默清零
            if (TryParseNumber(val.ToString(), out decimal numeric)) return (int)Math.Round(numeric);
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

        private decimal GetDecimalCell(DataGridViewRow row, string colName, int rowIndex)
        {
            var cell = row.Cells[colName];
            if (cell == null) return 0;
            if (TryParseNumber(cell.Value?.ToString(), out decimal result)) return result;
            MessageBox.Show($"Row {rowIndex + 1}: '{colName}' must be a number.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 0;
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
        /// 内部行数据：只保存各类型可编辑的字段，Tick/Lane/Width 仅作位置参考。
        /// </summary>
        private class NoteRow
        {
            public object NoteObject { get; set; }

            public int Tick { get; set; }
            public int Lane { get; set; }
            public int Width { get; set; }

            // Bell (ExTap)
            public string ExTapTypeStr { get; set; }

            // Damage（弹幕组）
            public string ShooterStr { get; set; }
            public int PlaceOffset { get; set; }
            public string TargetStr { get; set; }
            public string SizeStr { get; set; }
            public int RandomOffset { get; set; }

            // Bullet（子弹）
            public int LaneOffset { get; set; }
            public decimal Speed { get; set; }
            public int VariantIndex { get; set; }

            // SLA
            public int EndTick { get; set; }
            public int Channel { get; set; }

            // Slide
            public int MissingColorIndex { get; set; }

            // Beam
            public int ShootOffset { get; set; }
        }
    }
}
