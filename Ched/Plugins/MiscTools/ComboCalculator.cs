﻿using System;
using System.Text;
using System.Windows.Forms;

using Ched.Components.Ongeki;
using Ched.Core;
using Ched.Core.Ongeki;
using Ched.Localization;

namespace Ched.Plugins
{
    /// <summary>
    /// 统计当前谱面的物量。
    /// </summary>
    public class ComboCalculator : IScorePlugin
    {
        public string DisplayName => PluginStrings.ComboCalculator;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();

            // 导出前会先去除重复的短音符，这里保持一致
            new OngekiChartPreprocessor().RemoveDuplicatedShortNotes(new ScoreBook { Score = score });
            var stats = OngekiStatistics.Calculate(score.Notes, score.TicksPerBeat);

            var sb = new StringBuilder();
            sb.AppendLine(string.Format("TOTAL: {0}", stats.Total));
            sb.AppendLine(string.Format("TAP: {0}", stats.Tap));
            sb.AppendLine(string.Format("HOLD: {0}", stats.Hold));
            sb.AppendLine(string.Format("SIDE: {0}", stats.Side));
            sb.AppendLine(string.Format("SHOLD: {0}", stats.SideHold));
            sb.AppendLine(string.Format("FLICK: {0}", stats.Flick));
            sb.AppendLine(string.Format("BELL(not included in TOTAL): {0} ", stats.Bell));

            MessageBox.Show(sb.ToString(), DisplayName);
        }
    }
}
