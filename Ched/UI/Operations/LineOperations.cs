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
}
