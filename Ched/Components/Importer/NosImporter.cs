using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;

namespace Ched.Components.Importer
{
    internal class NosImporter
    {
        private const int TicksPerSection = 1920;

        public ScoreBook ImportNos(string filepath)
        {
            var xml = XDocument.Load(filepath);
            var root = xml.Root;
            if (root == null || root.Name != "music_score")
                throw new FormatException("不是有效的 NOS 谱面文件");

            decimal bpm = ParseBpm(root.Element("header")?.Element("first_bpm")?.Value);
            var book = InitBook(bpm);
            var notes = book.Score.Notes;
            var bpmEvents = ParseBpmEvents(root.Element("event_data"), bpm, book);
            var bpmTL = BuildBpmTimeline(bpmEvents, bpm);
            var noteEls = root.Element("note_data")?.Elements("note");
            var noteLookup = new Dictionary<int, XElement>();
            if (noteEls != null)
            {
                foreach (var n in noteEls)
                {
                    int idx = (int?)n.Element("index") ?? 0;
                    if (idx != 0) noteLookup[idx] = n;
                }
                var ordered = noteEls
                    .OrderBy(n => (int?)n.Element("start_timing_msec") ?? 0)
                    .ThenBy(n => (int?)n.Element("index") ?? 0).ToList();
                var done = new HashSet<int>();
                foreach (var n in ordered)
                {
                    int idx = (int?)n.Element("index") ?? 0;
                    if (done.Contains(idx)) continue;
                    int nt = (int?)n.Element("note_type") ?? 0;
                    switch (nt)
                    {
                        case 0: done.Add(idx); notes.Taps.Add(ParseTap(n, bpmTL)); break;
                        case 2: case 8: case 64:
                        {
                            done.Add(idx);
                            var h = ParseHold(n, bpmTL);
                            notes.Holds.Add(h);
                            int hand = (int?)n.Element("hand") ?? 0;
                            if (hand == 1 && h.Width >= 3)
                            {
                                var s = new Slide { StartTick = h.StartTick, StartLaneIndex = h.LaneIndex, StartWidth = h.Width };
                                s.StepNotes.Add(new Slide.StepTap(s)
                                {
                                    TickOffset = h.Duration,
                                    LaneIndexOffset = 1,
                                    WidthChange = -1,
                                    IsVisible = true
                                });
                                notes.Slides.Add(s);
                            }
                            break;
                        }
                        case 4: ParseGlissandoChain(n, noteLookup, done, notes, bpmTL); break;
                        case 10: done.Add(idx); notes.Taps.Add(ParseTap(n, bpmTL)); break;
                        case 12: ParseArpeggioChain(n, noteLookup, done, notes, bpmTL); break;
                        default: done.Add(idx); notes.Taps.Add(ParseTap(n, bpmTL)); break;
                    }
                }
            }
            ParseVelocityZones(root.Element("velocity_zone_data"), notes, bpmTL);
            return book;
        }
        #region BPM / Tick

        private decimal ParseBpm(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 120m;
            return Convert.ToDecimal(raw) / 100000m;
        }

        private List<BpmPt> ParseBpmEvents(XElement evd, decimal ibpm, ScoreBook book)
        {
            var res = new List<BpmPt> { new BpmPt { Msec = 0, Bpm = ibpm } };
            if (evd == null) return res;
            foreach (var ev in evd.Elements("event"))
            {
                int t = (int?)ev.Element("type") ?? -1;
                if (t != 0) continue;
                int ms = (int?)ev.Element("start_timing_msec") ?? 0;
                decimal b = ParseBpm(ev.Element("value")?.Value);
                if (ms == 0)
                {
                    var fb = book.Score.Events.BpmChangeEvents.FirstOrDefault(e => e.Tick == 0);
                    if (fb != null) fb.Bpm = (double)b;
                    res[0] = new BpmPt { Msec = 0, Bpm = b };
                }
                else
                {
                    res.Add(new BpmPt { Msec = ms, Bpm = b });
                    book.Score.Events.BpmChangeEvents.Add(new BpmChangeEvent
                        { Tick = ConvM2T(ms, ibpm), Bpm = (double)b });
                }
            }
            return res.OrderBy(e => e.Msec).ToList();
        }

        private List<BpmPt> BuildBpmTimeline(List<BpmPt> evs, decimal ibpm)
        {
            var tl = new List<BpmPt>(evs);
            if (tl.Count == 0 || tl[0].Msec != 0)
                tl.Insert(0, new BpmPt { Msec = 0, Bpm = ibpm });
            return tl.OrderBy(e => e.Msec).ToList();
        }

        private int ConvM2T(int ms, decimal bpm)
        {
            return (int)Math.Round(ms / 1000m / (60m / bpm * 4m) * TicksPerSection);
        }

        private int ConvM2TP(int ms, List<BpmPt> tl)
        {
            if (tl.Count == 0) return ConvM2T(ms, 120m);
            decimal acc = 0m; int pm = 0; decimal pb = tl[0].Bpm;
            foreach (var pt in tl)
            {
                if (pt.Msec >= ms) break;
                if (pt.Msec > pm)
                    acc += (pt.Msec - pm) / 1000m / (60m / pb * 4m) * TicksPerSection;
                pm = pt.Msec; pb = pt.Bpm;
            }
            if (ms > pm) acc += (ms - pm) / 1000m / (60m / pb * 4m) * TicksPerSection;
            return (int)Math.Round(acc);
        }

        private class BpmPt { public int Msec; public decimal Bpm; }
        #endregion
        #region Note parsing

        private Tap ParseTap(XElement n, List<BpmPt> tl)
        {
            int ms = (int?)n.Element("start_timing_msec") ?? 0;
            int mk = (int?)n.Element("min_key_index") ?? 0;
            int mx = (int?)n.Element("max_key_index") ?? 0;
            return new Tap { Tick = ConvM2TP(ms, tl), LaneIndex = mk - 1, Width = mx - mk + 1 };
        }

        private Hold ParseHold(XElement n, List<BpmPt> tl)
        {
            int ms = (int?)n.Element("start_timing_msec") ?? 0;
            int mk = (int?)n.Element("min_key_index") ?? 0;
            int mx = (int?)n.Element("max_key_index") ?? 0;
            int em = (int?)n.Element("end_timing_msec") ?? (ms + 500);
            int dur = ConvM2TP(em, tl) - ConvM2TP(ms, tl);
            if (dur < 1) dur = 48;
            return new Hold { StartTick = ConvM2TP(ms, tl), LaneIndex = mk - 1,
                Width = mx - mk + 1, Duration = dur };
        }

        private void ParseGlissandoChain(XElement start, Dictionary<int, XElement> lu,
            HashSet<int> done, NoteCollection ns, List<BpmPt> tl)
        {
            var chain = new List<XElement>();
            int ci = (int?)start.Element("index") ?? 0;
            while (true)
            {
                if (!lu.TryGetValue(ci, out var cn)) break;
                int p1 = (int?)cn.Element("param1") ?? -1;
                if (p1 == -1) break; ci = p1;
                if (done.Contains(ci)) return;
            }
            while (true)
            {
                if (!lu.TryGetValue(ci, out var cn)) break;
                if (done.Contains(ci)) break;
                done.Add(ci); chain.Add(cn);
                int p2 = (int?)cn.Element("param2") ?? -1;
                if (p2 == -1) break; ci = p2;
            }
            if (chain.Count <= 1) { if (chain.Count == 1) ns.Taps.Add(ParseTap(chain[0], tl)); return; }
            var fn = chain[0];
            int sm = (int?)fn.Element("start_timing_msec") ?? 0;
            int st = ConvM2TP(sm, tl);
            int sk = (int?)fn.Element("min_key_index") ?? 0;
            int sw = ((int?)fn.Element("max_key_index") ?? 0) - sk + 1;
            var slide = new Slide { StartTick = st, StartLaneIndex = sk - 1, StartWidth = sw };
            ns.ExTaps.Add(new ExTap { Tick = st, LaneIndex = sk - 1, Width = sw });
            for (int i = 1; i < chain.Count; i++)
            {
                var sn = chain[i];
                int snm = (int?)sn.Element("start_timing_msec") ?? 0;
                int snt = ConvM2TP(snm, tl);
                int snk = (int?)sn.Element("min_key_index") ?? 0;
                int snw = ((int?)sn.Element("max_key_index") ?? 0) - snk + 1;
                slide.StepNotes.Add(new Slide.StepTap(slide)
                {
                    TickOffset = snt - st, LaneIndexOffset = snk - sk,
                    WidthChange = snw - sw, IsVisible = true
                });
                ns.ExTaps.Add(new ExTap { Tick = snt, LaneIndex = snk - 1, Width = snw });
            }
            ns.Slides.Add(slide);
        }
        private void ParseArpeggioChain(XElement start, Dictionary<int, XElement> lu,
            HashSet<int> done, NoteCollection ns, List<BpmPt> tl)
        {
            int ci = (int?)start.Element("index") ?? 0;
            while (true)
            {
                if (!lu.TryGetValue(ci, out var cn)) break;
                int p1 = (int?)cn.Element("param1") ?? -1;
                if (p1 == -1) break; ci = p1;
            }
            while (true)
            {
                if (!lu.TryGetValue(ci, out var cn)) break;
                if (done.Contains(ci)) break;
                done.Add(ci);
                ns.Holds.Add(ParseHold(cn, tl));
                int fms = (int?)cn.Element("start_timing_msec") ?? 0;
                int fmk = (int?)cn.Element("min_key_index") ?? 0;
                int fmx = (int?)cn.Element("max_key_index") ?? 0;
                ns.Flicks.Add(new Flick { Tick = ConvM2TP(fms, tl), LaneIndex = fmk - 1, Width = fmx - fmk + 1 });
                int p2 = (int?)cn.Element("param2") ?? -1;
                if (p2 == -1) break; ci = p2;
            }
        }
        #endregion

        #region Velocity Zone -> Air

        private void ParseVelocityZones(XElement vz, NoteCollection ns, List<BpmPt> tl)
        {
            if (vz == null) return;
            foreach (var z in vz.Elements("velocity_zone"))
            {
                int vt = (int?)z.Element("velocity_type") ?? 0;
                if (vt != 0 && vt != 1) continue;
                int zs = ConvM2TP((int?)z.Element("start_timing_msec") ?? 0, tl);
                int ze = ConvM2TP((int?)z.Element("end_timing_msec") ?? 0, tl);
                var parents = new List<IAirable>();
                parents.AddRange(ns.Taps.Where(t => t.Tick >= zs && t.Tick < ze));
                parents.AddRange(ns.ExTaps.Where(t => t.Tick >= zs && t.Tick < ze));
                parents.AddRange(ns.Holds.Where(h => h.StartTick >= zs && h.StartTick < ze).Select(h => h.StartNote));
                parents.AddRange(ns.Flicks.Where(f => f.Tick >= zs && f.Tick < ze));
                /*暂时不用加air了
                foreach (var p in parents)
                    ns.Airs.Add(new Air(p)
                    {
                        VerticalDirection = vt == 0 ? VerticalAirDirection.Up : VerticalAirDirection.Down,
                        HorizontalDirection = HorizontalAirDirection.Center
                    });
                */
                // 为力度区域创建两侧 Crush 装饰线
                string colorHex = vt == 0 ? "#87CEEB" : "#FFA500"; // 天蓝=宽松, 橙色=严格
                foreach (int edgeLane in new[] { -1, 29 })
                {
                    var crush = new Crush();
                    var crushLane = new CrushLane
                    {
                        StartTick = zs,
                        EndTick = ze,
                        StartLaneIndex = edgeLane,
                        EndLaneIndex = edgeLane,
                        StartWidth = 1,
                        EndWidth = 1,
                        StartHeight = 1f,
                        EndHeight = 1f
                    };
                    crushLane.SetColorFromStr(colorHex);
                    crush.CrushLanes.Add(crushLane);
                    crush.QuantizeTick = 0;
                    ns.Crushes.Add(crush);
                }
            }
        }
        #endregion

        private ScoreBook InitBook(decimal bpm)
        {
            var book = new ScoreBook();
            var ev = book.Score.Events;
            ev.BpmChangeEvents.Add(new BpmChangeEvent { Tick = 0, Bpm = (double)bpm });
            ev.TimeSignatureChangeEvents.Add(new TimeSignatureChangeEvent
                { Tick = 0, Numerator = 4, DenominatorExponent = 2 });
            return book;
        }
    }
}