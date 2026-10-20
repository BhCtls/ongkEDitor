using Ched.Components.Importer;

namespace Ched.Plugins
{
    public class OgkrImportPlugin : IScoreBookImportPlugin
    {
        public string DisplayName => "Ongeki OGKR";

        public string FileFilter => "Ongeki OGKR|*.ogkr";

        public Core.ScoreBook Import(IScoreBookImportPluginArgs args)
        {
            var importer = new OgkrImporter();
            return importer.Import(args.Stream, message =>
                args.ReportDiagnostic(new Diagnostic(DiagnosticSeverity.Warning, message)));
        }
    }
}
