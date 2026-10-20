using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using Ched.Components.Exporter;
using Ched.Localization;

namespace Ched.Plugins
{
    public class C2sExportPlugin : IScoreBookExportPlugin
    {
        public string DisplayName => PluginStrings.C2sFormat;
        public string FileFilter => $"{PluginStrings.C2sFormat}|*.c2s";

        public void Export(IScoreBookExportPluginArgs args)
        {
            var book = args.GetScoreBook();
            // C2sExporter 的 ExportC2sFormat 只支持文件路径，临时文件方案
            string tempPath = Path.GetTempFileName() + ".c2s";
            try
            {
                var exporter = new C2sExporter
                {
                    TicksPerBeat = book.Score.TicksPerBeat
                };
                exporter.ExportC2sFormat(tempPath, book);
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
