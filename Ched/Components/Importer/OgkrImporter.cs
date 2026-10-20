using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;

namespace Ched.Components.Importer
{
    /// <summary>
    /// OGKR (Ongeki) format importer.
    /// Imports only CLS/CLN/CLE, FLK/CFK, TAP/CTP/XTP, and HLD/CHD/XHD.
    /// </summary>
    public class OgkrImporter
    {
        private const int ChedTicksPerBeat = 480;
        private const int ChedTicksPerMeasure = ChedTicksPerBeat * 4;
        private const int DefaultTResolution = 1920;

        private Action<string> reportWarning;
        private int tResolution = DefaultTResolution;

        public ScoreBook Import(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                return Import(stream);
            }
        }

        public ScoreBook Import(Stream stream, Action<string> reportWarning = null)
        {
            this.reportWarning = reportWarning;
            tResolution = DefaultTResolution;

            var lines = ReadLines(stream);
            var sections = SplitSections(lines);

            var scoreBook = new ScoreBook();
            var score = scoreBook.Score;
            score.TicksPerBeat = ChedTicksPerBeat;

            ApplyHeader(scoreBook, sections);

            var notes = new NoteCollection();
            ImportColorfulLanes(sections, notes);
            ImportPlayableNotes(sections, notes);
            score.Notes = notes;

            return scoreBook;
        }

        private static List<SourceLine> ReadLines(Stream stream)
        {
            var result = new List<SourceLine>();
            using (var reader = new StreamReader(stream, Encoding.UTF8, true, 4096, leaveOpen: true))
            {
                string line;
                int number = 0;
                while ((line = reader.ReadLine()) != null)
                {
                    number++;
                    result.Add(new SourceLine(number, line));
                }
            }
            return result;
        }

        private Dictionary<string, List<SourceLine>> SplitSections(List<SourceLine> lines)
        {
            var sections = new Dictionary<string, List<SourceLine>>(StringComparer.OrdinalIgnoreCase);
            string currentSection = "";

            foreach (var sourceLine in lines)
            {
                string trimmed = sourceLine.Text.Trim();
                if (trimmed.Length == 0)
                    continue;

                if (trimmed.StartsWith("[", StringComparison.Ordinal) &&
                    trimmed.EndsWith("]", StringComparison.Ordinal) &&
                    trimmed.Length > 2)
                {
                    currentSection = trimmed.Substring(1, trimmed.Length - 2).Trim();
                    if (!sections.ContainsKey(currentSection))
                        sections[currentSection] = new List<SourceLine>();
                    continue;
                }

                if (currentSection.Length == 0)
                    continue;

                sections[currentSection].Add(new SourceLine(sourceLine.LineNumber, trimmed));
            }

            return sections;
        }

        private void ApplyHeader(ScoreBook scoreBook, Dictionary<string, List<SourceLine>> sections)
        {
            var header = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<SourceLine> lines;
            if (sections.TryGetValue("HEADER", out lines))
            {
                foreach (var line in lines)
                {
                    var parts = SplitFields(line.Text);
                    if (parts.Length < 2)
                        continue;
                    header[parts[0]] = string.Join("\t", parts.Skip(1).ToArray());
                }
            }

            string creator;
            if (header.TryGetValue("CREATOR", out creator))
                scoreBook.NotesDesignerName = creator;

            string tResolutionText;
            if (header.TryGetValue("TRESOLUTION", out tResolutionText))
            {
                int parsed;
                if (int.TryParse(tResolutionText.Split('\t')[0], out parsed) && parsed > 0)
                    tResolution = parsed;
            }

            double bpm = 120;
            string bpmDefText;
            if (header.TryGetValue("BPM_DEF", out bpmDefText))
            {
                var parts = bpmDefText.Split('\t');
                double parsed;
                if (parts.Length > 0 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                    bpm = parsed;
            }

            int numerator = 4;
            int denominator = 4;
            string metDefText;
            if (header.TryGetValue("MET_DEF", out metDefText))
            {
                var parts = metDefText.Split('\t');
                int parsedNumerator;
                int parsedDenominator;
                if (parts.Length >= 2 &&
                    int.TryParse(parts[0], out parsedNumerator) &&
                    int.TryParse(parts[1], out parsedDenominator) &&
                    parsedNumerator > 0 && parsedDenominator > 0)
                {
                    numerator = parsedNumerator;
                    denominator = parsedDenominator;
                }
            }

            scoreBook.Score.Events.BpmChangeEvents.Add(new BpmChangeEvent
            {
                Tick = 0,
                Bpm = bpm
            });

            scoreBook.Score.Events.TimeSignatureChangeEvents.Add(new TimeSignatureChangeEvent
            {
                Tick = 0,
                Numerator = numerator,
                DenominatorExponent = GetDenominatorExponent(denominator),
                RawDenominator = IsPowerOfTwo(denominator) ? 0 : denominator
            });
        }

        private void ImportColorfulLanes(Dictionary<string, List<SourceLine>> sections, NoteCollection notes)
        {
            List<SourceLine> lines;
            if (!sections.TryGetValue("LANE", out lines))
                return;

            var groups = new Dictionary<int, List<ColorfulLanePoint>>();
            foreach (var line in lines)
            {
                var parts = SplitFields(line.Text);
                if (parts.Length == 0)
                    continue;

                string type = parts[0].ToUpperInvariant();
                if (type != "CLS" && type != "CLN" && type != "CLE")
                    continue;

                if (parts.Length < 7)
                {
                    Warn(line, "Skipping malformed colorful lane row: " + line.Text);
                    continue;
                }

                int groupId, tUnit, tGrid, xUnit, colorId, brightnessId;
                if (!TryParseInt(parts[1], out groupId) ||
                    !TryParseInt(parts[2], out tUnit) ||
                    !TryParseInt(parts[3], out tGrid) ||
                    !TryParseInt(parts[4], out xUnit) ||
                    !TryParseInt(parts[5], out colorId) ||
                    !TryParseInt(parts[6], out brightnessId))
                {
                    Warn(line, "Skipping malformed colorful lane row: " + line.Text);
                    continue;
                }

                List<ColorfulLanePoint> group;
                if (!groups.TryGetValue(groupId, out group))
                {
                    group = new List<ColorfulLanePoint>();
                    groups[groupId] = group;
                }

                group.Add(new ColorfulLanePoint
                {
                    Type = type,
                    GroupId = groupId,
                    Tick = ToChedTick(tUnit, tGrid),
                    XUnit = xUnit,
                    ColorId = colorId,
                    Width = Math.Max(1, brightnessId),
                    Source = line
                });
            }

            foreach (var group in groups.OrderBy(p => p.Key))
            {
                var points = group.Value.OrderBy(p => p.Tick).ThenBy(p => p.Source.LineNumber).ToList();
                if (points.Count < 2)
                {
                    Warn(points.Count == 0 ? null : points[0].Source, "Skipping colorful lane group with fewer than two points: " + group.Key);
                    continue;
                }

                var crush = new Crush();
                crush.QuantizeTick = 0;

                for (int i = 0; i < points.Count - 1; i++)
                {
                    var start = points[i];
                    var end = points[i + 1];
                    int duration = end.Tick - start.Tick;
                    if (duration <= 0)
                    {
                        Warn(start.Source, "Skipping non-positive colorful lane segment in group " + group.Key);
                        continue;
                    }

                    var lane = new CrushLane
                    {
                        StartTick = start.Tick,
                        EndTick = end.Tick,
                        StartLaneIndex = ToChedLane(start.XUnit),
                        EndLaneIndex = ToChedLane(end.XUnit),
                        StartWidth = start.Width,
                        EndWidth = end.Width,
                        StartHeight = 1.0f,
                        EndHeight = 1.0f
                    };

                    string color = GetColorHtml(start.ColorId);
                    if (color != null)
                        lane.SetColorFromStr(color);

                    crush.CrushLanes.Add(lane);
                }

                if (crush.CrushLanes.Count > 0)
                    notes.Crushes.Add(crush);
            }
        }

        private void ImportPlayableNotes(Dictionary<string, List<SourceLine>> sections, NoteCollection notes)
        {
            var pending = new List<PendingNote>();

            List<SourceLine> flickLines;
            if (sections.TryGetValue("FLICK", out flickLines))
            {
                foreach (var line in flickLines)
                    TryAddFlick(line, pending);
            }

            List<SourceLine> noteLines;
            if (sections.TryGetValue("NOTES", out noteLines))
            {
                foreach (var line in noteLines)
                    TryAddNote(line, pending);
            }

            foreach (var group in pending.GroupBy(n => n.StartTick).OrderBy(g => g.Key))
            {
                var sorted = group.OrderBy(n => n.XUnit).ThenBy(n => n.Source.LineNumber).ToList();
                var widths = GetWidthTable(sorted.Count);
                if (widths == null)
                {
                    Warn(sorted[0].Source, "Skipping " + sorted.Count + " simultaneous notes at tick " + group.Key + "; max supported count is 6.");
                    continue;
                }

                int lane = 0;
                for (int i = 0; i < sorted.Count; i++)
                {
                    var note = sorted[i];
                    int width = widths[i];
                    CreateNote(note, lane, width, notes);
                    lane += width;
                }
            }
        }

        private void TryAddFlick(SourceLine line, List<PendingNote> pending)
        {
            var parts = SplitFields(line.Text);
            if (parts.Length == 0)
                return;

            string type = parts[0].ToUpperInvariant();
            if (type != "FLK" && type != "CFK")
                return;

            if (parts.Length < 4)
            {
                Warn(line, "Skipping malformed flick row: " + line.Text);
                return;
            }

            int tUnit, tGrid, xUnit;
            if (!TryParseInt(parts[1], out tUnit) ||
                !TryParseInt(parts[2], out tGrid) ||
                !TryParseInt(parts[3], out xUnit))
            {
                Warn(line, "Skipping malformed flick row: " + line.Text);
                return;
            }

            pending.Add(new PendingNote
            {
                Kind = NoteKind.Flick,
                StartTick = ToChedTick(tUnit, tGrid),
                EndTick = ToChedTick(tUnit, tGrid),
                XUnit = xUnit,
                EndXUnit = xUnit,
                IsCritical = false,
                Source = line
            });
        }

        private void TryAddNote(SourceLine line, List<PendingNote> pending)
        {
            var parts = SplitFields(line.Text);
            if (parts.Length == 0)
                return;

            string type = parts[0].ToUpperInvariant();
            if (type == "TAP" || type == "CTP" || type == "XTP")
            {
                if (parts.Length < 5)
                {
                    Warn(line, "Skipping malformed tap row: " + line.Text);
                    return;
                }

                int tUnit, tGrid, xUnit;
                if (!TryParseInt(parts[2], out tUnit) ||
                    !TryParseInt(parts[3], out tGrid) ||
                    !TryParseInt(parts[4], out xUnit))
                {
                    Warn(line, "Skipping malformed tap row: " + line.Text);
                    return;
                }

                pending.Add(new PendingNote
                {
                    Kind = (type == "TAP") ? NoteKind.Tap : NoteKind.ExTap,
                    StartTick = ToChedTick(tUnit, tGrid),
                    EndTick = ToChedTick(tUnit, tGrid),
                    XUnit = xUnit,
                    EndXUnit = xUnit,
                    IsCritical = type != "TAP",
                    Source = line
                });
                return;
            }

            if (type == "HLD" || type == "CHD" || type == "XHD")
            {
                if (parts.Length < 10)
                {
                    Warn(line, "Skipping malformed hold row: " + line.Text);
                    return;
                }

                int startUnit, startGrid, startXUnit, endUnit, endGrid, endXUnit;
                if (!TryParseInt(parts[2], out startUnit) ||
                    !TryParseInt(parts[3], out startGrid) ||
                    !TryParseInt(parts[4], out startXUnit) ||
                    !TryParseInt(parts[6], out endUnit) ||
                    !TryParseInt(parts[7], out endGrid) ||
                    !TryParseInt(parts[8], out endXUnit))
                {
                    Warn(line, "Skipping malformed hold row: " + line.Text);
                    return;
                }

                int startTick = ToChedTick(startUnit, startGrid);
                int endTick = ToChedTick(endUnit, endGrid);
                if (endTick <= startTick)
                {
                    Warn(line, "Skipping non-positive hold row: " + line.Text);
                    return;
                }

                pending.Add(new PendingNote
                {
                    Kind = NoteKind.Hold,
                    StartTick = startTick,
                    EndTick = endTick,
                    XUnit = startXUnit,
                    EndXUnit = endXUnit,
                    IsCritical = type != "HLD",
                    Source = line
                });
            }
        }

        private void CreateNote(PendingNote note, int lane, int width, NoteCollection notes)
        {
            switch (note.Kind)
            {
                case NoteKind.Tap:
                    var tap = new Tap { Tick = note.StartTick };
                    tap.SetPosition(lane, width);
                    notes.Taps.Add(tap);
                    break;

                case NoteKind.ExTap:
                    var exTap = new ExTap { Tick = note.StartTick, ExTapType = ExTapType.Up };
                    exTap.SetPosition(lane, width);
                    notes.ExTaps.Add(exTap);
                    break;

                case NoteKind.Flick:
                    var flick = new Flick { Tick = note.StartTick };
                    flick.SetPosition(lane, width);
                    notes.Flicks.Add(flick);
                    break;

                case NoteKind.Hold:
                    CreateHoldOrSlide(note, lane, width, notes);
                    break;
            }
        }

        private void CreateHoldOrSlide(PendingNote note, int lane, int width, NoteCollection notes)
        {
            int duration = Math.Max(1, note.EndTick - note.StartTick);
            int movement = Math.Sign(note.EndXUnit - note.XUnit);

            if (movement == 0)
            {
                var hold = new Hold
                {
                    StartTick = note.StartTick,
                    Duration = duration,
                    IsExStart = note.IsCritical
                };
                hold.SetPosition(lane, width);
                notes.Holds.Add(hold);
                return;
            }

            var slide = new Slide
            {
                StartTick = note.StartTick,
                IsExStart = note.IsCritical
            };
            slide.SetPosition(lane, width);

            var step = new Slide.StepTap(slide)
            {
                TickOffset = duration,
                IsVisible = true
            };
            step.SetPosition(movement > 0 ? 2 : -2, 0);
            slide.StepNotes.Add(step);

            notes.Slides.Add(slide);
        }

        private int ToChedTick(int tUnit, int tGrid)
        {
            return tUnit * ChedTicksPerMeasure +
                   (int)Math.Round(tGrid * (double)ChedTicksPerMeasure / tResolution);
        }

        private static int ToChedLane(int ogkrXUnit)
        {
            // OGKR xUnit uses 0 as the playfield center and usually spans -24..24.
            // Ched's main 16 lanes span 0..16 with center at 8, and its extended
            // range is -16..32, so adding 8 preserves the same center line.
            return ogkrXUnit + 8;
        }

        private static int[] GetWidthTable(int count)
        {
            switch (count)
            {
                case 1: return new[] { 16 };
                case 2: return new[] { 8, 8 };
                case 3: return new[] { 6, 4, 6 };
                case 4: return new[] { 4, 4, 4, 4 };
                case 5: return new[] { 3, 3, 4, 3, 3 };
                case 6: return new[] { 3, 2, 3, 3, 2, 3 };
                default: return null;
            }
        }

        private static string[] SplitFields(string line)
        {
            return line.Split(new[] { '\t' }, StringSplitOptions.None)
                .Select(p => p.Trim())
                .ToArray();
        }

        private static bool TryParseInt(string text, out int value)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private void Warn(SourceLine line, string message)
        {
            if (reportWarning == null)
                return;

            if (line != null)
                reportWarning("Line " + line.LineNumber + ": " + message);
            else
                reportWarning(message);
        }

        private static bool IsPowerOfTwo(int value)
        {
            return value > 0 && (value & (value - 1)) == 0;
        }

        private static int GetDenominatorExponent(int denominator)
        {
            if (denominator <= 0)
                return 2;

            int exp = 0;
            int value = denominator;
            while (value > 1)
            {
                value >>= 1;
                exp++;
            }
            return exp;
        }

        private static string GetColorHtml(int colorId)
        {
            switch (colorId)
            {
                case 0: return "#ff999e";
                case 1: return "#ffea73";
                case 2: return "#8d5ce0";
                case 3: return "#ff71d9";
                case 4: return "#50bfa3";
                case 5: return "#d169ed";
                case 6: return "#484878";
                case 7: return "#ced1d9";
                case 8: return "#94f453";
                case 9: return "#baf4fe";
                case 10: return "#febad4";
                case 11: return "#ffd427";
                case 12: return "#4f9bab";
                case 13: return "#604aa3";
                case 14: return "#964b00";
                case 15: return "#fef2f4";
                case 16: return "#000000";
                case 17: return "#cc0000";
                case 18: return "#00ff00";
                case 19: return "#4791ff";
                default: return null;
            }
        }

        private class SourceLine
        {
            public int LineNumber { get; private set; }
            public string Text { get; private set; }

            public SourceLine(int lineNumber, string text)
            {
                LineNumber = lineNumber;
                Text = text;
            }
        }

        private class ColorfulLanePoint
        {
            public string Type;
            public int GroupId;
            public int Tick;
            public int XUnit;
            public int ColorId;
            public int Width;
            public SourceLine Source;
        }

        private class PendingNote
        {
            public NoteKind Kind;
            public int StartTick;
            public int EndTick;
            public int XUnit;
            public int EndXUnit;
            public bool IsCritical;
            public SourceLine Source;
        }

        private enum NoteKind
        {
            Tap,
            ExTap,
            Flick,
            Hold
        }
    }
}
