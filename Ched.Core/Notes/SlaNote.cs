using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Notes
{
    /// <summary>
    /// SLA（Soflan Area）を表すクラスです。
    /// 半透明の彩色領域として描画され、SLP の速度変化が適用される領域を示します。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class SlaNote : MovableLongNoteBase
    {
        [Newtonsoft.Json.JsonProperty]
        private int laneIndex;
        [Newtonsoft.Json.JsonProperty]
        private int width = 1;
        [Newtonsoft.Json.JsonProperty]
        private int duration = 1;
        [Newtonsoft.Json.JsonProperty]
        private int channel;

        /// <summary>
        /// ノートの配置されるレーン番号を設定します。
        /// </summary>
        public int LaneIndex
        {
            get { return laneIndex; }
            set
            {
                CheckPosition(value, Width);
                laneIndex = value;
            }
        }

        /// <summary>
        /// ノートのレーン幅を設定します。
        /// </summary>
        public int Width
        {
            get { return width; }
            set
            {
                CheckPosition(LaneIndex, value);
                width = value;
            }
        }

        /// <summary>
        /// ノートの長さ（Tick数）を設定します。
        /// </summary>
        public int Duration
        {
            get { return duration; }
            set
            {
                if (duration == value) return;
                if (value <= 0) throw new ArgumentOutOfRangeException("value", "value must be positive.");
                duration = value;
            }
        }

        /// <summary>
        /// チャンネル（0〜14）を設定します。
        /// SLP の Group と対応します。
        /// </summary>
        public int Channel
        {
            get { return channel; }
            set
            {
                if (channel == value) return;
                if (value < 0 || value > 14) throw new ArgumentOutOfRangeException("value", "Channel must be 0-14.");
                channel = value;
            }
        }

        /// <summary>
        /// 終了Tickを取得します。
        /// </summary>
        [Newtonsoft.Json.JsonIgnore]
        public int EndTick
        {
            get { return StartTick + Duration; }
        }

        protected void CheckPosition(int laneIndex, int width)
        {
            if (width < 1 || width > Constants.LaneExtCount)
                throw new ArgumentOutOfRangeException("width", "Invalid width.");
            if (laneIndex < Constants.LaneMin || laneIndex + width > Constants.LaneMaxExclusive)
                throw new ArgumentOutOfRangeException("laneIndex", "Invalid lane index.");
        }

        public void SetPosition(int laneIndex, int width)
        {
            CheckPosition(laneIndex, width);
            this.laneIndex = laneIndex;
            this.width = width;
        }

        public override int GetDuration()
        {
            return Duration;
        }
    }
}
