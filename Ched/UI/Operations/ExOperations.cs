using System.Collections.Generic;

using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    /// <summary>
    /// CHIP / LONG 的 EX 化切换（EX 工具点击音符本体）。IsEx 的翻转自身是逆操作。
    /// </summary>
    public class ToggleLineBoundExOperation : IOperation
    {
        private readonly LineBoundNote note;

        public string Description { get { return "切换 EX化"; } }

        public ToggleLineBoundExOperation(LineBoundNote note)
        {
            this.note = note;
        }

        public void Redo() { note.IsEx = !note.IsEx; }
        public void Undo() { note.IsEx = !note.IsEx; }
    }

    /// <summary>
    /// 场地 Slide / Pattern 某一侧墙的 exside 区间整体替换（前后各存一份快照）。
    /// 切换会合并 / 挖掉区间，不是自身的逆操作，所以按快照撤销。
    /// </summary>
    public class ChangeExSideOperation : IOperation
    {
        private readonly IExSideHost host;
        private readonly LineKind side;
        private readonly IReadOnlyList<ExSideRange> before;
        private readonly IReadOnlyList<ExSideRange> after;

        public string Description { get; }

        public ChangeExSideOperation(IExSideHost host, LineKind side, IReadOnlyList<ExSideRange> before, IReadOnlyList<ExSideRange> after, string description = "切换 EXSIDE")
        {
            this.host = host;
            this.side = side;
            this.before = before;
            this.after = after;
            Description = description;
        }

        /// <summary>
        /// 切换 [startTick, endTick]（EX 工具点击墙壁，点击位置前后两个节点之间的那一段），
        /// 立即生效并返回对应的操作（调用方 Push）。
        /// </summary>
        public static ChangeExSideOperation Toggle(IExSideHost host, LineKind side, int startTick, int endTick)
        {
            var before = host.GetExSideRanges(side);
            host.ToggleExSide(side, startTick, endTick);
            return new ChangeExSideOperation(host, side, before, host.GetExSideRanges(side));
        }

        public void Redo() { host.SetExSideRanges(side, after); }
        public void Undo() { host.SetExSideRanges(side, before); }
    }
}
