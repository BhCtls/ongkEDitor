using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Components.Exporter;
using Ched.Localization;

namespace Ched.Plugins
{
    public class NosExportPlugin : IScoreBookExportPlugin
    {
        public string DisplayName => PluginStrings.NosFormat;

        public string FileFilter => $"{PluginStrings.NosFormat}|*.xml";

        public void Export(IScoreBookExportPluginArgs args)
        {
            var book = args.GetScoreBook();
            string tempPath = Path.GetTempFileName() + ".xml";
            try
            {
                var exporter = new NosExporter();
                exporter.Export(tempPath, book);
                using (var fs = new FileStream(tempPath, FileMode.Open, FileAccess.Read))
                {
                    fs.CopyTo(args.Stream);
                }
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }
    }
}
