using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Notes
{
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class Crush
    {
        [Newtonsoft.Json.JsonProperty]
        private List<CrushLane> crushLanes = new List<CrushLane>();
        [Newtonsoft.Json.JsonProperty]
        private List<CrushNote> crushNotes = new List<CrushNote>();
        [Newtonsoft.Json.JsonProperty]
        private int quantizeTick = 120;

        /// <summary>
        /// 最初のCrushLaneのStartTick（無い場合は0）。
        /// </summary>
        [Newtonsoft.Json.JsonIgnore]
        public int StartTick
        {
            get { return crushLanes.Count > 0 ? crushLanes[0].StartTick : 0; }
            set
            {
                if (crushLanes.Count > 0)
                    crushLanes[0].StartTick = value;
            }
        }

        /// <summary>
        /// 最後のCrushLaneのEndTick（無い場合は0）。
        /// </summary>
        [Newtonsoft.Json.JsonIgnore]
        public int EndTick
        {
            get { return crushLanes.Count > 0 ? crushLanes[crushLanes.Count - 1].EndTick : 0; }
            set
            {
                if (crushLanes.Count > 0)
                    crushLanes[crushLanes.Count - 1].EndTick = value;
            }
        }

        public List<CrushLane> CrushLanes
        {
            get { return crushLanes; }
        }

        /// <summary>
        /// 自动生成された中間 CrushNote のリスト。
        /// </summary>
        [Newtonsoft.Json.JsonIgnore]
        public IReadOnlyList<CrushNote> CrushNotes
        {
            get { return crushNotes; }
        }

        /// <summary>
        /// このCrush独自のクォンタイズTick（何tickごとに物量を配置するか）。
        /// 0の場合は自動生成しない。
        /// </summary>
        public int QuantizeTick
        {
            get { return quantizeTick; }
            set { quantizeTick = Math.Max(0, value); }
        }

        /// <summary>
        /// 指定のQuantizeTickで中間ノートを自動生成します。
        /// </summary>
        public void RegenerateNotes(int quantizeTick = 0)
        {
            if (quantizeTick > 0) this.quantizeTick = quantizeTick;
            if (this.quantizeTick <= 0)
            {
                crushNotes.Clear();
                return;
            }
            crushNotes.Clear();
            foreach (var lane in crushLanes)
            {
                int duration = lane.EndTick - lane.StartTick;
                if (duration <= 0)
                {
                    // 0幅の場合は始点のみ
                    crushNotes.Add(new CrushNote
                    {
                        Tick = lane.StartTick,
                        LaneIndex = lane.StartLaneIndex,
                        Width = lane.StartWidth,
                        Height = lane.StartHeight
                    });
                    continue;
                }

                int steps = Math.Max(1, duration / this.quantizeTick);
                for (int i = 0; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    crushNotes.Add(new CrushNote
                    {
                        Tick = lane.StartTick + (int)(duration * t),
                        LaneIndex = lane.StartLaneIndex + (int)((lane.EndLaneIndex - lane.StartLaneIndex) * t),
                        Width = Math.Max(1, lane.StartWidth + (int)((lane.EndWidth - lane.StartWidth) * t)),
                        Height = lane.StartHeight + (lane.EndHeight - lane.StartHeight) * t
                    });
                }
            }
        }

        [Newtonsoft.Json.JsonIgnore]
        public IReadOnlyList<CrushNote> GeneratedNotes
        {
            get { return crushNotes; }
        }

        /// <summary>
        /// このCRUSHを左右反転します。全CrushLaneをミラーリングして中間ノートを再生成します。
        /// </summary>
        public void Flip()
        {
            foreach (var lane in crushLanes)
            {
                lane.StartLaneIndex = Constants.LanesCount - lane.StartLaneIndex - lane.StartWidth;
                lane.EndLaneIndex = Constants.LanesCount - lane.EndLaneIndex - lane.EndWidth;
            }
            RegenerateNotes();
        }
    }

    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class CrushLane : ColorfulLongNoteBase
    {
        [Newtonsoft.Json.JsonProperty]
        private int startTick;
        [Newtonsoft.Json.JsonProperty]
        private int endTick;
        [Newtonsoft.Json.JsonProperty]
        private int startLaneIndex;
        [Newtonsoft.Json.JsonProperty]
        private int endLaneIndex;
        [Newtonsoft.Json.JsonProperty]
        private int startWidth = 1;
        [Newtonsoft.Json.JsonProperty]
        private int endWidth = 1;
        [Newtonsoft.Json.JsonProperty]
        private float startHeight = 1;
        [Newtonsoft.Json.JsonProperty]
        private float endHeight = 1;

        public int StartTick
        {
            get { return startTick; }
            set { startTick = value; }
        }

        public int EndTick
        {
            get { return endTick; }
            set { endTick = value; }
        }

        public int StartLaneIndex
        {
            get { return startLaneIndex; }
            set { startLaneIndex = value; }
        }

        public int EndLaneIndex
        {
            get { return endLaneIndex; }
            set { endLaneIndex = value; }
        }

        public int StartWidth
        {
            get { return startWidth; }
            set { startWidth = Math.Max(1, value); }
        }

        public int EndWidth
        {
            get { return endWidth; }
            set { endWidth = Math.Max(1, value); }
        }

        public float StartHeight
        {
            get { return startHeight; }
            set { startHeight = value; }
        }

        public float EndHeight
        {
            get { return endHeight; }
            set { endHeight = value; }
        }

        public int Duration
        {
            get { return EndTick - StartTick; }
        }

        public override string ToString()
        {
            return string.Format("CrushLane [{0} -> {1}]", StartTick, EndTick);
        }
    }

    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class CrushNote : ShortNoteBase
    {
        [Newtonsoft.Json.JsonProperty]
        private int tick;
        [Newtonsoft.Json.JsonProperty]
        private int laneIndex;
        [Newtonsoft.Json.JsonProperty]
        private int width = 1;
        [Newtonsoft.Json.JsonProperty]
        private float height = 1;

        public int Tick
        {
            get { return tick; }
            set { tick = value; }
        }

        public int LaneIndex
        {
            get { return laneIndex; }
            set { laneIndex = value; }
        }

        public int Width
        {
            get { return width; }
            set { width = value; }
        }

        public float Height
        {
            get { return height; }
            set { height = value; }
        }

        public override string ToString()
        {
            return string.Format("CrushNote [Tick={0}, Lane={1}]", Tick, LaneIndex);
        }
    }
}