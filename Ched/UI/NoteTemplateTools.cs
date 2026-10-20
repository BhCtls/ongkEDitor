using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

using Ched.Core;
using Ched.Core.Notes;
using Ched.Networking;

using Newtonsoft.Json;

namespace Ched.UI
{
    /// <summary>
    /// 一个插入菜单下的「模板」条目：名称 + 该模板的音符片段 JSON。
    /// 片段 JSON 采用 ched 网络接口（/api/selection 的 notes）暴露的格式，即 Ched.Core.NoteCollection 的序列化。
    /// </summary>
    [JsonObject(MemberSerialization.OptIn)]
    public class NoteTemplate
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("json")]
        public string Json { get; set; }

        public NoteTemplate() { }

        public NoteTemplate(string name, string json)
        {
            Name = name;
            Json = json;
        }
    }

    /// <summary>
    /// 模板的磁盘存取（工作目录 templates.json）。内置模板1/2 = CRUSH A/B，首次运行时写入。
    /// </summary>
    public static class NoteTemplateStore
    {
        public static readonly string FileName = "templates.json";
        private static readonly object SyncRoot = new object();

        /// <summary>
        /// 读取全部模板；文件不存在或为空时写入默认内置模板（1/2 = CRUSH A/B）。
        /// </summary>
        public static List<NoteTemplate> Load()
        {
            lock (SyncRoot)
            {
                if (!File.Exists(FileName))
                {
                    var seeds = BuildDefaults();
                    SaveUnsafe(seeds);
                    return seeds;
                }

                try
                {
                    var list = JsonConvert.DeserializeObject<List<NoteTemplate>>(File.ReadAllText(FileName));
                    if (list == null || list.Count == 0)
                    {
                        list = BuildDefaults();
                        SaveUnsafe(list);
                    }
                    return list;
                }
                catch (Exception)
                {
                    return BuildDefaults();
                }
            }
        }

        /// <summary>
        /// 追加一个新模板并写盘。
        /// </summary>
        public static void Add(NoteTemplate template)
        {
            lock (SyncRoot)
            {
                var list = Load();
                list.Add(template);
                SaveUnsafe(list);
            }
        }

        private static void SaveUnsafe(List<NoteTemplate> list)
        {
            File.WriteAllText(FileName, JsonConvert.SerializeObject(list, Formatting.Indented));
        }

        /// <summary>
        /// 默认内置模板：只有「蜘蛛丝那里」——两侧边缘(0 与最后lane)的三层 crush 蛛网墙，
        /// 以 40tick 起/伏、400tick 平的栅栏在 1 小节(1920tick)内循环。
        /// 相对片段(起点 0)，插入时由外部平移到当前 tick/lane。
        /// </summary>
        public static List<NoteTemplate> BuildDefaults()
        {
            var collection = new Core.NoteCollection();
            int leftLane = 0;
            int rightLane = Constants.LanesCount - 1; // 15
            // 每条"上/下/平"段 每个 lane 以基准 {1,4,7} 起三根 crush 线(高度 +amp)。
            void Fence(int start, int len, int amp, bool rising)
            {
                int end = start + len;
                foreach (int lane in new[] { leftLane, rightLane })
                {
                    foreach (int k in new[] { 1, 4, 7 })
                    {
                        float h0 = rising ? k : k + amp;
                        float h1 = rising ? k + amp : k;
                        collection.Crushes.Add(MakeCrush(start, end, lane, h0, h1));
                    }
                }
            }

            const int unit = 480;   // 两栅栏间隔(整小节 1920/4)
            const int rise = 40;    // 上/下每段 40 tick
            // 4 个栅栏共 1 小节(1920 tick)：每栅栏 = 上40 / 下40 / 平400
            for (int m = 0; m < 4; m++)
            {
                int t = m * unit;
                Fence(t, rise, amp: 2, rising: true);          // 上 [t, t+40]  k→k+2
                Fence(t + rise, rise, amp: 2, rising: false);  // 下 [t+40, t+80] k+2→k
                Fence(t + rise * 2, unit - rise * 2, amp: 0, rising: true); // 平 [t+80, t+480] k→k
            }

            return new List<NoteTemplate>
            {
                new NoteTemplate("蜘蛛丝那里", SelectionApiSerializer.SerializeFragment(collection))
            };
        }

        // 生成一段单 CrushLane(宽1)CRUSH 的片段元素
        private static Crush MakeCrush(int startTick, int endTick, int laneIndex, float startHeight, float endHeight)
        {
            var crush = new Crush { QuantizeTick = 0 };
            crush.CrushLanes.Add(new CrushLane
            {
                StartTick = startTick,
                EndTick = endTick,
                StartLaneIndex = laneIndex,
                EndLaneIndex = laneIndex,
                StartWidth = 1,
                EndWidth = 1,
                StartHeight = startHeight,
                EndHeight = endHeight
            });
            crush.RegenerateNotes();
            return crush;
        }

        /// <summary>
        /// 解析模板 JSON（完整 /api/selection 模型或纯片段）为音符集合。
        /// </summary>
        public static Core.NoteCollection ParseFragment(string json)
        {
            return SelectionApiSerializer.DeserializeFragment(json);
        }
    }

    /// <summary>
    /// 「新建模板」对话框：为当前选区创建的模板命名。
    /// 纯代码构建，不依赖 Designer/resx。
    /// </summary>
    internal sealed class NoteTemplateNameForm : Form
    {
        private readonly TextBox nameBox;
        private readonly HashSet<string> existingNames;

        public string TemplateName => nameBox.Text.Trim();

        public NoteTemplateNameForm(IEnumerable<string> existingNames)
        {
            this.existingNames = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);
            Text = "从选区新建模板";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(420, 112);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);

            string suggestedName = "新模板";
            for (int suffix = 2; this.existingNames.Contains(suggestedName); suffix++)
                suggestedName = "新模板" + suffix;

            nameBox = new TextBox()
            {
                Location = new Point(70, 20),
                Size = new Size(334, 23),
                Text = suggestedName
            };

            var nameLabel = new Label()
            {
                Text = "名称",
                Location = new Point(14, 23),
                AutoSize = true
            };

            var okButton = new Button() { Text = "保存", DialogResult = DialogResult.OK, Location = new Point(232, 68), Size = new Size(80, 28) };
            var cancelButton = new Button() { Text = "取消", DialogResult = DialogResult.Cancel, Location = new Point(324, 68), Size = new Size(80, 28) };
            okButton.Click += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(TemplateName))
                {
                    MessageBox.Show(this, "请填写模板名称。", Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    DialogResult = DialogResult.None;
                }
                else if (this.existingNames.Contains(TemplateName))
                {
                    MessageBox.Show(this, "模板名称已存在，请换一个名称。", Program.ApplicationName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    DialogResult = DialogResult.None;
                }
            };

            Controls.AddRange(new Control[] { nameBox, nameLabel, okButton, cancelButton });
            AcceptButton = okButton;
            CancelButton = cancelButton;
        }
    }
}
