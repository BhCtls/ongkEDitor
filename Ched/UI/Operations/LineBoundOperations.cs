using System;
using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    public class InsertLineChipOperation : IOperation
    {
        private readonly NoteView.NoteCollection collection;
        private readonly LineChip note;

        public string Description { get { return "添加 CHIP"; } }

        public InsertLineChipOperation(NoteView.NoteCollection collection, LineChip note)
        {
            this.collection = collection;
            this.note = note;
        }

        public void Redo() { collection.Add(note); }
        public void Undo() { collection.Remove(note); }
    }

    public class RemoveLineChipOperation : IOperation
    {
        private readonly NoteView.NoteCollection collection;
        private readonly LineChip note;

        public string Description { get { return "删除 CHIP"; } }

        public RemoveLineChipOperation(NoteView.NoteCollection collection, LineChip note)
        {
            this.collection = collection;
            this.note = note;
        }

        public void Redo() { collection.Remove(note); }
        public void Undo() { collection.Add(note); }
    }

    public class InsertLineLongOperation : IOperation
    {
        private readonly NoteView.NoteCollection collection;
        private readonly LineLong note;

        public string Description { get { return "添加 LONG"; } }

        public InsertLineLongOperation(NoteView.NoteCollection collection, LineLong note)
        {
            this.collection = collection;
            this.note = note;
        }

        public void Redo() { collection.Add(note); }
        public void Undo() { collection.Remove(note); }
    }

    public class RemoveLineLongOperation : IOperation
    {
        private readonly NoteView.NoteCollection collection;
        private readonly LineLong note;

        public string Description { get { return "删除 LONG"; } }

        public RemoveLineLongOperation(NoteView.NoteCollection collection, LineLong note)
        {
            this.collection = collection;
            this.note = note;
        }

        public void Redo() { collection.Remove(note); }
        public void Undo() { collection.Add(note); }
    }

    /// <summary>
    /// 绑定音符的移动/改绑/改长度（宿主、线、tick 偏移整体记录）。
    /// </summary>
    public class ChangeLineBoundNoteOperation : IOperation
    {
        private readonly LineBoundNote note;
        private readonly LineBoundState before;
        private readonly LineBoundState after;

        public string Description { get; }

        public ChangeLineBoundNoteOperation(LineBoundNote note, LineBoundState before, LineBoundState after, string description = "移动绑定音符")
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
