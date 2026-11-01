using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

using Ched.Configuration;

namespace Ched.UI
{
    /// <summary>
    /// 选区教程：选区内有音符时，在标题栏临时显示一条相关提示。
    /// 每条提示每次启动只显示一次；可在帮助菜单关闭（<see cref="ApplicationSettings.ShowSelectionTips"/>）。
    /// </summary>
    public partial class MainForm : Form
    {
        /// <summary>拖动框选时选区会连续变化，停下这么久（毫秒）之后再判断。</summary>
        private const int SelectionTipSettleDelay = 500;

        private readonly HashSet<HelpText.SelectionTip> shownSelectionTips = new HashSet<HelpText.SelectionTip>();
        private Timer selectionTipSettleTimer;
        private Timer selectionTipDisplayTimer;
        private string baseTitle = string.Empty;
        private string currentSelectionTip;

        private void SetupSelectionTips()
        {
            selectionTipSettleTimer = new Timer { Interval = SelectionTipSettleDelay };
            selectionTipSettleTimer.Tick += (s, e) =>
            {
                selectionTipSettleTimer.Stop();
                TryShowSelectionTip();
            };

            selectionTipDisplayTimer = new Timer();
            selectionTipDisplayTimer.Tick += (s, e) =>
            {
                selectionTipDisplayTimer.Stop();
                currentSelectionTip = null;
                RefreshTitle();
            };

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
            if (!ApplicationSettings.Default.ShowSelectionTips) return;
            if (currentSelectionTip != null || NoteView.SelectedRange.SelectedLanesCount == 0) return;

            var selected = NoteView.GetSelectedNotes();
            if (!HelpText.HasAnyNote(selected)) return;

            var tip = HelpText.SelectionTips.FirstOrDefault(p => !shownSelectionTips.Contains(p) && p.Applies(selected));
            if (tip == null) return;

            shownSelectionTips.Add(tip);
            currentSelectionTip = tip.Text;
            RefreshTitle();

            // 字越多停留越久：4～12 秒
            selectionTipDisplayTimer.Interval = (int)(1000 * Math.Min(12, Math.Max(4, 2 + tip.Text.Length * 0.15)));
            selectionTipDisplayTimer.Start();
        }

        /// <summary>
        /// 立即撤下正在显示的提示（关闭教程弹出时）。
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
    }
}
