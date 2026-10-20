using System;
using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    public class InsertLineOperation : IOperation
    {
        private readonly NoteView.NoteCollection collection;
        private readonly Line note;

        public string Description { get { return "添加 Line"; } }

        public InsertLineOperation(NoteView.NoteCollection collection, Line note)
        {
            this.collection = collection;
            this.note = note;
        }

        public void Redo() { collection.Add(note); }
        public void Undo() { collection.Remove(note); }
    }

    public class RemoveLineOperation : IOperation
    {
        private readonly NoteView.NoteCollection collection;
        private readonly Line note;

        public string Description { get { return "删除 Line"; } }

        public RemoveLineOperation(NoteView.NoteCollection collection, Line note)
        {
            this.collection = collection;
            this.note = note;
        }

        public void Redo() { collection.Remove(note); }
        public void Undo() { collection.Add(note); }
    }

    /// <summary>Line 的左右镜像（自逆）。</summary>
    public class FlipLineOperation : IOperation
    {
        private readonly Line note;

        public string Description { get { return "翻转 Line"; } }

        public FlipLineOperation(Line note)
        {
            this.note = note;
        }

        public void Redo() { note.Flip(); }
        public void Undo() { note.Flip(); }
    }

    /// <summary>FLICK 方向左右互换（自逆）。</summary>
    public class FlipFlickDirectionOperation : IOperation
    {
        private readonly Flick note;

        public string Description { get { return "翻转 FLICK 方向"; } }

        public FlipFlickDirectionOperation(Flick note)
        {
            this.note = note;
        }

        public void Redo() { note.FlipDirection(); }
        public void Undo() { note.FlipDirection(); }
    }
}
