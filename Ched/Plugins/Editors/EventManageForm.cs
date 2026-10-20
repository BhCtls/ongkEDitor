using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ched.Core;
using Ched.Core.Events;

namespace Ched.Plugins
{
    public class EventManageForm : Form
    {
        private DataGridView dataGridView;
        private Button okButton;
        private Button deleteButton;
        private Button cancelButton;
        private Score score;

        // 内部 ViewModel 列表
        private List<EventRow> rows;

        public EventManageForm(Score score)
        {
            this.score = score;
            InitializeComponent();
            LoadEvents();
        }

        private void InitializeComponent()
        {
            EditorDialogUi.ConfigureFixedDialog(
                this,
                "Event Manager",
                new Size(600, 450),
                new Size(400, 300));
            this.KeyDown += Form_KeyDown;

            dataGridView = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToOrderColumns = false,
                ReadOnly = false,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                EditMode = DataGridViewEditMode.EditOnEnter
            };

            // 事件名列（只读）
            var typeColumn = new DataGridViewTextBoxColumn
            {
                HeaderText = "Event Type",
                Name = "EventType",
                ReadOnly = true,
                FillWeight = 15
            };
            // Tick 列
            var tickColumn = new DataGridViewTextBoxColumn
            {
                HeaderText = "Tick",
                Name = "Tick",
                ReadOnly = false,
                FillWeight = 15
            };
            // 参数列
            var paramColumn = new DataGridViewTextBoxColumn
            {
                HeaderText = "Parameter",
                Name = "Parameter",
                ReadOnly = false,
                FillWeight = 25
            };
            // 组别列（仅 Speed 事件使用）
            var groupColumn = new DataGridViewTextBoxColumn
            {
                HeaderText = "Group",
                Name = "Group",
                ReadOnly = false,
                FillWeight = 10
            };

            dataGridView.Columns.Add(typeColumn);
            dataGridView.Columns.Add(tickColumn);
            dataGridView.Columns.Add(paramColumn);
            dataGridView.Columns.Add(groupColumn);
            dataGridView.CellFormatting += DataGridView_CellFormatting;
            dataGridView.CellBeginEdit += (s, e) => CaptureEventSnapshot();
            dataGridView.KeyDown += DataGridView_KeyDown;

            okButton = EditorDialogUi.CreateDialogButton("OK");
            okButton.Click += OkButton_Click;

            deleteButton = EditorDialogUi.CreateDialogButton("Delete");
            deleteButton.Click += (s, e) => DeleteSelectedEvents();

            cancelButton = EditorDialogUi.CreateDialogButton("Cancel");
            var bottomPanel = EditorDialogUi.CreateAcceptCancelButtonPanel(this, okButton, cancelButton, deleteButton);

            this.Controls.Add(dataGridView);
            this.Controls.Add(bottomPanel);
        }

        /// <summary>
        /// 将 score 中的事件加载到 DataGridView。
        /// </summary>
        private void LoadEvents()
        {
            rows = new List<EventRow>();

            foreach (var ev in score.Events.BpmChangeEvents)
            {
                rows.Add(new EventRow
                {
                    EventType = "BPM",
                    EventObject = ev,
                    Tick = ev.Tick,
                    ParameterText = ev.Bpm.ToString()
                });
            }

            foreach (var ev in score.Events.TimeSignatureChangeEvents)
            {
                rows.Add(new EventRow
                {
                    EventType = "MET",
                    EventObject = ev,
                    Tick = ev.Tick,
                    ParameterText = $"{ev.Numerator}/{ev.Denominator}"
                });
            }

            foreach (var ev in score.Events.HighSpeedChangeEvents)
            {
                rows.Add(new EventRow
                {
                    EventType = "Speed",
                    EventObject = ev,
                    Tick = ev.Tick,
                    ParameterText = ev.SpeedRatio.ToString(),
                    Group = ev.Group
                });
            }

            // 填充 DataGridView
            RefillGrid();
        }

        private void RefillGrid()
        {
            dataGridView.Rows.Clear();
            foreach (var row in rows)
            {
                int idx = dataGridView.Rows.Add(row.EventType, row.Tick, row.ParameterText, row.Group);
                dataGridView.Rows[idx].Tag = row;
            }
        }

        /// <summary>
        /// OK 按钮点击：验证数据并写回 score。
        /// </summary>
        private void OkButton_Click(object sender, EventArgs e)
        {
            SaveEventChanges();
        }

        /// <summary>
        /// 提交网格编辑、验证、写回 score 并关闭表单。
        /// </summary>
        private void SaveEventChanges()
        {
            // 结束当前编辑 — 强制提交确保 Cell.Value 已更新
            if (dataGridView.CurrentCell != null && dataGridView.IsCurrentCellInEditMode)
            {
                dataGridView.EndEdit();
                dataGridView.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }

            // 1. 从 DataGridView 读取最新的值
            for (int i = 0; i < dataGridView.Rows.Count; i++)
            {
                var row = dataGridView.Rows[i];
                if (row.Tag is EventRow eventRow)
                {
                    // 读取 Tick
                    string tickStr = row.Cells["Tick"].Value?.ToString()?.Trim();
                    if (!int.TryParse(tickStr, out int tick))
                    {
                        MessageBox.Show($"Row {i + 1}: Invalid Tick value '{tickStr}'. Must be an integer.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        this.DialogResult = DialogResult.None;
                        return;
                    }
                    if (tick < 0)
                    {
                        MessageBox.Show($"Row {i + 1}: Tick cannot be negative.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        this.DialogResult = DialogResult.None;
                        return;
                    }

                    string paramStr = row.Cells["Parameter"].Value?.ToString()?.Trim();
                    eventRow.Tick = tick;
                    eventRow.ParameterText = paramStr;

                    // 读取 Group（仅 Speed 事件）
                    if (eventRow.EventType == "Speed" && row.Cells["Group"].Value != null)
                    {
                        string groupStr = row.Cells["Group"].Value.ToString()?.Trim();
                        if (int.TryParse(groupStr, out int group) && group >= 0 && group <= 14)
                            eventRow.Group = group;
                    }
                }
            }

            // 2. 验证 MET 参数格式
            foreach (var row in rows)
            {
                if (row.EventType == "MET")
                {
                    string[] parts = row.ParameterText.Split('/');
                    if (parts.Length != 2 ||
                        !int.TryParse(parts[0], out _) ||
                        !int.TryParse(parts[1], out _))
                    {
                        MessageBox.Show($"MET event at Tick {row.Tick}: Invalid parameter format '{row.ParameterText}'. Must be in 'numerator/denominator' format.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        this.DialogResult = DialogResult.None;
                        return;
                    }
                }
            }

            // 3. 验证 BPM/Speed 参数格式
            foreach (var row in rows)
            {
                if (row.EventType == "BPM")
                {
                    if (!double.TryParse(row.ParameterText, out _))
                    {
                        MessageBox.Show($"BPM event at Tick {row.Tick}: Invalid parameter '{row.ParameterText}'. Must be a numeric value.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        this.DialogResult = DialogResult.None;
                        return;
                    }
                }
                else if (row.EventType == "Speed")
                {
                    if (!decimal.TryParse(row.ParameterText, out _))
                    {
                        MessageBox.Show($"Speed event at Tick {row.Tick}: Invalid parameter '{row.ParameterText}'. Must be a numeric value.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        this.DialogResult = DialogResult.None;
                        return;
                    }
                }
            }

            // 4. 写回 score
            score.Events.BpmChangeEvents.Clear();
            score.Events.TimeSignatureChangeEvents.Clear();
            score.Events.HighSpeedChangeEvents.Clear();

            foreach (var row in rows)
            {
                if (row.EventObject is BpmChangeEvent bpmEvent)
                {
                    bpmEvent.Tick = row.Tick;
                    if (double.TryParse(row.ParameterText, out double bpm))
                        bpmEvent.Bpm = bpm;
                    score.Events.BpmChangeEvents.Add(bpmEvent);
                }
                else if (row.EventObject is TimeSignatureChangeEvent metEvent)
                {
                    metEvent.Tick = row.Tick;
                    string[] parts = row.ParameterText.Split('/');
                    metEvent.Numerator = int.Parse(parts[0]);
                    // DenominatorExponent 从 Denominator 反算：Denominator = 2^exponent
                    int denom = int.Parse(parts[1]);
                    int exp = 0;
                    int temp = 1;
                    while (temp < denom) { temp *= 2; exp++; }
                    metEvent.DenominatorExponent = exp;
                    score.Events.TimeSignatureChangeEvents.Add(metEvent);
                }
                else if (row.EventObject is HighSpeedChangeEvent speedEvent)
                {
                    speedEvent.Tick = row.Tick;
                    if (decimal.TryParse(row.ParameterText, out decimal speed))
                        speedEvent.SpeedRatio = speed;
                    speedEvent.Group = row.Group;
                    score.Events.HighSpeedChangeEvents.Add(speedEvent);
                }
            }

            // 正常关闭
            this.DialogResult = DialogResult.OK;
        }

        /// <summary>
        /// 格式化单元格显示。
        /// </summary>
        private void DataGridView_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.ColumnIndex == dataGridView.Columns["Parameter"].Index && e.RowIndex >= 0)
            {
                var row = dataGridView.Rows[e.RowIndex];
                if (row.Tag is EventRow eventRow)
                {
                    if (eventRow.EventType == "MET")
                    {
                        // MET 参数用 "numerator/denominator" 格式显示
                    }
                }
            }
        }

        private EventRow[] prevSnap;  // Ctrl+Z 单级撤销快照

        private void CaptureEventSnapshot()
        {
            if (prevSnap != null) return;  // 只快照一次（首次编辑时）
            prevSnap = rows.Select(CloneEventRow).ToArray();
        }

        private void RestoreEventSnapshot()
        {
            if (prevSnap == null) return;
            rows = prevSnap.Select(CloneEventRow).ToList();
            prevSnap = null;
            RefillGrid();
        }

        private static EventRow CloneEventRow(EventRow row)
        {
            return new EventRow
            {
                EventType = row.EventType,
                EventObject = row.EventObject,
                Tick = row.Tick,
                ParameterText = row.ParameterText,
                Group = row.Group
            };
        }

        private void DataGridView_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Delete || dataGridView.IsCurrentCellInEditMode) return;

            e.SuppressKeyPress = true;
            DeleteSelectedEvents();
        }

        private void DeleteSelectedEvents()
        {
            var selectedRows = GetSelectedEventRows();
            if (selectedRows.Count == 0) return;

            CaptureEventSnapshot();
            rows.RemoveAll(selectedRows.Contains);
            RefillGrid();
        }

        private HashSet<EventRow> GetSelectedEventRows()
        {
            var selectedRows = new HashSet<EventRow>();

            foreach (DataGridViewRow row in dataGridView.SelectedRows)
            {
                if (row.Tag is EventRow eventRow)
                    selectedRows.Add(eventRow);
            }

            foreach (DataGridViewCell cell in dataGridView.SelectedCells)
            {
                if (cell.RowIndex >= 0 && dataGridView.Rows[cell.RowIndex].Tag is EventRow eventRow)
                    selectedRows.Add(eventRow);
            }

            if (selectedRows.Count == 0 && dataGridView.CurrentRow != null && dataGridView.CurrentRow.Tag is EventRow currentRow)
                selectedRows.Add(currentRow);

            return selectedRows;
        }

        private void Form_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.S)
            {
                e.SuppressKeyPress = true;
                SaveEventChanges();
            }
            else if (e.Control && e.KeyCode == Keys.Z)
            {
                e.SuppressKeyPress = true;
                RestoreEventSnapshot();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            }
        }

        /// <summary>
        /// 内部 ViewModel 行数据。
        /// </summary>
        private class EventRow
        {
            public string EventType { get; set; }
            public EventBase EventObject { get; set; }
            public int Tick { get; set; }
            public string ParameterText { get; set; }
            public int Group { get; set; }
        }
    }
}
