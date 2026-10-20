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
    public class NosImportPlugin : IScoreBookImportPlugin
    {
        public string DisplayName => PluginStrings.NosFormat;

        public string FileFilter => $"{PluginStrings.NosFormat}|*.xml";

        public Core.ScoreBook Import(IScoreBookImportPluginArgs args)
        {
            string tempPath = Path.GetTempFileName() + ".xml";
            try
            {
                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
                {
                    args.Stream.CopyTo(fs);
                }
                var importer = new NosImporter();
                return importer.ImportNos(tempPath);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }
    }
}
