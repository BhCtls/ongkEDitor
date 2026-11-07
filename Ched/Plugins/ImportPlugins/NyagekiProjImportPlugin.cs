using System;
using System.IO;
using System.Text;
using System.Windows.Forms;

using Newtonsoft.Json.Linq;

using Ched.Components.Importer;

namespace Ched.Plugins
{
    /// <summary>
    /// OngekiFumenEditor 的工程文件（.nyagekiProj，JSON）。工程本身不含谱面：FumenFilePath 指向谱面文件（.ogkr / .nyageki），
    /// AudioFilePath 指向音乐。相对路径以工程文件所在的文件夹为基准；找不到谱面文件时让用户选择实际的谱面文件。
    /// 工程里其余的内容（编辑器设置、变速组树等）不导入。
    /// </summary>
    public class NyagekiProjImportPlugin : IScoreBookImportPlugin
    {
        public string DisplayName => "OngekiFumenEditor Project";

        public string FileFilter => "OngekiFumenEditor Project|*.nyagekiProj";

        public Core.ScoreBook Import(IScoreBookImportPluginArgs args)
        {
            JObject project;
            using (var reader = new StreamReader(args.Stream, Encoding.UTF8, true, 4096, leaveOpen: true))
            {
                project = JObject.Parse(reader.ReadToEnd());
            }

            var pluginArgs = args as ScoreBookImportPluginArgs;
            string projectDir = string.IsNullOrEmpty(pluginArgs?.FilePath) ? null : Path.GetDirectoryName(pluginArgs.FilePath);
            void warn(string message) => args.ReportDiagnostic(new Diagnostic(DiagnosticSeverity.Warning, message));

            string fumenPath = FindFile((string)project["FumenFilePath"], projectDir) ?? SelectFumenFile((string)project["FumenFilePath"], projectDir);
            if (fumenPath == null)
                throw new OperationCanceledException("没有选择谱面文件，已取消导入。");

            Core.ScoreBook book;
            using (var stream = File.OpenRead(fumenPath))
            {
                book = Path.GetExtension(fumenPath).Equals(".nyageki", StringComparison.OrdinalIgnoreCase)
                    ? new NyagekiImporter().Import(stream, warn)
                    : new OgkrImporter().Import(stream, warn);
            }

            string audio = (string)project["AudioFilePath"];
            if (!string.IsNullOrWhiteSpace(audio))
            {
                string audioPath = FindFile(audio, projectDir);
                if (audioPath == null)
                    warn("找不到工程引用的音乐文件：" + audio);
                else if (pluginArgs != null)
                    pluginArgs.MusicFilePath = audioPath;
            }
            return book;
        }

        /// <summary>
        /// 工程里记录的路径：绝对路径原样使用，相对路径以工程所在的文件夹为基准；
        /// 都不存在时再找工程文件夹里的同名文件（工程从别的电脑拷来、记录的是那边的绝对路径时）。找不到返回 null。
        /// </summary>
        private static string FindFile(string recorded, string projectDir)
        {
            if (string.IsNullOrWhiteSpace(recorded)) return null;
            try
            {
                string path = Path.IsPathRooted(recorded) || projectDir == null ? recorded : Path.Combine(projectDir, recorded);
                if (File.Exists(path)) return Path.GetFullPath(path);
                if (projectDir != null)
                {
                    string sameName = Path.Combine(projectDir, Path.GetFileName(recorded));
                    if (File.Exists(sameName)) return sameName;
                }
            }
            catch (ArgumentException)
            {
                // 路径里有非法字符
            }
            return null;
        }

        /// <summary>工程不含谱面，引用的谱面文件找不到时让用户选择实际的谱面文件。取消时返回 null。</summary>
        private static string SelectFumenFile(string recorded, string projectDir)
        {
            string name = string.IsNullOrWhiteSpace(recorded) ? "（工程里没有记录）" : recorded;
            MessageBox.Show(
                "OngekiFumenEditor 的工程文件不包含谱面，只记录谱面文件的位置：" + name + Environment.NewLine +
                "在工程所在的文件夹里找不到这个文件，请选择实际的谱面文件（.ogkr / .nyageki）。",
                Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Information);

            using (var dialog = new OpenFileDialog
            {
                Title = "选择谱面文件",
                Filter = "OngekiFumenEditor 谱面|*.ogkr;*.nyageki|Ongeki OGKR|*.ogkr|OngekiFumenEditor NYAGEKI|*.nyageki",
                InitialDirectory = projectDir ?? "",
                FileName = string.IsNullOrWhiteSpace(recorded) ? "" : Path.GetFileName(recorded)
            })
            {
                return dialog.ShowDialog() == DialogResult.OK ? dialog.FileName : null;
            }
        }
    }
}
