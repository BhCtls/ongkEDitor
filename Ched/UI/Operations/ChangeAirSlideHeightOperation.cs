using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    public sealed class ChangeAirSlideHeightOperation : IOperation
    {
        public string Description => "调整 AIR-SLIDE 高度";
        private readonly AirSlide slide;
        private readonly AirSlideNote note;
        private readonly float before;
        private readonly float after;

        public ChangeAirSlideHeightOperation(AirSlide slide, AirSlideNote note, float before, float after)
        {
            this.slide = slide;
            this.note = note;
            this.before = before;
            this.after = after;
        }

        private void SetHeight(float height)
        {
            if (note == null) slide.StartHeight = height;
            else note.Height = height;
        }

        public void Undo() => SetHeight(before);
        public void Redo() => SetHeight(after);
    }
}
