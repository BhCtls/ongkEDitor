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
        private List<Bullet> bullets;
        [Newtonsoft.Json.JsonProperty]
        private List<Crush> crushes;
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

        /// <summary>绑定在 Damage(弹幕组) 上的子弹。</summary>
        public List<Bullet> Bullets
        {
            get { return bullets; }
            set { bullets = value ?? new List<Bullet>(); }
        }

        public List<Crush> Crushes
        {
            get { return crushes; }
            set { crushes = value; }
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
            Flicks = new List<Flick>();
            Damages = new List<Damage>();
            Bullets = new List<Bullet>();
            Crushes = new List<Crush>();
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
            Flicks = collection.Flicks.ToList();
            Damages = collection.Damages.ToList();
            Bullets = collection.Bullets.ToList();
            Crushes = collection.Crushes.ToList();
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
            var longNotes = Holds.Cast<ILongNote>().Concat(Slides).ToList();
            int lastShortNoteTick = shortNotes.Count == 0 ? 0 : shortNotes.Max(p => p.Tick);
            int lastLongNoteTick = longNotes.Count == 0 ? 0 : longNotes.Max(p => p.StartTick + p.GetDuration());
            int lastCrushTick = Crushes.Count == 0 ? 0 : Crushes.Max(p => p.EndTick);
            int lastSlaTick = Slas.Count == 0 ? 0 : Slas.Max(p => p.EndTick);
            int lastLineTick = Lines.Count == 0 ? 0 : Lines.Max(p => p.StartTick + p.GetDuration());
            int lastBoundTick = Math.Max(LineChips.Count == 0 ? 0 : LineChips.Max(p => p.Tick), LineLongs.Count == 0 ? 0 : LineLongs.Max(p => p.EndTick));
            return Math.Max(Math.Max(Math.Max(Math.Max(lastShortNoteTick, lastLongNoteTick), Math.Max(lastCrushTick, lastSlaTick)), lastLineTick), lastBoundTick);
        }

        /// <summary>
        /// 删除所绑定的 Damage 已不在谱面上的子弹，返回删除的个数。
        /// </summary>
        public int RemoveOrphanBullets()
        {
            var damageSet = new HashSet<Damage>(Damages);
            return Bullets.RemoveAll(p => p.Damage == null || !damageSet.Contains(p.Damage));
        }

        /// <summary>
        /// 删除宿主（Slide / PATTERN HOLD / Line）已不在谱面上的 CHIP / LONG（脱绑音符），返回删除的个数。
        /// </summary>
        public int RemoveOrphanLineNotes()
        {
            var hosts = new HashSet<ILineHost>(Slides.Cast<ILineHost>().Concat(Holds).Concat(Lines));
            int removed = LineChips.RemoveAll(p => p.Host == null || !hosts.Contains(p.Host));
            removed += LineLongs.RemoveAll(p => p.Host == null || !hosts.Contains(p.Host));
            return removed;
        }

        /// <summary>
        /// 全Crushの自動生成ノートを取得します。
        /// </summary>
        public IEnumerable<CrushNote> GetGeneratedCrushNotes()
        {
            return Crushes.SelectMany(c => c.CrushNotes);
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
                ExSideHelper.ScaleTicks(hold, factor);
            }

            foreach (var slide in Slides)
            {
                slide.StartTick = (int)(slide.StartTick * factor);
                foreach (var step in slide.StepNotes)
                    step.TickOffset = (int)(step.TickOffset * factor);
                ExSideHelper.ScaleTicks(slide, factor);
            }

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
        }
    }
}
