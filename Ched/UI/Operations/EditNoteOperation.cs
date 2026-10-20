using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core.Notes;
using Ched.UI;

namespace Ched.UI.Operations
{
    public class ChangeCrushEndTickOperation : IOperation
    {
        public string Description { get { return "更改 CRUSH 长度"; } }

        protected Crush Note { get; }
        protected int BeforeEndTick { get; }
        protected int AfterEndTick { get; }

        public ChangeCrushEndTickOperation(Crush note, int beforeEndTick, int afterEndTick)
        {
            Note = note;
            BeforeEndTick = beforeEndTick;
            AfterEndTick = afterEndTick;
        }

        public void Redo()
        {
            Note.EndTick = AfterEndTick;
            Note.RegenerateNotes();
        }

        public void Undo()
        {
            Note.EndTick = BeforeEndTick;
            Note.RegenerateNotes();
        }
    }

    public class ChangeCrushEndPositionOperation : IOperation
    {
        public string Description { get { return "更改 CRUSH 终点"; } }

        protected Crush Note { get; }
        protected NotePosition BeforePosition { get; }
        protected NotePosition AfterPosition { get; }

        public ChangeCrushEndPositionOperation(Crush note, NotePosition before, NotePosition after)
        {
            Note = note;
            BeforePosition = before;
            AfterPosition = after;
        }

        public void Redo()
        {
            Apply(AfterPosition);
        }

        public void Undo()
        {
            Apply(BeforePosition);
        }

        private void Apply(NotePosition position)
        {
            if (Note.CrushLanes.Count == 0) return;

            var lane = Note.CrushLanes[0];
            lane.EndTick = position.Tick;
            lane.EndLaneIndex = position.LaneIndex;
            lane.EndWidth = position.Width;
            Note.RegenerateNotes();
        }

        public struct NotePosition
        {
            public int Tick { get; }
            public int LaneIndex { get; }
            public int Width { get; }

            public NotePosition(int tick, int laneIndex, int width)
            {
                Tick = tick;
                LaneIndex = laneIndex;
                Width = width;
            }

            public override bool Equals(object obj)
            {
                if (!(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return Tick == other.Tick && LaneIndex == other.LaneIndex && Width == other.Width;
            }

            public override int GetHashCode()
            {
                return Tick ^ LaneIndex ^ Width;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }

    public class MoveCrushOperation : IOperation
    {
        public string Description { get { return "移动 CRUSH"; } }

        protected Crush Note;
        protected NotePosition BeforePosition { get; }
        protected NotePosition AfterPosition { get; }

        public MoveCrushOperation(Crush note, NotePosition before, NotePosition after)
        {
            Note = note;
            BeforePosition = before;
            AfterPosition = after;
        }

        public void Redo()
        {
            Note.StartTick = AfterPosition.StartTick;
            Note.EndTick = AfterPosition.EndTick;
            if (Note.CrushLanes.Count > 0)
            {
                Note.CrushLanes[0].StartLaneIndex = AfterPosition.StartLaneIndex;
                Note.CrushLanes[0].EndLaneIndex = AfterPosition.StartLaneIndex;
            }
            Note.RegenerateNotes();
        }

        public void Undo()
        {
            Note.StartTick = BeforePosition.StartTick;
            Note.EndTick = BeforePosition.EndTick;
            if (Note.CrushLanes.Count > 0)
            {
                Note.CrushLanes[0].StartLaneIndex = BeforePosition.StartLaneIndex;
                Note.CrushLanes[0].EndLaneIndex = BeforePosition.StartLaneIndex;
            }
            Note.RegenerateNotes();
        }

        public struct NotePosition
        {
            public int StartTick { get; }
            public int EndTick { get; }
            public int StartLaneIndex { get; }

            public NotePosition(int startTick, int endTick, int startLaneIndex)
            {
                StartTick = startTick;
                EndTick = endTick;
                StartLaneIndex = startLaneIndex;
            }

            public override bool Equals(object obj)
            {
                if (obj == null || !(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return StartTick == other.StartTick && EndTick == other.EndTick && StartLaneIndex == other.StartLaneIndex;
            }

            public override int GetHashCode()
            {
                return StartTick ^ EndTick ^ StartLaneIndex;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }

    public abstract class EditShortNoteOperation : IOperation
    {
        protected TappableBase Note { get; }
        public abstract string Description { get; }

        public EditShortNoteOperation(TappableBase note)
        {
            Note = note;
        }

        public abstract void Redo();
        public abstract void Undo();
    }

    public class MoveShortNoteOperation : EditShortNoteOperation
    {
        public override string Description { get { return "移动音符"; } }

        protected NotePosition BeforePosition { get; }
        protected NotePosition AfterPosition { get; }

        public MoveShortNoteOperation(TappableBase note, NotePosition before, NotePosition after) : base(note)
        {
            BeforePosition = before;
            AfterPosition = after;
        }

        public override void Redo()
        {
            Note.Tick = AfterPosition.Tick;
            Note.LaneIndex = AfterPosition.LaneIndex;
        }

        public override void Undo()
        {
            Note.Tick = BeforePosition.Tick;
            Note.LaneIndex = BeforePosition.LaneIndex;
        }

        public struct NotePosition
        {
            public int Tick { get; }
            public int LaneIndex { get; }

            public NotePosition(int tick, int laneIndex)
            {
                Tick = tick;
                LaneIndex = laneIndex;
            }

            public override bool Equals(object obj)
            {
                if (obj == null || !(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return Tick == other.Tick && LaneIndex == other.LaneIndex;
            }

            public override int GetHashCode()
            {
                return Tick ^ LaneIndex;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }

    public class ChangeShortNoteWidthOperation : EditShortNoteOperation
    {
        public override string Description { get { return "更改音符宽度"; } }

        protected NotePosition BeforePosition { get; }
        protected NotePosition AfterPosition { get; }

        public ChangeShortNoteWidthOperation(TappableBase note, NotePosition before, NotePosition after) : base(note)
        {
            BeforePosition = before;
            AfterPosition = after;
        }

        public override void Redo()
        {
            Note.SetPosition(AfterPosition.LaneIndex, AfterPosition.Width);
        }

        public override void Undo()
        {
            Note.SetPosition(BeforePosition.LaneIndex, BeforePosition.Width);
        }

        public struct NotePosition
        {
            public int LaneIndex { get; }
            public int Width { get; }

            public NotePosition(int laneIndex, int width)
            {
                LaneIndex = laneIndex;
                Width = width;
            }

            public override bool Equals(object obj)
            {
                if (obj == null || !(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return LaneIndex == other.LaneIndex && Width == other.Width;
            }

            public override int GetHashCode()
            {
                return LaneIndex ^ Width;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }

    public class ChangeHoldDurationOperation : IOperation
    {
        public string Description { get { return "更改 HOLD 长度"; } }

        protected Hold Note { get; }
        protected int BeforeDuration { get; }
        protected int AfterDuration { get; }

        public ChangeHoldDurationOperation(Hold note, int beforeDuration, int afterDuration)
        {
            Note = note;
            BeforeDuration = beforeDuration;
            AfterDuration = afterDuration;
        }

        public void Redo()
        {
            Note.Duration = AfterDuration;
        }

        public void Undo()
        {
            Note.Duration = BeforeDuration;
        }
    }

    public class MoveHoldOperation : IOperation
    {
        public string Description { get { return "移动 HOLD"; } }

        protected Hold Note { get; }
        protected NotePosition BeforePosition { get; }
        protected NotePosition AfterPosition { get; }

        public MoveHoldOperation(Hold note, NotePosition before, NotePosition after)
        {
            Note = note;
            BeforePosition = before;
            AfterPosition = after;
        }

        public void Redo()
        {
            Note.StartTick = AfterPosition.StartTick;
            Note.SetPosition(AfterPosition.LaneIndex, AfterPosition.Width);
        }

        public void Undo()
        {
            Note.StartTick = BeforePosition.StartTick;
            Note.SetPosition(BeforePosition.LaneIndex, BeforePosition.Width);
        }

        public struct NotePosition
        {
            public int StartTick { get; }
            public int LaneIndex { get; }
            public int Width { get; set; }

            public NotePosition(int startTick, int laneIndex, int width)
            {
                StartTick = startTick;
                LaneIndex = laneIndex;
                Width = width;
            }

            public override bool Equals(object obj)
            {
                if (obj == null || !(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return StartTick == other.StartTick && LaneIndex == other.LaneIndex && Width == other.Width;
            }

            public override int GetHashCode()
            {
                return StartTick ^ LaneIndex ^ Width;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }

    public class MoveSlideStepNoteOperation : IOperation
    {
        public string Description { get { return "移动 SLIDE 中继点"; } }

        public Slide.StepTap StepNote { get; }
        public NotePosition BeforePosition { get; }
        public NotePosition AfterPosition { get; }

        public MoveSlideStepNoteOperation(Slide.StepTap note, NotePosition before, NotePosition after)
        {
            StepNote = note;
            BeforePosition = before;
            AfterPosition = after;
        }

        public void Redo()
        {
            StepNote.TickOffset = AfterPosition.TickOffset;
            StepNote.SetPosition(AfterPosition.LaneIndexOffset, AfterPosition.WidthChange);
        }

        public void Undo()
        {
            StepNote.TickOffset = BeforePosition.TickOffset;
            StepNote.SetPosition(BeforePosition.LaneIndexOffset, BeforePosition.WidthChange);
        }

        public struct NotePosition
        {
            public int TickOffset { get; }
            public int LaneIndexOffset { get; }
            public int WidthChange { get; }

            public NotePosition(int tickOffset, int laneIndexOffset, int widthChange)
            {
                TickOffset = tickOffset;
                LaneIndexOffset = laneIndexOffset;
                WidthChange = widthChange;
            }

            public override bool Equals(object obj)
            {
                if (obj == null || !(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return TickOffset == other.TickOffset && LaneIndexOffset == other.LaneIndexOffset && WidthChange == other.WidthChange;
            }

            public override int GetHashCode()
            {
                return TickOffset ^ LaneIndexOffset ^ WidthChange;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }

    public class MoveSlideOperation : IOperation
    {
        public string Description { get { return "移动 SLIDE"; } }

        protected Slide Note;
        protected NotePosition BeforePosition { get; }
        protected NotePosition AfterPosition { get; }

        public MoveSlideOperation(Slide note, NotePosition before, NotePosition after)
        {
            Note = note;
            BeforePosition = before;
            AfterPosition = after;
        }

        public void Redo()
        {
            Note.StartTick = AfterPosition.StartTick;
            Note.SetPosition(AfterPosition.StartLaneIndex, AfterPosition.StartWidth);
        }

        public void Undo()
        {
            Note.StartTick = BeforePosition.StartTick;
            Note.SetPosition(BeforePosition.StartLaneIndex, BeforePosition.StartWidth);
        }

        public struct NotePosition
        {
            public int StartTick { get; }
            public int StartLaneIndex { get; }
            public int StartWidth { get; }

            public NotePosition(int startTick, int startLaneIndex, int startWidth)
            {
                StartTick = startTick;
                StartLaneIndex = startLaneIndex;
                StartWidth = startWidth;
            }

            public override bool Equals(object obj)
            {
                if (obj == null || !(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return StartTick == other.StartTick && StartLaneIndex == other.StartLaneIndex && StartWidth == other.StartWidth;
            }

            public override int GetHashCode()
            {
                return StartTick ^ StartLaneIndex ^ StartWidth;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }

    public class FlipSlideOperation : IOperation
    {
        public string Description { get { return "翻转 SLIDE"; } }

        protected Slide Note;

        public FlipSlideOperation(Slide note)
        {
            Note = note;
        }

        public void Redo()
        {
            Note.Flip();
        }

        public void Undo()
        {
            Note.Flip();
        }
    }

    public abstract class SlideStepNoteCollectionOperation : IOperation
    {
        public abstract string Description { get; }

        protected Slide ParentNote { get; }
        protected Slide.StepTap StepNote { get; }

        public SlideStepNoteCollectionOperation(Slide parent, Slide.StepTap stepNote)
        {
            ParentNote = parent;
            StepNote = stepNote;
        }

        public abstract void Redo();
        public abstract void Undo();
    }

    public class InsertSlideStepNoteOperation : SlideStepNoteCollectionOperation
    {
        public override string Description { get { return "添加 SLIDE 中继点"; } }

        public InsertSlideStepNoteOperation(Slide parent, Slide.StepTap stepNote) : base(parent, stepNote)
        {
        }

        public override void Redo()
        {
            ParentNote.StepNotes.Add(StepNote);
        }

        public override void Undo()
        {
            ParentNote.StepNotes.Remove(StepNote);
        }
    }

    public class RemoveSlideStepNoteOperation : SlideStepNoteCollectionOperation
    {
        public override string Description { get { return "添加 SLIDE 中继点"; } }

        public RemoveSlideStepNoteOperation(Slide parent, Slide.StepTap stepNote) : base(parent, stepNote)
        {
        }

        public override void Redo()
        {
            ParentNote.StepNotes.Remove(StepNote);
        }

        public override void Undo()
        {
            ParentNote.StepNotes.Add(StepNote);
        }
    }

    public class FlipAirSlideOperation : IOperation
    {
        public string Description { get { return "翻转 AIR-SLIDE"; } }

        protected AirSlide Note { get; }

        public FlipAirSlideOperation(AirSlide note)
        {
            Note = note;
        }

        // 与 Air / AirAction 保持一致：翻转/镜像时保持 AirSlide 与其母音符的绑定，
        // 不 detach / 不 rebind（detach 会让 AirSlide 退化为游离起点，保存→重开后
        // 需按位置重绑，一旦存在多个重合的母音符就会被误删）。
        // 调用方保证在同一翻转集合内包含的 AirSlide，其母音符也一同翻转；
        // AirSlide.Flip 本身是自逆的，因此 Undo 只需再调一次 Flip。
        public void Redo()
        {
            Note.Flip();
        }

        public void Undo()
        {
            Note.Flip();
        }
    }

    public class FlipCrushOperation : IOperation
    {
        public string Description { get { return "翻转 CRUSH"; } }

        protected Crush Note { get; }

        public FlipCrushOperation(Crush note)
        {
            Note = note;
        }

        public void Redo()
        {
            Note.Flip();
        }

        public void Undo()
        {
            Note.Flip();
        }
    }

    public class FlipAirHorizontalDirectionOperation : IOperation
    {
        public string Description { get { return "翻转 AIR"; } }

        protected Air Note { get; }

        public FlipAirHorizontalDirectionOperation(Air note)
        {
            Note = note;
        }

        public void Redo()
        {
            Note.Flip();
        }

        public void Undo()
        {
            Note.Flip();
        }
    }

    public class ChangeAirDirectionOperation : IOperation
    {
        public string Description { get { return "更改 AIR 方向"; } }

        protected Air Note { get; }
        protected AirDirection BeforeDirection { get; }
        protected AirDirection AfterDirection { get; }

        public ChangeAirDirectionOperation(Air note, AirDirection beforeDirection, AirDirection afterDirection)
        {
            Note = note;
            BeforeDirection = beforeDirection;
            AfterDirection = afterDirection;
        }

        public void Redo()
        {
            Apply(AfterDirection);
        }

        public void Undo()
        {
            Apply(BeforeDirection);
        }

        private void Apply(AirDirection direction)
        {
            Note.VerticalDirection = direction.VerticalDirection;
            Note.HorizontalDirection = direction.HorizontalDirection;
        }
    }

    public class ChangeAirActionOffsetOperation : IOperation
    {
        public string Description { get { return "更改 AIR-ACTION 位置"; } }

        protected AirAction.ActionNote Note { get; }
        protected int BeforeOffset { get; }
        protected int AfterOffset { get; }

        public ChangeAirActionOffsetOperation(AirAction.ActionNote note, int beforeOffset, int afterOffset)
        {
            Note = note;
            BeforeOffset = beforeOffset;
            AfterOffset = afterOffset;
        }

        public void Redo()
        {
            Note.Offset = AfterOffset;
        }

        public void Undo()
        {
            Note.Offset = BeforeOffset;
        }
    }

    public abstract class AirActionNoteOperationBase : IOperation
    {
        public abstract string Description { get; }

        protected AirAction ParentNote { get; }
        protected AirAction.ActionNote ActionNote { get; }

        public AirActionNoteOperationBase(AirAction parent, AirAction.ActionNote actionNote)
        {
            ParentNote = parent;
            ActionNote = actionNote;
        }

        public abstract void Redo();
        public abstract void Undo();
    }

    public class InsertAirActionNoteOperation : AirActionNoteOperationBase
    {
        public override string Description { get { return "添加 AIR-ACTION"; } }

        public InsertAirActionNoteOperation(AirAction parent, AirAction.ActionNote actionNote) : base(parent, actionNote)
        {
        }

        public override void Redo()
        {
            ParentNote.ActionNotes.Add(ActionNote);
        }

        public override void Undo()
        {
            ParentNote.ActionNotes.Remove(ActionNote);
        }
    }

    public class RemoveAirActionNoteOperation : AirActionNoteOperationBase
    {
        public override string Description { get { return "添加 AIR-ACTION"; } }

        public RemoveAirActionNoteOperation(AirAction parent, AirAction.ActionNote actionNote) : base(parent, actionNote)
        {
        }

        public override void Redo()
        {
            ParentNote.ActionNotes.Remove(ActionNote);
        }

        public override void Undo()
        {
            ParentNote.ActionNotes.Add(ActionNote);
        }
    }

    public class InsertAirSlideNoteOperation : IOperation
    {
        public string Description { get { return "添加 AIR-SLIDE 中继点"; } }

        protected AirSlide ParentNote { get; }
        protected AirSlideNote Note { get; }

        public InsertAirSlideNoteOperation(AirSlide parent, AirSlideNote note)
        {
            ParentNote = parent;
            Note = note;
        }

        public void Redo()
        {
            ParentNote.AirSlideNotes.Add(Note);
        }

        public void Undo()
        {
            ParentNote.AirSlideNotes.Remove(Note);
        }
    }

    public class RemoveAirSlideNoteOperation : IOperation
    {
        public string Description { get { return "删除 AIR-SLIDE 中继点"; } }

        protected AirSlide ParentNote { get; }
        protected AirSlideNote Note { get; }

        public RemoveAirSlideNoteOperation(AirSlide parent, AirSlideNote note)
        {
            ParentNote = parent;
            Note = note;
        }

        public void Redo()
        {
            ParentNote.AirSlideNotes.Remove(Note);
        }

        public void Undo()
        {
            ParentNote.AirSlideNotes.Add(Note);
        }
    }

    public class ChangeCrushStartWidthOperation : IOperation
    {
        public string Description { get { return "更改 CRUSH 宽度"; } }

        protected Crush Note { get; }
        protected int BeforeStartLaneIndex { get; }
        protected int BeforeStartWidth { get; }
        protected int BeforeEndLaneIndex { get; }
        protected int BeforeEndWidth { get; }
        public int AfterStartLaneIndex { get; set; }
        public int AfterStartWidth { get; set; }
        public int AfterEndLaneIndex { get; set; }
        public int AfterEndWidth { get; set; }

        public ChangeCrushStartWidthOperation(Crush note, int beforeStartLaneIndex, int beforeStartWidth, int beforeEndLaneIndex, int beforeEndWidth)
        {
            Note = note;
            BeforeStartLaneIndex = beforeStartLaneIndex;
            BeforeStartWidth = beforeStartWidth;
            BeforeEndLaneIndex = beforeEndLaneIndex;
            BeforeEndWidth = beforeEndWidth;
        }

        public void Redo()
        {
            if (Note.CrushLanes.Count > 0)
            {
                Note.CrushLanes[0].StartLaneIndex = AfterStartLaneIndex;
                Note.CrushLanes[0].StartWidth = AfterStartWidth;
                Note.CrushLanes[0].EndLaneIndex = AfterEndLaneIndex;
                Note.CrushLanes[0].EndWidth = AfterEndWidth;
            }
            Note.RegenerateNotes();
        }

        public void Undo()
        {
            if (Note.CrushLanes.Count > 0)
            {
                Note.CrushLanes[0].StartLaneIndex = BeforeStartLaneIndex;
                Note.CrushLanes[0].StartWidth = BeforeStartWidth;
                Note.CrushLanes[0].EndLaneIndex = BeforeEndLaneIndex;
                Note.CrushLanes[0].EndWidth = BeforeEndWidth;
            }
            Note.RegenerateNotes();
        }
    }

    public class MoveAirSlideNoteOperation : IOperation
    {
        public string Description { get { return "移动 AIR-SLIDE 中继点"; } }

        protected AirSlideNote Note { get; }
        protected NotePosition BeforePosition { get; }
        protected NotePosition AfterPosition { get; }

        public MoveAirSlideNoteOperation(AirSlideNote note, NotePosition before, NotePosition after)
        {
            Note = note;
            BeforePosition = before;
            AfterPosition = after;
        }

        public void Redo()
        {
            Note.Tick = AfterPosition.Tick;
            Note.LaneIndex = AfterPosition.LaneIndex;
        }

        public void Undo()
        {
            Note.Tick = BeforePosition.Tick;
            Note.LaneIndex = BeforePosition.LaneIndex;
        }

        public struct NotePosition
        {
            public int Tick { get; }
            public int LaneIndex { get; }

            public NotePosition(int tick, int laneIndex)
            {
                Tick = tick;
                LaneIndex = laneIndex;
            }

            public override bool Equals(object obj)
            {
                if (obj == null || !(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return Tick == other.Tick && LaneIndex == other.LaneIndex;
            }

            public override int GetHashCode()
            {
                return Tick ^ LaneIndex;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }

    public class ChangeAirSlideNoteWidthOperation : IOperation
    {
        public string Description { get { return "更改 AIR-SLIDE 中继点宽度"; } }

        protected AirSlideNote Note { get; }
        protected NotePosition BeforePosition { get; }
        protected NotePosition AfterPosition { get; }

        public ChangeAirSlideNoteWidthOperation(AirSlideNote note, NotePosition before, NotePosition after)
        {
            Note = note;
            BeforePosition = before;
            AfterPosition = after;
        }

        public void Redo()
        {
            Note.LaneIndex = AfterPosition.LaneIndex;
            Note.Width = AfterPosition.Width;
        }

        public void Undo()
        {
            Note.LaneIndex = BeforePosition.LaneIndex;
            Note.Width = BeforePosition.Width;
        }

        public struct NotePosition
        {
            public int LaneIndex { get; }
            public int Width { get; }

            public NotePosition(int laneIndex, int width)
            {
                LaneIndex = laneIndex;
                Width = width;
            }

            public override bool Equals(object obj)
            {
                if (obj == null || !(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return LaneIndex == other.LaneIndex && Width == other.Width;
            }

            public override int GetHashCode()
            {
                return LaneIndex ^ Width;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }

    public class ChangeSlaNoteDurationOperation : IOperation
    {
        public string Description { get { return "更改 SLA 长度"; } }

        protected SlaNote Note { get; }
        protected int BeforeDuration { get; }
        protected int AfterDuration { get; }

        public ChangeSlaNoteDurationOperation(SlaNote note, int beforeDuration, int afterDuration)
        {
            Note = note;
            BeforeDuration = beforeDuration;
            AfterDuration = afterDuration;
        }

        public void Redo()
        {
            Note.Duration = AfterDuration;
        }

        public void Undo()
        {
            Note.Duration = BeforeDuration;
        }
    }

    public class MoveSlaNoteOperation : IOperation
    {
        public string Description { get { return "移动 SLA"; } }

        protected SlaNote Note { get; }
        protected NotePosition BeforePosition { get; }
        protected NotePosition AfterPosition { get; }

        public MoveSlaNoteOperation(SlaNote note, NotePosition before, NotePosition after)
        {
            Note = note;
            BeforePosition = before;
            AfterPosition = after;
        }

        public void Redo()
        {
            Note.StartTick = AfterPosition.StartTick;
            Note.SetPosition(AfterPosition.LaneIndex, AfterPosition.Width);
        }

        public void Undo()
        {
            Note.StartTick = BeforePosition.StartTick;
            Note.SetPosition(BeforePosition.LaneIndex, BeforePosition.Width);
        }

        public struct NotePosition
        {
            public int StartTick { get; }
            public int LaneIndex { get; }
            public int Width { get; set; }

            public NotePosition(int startTick, int laneIndex, int width)
            {
                StartTick = startTick;
                LaneIndex = laneIndex;
                Width = width;
            }

            public override bool Equals(object obj)
            {
                if (obj == null || !(obj is NotePosition)) return false;
                NotePosition other = (NotePosition)obj;
                return StartTick == other.StartTick && LaneIndex == other.LaneIndex && Width == other.Width;
            }

            public override int GetHashCode()
            {
                return StartTick ^ LaneIndex ^ Width;
            }

            public static bool operator ==(NotePosition a, NotePosition b)
            {
                return a.Equals(b);
            }

            public static bool operator !=(NotePosition a, NotePosition b)
            {
                return !a.Equals(b);
            }
        }
    }
}
