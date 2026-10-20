using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;

namespace Ched.Components.Exporter
{
    /// <summary>
    /// MGXC (Margrete2S) 二进制格式导出器。
    /// 将 Ched 内部 ScoreBook 序列化为 .mgxc 文件。
    /// 
    /// dat2 音符记录格式（基于 4tap.mgxc 反汇编确认）：
    ///   每条记录固定 20 字节：
    ///   [Int32 Type][Int32 Field1][Int16 Lane][Int16 Width][Int32 Tick][Int32 Field2]
    ///   
    ///   对于 Tap: Field1=0, Field2=0（预留留空）
    ///   对于长音符（Hold/Slide 等）: Field1/Field2 含义待确认
    ///   
    ///   时间分辨率 = 1920 ticks/beat（与 Ched 内部一致，不做缩放）
    /// </summary>
    public class MgxcExporter
    {
        public string FormatName { get { return "MGXC"; } }

        private const int MgxcVersion = 2;
        private static readonly byte[] MgxcMagic = Encoding.ASCII.GetBytes("MGXC");

        /// <summary>
        /// MGXC 音符类型 ID（Int32 LE）
        /// </summary>
        private static class NoteType
        {
            public const int Tap = 0x01;
            public const int ExTap = 0x03;
            public const int Flick = 0x04;
            public const int Hold = 0x05;
            public const int Slide = 0x06;
            public const int AirSlide = 0x07;
            public const int Air = 0x08;
            public const int Damage = 0x09;
            public const int Crush = 0x0C;
            public const int AirAction = 0x0D;
        }

        /// <summary>
        /// 导出 .mgxc 文件。
        /// </summary>
        public void Export(string path, ScoreBook book)
        {
            BakeAllSlides(book);

            byte[] metaBytes = BuildMetaSection(book);
            byte[] beatBytes = BuildBeatSection(book);
            byte[] bpmBytes = BuildBpmSection(book);
            byte[] dat2Bytes = BuildDat2Section(book);

            int dataSize = metaBytes.Length + beatBytes.Length + bpmBytes.Length + dat2Bytes.Length;

            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write(MgxcMagic);
                writer.Write(dataSize);
                writer.Write(MgxcVersion);
                if (metaBytes.Length > 0) writer.Write(metaBytes);
                if (beatBytes.Length > 0) writer.Write(beatBytes);
                if (bpmBytes.Length > 0) writer.Write(bpmBytes);
                if (dat2Bytes.Length > 0) writer.Write(dat2Bytes);
                writer.Flush();
            }
        }

        #region Meta Section

        private byte[] BuildMetaSection(ScoreBook book)
        {
            var payload = new List<byte>();
            WriteMetaKV(payload, "titl", 0x04, book.Title ?? "");
            WriteMetaKV(payload, "arts", 0x04, book.ArtistName ?? "");
            WriteMetaKV(payload, "dsgn", 0x04, book.NotesDesignerName ?? "");
            WriteMetaKVByte(payload, "diff", 0x00);
            WriteMetaKV(payload, "plvl", 0x04, "1");
            WriteMetaKVByte(payload, "sgid", 0);
            WriteMetaKV(payload, "wvfn", 0x00, "");
            WriteMetaKV(payload, "jack", 0x00, "");
            if (payload.Count == 0) return new byte[0];
            return BuildSection("meta", payload.ToArray());
        }

        #endregion

        #region Event Sections

        private byte[] BuildBeatSection(ScoreBook book)
        {
            var mets = book.Score.Events.TimeSignatureChangeEvents
                .OrderBy(e => e.Tick).ToList();
            if (mets.Count == 0) return new byte[0];

            var payload = new List<byte>();
            foreach (var met in mets)
            {
                payload.Add(0x01);
                payload.AddRange(BitConverter.GetBytes(met.Tick));
                payload.Add(0x04);
                payload.Add((byte)met.Numerator);
                payload.Add(0x04);
                payload.Add((byte)(1 << met.DenominatorExponent));
                payload.AddRange(new byte[] { 0, 0, 0, 0 });
            }
            return BuildSection("beat", payload.ToArray());
        }

        private byte[] BuildBpmSection(ScoreBook book)
        {
            var bpms = book.Score.Events.BpmChangeEvents
                .OrderBy(e => e.Tick).ToList();
            if (bpms.Count == 0) return new byte[0];

            var payload = new List<byte>();
            foreach (var bpm in bpms)
            {
                payload.Add(0x01);
                payload.AddRange(BitConverter.GetBytes(bpm.Tick));
                payload.AddRange(BitConverter.GetBytes((float)bpm.Bpm));
            }
            return BuildSection("bpm ", payload.ToArray());
        }

        #endregion

        #region dat2 Section

        private byte[] BuildDat2Section(ScoreBook book)
        {
            var notes = book.Score.Notes;
            var records = new List<byte[]>();

            // Tap — 20 bytes, Field1=0, Field2=0
            foreach (var tap in notes.Taps)
                records.Add(EncodeNote20(NoteType.Tap, tap.Tick, tap.LaneIndex, tap.Width, 0, 0));

            // ExTap
            foreach (var extap in notes.ExTaps)
                records.Add(EncodeNote20(NoteType.ExTap, extap.Tick, extap.LaneIndex, extap.Width, 0, 0));

            // Flick
            foreach (var flick in notes.Flicks)
                records.Add(EncodeNote20(NoteType.Flick, flick.Tick, flick.LaneIndex, flick.Width, 0, 0));

            // Damage
            foreach (var damage in notes.Damages)
                records.Add(EncodeNote20(NoteType.Damage, damage.Tick, damage.LaneIndex, damage.Width, 0, 0));

            // Hold — duration 放入 Field1
            foreach (var hold in notes.Holds)
                records.Add(EncodeNote20(NoteType.Hold, hold.StartTick, hold.LaneIndex, hold.Width, hold.Duration, 0));

            // Slide — 展开为多个 segment，每个 segment 用 duration
            foreach (var slide in notes.Slides)
                records.AddRange(EncodeSlide20(slide));

            // Air
            foreach (var air in notes.Airs)
                records.AddRange(EncodeAir20(air));

            // AirAction
            foreach (var action in notes.AirActions)
                records.AddRange(EncodeAirAction20(action));

            // Crush
            foreach (var crush in notes.Crushes)
            {
                foreach (var lane in crush.CrushLanes)
                    records.Add(EncodeNote20(NoteType.Crush, lane.StartTick, lane.StartLaneIndex, lane.StartWidth, lane.Duration, 0));
            }

            // AirSlide
            foreach (var airSlide in notes.AirSlides)
            {
                foreach (var note in airSlide.AirSlideNotes)
                    records.Add(EncodeNote20(NoteType.AirSlide, note.Tick, note.LaneIndex, note.Width, 0, 0));
            }

            // 按 tick 排序
            records.Sort((a, b) =>
            {
                int tickA = BitConverter.ToInt32(a, 12);
                int tickB = BitConverter.ToInt32(b, 12);
                return tickA.CompareTo(tickB);
            });

            var payload = new List<byte>();
            foreach (var rec in records)
                payload.AddRange(rec);

            return payload.Count > 0 ? BuildSection("dat2", payload.ToArray()) : new byte[0];
        }

        #endregion

        #region 20-byte Record Encoding

        /// <summary>
        /// 编码通用 20 字节音符记录。
        /// [Int32 Type][Int32 Field1][Int16 Lane][Int16 Width][Int32 Tick][Int32 Field2]
        /// </summary>
        private static byte[] EncodeNote20(int type, int tick, int lane, int width, int field1, int field2)
        {
            var data = new byte[20];
            BitConverter.GetBytes(type).CopyTo(data, 0);
            BitConverter.GetBytes(field1).CopyTo(data, 4);
            BitConverter.GetBytes((short)lane).CopyTo(data, 8);
            BitConverter.GetBytes((short)width).CopyTo(data, 10);
            BitConverter.GetBytes(tick).CopyTo(data, 12);
            BitConverter.GetBytes(field2).CopyTo(data, 16);
            return data;
        }

        /// <summary>
        /// Slide 展开：每个相邻点对生成一个 segment。
        /// Field1 = duration (tick 差)
        /// </summary>
        private static List<byte[]> EncodeSlide20(Slide slide)
        {
            var result = new List<byte[]>();
            var steps = slide.StepNotes.OrderBy(s => s.TickOffset).ToList();

            var points = new List<Tuple<int, int, int>>(); // tickAbs, laneAbs, width
            points.Add(Tuple.Create(slide.StartTick, slide.StartLaneIndex, slide.StartWidth));

            foreach (var step in steps)
            {
                int absLane = slide.StartLaneIndex + step.LaneIndexOffset;
                int absWidth = slide.StartWidth + step.WidthChange;
                if (absLane < 0) absLane = 0;
                if (absLane + absWidth > Constants.LanesCount)
                    absWidth = Constants.LanesCount - absLane;
                if (absWidth < 1) absWidth = 1;
                points.Add(Tuple.Create(slide.StartTick + step.TickOffset, absLane, absWidth));
            }

            for (int i = 0; i < points.Count - 1; i++)
            {
                var ptA = points[i];
                var ptB = points[i + 1];
                int segDuration = ptB.Item1 - ptA.Item1;
                if (segDuration < 1) segDuration = 1;
                result.Add(EncodeNote20(NoteType.Slide, ptA.Item1, ptA.Item2, ptA.Item3, segDuration, 0));
            }
            return result;
        }

        /// <summary>
        /// Air：Field1 编码方向（低位=vert, 高位=horiz），Field2=0
        /// </summary>
        private static List<byte[]> EncodeAir20(Air air)
        {
            int dirFlags = 0;
            if (air.VerticalDirection == VerticalAirDirection.Down)
                dirFlags |= 0x01;
            switch (air.HorizontalDirection)
            {
                case HorizontalAirDirection.Left:  dirFlags |= 0x02; break;
                case HorizontalAirDirection.Right: dirFlags |= 0x04; break;
            }
            return new List<byte[]> {
                EncodeNote20(NoteType.Air, air.Tick, air.LaneIndex, air.Width, dirFlags, 0)
            };
        }

        /// <summary>
        /// AirAction：每个 ActionNote 一条记录，Field1=offset duration
        /// </summary>
        private static List<byte[]> EncodeAirAction20(AirAction action)
        {
            var result = new List<byte[]>();
            int parentLane = action.ParentNote.LaneIndex;
            int parentWidth = action.ParentNote.Width;
            foreach (var actionNote in action.ActionNotes)
            {
                int tick = action.StartTick + actionNote.Offset;
                result.Add(EncodeNote20(NoteType.AirAction, tick, parentLane, parentWidth, actionNote.Offset, 0));
            }
            return result;
        }

        #endregion

        #region Section Builder Helpers

        private static byte[] BuildSection(string tag, byte[] payload)
        {
            var section = new byte[8 + payload.Length];
            Array.Copy(Encoding.ASCII.GetBytes(tag), 0, section, 0, 4);
            BitConverter.GetBytes(payload.Length).CopyTo(section, 4);
            Array.Copy(payload, 0, section, 8, payload.Length);
            return section;
        }

        private static void WriteMetaKV(List<byte> dest, string key, byte type, string value)
        {
            dest.AddRange(Encoding.ASCII.GetBytes(key));
            if (type == 0x00 || string.IsNullOrEmpty(value))
            {
                dest.Add(0x00);
                return;
            }
            dest.Add(type);
            byte[] valueBytes = Encoding.UTF8.GetBytes(value);
            dest.AddRange(BitConverter.GetBytes(valueBytes.Length));
            dest.AddRange(valueBytes);
        }

        private static void WriteMetaKVByte(List<byte> dest, string key, byte value)
        {
            dest.AddRange(Encoding.ASCII.GetBytes(key));
            dest.Add(0x01);
            dest.Add(value);
        }

        #endregion

        #region Slide Baking

        private void BakeAllSlides(ScoreBook book)
        {
            var slides = book.Score.Notes.Slides;
            foreach (var slide in slides.ToList())
            {
                if (slide.IsFitCurve)
                {
                    var generated = slide.BakeFitZigzag();
                    if (generated.Count == 0) continue;

                    int sourceIndex = slides.IndexOf(slide);
                    slides.Remove(slide);
                    slides.InsertRange(Math.Max(0, sourceIndex), generated);
                }
                else if (slide.StepNotes.Any(p => p.IsCurve))
                {
                    var baked = slide.BakeCurves();
                    slide.StepNotes.Clear();
                    slide.StepNotes.AddRange(baked);
                }
            }
        }

        #endregion
    }
}
