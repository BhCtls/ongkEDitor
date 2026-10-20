using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Components.Importer;
using Ched.Localization;

namespace Ched.Plugins
{
    public class UgcImportPlugin : IScoreBookImportPlugin
    {
        public string DisplayName => PluginStrings.UgcFormat;

        public string FileFilter => $"{PluginStrings.UgcFormat}|*.ugc";

        public Core.ScoreBook Import(IScoreBookImportPluginArgs args)
        {
            var importer = new UgcImporter();
            return importer.Import(args.Stream);
        }
    }
}
