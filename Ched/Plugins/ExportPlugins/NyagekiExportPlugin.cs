using Ched.Components.Exporter;

namespace Ched.Plugins
{
    public class NyagekiExportPlugin : IScoreBookExportPlugin
    {
        public string DisplayName => "OngekiFumenEditor NYAGEKI";

        public string FileFilter => "OngekiFumenEditor NYAGEKI|*.nyageki";

        public void Export(IScoreBookExportPluginArgs args)
        {
            var exporter = new NyagekiExporter();
            exporter.Export(args.Stream, args.GetScoreBook());
            foreach (var warning in exporter.Warnings)
                args.ReportDiagnostic(new Diagnostic(DiagnosticSeverity.Warning, warning));
        }
    }
}
