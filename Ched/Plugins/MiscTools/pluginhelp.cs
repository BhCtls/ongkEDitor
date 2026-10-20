using System;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

using Ched.Localization;

namespace Ched.Plugins
{
    public class PluginHelp : IScorePlugin
    {
        public string DisplayName => "我好困";

        public void Run(IScorePluginArgs args)
        {
            using (var form = CreateHelpForm())
            {
                form.ShowDialog();
            }
        }

        private Form CreateHelpForm()
        {
            var form = new Form
            {
                Text = DisplayName,
                StartPosition = FormStartPosition.CenterScreen,
                Size = new Size(760, 560),
                MinimumSize = new Size(560, 360),
                ShowIcon = false,
                MinimizeBox = false,
                MaximizeBox = false
            };

            var textBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9F),
                Text = BuildHelpText()
            };

            var closeButton = new Button
            {
                Text = "关闭",
                DialogResult = DialogResult.OK,
                Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
                Size = new Size(92, 30)
            };

            var buttonPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 48
            };

            closeButton.Location = new Point(buttonPanel.ClientSize.Width - closeButton.Width - 12, 9);
            buttonPanel.Controls.Add(closeButton);
            buttonPanel.Resize += (sender, e) =>
            {
                closeButton.Location = new Point(buttonPanel.ClientSize.Width - closeButton.Width - 12, 9);
            };

            form.Controls.Add(textBox);
            form.Controls.Add(buttonPanel);
            form.AcceptButton = closeButton;
            form.CancelButton = closeButton;

            return form;
        }

        private static string BuildHelpText()
        {
            var sb = new StringBuilder();

            AppendSection(sb, "onEDitor -快速做谱，精简代餐-");
            sb.AppendLine();
            sb.AppendLine("本谱面编辑器提供官方支持的谱面特性和一些额外特性。即开即写，主界面信息量小，操作简单便利，适合快速做谱。");
            sb.AppendLine("可写包含tap，ex-tap，flick，damage，hold，slide，air-slide等音符类型的谱面。可扩展轨道，也可添加individual soflan等要素");
            sb.AppendLine("还可以写彩色slide中线/airslide/air，但不支持导出。");
            sb.AppendLine();
            AppendSection(sb, "不同点/不兼容特性");
            sb.AppendLine("onEDitor使用slide-curve手柄以拟合曲线slide，但必须经过c2s检查后才能被官方识别。");
            sb.AppendLine("onEDitor对于airSlide/Crush，需要在音符属性管理器插件中调整高度，颜色等信息。");
            sb.AppendLine("ched内，airSlide可使用airSlide添加不可见节点，或用airAction添加可见节点。");
            sb.AppendLine("对于导出，部分支持/不支持：官方格式设置音源延迟，彩色slide中线/airslide/air（pink和green色的air/airslide可以导出官方格式，但不等于umiguri的invert air）");
            sb.AppendLine("对于写谱，部分支持/不支持：timeline时间线（官方以SLA note和插入速度代用）");        
            sb.AppendLine();
            sb.AppendLine("插件说明");
            sb.AppendLine();
            sb.AppendLine("本插件提供了谱面编辑、蓝条处理、轨道整理、统计、图片转Slide、导入导出格式等功能。");

            AppendSection(sb, "谱面编辑");
            AppendEntry(sb, PluginStrings.NotePropertyManager, "批量修改选区内音符属性。");
            AppendEntry(sb, PluginStrings.NotePropertyManager, "air的通常高度是5(取值1-20)，游戏内可读取的最小QuantizeTick是5");
            AppendEntry(sb, PluginStrings.NotePropertyManager, "进一步详细的编排请前往Margrete");
            AppendEntry(sb, PluginStrings.EventManager, "编辑 BPM、拍号、变速等事件。");
            AppendEntry(sb, PluginStrings.ShiftEvent, "按小节或拍数移动当前光标之后的谱面事件，用于整体调整事件时间。");

            AppendSection(sb, "蓝条处理");
            AppendEntry(sb, PluginStrings.SlideKnitter, "根据蓝条开头的等间隔节点样式，在选区内自动补齐后续节点；循环节不包含起点。");
            AppendEntry(sb, PluginStrings.SlideNoiseKnitter, "保持选区内蓝条的首节点、尾节点和总时长不变，按每小节 128 等分重新生成隐藏中继点，轨道左右严格交替摆动，形成噪音型蓝条。");
            AppendEntry(sb, PluginStrings.SlideConnector, "把选区内尾首相接的一对一蓝条强制连接成一条。");
            AppendEntry(sb, PluginStrings.SlideMerger, "简单slide合并，把选区内终点和起点相同的蓝条拼接成一条。");
            AppendEntry(sb, PluginStrings.SlideSplitter, "在当前光标所在 tick 处分割穿过该位置且已有节点的蓝条，并把终点 AIR 或 AIR-ACTION 转移到后半段。");
            AppendEntry(sb, PluginStrings.SlideReverser, "上下翻转slide。");
            AppendEntry(sb, PluginStrings.SlideToFlickConverter, "蓝条按中继点而非固定时间转换为一组Flick。");
            AppendEntry(sb, PluginStrings.SlideToAirSlideConverter, "把选区内的蓝条转成 AIR-SLIDE，起点需有可挂 AIR 的音符；原蓝条上的 AIR/AIR-ACTION 会被删除。");
            AppendEntry(sb, PluginStrings.AirSlideSplitter, "在当前光标所在 tick 处切割 AIR-SLIDE；切点需有位置完全一致且未挂其他 AIR-SLIDE 的音符。");
            AppendEntry(sb, PluginStrings.SlideHolePuncher, "以当前框选的时间和轨道范围为孔洞，在穿过该区域的蓝条上插入隐藏节点并避开选区。");
            AppendEntry(sb, PluginStrings.SlideTrimmer, "让蓝条避让指定轨道范围。");

            AppendSection(sb, "轨道整理");
            AppendEntry(sb, PluginStrings.NoteLaneNormalizer, "选区删除出界。不选区则二次确认是否整理全谱面。");
            AppendEntry(sb, PluginStrings.SlideAirSlideLaneNormalizer, "只整理 Slide 和 AIR-SLIDE 的轨道范围。");
            AppendEntry(sb, PluginStrings.LeftMirrorNormalizer, "按 lane 8 为中心生成左镜像用宽度。");

            AppendSection(sb, "统计");
            AppendEntry(sb, PluginStrings.ComboCalculator, "统计当前谱面的总 Combo。每个crush或者airslide会多算1，slide偶尔多算1");

            AppendSection(sb, "图片转Slide");
            AppendEntry(sb, "图片转 Slide(Beta)", "将图片转换为Slide。目前在优化中。而且，本插件按格拟合，有时需手动调整以匹配斜率。");
            AppendEntry(sb, "图片转 Crush(没做)", "将图片转换为16width*20height Crush。目前在优化中。可以自己以0.5高度点击对应格点。");

            AppendSection(sb, "导入导出格式");
            AppendEntry(sb, PluginStrings.C2sFormat, "可导入导出舞萌、中二、Nos、margrete UGC文件");

            AppendSection(sb, "导入或导出格式");
            AppendEntry(sb, PluginStrings.C2sFormat, "可导入音击谱面（仅保留采音、bpm数据、彩色线数据等）");

            AppendSection(sb, "C2S检查");
            AppendEntry(sb, "曲线烘焙", "烘焙 Slide-Curve / AIR-SLIDE 曲线控制点；Slide-Fit 会转换为两条交叉编织的 zigzag Slide。");
            AppendEntry(sb, "AirSlide 自动重绑", "在偶发bug的情况下尽可能的保留airSlide。");
            AppendEntry(sb, "无效 Air 清理", "解决【不能实例化IAirable音符】问题");
            AppendEntry(sb, "去除重复短音符", "删除完全重叠的 Tap / ExTap / Flick 。如果宽度被内包了不清理");
            AppendEntry(sb, "金头Marker", "标注ExHold/ExSlide");
            AppendEntry(sb, "宽度检查", "检查并警告音符宽度超过 16。目前官谱不允许宽度>16");

            AppendSection(sb, "常见问题");
            AppendEntry(sb, "Slide-Curve拟合出了奇异搞笑的slide", "Slide-Curve需要前后为【可见节点】。");
            AppendEntry(sb, "不能实例化Air，或delete buggy airs会删除起点位置相同绑定音符不同的多条Airslide和很长的airslide", "ai屎山，需要改底层解决");
            AppendEntry(sb, "提issue/pr/修ai屎", "QQ 1084701403");

            AppendSection(sb, "帮助");
            AppendEntry(sb, "插件说明", "咪！");

            return sb.ToString();
        }

        private static void AppendSection(StringBuilder sb, string title)
        {
            sb.AppendLine("> " + title + " <");
        }

        private static void AppendEntry(StringBuilder sb, string name, string description)
        {
            sb.AppendLine("[" + name + "]");
            sb.AppendLine(description);
            sb.AppendLine();
        }
    }
}
