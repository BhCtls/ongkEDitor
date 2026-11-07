using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Plugins
{
    public class ScoreBookImportPluginArgs : IScoreBookImportPluginArgs
    {
        private readonly List<Diagnostic> _diagnostics = new List<Diagnostic>();
        public IReadOnlyCollection<Diagnostic> Diagnostics => _diagnostics;
        public Stream Stream { get; }

        /// <summary>导入的文件路径（工程文件里的相对路径以它所在的文件夹为基准）。不是从文件导入时为 null。</summary>
        public string FilePath { get; }

        /// <summary>插件找到的音乐文件（例如 OngekiFumenEditor 工程里的 AudioFilePath）。导入后设为当前音源；为 null 时不变。</summary>
        public string MusicFilePath { get; set; }

        public ScoreBookImportPluginArgs(Stream stream) : this(stream, null)
        {
        }

        public ScoreBookImportPluginArgs(Stream stream, string filePath)
        {
            Stream = stream;
            FilePath = filePath;
        }

        public void ReportDiagnostic(Diagnostic diagnostic)
        {
            _diagnostics.Add(diagnostic);
        }
    }
}
