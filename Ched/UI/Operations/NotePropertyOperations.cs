using System;

namespace Ched.UI.Operations
{
    /// <summary>
    /// 音符单个属性的修改（右键属性菜单）。
    /// </summary>
    public class ChangeNotePropertyOperation<T> : IOperation
    {
        private readonly T before;
        private readonly T after;
        private readonly Action<T> setter;

        public string Description { get; }

        public ChangeNotePropertyOperation(string description, T before, T after, Action<T> setter)
        {
            Description = description;
            this.before = before;
            this.after = after;
            this.setter = setter;
        }

        public void Redo() { setter(after); }
        public void Undo() { setter(before); }
    }
}
