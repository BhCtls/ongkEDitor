using System;
using System.Collections.Generic;

namespace Ched.Core.Notes
{
    /// <summary>
    /// HOLD 的变体：指示一个 N-key 段落。Ongeki 检查时会被替换为场地 Slide 与若干普通 Slide。
    /// </summary>
    public enum HoldVariant
    {
        Normal = 0,
        Key3 = 3,
        Key4 = 4,
        Key5 = 5,
        Key6 = 6
    }

    /// <summary>
    /// 段落（HoldVariant）的规则与编译。
    ///
    /// HOLD 的宽度 W 是墙到墙的距离（均在 0〜LanesCount 的游戏区内；界外只是两侧留白）。
    /// W 必须是 WidthUnit 的倍数且不超过 LanesCount，单位格宽 u = W / WidthUnit。
    /// 墙在 0 与 WidthUnit·u，彩色线位于 lane 边界 k·u：
    ///   3key (4n): 墙 红 绿 蓝 墙
    ///   4key (6n): 墙 红 绿 空 绿 蓝 墙（两条缺色 Slide：1u-3u 缺蓝，3u-5u 缺红）
    ///   5key (6n): 墙 红 绿 紫 绿 蓝 墙（紫 = 左 Slide 的蓝 + 右 Slide 的红，两条 Slide 共用该边界，无需单独合成）
    ///   6key (8n): 墙 红 绿 蓝 空 红 绿 蓝 墙
    /// 例如 6key 的 8/16/24 宽对应 u = 1/2/3。
    ///
    /// 红绿蓝线按普通 Slide 渲染：一条 Slide 正好给出红（左边界）、绿（中心）、蓝（右边界）三条线，
    /// 因此彩色线按 3 条一组切成 Slide（4key 用缺少一种颜色的 Slide），左右边界则由场地 Slide 自己绘制。
    /// </summary>
    public static class HoldVariants
    {
        public class CompileResult
        {
            /// <summary>覆盖整个段落的场地 Slide（含左右边界）。</summary>
            public Slide Field { get; set; }
            /// <summary>按普通 Slide 渲染的红绿蓝线。</summary>
            public List<Slide> Slides { get; set; }
        }

        public static int KeyCount(HoldVariant variant)
        {
            return variant == HoldVariant.Normal ? 0 : (int)variant;
        }

        /// <summary>
        /// 目前所有段落都可用。
        /// </summary>
        public static bool IsAvailable(HoldVariant variant)
        {
            // 用 switch 而不是直接返回 true，避免调用点的“不可用”分支变成编译期不可达代码
            switch (variant)
            {
                case HoldVariant.Normal:
                case HoldVariant.Key3:
                case HoldVariant.Key4:
                case HoldVariant.Key5:
                case HoldVariant.Key6:
                    return true;
                default:
                    return false;
            }
        }

        public static string DisplayName(HoldVariant variant)
        {
            return variant == HoldVariant.Normal ? "HOLD" : KeyCount(variant) + "key";
        }

        /// <summary>宽度的最小单位（墙到墙的格数）。HOLD 宽度必须是它的倍数。3key=4，4/5key=6，6key=8。</summary>
        public static int WidthUnit(HoldVariant variant)
        {
            switch (variant)
            {
                case HoldVariant.Key3: return 4;
                case HoldVariant.Key4:
                case HoldVariant.Key5: return 6;
                case HoldVariant.Key6: return 8;
                default: return 1;
            }
        }

        public static bool IsValidWidth(HoldVariant variant, int width)
        {
            if (variant == HoldVariant.Normal) return true;
            return width > 0 && width <= Constants.LanesCount && width % WidthUnit(variant) == 0;
        }

        /// <summary>
        /// 返回每条内部 Slide 覆盖的彩色线序号（闭区间，从 1 数起，对应位置 1u…Ku）。
        /// 3key: 1-3；5key: 1-3 与 3-5（第 3 条线同时是前一条的蓝终点与后一条的红起点）；
        /// 6key: 1-3 与 5-7（第 4 格为空）；4key: 1-3（缺蓝）与 3-5（缺红），见 GetSlideMissingColors。
        /// </summary>
        private static int[,] GetSlideRanges(HoldVariant variant)
        {
            switch (variant)
            {
                case HoldVariant.Key3:
                    return new[,] { { 1, 3 } };
                case HoldVariant.Key4:
                    return new[,] { { 1, 3 }, { 3, 5 } };
                case HoldVariant.Key5:
                    return new[,] { { 1, 3 }, { 3, 5 } };
                case HoldVariant.Key6:
                    return new[,] { { 1, 3 }, { 5, 7 } };
                default:
                    return new int[0, 0];
            }
        }

        /// <summary>与 GetSlideRanges 一一对应的内部 Slide 缺少的颜色。</summary>
        private static SlideMissingColor GetSlideMissingColor(HoldVariant variant, int index)
        {
            if (variant == HoldVariant.Key4)
                return index == 0 ? SlideMissingColor.Blue : SlideMissingColor.Red;
            return SlideMissingColor.None;
        }

        /// <summary>
        /// PATTERN 上的线位置（lane 坐标，可为小数）。边界(墙)在 0 与 W；红绿蓝线按 GetSlideRanges 的第 ordinal 条 Slide 给出
        /// （红=起点、绿=中点、蓝=终点），因此 5key 的紫色点是第 0 条的蓝与第 1 条的红。
        /// </summary>
        public static bool TryGetLinePosition(Hold hold, LineKind kind, int ordinal, out float position)
        {
            position = 0;
            if (hold.Variant == HoldVariant.Normal) return false;
            if (kind == LineKind.LeftSide) { position = hold.LaneIndex; return true; }
            if (kind == LineKind.RightSide) { position = hold.LaneIndex + hold.Width; return true; }
            if (kind != LineKind.Red && kind != LineKind.Green && kind != LineKind.Blue) return false;

            float at4;
            if (hold.Variant == HoldVariant.Key4)
            {
                if (!TryGetKey4LineAt(kind, ordinal, out at4)) return false;
                position = hold.LaneIndex + at4 * (hold.Width / (float)WidthUnit(hold.Variant));
                return true;
            }

            var ranges = GetSlideRanges(hold.Variant);
            if (ordinal < 0 || ordinal >= ranges.GetLength(0)) return false;
            float unit = hold.Width / (float)WidthUnit(hold.Variant);
            int from = ranges[ordinal, 0], to = ranges[ordinal, 1];
            float at = kind == LineKind.Red ? from : kind == LineKind.Blue ? to : (from + to) / 2f;
            position = hold.LaneIndex + at * unit;
            return true;
        }

        /// <summary>
        /// 4key（墙 红 绿 空 绿 蓝 墙）的彩色线：红 1u、绿 2u(序号0) 与 4u(序号1)、蓝 5u。
        /// 与编译出的两条缺色 Slide 位置一致（蓝只有一条，所以序号与 Slide 下标不对应，改绑见 FindCompiledSlide）。
        /// </summary>
        private static bool TryGetKey4LineAt(LineKind kind, int ordinal, out float at)
        {
            at = 0;
            switch (kind)
            {
                case LineKind.Red:
                    if (ordinal != 0) return false;
                    at = 1;
                    return true;
                case LineKind.Green:
                    if (ordinal != 0 && ordinal != 1) return false;
                    at = ordinal == 0 ? 2 : 4;
                    return true;
                case LineKind.Blue:
                    if (ordinal != 0) return false;
                    at = 5;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// PATTERN 上 (kind, ordinal) 这条线在编译结果中落在哪条 Slide 上（按位置匹配）。墙对应场地 Slide，找不到返回 null。
        /// </summary>
        public static Slide FindCompiledSlide(Hold hold, CompileResult result, LineKind kind, int ordinal)
        {
            if (kind == LineKind.LeftSide || kind == LineKind.RightSide) return result.Field;
            float position;
            if (!TryGetLinePosition(hold, kind, ordinal, out position)) return null;
            foreach (var slide in result.Slides)
            {
                float slidePosition;
                if (slide.TryGetLinePosition(kind, 0, hold.StartTick, out slidePosition) && Math.Abs(slidePosition - position) < 1e-3f)
                    return slide;
            }
            return null;
        }

        /// <summary>
        /// 把变体 HOLD 编译为一条覆盖它的场地 Slide 和若干普通 Slide（红绿蓝线）。调用前须保证变体可用且宽度合法。
        /// </summary>
        public static CompileResult Compile(Hold hold)
        {
            if (hold.Variant == HoldVariant.Normal) throw new ArgumentException("hold is not a variant.", "hold");
            if (!IsAvailable(hold.Variant)) throw new InvalidOperationException(DisplayName(hold.Variant) + " 段落暂不可用。");
            if (!IsValidWidth(hold.Variant, hold.Width)) throw new InvalidOperationException("HOLD 宽度必须是 " + WidthUnit(hold.Variant) + " 的倍数且不超过 " + Constants.LanesCount + "。");

            var field = new Slide { StartTick = hold.StartTick, Variant = SlideVariant.PinkPurpleField };
            field.SetPosition(hold.LaneIndex, hold.Width);
            field.StepNotes.Add(CreateStep(field, hold.Duration));

            int unit = hold.Width / WidthUnit(hold.Variant);
            var ranges = GetSlideRanges(hold.Variant);
            var slides = new List<Slide>();
            for (int i = 0; i < ranges.GetLength(0); i++)
            {
                int from = ranges[i, 0];
                int to = ranges[i, 1];
                var slide = new Slide { StartTick = hold.StartTick, MissingColor = GetSlideMissingColor(hold.Variant, i) };
                slide.SetPosition(hold.LaneIndex + from * unit, (to - from) * unit);
                slide.StepNotes.Add(CreateStep(slide, hold.Duration));
                slides.Add(slide);
            }
            return new CompileResult { Field = field, Slides = slides };
        }

        private static Slide.StepTap CreateStep(Slide slide, int duration)
        {
            var step = new Slide.StepTap(slide) { TickOffset = duration, IsVisible = true };
            step.SetPosition(0, 0);
            return step;
        }
    }
}
