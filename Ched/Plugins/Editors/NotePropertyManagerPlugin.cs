using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ched.Core;
using Ched.Core.Notes;
using Ched.Localization;

namespace Ched.Plugins
{
    public class NotePropertyManagerPlugin : IScorePlugin
    {
        public string DisplayName => PluginStrings.NotePropertyManager;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();

            int selMinTick = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int selMaxTick = Math.Max(range.StartTick, range.StartTick + range.Duration);
            int selLaneStart = range.StartLaneIndex;
            int selLaneEnd = range.StartLaneIndex + range.SelectedLanesCount;

            using (var form = new NotePropertyForm(score, selMinTick, selMaxTick, selLaneStart, selLaneEnd))
            {
                if (form.ShowDialog() != DialogResult.OK) return;
                args.UpdateScore(score);
            }
        }
    }
}
