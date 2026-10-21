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
    /// 场地 Slide / Pattern 的某一侧墙在 [startTick, endTick] 区间内的 exside 切换
    /// （EX 工具点击墙壁，点击位置前后两个节点之间的那一段）。切换自身是逆操作。
    /// </summary>
    public class ToggleExSideOperation : IOperation
    {
        private readonly IExSideHost host;
        private readonly LineKind side;
        private readonly int startTick;
        private readonly int endTick;

        public string Description { get { return "切换 EXSIDE"; } }

        public ToggleExSideOperation(IExSideHost host, LineKind side, int startTick, int endTick)
        {
            this.host = host;
            this.side = side;
            this.startTick = startTick;
            this.endTick = endTick;
        }

        public void Redo() { host.ToggleExSide(side, startTick, endTick); }
        public void Undo() { host.ToggleExSide(side, startTick, endTick); }
    }
}
