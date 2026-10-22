using System;
using System.Windows.Forms;

using Ched.Localization;

namespace Ched.Plugins
{
    /// <summary>
    /// 删除脱绑音符：宿主（Slide / PATTERN HOLD / Line）已不在谱面上的 CHIP / LONG。
    /// </summary>
    public class OrphanLineNoteRemover : IScorePlugin
    {
        public string DisplayName => PluginStrings.OrphanLineNoteRemover;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            int removed = score.Notes.RemoveOrphanLineNotes();
            if (removed > 0) args.UpdateScore(score);
            MessageBox.Show(string.Format("已删除 {0} 个脱绑音符。", removed), DisplayName);
        }
    }
}
