using System;
using System.Linq;
using System.Windows.Forms;

using Ched.Configuration;
using Ched.Core;

namespace Ched.UI
{
    /// <summary>
    /// 选区教程：选区内有音符时，在标题栏随机显示一条提示。可在帮助菜单关闭。
    /// </summary>
    public partial class MainForm : Form
    {
        /// <summary>
        /// 提示文字，一行一条，随机显示。
        /// </summary>
        private static readonly string[] SelectionTips =
        {
            "onEDitor使用slide-curve手柄以拟合曲线slide，但必须经过c2s检查后才能被官方识别。",
            "onEDitor对于airSlide/Crush，需要在音符属性管理器插件中调整高度，颜色等信息。",
            "ched内，airSlide可使用airSlide添加不可见节点，或用airAction添加可见节点。",
            "对于导出，部分支持/不支持：官方格式设置音源延迟，彩色slide中线/airslide/air（pink和green色的air/airslide可以导出官方格式，但不等于umiguri的invert air）",
            "对于写谱，部分支持/不支持：timeline时间线（官方以SLA note和插入速度代用）",
            "音符属性管理器：批量修改选区内音符属性。",
            "音符属性管理器：air的通常高度是5(取值1-20)，游戏内可读取的最小QuantizeTick是5",
            "音符属性管理器：进一步详细的编排请前往Margrete",
            "事件管理器：编辑 BPM、拍号、变速等事件。",
            "事件移动：按小节或拍数移动当前光标之后的谱面事件，用于整体调整事件时间。",
            "蓝条蛇形类推：根据蓝条开头的等间隔节点样式，在选区内自动补齐后续节点；循环节不包含起点。",
            "蓝条噪声类推：保持选区内蓝条的首节点、尾节点和总时长不变，按每小节 128 等分重新生成隐藏中继点，轨道左右严格交替摆动，形成噪音型蓝条。",
            "蓝条连接：把选区内尾首相接的一对一蓝条强制连接成一条。",
            "蓝条合并：简单slide合并，把选区内终点和起点相同的蓝条拼接成一条。",
            "蓝条拆分：在当前光标所在 tick 处分割穿过该位置且已有节点的蓝条。",
            "蓝条反转：上下翻转slide。",
            "蓝条转 Damage：蓝条按中继点而非固定时间转换为一组Damage。",
            "蓝条打孔：以当前框选的时间和轨道范围为孔洞，在穿过该区域的蓝条上插入隐藏节点并避开选区。",
            "蓝条修剪：让蓝条避让指定轨道范围。",
            "选区删除出界：选区删除出界。不选区则二次确认是否整理全谱面。",
            "选区左镜像：按 lane 8 为中心生成左镜像用宽度。",
            "Combo 计算：统计物量，口径与 OGKR 导出的 T_TOTAL 一致（HOLD 判定间隔为估计值，仅供参考）。",
            "图片转 Slide(Beta)：将图片转换为Slide。目前在优化中。而且，本插件按格拟合，有时需手动调整以匹配斜率。",
            "图片转 Crush(没做)：将图片转换为16width*20height Crush。目前在优化中。可以自己以0.5高度点击对应格点。",
            "C2S 谱面：可导入音击谱面（仅保留采音、bpm数据、彩色线数据等）",
            "C2S检查·曲线烘焙：烘焙 Slide-Curve 曲线控制点；Slide-Fit 会转换为两条交叉编织的 zigzag Slide。",
            "C2S检查·去除重复短音符：删除完全重叠的 Tap / ExTap / Flick 。如果宽度被内包了不清理",
            "C2S检查·金头Marker：标注ExHold/ExSlide",
            "C2S检查·宽度检查：检查并警告音符宽度超过 16。目前官谱不允许宽度>16",
            "Slide-Curve拟合出了奇异搞笑的slide：Slide-Curve需要前后为【可见节点】。",
            "提issue/pr/修ai屎：QQ 1084701403",
        };

        /// <summary>提示在标题栏停留的时长（毫秒）。</summary>
        private const int SelectionTipDuration = 8000;

        /// <summary>拖动框选时选区会连续变化，停下这么久（毫秒）之后再判断。</summary>
        private const int SelectionTipSettleDelay = 500;

        private readonly Random selectionTipRandom = new Random();
        private Timer selectionTipSettleTimer;
        private Timer selectionTipDisplayTimer;
        private string baseTitle = string.Empty;
        private string currentSelectionTip;
        private int lastSelectionTipIndex = -1;

        private void SetupSelectionTips()
        {
            selectionTipSettleTimer = new Timer { Interval = SelectionTipSettleDelay };
            selectionTipSettleTimer.Tick += (s, e) =>
            {
                selectionTipSettleTimer.Stop();
                TryShowSelectionTip();
            };

            selectionTipDisplayTimer = new Timer { Interval = SelectionTipDuration };
            selectionTipDisplayTimer.Tick += (s, e) => HideSelectionTip();

            NoteView.SelectedRangeChanged += (s, e) =>
            {
                if (currentSelectionTip != null) return; // 正在显示的提示不打断
                selectionTipSettleTimer.Stop();
                selectionTipSettleTimer.Start();
            };

            FormClosed += (s, e) =>
            {
                selectionTipSettleTimer.Dispose();
                selectionTipDisplayTimer.Dispose();
            };
        }

        private void TryShowSelectionTip()
        {
            if (!ApplicationSettings.Default.ShowSelectionTips || SelectionTips.Length == 0) return;
            if (currentSelectionTip != null || NoteView.SelectedRange.SelectedLanesCount == 0) return;
            if (!HasAnyNote(NoteView.GetSelectedNotes())) return;

            // 随机一条，避免和上一条重复
            int index = selectionTipRandom.Next(SelectionTips.Length);
            if (index == lastSelectionTipIndex && SelectionTips.Length > 1) index = (index + 1) % SelectionTips.Length;
            lastSelectionTipIndex = index;

            currentSelectionTip = SelectionTips[index];
            RefreshTitle();
            selectionTipDisplayTimer.Start();
        }

        /// <summary>
        /// 撤下正在显示的提示（显示时间到，或关闭教程弹出时）。
        /// </summary>
        private void HideSelectionTip()
        {
            selectionTipSettleTimer.Stop();
            selectionTipDisplayTimer.Stop();
            currentSelectionTip = null;
            RefreshTitle();
        }

        private void RefreshTitle()
        {
            Text = currentSelectionTip == null ? baseTitle : "提示：" + currentSelectionTip + " - " + baseTitle;
        }

        /// <summary>
        /// 集合内是否有音符（选区教程、从选区新建模板共用）。
        /// </summary>
        private static bool HasAnyNote(NoteCollection c)
        {
            return c.GetShortNotes().Any() || c.Holds.Count > 0 || c.Slides.Count > 0 || c.Slas.Count > 0
                || c.Crushes.Count > 0 || c.Lines.Count > 0 || c.LineChips.Count > 0 || c.LineLongs.Count > 0
                || c.Bullets.Count > 0;
        }
    }
}
