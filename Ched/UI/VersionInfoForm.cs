using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reflection;
using Ched.Properties;

namespace Ched.UI
{
    public partial class VersionInfoForm : Form
    {
        public VersionInfoForm()
        {
            InitializeComponent();

            var asm = Assembly.GetEntryAssembly();

            labelTitle.Text = string.Format("{0} -{1}", asm.GetCustomAttribute<AssemblyTitleAttribute>().Title, asm.GetCustomAttribute<AssemblyDescriptionAttribute>().Description);
            labelVersion.Text = string.Format("Version {0}", asm.GetName().Version.ToString());
            labelProduct.Text = asm.GetCustomAttribute<AssemblyCopyrightAttribute>().Copyright;

            pictureBox1.Image = Bitmap.FromHicon(Resources.MainIcon.Handle);

            buttonClose.Click += (s, e) => Close();

            // 为容纳这段说明，放大窗体并追加只读文本框
            var infoBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9F),
                Text = string.Join(Environment.NewLine, HelpText.Overview),
                Location = new Point(24, 100),
                Size = new Size(540, 120),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                TabStop = false
            };

            Controls.Add(infoBox);
            ClientSize = new Size(588, 236);

            // 将关闭按钮移动到窗体右下角
            buttonClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            buttonClose.Location = new Point(ClientSize.Width - buttonClose.Width - 15, ClientSize.Height - buttonClose.Height - 15);
            infoBox.BringToFront();
        }
    }
}
