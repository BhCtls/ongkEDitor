using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    public class ConvertBezierSlideOperation : IOperation
    {
        private readonly Slide slide;
        private readonly List<Slide.StepTap> bezierStepTaps;
        private readonly List<Slide.StepTap> straightStepTaps;

        public string Description
        {
            get { return "转换贝塞尔 SLIDE"; }
        }

        public Slide Slide
        {
            get { return slide; }
        }

        public List<Slide.StepTap> BezierStepTaps
        {
            get { return bezierStepTaps; }
        }

        public List<Slide.StepTap> StraightStepTaps
        {
            get { return straightStepTaps; }
        }

        public ConvertBezierSlideOperation(Slide slide, List<Slide.StepTap> bezierStepTaps, List<Slide.StepTap> straightStepTaps)
        {
            this.slide = slide;
            this.bezierStepTaps = bezierStepTaps;
            this.straightStepTaps = straightStepTaps;
        }

        public void Redo()
        {
            // 制御点を直線補間点で置き換え
            var stepNotes = slide.StepNotes;
            stepNotes.Clear();
            stepNotes.AddRange(straightStepTaps);
        }

        public void Undo()
        {
            // 元の制御点リストに戻す
            var stepNotes = slide.StepNotes;
            stepNotes.Clear();
            stepNotes.AddRange(bezierStepTaps);
        }
    }
}
