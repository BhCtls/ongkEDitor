using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core.Events;

namespace Ched.Core
{
    /// <summary>
    /// イベントを格納するコレクションを表すクラスです。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class EventCollection
    {
        [Newtonsoft.Json.JsonProperty]
        private List<BpmChangeEvent> bpmChangeEvents = new List<BpmChangeEvent>();
        [Newtonsoft.Json.JsonProperty]
        private List<TimeSignatureChangeEvent> timeSignatureChangeEvents = new List<TimeSignatureChangeEvent>();
        [Newtonsoft.Json.JsonProperty]
        private List<HighSpeedChangeEvent> highSpeedChangeEvents = new List<HighSpeedChangeEvent>();
        [Newtonsoft.Json.JsonProperty]
        private List<BossWaveEvent> bossWaveEvents = new List<BossWaveEvent>();

        public List<BpmChangeEvent> BpmChangeEvents
        {
            get { return bpmChangeEvents; }
            set { bpmChangeEvents = value; }
        }

        public List<TimeSignatureChangeEvent> TimeSignatureChangeEvents
        {
            get { return timeSignatureChangeEvents; }
            set { timeSignatureChangeEvents = value; }
        }

        public List<HighSpeedChangeEvent> HighSpeedChangeEvents
        {
            get { return highSpeedChangeEvents; }
            set { highSpeedChangeEvents = value; }
        }

        public List<BossWaveEvent> BossWaveEvents
        {
            get { return bossWaveEvents; }
            set { bossWaveEvents = value; }
        }

        public IEnumerable<EventBase> AllEvents =>
            BpmChangeEvents.Cast<EventBase>()
            .Concat(TimeSignatureChangeEvents)
            .Concat(HighSpeedChangeEvents)
            .Concat(BossWaveEvents);

        public void UpdateTicksPerBeat(double factor)
        {
            foreach (var e in AllEvents)
                e.Tick = (int)(e.Tick * factor);
        }
    }
}
