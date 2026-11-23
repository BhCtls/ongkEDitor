using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    /// <summary>
    /// 把有 RGB 手柄的普通 Slide 替换成烘焙好的红 / 绿 / 蓝单色 Slide（<see cref="Slide.BakeRgbStrands"/>），
    /// 绑定在各色线上的 CHIP / LONG 改绑到对应颜色的那一条。没有操作管理器时直接调用 <see cref="Redo"/>。
    /// </summary>
    public class ConvertRgbSlideOperation : IOperation
    {
        private readonly NoteCollection notes;
        private readonly Slide source;
        private readonly List<Slide> generated;
        private readonly int sourceIndex;
        private readonly List<Tuple<LineBoundNote, LineBoundState, LineBoundState>> rebinds = new List<Tuple<LineBoundNote, LineBoundState, LineBoundState>>();

        public string Description { get { return "转换 RGB SLIDE"; } }

        public ConvertRgbSlideOperation(NoteCollection notes, Slide source, List<Slide> generated)
        {
            if (notes == null) throw new ArgumentNullException("notes");
            if (source == null) throw new ArgumentNullException("source");
            if (generated == null) throw new ArgumentNullException("generated");

            this.notes = notes;
            this.source = source;
            this.generated = generated;
            sourceIndex = notes.Slides.IndexOf(source);

            var bound = notes.LineChips.Where(p => p.Host == source).Cast<LineBoundNote>()
                .Concat(notes.LineLongs.Where(p => p.Host == source));
            foreach (var note in bound.ToList())
            {
                var target = generated.FirstOrDefault(p => p.HasLine(note.Color));
                if (target == null) continue;
                var before = note.CaptureState();
                note.Bind(target, note.Color, 0);
                var after = note.CaptureState();
                note.RestoreState(before);
                rebinds.Add(Tuple.Create(note, before, after));
            }
        }

        public void Redo()
        {
            notes.Slides.Remove(source);
            int insertIndex = Math.Max(0, Math.Min(sourceIndex, notes.Slides.Count));
            notes.Slides.InsertRange(insertIndex, generated);
            foreach (var rebind in rebinds) rebind.Item1.RestoreState(rebind.Item3);
        }

        public void Undo()
        {
            foreach (var rebind in rebinds) rebind.Item1.RestoreState(rebind.Item2);
            foreach (var slide in generated) notes.Slides.Remove(slide);
            int insertIndex = Math.Max(0, Math.Min(sourceIndex, notes.Slides.Count));
            notes.Slides.Insert(insertIndex, source);
        }
    }
}
