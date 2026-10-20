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
    public class C2sImportPlugin : IScoreBookImportPlugin
    {
        public string DisplayName => PluginStrings.C2sFormat;

        public string FileFilter => $"{PluginStrings.C2sFormat}|*.c2s";

        public Core.ScoreBook Import(IScoreBookImportPluginArgs args)
        {
            var importer = new C2sImporter();
            return importer.Import(args.Stream);
        }
    }
}
