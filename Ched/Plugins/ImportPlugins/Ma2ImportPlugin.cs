using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Components.Importer;
using Ched.Localization;

namespace Ched.Plugins
{
    public class Ma2ImportPlugin : IScoreBookImportPlugin
    {
        public string DisplayName => PluginStrings.Ma2Format;

        public string FileFilter => $"{PluginStrings.Ma2Format}|*.ma2";

        public Core.ScoreBook Import(IScoreBookImportPluginArgs args)
        {
            var importer = new Ma2Importer();
            return importer.Import(args.Stream);
        }
    }
}
