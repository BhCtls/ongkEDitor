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
        /// <summary>先按 Curve 烘焙，再以自身的几何中心（前后节点中心的平均）为轴左右对称。</summary>
        Symmetry = 2,
        /// <summary>整条 Slide 烘焙为两条交叉编织的 zigzag Slide。</summary>
        Fit = 3,
        /// <summary>函数曲线（暂未实现，按 Curve 处理）。</summary>
        Function = 4,

        // 5 曾是 Edge（单边曲线），读取旧文件时迁移为 RgbR / RgbB / Curve（见 StepTap.OnDeserialized）

        /// <summary>
        /// RGB 手柄（SLIDE-RGB 工具）。Rgb（无）三条线都弯曲、各用自己的控制点分别渲染；以下 RgbX 只弯曲名字里的颜色，其余颜色在前后锚点间走直线：
        /// 线 K 是“前锚点的 K 位置 → 手柄的 K 位置 → 后锚点的 K 位置”的贝塞尔曲线，
        /// 手柄的 K 位置取手柄自身的矩形：红 = 左缘，绿 = 中心，蓝 = 右缘。
        /// 普通 Slide 烘焙后拆成红 / 绿 / 蓝三条单色 Slide；场地 Slide 红 = 左墙、蓝 = 右墙，烘焙后仍是一条场地 Slide。
        /// </summary>
        Rgb = 6,
        RgbR = 7,
        RgbG = 8,
        RgbB = 9,
        RgbRG = 10,
        RgbGB = 11,
        RgbRB = 12,
        /// <summary>阶梯曲线：同样的贝塞尔路径，但每级 lane 保持一段后再快速换道，呈台阶状（见 Slide.BuildStairPoints）。</summary>
        Stair = 13
    }

    public static class SlideCurveTypes
    {
        /// <summary>旧文件里 Edge 的数值。</summary>
        internal const int LegacyEdge = 5;

        /// <summary>普通 Slide 上 RGB 手柄的切换顺序：无 → 红 → 绿 → 蓝 → 红绿 → 绿蓝 → 红蓝 → 无。</summary>
        private static readonly SlideCurveType[] RgbCycle =
        {
            SlideCurveType.Rgb, SlideCurveType.RgbR, SlideCurveType.RgbG, SlideCurveType.RgbB,
            SlideCurveType.RgbRG, SlideCurveType.RgbGB, SlideCurveType.RgbRB
        };

        /// <summary>场地 Slide 上 RGB 手柄的切换顺序：无 → 左墙(红) → 右墙(蓝) → 无（只弯曲其中一条边）。</summary>
        private static readonly SlideCurveType[] FieldRgbCycle =
        {
            SlideCurveType.Rgb, SlideCurveType.RgbR, SlideCurveType.RgbB
        };

        /// <summary>
        /// 单击曲线手柄时的切换顺序。Curve 系：Curve → Symmetry → Fit → Stair → Function → Curve；
        /// RGB 系见 <see cref="RgbCycle"/> / <see cref="FieldRgbCycle"/>（isField 为 true 时用后者）。
        /// </summary>
        public static SlideCurveType Next(SlideCurveType type, bool isField = false)
        {
            if (IsRgb(type))
            {
                var cycle = isField ? FieldRgbCycle : RgbCycle;
                int index = Array.IndexOf(cycle, type);
                return cycle[(index + 1) % cycle.Length];
            }
            switch (type)
            {
                case SlideCurveType.Curve: return SlideCurveType.Symmetry;
                case SlideCurveType.Symmetry: return SlideCurveType.Fit;
                case SlideCurveType.Fit: return SlideCurveType.Stair;
                case SlideCurveType.Stair: return SlideCurveType.Function;
                default: return SlideCurveType.Curve;
            }
        }

        /// <summary>是否为 RGB 手柄（Rgb / RgbR / … / RgbRB）。</summary>
        public static bool IsRgb(SlideCurveType type)
        {
            return type >= SlideCurveType.Rgb && type <= SlideCurveType.RgbRB;
        }

        public static bool BendsRed(SlideCurveType type)
        {
            return type == SlideCurveType.Rgb || type == SlideCurveType.RgbR || type == SlideCurveType.RgbRG || type == SlideCurveType.RgbRB;
        }

        public static bool BendsGreen(SlideCurveType type)
        {
            return type == SlideCurveType.Rgb || type == SlideCurveType.RgbG || type == SlideCurveType.RgbRG || type == SlideCurveType.RgbGB;
        }

        public static bool BendsBlue(SlideCurveType type)
        {
            return type == SlideCurveType.Rgb || type == SlideCurveType.RgbB || type == SlideCurveType.RgbGB || type == SlideCurveType.RgbRB;
        }

        /// <summary>RGB 手柄是否弯曲 kind 这条线。场地 Slide 的左墙按红、右墙按蓝。</summary>
        public static bool Bends(SlideCurveType type, LineKind kind)
        {
            switch (kind)
            {
                case LineKind.Red:
                case LineKind.LeftSide:
                    return BendsRed(type);
                case LineKind.Green:
                    return BendsGreen(type);
                case LineKind.Blue:
                case LineKind.RightSide:
                    return BendsBlue(type);
                default:
                    return false;
            }
        }

        /// <summary>左右镜像后的 RGB 手柄：几何翻转后原来的红线落在蓝线的位置，所以红↔蓝互换，绿不变。</summary>
        public static SlideCurveType Mirror(SlideCurveType type)
        {
            switch (type)
            {
                case SlideCurveType.RgbR: return SlideCurveType.RgbB;
                case SlideCurveType.RgbB: return SlideCurveType.RgbR;
                case SlideCurveType.RgbRG: return SlideCurveType.RgbGB;
                case SlideCurveType.RgbGB: return SlideCurveType.RgbRG;
                default: return type;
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
            if (IsBindingDisabled) return false;
            if (!HasLine(kind)) return false;
            if (IsRgbSplit)
            {
                // 红绿蓝各自弯曲：位置取烘焙后对应颜色的那条单色 Slide
                Slide strand;
                return GetRgbStrands().TryGetValue(kind, out strand) && strand.TryGetLinePosition(kind, 0, tick, out position);
            }
            float lane, width;
            if (!LineHostHelper.Interpolate(GetLineGeometry(), tick, out lane, out width)) return false;
            position = (kind == LineKind.Red || kind == LineKind.LeftSide) ? lane
                : kind == LineKind.Blue || kind == LineKind.RightSide ? lane + width
                : lane + width / 2f;
            return true;
        }

        public IEnumerable<int> GetLineBreakTicks()
        {
            if (IsRgbSplit)
                return GetRgbStrands().Values.SelectMany(p => p.GetLineBreakTicks()).Distinct().OrderBy(p => p).ToList();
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

        /// <summary>是否有 RGB 手柄。</summary>
        public bool HasRgbHandles
        {
            get { return StepNotes.Any(p => SlideCurveTypes.IsRgb(p.CurveType)); }
        }

        /// <summary>
        /// 有 RGB 手柄的普通 Slide（Fit 除外）：红绿蓝三条线各自弯曲，编辑器预览、绑定音符都按 <see cref="GetRgbStrands"/> 的单色 Slide，
        /// 烘焙时替换成这些单色 Slide。场地 Slide 的 RGB 手柄只弯曲一侧墙，仍按一条 Slide 烘焙（<see cref="BakeCurves"/>）。
        /// </summary>
        public bool IsRgbSplit
        {
            get { return Variant == SlideVariant.Normal && !IsFit && HasRgbHandles; }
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

        private Dictionary<LineKind, Slide> rgbStrands;
        private long rgbStrandsSignature;

        /// <summary>
        /// <see cref="BakeRgbStrands"/> 的结果（颜色 → 单色 Slide），以与 <see cref="GetBakedSteps"/> 相同的签名缓存。
        /// 编辑器预览、绑定音符的位置都用它。这些 Slide 只用来读取，不要修改或加入谱面（烘焙请另调 BakeRgbStrands）。
        /// </summary>
        public IReadOnlyDictionary<LineKind, Slide> GetRgbStrands()
        {
            long signature = GetCurveSignature();
            if (rgbStrands == null || rgbStrandsSignature != signature)
            {
                rgbStrands = BakeRgbStrands().ToDictionary(p => RgbStrandKind(p));
                rgbStrandsSignature = signature;
            }
            return rgbStrands;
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
                h = h * 31 + (int)variant;
                h = h * 31 + (int)missingColor;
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
                // RGB 手柄弯曲的线也跟着换边（红↔蓝）
                step.CurveType = SlideCurveTypes.Mirror(step.CurveType);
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

        #region RGB：拆成单色 Slide

        private static readonly LineKind[] RgbKinds = { LineKind.Red, LineKind.Green, LineKind.Blue };

        /// <summary>只保留 kind（红 / 绿 / 蓝）一条线的缺色值。</summary>
        private static SlideMissingColor OnlyColor(LineKind kind)
        {
            switch (kind)
            {
                case LineKind.Red: return SlideMissingColor.GreenBlue;
                case LineKind.Green: return SlideMissingColor.RedBlue;
                default: return SlideMissingColor.RedGreen;
            }
        }

        /// <summary>单色 Slide 留下的那条线。</summary>
        private static LineKind RgbStrandKind(Slide strand)
        {
            switch (strand.MissingColor)
            {
                case SlideMissingColor.GreenBlue: return LineKind.Red;
                case SlideMissingColor.RedBlue: return LineKind.Green;
                default: return LineKind.Blue;
            }
        }

        /// <summary>Slide 上 kind 这条线的横向位置：红在左缘，蓝在右缘，绿在中心。</summary>
        private static double RgbPosition(LineKind kind, double laneIndex, double width)
        {
            if (kind == LineKind.Red) return laneIndex;
            if (kind == LineKind.Blue) return laneIndex + width;
            return laneIndex + width / 2;
        }

        /// <summary>
        /// 把有 RGB 手柄的普通 Slide 烘焙成红 / 绿 / 蓝单色 Slide（原本缺少的颜色不生成），返回新对象，不改变自身。
        /// 每条单色 Slide 的起点与非曲线节点和原 Slide 完全相同（只改缺色），节点之间：
        /// - 这一段有 RGB 手柄：弯曲这种颜色的手柄（可以有多个，按 tick 顺序作 n 阶贝塞尔）给出这条线的曲线，没有就走直线；
        ///   这一段里其他种类的手柄忽略；
        /// - 没有 RGB 手柄：照搬 <see cref="GetBakedSteps"/>（Curve / Symmetry 等照常烘焙）。
        /// 曲线上的点只取这条线落在整数 lane（绿线为半个 lane）上的位置，宽度取前后节点宽度的插值（单色 Slide 只画这一条线，宽度看不见）。
        /// </summary>
        public List<Slide> BakeRgbStrands()
        {
            var result = new List<Slide>();
            if (StepNotes.Count == 0) return result;

            var ordered = StepNotes.OrderBy(p => p.TickOffset).ToList();
            var baked = GetBakedSteps();
            foreach (var kind in RgbKinds.Where(HasLine))
            {
                var strand = CloneWithoutSteps();
                strand.MissingColor = OnlyColor(kind);

                TapBase prev = StartNote;
                var handles = new List<StepTap>();
                foreach (var step in ordered)
                {
                    if (step.IsCurve)
                    {
                        handles.Add(step);
                        continue;
                    }

                    var rgb = handles.Where(p => SlideCurveTypes.IsRgb(p.CurveType)).ToList();
                    if (rgb.Count > 0)
                    {
                        var active = rgb.Where(p => SlideCurveTypes.Bends(p.CurveType, kind)).ToList();
                        if (active.Count > 0)
                            AddRgbStrandCurve(strand, kind, prev, step, active);
                    }
                    else
                    {
                        foreach (var p in baked.Where(p => p.Tick > prev.Tick && p.Tick < step.Tick))
                            strand.AddStep(p.TickOffset, p.LaneIndex, p.Width, false);
                    }

                    strand.AddStep(step.TickOffset, step.LaneIndex, step.Width, step.IsVisible);
                    prev = step;
                    handles.Clear();
                }
                result.Add(strand);
            }
            return result;
        }

        /// <summary>在 prev 与 next 之间给单色 Slide 加上 kind 这条线的贝塞尔曲线（控制点为 handles 的 kind 位置）。</summary>
        private void AddRgbStrandCurve(Slide strand, LineKind kind, TapBase prev, TapBase next, List<StepTap> handles)
        {
            // 绿线在中心，可以落在半个 lane 上：在 2 倍坐标下取整数点
            int scale = kind == LineKind.Green ? 2 : 1;
            var controls = new List<Tuple<double, double>> { Tuple.Create(scale * RgbPosition(kind, prev.LaneIndex, prev.Width), (double)prev.Tick) };
            controls.AddRange(handles.Select(h => Tuple.Create(scale * RgbPosition(kind, h.LaneIndex, h.Width), (double)h.Tick)));
            controls.Add(Tuple.Create(scale * RgbPosition(kind, next.LaneIndex, next.Width), (double)next.Tick));

            var samples = SampleBezier(controls);
            var candidates = IntegralSamples(samples).Select(p => Tuple.Create(p.Item2, p.Item1));
            double span = Math.Max(1, next.Tick - prev.Tick);
            // 以 CurveFitGrid 格为单位取点（绿线在 2 倍坐标下，单位也乘 scale）
            int origin = (int)Math.Round(controls[0].Item1);
            foreach (var point in ThinCurvePoints(candidates, prev.Tick, next.Tick, origin, (a, b) => Math.Abs(a - b), CurveFitGrid * scale))
            {
                int tick = point.Item1, scaled = point.Item2;
                double t = Math.Min(1.0, Math.Max(0.0, (tick - prev.Tick) / span));
                int preferredWidth = Math.Max(0, (int)Math.Round(prev.Width + (next.Width - prev.Width) * t));
                int lane, width;
                if (!TryFitStrandPoint(kind, scaled, preferredWidth, out lane, out width)) continue;
                strand.AddStep(tick - StartTick, lane, width, false);
            }
        }

        /// <summary>
        /// 让 kind 这条线落在 scaled（红 / 蓝为 lane，绿为 2 倍 lane）上的 (lane, width)：
        /// 宽度按 preferredWidth、+1、−1、−2 … 0 的顺序找第一个两端都在轨道内（绿线还要奇偶对得上）的。
        /// </summary>
        private static bool TryFitStrandPoint(LineKind kind, int scaled, int preferredWidth, out int lane, out int width)
        {
            var widths = new[] { preferredWidth, preferredWidth + 1 }.Concat(Enumerable.Range(0, preferredWidth).Reverse());
            foreach (int w in widths)
            {
                int l;
                if (kind == LineKind.Red) l = scaled;
                else if (kind == LineKind.Blue) l = scaled - w;
                else
                {
                    if ((scaled - w) % 2 != 0) continue;
                    l = (scaled - w) / 2;
                }
                if (!StepTap.IsWithinLanes(l, w)) continue;
                lane = l;
                width = w;
                return true;
            }
            lane = width = 0;
            return false;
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
        /// 曲线烘焙时 tick 量化的粒度（TicksPerBeat 480 时为 480 * 4 / 384，与 ched331 兼容）。
        /// </summary>
        public static int BaseTick { get; set; } = 5;

        /// <summary>
        /// 烘焙贝塞尔控制点，返回直线段 StepTap 列表。
        /// 
        /// 算法流程：
        /// - 对每个 IsCurve 控制点，找到其前后最近的非曲线端点（可见与否均可）作为边界
        /// - 以上述 3 点做二次贝塞尔插值（10001 点），固定 2 阶
        /// - 用 RemoveIllegalNotes 简化插值结果
        /// - 将简化后的中继点追加到列表；Symmetry 控制点的中继点再以自身几何中心（前后节点中心的平均）为轴左右对称
        ///   （宽度 = 2 × (中心 − lane)）
        /// - Stair 控制点不用 RemoveIllegalNotes，改用台阶式删点 <see cref="BuildStairPoints"/>
        /// - RGB 手柄：场地 Slide 按 <see cref="BakeFieldRgbSegment"/> 只弯曲手柄选中的墙；其他变体当作直线
        ///   （普通 Slide 由 <see cref="BakeRgbStrands"/> 拆成单色 Slide）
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

                    if (SlideCurveTypes.IsRgb(curvePos.CurveType))
                    {
                        // RGB 手柄：普通 Slide 由 BakeRgbStrands 拆成单色 Slide，这里当作直线；
                        // 场地 Slide 一段只处理一次（在这一段的第一个 RGB 手柄处，取这一段的全部 RGB 手柄）
                        if (IsField && nextAnchor != null)
                        {
                            var segmentHandles = stepNotesOrdered
                                .Where(s => SlideCurveTypes.IsRgb(s.CurveType) && s.Tick > prevTick && s.Tick < nextAnchor.Tick)
                                .ToList();
                            if (segmentHandles.Count > 0 && segmentHandles[0] == curvePos)
                                stepNotes.AddRange(BakeFieldRgbSegment(prevLane, width, prevTick, nextAnchor, segmentHandles));
                        }
                        continue;
                    }

                    pointList.Add(Tuple.Create(curvePos.LaneIndex, curvePos.Tick));

                    if (nextAnchor != null)
                    {
                        pointList.Add(Tuple.Create(nextAnchor.LaneIndex, nextAnchor.Tick));
                    }
                    else
                    {
                        // 无后锚点时以自身为终点（产生退化曲线，会被 RemoveIllegalNotes 过滤）
                        pointList.Add(Tuple.Create(curvePos.LaneIndex, curvePos.Tick));
                    }

                    var bezierPoints = BezierUtils.CalculateQuadraticBezierPoints(pointList);
                    List<NotePosition> resultPoints = curvePos.CurveType == SlideCurveType.Stair
                        ? BuildStairPoints(bezierPoints, width, prevLane, prevTick,
                            nextAnchor?.Tick ?? curvePos.Tick, nextAnchor?.LaneIndex)
                        : RemoveIllegalNotes(bezierPoints, width);

                    bool isSymmetry = curvePos.CurveType == SlideCurveType.Symmetry;
                    // 对称轴取自身的几何中心：前节点（或起点）与后节点中心的平均，2 倍坐标保留半 lane 精度
                    int axis2 = 2 * prevLane + width;
                    if (nextAnchor != null)
                        axis2 = (int)Math.Round((axis2 + 2 * nextAnchor.LaneIndex + nextAnchor.Width) / 2.0, MidpointRounding.AwayFromZero);
                    foreach (var rp in resultPoints)
                    {
                        if (rp.Tick != StartTick)
                        {
                            // 右端 = 2 × 中心 − lane，lane 在轨道范围内时右端也在范围内（宽度可为 0 或负数）
                            int pointWidth = isSymmetry ? axis2 - 2 * rp.LaneIndex : rp.Width;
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

                var points = new List<Tuple<double, double>>();
                foreach (var coord in CoordinateList)
                {
                    points.Add(Tuple.Create((double)coord.Item1, (double)coord.Item2));
                }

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
        /// - 换道满 CurveFitGrid 格：无条件保留；不足的换道点丢弃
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

            double prevLaneIndex = Math.Round(resultList[0].Item1);
            int prevTick = FirstTick;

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

                double moved = Math.Abs(curveLane - prevLaneIndex);
                bool keep = laneIndex >= Constants.LaneMin && laneIndex <= Constants.LaneMaxExclusive
                    && !tickSet.Contains(tick)
                    && tick != 0
                    && LastTick - tick > TickThreshold
                    && tick > FirstTick
                    && (moved >= CurveFitGrid || (moved == 0 && tick >= prevTick + TickThreshold));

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
        /// 阶梯曲线的删点策略。
        /// 普通 Curve 只在曲线移动满 <see cref="CurveFitGrid"/> 格时取点、点与点之间斜线相连；
        /// Stair 把曲线（相对前节点）四舍五入到 <see cref="CurveFitGrid"/> 格，每级保持不变，
        /// 到换级处才在一个 <see cref="BaseTick"/> 内斜向换到下一级，于是每级都是一段竖直的台阶。
        /// <list type="bullet">
        /// <item>每次换级生成两点：换级前一个 BaseTick 的“保持点”（旧 lane）和换级点（新 lane）；台阶太短放不下保持点时只留换级点</item>
        /// <item>同一量化 tick 上的多次换级合并为一次；起点 tick 及以前、终点 tick 及以后的换级丢弃</item>
        /// <item>有后节点且最后一级与后节点 lane 不同时，在后节点前一个 BaseTick 补一个保持点</item>
        /// <item>越出轨道时收缩宽度（同 RemoveIllegalNotes，负宽度镜像处理），收缩后为空则丢弃该点</item>
        /// </list>
        /// </summary>
        private static List<NotePosition> BuildStairPoints(List<Tuple<double, double>> samples, int width,
            int originLane, int startTick, int endTick, int? endLane)
        {
            int unit = Math.Max(1, BaseTick);
            int Level(double lane) => originLane + (int)Math.Round((lane - originLane) / CurveFitGrid, MidpointRounding.AwayFromZero) * CurveFitGrid;

            // 1. 换级点（量化 tick, 新 lane），同 tick 合并
            var transitions = new List<Tuple<int, int>>();
            int sampleLevel = Level(samples[0].Item1);
            for (int i = 1; i < samples.Count; i++)
            {
                int level = Level(samples[i].Item1);
                if (level == sampleLevel) continue;
                sampleLevel = level;
                int tick = (int)Math.Round(samples[i].Item2 / unit, MidpointRounding.AwayFromZero) * unit;
                if (tick <= startTick || tick >= endTick) continue;
                if (transitions.Count > 0 && transitions[transitions.Count - 1].Item1 == tick)
                    transitions[transitions.Count - 1] = Tuple.Create(tick, level);
                else
                    transitions.Add(Tuple.Create(tick, level));
            }

            // 2. 生成台阶：保持点 + 换级点
            var raw = new List<Tuple<int, int>>();
            int curLane = Level(samples[0].Item1);
            int lastTick = startTick;
            foreach (var t in transitions)
            {
                if (t.Item2 == curLane) continue; // 合并后回到原级
                int hold = t.Item1 - unit;
                if (hold > lastTick) raw.Add(Tuple.Create(hold, curLane));
                raw.Add(t);
                lastTick = t.Item1;
                curLane = t.Item2;
            }
            if (endLane.HasValue && curLane != endLane.Value && endTick - unit > lastTick)
                raw.Add(Tuple.Create(endTick - unit, curLane));

            // 3. 边界收缩
            var result = new List<NotePosition>();
            foreach (var p in raw)
            {
                int lane = p.Item2;
                int w = width;
                if (width >= 0)
                {
                    if (lane < Constants.LaneMin) { w = lane + width - Constants.LaneMin; lane = Constants.LaneMin; }
                    if (lane + w > Constants.LaneMaxExclusive) w = Constants.LaneMaxExclusive - lane;
                    if (w < 1) continue;
                }
                else
                {
                    if (lane > Constants.LaneMaxExclusive) { w = lane + width - Constants.LaneMaxExclusive; lane = Constants.LaneMaxExclusive; }
                    if (lane + w < Constants.LaneMin) w = Constants.LaneMin - lane;
                    if (w > -1) continue;
                }
                result.Add(new NotePosition { Tick = p.Item1, LaneIndex = lane, Width = w });
            }
            return result;
        }

        /// <summary>
        /// 场地 Slide 上一段（prev → next）的 RGB 手柄：红色的手柄弯曲左墙（控制点 = 手柄左缘），蓝色的手柄弯曲右墙（控制点 = 手柄右缘），
        /// 同一侧有多个手柄时按 tick 顺序作 n 阶贝塞尔；没有被弯曲的墙在前后节点间走直线。
        /// 被弯曲的墙取落在整数 lane 上的采样点，另一侧按同一 tick 取值后取整。返回这一段的中继点（不可视）。
        /// </summary>
        private List<StepTap> BakeFieldRgbSegment(int prevLane, int prevWidth, int prevTick, StepTap next, List<StepTap> handles)
        {
            var result = new List<StepTap>();
            var leftHandles = handles.Where(h => SlideCurveTypes.BendsRed(h.CurveType)).ToList();
            var rightHandles = handles.Where(h => SlideCurveTypes.BendsBlue(h.CurveType)).ToList();
            if (leftHandles.Count == 0 && rightHandles.Count == 0) return result;

            double prevLeft = prevLane, prevRight = prevLane + prevWidth;
            double nextLeft = next.LaneIndex, nextRight = next.LaneIndex + next.Width;
            double span = Math.Max(1, next.Tick - prevTick);

            List<Tuple<double, double>> sampleEdge(List<StepTap> edgeHandles, double from, double to, bool right)
            {
                if (edgeHandles.Count == 0) return null;
                var controls = new List<Tuple<double, double>> { Tuple.Create(from, (double)prevTick) };
                controls.AddRange(edgeHandles.Select(h => Tuple.Create((double)(right ? h.LaneIndex + h.Width : h.LaneIndex), (double)h.Tick)));
                controls.Add(Tuple.Create(to, (double)next.Tick));
                return SampleBezier(controls);
            }
            var leftSamples = sampleEdge(leftHandles, prevLeft, nextLeft, false);
            var rightSamples = sampleEdge(rightHandles, prevRight, nextRight, true);

            double edgeAt(List<Tuple<double, double>> samples, double from, double to, double tick)
            {
                if (samples != null) return EvaluateAt(samples, tick);
                return from + (to - from) * Math.Min(1.0, Math.Max(0.0, (tick - prevTick) / span));
            }

            var candidates = new List<Tuple<double, Tuple<int, int>>>();
            if (leftSamples != null)
            {
                foreach (var p in IntegralSamples(leftSamples))
                    candidates.Add(Tuple.Create(p.Item2, Tuple.Create(p.Item1, (int)Math.Round(edgeAt(rightSamples, prevRight, nextRight, p.Item2)))));
            }
            if (rightSamples != null)
            {
                foreach (var p in IntegralSamples(rightSamples))
                    candidates.Add(Tuple.Create(p.Item2, Tuple.Create((int)Math.Round(edgeAt(leftSamples, prevLeft, nextLeft, p.Item2)), p.Item1)));
            }
            // 宽度不足 1 或超出轨道范围的点丢弃（烘焙在绘制中调用，不能抛异常）
            candidates.RemoveAll(p => p.Item2.Item2 - p.Item2.Item1 < 1 || p.Item2.Item1 < Constants.LaneMin || p.Item2.Item2 > Constants.LaneMaxExclusive);

            // 左右墙任一侧离上一个保留点移动满 CurveFitGrid 格才取点
            var origin = Tuple.Create((int)Math.Round(prevLeft), (int)Math.Round(prevRight));
            Func<Tuple<int, int>, Tuple<int, int>, int> edgeDistance = (a, b) =>
                Math.Max(Math.Abs(a.Item1 - b.Item1), Math.Abs(a.Item2 - b.Item2));
            foreach (var point in ThinCurvePoints(candidates, prevTick, next.Tick, origin, edgeDistance, CurveFitGrid))
            {
                int left = point.Item2.Item1, right = point.Item2.Item2;
                var step = new StepTap(this)
                {
                    IsVisible = false,
                    TickOffset = point.Item1 - StartTick
                };
                step.SetPosition(left - StartLaneIndex, right - left - StartWidth);
                result.Add(step);
            }
            return result;
        }

        private const int CurveTickThreshold = 40;

        /// <summary>贝塞尔拟合的单位（lane）：曲线离上一个拟合点横向移动满这么多格才取一个中继点。</summary>
        private const int CurveFitGrid = 2;
        private const int BezierSampleSteps = 10000;

        /// <summary>
        /// n 阶贝塞尔（de Casteljau），控制点为 (位置, tick)，t∈[0,1] 均匀采样 10001 个点。
        /// 控制点的 tick 递增时采样的 tick 也单调递增。
        /// </summary>
        private static List<Tuple<double, double>> SampleBezier(IList<Tuple<double, double>> controls)
        {
            int n = controls.Count;
            var xs = new double[n];
            var ys = new double[n];
            var result = new List<Tuple<double, double>>(BezierSampleSteps + 1);
            for (int i = 0; i <= BezierSampleSteps; i++)
            {
                double t = i / (double)BezierSampleSteps;
                for (int j = 0; j < n; j++)
                {
                    xs[j] = controls[j].Item1;
                    ys[j] = controls[j].Item2;
                }
                for (int k = n - 1; k > 0; k--)
                {
                    for (int j = 0; j < k; j++)
                    {
                        xs[j] = (1 - t) * xs[j] + t * xs[j + 1];
                        ys[j] = (1 - t) * ys[j] + t * ys[j + 1];
                    }
                }
                result.Add(Tuple.Create(xs[0], ys[0]));
            }
            return result;
        }

        /// <summary>采样中（不含首尾）位置落在整数上的点：(位置, 原始 tick)。</summary>
        private static IEnumerable<Tuple<int, double>> IntegralSamples(List<Tuple<double, double>> samples)
        {
            for (int i = 1; i < samples.Count - 1; i++)
            {
                double pos = Math.Round(samples[i].Item1, 2);
                if (pos != Math.Floor(pos)) continue;
                yield return Tuple.Create((int)pos, samples[i].Item2);
            }
        }

        /// <summary>tick 单调递增的采样上 tick 处的位置（线性插值）。</summary>
        private static double EvaluateAt(List<Tuple<double, double>> samples, double tick)
        {
            int lo = 0, hi = samples.Count - 1;
            if (tick <= samples[lo].Item2) return samples[lo].Item1;
            if (tick >= samples[hi].Item2) return samples[hi].Item1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (samples[mid].Item2 <= tick) lo = mid; else hi = mid;
            }
            double t0 = samples[lo].Item2, t1 = samples[hi].Item2;
            double rate = t1 > t0 ? (tick - t0) / (t1 - t0) : 0;
            return samples[lo].Item1 + (samples[hi].Item1 - samples[lo].Item1) * rate;
        }

        /// <summary>
        /// 曲线点的简化（规则同 <see cref="RemoveIllegalNotes"/>）：tick 量化到 BaseTick，去掉重复 tick、离起点 / 终点太近的点；
        /// 位置（key）离上一个保留点（最初为起点 origin）≥ grid 才保留，位置相同时间隔须 ≥ CurveTickThreshold，变化不足 grid 的点丢弃。
        /// candidates 为 (原始 tick, key)，distance 为两个 key 之间的距离（与 grid 同一单位）。
        /// </summary>
        private static List<Tuple<int, TKey>> ThinCurvePoints<TKey>(IEnumerable<Tuple<double, TKey>> candidates, int firstTick, int lastTick,
            TKey origin, Func<TKey, TKey, int> distance, int grid)
        {
            var result = new List<Tuple<int, TKey>>();
            var ticks = new HashSet<int>();
            TKey prevKey = origin;
            int prevTick = firstTick;
            foreach (var candidate in candidates.OrderBy(p => p.Item1))
            {
                int tick = (int)Math.Round(candidate.Item1 / BaseTick) * BaseTick;
                int moved = distance(candidate.Item2, prevKey);
                bool keep = !ticks.Contains(tick)
                    && tick != 0
                    && lastTick - tick > CurveTickThreshold
                    && tick > firstTick
                    && (moved >= grid || (moved == 0 && tick >= prevTick + CurveTickThreshold));
                if (!keep) continue;
                ticks.Add(tick);
                prevKey = candidate.Item2;
                prevTick = tick;
                result.Add(Tuple.Create(tick, candidate.Item2));
            }
            return result;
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
            /// 旧文件的 Edge 手柄（数值 5，手柄在起点右侧弯曲右边、左侧弯曲左边、正上方按 Curve）迁移为 RgbB / RgbR / Curve。
            /// </summary>
            [System.Runtime.Serialization.OnDeserialized]
            private void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
            {
                if ((int)curveType == SlideCurveTypes.LegacyEdge)
                    curveType = laneIndexOffset > 0 ? SlideCurveType.RgbB : laneIndexOffset < 0 ? SlideCurveType.RgbR : SlideCurveType.Curve;
                else if (!Enum.IsDefined(typeof(SlideCurveType), curveType))
                    curveType = SlideCurveType.Curve; // 不认识的手柄仍当作手柄（转成普通节点可能越界）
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
