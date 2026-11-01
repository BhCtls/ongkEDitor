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
            "曲线Slide需按Tab键/Ongeki Check反应",
            "单击粉色曲线手柄切换拟合函数",
            "",
            "",
            "",
            "选区右键批量修改属性",
            "长按子弹滚轮调速",
            "长按子弹滚轮调速",
            "子弹必须挂在Damage上",
            "note必须挂在三色线上",
            "子弹必须挂在Damage上",
            "note必须挂在三色线上",
            "长按子弹滚轮调速",
            "单击子弹切换类型",
            "蓝条插件可用于三色线、墙壁",
            "",
            "",
            "",
            "笔模式右键三色线可以选择隐藏某个颜色",
            "笔模式右键三色线可以选择隐藏某个颜色",
            "笔模式右键三色线可以选择隐藏某个颜色",
            "在帮助菜单关闭这里的tips",
            "在帮助菜单关闭这里的tips",
            "",
            "",
            "蛇形类推：根据蓝条开头的等间隔节点样式，在选区内自动补齐后续节点；循环节不包含起点。",
            "噪声类推：轨道左右严格交替摆动，形成噪音型蓝条。",
            "蓝条连接：把选区内尾首相接的一对一蓝条强制连接成一条。",
            "",
            "",
            "",
            "蓝条拆分：在当前光标所在 tick 处分割穿过该位置且已有节点的蓝条。",
            "蓝条反转：上下翻转slide。",
            "蓝条转 Damage：蓝条按中继点而非固定时间转换为一组Damage。",
            "",
            "",
            "",
            "蓝条打孔：以当前框选的时间和轨道范围为孔洞，在穿过该区域的蓝条上插入隐藏节点并避开选区。",
            "蓝条修剪：让蓝条避让指定轨道范围。",
            "选区删除出界：选区删除出界。不选区则二次确认是否整理全谱面。",
            "",
            "",
            "",
            "提issue/pr/修ai屎：QQ 1084701403",
            "提issue/pr/修ai屎：QQ 1084701403",
            "提issue/pr/修ai屎：QQ 1084701403"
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
            Text = currentSelectionTip == null ? baseTitle : currentSelectionTip + " " + baseTitle;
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
