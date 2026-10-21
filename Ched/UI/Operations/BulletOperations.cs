using System;
using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    public class InsertBulletOperation : IOperation
    {
        private readonly NoteView.NoteCollection collection;
        private readonly Bullet note;

        public string Description { get { return "添加 BULLET"; } }

        public InsertBulletOperation(NoteView.NoteCollection collection, Bullet note)
        {
            this.collection = collection;
            this.note = note;
        }

        public void Redo() { collection.Add(note); }
        public void Undo() { collection.Remove(note); }
    }

    public class RemoveBulletOperation : IOperation
    {
        private readonly NoteView.NoteCollection collection;
        private readonly Bullet note;

        public string Description { get { return "删除 BULLET"; } }

        public RemoveBulletOperation(NoteView.NoteCollection collection, Bullet note)
        {
            this.collection = collection;
            this.note = note;
        }

        public void Redo() { collection.Remove(note); }
        public void Undo() { collection.Add(note); }
    }

    /// <summary>
    /// 子弹的移动/调速/切换样式（所在的 Damage、相对偏移、速度、样式整体记录）。
    /// </summary>
    public class ChangeBulletOperation : IOperation
    {
        private readonly Bullet note;
        private readonly BulletState before;
        private readonly BulletState after;

        public string Description { get; }

        public ChangeBulletOperation(Bullet note, BulletState before, BulletState after, string description)
        {
            this.note = note;
            this.before = before;
            this.after = after;
            Description = description;
        }

        public void Redo() { note.RestoreState(after); }
        public void Undo() { note.RestoreState(before); }
    }
}
