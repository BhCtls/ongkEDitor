using System;
using System.Collections.Generic;
using System.Linq;
using Ched.Core.Notes;
using Ched.UI;

namespace Ched.Plugins
{
    /// <summary>
    /// 轨道 normalizer（把 lane/width 限制到 [0,16)）里，针对「AirSlide 挂在 Slide / Hold 终点上」的边界处理。
    ///
    /// Normalizer 对 Hold / Slide 都按其 StartTick 是否落在选区来决定是否整条处理。于是会出现一个特殊情形：
    ///     AirSlide 自身在选区，但它的母音符挂在某个的【终点】——而该单位的 StartTick 在选区外
    ///     （即只选中了挂在终点上的 AirSlide，单位本身没被选中），因而该终点没有被单位自身的处理访问到。
    ///
    /// 已厘清的目标语义，全都「保持 AirSlide 与母音符的绑定，不 detach、不 rebind」：
    ///   • 若只选中了挂在 Hold 上的 AirSlide（Hold 本身未选中）：
    ///       不对 Hold、也不对 AirSlide 起点做任何操作 —— Hold 是直轨道（EndTap 的 lane/width 由整条 Hold 决定），
    ///       无法只动终点；移动整条 Hold 会改动选区以外的起点，违背 range 语义（Air/AirAction 同款，不改区外）。
    ///       因此这种 AirSlide 只处理其中继点/终点。
    ///   • 若挂在选区外 Slide 的终点（只选中了这条 AirSlide）：
    ///       Slide 的终点是一个真正的 StepTap，拥有独立 lane/width，可单独就地钳制。
    ///       此时额外钳制这一个终点母音符，使 AirSlide 起点随之合法 —— 这正是本 helper 的处理。
    /// </summary>
    internal static class AirSlideBoundaryHealer
    {
        /// <summary>
        /// 只处理「AirSlide 挂在选区外 Slide（其 StartTick 不在选区）的最后一个 StepTap 终点」的情形：
        /// 若该终点母音符本身出界，则就地钳制这个终点 StepTap，使绑定的 AirSlide 起点随之合法。
        /// Hold 终点不由此处理（Hold 直轨道无法只动终点，见类注释）。
        /// </summary>
        public static void HealTerminalParentIfSkipped(AirSlide airSlide, SelectionRange range)
        {
            if (airSlide == null || airSlide.ParentNote == null) return;
            // 与 normalizer 判定一致：绑定的 AirSlide 用其母音符 tick（StartTick getter）判断是否在选区。
            if (!IsTickInRange(airSlide.StartTick, range)) return;

            var parentStep = airSlide.ParentNote as Slide.StepTap;
            if (parentStep == null) return;

            var slide = parentStep.ParentNote;
            if (slide == null) return;

            // 若该 Slide 的起点本就在选区内，ProcessSlides 已整条处理过它的每个 StepTap，无需在此补。
            if (IsTickInRange(slide.StartTick, range)) return;

            // 只处理真正的终点（最后一个 StepTap），与 AirSlide 挂在 Slide 终点的场景对应。
            if (slide.StepNotes.Count == 0 || slide.StepNotes[slide.StepNotes.Count - 1] != parentStep) return;

            int absLane = parentStep.LaneIndex;      // 相对起点求出的绝对 lane
            int absWidth = parentStep.Width;
            if (LaneClampHelper.Clamp(ref absLane, ref absWidth, true))
            {
                // Slide.StepTap 以相对偏移存储：写回偏移，保持挂在其上的 AirSlide / Air 起点自动正确。
                int newOffset = absLane - slide.StartLaneIndex;
                int newWidthChange = absWidth - slide.StartWidth;
                parentStep.SetPosition(newOffset, newWidthChange);
            }
        }

        private static bool IsTickInRange(int tick, SelectionRange range)
        {
            // SelectionRange 是 struct（值类型），不会为 null。
            if (range.Duration == 0 && range.SelectedLanesCount == 0) return true;
            int start = range.StartTick;
            int end = range.StartTick + range.Duration;
            if (range.Duration < 0)
            {
                start = range.StartTick + range.Duration;
                end = range.StartTick;
            }
            return tick >= start && tick < end;
        }
    }
}
