using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ched.Core;

namespace Ched.Core.Notes
{
    /// <summary>
    /// 表示 Slide 的外观变体。
    /// </summary>
    public enum SlideVariant
    {
        /// <summary>普通 Slide（左红/右蓝/中绿）。</summary>
        Normal = 0,
        /// <summary>场地 Slide：左边界粉色、右边界紫色、腹部黑色，在最底层渲染。</summary>
        PinkPurpleField = 1
    }

    /// <summary>
    /// 普通 Slide 缺少的颜色线。缺少的线不渲染、不导出，也不能放置 CHIP / LONG。
    /// </summary>
    public enum SlideMissingColor
    {
        None = 0,
        Red = 1,
        Green = 2,
        Blue = 3,
        RedGreen = 4,
        RedBlue = 5,
        GreenBlue = 6
    }

    public static class SlideMissingColors
    {
        public static readonly SlideMissingColor[] All =
        {
            SlideMissingColor.None, SlideMissingColor.Red, SlideMissingColor.Green,
            SlideMissingColor.Blue, SlideMissingColor.RedGreen, SlideMissingColor.RedBlue, SlideMissingColor.GreenBlue
        };

        public static string DisplayName(SlideMissingColor missing)
        {
            switch (missing)
            {
                case SlideMissingColor.RedGreen: return "Red&Green";
                case SlideMissingColor.RedBlue: return "Red&Blue";
                case SlideMissingColor.GreenBlue: return "Green&Blue";
                default: return missing.ToString();
            }
        }

        /// <summary>kind（Red/Green/Blue）是否为缺少的颜色。</summary>
        public static bool Lacks(SlideMissingColor missing, LineKind kind)
        {
            switch (kind)
            {
                case LineKind.Red:
                    return missing == SlideMissingColor.Red || missing == SlideMissingColor.RedGreen || missing == SlideMissingColor.RedBlue;
                case LineKind.Green:
                    return missing == SlideMissingColor.Green || missing == SlideMissingColor.RedGreen || missing == SlideMissingColor.GreenBlue;
                case LineKind.Blue:
                    return missing == SlideMissingColor.Blue || missing == SlideMissingColor.RedBlue || missing == SlideMissingColor.GreenBlue;
                default:
                    return false;
            }
        }
    }

    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class Slide : MovableLongNoteBase, IExSideHost
    {
        #region 字段

        [Newtonsoft.Json.JsonProperty]
        private int startWidth = 1;
        [Newtonsoft.Json.JsonProperty]
        private int startLaneIndex;
        [Newtonsoft.Json.JsonProperty]
        private List<StepTap> stepNotes = new List<StepTap>();
        [Newtonsoft.Json.JsonProperty]
        private bool isFitCurve;
        [Newtonsoft.Json.JsonProperty]
        private string centerlineColorName;
        [Newtonsoft.Json.JsonProperty]
        private SlideVariant variant;
        [Newtonsoft.Json.JsonProperty]
        private SlideMissingColor missingColor;
        [Newtonsoft.Json.JsonProperty]
        private List<ExSideRange> exSideLeftRanges = new List<ExSideRange>();
        [Newtonsoft.Json.JsonProperty]
        private List<ExSideRange> exSideRightRanges = new List<ExSideRange>();

        #endregion

        #region 属性

        /// <summary>
        /// 获取或设置起始音符所在的轨道编号。
        /// </summary>
        public int StartLaneIndex
        {
            get { return startLaneIndex; }
            set
            {
                CheckPosition(value, startWidth);
                startLaneIndex = value;
            }
        }

        /// <summary>
        /// 获取或设置起始音符的轨道宽度。
        /// </summary>
        public int StartWidth
        {
            get { return startWidth; }
            set
            {
                CheckPosition(startLaneIndex, value);
                startWidth = value;
            }
        }

        /// <summary>
        /// 获取或设置是否启用双 Slide zigzag 编织生成。
        /// 为 true 时，编辑器以当前 Slide 为模板预览；烘焙时将其替换为两条交叉编织的 Slide。
        /// </summary>
        public bool IsFitCurve
        {
            get { return isFitCurve; }
            set { isFitCurve = value; }
        }

        /// <summary>
        /// 获取或设置 Slide 的外观变体。
        /// </summary>
        public SlideVariant Variant
        {
            get { return variant; }
            set { variant = Enum.IsDefined(typeof(SlideVariant), value) ? value : SlideVariant.Normal; }
        }

        /// <summary>
        /// 获取或设置缺少的颜色（仅对普通 Slide 有效）。缺少的线不渲染、不导出，也不能绑定音符。
        /// </summary>
        public SlideMissingColor MissingColor
        {
            get { return missingColor; }
            set { missingColor = Enum.IsDefined(typeof(SlideMissingColor), value) ? value : SlideMissingColor.None; }
        }

        /// <summary>
        /// 此 Slide 是否具有 kind 这条线。场地 Slide 只有左右墙，普通 Slide 为红绿蓝中未缺少的线。
        /// </summary>
        public bool HasLine(LineKind kind)
        {
            if (Variant != SlideVariant.Normal) return kind == LineKind.LeftSide || kind == LineKind.RightSide;
            if (kind != LineKind.Red && kind != LineKind.Green && kind != LineKind.Blue) return false;
            return !SlideMissingColors.Lacks(MissingColor, kind);
        }

        /// <summary>
        /// 获取或设置 SLIDE 中线颜色名称（LaneColorHelper 调色板显示名，如 "Red"、"Transparent"）。
        /// null 或 "Normal" 表示使用默认中线色。赋值时会自动归一化，未识别的值回落到 null（Normal）。
        /// </summary>
        public string CenterlineColorName
        {
            get { return centerlineColorName; }
            set { centerlineColorName = NormalizeCenterlineColorName(value); }
        }

        /// <summary>
        /// 获取中线颜色。Normal/未定义 → Color.Empty（渲染时回退默认 SlideLineColor）；Transparent → 隐藏中线。
        /// </summary>
        public Color CenterlineColor
        {
            get { return LaneColorHelper.FromDisplayName(centerlineColorName) ?? Color.Empty; }
        }

        /// <summary>
        /// 反序列化后归一化中线颜色名：只有 LaneColorHelper 调色板里存在的显示名才被保留，
        /// 其余（空值、Normal、无法识别的字符串）一律回落到 null（Normal）。
        /// </summary>
        [System.Runtime.Serialization.OnDeserialized]
        private void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
        {
            centerlineColorName = NormalizeCenterlineColorName(centerlineColorName);
        }

        /// <summary>
        /// 将中线颜色名归一化为规范显示名。空值或非调色板值返回 null（Normal）。
        /// </summary>
        private static string NormalizeCenterlineColorName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var color = LaneColorHelper.FromDisplayName(name);
            return color.HasValue ? LaneColorHelper.ToDisplayName(color.Value) : null;
        }

        /// <summary>
        /// 获取表示音符类型的字符串。
        /// </summary>
        public string Notetype
        {
            get
            {
                if (IsFitCurve) return "SlideCurve";
                if (StepNotes.Any(p => p.IsCurve)) return "SlideCurve";
                return "Slide";
            }
        }

        /// <summary>
        /// 获取台阶点列表。
        /// </summary>
        public List<StepTap> StepNotes { get { return stepNotes; } }

        /// <summary>
        /// 获取起始音符。
        /// </summary>
        public StartTap StartNote { get; }

        #endregion

        #region 构造函数

        public Slide()
        {
            StartNote = new StartTap(this);
        }

        #endregion

        #region 线绑定 (ILineHost)

        private List<Tuple<int, float, float>> GetLineGeometry()
        {
            var points = new List<Tuple<int, float, float>> { Tuple.Create(StartTick, (float)StartLaneIndex, (float)StartWidth) };
            points.AddRange(StepNotes.OrderBy(p => p.TickOffset).Select(p => Tuple.Create(p.Tick, (float)p.LaneIndex, (float)p.Width)));
            return points;
        }

        /// <summary>
        /// 普通 Slide 的线为 红(左缘)/绿(中心)/蓝(右缘)（缺少的颜色除外），场地 Slide 的线为左右边界。曲线台阶按折线近似。
        /// </summary>
        public bool TryGetLinePosition(LineKind kind, int ordinal, int tick, out float position)
        {
            position = 0;
            if (ordinal != 0) return false;
            // 贝塞尔曲线 / Fit 的 Slide 不能绑定音符
            if (IsBindingDisabled) return false;
            if (!HasLine(kind)) return false;
            float lane, width;
            if (!LineHostHelper.Interpolate(GetLineGeometry(), tick, out lane, out width)) return false;
            position = (kind == LineKind.Red || kind == LineKind.LeftSide) ? lane
                : kind == LineKind.Blue || kind == LineKind.RightSide ? lane + width
                : lane + width / 2f;
            return true;
        }

        public IEnumerable<int> GetLineBreakTicks()
        {
            return GetLineGeometry().Select(p => p.Item1);
        }

        /// <summary>曲线(IsCurve 台阶)或 Fit 的 Slide 不能作为绑定宿主。</summary>
        public bool IsBindingDisabled
        {
            get { return IsFitCurve || StepNotes.Any(p => p.IsCurve); }
        }

        #endregion

        #region EXSIDE (IExSideHost)

        /// <summary>指定墙(LeftSide/RightSide)上标记为 exside 的区间。场地 Slide 以外的种类没有墙，返回空。</summary>
        public IReadOnlyList<ExSideRange> GetExSideRanges(LineKind side)
        {
            if (side == LineKind.LeftSide) return exSideLeftRanges;
            if (side == LineKind.RightSide) return exSideRightRanges;
            return Array.Empty<ExSideRange>();
        }

        /// <summary>切换 [startTick, endTick] 区间的 exside 状态。</summary>
        public void ToggleExSide(LineKind side, int startTick, int endTick)
        {
            if (side == LineKind.LeftSide) ExSideHelper.Toggle(exSideLeftRanges, startTick, endTick);
            else if (side == LineKind.RightSide) ExSideHelper.Toggle(exSideRightRanges, startTick, endTick);
        }

        #endregion

        #region 位置验证

        /// <summary>
        /// 检查 IsFitCurve 上下文中的互斥约束。
        /// IsFitCurve 当前表示 zigzag 编织模板；IsCurve StepTap 仍可存在，
        /// 但 zigzag 生成只读取 Slide 的起点、宽度与总时长。
        /// </summary>
        protected void CheckCurveExclusivity()
        {
            // IsFitCurve 与 IsCurve StepTap 可以共存；生成 zigzag 时控制点只参与确定总时长。
        }

        /// <summary>
        /// 验证起始轨道位置和宽度是否合法。
        /// </summary>
        /// <param name="startLaneIndex">起始轨道编号。</param>
        /// <param name="startWidth">起始轨道宽度。</param>
        /// <exception cref="ArgumentOutOfRangeException">位置或宽度超出有效范围时抛出。</exception>
        protected void CheckPosition(int startLaneIndex, int startWidth)
        {
            CheckCurveExclusivity();
            var nonCurveSteps = StepNotes.Where(p => !p.IsCurve).ToList();
            int maxRightOffset = Math.Max(0, nonCurveSteps.Count == 0 ? 0 : nonCurveSteps.Max(p => p.LaneIndexOffset + p.WidthChange));
            if (startWidth < Math.Abs(Math.Min(0, nonCurveSteps.Count == 0 ? 0 : nonCurveSteps.Min(p => p.WidthChange))) + 1 || startLaneIndex + startWidth + maxRightOffset > Constants.LaneMaxExclusive)
                throw new ArgumentOutOfRangeException("startWidth", "Invalid note width.");

            if (nonCurveSteps.Any(p =>
            {
                int laneIndex = startLaneIndex + p.LaneIndexOffset;
                return laneIndex < Constants.LaneMin || laneIndex + (startWidth + p.WidthChange) > Constants.LaneMaxExclusive;
            })) throw new ArgumentOutOfRangeException("startLaneIndex", "Invalid lane index.");
            if (startLaneIndex < Constants.LaneMin || startLaneIndex + startWidth > Constants.LaneMaxExclusive)
                throw new ArgumentOutOfRangeException("startLaneIndex", "Invalid lane index.");
        }

        #endregion

        #region 操作方法

        /// <summary>
        /// 设置起始位置和宽度。
        /// </summary>
        /// <param name="startLaneIndex">起始轨道编号。</param>
        /// <param name="startWidth">起始轨道宽度。</param>
        public void SetPosition(int startLaneIndex, int startWidth)
        {
            CheckPosition(startLaneIndex, startWidth);
            this.startLaneIndex = startLaneIndex;
            this.startWidth = startWidth;
        }

        /// <summary>
        /// 翻转此 Slide。exSide 区间以 tick（而非 lane 位置）保存，翻转不改变 LeftSide/RightSide 的含义
        /// （始终是起点边/终点边），因此不需要在这里处理。
        /// </summary>
        public void Flip()
        {
            startLaneIndex = Constants.LanesCount - startLaneIndex - startWidth;
            foreach (var step in StepNotes)
            {
                step.LaneIndexOffset = -step.LaneIndexOffset - step.WidthChange;
            }
        }

        /// <summary>
        /// 获取此 Slide 的总持续时间（以 tick 为单位）。
        /// </summary>
        /// <returns>最大台阶点偏移量。</returns>
        public override int GetDuration()
        {
            return StepNotes.Max(p => p.TickOffset);
        }

        #endregion

        #region IsFitCurve: zigzag weaving

        private const int FitZigzagSplitTick = 5;
        private const int FitZigzagInterval = 60;

        /// <summary>
        /// 将 IsFitCurve Slide 烘焙为两条交叉编织的 Slide。
        /// 两条 Slide 在起点保持原始宽度，在 +5 tick 收窄到原宽度的一半（向上取整），
        /// 此后在相对起点的 +60n tick 处左右换位。原 Slide 仅用于提供起点、宽度和终点时间。
        /// </summary>
        public List<Slide> BakeFitZigzag()
        {
            if (StepNotes.Count == 0) return new List<Slide>();

            int duration = GetDuration();
            if (duration <= 0) return new List<Slide>();

            int strandWidth = (StartWidth + 1) / 2;
            int weaveSpan = StartWidth - strandWidth;
            bool endVisible = StepNotes
                .OrderBy(p => p.TickOffset)
                .Last()
                .IsVisible;

            return new List<Slide>
            {
                CreateFitZigzagStrand(duration, strandWidth, weaveSpan, false, endVisible),
                CreateFitZigzagStrand(duration, strandWidth, weaveSpan, true, endVisible)
            };
        }

        private Slide CreateFitZigzagStrand(
            int duration,
            int strandWidth,
            int weaveSpan,
            bool mirrored,
            bool endVisible)
        {
            var strand = new Slide
            {
                StartTick = StartTick,
                IsExStart = IsExStart,
                CenterlineColorName = CenterlineColorName,
                Variant = Variant,
                MissingColor = MissingColor,
                IsFitCurve = false,
                // exside 的作用时间（tick）原样带到两条新生成的 Slide 上
                exSideLeftRanges = ExSideHelper.Clone(exSideLeftRanges),
                exSideRightRanges = ExSideHelper.Clone(exSideRightRanges)
            };
            strand.SetPosition(StartLaneIndex, StartWidth);

            int splitTick = Math.Min(FitZigzagSplitTick, duration);
            AddFitZigzagStep(
                strand,
                splitTick,
                GetFitZigzagLaneOffset(splitTick, weaveSpan, mirrored),
                strandWidth,
                splitTick == duration && endVisible);

            for (int tick = FitZigzagInterval; tick < duration; tick += FitZigzagInterval)
            {
                AddFitZigzagStep(
                    strand,
                    tick,
                    GetFitZigzagLaneOffset(tick, weaveSpan, mirrored),
                    strandWidth,
                    false);
            }

            if (duration != splitTick)
            {
                AddFitZigzagStep(
                    strand,
                    duration,
                    GetFitZigzagLaneOffset(duration, weaveSpan, mirrored),
                    strandWidth,
                    endVisible);
            }

            return strand;
        }

        private int GetFitZigzagLaneOffset(int tickOffset, int weaveSpan, bool mirrored)
        {
            if (weaveSpan == 0) return 0;

            double offset;
            if (tickOffset <= FitZigzagSplitTick)
            {
                offset = 0.0;
            }
            else
            {
                int segmentStart;
                int segmentEnd;
                bool startsOnRight;

                if (tickOffset < FitZigzagInterval)
                {
                    segmentStart = FitZigzagSplitTick;
                    segmentEnd = FitZigzagInterval;
                    startsOnRight = false;
                }
                else
                {
                    int intervalIndex = tickOffset / FitZigzagInterval;
                    if (tickOffset % FitZigzagInterval == 0)
                    {
                        offset = intervalIndex % 2 == 1 ? weaveSpan : 0.0;
                        return mirrored ? weaveSpan - (int)offset : (int)offset;
                    }

                    segmentStart = intervalIndex * FitZigzagInterval;
                    segmentEnd = segmentStart + FitZigzagInterval;
                    startsOnRight = intervalIndex % 2 == 1;
                }

                double progress = (tickOffset - segmentStart) / (double)(segmentEnd - segmentStart);
                double movement = Math.Round(weaveSpan * progress, MidpointRounding.AwayFromZero);
                offset = startsOnRight ? weaveSpan - movement : movement;
            }

            int laneOffset = (int)offset;
            return mirrored ? weaveSpan - laneOffset : laneOffset;
        }

        private void AddFitZigzagStep(
            Slide strand,
            int tickOffset,
            int laneOffset,
            int width,
            bool isVisible)
        {
            var step = new StepTap(strand)
            {
                TickOffset = tickOffset,
                IsVisible = isVisible,
                IsCurve = false
            };
            step.SetPosition(laneOffset, width - strand.StartWidth);
            strand.StepNotes.Add(step);
        }

        #endregion

        #region Disabled legacy IsFitCurve Hermite interpolation

#if false

        /// <summary>
        /// 将 IsFitCurve 模式下的路径点通过形状保持三次 Hermite 样条进行插值，
        /// 生成经过起点、终点和所有中间锚点的 C1 连续曲线路径。
        /// 中间锚点数量不做限制；起点和终点只作为样条端点参与计算。
        /// lane 与 width 都以 tick 为参数进行 PCHIP/Fritsch-Carlson 插值。
        /// width 在路径点单调时保持单调，等宽路径点会得到零宽度切线，避免边界毛刺。
        /// </summary>
        public List<StepTap> BakeFitCurve()
        {
            var nonCurveSteps = StepNotes.Where(p => !p.IsCurve).OrderBy(p => p.TickOffset).ToList();
            if (nonCurveSteps.Count < 1) return new List<StepTap>();

            var fitPoints = new List<FitPoint>
            {
                new FitPoint(StartLaneIndex, StartTick, StartWidth)
            };
            foreach (var step in nonCurveSteps)
            {
                var point = new FitPoint(step.LaneIndex, step.Tick, step.Width);
                if (point.Tick <= fitPoints[fitPoints.Count - 1].Tick)
                {
                    fitPoints[fitPoints.Count - 1] = point;
                    continue;
                }
                fitPoints.Add(point);
            }

            if (fitPoints.Count < 2) return new List<StepTap>();

            double[] ticks = fitPoints.Select(p => p.Tick).ToArray();
            double[] lanes = fitPoints.Select(p => p.Lane).ToArray();
            double[] widths = fitPoints.Select(p => p.Width).ToArray();
            double[] laneSlopes = CalculateShapePreservingSlopes(ticks, lanes);
            double[] widthSlopes = CalculateShapePreservingSlopes(ticks, widths);

            var fitPositions = new List<NotePosition>
            {
                new NotePosition
                {
                    Tick = StartTick,
                    LaneIndex = StartLaneIndex,
                    Width = StartWidth,
                    IsVisible = true,
                    IsProtected = true
                }
            };

            for (int i = 0; i < fitPoints.Count - 1; i++)
            {
                double h = ticks[i + 1] - ticks[i];
                var samplePoints = new List<FitSample>();
                for (int s = 0; s <= FitCurveSampleCount; s++)
                {
                    double t = s / (double)FitCurveSampleCount;
                    double lane = EvaluateCubicHermite(lanes[i], lanes[i + 1], laneSlopes[i], laneSlopes[i + 1], h, t);
                    double width = EvaluateCubicHermite(widths[i], widths[i + 1], widthSlopes[i], widthSlopes[i + 1], h, t);
                    double tick = ticks[i] + h * t;
                    samplePoints.Add(new FitSample(lane, tick, width));
                }

                var simplified = RemoveIllegalFitSamples(samplePoints);

                foreach (var rp in simplified)
                {
                    if (rp.Tick != StartTick)
                    {
                        fitPositions.Add(rp);
                    }
                }
            }

            // Preserve original non-curve points so the baked result still passes
            // through every edited width/lane point, including intermediate anchors.
            foreach (var point in nonCurveSteps)
            {
                fitPositions.Add(new NotePosition
                {
                    Tick = point.Tick,
                    LaneIndex = point.LaneIndex,
                    Width = point.Width,
                    IsVisible = point.IsVisible,
                    IsProtected = true
                });
            }

            return ApplyVisualConvexityFilter(fitPositions)
                .Where(p => p.Tick != StartTick)
                .Select(p => CreateBakedFitStep(p.LaneIndex, p.Tick, p.Width, p.IsVisible))
                .ToList();
        }

        /// <summary>
        /// 简化 IsFitCurve 插值点。lane 与 width 已经由同一 Hermite 参数采样得到。
        /// </summary>
        private List<NotePosition> RemoveIllegalFitSamples(List<FitSample> resultList)
        {
            const int TickThreshold = 40;
            const double LaneEpsilon = 1e-9;

            int LastTick = (int)resultList[resultList.Count - 1].Tick;
            int FirstTick = (int)resultList[0].Tick;
            int tickUnit = Math.Max(1, BaseTick);
            var tickSet = new HashSet<int>();
            var resList = new List<NotePosition>();

            int? prevLaneIndex = (int)Math.Round(resultList[0].Lane);
            int? prevWidth = Math.Max(1, (int)Math.Round(resultList[0].Width));
            int prevTick = FirstTick;

            for (int sampleIndex = 1; sampleIndex < resultList.Count - 1; sampleIndex++)
            {
                var tuple = resultList[sampleIndex];
                double roundedLaneIndex = Math.Round(tuple.Lane, 2);
                double nearestLaneIndex = Math.Round(roundedLaneIndex);
                bool isLaneGridAligned = Math.Abs(roundedLaneIndex - nearestLaneIndex) <= LaneEpsilon;

                int laneIndex = (int)Math.Round(tuple.Lane);
                int tick = (int)Math.Round(tuple.Tick / tickUnit) * tickUnit;
                int width = (int)Math.Round(tuple.Width);
                if (width < 1) width = 1;

                bool isSlopeTriggered = !isLaneGridAligned
                    && IsSlopeTriggeredGridStep(resultList, sampleIndex, laneIndex, width, prevLaneIndex, prevWidth);
                if (!isLaneGridAligned && !isSlopeTriggered) continue;

                // 边界钳制：laneIndex < LaneMin 则左移 + 收缩宽度
                if (laneIndex < Constants.LaneMin)
                {
                    int newWidth = laneIndex + width - Constants.LaneMin;
                    if (newWidth < 1) continue;
                    width = newWidth;
                    laneIndex = Constants.LaneMin;
                }
                // 右边界钳制
                if (laneIndex + width > Constants.LaneMaxExclusive)
                {
                    int newWidth = Constants.LaneMaxExclusive - (int)laneIndex;
                    if (newWidth < 1) continue;
                    width = newWidth;
                }

                // 核心简化条件
                bool keep = laneIndex >= Constants.LaneMin
                    && laneIndex + width <= Constants.LaneMaxExclusive
                    && !tickSet.Contains(tick)
                    && tick != 0
                    && LastTick - tick > TickThreshold
                    && tick > FirstTick
                    && (!prevLaneIndex.HasValue
                        || laneIndex != prevLaneIndex.Value
                        || width != prevWidth.Value
                        || tick >= prevTick + TickThreshold);

                if (keep)
                {
                    tickSet.Add(tick);
                    prevLaneIndex = laneIndex;
                    prevWidth = width;
                    prevTick = tick;
                    resList.Add(new NotePosition
                    {
                        Tick = tick,
                        LaneIndex = laneIndex,
                        Width = width,
                        IsVisible = false,
                        IsProtected = false,
                        IsSlopeTriggered = isSlopeTriggered
                    });
                }
            }

            return resList;
        }

        private bool IsSlopeTriggeredGridStep(
            List<FitSample> samples,
            int index,
            int laneIndex,
            int width,
            int? prevLaneIndex,
            int? prevWidth)
        {
            if (!prevLaneIndex.HasValue || !prevWidth.HasValue) return false;

            int rightIndex = laneIndex + width;
            int prevRightIndex = prevLaneIndex.Value + prevWidth.Value;
            int leftDelta = laneIndex - prevLaneIndex.Value;
            int rightDelta = rightIndex - prevRightIndex;
            int widthDelta = width - prevWidth.Value;
            if (leftDelta == 0 && rightDelta == 0 && widthDelta == 0) return false;
            if (Math.Abs(leftDelta) > 1
                || Math.Abs(rightDelta) > 1
                || Math.Abs(widthDelta) > 1)
            {
                return false;
            }

            var sample = samples[index];
            double leftDistance = Math.Abs(sample.Lane - laneIndex);
            double rightDistance = Math.Abs(sample.Lane + sample.Width - rightIndex);
            if (Math.Min(leftDistance, rightDistance) > SlopeTriggeredGridTolerance
                && leftDistance + rightDistance > SlopeTriggeredGridTolerance * 2.0)
            {
                return false;
            }

            double leftSlope = GetLocalBoundarySlope(samples, index, false);
            double rightSlope = GetLocalBoundarySlope(samples, index, true);
            double widthSlope = GetLocalWidthSlope(samples, index);

            return IsSlopeTriggeredAdvance(leftDelta, leftSlope)
                || IsSlopeTriggeredAdvance(rightDelta, rightSlope)
                || IsSlopeTriggeredAdvance(widthDelta, widthSlope);
        }

        private bool IsSlopeTriggeredAdvance(int gridDelta, double localSlope)
        {
            return gridDelta != 0
                && Math.Sign(gridDelta) == Math.Sign(localSlope)
                && Math.Abs(localSlope) >= SlopeTriggeredSlopeThreshold;
        }

        private List<NotePosition> ApplyVisualConvexityFilter(List<NotePosition> positions)
        {
            var points = NormalizeFitPositions(positions);
            var protectedPoints = points.Where(p => p.IsProtected).ToList();
            if (points.Count < 3 || protectedPoints.Count < 3) return points;

            bool removed;
            do
            {
                removed = false;
                for (int i = 1; i < points.Count - 1; i++)
                {
                    if (!IsVisualConcavity(points, protectedPoints, i)) continue;

                    int removeIndex = GetRemovableConcavityPointIndex(points, i);
                    if (removeIndex < 0) continue;
                    if (points[removeIndex].IsSlopeTriggered
                        && IsSlopeTriggeredVariationAllowed(points, removeIndex))
                    {
                        continue;
                    }
                    points.RemoveAt(removeIndex);
                    removed = true;
                    break;
                }
            } while (removed);

            return points;
        }

        private List<NotePosition> NormalizeFitPositions(List<NotePosition> positions)
        {
            var byTick = new Dictionary<int, NotePosition>();
            foreach (var position in positions)
            {
                NotePosition existing;
                if (!byTick.TryGetValue(position.Tick, out existing)
                    || (!existing.IsProtected && position.IsProtected)
                    || (existing.IsProtected == position.IsProtected))
                {
                    byTick[position.Tick] = position;
                }
            }

            return byTick.Values.OrderBy(p => p.Tick).ToList();
        }

        private bool IsVisualConcavity(List<NotePosition> points, List<NotePosition> protectedPoints, int index)
        {
            return IsBoundaryConcavity(points, protectedPoints, index, false)
                || IsBoundaryConcavity(points, protectedPoints, index, true);
        }

        private int GetRemovableConcavityPointIndex(List<NotePosition> points, int middleIndex)
        {
            if (!points[middleIndex].IsProtected) return middleIndex;

            bool canRemovePrevious = !points[middleIndex - 1].IsProtected;
            bool canRemoveNext = !points[middleIndex + 1].IsProtected;
            if (!canRemovePrevious && !canRemoveNext) return -1;
            if (canRemovePrevious && !canRemoveNext) return middleIndex - 1;
            if (!canRemovePrevious) return middleIndex + 1;

            int previousGap = points[middleIndex].Tick - points[middleIndex - 1].Tick;
            int nextGap = points[middleIndex + 1].Tick - points[middleIndex].Tick;
            return previousGap <= nextGap ? middleIndex - 1 : middleIndex + 1;
        }

        private bool IsSlopeTriggeredVariationAllowed(List<NotePosition> points, int index)
        {
            if (index <= 0 || index >= points.Count - 1) return false;

            return IsBetween(points[index - 1].LaneIndex, points[index].LaneIndex, points[index + 1].LaneIndex)
                && IsBetween(points[index - 1].LaneIndex + points[index - 1].Width,
                    points[index].LaneIndex + points[index].Width,
                    points[index + 1].LaneIndex + points[index + 1].Width)
                && IsBetween(points[index - 1].Width, points[index].Width, points[index + 1].Width);
        }

        private bool IsBetween(int a, int b, int c)
        {
            return Math.Min(a, c) <= b && b <= Math.Max(a, c);
        }

        private bool IsBoundaryConcavity(List<NotePosition> points, List<NotePosition> protectedPoints, int index, bool rightBoundary)
        {
            int desiredTurn = GetDesiredBoundaryTurnSign(protectedPoints, points[index].Tick, rightBoundary);
            if (desiredTurn == 0) return false;

            int actualTurn = GetBoundaryTurnSign(points[index - 1], points[index], points[index + 1], rightBoundary);
            return actualTurn != 0 && actualTurn != desiredTurn;
        }

        private int GetDesiredBoundaryTurnSign(List<NotePosition> protectedPoints, int tick, bool rightBoundary)
        {
            int segmentIndex = 0;
            while (segmentIndex < protectedPoints.Count - 2 && protectedPoints[segmentIndex + 1].Tick < tick)
            {
                segmentIndex++;
            }

            var signs = new List<int>();
            if (segmentIndex > 0)
            {
                signs.Add(GetBoundaryTurnSign(
                    protectedPoints[segmentIndex - 1],
                    protectedPoints[segmentIndex],
                    protectedPoints[segmentIndex + 1],
                    rightBoundary));
            }
            if (segmentIndex + 2 < protectedPoints.Count)
            {
                signs.Add(GetBoundaryTurnSign(
                    protectedPoints[segmentIndex],
                    protectedPoints[segmentIndex + 1],
                    protectedPoints[segmentIndex + 2],
                    rightBoundary));
            }

            var nonZeroSigns = signs.Where(p => p != 0).Distinct().ToList();
            return nonZeroSigns.Count == 1 ? nonZeroSigns[0] : 0;
        }

        private int GetBoundaryTurnSign(NotePosition a, NotePosition b, NotePosition c, bool rightBoundary)
        {
            double dt1 = b.Tick - a.Tick;
            double dt2 = c.Tick - b.Tick;
            if (dt1 <= 0.0 || dt2 <= 0.0) return 0;

            double slope1 = (GetBoundaryX(b, rightBoundary) - GetBoundaryX(a, rightBoundary)) / dt1;
            double slope2 = (GetBoundaryX(c, rightBoundary) - GetBoundaryX(b, rightBoundary)) / dt2;
            double diff = slope2 - slope1;
            const double Epsilon = 1e-9;
            if (Math.Abs(diff) < Epsilon) return 0;
            return diff > 0.0 ? 1 : -1;
        }

        private double GetBoundaryX(NotePosition position, bool rightBoundary)
        {
            return rightBoundary ? position.LaneIndex + position.Width : position.LaneIndex;
        }

        private double GetLocalBoundarySlope(List<FitSample> samples, int index, bool rightBoundary)
        {
            int prevIndex = Math.Max(0, index - 1);
            int nextIndex = Math.Min(samples.Count - 1, index + 1);
            double dt = samples[nextIndex].Tick - samples[prevIndex].Tick;
            if (dt <= 0.0) return 0.0;

            return (GetBoundaryX(samples[nextIndex], rightBoundary) - GetBoundaryX(samples[prevIndex], rightBoundary)) / dt;
        }

        private double GetLocalWidthSlope(List<FitSample> samples, int index)
        {
            int prevIndex = Math.Max(0, index - 1);
            int nextIndex = Math.Min(samples.Count - 1, index + 1);
            double dt = samples[nextIndex].Tick - samples[prevIndex].Tick;
            if (dt <= 0.0) return 0.0;

            return (samples[nextIndex].Width - samples[prevIndex].Width) / dt;
        }

        private double GetBoundaryX(FitSample sample, bool rightBoundary)
        {
            return rightBoundary ? sample.Lane + sample.Width : sample.Lane;
        }

        private StepTap CreateBakedFitStep(int laneIndex, int tick, int width, bool isVisible)
        {
            var step = new StepTap(this)
            {
                TickOffset = tick - StartTick,
                IsVisible = isVisible,
                IsCurve = false
            };
            step.SetPosition(laneIndex - StartLaneIndex, width - StartWidth);
            return step;
        }

        private static double[] CalculateShapePreservingSlopes(double[] x, double[] y)
        {
            int n = x.Length;
            var slopes = new double[n];
            if (n == 1) return slopes;

            var h = new double[n - 1];
            var delta = new double[n - 1];
            for (int i = 0; i < n - 1; i++)
            {
                h[i] = x[i + 1] - x[i];
                delta[i] = h[i] == 0.0 ? 0.0 : (y[i + 1] - y[i]) / h[i];
            }

            if (n == 2)
            {
                slopes[0] = delta[0];
                slopes[1] = delta[0];
                return slopes;
            }

            slopes[0] = CalculatePchipEndpointSlope(h[0], h[1], delta[0], delta[1]);
            slopes[n - 1] = CalculatePchipEndpointSlope(h[n - 2], h[n - 3], delta[n - 2], delta[n - 3]);

            for (int i = 1; i < n - 1; i++)
            {
                if (delta[i - 1] == 0.0 || delta[i] == 0.0 || Math.Sign(delta[i - 1]) != Math.Sign(delta[i]))
                {
                    slopes[i] = 0.0;
                    continue;
                }

                double w1 = 2.0 * h[i] + h[i - 1];
                double w2 = h[i] + 2.0 * h[i - 1];
                slopes[i] = (w1 + w2) / (w1 / delta[i - 1] + w2 / delta[i]);
            }

            return slopes;
        }

        private static double CalculatePchipEndpointSlope(double h0, double h1, double delta0, double delta1)
        {
            double slope = ((2.0 * h0 + h1) * delta0 - h0 * delta1) / (h0 + h1);
            if (Math.Sign(slope) != Math.Sign(delta0)) return 0.0;
            if (Math.Sign(delta0) != Math.Sign(delta1) && Math.Abs(slope) > Math.Abs(3.0 * delta0))
                return 3.0 * delta0;
            return slope;
        }

        private static double EvaluateCubicHermite(double y0, double y1, double slope0, double slope1, double h, double t)
        {
            double t2 = t * t;
            double t3 = t2 * t;
            return (2.0 * t3 - 3.0 * t2 + 1.0) * y0
                + (t3 - 2.0 * t2 + t) * h * slope0
                + (-2.0 * t3 + 3.0 * t2) * y1
                + (t3 - t2) * h * slope1;
        }
#endif

        #endregion

        #region 曲线烘焙（ched331 兼容）

        /// <summary>
        /// 用于计算 tick 量化的基础 tick 值。
        /// 默认值: TicksPerBeat * 4 / 384（与 ched331 兼容）。
        /// NoteView.SetScore 时会自动设置此值。
        /// </summary>
        public static int BaseTick { get; set; } = 5;

        /// <summary>
        /// 烘焙贝塞尔控制点，返回直线段 StepTap 列表。
        /// 
        /// 算法流程：
        /// - 对每个 IsCurve 控制点，找到其前后最近的非曲线端点（可见与否均可）作为边界
        /// - 以上述 3 点做二次贝塞尔插值（10001 点），固定 2 阶
        /// - 用 RemoveIllegalNotes 简化插值结果
        /// - 将简化后的中继点追加到列表
        /// - 删除所有 IsCurve 控制点
        /// </summary>
        public List<StepTap> BakeCurves()
        {
            var stepNotes = new List<StepTap>(this.StepNotes);
            var stepNotesOrdered = stepNotes.OrderBy(p => p.TickOffset).ToList();
            var curvePosList = stepNotesOrdered.Where(p => p.IsCurve).ToList();

            if (curvePosList.Any())
            {
                foreach (var curvePos in curvePosList)
                {
                    // 找到 curve 前后最近的非曲线端点（可见与否均可，分段控制）
                    StepTap prevAnchor = null;
                    foreach (var s in stepNotesOrdered)
                    {
                        if (s == curvePos) break;
                        if (!s.IsCurve)
                            prevAnchor = s;
                    }

                    StepTap nextAnchor = null;
                    bool foundCurve = false;
                    foreach (var s in stepNotesOrdered)
                    {
                        if (s == curvePos) { foundCurve = true; continue; }
                        if (foundCurve && !s.IsCurve)
                        {
                            nextAnchor = s;
                            break;
                        }
                    }

                    // 构建 3 点：前锚点（或 StartNote）, 控制点, 后锚点
                    var pointList = new List<Tuple<int, int>>();

                    int prevLane, prevTick, width;
                    if (prevAnchor != null)
                    {
                        prevLane = prevAnchor.LaneIndex;
                        prevTick = prevAnchor.Tick;
                        width = prevAnchor.Width;
                    }
                    else
                    {
                        prevLane = StartLaneIndex;
                        prevTick = StartTick;
                        width = StartWidth;
                    }
                    pointList.Add(Tuple.Create(prevLane, prevTick));

                    // 曲线控制点
                    pointList.Add(Tuple.Create(curvePos.LaneIndex, curvePos.Tick));

                    // 后锚点
                    if (nextAnchor != null)
                    {
                        pointList.Add(Tuple.Create(nextAnchor.LaneIndex, nextAnchor.Tick));
                    }
                    else
                    {
                        // 无后锚点时以自身为终点（产生退化曲线，会被 RemoveIllegalNotes 过滤）
                        pointList.Add(Tuple.Create(curvePos.LaneIndex, curvePos.Tick));
                    }

                    // 固定 2 阶贝塞尔插值
                    var bezierPoints = BezierUtils.CalculateQuadraticBezierPoints(pointList);
                    var resultPoints = RemoveIllegalNotes(bezierPoints, width);

                    // 追加中继点到 stepNotes
                    foreach (var rp in resultPoints)
                    {
                        if (rp.Tick != StartTick)
                        {
                            stepNotes.Add(new StepTap(this)
                            {
                                IsVisible = false,
                                LaneIndexOffset = rp.LaneIndex - StartLaneIndex,
                                TickOffset = rp.Tick - StartTick,
                                WidthChange = rp.Width - StartWidth
                            });
                        }
                    }
                }

                // 删除所有 IsCurve 控制点
                stepNotes.RemoveAll(p => p.IsCurve);
            }

            return stepNotes;
        }

        /// <summary>
        /// n 阶贝塞尔插值（de Casteljau 算法）。
        /// 接受任意数量的控制点 (lane, tick)，使用 de Casteljau 递推
        /// 在 t∈[0,1] 间采样 10001 个点。
        /// 
        /// 递推公式：
        ///   P[i]^(0) = controlPoint[i], i=0..n
        ///   P[i]^(k) = (1-t)·P[i]^(k-1) + t·P[i+1]^(k-1)
        ///   最终点 = P[0]^(n)
        /// </summary>
        private static List<Tuple<double, double>> CalculateNOrderBezierPoints(List<Tuple<int, int>> CoordinateList)
        {
            int n = CoordinateList.Count - 1;
            var resultList = new List<Tuple<double, double>>();

            for (double i = 0.0; i < 10001.0; i += 1.0)
            {
                double t = i / 10000.0;

                // 构建初始控制点（double 精度）
                var points = new List<Tuple<double, double>>();
                foreach (var coord in CoordinateList)
                {
                    points.Add(Tuple.Create((double)coord.Item1, (double)coord.Item2));
                }

                // de Casteljau 递推
                for (int k = 1; k <= n; k++)
                {
                    var nextPoints = new List<Tuple<double, double>>();
                    for (int j = 0; j < points.Count - 1; j++)
                    {
                        double x = (1.0 - t) * points[j].Item1 + t * points[j + 1].Item1;
                        double y = (1.0 - t) * points[j].Item2 + t * points[j + 1].Item2;
                        nextPoints.Add(Tuple.Create(x, y));
                    }
                    points = nextPoints;
                }

                resultList.Add(points[0]);
            }

            return resultList;
        }

        /// <summary>
        /// 简化贝塞尔插值点（ched331 RemoveIllegalNotes 兼容，无宽度过滤版本）。
        /// 
        /// 核心规则：
        /// - Tick：量化到 BaseTick 粒度
        /// - 换道（laneIndex 变化）：无条件保留
        /// - 没换道：tick 间隔 ≥ TickThreshold 才保留
        /// - 跳过起点/终点附近的点、重复 tick
        /// </summary>
        /// <param name="resultList">二次贝塞尔插值点列表</param>
        /// <param name="startWidth">当前处理的宽度</param>
        /// <returns>简化后的点列表</returns>
        private List<NotePosition> RemoveIllegalNotes(List<Tuple<double, double>> resultList, int startWidth)
        {
            const int TickThreshold = 40;

            int LastTick = (int)resultList[resultList.Count - 1].Item2;
            int FirstTick = (int)resultList[0].Item2;
            var tickSet = new HashSet<int>();
            var resList = new List<NotePosition>();

            double prevLaneIndex = 0.0;
            int prevTick = 0;

            foreach (var tuple in resultList.Take(resultList.Count - 1).Skip(1))
            {
                int width = startWidth;
                double laneIndex = Math.Round(tuple.Item1, 2);
                int tick = (int)Math.Round(tuple.Item2 / (double)BaseTick) * BaseTick;

                // 边界钳制：laneIndex < LaneMin 则左移 + 收缩宽度
                if (laneIndex < Constants.LaneMin)
                {
                    int newWidth = (int)laneIndex + startWidth;
                    if (newWidth < 1) continue;
                    width = newWidth;
                    laneIndex = Constants.LaneMin;
                }
                // 右边界钳制
                if (laneIndex + width > Constants.LaneMaxExclusive)
                {
                    int newWidth = Constants.LaneMaxExclusive - (int)laneIndex;
                    if (newWidth < 1) continue;
                    width = newWidth;
                }

                // 核心简化条件
                bool keep = laneIndex >= Constants.LaneMin && laneIndex <= Constants.LaneMaxExclusive
                    && laneIndex == Math.Floor(laneIndex) // 整数 lane
                    && !tickSet.Contains(tick)
                    && tick != 0
                    && LastTick - tick > TickThreshold
                    && tick > FirstTick
                    && (laneIndex != prevLaneIndex || tick >= prevTick + TickThreshold);

                if (keep)
                {
                    tickSet.Add(tick);
                    prevLaneIndex = laneIndex;
                    prevTick = tick;
                    resList.Add(new NotePosition
                    {
                        Tick = tick,
                        LaneIndex = (int)laneIndex,
                        Width = width
                    });
                }
            }

            return resList;
        }

        #endregion

        #region 内部类型

        private const int FitCurveSampleCount = 10000;
        private const double SlopeTriggeredGridTolerance = 0.35;
        private const double SlopeTriggeredSlopeThreshold = 1.0 / 180.0;

        private class FitPoint
        {
            public double Lane { get; }
            public double Tick { get; }
            public double Width { get; }

            public FitPoint(double lane, double tick, double width)
            {
                Lane = lane;
                Tick = tick;
                Width = width;
            }
        }

        private class FitSample
        {
            public double Lane { get; }
            public double Tick { get; }
            public double Width { get; }

            public FitSample(double lane, double tick, double width)
            {
                Lane = lane;
                Tick = tick;
                Width = width;
            }
        }

        /// <summary>
        /// 简化后的中继点位置信息。
        /// </summary>
        private class NotePosition
        {
            public int Tick { get; set; }
            public int LaneIndex { get; set; }
            public int Width { get; set; }
            public bool IsVisible { get; set; }
            public bool IsProtected { get; set; }
            public bool IsSlopeTriggered { get; set; }
        }

        [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
        public abstract class TapBase : LongNoteTapBase
        {
            [Newtonsoft.Json.JsonProperty]
            private Slide parentNote;

            /// <summary>
            /// 获取父级 Slide 音符。
            /// </summary>
            public Slide ParentNote { get { return parentNote; } }

            public TapBase(Slide parent)
            {
                parentNote = parent;
            }

            /// <summary>
            /// 反序列化用无参构造器。
            /// </summary>
            protected TapBase()
            {
            }
        }

        /// <summary>
        /// 表示 Slide 的起始点。
        /// </summary>
        public class StartTap : TapBase
        {
            public override bool IsTap { get { return true; } }

            public override int Tick { get { return ParentNote.StartTick; } }

            public override int LaneIndex { get { return ParentNote.StartLaneIndex; } }

            public override int Width { get { return ParentNote.StartWidth; } }

            public StartTap(Slide parent) : base(parent)
            {
            }
        }

        /// <summary>
        /// 表示 Slide 路径上的一个台阶点。
        /// 可以是可视锚点、曲线控制点或插值生成的中继点。
        /// </summary>
        [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
        public class StepTap : TapBase
        {
            [Newtonsoft.Json.JsonProperty]
            private int laneIndexOffset;
            [Newtonsoft.Json.JsonProperty]
            private int widthChange;
            [Newtonsoft.Json.JsonProperty]
            private int tickOffset = 1;
            [Newtonsoft.Json.JsonProperty]
            private bool isVisible = true;
            [Newtonsoft.Json.JsonProperty]
            private bool isCurve;

            /// <summary>
            /// 获取或设置相对于起始音符的 tick 偏移量（必须为正数）。
            /// </summary>
            public int TickOffset
            {
                get { return tickOffset; }
                set
                {
                    if (value <= 0) throw new ArgumentOutOfRangeException("value", "value must be positive.");
                    tickOffset = value;
                }
            }

            /// <summary>
            /// 获取或设置此中继点是否可见。
            /// </summary>
            public bool IsVisible
            {
                get { return isVisible; }
                set { isVisible = value; }
            }

            /// <summary>
            /// 获取或设置此点是否为贝塞尔曲线的控制点。
            /// </summary>
            public bool IsCurve
            {
                get { return isCurve; }
                set { isCurve = value; }
            }

            /// <summary>
            /// 获取表示此点类型的字符串。
            /// </summary>
            public string Notetype
            {
                get { return IsCurve ? "SlideCurve" : "Slide"; }
            }

            public override bool IsTap { get { return false; } }

            public override int Tick { get { return ParentNote.StartTick + TickOffset; } }

            public override int LaneIndex { get { return ParentNote.StartLaneIndex + LaneIndexOffset; } }

            /// <summary>
            /// 获取或设置轨道索引偏移量。
            /// </summary>
            public int LaneIndexOffset
            {
                get { return laneIndexOffset; }
                set
                {
                    CheckPosition(value, widthChange);
                    laneIndexOffset = value;
                }
            }

            /// <summary>
            /// 获取或设置宽度变化量。
            /// </summary>
            public int WidthChange
            {
                get { return widthChange; }
                set
                {
                    CheckPosition(laneIndexOffset, value);
                    widthChange = value;
                }
            }

            public override int Width { get { return ParentNote.StartWidth + WidthChange; } }

            public StepTap(Slide parent) : base(parent)
            {
            }

            /// <summary>
            /// 反序列化用无参构造器。
            /// 反序列化期间 parentNote 尚未设置，CheckPosition 会跳过验证。
            /// </summary>
            private StepTap()
            {
            }

            /// <summary>
            /// 设置轨道偏移和宽度变化。
            /// </summary>
            /// <param name="laneIndexOffset">轨道索引偏移量。</param>
            /// <param name="widthChange">宽度变化量。</param>
            public void SetPosition(int laneIndexOffset, int widthChange)
            {
                CheckPosition(laneIndexOffset, widthChange);
                this.laneIndexOffset = laneIndexOffset;
                this.widthChange = widthChange;
            }

            /// <summary>
            /// 验证位置参数是否合法。
            /// IsCurve 控制点允许超出轨道范围（贝塞尔曲线的"拉伸"效果需要），
            /// 但宽度仍须 >= 1。
            /// 反序列化期间如果 ParentNote 为 null，跳过验证。
            /// </summary>
            protected void CheckPosition(int laneIndexOffset, int widthChange)
            {
                // 反序列化时 ParentNote 尚未设置，跳过验证
                if (ParentNote == null) return;

                int laneIndex = ParentNote.StartNote.LaneIndex + laneIndexOffset;

                // IsCurve 控制点允许超出轨道范围（贝塞尔曲线的"拉伸"效果需要）
                if (!IsCurve)
                {
                    if (laneIndex < Constants.LaneMin || laneIndex + (ParentNote.StartWidth + widthChange) > Constants.LaneMaxExclusive)
                        throw new ArgumentOutOfRangeException("laneIndexOffset", "Invalid lane index offset.");

                    int actualWidth = widthChange + ParentNote.StartWidth;
                    if (actualWidth < 1 || laneIndex + actualWidth > Constants.LaneMaxExclusive)
                        throw new ArgumentOutOfRangeException("widthChange", "Invalid width change value.");
                }
                else
                {
                    // 仅保证宽度至少为 1
                    int actualWidth = widthChange + ParentNote.StartWidth;
                    if (actualWidth < 1)
                        throw new ArgumentOutOfRangeException("widthChange", "Invalid width change value.");
                }
            }
        }

        #endregion
    }
}
