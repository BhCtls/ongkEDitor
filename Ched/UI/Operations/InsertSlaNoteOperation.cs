using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    public abstract class SlaNoteCollectionOperation : IOperation
    {
        protected SlaNote Note { get; }
        protected NoteView.NoteCollection Collection { get; }
        public abstract string Description { get; }

        public SlaNoteCollectionOperation(NoteView.NoteCollection collection, SlaNote note)
        {
            Collection = collection;
            Note = note;
        }

        public abstract void Undo();
        public abstract void Redo();
    }

    public class InsertSlaNoteOperation : SlaNoteCollectionOperation
    {
        public override string Description { get { return "添加 SLA"; } }

        public InsertSlaNoteOperation(NoteView.NoteCollection collection, SlaNote note) : base(collection, note) { }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveSlaNoteOperation : SlaNoteCollectionOperation
    {
        public override string Description { get { return "删除 SLA"; } }

        public RemoveSlaNoteOperation(NoteView.NoteCollection collection, SlaNote note) : base(collection, note) { }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }
}
