using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Plugins
{
    /// <summary>
    /// 车道索引钳制辅助类。将所有 note 的位置限制在 [0, LanesCount) 范围内。
    /// </summary>
    internal static class LaneClampHelper
    {
        private const int MinLane = 0;
        private static int MaxLaneExclusive { get { return Ched.Core.Constants.LanesCount; } }

        /// <summary>
        /// 将 (laneIndex, width) 钳制到 [0, LanesCount) 范围内。
        /// </summary>
        /// <param name="laneIndex">车道索引。</param>
        /// <param name="width">宽度。</param>
        /// <param name="forceInsteadOfDiscard">如果为 true，完全超出范围时强制设为 (LanesCount-2, 2)；否则返回 false 表示丢弃。</param>
        /// <returns>true 表示成功钳制；false 表示需要丢弃。</returns>
        public static bool Clamp(ref int laneIndex, ref int width, bool forceInsteadOfDiscard)
        {
            int end = laneIndex + width;

            // 完全在 [0, LanesCount) 范围外
            if (end <= MinLane || laneIndex >= MaxLaneExclusive)
            {
                if (forceInsteadOfDiscard)
                {
                    laneIndex = MaxLaneExclusive - 2;
                    width = 2;
                    return true;
                }
                return false;
            }

            // 钳制左侧
            if (laneIndex < MinLane)
            {
                width += laneIndex; // laneIndex 为负，这相当于减少宽度
                laneIndex = MinLane;
            }

            // 钳制右侧
            if (laneIndex + width > MaxLaneExclusive)
            {
                width = MaxLaneExclusive - laneIndex;
            }

            // 钳制后宽度为 0 或负，视为完全超出
            if (width <= 0)
            {
                if (forceInsteadOfDiscard)
                {
                    laneIndex = MaxLaneExclusive - 2;
                    width = 2;
                    return true;
                }
                return false;
            }

            return true;
        }
    }
}