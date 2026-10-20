using Ched.Components.Exporter;

namespace Ched.Plugins
{
    public class OgkrExportPlugin : IScoreBookExportPlugin
    {
        public string DisplayName => "Ongeki OGKR";

        public string FileFilter => "Ongeki OGKR|*.ogkr";

        public void Export(IScoreBookExportPluginArgs args)
        {
            var exporter = new OgkrExporter();
            exporter.Export(args.Stream, args.GetScoreBook());
            foreach (var warning in exporter.Warnings)
                args.ReportDiagnostic(new Diagnostic(DiagnosticSeverity.Warning, warning));
        }
    }
}
