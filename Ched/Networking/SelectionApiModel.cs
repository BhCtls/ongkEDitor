using System;
using System.Security.Cryptography;
using System.Text;

using Ched.Core;
using Ched.Core.Notes;
using Ched.UI;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace Ched.Networking
{
    [JsonObject(MemberSerialization.OptIn)]
    public class SelectionApiModel
    {
        [JsonProperty]
        public int ApiVersion { get; set; } = 1;

        [JsonProperty]
        public int TicksPerBeat { get; set; }

        [JsonProperty]
        public SelectionRangeModel Selection { get; set; }

        [JsonProperty]
        public string Revision { get; set; }

        [JsonProperty]
        public NoteCollection Notes { get; set; }
    }

    [JsonObject(MemberSerialization.OptIn)]
    public class SelectionRangeModel
    {
        [JsonProperty]
        public int StartTick { get; set; }

        [JsonProperty]
        public int Duration { get; set; }

        [JsonProperty]
        public int StartLaneIndex { get; set; }

        [JsonProperty]
        public int SelectedLanesCount { get; set; }

        public static SelectionRangeModel FromSelectionRange(SelectionRange range)
        {
            return new SelectionRangeModel()
            {
                StartTick = range.StartTick,
                Duration = range.Duration,
                StartLaneIndex = range.StartLaneIndex,
                SelectedLanesCount = range.SelectedLanesCount
            };
        }
    }

    public static class SelectionApiSerializer
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings()
        {
            ReferenceLoopHandling = ReferenceLoopHandling.Serialize,
            PreserveReferencesHandling = PreserveReferencesHandling.Objects,
            TypeNameHandling = TypeNameHandling.Auto,
            Formatting = Formatting.Indented,
            SerializationBinder = new ChedTypeBinder()
        };

        public static string Serialize(SelectionApiModel model)
        {
            return JsonConvert.SerializeObject(model, Settings);
        }

        public static SelectionApiModel Deserialize(string json)
        {
            return JsonConvert.DeserializeObject<SelectionApiModel>(json, Settings);
        }

        /// <summary>
        /// 将一段音符集合序列化为与网络接口 /api/selection 中 notes 同构的 JSON 片段。
        /// 片段以自身原点（首个音符 tick=0/最小 lane）为准，插入时由外部平移到目标位置。
        /// </summary>
        public static string SerializeFragment(NoteCollection notes)
        {
            return JsonConvert.SerializeObject(notes ?? throw new ArgumentNullException(nameof(notes)), Settings);
        }

        /// <summary>
        /// 将用户粘贴的 JSON 规整成音符集合片段，兼容 Slide / Crush 等各类音符。
        /// 兼容两种输入：
        ///   1) 完整 SelectionApiModel JSON（/api/selection 输出）——直接取其中 &quot;Notes&quot; 子树；
        ///   2) 纯音符集合 JSON（network 接口 notes 同构）。
        /// 只反序列化 notes 子树本身，不经过顶层模型，从而避免顶层模型引入的反序列化差异。
        /// </summary>
        public static NoteCollection DeserializeFragment(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("JSON 不能为空。");
            string text = json.Trim();
            string notesText;
            try
            {
                var root = JObject.Parse(text);
                // 优先取完整模型的 Notes 子树；否则把整段当作纯音符集合片段。
                JToken notesToken = null;
                if (root.TryGetValue("Notes", StringComparison.OrdinalIgnoreCase, out notesToken))
                    notesText = notesToken.ToString(Formatting.None);
                else
                    notesText = text;
            }
            catch (JsonException)
            {
                // JObject.Parse 失败（很可能正文被截断 / 非 JSON）时给出明确提示原样抛出外层。
                throw new JsonReaderException("模板 JSON 不完整或格式错误（unexpected end when deserializing object）。请粘贴完整内容。");
            }

            var collection = JsonConvert.DeserializeObject<NoteCollection>(notesText, Settings);
            ValidateFragment(collection);
            return collection;
        }

        private static void ValidateFragment(NoteCollection notes)
        {
            if (notes == null) throw new ArgumentException("音符集合不能为空。");

            void Check(int tick, int laneIndex, int width, string name)
            {
                if (tick < 0) throw new ArgumentException(name + " tick 不能为负数。");
                if (width < 1 || width > Constants.LaneExtCount) throw new ArgumentException(name + " width 超出范围。");
                if (laneIndex < Constants.LaneMin || laneIndex + width > Constants.LaneMaxExclusive)
                    throw new ArgumentException(name + " laneIndex 超出范围。");
            }

            foreach (var note in notes.GetShortNotes()) Check(note.Tick, note.LaneIndex, note.Width, "短音符");
            foreach (var hold in notes.Holds) Check(hold.StartTick, hold.LaneIndex, hold.Width, "HOLD");
            foreach (var slide in notes.Slides)
            {
                Check(slide.StartTick, slide.StartLaneIndex, slide.StartWidth, "SLIDE");
                foreach (var step in slide.StepNotes) Check(slide.StartTick + step.TickOffset, step.LaneIndex, step.Width, "SLIDE 节点");
            }
            foreach (var sla in notes.Slas) Check(sla.StartTick, sla.LaneIndex, sla.Width, "SLA");
            foreach (var crush in notes.Crushes)
            {
                if (crush.CrushLanes.Count == 0) throw new ArgumentException("CRUSH 至少需要一段 CrushLane。");
                foreach (var lane in crush.CrushLanes)
                {
                    Check(lane.StartTick, lane.StartLaneIndex, lane.StartWidth, "CRUSH 起点");
                    Check(lane.EndTick, lane.EndLaneIndex, lane.EndWidth, "CRUSH 终点");
                    if (lane.EndTick < lane.StartTick) throw new ArgumentException("CRUSH 终点不能早于起点。");
                }
                crush.RegenerateNotes();
            }
        }

        public static string CalculateRevision(int ticksPerBeat, SelectionRange range, NoteCollection notes)
        {
            var model = new SelectionApiModel()
            {
                TicksPerBeat = ticksPerBeat,
                Selection = SelectionRangeModel.FromSelectionRange(range),
                Notes = notes,
                Revision = null
            };
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Serialize(model)));
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        public static void Validate(SelectionApiModel model)
        {
            if (model == null) throw new ArgumentException("请求正文不能为空。");
            if (model.ApiVersion != 1) throw new ArgumentException("不支持的 API 版本。");
            if (model.Notes == null) throw new ArgumentException("notes 不能为空。");

            foreach (var note in model.Notes.GetShortNotes())
                ValidatePosition(note.Tick, note.LaneIndex, note.Width, "短音符");

            foreach (var hold in model.Notes.Holds)
            {
                ValidatePosition(hold.StartTick, hold.LaneIndex, hold.Width, "HOLD");
                if (hold.Duration <= 0) throw new ArgumentException("HOLD duration 必须大于 0。");
            }

            foreach (var slide in model.Notes.Slides)
            {
                ValidatePosition(slide.StartTick, slide.StartLaneIndex, slide.StartWidth, "SLIDE");
                foreach (var step in slide.StepNotes)
                    ValidatePosition(slide.StartTick + step.TickOffset, step.LaneIndex, step.Width, "SLIDE 节点");
            }

            foreach (var sla in model.Notes.Slas)
            {
                ValidatePosition(sla.StartTick, sla.LaneIndex, sla.Width, "SLA");
                if (sla.GetDuration() <= 0) throw new ArgumentException("SLA duration 必须大于 0。");
            }

            foreach (var action in model.Notes.AirActions)
            {
                if (action.ParentNote == null) throw new ArgumentException("AIR-ACTION 缺少 parentNote。");
                foreach (var note in action.ActionNotes)
                    if (note.Offset <= 0) throw new ArgumentException("AIR-ACTION offset 必须大于 0。");
            }

            foreach (var air in model.Notes.Airs)
                if (air.ParentNote == null) throw new ArgumentException("AIR 缺少 parentNote。");

            foreach (var airSlide in model.Notes.AirSlides)
            {
                // StartLaneIndex/StartWidth は親ノートに束縛されていると親の正当な位置を返すため、
                // 送信された startLaneIndex/startWidth の不正値がすり抜ける。生の値も検証する。
                ValidatePosition(airSlide.RawStartTick, airSlide.RawStartLaneIndex, airSlide.RawStartWidth, "AIR-SLIDE 起点（本地值）");
                ValidatePosition(airSlide.StartTick, airSlide.StartLaneIndex, airSlide.StartWidth, "AIR-SLIDE");
                foreach (var note in airSlide.AirSlideNotes)
                    ValidatePosition(note.Tick, note.LaneIndex, note.Width, "AIR-SLIDE 节点");
                // 点ごとの範囲チェックでは検出できない全体の整合性（tick 重複・起点以前の中継点・
                // 非有限 height など）を AirSlide 自身に検証させる。
                airSlide.ValidateGeometry();
            }

            foreach (var crush in model.Notes.Crushes)
            {
                if (crush.CrushLanes.Count == 0) throw new ArgumentException("CRUSH 至少需要一段 CrushLane。");
                foreach (var lane in crush.CrushLanes)
                {
                    ValidatePosition(lane.StartTick, lane.StartLaneIndex, lane.StartWidth, "CRUSH 起点");
                    ValidatePosition(lane.EndTick, lane.EndLaneIndex, lane.EndWidth, "CRUSH 终点");
                    if (lane.EndTick < lane.StartTick) throw new ArgumentException("CRUSH 终点不能早于起点。");
                }
                crush.RegenerateNotes();
            }
        }

        private static void ValidatePosition(int tick, int laneIndex, int width, string name)
        {
            if (tick < 0) throw new ArgumentException(name + " tick 不能为负数。");
            if (width < 1 || width > Constants.LaneExtCount)
                throw new ArgumentException(name + " width 超出范围。");
            if (laneIndex < Constants.LaneMin || laneIndex + width > Constants.LaneMaxExclusive)
                throw new ArgumentException(name + " laneIndex 超出范围。");
        }

        private sealed class ChedTypeBinder : ISerializationBinder
        {
            public Type BindToType(string assemblyName, string typeName)
            {
                if (string.IsNullOrEmpty(typeName) || !typeName.StartsWith("Ched.Core.", StringComparison.Ordinal))
                    throw new JsonSerializationException("不允许的类型：" + typeName);

                var type = typeof(NoteCollection).Assembly.GetType(typeName, false);
                if (type == null || (!typeof(NoteBase).IsAssignableFrom(type)
                    && !typeof(IAirable).IsAssignableFrom(type)
                    && !typeof(ILongNote).IsAssignableFrom(type)
                    && type.Namespace != "Ched.Core.Notes"))
                    throw new JsonSerializationException("不允许的类型：" + typeName);
                return type;
            }

            public void BindToName(Type serializedType, out string assemblyName, out string typeName)
            {
                assemblyName = null;
                typeName = serializedType.FullName;
            }
        }
    }

    public class StaleSelectionException : Exception
    {
        public StaleSelectionException() : base("当前选区已发生变化，请刷新后重试。")
        {
        }
    }
}
