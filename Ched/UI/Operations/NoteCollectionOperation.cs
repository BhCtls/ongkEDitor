using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    public abstract class NoteCollectionOperation<T> : IOperation
    {
        protected T Note { get; }
        protected NoteView.NoteCollection Collection { get; }
        public abstract string Description { get; }

        public NoteCollectionOperation(NoteView.NoteCollection collection, T note)
        {
            Collection = collection;
            Note = note;
        }

        public abstract void Undo();
        public abstract void Redo();
    }

    public class InsertTapOperation : NoteCollectionOperation<Tap>
    {
        public override string Description { get { return "添加 TAP"; } }

        public InsertTapOperation(NoteView.NoteCollection collection, Tap note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveTapOperation : NoteCollectionOperation<Tap>
    {
        public override string Description { get { return "删除 TAP"; } }

        public RemoveTapOperation(NoteView.NoteCollection collection, Tap note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }

    public class InsertExTapOperation : NoteCollectionOperation<ExTap>
    {
        public override string Description { get { return "添加 ExTAP"; } }

        public InsertExTapOperation(NoteView.NoteCollection collection, ExTap note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveExTapOperation : NoteCollectionOperation<ExTap>
    {
        public override string Description { get { return "删除 ExTAP"; } }

        public RemoveExTapOperation(NoteView.NoteCollection collection, ExTap note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }

    public class InsertHoldOperation : NoteCollectionOperation<Hold>
    {
        public override string Description { get { return "添加 HOLD"; } }

        public InsertHoldOperation(NoteView.NoteCollection collection, Hold note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveHoldOperation : NoteCollectionOperation<Hold>
    {
        public override string Description { get { return "删除 HOLD"; } }

        public RemoveHoldOperation(NoteView.NoteCollection collection, Hold note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }

    public class InsertSlideOperation : NoteCollectionOperation<Slide>
    {
        public override string Description { get { return "添加 SLIDE"; } }

        public InsertSlideOperation(NoteView.NoteCollection collection, Slide note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveSlideOperation : NoteCollectionOperation<Slide>
    {
        public override string Description { get { return "删除 SLIDE"; } }

        public RemoveSlideOperation(NoteView.NoteCollection collection, Slide note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }

    public class InsertFlickOperation : NoteCollectionOperation<Flick>
    {
        public override string Description { get { return "添加 FLICK"; } }

        public InsertFlickOperation(NoteView.NoteCollection collection, Flick note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveFlickOperation : NoteCollectionOperation<Flick>
    {
        public override string Description { get { return "删除 FLICK"; } }

        public RemoveFlickOperation(NoteView.NoteCollection collection, Flick note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }

    public class InsertAirOperation : NoteCollectionOperation<Air>
    {
        public override string Description { get { return "添加 AIR"; } }

        public InsertAirOperation(NoteView.NoteCollection collection, Air note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveAirOperation : NoteCollectionOperation<Air>
    {
        public override string Description { get { return "删除 AIR"; } }

        public RemoveAirOperation(NoteView.NoteCollection collection, Air note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }

    public class InsertAirActionOperation : NoteCollectionOperation<AirAction>
    {
        public override string Description { get { return "添加 AIR-ACTION"; } }

        public InsertAirActionOperation(NoteView.NoteCollection collection, AirAction note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveAirActionOperation : NoteCollectionOperation<AirAction>
    {
        public override string Description { get { return "删除 AIR-ACTION"; } }

        public RemoveAirActionOperation(NoteView.NoteCollection collection, AirAction note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }


    public class InsertDamageOperation : NoteCollectionOperation<Damage>
    {
        public override string Description { get { return "添加 DAMAGE 音符"; } }

        public InsertDamageOperation(NoteView.NoteCollection collection, Damage note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveDamageOperation : NoteCollectionOperation<Damage>
    {
        public override string Description { get { return "删除 DAMAGE 音符"; } }

        public RemoveDamageOperation(NoteView.NoteCollection collection, Damage note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }

    public class InsertCrushOperation : NoteCollectionOperation<Crush>
    {
        public override string Description { get { return "添加 CRUSH"; } }

        public InsertCrushOperation(NoteView.NoteCollection collection, Crush note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveCrushOperation : NoteCollectionOperation<Crush>
    {
        public override string Description { get { return "删除 CRUSH"; } }

        public RemoveCrushOperation(NoteView.NoteCollection collection, Crush note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }

    public class InsertAirSlideOperation : NoteCollectionOperation<AirSlide>
    {
        public override string Description { get { return "添加 AIR-SLIDE"; } }

        public InsertAirSlideOperation(NoteView.NoteCollection collection, AirSlide note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveAirSlideOperation : NoteCollectionOperation<AirSlide>
    {
        public override string Description { get { return "删除 AIR-SLIDE"; } }

        public RemoveAirSlideOperation(NoteView.NoteCollection collection, AirSlide note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Remove(Note);
        }

        public override void Undo()
        {
            Collection.Add(Note);
        }
    }

    public class InsertSlaNoteOperation : NoteCollectionOperation<SlaNote>
    {
        public override string Description { get { return "添加 SLA"; } }

        public InsertSlaNoteOperation(NoteView.NoteCollection collection, SlaNote note) : base(collection, note)
        {
        }

        public override void Redo()
        {
            Collection.Add(Note);
        }

        public override void Undo()
        {
            Collection.Remove(Note);
        }
    }

    public class RemoveSlaNoteOperation : NoteCollectionOperation<SlaNote>
    {
        public override string Description { get { return "删除 SLA"; } }

        public RemoveSlaNoteOperation(NoteView.NoteCollection collection, SlaNote note) : base(collection, note)
        {
        }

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
