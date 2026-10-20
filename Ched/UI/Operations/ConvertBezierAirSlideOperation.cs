using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    public class ConvertBezierAirSlideOperation : IOperation
    {
        private readonly AirSlide airSlide;
        private readonly List<AirSlideNote> originalNotes;
        private readonly List<AirSlideNote> bakedNotes;
        private readonly bool originalIsFitCurve;

        public string Description
        {
            get { return "转换贝塞尔 AIR-SLIDE"; }
        }

        public AirSlide AirSlide
        {
            get { return airSlide; }
        }

        public List<AirSlideNote> OriginalNotes
        {
            get { return originalNotes; }
        }

        public List<AirSlideNote> BakedNotes
        {
            get { return bakedNotes; }
        }

        public ConvertBezierAirSlideOperation(AirSlide airSlide, List<AirSlideNote> originalNotes, List<AirSlideNote> bakedNotes)
        {
            this.airSlide = airSlide;
            this.originalNotes = originalNotes;
            this.bakedNotes = bakedNotes;
            this.originalIsFitCurve = airSlide.IsFitCurve;
        }

        public void Redo()
        {
            var notes = airSlide.AirSlideNotes;
            notes.Clear();
            notes.AddRange(bakedNotes);

            // IsFitCurve 模式的 Slide 在烘焙后需要清除 IsFitCurve
            // 这里展开一个检查：如果 originalIsFitCurve 为 true，
            // 则在 Redo 时也清除 IsFitCurve
            if (bakedNotes.Count > 0 && originalIsFitCurve)
            {
                airSlide.IsFitCurve = false;
            }
        }

        public void Undo()
        {
            var notes = airSlide.AirSlideNotes;
            notes.Clear();
            notes.AddRange(originalNotes);

            // 恢复 IsFitCurve 标志
            airSlide.IsFitCurve = originalIsFitCurve;
        }
    }
}
