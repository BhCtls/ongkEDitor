using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core.Notes;

namespace Ched.Core
{
    /// <summary>
    /// ノーツを格納するコレクションを表すクラスです。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class NoteCollection
    {
        [Newtonsoft.Json.JsonProperty]
        private List<Tap> taps;
        [Newtonsoft.Json.JsonProperty]
        private List<ExTap> exTaps;
        [Newtonsoft.Json.JsonProperty]
        private List<Hold> holds;
        [Newtonsoft.Json.JsonProperty]
        private List<Slide> slides;
        [Newtonsoft.Json.JsonProperty]
        private List<Flick> flicks;
        [Newtonsoft.Json.JsonProperty]
        private List<Damage> damages;
        [Newtonsoft.Json.JsonProperty]
        private List<Air> airs;
        [Newtonsoft.Json.JsonProperty]
        private List<AirAction> airActions;
        [Newtonsoft.Json.JsonProperty]
        private List<Crush> crushes;
        [Newtonsoft.Json.JsonProperty]
        private List<AirSlide> airSlides;
        [Newtonsoft.Json.JsonProperty]
        private List<SlaNote> slas;
        [Newtonsoft.Json.JsonProperty]
        private List<Line> lines;
        [Newtonsoft.Json.JsonProperty]
        private List<LineChip> lineChips;
        [Newtonsoft.Json.JsonProperty]
        private List<LineLong> lineLongs;

        public List<Tap> Taps
        {
            get { return taps; }
            set { taps = value; }
        }

        public List<ExTap> ExTaps
        {
            get { return exTaps; }
            set { exTaps = value; }
        }

        public List<Hold> Holds
        {
            get { return holds; }
            set { holds = value; }
        }

        public List<Slide> Slides
        {
            get { return slides; }
            set { slides = value; }
        }

        public List<Air> Airs
        {
            get { return airs; }
            set { airs = value; }
        }

        public List<AirAction> AirActions
        {
            get { return airActions; }
            set { airActions = value; }
        }

        public List<Flick> Flicks
        {
            get { return flicks; }
            set { flicks = value; }
        }

        public List<Damage> Damages
        {
            get { return damages; }
            set { damages = value; }
        }

        public List<Crush> Crushes
        {
            get { return crushes; }
            set { crushes = value; }
        }

        public List<AirSlide> AirSlides
        {
            get { return airSlides; }
            set { airSlides = value; }
        }

        public List<SlaNote> Slas
        {
            get { return slas; }
            set { slas = value; }
        }

        public List<Line> Lines
        {
            get { return lines; }
            set { lines = value ?? new List<Line>(); }
        }

        public List<LineChip> LineChips
        {
            get { return lineChips; }
            set { lineChips = value ?? new List<LineChip>(); }
        }

        public List<LineLong> LineLongs
        {
            get { return lineLongs; }
            set { lineLongs = value ?? new List<LineLong>(); }
        }

        public NoteCollection()
        {
            Taps = new List<Tap>();
            ExTaps = new List<ExTap>();
            Holds = new List<Hold>();
            Slides = new List<Slide>();
            Airs = new List<Air>();
            AirActions = new List<AirAction>();
            Flicks = new List<Flick>();
            Damages = new List<Damage>();
            Crushes = new List<Crush>();
            AirSlides = new List<AirSlide>();
            Slas = new List<SlaNote>();
            Lines = new List<Line>();
            LineChips = new List<LineChip>();
            LineLongs = new List<LineLong>();
        }

        public NoteCollection(NoteCollection collection)
        {
            Taps = collection.Taps.ToList();
            ExTaps = collection.ExTaps.ToList();
            Holds = collection.Holds.ToList();
            Slides = collection.Slides.ToList();
            Airs = collection.Airs.ToList();
            AirActions = collection.AirActions.ToList();
            Flicks = collection.Flicks.ToList();
            Damages = collection.Damages.ToList();
            Crushes = collection.Crushes.ToList();
            AirSlides = collection.AirSlides.ToList();
            Slas = collection.Slas.ToList();
            Lines = collection.Lines.ToList();
            LineChips = collection.LineChips.ToList();
            LineLongs = collection.LineLongs.ToList();
        }

        public IEnumerable<TappableBase> GetShortNotes()
        {
            return Taps.Cast<TappableBase>().Concat(ExTaps).Concat(Flicks).Concat(Damages);
        }

        /// <summary>
        /// 譜面に含まれるすべてのノートのうち、最後の tick を取得します。
        /// </summary>
        public int GetLastTick()
        {
            var shortNotes = GetShortNotes().ToList();
            var longNotes = Holds.Cast<ILongNote>().Concat(Slides).Concat(AirActions).ToList();
            int lastShortNoteTick = shortNotes.Count == 0 ? 0 : shortNotes.Max(p => p.Tick);
            int lastLongNoteTick = longNotes.Count == 0 ? 0 : longNotes.Max(p => p.StartTick + p.GetDuration());
            int lastAirSlideTick = AirSlides.Count == 0 ? 0 : AirSlides.Max(p => p.StartTick + p.GetDuration());
            int lastCrushTick = Crushes.Count == 0 ? 0 : Crushes.Max(p => p.EndTick);
            int lastSlaTick = Slas.Count == 0 ? 0 : Slas.Max(p => p.EndTick);
            int lastLineTick = Lines.Count == 0 ? 0 : Lines.Max(p => p.StartTick + p.GetDuration());
            int lastBoundTick = Math.Max(LineChips.Count == 0 ? 0 : LineChips.Max(p => p.Tick), LineLongs.Count == 0 ? 0 : LineLongs.Max(p => p.EndTick));
            return Math.Max(Math.Max(Math.Max(Math.Max(Math.Max(lastShortNoteTick, lastLongNoteTick), Math.Max(lastAirSlideTick, lastCrushTick)), lastSlaTick), lastLineTick), lastBoundTick);
        }

        /// <summary>
        /// Air 系ノートの親として参照できるすべてのノートを取得します。
        /// </summary>
        public IEnumerable<IAirable> GetAirables()
        {
            return GetShortNotes().Cast<IAirable>()
                .Concat(Holds.SelectMany(p => new IAirable[] { p.StartNote, p.EndNote }))
                .Concat(Slides.SelectMany(p => new IAirable[] { p.StartNote }.Concat(p.StepNotes)));
        }

        /// <summary>
        /// AirSlide の保存済み起点から、現在のコレクション内にある親ノートを再解決します。
        /// 一意に特定できない場合はローカル起点のまま保持します。
        /// </summary>
        public void ResolveAirSlideParents()
        {
            var candidates = new HashSet<IAirable>(GetAirables());
            foreach (var airSlide in AirSlides)
            {
                if (airSlide == null) continue;
                if (airSlide.ParentNote != null && candidates.Contains(airSlide.ParentNote)) continue;
                if (!airSlide.TryRebindParent(candidates)) airSlide.DetachParent();
            }
        }

        [System.Runtime.Serialization.OnDeserialized]
        private void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
        {
            ResolveAirSlideParents();
        }

        /// <summary>
        /// 全Crushの自動生成ノートを取得します。
        /// </summary>
        public IEnumerable<CrushNote> GetGeneratedCrushNotes()
        {
            return Crushes.SelectMany(c => c.CrushNotes);
        }

        /// <summary>
        /// 全AirSlideの中継点を取得します。
        /// </summary>
        public IEnumerable<AirSlideNote> GetAirSlideNotes()
        {
            return AirSlides.SelectMany(s => s.AirSlideNotes);
        }

        public void UpdateTicksPerBeat(double factor)
        {
            foreach (var note in GetShortNotes())
                note.Tick = (int)(note.Tick * factor);
            foreach (var sla in Slas)
                sla.StartTick = (int)(sla.StartTick * factor);

            foreach (var line in Lines)
            {
                line.StartTick = (int)(line.StartTick * factor);
                foreach (var step in line.Steps)
                    step.TickOffset = Math.Max(1, (int)(step.TickOffset * factor));
            }

            // 绑定音符以相对宿主起点的偏移保存，宿主自身的缩放在各自的循环里进行
            foreach (var chip in LineChips)
                chip.ScaleTicks(factor);
            foreach (var lineLong in LineLongs)
                lineLong.ScaleTicks(factor);

            foreach (var hold in Holds)
            {
                hold.StartTick = (int)(hold.StartTick * factor);
                hold.Duration = (int)(hold.Duration * factor);
            }

            foreach (var slide in Slides)
            {
                slide.StartTick = (int)(slide.StartTick * factor);
                foreach (var step in slide.StepNotes)
                    step.TickOffset = (int)(step.TickOffset * factor);
            }

            foreach (var action in AirActions.SelectMany(p => p.ActionNotes))
                action.Offset = (int)(action.Offset * factor);

            foreach (var crush in Crushes)
            {
                crush.StartTick = (int)(crush.StartTick * factor);
                crush.EndTick = (int)(crush.EndTick * factor);
                // CrushLane internal fields are now via properties
                foreach (var lane in crush.CrushLanes)
                {
                    lane.StartTick = (int)(lane.StartTick * factor);
                    lane.EndTick = (int)(lane.EndTick * factor);
                }
                crush.RegenerateNotes();
            }

            foreach (var airSlide in AirSlides)
            {
                foreach (var note in airSlide.AirSlideNotes)
                    note.Tick = (int)(note.Tick * factor);
            }
        }
    }
}
