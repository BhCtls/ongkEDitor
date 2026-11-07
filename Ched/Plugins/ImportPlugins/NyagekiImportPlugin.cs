using Ched.Components.Importer;

namespace Ched.Plugins
{
    public class NyagekiImportPlugin : IScoreBookImportPlugin
    {
        public string DisplayName => "OngekiFumenEditor NYAGEKI";

        public string FileFilter => "OngekiFumenEditor NYAGEKI|*.nyageki";

        public Core.ScoreBook Import(IScoreBookImportPluginArgs args)
        {
            var importer = new NyagekiImporter();
            return importer.Import(args.Stream, message =>
                args.ReportDiagnostic(new Diagnostic(DiagnosticSeverity.Warning, message)));
        }
    }
}
