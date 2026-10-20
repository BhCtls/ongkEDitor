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

            var description = new string[]
            {
                "本谱面编辑器提供官方支持的谱面特性和一些额外特性。即开即写，主界面信息量小，操作简单便利，适合快速做谱。",
                "可写包含tap，ex-tap，flick，damage，hold，slide，air-slide等音符类型的谱面。可扩展轨道，也可添加individual soflan等要素",
                "还可以写彩色slide中线/airslide/air，但不支持导出。",
                "不同点/不兼容特性",
                "ched内，airSlide可使用airSlide添加不可见节点，或用airAction添加可见节点。",
                "对于导出，部分支持/不支持：官方格式设置音源延迟，彩色slide中线/airslide/air（pink和green色的air/airslide可以导出官方格式，但不等于umiguri的invert air）",
                "对于写谱，部分支持/不支持：timeline时间线（官方以SLA note和插入速度代用）"
            };

            // 为容纳这段说明，放大窗体并追加只读文本框
            var infoBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9F),
                Text = string.Join(Environment.NewLine, description),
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
