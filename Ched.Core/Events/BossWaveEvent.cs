using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Events
{
    /// <summary>
    /// BOSS WAVE（敌人波次切换，ogkr 的 EST 命令）。本身没有参数，种类在导出时按时间顺序决定：
    /// 0 时刻固定写 WAVE1，时间上最后一个为 BOSS，其余为 WAVE2。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    [DebuggerDisplay("Tick = {Tick}")]
    public class BossWaveEvent : EventBase
    {
    }
}
