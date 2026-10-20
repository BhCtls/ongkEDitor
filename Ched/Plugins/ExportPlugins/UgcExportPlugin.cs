using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Components.Exporter;
using Ched.Localization;

namespace Ched.Plugins
{
    public class UgcExportPlugin : IScoreBookExportPlugin
    {
        public string DisplayName => PluginStrings.UgcFormat;

        public string FileFilter => $"{PluginStrings.UgcFormat}|*.ugc";

        public void Export(IScoreBookExportPluginArgs args)
        {
            var book = args.GetScoreBook();
            var exporter = new UgcExporter();

            // 从谱面中读取音源延迟(秒)，未设置时保持默认 0
            if (book.ExportArgs != null
                && book.ExportArgs.TryGetValue(UgcExporter.BgmOffsetExportArgKey, out string raw)
                && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double offset))
            {
                exporter.BgmOffsetSeconds = offset;
            }

            exporter.Export(args.Stream, book);
        }
    }
}
