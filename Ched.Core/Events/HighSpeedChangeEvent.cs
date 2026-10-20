using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Events
{
    /// <summary>
    /// ハイスピードの変更を表すクラスです。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    [DebuggerDisplay("Tick = {Tick}, Value = {SpeedRatio}, Group = {Group}")]
    public class HighSpeedChangeEvent : EventBase
    {
        [Newtonsoft.Json.JsonProperty]
        private decimal speedRatio;
        [Newtonsoft.Json.JsonProperty]
        private int group;

        /// <summary>
        /// 1を基準とする速度比を設定します。
        /// </summary>
        public decimal SpeedRatio
        {
            get { return speedRatio; }
            set { speedRatio = value; }
        }

        /// <summary>
        /// グループ（チャンネル）0〜14 を設定します。
        /// SLP出力時に使用され、SLAのChannelと対応します。
        /// </summary>
        public int Group
        {
            get { return group; }
            set
            {
                if (value < 0 || value > 14)
                    throw new ArgumentOutOfRangeException("value", "Group must be 0-14.");
                group = value;
            }
        }
    }
}
