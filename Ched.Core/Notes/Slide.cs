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
        Field = 1,
        /// <summary>
        /// 激光 Slide（BMS/BMN/BME）：渲染为半透明紫色光束，没有可绑定的线。
        /// 各点宽度对应 widthID，见 <see cref="BeamWidths"/>。
        /// <see cref="Slide.BeamShootOffset"/> 不为 0 的即倾斜激光（OBS/OBN/OBE）。
        /// </summary>
        Beam = 2,
        /// <summary>
        /// 彩色线（CLS）：Slide 的水平中心就是这条线，宽度只是编辑时的抓取范围。没有可绑定的线（不能放 CHIP / LONG）。
        /// 颜色见 <see cref="Slide.ColorfulColorId"/>（预设 20 色）或 <see cref="Slide.ColorfulCustomColor"/>（自定义颜色，导出时拆成 R / G / B 三条线）。
        /// </summary>
        Colorful = 3
    }

    /// <summary>
    /// 激光的宽度档位（widthID 1〜5）。OGKR 的 widthJudge / widthDraw 以 XUnit 计，为 Ched 宽度的 2 倍：
    /// <code>
    /// widthID  widthJudge  widthDraw  Ched 宽度
    /// 1        4           2          2
    /// 2        6           3          3
    /// 3        8           4          4
    /// 4        16          12         8
    /// 5        24          20         12
    /// </code>
    /// Slide 各点的宽度即 widthJudge / 2；不在表中的宽度导出时取最接近的档位。
    /// </summary>
    public static class BeamWidths
    {
        private static readonly int[] JudgeWidths = { 4, 6, 8, 16, 24 };
        private static readonly int[] DrawWidths = { 2, 3, 4, 12, 20 };

        /// <summary>widthID 1〜5 对应的 Ched 宽度（widthJudge / 2）。</summary>
        public static readonly int[] LaneWidths = { 2, 3, 4, 8, 12 };

        /// <summary>新建激光的默认宽度（widthID 1）。</summary>
        public const int DefaultWidth = 2;

        public static bool IsValidWidth(int width)
        {
            return Array.IndexOf(LaneWidths, width) >= 0;
        }

        /// <summary>最接近 width（Ched 宽度，可为插值得到的小数）的 widthID（1〜5）。</summary>
        public static int NearestWidthId(float width)
        {
            width = Math.Abs(width);
            int best = 0;
            for (int i = 1; i < LaneWidths.Length; i++)
                if (Math.Abs(LaneWidths[i] - width) < Math.Abs(LaneWidths[best] - width)) best = i;
            return best + 1;
        }

        /// <summary>最接近 width 的合法 Ched 宽度。</summary>
        public static int NearestWidth(int width)
        {
            return LaneWidths[NearestWidthId(width) - 1];
        }

        /// <summary>widthDraw / widthJudge：渲染时光束核心占判定宽度的比例。</summary>
        public static float DrawRatio(float width)
        {
            int index = NearestWidthId(width) - 1;
            return DrawWidths[index] / (float)JudgeWidths[index];
        }
    }

    /// <summary>
    /// 普通 Slide 缺少的颜色线。缺少的线不渲染、不导出，也不能放置 CHIP / LONG。
    /// 场地 Slide 借用 Red / Blue 表示缺少左墙 / 右墙（红线在左缘、蓝线在右缘，镜像时同样互换）。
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

        /// <summary>场地 Slide 可选的缺少墙：无 / 左墙（Red）/ 右墙（Blue）。</summary>
        public static readonly SlideMissingColor[] FieldValues =
        {
            SlideMissingColor.None, SlideMissingColor.Red, SlideMissingColor.Blue
        };

        /// <summary>场地 Slide 缺少墙的显示名。</summary>
        public static string WallDisplayName(SlideMissingColor missing)
        {
            switch (missing)
            {
                case SlideMissingColor.None: return "None";
                case SlideMissingColor.Red: return "左墙";
                case SlideMissingColor.Blue: return "右墙";
                default: return DisplayName(missing);
            }
        }

        /// <summary>
        /// kind（Red/Green/Blue）是否为缺少的颜色。场地 Slide 的左墙（LeftSide）按 Red、右墙（RightSide）按 Blue 判断。
        /// </summary>
        public static bool Lacks(SlideMissingColor missing, LineKind kind)
        {
            switch (kind)
            {
                case LineKind.Red:
                case LineKind.LeftSide:
                    return missing == SlideMissingColor.Red || missing == SlideMissingColor.RedGreen || missing == SlideMissingColor.RedBlue;
                case LineKind.Green:
                    return missing == SlideMissingColor.Green || missing == SlideMissingColor.RedGreen || missing == SlideMissingColor.GreenBlue;
                case LineKind.Blue:
                case LineKind.RightSide:
                    return missing == SlideMissingColor.Blue || missing == SlideMissingColor.RedBlue || missing == SlideMissingColor.GreenBlue;
                default:
                    return false;
            }
        }

        /// <summary>左右镜像后的缺色：红(左缘)↔蓝(右缘)互换，绿不变。</summary>
        public static SlideMissingColor Mirror(SlideMissingColor missing)
        {
            switch (missing)
            {
                case SlideMissingColor.Red: return SlideMissingColor.Blue;
                case SlideMissingColor.Blue: return SlideMissingColor.Red;
                case SlideMissingColor.RedGreen: return SlideMissingColor.GreenBlue;
                case SlideMissingColor.GreenBlue: return SlideMissingColor.RedGreen;
                default: return missing;
            }
        }
    }

    /// <summary>
    /// Slide 台阶点的曲线类型。None 为普通台阶点，其余为曲线控制点（手柄）。
    /// </summary>
    public enum SlideCurveType
    {
        /// <summary>普通台阶点（锚点 / 中继点）。</summary>
        None = 0,
        /// <summary>二次贝塞尔控制点。</summary>
        Curve = 1,
        /// <summary>先按 Curve 烘焙，再以轨道中心为轴左右对称（同 LeftMirrorNormalizer）。</summary>
        Symmetry = 2,
        /// <summary>整条 Slide 烘焙为两条交叉编织的 zigzag Slide。</summary>
        Fit = 3,
        /// <summary>函数曲线（暂未实现，按 Curve 处理）。</summary>
        Function = 4,
        /// <summary>
        /// 单边曲线（棕色）：只有一条边按贝塞尔曲线烘焙，另一条边在前后锚点间走直线。
        /// 手柄 LaneIndexOffset &gt; 0 弯曲右边界，&lt; 0 弯曲左边界，== 0 按 Curve 处理。
        /// </summary>
        Edge = 5
    }

    public static class SlideCurveTypes
    {
        /// <summary>单击曲线手柄时的切换顺序：Curve → Symmetry → Fit → Edge → Function → Curve。</summary>
        public static SlideCurveType Next(SlideCurveType type)
        {
            switch (type)
            {
                case SlideCurveType.Curve: return SlideCurveType.Symmetry;
                case SlideCurveType.Symmetry: return SlideCurveType.Fit;
                case SlideCurveType.Fit: return SlideCurveType.Edge;
                case SlideCurveType.Edge: return SlideCurveType.Function;
                default: return SlideCurveType.Curve;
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
        private string centerlineColorName;
        [Newtonsoft.Json.JsonProperty]
        private SlideVariant variant;
        [Newtonsoft.Json.JsonProperty]
        private SlideMissingColor missingColor;
        // 曾以 int? 保存（null = 普通激光），读到 null 时忽略、保持 0
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        private int beamShootOffset;
        [Newtonsoft.Json.JsonProperty]
        private List<ExSideSpan> exSideLeftRanges = new List<ExSideSpan>();
        [Newtonsoft.Json.JsonProperty]
        private List<ExSideSpan> exSideRightRanges = new List<ExSideSpan>();
        [Newtonsoft.Json.JsonProperty]
        private int colorfulColorId;
        [Newtonsoft.Json.JsonProperty]
        private int colorfulBrightness = Ongeki.OngekiColors.DefaultBrightness;
        [Newtonsoft.Json.JsonProperty]
        private int colorfulCustomArgb = Color.White.ToArgb();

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
        /// 是否启用双 Slide zigzag 编织生成（任一台阶点为 Fit 手柄）。
        /// 为 true 时，编辑器以当前 Slide 为模板预览；烘焙时将其替换为两条交叉编织的 Slide。
        /// </summary>
        public bool IsFit
        {
            get { return StepNotes.Any(p => p.CurveType == SlideCurveType.Fit); }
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

        /// <summary>是否为场地 Slide（有左右墙、可标记 exside）。</summary>
        public bool IsField
        {
            get { return Variant == SlideVariant.Field; }
        }

        /// <summary>是否为激光。激光没有可绑定的线，也不导出为轨道。</summary>
        public bool IsBeam
        {
            get { return Variant == SlideVariant.Beam; }
        }

        /// <summary>
        /// 获取或设置激光的发射位置偏移 shootPosXUnitOffset（OGKR XUnit，Ched 宽度的 2 倍）：
        /// 以起点的水平中心为基准偏移这么多 XUnit 作为固定发射位置。
        /// 0 为普通激光（BMS），不为 0 即倾斜激光（OBS）。仅对 Beam 有效。
        /// </summary>
        public int BeamShootOffset
        {
            get { return beamShootOffset; }
            set { beamShootOffset = value; }
        }

        /// <summary>是否为彩色线。彩色线没有可绑定的线，单独导出为 CLS。</summary>
        public bool IsColorful
        {
            get { return Variant == SlideVariant.Colorful; }
        }

        /// <summary>
        /// 彩色线的颜色 ID（OngekiColors 的 0〜19），<see cref="Ongeki.OngekiColors.CustomColorId"/> 为自定义颜色。仅对 Colorful 有效。
        /// </summary>
        public int ColorfulColorId
        {
            get { return colorfulColorId; }
            set { colorfulColorId = value == Ongeki.OngekiColors.CustomColorId || (value >= 0 && value < Ongeki.OngekiColors.Count) ? value : 0; }
        }

        /// <summary>预设颜色彩色线的亮度（CLS 的 brightness 列，−3〜3）。自定义颜色的亮度由颜色分量决定，不使用此值。</summary>
        public int ColorfulBrightness
        {
            get { return colorfulBrightness; }
            set { colorfulBrightness = Ongeki.OngekiColors.ClampBrightness(value); }
        }

        /// <summary>自定义颜色（<see cref="ColorfulColorId"/> 为 CustomColorId 时使用）。不透明。</summary>
        public Color ColorfulCustomColor
        {
            get { return Color.FromArgb(255, Color.FromArgb(colorfulCustomArgb)); }
            set { colorfulCustomArgb = Color.FromArgb(255, value).ToArgb(); }
        }

        /// <summary>彩色线是否为自定义颜色。</summary>
        public bool IsColorfulCustom
        {
            get { return colorfulColorId == Ongeki.OngekiColors.CustomColorId; }
        }

        /// <summary>编辑器里显示的彩色线颜色：预设色或自定义颜色本身。</summary>
        public Color ColorfulDisplayColor
        {
            get { return IsColorfulCustom ? ColorfulCustomColor : Ongeki.OngekiColors.GetColor(colorfulColorId); }
        }

        /// <summary>彩色线导出的 CLS 线（colorId, brightness），见 <see cref="Ongeki.OngekiColors.GetExportLanes"/>。</summary>
        public List<Tuple<int, int>> GetColorfulExportLanes()
        {
            return Ongeki.OngekiColors.GetExportLanes(colorfulColorId, colorfulBrightness, ColorfulCustomColor);
        }

        /// <summary>
        /// Slide 的水平中心在 tick 处的位置（不论变体与缺色；彩色线就是这条线）。曲线 Slide 沿烘焙后的曲线。
        /// </summary>
        public bool TryGetCenterPosition(int tick, out float position)
        {
            position = 0;
            float lane, width;
            if (!LineHostHelper.Interpolate(GetLineGeometry(), tick, out lane, out width)) return false;
            position = lane + width / 2f;
            return true;
        }

        /// <summary>只有一侧墙的场地 Slide（缺少左墙或右墙）：没有场地腹部，只是一面单独的墙。</summary>
        public bool IsSingleWall
        {
            get { return IsField && (SlideMissingColors.Lacks(MissingColor, LineKind.LeftSide) || SlideMissingColors.Lacks(MissingColor, LineKind.RightSide)); }
        }

        /// <summary>
        /// 此 Slide 是否具有 kind 这条线。场地 Slide 只有左右墙（缺少的墙除外），激光、彩色线没有可绑定的线，普通 Slide 为红绿蓝中未缺少的线。
        /// </summary>
        public bool HasLine(LineKind kind)
        {
            if (IsBeam || IsColorful) return false;
            if (IsField) return (kind == LineKind.LeftSide || kind == LineKind.RightSide) && !SlideMissingColors.Lacks(MissingColor, kind);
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
        /// 旧格式的 exside 区间是绝对 tick，同时换算成相对起点的偏移。
        /// </summary>
        [System.Runtime.Serialization.OnDeserialized]
        private void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
        {
            centerlineColorName = NormalizeCenterlineColorName(centerlineColorName);
            foreach (var span in exSideLeftRanges.Concat(exSideRightRanges)) span.ResolveLegacy(StartTick);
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

        /// <summary>
        /// 线的几何（起点 + 台阶点，按 tick 升序）。有曲线控制点（Fit 除外）时用烘焙后的折线（<see cref="GetBakedSteps"/>），
        /// 与编辑器预览、Ongeki 检查的烘焙、导出完全一致，烘焙前后绑定音符的位置不变。
        /// </summary>
        private List<Tuple<int, float, float>> GetLineGeometry()
        {
            var points = new List<Tuple<int, float, float>> { Tuple.Create(StartTick, (float)StartLaneIndex, (float)StartWidth) };
            IEnumerable<StepTap> steps = HasCurveHandles && !IsFit ? (IEnumerable<StepTap>)GetBakedSteps() : StepNotes.OrderBy(p => p.TickOffset);
            points.AddRange(steps.Select(p => Tuple.Create(p.Tick, (float)p.LaneIndex, (float)p.Width)));
            return points;
        }

        /// <summary>
        /// 普通 Slide 的线为 红(左缘)/绿(中心)/蓝(右缘)（缺少的颜色除外），场地 Slide 的线为左右边界。
        /// 曲线 Slide 的线沿烘焙后的曲线。
        /// </summary>
        public bool TryGetLinePosition(LineKind kind, int ordinal, int tick, out float position)
        {
            position = 0;
            if (ordinal != 0) return false;
            // Fit 的 Slide 烘焙时会被替换成两条新 Slide，不能绑定音符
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

        /// <summary>
        /// EX 工具切换 exside 时的分段点：起点与全部非曲线台阶点（可见与否均可）。
        /// 曲线 Slide 的 <see cref="GetLineBreakTicks"/> 是烘焙后的密集折线点，不适合作为分段。
        /// </summary>
        public IEnumerable<int> GetExSideSegmentTicks()
        {
            return new[] { StartTick }.Concat(StepNotes.Where(p => !p.IsCurve).Select(p => p.Tick)).Distinct().OrderBy(p => p);
        }

        /// <summary>Fit 的 Slide 不能作为绑定宿主（烘焙时被替换成两条新 Slide）。其他曲线 Slide 沿烘焙后的曲线绑定。</summary>
        public bool IsBindingDisabled
        {
            get { return IsFit; }
        }

        /// <summary>是否有曲线控制点（含 Fit）。</summary>
        public bool HasCurveHandles
        {
            get { return StepNotes.Any(p => p.IsCurve); }
        }

        #endregion

        #region 曲线烘焙缓存

        private List<StepTap> bakedSteps;
        private long bakedStepsSignature;

        /// <summary>
        /// <see cref="BakeCurves"/> 的结果（按 TickOffset 升序），以起点与全部台阶点的签名缓存。
        /// 编辑器预览、绑定音符的位置都用它。列表里的 StepTap 只用来读取，不要修改或加入 StepNotes。
        /// </summary>
        public IReadOnlyList<StepTap> GetBakedSteps()
        {
            long signature = GetCurveSignature();
            if (bakedSteps == null || bakedStepsSignature != signature)
            {
                bakedSteps = BakeCurves().OrderBy(p => p.TickOffset).ToList();
                bakedStepsSignature = signature;
            }
            return bakedSteps;
        }

        private long GetCurveSignature()
        {
            unchecked
            {
                long h = 17;
                h = h * 31 + StartTick;
                h = h * 31 + StartLaneIndex;
                h = h * 31 + StartWidth;
                h = h * 31 + BaseTick;
                foreach (var s in StepNotes)
                {
                    h = h * 31 + s.TickOffset;
                    h = h * 31 + s.LaneIndexOffset;
                    h = h * 31 + s.WidthChange;
                    h = h * 31 + (int)s.CurveType;
                    h = h * 31 + (s.IsVisible ? 1 : 0);
                }
                return h;
            }
        }

        #endregion

        #region EXSIDE (IExSideHost)

        /// <summary>
        /// 指定墙(LeftSide/RightSide)上标记为 exside 的区间（绝对 tick）。
        /// 列表在每种变体上都存在，但只有场地 Slide 会被当作 exside 宿主。
        /// </summary>
        public IReadOnlyList<ExSideRange> GetExSideRanges(LineKind side)
        {
            if (side == LineKind.LeftSide) return ExSideHelper.ToRanges(exSideLeftRanges, StartTick);
            if (side == LineKind.RightSide) return ExSideHelper.ToRanges(exSideRightRanges, StartTick);
            return Array.Empty<ExSideRange>();
        }

        public void SetExSideRanges(LineKind side, IEnumerable<ExSideRange> ranges)
        {
            if (side == LineKind.LeftSide) exSideLeftRanges = ExSideHelper.ToSpans(ranges, StartTick);
            else if (side == LineKind.RightSide) exSideRightRanges = ExSideHelper.ToSpans(ranges, StartTick);
        }

        /// <summary>切换 [startTick, endTick] 区间的 exside 状态。</summary>
        public void ToggleExSide(LineKind side, int startTick, int endTick)
        {
            SetExSideRanges(side, ExSideHelper.Toggle(GetExSideRanges(side), startTick, endTick));
        }

        #endregion

        #region 位置验证

        /// <summary>
        /// 验证起始轨道位置和宽度是否合法。
        /// </summary>
        /// <param name="startLaneIndex">起始轨道编号。</param>
        /// <param name="startWidth">起始轨道宽度。</param>
        /// <exception cref="ArgumentOutOfRangeException">位置或宽度超出有效范围时抛出。</exception>
        protected void CheckPosition(int startLaneIndex, int startWidth)
        {
            if (startWidth < 1)
                throw new ArgumentOutOfRangeException("startWidth", "Invalid note width.");
            if (!IsValidPosition(startLaneIndex, startWidth))
                throw new ArgumentOutOfRangeException("startLaneIndex", "Invalid lane index.");
        }

        /// <summary>
        /// 起点放在 (startLaneIndex, startWidth) 时，起点与各非曲线 StepTap 是否都在轨道范围内。
        /// 起点宽度须 >= 1；StepTap 宽度可为 0 或负数（右端在左端左侧），只要求两端都在范围内。
        /// </summary>
        public bool IsValidPosition(int startLaneIndex, int startWidth)
        {
            if (startWidth < 1) return false;
            if (startLaneIndex < Constants.LaneMin || startLaneIndex + startWidth > Constants.LaneMaxExclusive) return false;
            return StepNotes.Where(p => !p.IsCurve).All(p => StepTap.IsWithinLanes(startLaneIndex + p.LaneIndexOffset, startWidth + p.WidthChange));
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
        /// 左右镜像此 Slide。红线始终在左缘、蓝线始终在右缘，所以几何翻转后原来的蓝线落在红线的位置：
        /// 缺色红↔蓝互换，左右墙上的 exside 区间也互换，使结果是完整的镜像（绑在线上的音符由调用方换线）。
        /// </summary>
        public void Flip()
        {
            startLaneIndex = Constants.LanesCount - startLaneIndex - startWidth;
            foreach (var step in StepNotes)
            {
                step.LaneIndexOffset = -step.LaneIndexOffset - step.WidthChange;
            }
            beamShootOffset = -beamShootOffset;
            missingColor = SlideMissingColors.Mirror(missingColor);
            var left = exSideLeftRanges;
            exSideLeftRanges = exSideRightRanges;
            exSideRightRanges = left;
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

        #region Fit: zigzag weaving

        private const int FitZigzagSplitTick = 5;
        private const int FitZigzagInterval = 60;

        /// <summary>
        /// 将 Fit Slide 烘焙为两条交叉编织的 Slide。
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
            // exside 的作用时间（tick）等属性原样带到两条新生成的 Slide 上
            var strand = CloneWithoutSteps();

            int splitTick = Math.Min(FitZigzagSplitTick, duration);
            strand.AddStep(
                splitTick,
                StartLaneIndex + GetFitZigzagLaneOffset(splitTick, weaveSpan, mirrored),
                strandWidth,
                splitTick == duration && endVisible);

            for (int tick = FitZigzagInterval; tick < duration; tick += FitZigzagInterval)
            {
                strand.AddStep(
                    tick,
                    StartLaneIndex + GetFitZigzagLaneOffset(tick, weaveSpan, mirrored),
                    strandWidth,
                    false);
            }

            if (duration != splitTick)
            {
                strand.AddStep(
                    duration,
                    StartLaneIndex + GetFitZigzagLaneOffset(duration, weaveSpan, mirrored),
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

        #endregion

        #region 复制

        /// <summary>
        /// 复制起点位置与全部属性（EX 起点、中线色、变体、缺色、激光偏移、彩色线颜色、exside 区间），不含台阶点。
        /// 绑定在线上的音符不随之复制。
        /// </summary>
        public Slide CloneWithoutSteps()
        {
            var copy = new Slide
            {
                StartTick = StartTick,
                IsExStart = IsExStart,
                CenterlineColorName = CenterlineColorName,
                Variant = Variant,
                MissingColor = MissingColor,
                BeamShootOffset = BeamShootOffset,
                colorfulColorId = colorfulColorId,
                colorfulBrightness = colorfulBrightness,
                colorfulCustomArgb = colorfulCustomArgb,
                exSideLeftRanges = ExSideHelper.Clone(exSideLeftRanges),
                exSideRightRanges = ExSideHelper.Clone(exSideRightRanges)
            };
            copy.SetPosition(StartLaneIndex, StartWidth);
            return copy;
        }

        /// <summary>
        /// 深拷贝此 Slide（含台阶点的可见性与曲线类型）。绑定在线上的音符不随之复制。
        /// </summary>
        public Slide Clone()
        {
            var copy = CloneWithoutSteps();
            foreach (var step in StepNotes)
            {
                copy.AddStep(step.TickOffset, step.LaneIndex, step.Width, step.IsVisible, step.CurveType);
            }
            return copy;
        }

        /// <summary>
        /// 以绝对位置 (laneIndex, width) 追加一个台阶点。
        /// 先设曲线类型再设位置，超出轨道范围的曲线控制点才能通过校验。
        /// </summary>
        public StepTap AddStep(int tickOffset, int laneIndex, int width, bool isVisible, SlideCurveType curveType = SlideCurveType.None)
        {
            var step = new StepTap(this)
            {
                CurveType = curveType,
                TickOffset = tickOffset,
                IsVisible = isVisible
            };
            step.SetPosition(laneIndex - StartLaneIndex, width - StartWidth);
            StepNotes.Add(step);
            return step;
        }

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
        /// - 将简化后的中继点追加到列表；Symmetry 控制点的中继点再以轨道中心为轴左右对称
        ///   （同 LeftMirrorNormalizer：宽度 = 2 × (中心 − lane)）
        /// - Edge 控制点：只烘焙一条边（手柄 LaneIndexOffset &gt; 0 为右边，&lt; 0 为左边），另一条边在前后锚点间走直线
        /// - 删除所有 IsCurve 控制点
        /// Function 暂按 Curve 处理；Fit Slide 由 BakeFitZigzag 处理，不经过这里。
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
                    List<NotePosition> resultPoints;
                    if (curvePos.CurveType == SlideCurveType.Edge && curvePos.LaneIndexOffset != 0 && nextAnchor != null)
                    {
                        // 单边曲线：控制点取被弯曲那条边的位置
                        bool rightSide = curvePos.LaneIndexOffset > 0;
                        int prevWidth = prevAnchor != null ? prevAnchor.Width : StartWidth;
                        var edgePoints = new List<Tuple<int, int>>
                        {
                            Tuple.Create(prevLane + (rightSide ? prevWidth : 0), prevTick),
                            Tuple.Create(curvePos.LaneIndex + (rightSide ? curvePos.Width : 0), curvePos.Tick),
                            Tuple.Create(nextAnchor.LaneIndex + (rightSide ? nextAnchor.Width : 0), nextAnchor.Tick)
                        };
                        var edgeBezier = BezierUtils.CalculateQuadraticBezierPoints(edgePoints);
                        resultPoints = RemoveIllegalEdgePoints(edgeBezier, rightSide,
                            prevLane, prevWidth, prevTick, nextAnchor.LaneIndex, nextAnchor.Width, nextAnchor.Tick);
                    }
                    else
                    {
                        var bezierPoints = BezierUtils.CalculateQuadraticBezierPoints(pointList);
                        resultPoints = RemoveIllegalNotes(bezierPoints, width);
                    }

                    // 追加中继点到 stepNotes
                    bool isSymmetry = curvePos.CurveType == SlideCurveType.Symmetry;
                    foreach (var rp in resultPoints)
                    {
                        if (rp.Tick != StartTick)
                        {
                            // 右端 = 2 × 中心 − lane，lane 在轨道范围内时右端也在范围内（宽度可为 0 或负数）
                            int pointWidth = isSymmetry ? 2 * (Constants.LanesCount / 2 - rp.LaneIndex) : rp.Width;
                            // 烘焙在绘制中调用，越界的插值点直接丢弃，不能抛异常
                            if (!StepTap.IsWithinLanes(rp.LaneIndex, pointWidth)) continue;
                            var step = new StepTap(this)
                            {
                                IsVisible = false,
                                TickOffset = rp.Tick - StartTick
                            };
                            step.SetPosition(rp.LaneIndex - StartLaneIndex, pointWidth - StartWidth);
                            stepNotes.Add(step);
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

                // 整数 lane 与换道判断都用钳制前的曲线位置：钳制后 laneIndex 恒为边界值，
                // 非整数点会混进来、换道也检测不到，未被钳制的那条边就成了阶梯状
                double curveLane = laneIndex;
                if (curveLane != Math.Floor(curveLane)) continue;

                if (startWidth >= 0)
                {
                    // 边界钳制：laneIndex < LaneMin 则左移 + 收缩宽度（右端不动）
                    if (laneIndex < Constants.LaneMin)
                    {
                        int newWidth = (int)laneIndex + startWidth - Constants.LaneMin;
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
                }
                else
                {
                    // 负宽度：laneIndex 是右端，laneIndex + width 是左端，镜像处理
                    if (laneIndex > Constants.LaneMaxExclusive)
                    {
                        int newWidth = (int)laneIndex + startWidth - Constants.LaneMaxExclusive;
                        if (newWidth > -1) continue;
                        width = newWidth;
                        laneIndex = Constants.LaneMaxExclusive;
                    }
                    if (laneIndex + width < Constants.LaneMin)
                    {
                        int newWidth = Constants.LaneMin - (int)laneIndex;
                        if (newWidth > -1) continue;
                        width = newWidth;
                    }
                }

                // 核心简化条件
                bool keep = laneIndex >= Constants.LaneMin && laneIndex <= Constants.LaneMaxExclusive
                    && !tickSet.Contains(tick)
                    && tick != 0
                    && LastTick - tick > TickThreshold
                    && tick > FirstTick
                    && (curveLane != prevLaneIndex || tick >= prevTick + TickThreshold);

                if (keep)
                {
                    tickSet.Add(tick);
                    prevLaneIndex = curveLane;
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

        /// <summary>
        /// 单边曲线的简化：被弯曲的那条边取贝塞尔采样点（必须落在整数 lane 上），
        /// 另一条边在前后锚点之间按 tick 线性插值并取整。返回 (lane, width) 随点变化的列表。
        /// 其余规则同 RemoveIllegalNotes（tick 量化、去重、距起终点/上一个保留点的间隔限制）。
        /// </summary>
        private List<NotePosition> RemoveIllegalEdgePoints(List<Tuple<double, double>> resultList, bool rightSide,
            int prevLane, int prevWidth, int prevTick, int nextLane, int nextWidth, int nextTick)
        {
            const int TickThreshold = 40;

            int lastTick = (int)resultList[resultList.Count - 1].Item2;
            int firstTick = (int)resultList[0].Item2;
            var tickSet = new HashSet<int>();
            var resList = new List<NotePosition>();

            int prevEdge = int.MinValue;
            int prevKeptTick = 0;
            double span = Math.Max(1, nextTick - prevTick);

            foreach (var tuple in resultList.Take(resultList.Count - 1).Skip(1))
            {
                double edge = Math.Round(tuple.Item1, 2);
                if (edge != Math.Floor(edge)) continue; // 弯曲边必须落在整数 lane

                int tick = (int)Math.Round(tuple.Item2 / (double)BaseTick) * BaseTick;
                double t = Math.Min(1.0, Math.Max(0.0, (tuple.Item2 - prevTick) / span));

                int left, right;
                if (rightSide)
                {
                    right = (int)edge;
                    left = (int)Math.Round(prevLane + (nextLane - prevLane) * t);
                }
                else
                {
                    left = (int)edge;
                    right = (int)Math.Round(prevLane + prevWidth + (nextLane + nextWidth - prevLane - prevWidth) * t);
                }

                int width = right - left;
                if (width < 1 || left < Constants.LaneMin || right > Constants.LaneMaxExclusive) continue;

                bool keep = !tickSet.Contains(tick)
                    && tick != 0
                    && lastTick - tick > TickThreshold
                    && tick > firstTick
                    && ((int)edge != prevEdge || tick >= prevKeptTick + TickThreshold);

                if (keep)
                {
                    tickSet.Add(tick);
                    prevEdge = (int)edge;
                    prevKeptTick = tick;
                    resList.Add(new NotePosition { Tick = tick, LaneIndex = left, Width = width });
                }
            }

            return resList;
        }

        #endregion

        #region 内部类型

        /// <summary>
        /// 简化后的中继点位置信息。
        /// </summary>
        private class NotePosition
        {
            public int Tick { get; set; }
            public int LaneIndex { get; set; }
            public int Width { get; set; }
            public bool IsVisible { get; set; }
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
            private SlideCurveType curveType;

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
            /// 获取或设置此点的曲线类型。
            /// </summary>
            public SlideCurveType CurveType
            {
                get { return curveType; }
                set { curveType = Enum.IsDefined(typeof(SlideCurveType), value) ? value : SlideCurveType.None; }
            }

            /// <summary>
            /// 此点是否为曲线控制点（手柄，CurveType 不为 None）。
            /// </summary>
            public bool IsCurve
            {
                get { return curveType != SlideCurveType.None; }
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
            /// 按 Ongeki 的逻辑宽度可为 0 或负数（右端在左端左侧），只要求两端都在轨道范围内。
            /// IsCurve 控制点允许超出轨道范围（贝塞尔曲线的"拉伸"效果需要）。
            /// 反序列化期间如果 ParentNote 为 null，跳过验证。
            /// </summary>
            protected void CheckPosition(int laneIndexOffset, int widthChange)
            {
                // 反序列化时 ParentNote 尚未设置，跳过验证
                if (ParentNote == null) return;
                if (IsCurve) return;

                if (!IsWithinLanes(ParentNote.StartLaneIndex + laneIndexOffset, ParentNote.StartWidth + widthChange))
                    throw new ArgumentOutOfRangeException("laneIndexOffset", "Invalid lane index offset.");
            }

            /// <summary>
            /// 左端 laneIndex、宽度 width（可为 0 或负数）的两端是否都在轨道范围内。
            /// </summary>
            public static bool IsWithinLanes(int laneIndex, int width)
            {
                return Math.Min(laneIndex, laneIndex + width) >= Constants.LaneMin
                    && Math.Max(laneIndex, laneIndex + width) <= Constants.LaneMaxExclusive;
            }
        }

        #endregion
    }
}
