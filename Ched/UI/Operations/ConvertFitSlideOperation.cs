using System;
using System.Collections.Generic;
using Ched.Core.Notes;

namespace Ched.UI.Operations
{
    /// <summary>
    /// 将一个 Slide-Fit 模板替换为两条已经烘焙的 zigzag Slide。
    /// </summary>
    public class ConvertFitSlideOperation : IOperation
    {
        private readonly List<Slide> collection;
        private readonly Slide source;
        private readonly List<Slide> generated;
        private readonly int sourceIndex;

        public string Description { get { return "转换 Zigzag SLIDE"; } }

        public ConvertFitSlideOperation(
            List<Slide> collection,
            Slide source,
            List<Slide> generated)
        {
            if (collection == null) throw new ArgumentNullException("collection");
            if (source == null) throw new ArgumentNullException("source");
            if (generated == null) throw new ArgumentNullException("generated");

            this.collection = collection;
            this.source = source;
            this.generated = generated;
            sourceIndex = collection.IndexOf(source);
        }

        public void Redo()
        {
            collection.Remove(source);
            int insertIndex = Math.Max(0, Math.Min(sourceIndex, collection.Count));
            collection.InsertRange(insertIndex, generated);
        }

        public void Undo()
        {
            foreach (var slide in generated)
            {
                collection.Remove(slide);
            }

            int insertIndex = Math.Max(0, Math.Min(sourceIndex, collection.Count));
            collection.Insert(insertIndex, source);
        }
    }
}
