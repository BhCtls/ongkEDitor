using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Ched.Core.Notes;
using Ched.UI.Operations;

namespace Ched.UI
{
    public partial class NoteView
    {
        private Timer airSlideHeightTimer;
        private AirSlide heightAirSlide;
        // null denotes the AIR-SLIDE start point.
        private AirSlideNote heightAirSlideNote;
        private MouseEventArgs heightMouseDown;
        private bool airSlideHeightVisible;
        private float originalAirSlideHeight;
        private int heightWheelDelta;

        private bool CanEditAirSlideHeight => Editable && EditMode == EditMode.Edit
            && NewNoteType == NoteType.AirSlide;

        private bool IsHeightTargetPresent => heightAirSlide != null
            && Notes.AirSlides.Contains(heightAirSlide)
            && (heightAirSlideNote == null || heightAirSlide.AirSlideNotes.Contains(heightAirSlideNote));

        private float SelectedAirSlideHeight
        {
            get { return heightAirSlideNote == null ? heightAirSlide.StartHeight : heightAirSlideNote.Height; }
            set
            {
                if (heightAirSlideNote == null) heightAirSlide.StartHeight = value;
                else heightAirSlideNote.Height = value;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            EndAirSlideHeightGesture();
            if (e.Button == MouseButtons.Left && CanEditAirSlideHeight && FindAirSlideHeightTarget(e.Location))
            {
                Focus();
                heightMouseDown = e;
                heightWheelDelta = 0;
                Capture = true;
                if (airSlideHeightTimer == null)
                {
                    airSlideHeightTimer = new Timer(components) { Interval = 500 };
                    airSlideHeightTimer.Tick += (sender, args) =>
                    {
                        airSlideHeightTimer.Stop();
                        if (!CanEditAirSlideHeight || !IsHeightTargetPresent || !Capture)
                        {
                            EndAirSlideHeightGesture();
                            return;
                        }
                        originalAirSlideHeight = SelectedAirSlideHeight;
                        airSlideHeightVisible = true;
                        Cursor = Cursors.Default;
                        Invalidate();
                    };
                }
                airSlideHeightTimer.Start();
                return;
            }
            base.OnMouseDown(e);
        }

        private bool FindAirSlideHeightTarget(Point location)
        {
            PointF position;
            using (var identity = new Matrix())
            using (var matrix = GetDrawingMatrix(identity))
            {
                matrix.Invert();
                position = matrix.TransformPoint(location);
            }

            // Match the existing node edit order, including invisible and Bezier nodes.
            foreach (var slide in Notes.AirSlides.Reverse())
            {
                foreach (var note in slide.AirSlideNotes.OrderByDescending(n => n.Tick))
                {
                    if (!GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width).Contains(position)) continue;
                    heightAirSlide = slide;
                    heightAirSlideNote = note;
                    return true;
                }
            }
            foreach (var slide in Notes.AirSlides.Reverse())
            {
                if (!GetClickableRectFromNotePosition(slide.StartTick, slide.StartLaneIndex, slide.StartWidth).Contains(position)) continue;
                heightAirSlide = slide;
                heightAirSlideNote = null;
                return true;
            }
            return false;
        }

        private bool HandleAirSlideHeightMouseMove(MouseEventArgs e)
        {
            if (heightMouseDown == null) return false;
            if (!CanEditAirSlideHeight || !IsHeightTargetPresent)
            {
                EndAirSlideHeightGesture();
                return true;
            }
            if (airSlideHeightVisible) return true;

            var dragSize = SystemInformation.DragSize;
            var clickArea = new Rectangle(heightMouseDown.X - dragSize.Width / 2,
                heightMouseDown.Y - dragSize.Height / 2, dragSize.Width, dragSize.Height);
            if (clickArea.Contains(e.Location)) return true;

            // Once dragging begins, hand the original press to the existing edit handlers.
            var press = heightMouseDown;
            EndAirSlideHeightGesture(false);
            base.OnMouseDown(press);
            // Rx attaches the drag listeners through the UI synchronization context.
            // Queue the first move behind those registrations so it is not lost.
            BeginInvoke(new Action(() => base.OnMouseMove(e)));
            return true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && heightMouseDown != null)
            {
                var press = heightMouseDown;
                bool replayClick = !airSlideHeightVisible && CanEditAirSlideHeight && IsHeightTargetPresent;
                EndAirSlideHeightGesture(false);
                if (replayClick)
                {
                    base.OnMouseDown(press);
                    BeginInvoke(new Action(() => base.OnMouseUp(e)));
                }
                Capture = false;
                return;
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (airSlideHeightVisible && CanEditAirSlideHeight && IsHeightTargetPresent)
            {
                heightWheelDelta += e.Delta;
                int steps = heightWheelDelta / SystemInformation.MouseWheelScrollDelta;
                heightWheelDelta %= SystemInformation.MouseWheelScrollDelta;
                double nextHeight = Math.Max(0d, SelectedAirSlideHeight + steps * 0.5d);
                if (steps != 0 && !double.IsNaN(nextHeight) && nextHeight <= float.MaxValue)
                {
                    SelectedAirSlideHeight = (float)Math.Round(nextHeight, 1, MidpointRounding.AwayFromZero);
                    Invalidate();
                }
                // Do not raise MouseWheel: MainForm uses that event to scroll the chart.
                if (e is HandledMouseEventArgs handled) handled.Handled = true;
                return;
            }
            EndAirSlideHeightGesture();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) EndAirSlideHeightGesture(false);
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            EndAirSlideHeightGesture();
            base.OnLostFocus(e);
        }

        private void EndAirSlideHeightGesture(bool releaseCapture = true)
        {
            if (heightMouseDown == null) return;
            airSlideHeightTimer?.Stop();
            IOperation operation = airSlideHeightVisible && IsHeightTargetPresent
                && originalAirSlideHeight != SelectedAirSlideHeight
                ? new ChangeAirSlideHeightOperation(heightAirSlide, heightAirSlideNote,
                    originalAirSlideHeight, SelectedAirSlideHeight)
                : null;
            heightMouseDown = null;
            heightAirSlide = null;
            heightAirSlideNote = null;
            airSlideHeightVisible = false;
            heightWheelDelta = 0;
            if (releaseCapture) Capture = false;
            if (operation != null) OperationManager.Push(operation);
            Invalidate();
        }

        private void DrawAirSlideHeightHint(Graphics graphics)
        {
            if (!airSlideHeightVisible || !IsHeightTargetPresent) return;
            int tick = heightAirSlideNote?.Tick ?? heightAirSlide.StartTick;
            int lane = heightAirSlideNote?.LaneIndex ?? heightAirSlide.StartLaneIndex;
            int width = heightAirSlideNote?.Width ?? heightAirSlide.StartWidth;
            var rect = GetRectFromNotePosition(tick, lane, width);
            PointF anchor;
            using (var identity = new Matrix())
            using (var matrix = GetDrawingMatrix(identity))
                anchor = matrix.TransformPoint(new PointF(rect.Right, GetYPositionFromTick(tick)));

            using (var font = new Font(Font.FontFamily, 7f))
            {
                string text = SelectedAirSlideHeight.ToString("0.0", CultureInfo.InvariantCulture);
                var size = graphics.MeasureString(text, font);
                graphics.DrawString(text, font, Brushes.Orange,
                    new PointF(anchor.X + 3, anchor.Y - size.Height / 2));
            }
        }
    }
}
