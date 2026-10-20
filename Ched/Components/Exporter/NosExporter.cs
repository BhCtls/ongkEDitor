using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;

namespace Ched.Components.Exporter
{
    public class NosExporter
    {
        public string FormatName { get { return "NOS (Nostalgia)"; } }

        private const int TPS = 1920;

        public void Export(string path, ScoreBook book)
        {
            var doc = BuildXml(book);
            using (var w = XmlWriter.Create(path, new XmlWriterSettings { Indent = true, Encoding = System.Text.Encoding.UTF8 }))
            {
                doc.Save(w);
            }
        }

        private XDocument BuildXml(ScoreBook book)
        {
            var bpms = book.Score.Events.BpmChangeEvents.OrderBy(e => e.Tick).ToList();
            decimal firstBpm = bpms.Count > 0 ? (decimal)bpms[0].Bpm : 120m;
            int minScale = 1, maxScale = 88;
            int musicFinishMsec = CalcMusicFinishMsec(book, bpms);

            var root = new XElement("music_score");
            root.Add(BH(book, bpms, firstBpm, minScale, maxScale, musicFinishMsec));
            root.Add(BN(book, firstBpm, bpms));
            root.Add(BE(bpms, firstBpm));
            root.Add(BBD(bpms, musicFinishMsec, firstBpm));
            root.Add(BTI());
            root.Add(BVZ(book, bpms, firstBpm));
            return new XDocument(new XDeclaration("1.0", "utf-8", null), root);
        }

        #region Header

        private XElement BH(ScoreBook book, List<BpmChangeEvent> bpms, decimal fbpm,
            int minScale, int maxScale, int mfMsec)
        {
            return new XElement("header",
                new XElement("max_scale", maxScale, new XAttribute(XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance"), "s32")),
                new XElement("min_scale", minScale, new XAttribute(XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance"), "s32")),
                new XElement("file_version", 1, new XAttribute(XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance"), "s16")),
                new XElement("first_bpm", (long)(fbpm * 100000m), new XAttribute(XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance"), "s64")),
                new XElement("music_finish_time_msec", mfMsec, new XAttribute(XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance"), "s32"))
            );
        }

        private int CalcMusicFinishMsec(ScoreBook book, List<BpmChangeEvent> bpms)
        {
            int lastTick = 0;
            foreach (var t in book.Score.Notes.Taps) if (t.Tick > lastTick) lastTick = t.Tick;
            foreach (var h in book.Score.Notes.Holds) { int e = h.StartTick + h.Duration; if (e > lastTick) lastTick = e; }
            foreach (var s in book.Score.Notes.Slides) { int e = s.StartTick + (s.StepNotes.Count > 0 ? s.StepNotes.Max(x => x.TickOffset) : 0); if (e > lastTick) lastTick = e; }
            if (lastTick == 0) return 10000;
            return T2M(lastTick, bpms, bpms.Count > 0 ? (decimal)bpms[0].Bpm : 120m) + 2000;
        }
        #endregion

        #region Note data

        private XElement BN(ScoreBook book, decimal fbpm, List<BpmChangeEvent> bpms)
        {
            var nd = new XElement("note_data");
            int ri = 1;
            var allNotes = new List<Tuple<int, XElement>>();

            // TAP
            foreach (var t in book.Score.Notes.Taps)
                allNotes.Add(Tuple.Create(t.Tick, NoteToXml(t.Tick, t.LaneIndex, t.Width, 0, ref ri, fbpm, bpms, 0)));
            // ExTap -> type=0
            foreach (var t in book.Score.Notes.ExTaps)
                allNotes.Add(Tuple.Create(t.Tick, NoteToXml(t.Tick, t.LaneIndex, t.Width, 0, ref ri, fbpm, bpms, 0)));
            // HOLD -> type=2 or 8
            foreach (var h in book.Score.Notes.Holds)
            {
                int nt = h.Duration < TPS / 2 ? 8 : 2;
                allNotes.Add(Tuple.Create(h.StartTick, HoldToXml(h, nt, ref ri, fbpm, bpms, 0)));
            }
            // FLICK -> type=0 (downgrade)
            foreach (var f in book.Score.Notes.Flicks)
                allNotes.Add(Tuple.Create(f.Tick, NoteToXml(f.Tick, f.LaneIndex, f.Width, 0, ref ri, fbpm, bpms, 0)));
            // SLIDE -> type=4 chain
            foreach (var s in book.Score.Notes.Slides)
                allNotes.AddRange(SlideToChain(s, ref ri, fbpm, bpms));

            // 按时间排序输出
            foreach (var item in allNotes.OrderBy(x => x.Item1).ThenBy(x => (int?)x.Item2.Element("index") ?? 0))
                nd.Add(item.Item2);
            return nd;
        }

        private XElement NoteToXml(int tick, int lane, int w, int noteType, ref int idx,
            decimal fbpm, List<BpmChangeEvent> bpms, int hand)
        {
            int msec = T2M(tick, bpms, fbpm);
            int emsec = msec + 200;
            int gate = emsec - msec;
            if (gate < 50) gate = 50;
            int mk = Math.Max(0, lane);
            int mx = mk + Math.Max(1, w);
            int sp = LaneToScale(lane);
            int i = idx++;

            var n = new XElement("note",
                new XElement("index", i, A("s32")),
                new XElement("start_timing_msec", msec, A("s32")),
                new XElement("end_timing_msec", emsec, A("s32")),
                new XElement("gate_time_msec", gate, A("s32")),
                new XElement("scale_piano", sp, A("u8")),
                new XElement("min_key_index", mk, A("s32")),
                new XElement("max_key_index", mx, A("s32")),
                new XElement("note_type", noteType, A("s32")),
                new XElement("hand", hand, A("s32")),
                new XElement("key_kind", 0, A("s32")),
                new XElement("param1", -1, A("s32")),
                new XElement("param2", -1, A("s32")),
                new XElement("param3", 0, A("s32")),
                MakeSubNote(msec, emsec + 500, sp, hand)
            );
            return n;
        }

        private XElement HoldToXml(Hold h, int noteType, ref int idx, decimal fbpm,
            List<BpmChangeEvent> bpms, int hand)
        {
            int msec = T2M(h.StartTick, bpms, fbpm);
            int endTick = h.StartTick + h.Duration;
            int emsec = T2M(endTick, bpms, fbpm);
            int gate = emsec - msec;
            if (gate < 100) gate = 100;
            int mk = Math.Max(0, h.LaneIndex);
            int mx = mk + Math.Max(1, h.Width);
            int sp = LaneToScale(h.LaneIndex);
            int i = idx++;

            var n = new XElement("note",
                new XElement("index", i, A("s32")),
                new XElement("start_timing_msec", msec, A("s32")),
                new XElement("end_timing_msec", emsec, A("s32")),
                new XElement("gate_time_msec", gate, A("s32")),
                new XElement("scale_piano", sp, A("u8")),
                new XElement("min_key_index", mk, A("s32")),
                new XElement("max_key_index", mx, A("s32")),
                new XElement("note_type", noteType, A("s32")),
                new XElement("hand", hand, A("s32")),
                new XElement("key_kind", 0, A("s32")),
                new XElement("param1", -1, A("s32")),
                new XElement("param2", -1, A("s32")),
                new XElement("param3", 0, A("s32")),
                MakeSubNote(msec, emsec + 500, sp, hand)
            );
            return n;
        }

        private List<Tuple<int, XElement>> SlideToChain(Slide s, ref int idx,
            decimal fbpm, List<BpmChangeEvent> bpms)
        {
            var result = new List<Tuple<int, XElement>>();
            int st = s.StartTick; int sl = s.StartLaneIndex; int sw = s.StartWidth;
            var steps = s.StepNotes.OrderBy(x => x.TickOffset).ToList();
            if (steps.Count == 0) return result;

            int prevIdx = -1;
            for (int i = -1; i < steps.Count; i++)
            {
                int tick, lane, w;
                if (i == -1) { tick = st; lane = sl; w = sw; }
                else { tick = st + steps[i].TickOffset; lane = sl + steps[i].LaneIndexOffset; w = sw + steps[i].WidthChange; }
                int msec = T2M(tick, bpms, fbpm);
                int emsec = (i < steps.Count - 1) ? T2M(st + steps[i + 1].TickOffset, bpms, fbpm) : msec + 300;
                int gate = emsec - msec; if (gate < 50) gate = 50;
                int mk = Math.Max(0, lane); int mx = mk + Math.Max(1, w);
                int sp = LaneToScale(lane);
                int curIdx = idx++;

                int p1 = prevIdx; int p2 = -1;
                if (i == steps.Count - 1) p2 = -1;
                if (prevIdx == -1) p1 = -1;
                if (i < steps.Count - 1) p2 = curIdx + 1;

                var n = new XElement("note",
                    new XElement("index", curIdx, A("s32")),
                    new XElement("start_timing_msec", msec, A("s32")),
                    new XElement("end_timing_msec", emsec, A("s32")),
                    new XElement("gate_time_msec", gate, A("s32")),
                    new XElement("scale_piano", sp, A("u8")),
                    new XElement("min_key_index", mk, A("s32")),
                    new XElement("max_key_index", mx, A("s32")),
                    new XElement("note_type", 4, A("s32")),
                    new XElement("hand", 0, A("s32")),
                    new XElement("key_kind", 0, A("s32")),
                    new XElement("param1", p1, A("s32")),
                    new XElement("param2", p2, A("s32")),
                    new XElement("param3", 0, A("s32")),
                    MakeSubNote(msec, emsec + 500, sp, 0)
                );
                result.Add(Tuple.Create(tick, n));
                prevIdx = curIdx;
            }
            return result;
        }

        private XElement MakeSubNote(int startMs, int endMs, int scale, int hand)
        {
            var sd = new XElement("sub_note_data",
                new XElement("sub_note",
                    new XElement("start_timing_msec", startMs, A("s32")),
                    new XElement("end_timing_msec", endMs, A("s32")),
                    new XElement("scale_piano", scale, A("u8")),
                    new XElement("velocity", (hand == 0 ? 100 : 80), A("u8")),
                    new XElement("track_index", (hand == 0 ? 1 : 2), A("s32"))
                )
            );
            return sd;
        }

        private int LaneToScale(int lane)
        {
            return Math.Max(1, Math.Min(88, lane + 16));
        }

        #endregion

        #region Event data
        #region Event data

        private XElement BE(List<BpmChangeEvent> bpms, decimal fbpm)
        {
            var ed = new XElement("event_data");
            long firstBpmVal = (long)(fbpm * 100000m);
            // 固定初始化事件
            ed.Add(MakeEv(0, 0, 0, firstBpmVal));
            ed.Add(MakeEv(1, 0, 1, 122));
            ed.Add(MakeEv(2, 0, 2, 11));
            ed.Add(MakeEv(3, 82, 3, 24));
            ed.Add(MakeEv(4, 82, 4, 20));
            ed.Add(MakeEv(5, 82, 5, 24));
            ed.Add(MakeEv(6, 164, 6, 118));
            ed.Add(MakeEv(7, 164, 7, 0));
            // BPM 变化事件
            int evIdx = 8;
            foreach (var bpm in bpms.Where(b => b.Tick != 0))
            {
                int msec = T2M(bpm.Tick, bpms, fbpm);
                ed.Add(MakeEv(evIdx++, msec, 0, (long)((decimal)bpm.Bpm * 100000m)));
            }
            return ed;
        }

        private XElement MakeEv(int idx, int msec, int type, long value)
        {
            return new XElement("event",
                new XElement("index", idx, A("s32")),
                new XElement("start_timing_msec", msec, A("s32")),
                new XElement("type", type, A("s32")),
                new XElement("value", value, A("s64"))
            );
        }
        #endregion

        #region Beat data

        private XElement BBD(List<BpmChangeEvent> bpms, int mfMsec, decimal fbpm)
        {
            var bd = new XElement("beat_data");
            if (bpms.Count == 0) bpms = new List<BpmChangeEvent> { new BpmChangeEvent { Tick = 0, Bpm = (double)fbpm } };
            var tl = new List<Tuple<decimal, decimal>>();
            decimal curMsec = 0m;
            for (int i = 0; i < bpms.Count; i++)
            {
                int nextMsec = mfMsec;
                if (i + 1 < bpms.Count) nextMsec = T2M(bpms[i + 1].Tick, bpms, fbpm);
                int segEnd = Math.Min(nextMsec, mfMsec);
                tl.Add(Tuple.Create(curMsec, (decimal)bpms[i].Bpm));
                curMsec = segEnd;
            }
            decimal beatMs = 0m; int bi = 0; int si = 0;
            while (beatMs < mfMsec && si < tl.Count)
            {
                decimal segEnd = (si + 1 < tl.Count) ? tl[si + 1].Item1 : (decimal)mfMsec;
                while (beatMs < segEnd && beatMs < mfMsec)
                {
                    bd.Add(new XElement("beat",
                        new XElement("index", bi, A("s32")),
                        new XElement("start_timing_msec", (int)Math.Round(beatMs), A("s32"))
                    ));
                    beatMs += 60000m / tl[si].Item2;
                    bi++;
                }
                si++;
            }
            return bd;
        }
        #endregion

        #region Track info

        private XElement BTI()
        {
            var ti = new XElement("track_info");
            for (int i = 1; i <= 5; i++)
                ti.Add(new XElement("track",
                    new XElement("index", i, A("s32")),
                    new XElement("name", "key_apiano1", new XAttribute(XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance"), "str"))
                ));
            return ti;
        }
        #endregion

        #region Velocity zone

        private XElement BVZ(ScoreBook book, List<BpmChangeEvent> bpms, decimal fbpm)
        {
            var vz = new XElement("velocity_zone_data");
            int muzFinish = CalcMusicFinishMsec(book, bpms);
            var upAirs = book.Score.Notes.Airs.Where(a => a.VerticalDirection == VerticalAirDirection.Up).ToList();
            var dnAirs = book.Score.Notes.Airs.Where(a => a.VerticalDirection == VerticalAirDirection.Down).ToList();

            // vt=1 regions from Up Airs
            var upZones = MergeZones(upAirs.Select(a => Tuple.Create(
                T2M(a.Tick, bpms, fbpm), T2M(a.Tick, bpms, fbpm) + 500)).ToList());
            foreach (var z in upZones)
                vz.Add(MakeVZ(vz.Elements("velocity_zone").Count(), z.Item1, z.Item2, 1));

            // vt=2 regions from Down Airs
            var dnZones = MergeZones(dnAirs.Select(a => Tuple.Create(
                T2M(a.Tick, bpms, fbpm), T2M(a.Tick, bpms, fbpm) + 500)).ToList());
            foreach (var z in dnZones)
                vz.Add(MakeVZ(vz.Elements("velocity_zone").Count(), z.Item1, z.Item2, 2));

            // 默认 vt=0 剩余区域
            var allZones = new List<Tuple<int, int>>();
            allZones.AddRange(upZones); allZones.AddRange(dnZones);
            allZones.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            int lastEnd = 0;
            foreach (var z in allZones)
            {
                if (z.Item1 > lastEnd)
                    vz.Add(MakeVZ(vz.Elements("velocity_zone").Count(), lastEnd, z.Item1, 0));
                if (z.Item2 > lastEnd) lastEnd = z.Item2;
            }
            if (lastEnd < muzFinish)
                vz.Add(MakeVZ(vz.Elements("velocity_zone").Count(), lastEnd, muzFinish, 0));
            return vz;
        }

        private List<Tuple<int, int>> MergeZones(List<Tuple<int, int>> zones)
        {
            if (zones.Count == 0) return zones;
            zones.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            var merged = new List<Tuple<int, int>> { zones[0] };
            foreach (var z in zones.Skip(1))
            {
                var last = merged[merged.Count - 1];
                if (z.Item1 <= last.Item2) merged[merged.Count - 1] = Tuple.Create(last.Item1, Math.Max(last.Item2, z.Item2));
                else merged.Add(z);
            }
            return merged;
        }

        private XElement MakeVZ(int idx, int startMs, int endMs, int vt)
        {
            return new XElement("velocity_zone",
                new XElement("index", idx, A("s32")),
                new XElement("start_timing_msec", startMs, A("s32")),
                new XElement("end_timing_msec", endMs, A("s32")),
                new XElement("velocity_type", vt, A("s32"))
            );
        }
        #endregion

        #region Tick <-> Msec

        private int T2M(int tick, List<BpmChangeEvent> bpms, decimal fbpm)
        {
            if (bpms.Count == 0) return (int)Math.Round(tick / (decimal)TPS * (60m / fbpm * 4m) * 1000m);
            var sorted = bpms.OrderBy(b => b.Tick).ToList();
            decimal msec = 0m; int lastTick = 0; decimal lastBpm = fbpm;
            foreach (var b in sorted)
            {
                if (b.Tick >= tick) break;
                if (b.Tick > lastTick)
                    msec += (b.Tick - lastTick) / (decimal)TPS * (60m / lastBpm * 4m) * 1000m;
                lastTick = b.Tick; lastBpm = (decimal)b.Bpm;
            }
            msec += (tick - lastTick) / (decimal)TPS * (60m / lastBpm * 4m) * 1000m;
            return (int)Math.Round(msec);
        }

        private XAttribute A(string type)
        {
            return new XAttribute(XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance"), type);
        }
        #endregion
    }
}
#endregion