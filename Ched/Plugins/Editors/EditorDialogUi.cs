using System;
using System.Drawing;
using System.Windows.Forms;

using Ched.Localization;

namespace Ched.Plugins
{
    /// <summary>
    /// 纯代码 WinForms 对话框的公共构建方法。新增对话框统一走这里，不再新增 WPF 窗口。
    /// </summary>
    internal static class EditorDialogUi
    {
        public const int ButtonAreaHeight = 50;

        private static readonly Size DialogButtonSize = new Size(75, 30);

        public static void ConfigureFixedDialog(Form form, string title, Size size, Size minimumSize)
        {
            form.Text = title;
            form.Size = size;
            form.StartPosition = FormStartPosition.CenterParent;
            form.MinimumSize = minimumSize;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
            form.ShowInTaskbar = false;
            form.KeyPreview = true;
        }

        /// <summary>
        /// 设计器对话框的 OK/Cancel 设置：绑定 AcceptButton/CancelButton 并设定各自的 DialogResult。
        /// </summary>
        public static void ConfigureAcceptCancel(Form form, Button acceptButton, Button cancelButton)
        {
            form.AcceptButton = acceptButton;
            form.CancelButton = cancelButton;
            acceptButton.DialogResult = DialogResult.OK;
            cancelButton.DialogResult = DialogResult.Cancel;
        }

        /// <summary>
        /// 编辑器表单的快捷键：Ctrl+S 保存 / Ctrl+Z 撤销 / Escape 取消并关闭。
        /// </summary>
        public static void BindEditorShortcuts(Form form, Action save, Action undo)
        {
            form.KeyPreview = true;
            form.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.S)
                {
                    e.SuppressKeyPress = true;
                    save();
                }
                else if (e.Control && e.KeyCode == Keys.Z)
                {
                    e.SuppressKeyPress = true;
                    undo();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    form.DialogResult = DialogResult.Cancel;
                    form.Close();
                }
            };
        }

        public static Button CreateDialogButton(string text)
        {
            return new Button
            {
                Text = text,
                Size = DialogButtonSize
            };
        }

        public static FlowLayoutPanel CreateAcceptCancelButtonPanel(Form form, Button acceptButton, Button cancelButton, params Button[] extraButtons)
        {
            acceptButton.Size = DialogButtonSize;
            acceptButton.Margin = new Padding(8, 10, 0, 10);

            cancelButton.Size = DialogButtonSize;
            cancelButton.DialogResult = DialogResult.Cancel;
            cancelButton.Margin = new Padding(8, 10, 15, 10);

            var bottomPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = ButtonAreaHeight,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false
            };
            bottomPanel.Controls.Add(cancelButton);
            bottomPanel.Controls.Add(acceptButton);
            foreach (var button in extraButtons)
            {
                button.Size = DialogButtonSize;
                button.Margin = new Padding(8, 10, 0, 10);
                bottomPanel.Controls.Add(button);
            }

            form.AcceptButton = acceptButton;
            form.CancelButton = cancelButton;

            return bottomPanel;
        }

        /// <summary>
        /// 单行文本输入对话框。用户按下 OK 时返回 true 并输出输入内容。
        /// </summary>
        /// <param name="validate">可选的校验：返回错误信息则提示并保持对话框打开，返回 null 表示通过。</param>
        public static bool TryPromptText(IWin32Window owner, string title, string label, string initialValue, out string value, Func<string, string> validate = null)
        {
            value = null;
            using (var form = new Form())
            {
                ConfigureFixedDialog(form, title, new Size(380, 180), new Size(380, 180));

                var promptLabel = new Label
                {
                    Text = label,
                    Dock = DockStyle.Top,
                    Height = 40,
                    Padding = new Padding(12, 12, 12, 0),
                    AutoEllipsis = true
                };

                var textBox = new TextBox
                {
                    Text = initialValue ?? string.Empty,
                    Location = new Point(12, 52),
                    Width = 340
                };

                var okButton = CreateDialogButton("OK");
                okButton.DialogResult = DialogResult.OK;
                var cancelButton = CreateDialogButton(MainFormStrings.Cancel);
                var bottomPanel = CreateAcceptCancelButtonPanel(form, okButton, cancelButton);

                if (validate != null)
                {
                    okButton.Click += (s, e) =>
                    {
                        string error = validate(textBox.Text);
                        if (error == null) return;
                        MessageBox.Show(form, error, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        form.DialogResult = DialogResult.None;
                        textBox.Focus();
                        textBox.SelectAll();
                    };
                }

                form.Controls.Add(textBox);
                form.Controls.Add(promptLabel);
                form.Controls.Add(bottomPanel);
                form.Shown += (s, e) => { textBox.Focus(); textBox.SelectAll(); };

                if (form.ShowDialog(owner) != DialogResult.OK) return false;
                value = textBox.Text;
                return true;
            }
        }
    }
}
