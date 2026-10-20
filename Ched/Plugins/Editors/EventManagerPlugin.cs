using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ched.Core;
using Ched.Core.Events;
using Ched.Localization;

namespace Ched.Plugins
{
    public class EventManagerPlugin : IScorePlugin
    {
        public string DisplayName => PluginStrings.EventManager;

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();

            using (var form = new EventManageForm(score))
            {
                if (form.ShowDialog() != DialogResult.OK) return;
                // 修改已直接在 form 的 OK 处理中写回 score 对象了
                args.UpdateScore(score);
            }
        }
    }
}
