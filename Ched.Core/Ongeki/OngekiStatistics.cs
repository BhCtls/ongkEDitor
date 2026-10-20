using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core.Events;
using Ched.Core.Notes;

namespace Ched.Core.Ongeki
{
    /// <summary>OGKR 头部的物量统计（T_TAP / T_HOLD / T_SIDE / T_SHOLD / T_FLICK / T_BELL / T_TOTAL）。</summary>
    public class OngekiStatistics
    {
        /// <summary>
        /// HOLD 判定点的间隔（TGrid，1920 = 一个小节）。
        /// 注意：OngekiFumenEditor 的 HoldTickStepCalculator 没能确认，这里是估计值（八分音符），
        /// 所以 T_HOLD / T_SHOLD 只是近似。
        /// </summary>
        public const int HoldJudgeStepGrid = 240;

        public int Tap { get; private set; }
        public int Hold { get; private set; }
        public int Side { get; private set; }
        public int SideHold { get; private set; }
        public int Flick { get; private set; }
        public int Bell { get; private set; }
        public int Total { get { return Flick + Side + Hold + Tap + SideHold; } }

        /// <summary>
        /// 按 OngekiFumenEditor 的口径统计：CHIP 是 TAP，LONG 是 HOLD；挂在墙(LeftSide/RightSide)上的归入 SIDE。
        /// HOLD 起点算作 TAP，之后每个判定点与终点计入 HOLD。
        /// </summary>
        public static OngekiStatistics Calculate(NoteCollection notes, int ticksPerBeat)
        {
            var stats = new OngekiStatistics();
            stats.Flick = notes.Flicks.Count;
            stats.Bell = notes.ExTaps.Count;

            int sideChips = notes.LineChips.Count(p => p.IsSide);
            int sideLongs = notes.LineLongs.Count(p => p.IsSide);
            stats.Side = sideChips + sideLongs;
            stats.Tap = (notes.LineChips.Count - sideChips) + (notes.LineLongs.Count - sideLongs);

            double gridPerTick = 1920.0 / (ticksPerBeat * 4.0);
            foreach (var lineLong in notes.LineLongs)
            {
                int ticks = CountHoldTicks((lineLong.EndTick - lineLong.StartTick) * gridPerTick);
                if (lineLong.IsSide) stats.SideHold += ticks;
                else stats.Hold += ticks;
            }
            return stats;
        }

        private static int CountHoldTicks(double lengthGrid)
        {
            int count = 0;
            for (double at = HoldJudgeStepGrid; at < lengthGrid; at += HoldJudgeStepGrid)
                count++;
            return count + 1;
        }
    }
}
