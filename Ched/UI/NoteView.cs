using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reactive.Linq;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;

using Ched.Core;
using Ched.Core.Notes;
using Ched.Core.Events;
using Ched.Drawing;
using Ched.UI.Operations;

namespace Ched.UI
{
    /// <summary>
    /// 新建 CRUSH 时使用的快速变体预设。
    /// Unchanged = 保持编辑器原有默认行为。
    /// </summary>
    public enum CrushVariantKind
    {
        Unchanged,
        A,
        B,
        C
    }

    public partial class NoteView : Control
    {
        public event EventHandler UnitLaneWidthChanged;
        public event EventHandler UnitBeatHeightChanged;
        public event EventHandler HeadTickChanged;
        public event EventHandler EditModeChanged;
        public event EventHandler SelectedRangeChanged;
        public event EventHandler NewNoteTypeChanged;
        public event EventHandler CrushVariantChanged;
        public event EventHandler DragScroll;

        private Color barLineColor = Color.FromArgb(160, 160, 160);
        private Color beatLineColor = Color.FromArgb(80, 80, 80);
        private Color laneBorderLightColor = Color.FromArgb(60, 60, 60);
        private Color laneBorderDarkColor = Color.FromArgb(30, 30, 30);
        private ColorProfile colorProfile;
        private int unitLaneWidth = 12;
        private int shortNoteHeight = 5;
        private int unitBeatTick = 480;
        private float unitBeatHeight = 120;

        private int headTick = 0;
        private bool editable = true;
        private EditMode editMode = EditMode.Edit;
        private int currentTick = 0;
        private SelectionRange selectedRange = SelectionRange.Empty;
        private NoteType newNoteType = NoteType.Tap;
        private CrushVariantKind crushVariant = CrushVariantKind.Unchanged;
        private SlideStepMode newSlideStepMode = SlideStepMode.Visible;

        /// <summary>
        /// 小節の区切り線の色を設定します。
        public Color BarLineColor
        {
            get { return barLineColor; }
            set
            {
                barLineColor = value;
                Invalidate();
            }
        }

        /// <summary>
        /// 1拍のガイド線の色を設定します。
        /// </summary>
        public Color BeatLineColor
        {
            get { return beatLineColor; }
            set
            {
                beatLineColor = value;
                Invalidate();
            }
        }

        /// <summary>
        /// レーンのガイド線のメインカラーを設定します。
        /// </summary>
        public Color LaneBorderLightColor
        {
            get { return laneBorderLightColor; }
            set
            {
                laneBorderLightColor = value;
                Invalidate();
            }
        }

        /// <summary>
        /// レーンのガイド線のサブカラーを設定します。
        /// </summary>
        public Color LaneBorderDarkColor
        {
            get { return laneBorderDarkColor; }
            set
            {
                laneBorderDarkColor = value;
                Invalidate();
            }
        }

        /// <summary>
        /// ノーツの描画に利用する<see cref="Ched.Drawing.ColorProfile"/>を取得します。
        /// </summary>
        public ColorProfile ColorProfile
        {
            get { return colorProfile; }
        }

        // 离屏透视导出自行绘制这些音符，避免底图保留一份平面节点和背景。
        internal bool DrawFlatHeightNotes { get; set; } = true;

        // 离屏导出纵条图时跳过 DAMAGE 本体（其上的 BULLET 仍然绘制）。
        internal bool HideDamageNotes { get; set; }

        private bool hideSlideJointsAndDamages;

        /// <summary>
        /// 视图开关：不绘制 Slide 中继点（终点除外）与 DAMAGE，且不能用鼠标编辑/删除它们。
        /// Slide 本体与 BULLET 照常绘制。对之后新放置的中继点与 DAMAGE 同样生效。
        /// </summary>
        public bool HideSlideJointsAndDamages
        {
            get { return hideSlideJointsAndDamages; }
            set
            {
                hideSlideJointsAndDamages = value;
                Invalidate();
            }
        }

        private bool originalTapWidth;

        /// <summary>
        /// 视图开关「原版按键宽度」：CHIP / LONG 的图形宽度变为左右 ±1.5 格，LONG 身体与头同宽。
        /// 只影响绘制，点击判定范围不变。
        /// </summary>
        public bool OriginalTapWidth
        {
            get { return originalTapWidth; }
            set
            {
                if (originalTapWidth == value) return;
                originalTapWidth = value;
                Invalidate();
            }
        }

        private bool IsHiddenJoint(Slide.StepTap step) => HideSlideJointsAndDamages && step.TickOffset != step.ParentNote.StepNotes.Max(q => q.TickOffset);

        private IEnumerable<Damage> EditableDamages => HideSlideJointsAndDamages ? Enumerable.Empty<Damage>() : Notes.Damages;

        /// <summary>
        /// 1レーンあたりの表示幅を設定します。
        /// </summary>
        public int UnitLaneWidth
        {
            get { return unitLaneWidth; }
            set
            {
                unitLaneWidth = value;
                Invalidate();
                UnitLaneWidthChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// レーンの表示幅を取得します。
        /// </summary>
        public int LaneWidth
        {
            get { return UnitLaneWidth * Constants.LaneExtCount + BorderThickness * (Constants.LaneExtCount - 1); }
        }

        /// <summary>
        /// レーンのガイド線の幅を取得します。
        /// </summary>
        public int BorderThickness => UnitLaneWidth < 5 ? 0 : 1;

        /// <summary>
        /// ショートノーツの表示高さを設定します。
        /// </summary>
        public int ShortNoteHeight
        {
            get { return shortNoteHeight; }
            set
            {
                shortNoteHeight = value;
                Invalidate();
            }
        }

        /// <summary>
        /// 1拍あたりのTick数を設定します。
        /// </summary>
        public int UnitBeatTick
        {
            get { return unitBeatTick; }
            set
            {
                unitBeatTick = value;
                Invalidate();
            }
        }

        /// <summary>
        /// 1拍あたりの表示高さを設定します。
        /// </summary>
        public float UnitBeatHeight
        {
            get { return unitBeatHeight; }
            set
            {
                // 6の倍数でいい感じに描画してくれる
                unitBeatHeight = value;
                Invalidate();
                UnitBeatHeightChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// クォンタイズを行うTick数を指定します。
        /// </summary>
        public double QuantizeTick { get; set; }

        /// <summary>
        /// 表示始端のTickを設定します。
        /// </summary>
        public int HeadTick
        {
            get { return headTick; }
            set
            {
                if (headTick == value) return;
                headTick = value;
                HeadTickChanged?.Invoke(this, EventArgs.Empty);
                Invalidate();
            }
        }

        /// <summary>
        /// 表示終端のTickを取得します。
        /// </summary>
        public int TailTick
        {
            get { return HeadTick + (int)(ClientSize.Height * UnitBeatTick / UnitBeatHeight); }
        }

        /// <summary>
        /// 譜面始端の表示余白に充てるTickを取得します。
        /// </summary>
        public int PaddingHeadTick
        {
            get { return UnitBeatTick / 8; }
        }

        /// <summary>
        /// ノーツが編集可能かどうかを示す値を設定します。
        /// </summary>
        public bool Editable
        {
            get { return editable; }
            set
            {
                editable = value;
                Cursor = value ? Cursors.Default : Cursors.No;
            }
        }

        /// <summary>
        /// 編集モードを設定します。
        /// </summary>
        public EditMode EditMode
        {
            get { return editMode; }
            set
            {
                editMode = value;
                EditModeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// 現在のTickを設定します。
        /// </summary>
        public int CurrentTick
        {
            get { return currentTick; }
            set
            {
                currentTick = value;
                if (currentTick < HeadTick || currentTick > TailTick)
                {
                    HeadTick = currentTick;
                    DragScroll?.Invoke(this, EventArgs.Empty);
                }
                Invalidate();
            }
        }

        /// <summary>
        /// 現在の選択範囲を設定します。
        /// </summary>
        public SelectionRange SelectedRange
        {
            get { return selectedRange; }
            set
            {
                selectedRange = value;
                SelectedRangeChanged?.Invoke(this, EventArgs.Empty);
                Invalidate();
            }
        }

        /// <summary>
        /// 追加するノート種別を設定します。
        /// </summary>
        public NoteType NewNoteType
        {
            get { return newNoteType; }
            set
            {
                int bits = (int)value;
                bool isSingle = bits != 0 && (bits & (bits - 1)) == 0;
                if (!isSingle) throw new ArgumentException("value", "value must be single bit.");
                newNoteType = value;
                // 変体は変体専用ボタンが NewNoteType 設定後に指定する
                newSlideVariant = SlideVariant.Normal;
                newHoldVariant = HoldVariant.Normal;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private FlickDirection newFlickDirection = FlickDirection.Left;

        /// <summary>
        /// 新たに追加するFLICKの方向を設定します。
        /// </summary>
        public FlickDirection NewFlickDirection
        {
            get { return newFlickDirection; }
            set
            {
                newFlickDirection = value;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private BulletVariant newBulletVariant = BulletVariant.NormalCircle;

        /// <summary>
        /// 新たに追加するBULLETの样式を設定します。
        /// </summary>
        public BulletVariant NewBulletVariant
        {
            get { return newBulletVariant; }
            set
            {
                newBulletVariant = value;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>手持 BULLET 时按住子弹多久进入调速状态。</summary>
        private static readonly TimeSpan BulletLongPressDelay = TimeSpan.FromMilliseconds(400);

        /// <summary>调速时滚轮每格改变的速度。</summary>
        private const decimal BulletSpeedWheelStep = 0.02m;

        private Bullet speedEditingBullet;
        private int bulletWheelDelta;

        /// <summary>长按进入调速状态的子弹（null = 不在调速中）。调速中滚轮改变它的速度，右边显示速度。</summary>
        private Bullet SpeedEditingBullet
        {
            get { return speedEditingBullet; }
            set
            {
                speedEditingBullet = value;
                bulletWheelDelta = 0;
            }
        }

        /// <summary>
        /// 手持过滤：开启时，音符的拖动/移动只作用于“手上”的种类（物件 / 轨道），避免误拖另一类音符。
        /// 关闭时（默认）为原版操作逻辑。剪切/粘贴/镜像不受此开关影响，始终按手上的种类执行（复制总是复制全部）。
        /// </summary>
        public bool FilterOperationsByHand { get; set; } = false;

        /// <summary>手持过滤开启，且手上有明确的种类（物件 / 轨道）。</summary>
        private bool IsHandFilterActive => FilterOperationsByHand && CurrentHand != HandKind.None;

        /// <summary>手持过滤开启时，是否允许拖动/移动指定种类的音符。</summary>
        private bool CanMoveByHand(HandKind kind) => !IsHandFilterActive || CurrentHand == kind;

        /// <summary>
        /// 手持过滤开启时，是否允许拖动指定 Slide 的点：在 <see cref="CanMoveByHand"/> 之上，
        /// 手持 SLIDE-Field 时只能动场地 Slide，手持其他 SLIDE（普通 / 激光 / 彩色线，含 Step / Curve）时不能动场地 Slide。
        /// </summary>
        private bool CanMoveSlideByHand(Slide slide)
        {
            if (!CanMoveByHand(HandKind.Track)) return false;
            if (!FilterOperationsByHand || NewNoteType != NoteType.Slide) return true;
            return slide.IsField == (NewSlideVariant == SlideVariant.Field);
        }

        /// <summary>
        /// 当前手上（NewNoteType）的种类。
        /// 物件：CHIP / LONG / BULLET；轨道：HOLD(含段落) / SLIDE(含场地、激光) / SLIDE-Curve / LINE / DAMAGE / BELL(ExTAP) / FLICK。
        /// </summary>
        public HandKind CurrentHand
        {
            get
            {
                switch (NewNoteType)
                {
                    case NoteType.LineChip:
                    case NoteType.LineLong:
                    case NoteType.Bullet:
                        return HandKind.Object;
                    case NoteType.Hold:
                    case NoteType.Slide:
                    case NoteType.Line:
                    case NoteType.Damage:
                    case NoteType.ExTap:
                    case NoteType.Flick:
                        return HandKind.Track;
                    default:
                        return HandKind.None;
                }
            }
        }

        /// <summary>BELL(ExTAP) の固定幅。</summary>
        public const int BellWidth = 1;

        /// <summary>
        /// FLICK の固定幅（9 lane）。
        /// </summary>
        public const int FlickWidth = 9;

        /// <summary>BELL / FLICK は幅固定。固定幅を返し、それ以外は 0。</summary>
        private static int GetFixedWidth(TappableBase note)
        {
            if (note is ExTap) return BellWidth;
            if (note is Flick) return FlickWidth;
            return 0;
        }

        private static bool IsFixedWidthNote(TappableBase note)
        {
            return GetFixedWidth(note) > 0;
        }

        private LineKind newLineKind = LineKind.Red;
        private Color newLineColor = Core.Ongeki.OngekiColors.GetColor(0);

        /// <summary>
        /// 新たに追加するLineの種類を設定します。
        /// </summary>
        public LineKind NewLineKind
        {
            get { return newLineKind; }
            set
            {
                newLineKind = value;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// 新たに追加するLine(Kind = Other)の色を設定します。
        /// </summary>
        public Color NewLineColor
        {
            get { return newLineColor; }
            set { newLineColor = value; }
        }

        private int newColorfulColorId = 0;
        private Color newColorfulCustomColor = Color.White;

        /// <summary>
        /// 新たに追加する彩色线(SlideVariant.Colorful)の颜色 ID。<see cref="Core.Ongeki.OngekiColors.CustomColorId"/> で自定义颜色
        /// （<see cref="NewColorfulCustomColor"/>）。
        /// </summary>
        public int NewColorfulColorId
        {
            get { return newColorfulColorId; }
            set
            {
                newColorfulColorId = value;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>新たに追加する彩色线の自定义颜色。</summary>
        public Color NewColorfulCustomColor
        {
            get { return newColorfulCustomColor; }
            set
            {
                newColorfulCustomColor = value;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Lineの位置をレーン境界へスナップします。
        /// </summary>
        private float SnapLinePosition(float x)
        {
            float pos = (float)Math.Round(x / (UnitLaneWidth + BorderThickness));
            return Math.Min(Constants.LaneMaxExclusive, Math.Max(Constants.LaneMin, pos));
        }

        private HoldVariant newHoldVariant = HoldVariant.Normal;

        /// <summary>
        /// 新たに追加するHOLDの変体(N-key段落)を設定します。NewNoteType を変更すると Normal に戻ります。
        /// </summary>
        public HoldVariant NewHoldVariant
        {
            get { return newHoldVariant; }
            set
            {
                newHoldVariant = value;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private SlideVariant newSlideVariant = SlideVariant.Normal;

        /// <summary>
        /// 新たに追加するSlideの変体を設定します。NewNoteType を変更すると Normal に戻ります。
        /// </summary>
        public SlideVariant NewSlideVariant
        {
            get { return newSlideVariant; }
            set
            {
                newSlideVariant = value;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// 新たに追加するSlideのStepノートの種類。SLIDE / SLIDE-Step / SLIDE-Curve の各ツールに対応します。
        /// SLIDE 以外のツールに切り替えても保持されます。
        /// </summary>
        public SlideStepMode NewSlideStepMode => newSlideStepMode;

        /// <summary>新たに追加するSlideのStepノートが可視かどうか。</summary>
        public bool IsNewSlideStepVisible => newSlideStepMode != SlideStepMode.Hidden;

        /// <summary>新たに追加するSlideのStepノートがベジェ制御点かどうか。</summary>
        public bool IsNewSlideStepCurve => newSlideStepMode == SlideStepMode.Curve;

        /// <summary>
        /// SLIDE 系ツールを選択します。<see cref="NewNoteType"/>・<see cref="NewSlideStepMode"/>・<see cref="NewSlideVariant"/> を
        /// 同時に設定し、<see cref="NewNoteTypeChanged"/> は一度だけ発生します。
        /// </summary>
        public void SelectSlideTool(SlideStepMode mode, SlideVariant variant = SlideVariant.Normal)
        {
            newNoteType = NoteType.Slide;
            newSlideStepMode = mode;
            newSlideVariant = variant;
            newHoldVariant = HoldVariant.Normal;
            NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>新たに追加するSlideのStepノートが RGB 手柄かどうか（SLIDE-RGB）。</summary>
        public bool IsNewSlideStepRgb => newSlideStepMode == SlideStepMode.Rgb;

        /// <summary>
        /// 新たに追加するStepノートの曲線タイプ。SLIDE-Curve は Curve（Symmetry / Fit / Stair / Function は制御点クリックで切り替え）、
        /// SLIDE-RGB は Rgb（无：三本とも別々に弯曲；クリックで 红 / 绿 / 蓝 / 红绿 / 绿蓝 / 红蓝 に切り替え）。
        /// </summary>
        private SlideCurveType NewSlideStepCurveType
        {
            get
            {
                if (IsNewSlideStepCurve) return SlideCurveType.Curve;
                if (IsNewSlideStepRgb) return SlideCurveType.Rgb;
                return SlideCurveType.None;
            }
        }

        /// <summary>
        /// SLIDE-Curve / SLIDE-RGB ツールが選択されているかどうか（ツールバーの選択状態と同じ判定）。
        /// </summary>
        private bool IsSlideCurveToolActive
        {
            get { return NewNoteType.HasFlag(NoteType.Slide) && (IsNewSlideStepCurve || IsNewSlideStepRgb); }
        }

        /// <summary>
        /// Slide の曲線をベイクした結果（絶対Tick/Lane/Width、Tick昇順）。スクロール・ズームでは無効化されない。
        /// ベイク自体は <see cref="Slide.GetBakedSteps"/> がキャッシュしている（バインド音符の位置・エクスポートと同じ結果）。
        /// </summary>
        private sealed class BakedCurve
        {
            public IReadOnlyList<Slide.StepTap> Source;
            public int[] Ticks;
            public float[] Lanes;
            public float[] Widths;
        }

        private readonly ConditionalWeakTable<Slide, BakedCurve> bakedCurves = new ConditionalWeakTable<Slide, BakedCurve>();

        private BakedCurve GetBakedCurve(Slide slide)
        {
            var steps = slide.GetBakedSteps();
            BakedCurve c;
            if (bakedCurves.TryGetValue(slide, out c) && c.Source == steps) return c;

            int n = steps.Count + 1;
            c = new BakedCurve { Source = steps, Ticks = new int[n], Lanes = new float[n], Widths = new float[n] };
            c.Ticks[0] = slide.StartTick;
            c.Lanes[0] = slide.StartLaneIndex;
            c.Widths[0] = slide.StartWidth;
            for (int i = 0; i < steps.Count; i++)
            {
                c.Ticks[i + 1] = steps[i].Tick;
                c.Lanes[i + 1] = steps[i].LaneIndex;
                c.Widths[i + 1] = steps[i].Width;
            }
            bakedCurves.Remove(slide);
            bakedCurves.Add(slide, c);
            return c;
        }

        /// <summary>
        /// scorePos 是否落在 Slide 画面上的本体里（右键选中、加中继点共用）。
        /// 有曲线手柄时按烘焙后的曲线判定（RGB 拆分的 Slide 还要测各条单色线），不必点到手柄围成的控制多边形；
        /// Fit Slide 以模板编辑，仍按台阶点折线判定。
        /// </summary>
        private bool SlideBodyContains(Slide slide, PointF scorePos)
        {
            float unit = UnitLaneWidth + BorderThickness;
            bool segmentContains(float lane1, float width1, int tick1, float lane2, float width2, int tick2)
            {
                float y1 = GetYPositionFromTick(tick1), y2 = GetYPositionFromTick(tick2);
                if (scorePos.Y < Math.Min(y1, y2) || scorePos.Y > Math.Max(y1, y2)) return false;
                using (var path = NoteGraphics.GetSlideBackgroundPath(unit * width1 - BorderThickness, unit * width2 - BorderThickness, unit * lane1, y1, unit * lane2, y2))
                {
                    return path.PathPoints.ContainsPoint(scorePos);
                }
            }
            bool stepsContain(IList<Slide.TapBase> points)
            {
                for (int i = 0; i < points.Count - 1; i++)
                {
                    if (segmentContains(points[i].LaneIndex, points[i].Width, points[i].Tick, points[i + 1].LaneIndex, points[i + 1].Width, points[i + 1].Tick)) return true;
                }
                return false;
            }

            if (slide.IsFit || !slide.StepNotes.Any(p => p.IsCurve))
                return stepsContain(new Slide.TapBase[] { slide.StartNote }.Concat(slide.StepNotes.OrderBy(q => q.Tick)).ToList());

            var baked = GetBakedCurve(slide);
            for (int i = 0; i < baked.Ticks.Length - 1; i++)
            {
                if (segmentContains(baked.Lanes[i], baked.Widths[i], baked.Ticks[i], baked.Lanes[i + 1], baked.Widths[i + 1], baked.Ticks[i + 1])) return true;
            }

            if (slide.IsRgbSplit)
            {
                foreach (var strand in slide.GetRgbStrands().Values)
                {
                    if (stepsContain(new Slide.TapBase[] { strand.StartNote }.Concat(strand.StepNotes.OrderBy(q => q.Tick)).ToList())) return true;
                }
            }
            return false;
        }

        /// <summary>ticks[i] &gt;= tick となる最初の i（無ければ Length）を返します。</summary>
        private static int LowerBound(int[] ticks, int tick)
        {
            int lo = 0, hi = ticks.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (ticks[mid] < tick) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>
        /// Fit モード下生成两条交叉编织的预览路径。
        /// </summary>
        /// <param name="allStepTaps">スライドの全 StepTap リスト</param>
        /// <returns>两条 Slide 的折线路径（相对坐标）</returns>
        public List<List<SlideStepElement>> CalculateFitZigzagPoints(List<Slide.StepTap> allStepTaps, int startLaneIndex, int startWidth)
        {
            var slide = new Slide();
            slide.SetPosition(startLaneIndex, startWidth);
            foreach (var s in allStepTaps)
            {
                var step = new Slide.StepTap(slide);
                step.TickOffset = s.TickOffset;
                step.IsVisible = s.IsVisible;
                step.CurveType = s.CurveType;
                step.SetPosition(s.LaneIndexOffset, s.WidthChange);
                slide.StepNotes.Add(step);
            }
            return slide.BakeFitZigzag()
                .Select(strand => strand.StepNotes
                    .OrderBy(p => p.TickOffset)
                    .Select(p => new SlideStepElement
                    {
                        Point = new PointF(p.LaneIndexOffset, p.TickOffset),
                        Width = p.WidthChange
                    })
                    .ToList())
                .ToList();
        }

        /// <summary>
        /// 新建 CRUSH 时使用的快速变体预设，对应工具栏 CRUSH 下拉菜单。
        /// </summary>
        public CrushVariantKind CrushVariant
        {
            get { return crushVariant; }
            set
            {
                crushVariant = value;
                CrushVariantChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// 根据当前 CRUSH 变体取新建用初始参数。
        /// </summary>
        /// <returns>初始长度(tick)、该 CRUSH 的量化 Tick（0=不自动生成）、起始/结束高度。</returns>
        private (int initialDuration, int quantize, float startHeight, float endHeight) GetCrushVariantParameters()
        {
            int editorQuantize = (int)QuantizeTick;

            switch (CrushVariant)
            {
                // A：长度5、量化5（384分音）、宽度继承编辑器、高度 1→5
                case CrushVariantKind.A:
                    return (5, 192000, 5, 5);

                // B：长度25、量化5、宽度继承编辑器、高度 3→8
                case CrushVariantKind.B:
                    return (25, 5, 3, 8);

                // C：长度可拖动、量化0（不自动生成物量）、高度默认5
                case CrushVariantKind.C:
                    return (editorQuantize * 4, 0, 5, 5);

                // 默认（不变体）：同编辑器原有行为
                default:
                    return (editorQuantize * 4, editorQuantize, 1, 1);
            }
        }

        /// <summary>
        /// 選択範囲モードで拡張レーン領域（-16〜-1、16〜23）への選択を許可するかどうかを指定します。
        /// </summary>
        public bool AllowOutOfBoundsSelection { get; set; }

        /// <summary>
        /// ノート幅に対するノート端の当たり判定に含める割合を設定します。
        /// </summary>
        public float EdgeHitWidthRate { get; set; } = 0.2f;

        /// <summary>
        /// ノート端の当たり判定幅の下限を取得します。
        /// </summary>
        public float MinimumEdgeHitWidth => UnitLaneWidth * 0.4f;

        protected int LastWidth { get; set; } = 4;

        /// <summary>新建场地 Slide 时沿用的宽度。与其他音符（含普通 Slide）的 <see cref="LastWidth"/> 分开记忆，互不影响。</summary>
        protected int LastFieldWidth { get; set; } = Constants.LanesCount;

        /// <summary>新建普通 Slide（含彩色线、激光）时沿用的宽度，默认 6。与 TAP / HOLD 等的 <see cref="LastWidth"/> 分开记忆。</summary>
        protected int LastSlideWidth { get; set; } = 6;

        /// <summary>记住刚编辑过的 Slide 的宽度：场地 Slide 记到 <see cref="LastFieldWidth"/>，其余记到 <see cref="LastSlideWidth"/>。</summary>
        private void RememberSlideWidth(Slide slide)
        {
            if (slide.IsField) LastFieldWidth = slide.StartWidth;
            else LastSlideWidth = slide.StartWidth;
        }

        public NoteCollection Notes { get; private set; } = new NoteCollection(new Core.NoteCollection());

        public EventCollection ScoreEvents { get; set; } = new EventCollection();

        protected OperationManager OperationManager { get; }

        /// <summary>背景色(場地の内外とも灰色)。黒い場地は場地Slideの範囲のみ。</summary>
        public static readonly Color FieldBackColor = Color.FromArgb(96, 96, 96);

        protected CompositeDisposable Subscriptions { get; } = new CompositeDisposable();

        private Dictionary<Score, NoteCollection> NoteCollectionCache { get; } = new Dictionary<Score, NoteCollection>();

        public NoteView(OperationManager manager)
        {
            InitializeComponent();
            this.DoubleBuffered = true;
            this.BackColor = FieldBackColor;
            this.SetStyle(ControlStyles.ResizeRedraw, true);
            this.SetStyle(ControlStyles.Opaque, true);

            OperationManager = manager;

            QuantizeTick = UnitBeatTick;

            colorProfile = new ColorProfile()
            {
                BorderColor = new GradientColor(Color.FromArgb(160, 160, 160), Color.FromArgb(208, 208, 208)),
                TapColor = new GradientColor(Color.FromArgb(138, 0, 0), Color.FromArgb(255, 128, 128)),
                ExTapColor = new GradientColor(Color.FromArgb(204, 192, 0), Color.FromArgb(255, 236, 68)),
                FlickColor = Tuple.Create(new GradientColor(Color.FromArgb(68, 68, 68), Color.FromArgb(186, 186, 186)), new GradientColor(Color.FromArgb(0, 96, 138), Color.FromArgb(122, 216, 252))),
                DamageColor = new GradientColor(Color.FromArgb(8, 8, 116), Color.FromArgb(22, 40, 180)),
                HoldColor = new GradientColor(Color.FromArgb(196, 86, 0), Color.FromArgb(244, 156, 102)),
                HoldBackgroundColor = new GradientColor(Color.FromArgb(196, 166, 44, 168), Color.FromArgb(196, 216, 216, 0)),
                SlideColor = new GradientColor(Color.Transparent, Color.Transparent),
                SlideLineColor = Color.FromArgb(0, 200, 0),
                SlideBackgroundColor = new GradientColor(Color.FromArgb(196, 166, 44, 168), Color.FromArgb(196, 0, 164, 146)),
                SlideCurveColor = new GradientColor(Color.FromArgb(192, 0, 192), Color.FromArgb(255, 0, 255)),
                CrushColor = new GradientColor(Color.FromArgb(128, 0, 128), Color.FromArgb(200, 0, 200)),
                CrushLineColor = Color.FromArgb(160, 0, 160),
            };

            InitializeHandlers();
        }

        private void InitializeHandlers()
        {
            var mouseDown = this.MouseDownAsObservable();
            var mouseMove = this.MouseMoveAsObservable();
            var mouseUp = this.MouseUpAsObservable();

            // マウスをクリックしているとき以外
            var mouseMoveSubscription = mouseMove.TakeUntil(mouseDown).Concat(mouseMove.SkipUntil(mouseUp).TakeUntil(mouseDown).Repeat())
                .Where(p => EditMode == EditMode.Edit && Editable)
                .Do(p =>
                {
                    var pos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(p.Location);
                    int tailTick = TailTick;
                    bool visibleTick(int t) => t >= HeadTick && t <= tailTick;

                    // BULLET は最上層に描画されるので最初に判定（Damage 上で横方向にのみ動かせる）
                    if (CanMoveByHand(HandKind.Object) && HitTestBullet(pos) != null)
                    {
                        Cursor = Cursors.SizeWE;
                        return;
                    }

                    var shortNotes = Enumerable.Empty<TappableBase>()
                        .Concat(CanMoveByHand(HandKind.Track) ? EditableDamages.Reverse() : Enumerable.Empty<Damage>())
                        .Concat(Notes.Taps.Reverse())
                        .Where(q => visibleTick(q.Tick))
                        .Select(q => GetClickableRectFromNotePosition(q.Tick, q.LaneIndex, q.Width));

                    // BELL / FLICK は幅固定なので端をつかんでも移動のみ（轨道组）
                    if (CanMoveByHand(HandKind.Track))
                    {
                        var fixedWidthNotes = Enumerable.Empty<TappableBase>()
                            .Concat(Notes.ExTaps.Reverse())
                            .Concat(Notes.Flicks.Reverse())
                            .Where(q => visibleTick(q.Tick))
                            .Select(q => GetClickableRectFromNotePosition(q));
                        foreach (RectangleF rect in fixedWidthNotes)
                        {
                            if (!rect.Contains(pos)) continue;
                            Cursor = Cursors.SizeAll;
                            return;
                        }
                    }

                    var slides = CanMoveByHand(HandKind.Track)
                        ? Notes.Slides.Reverse().Where(CanMoveSlideByHand)
                            .SelectMany(q => q.StepNotes.Where(r => !IsHiddenJoint(r)).OrderByDescending(r => r.TickOffset).Concat(new LongNoteTapBase[] { q.StartNote }))
                            .Where(q => visibleTick(q.Tick))
                            .Select(q => GetClickableRectFromNotePosition(q.Tick, q.LaneIndex, q.Width))
                        : Enumerable.Empty<RectangleF>();

                    foreach (RectangleF rect in shortNotes.Concat(slides))
                    {
                        if (!rect.Contains(pos)) continue;
                        RectangleF left = rect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                        RectangleF right = rect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                        Cursor = (left.Contains(pos) || right.Contains(pos)) ? Cursors.SizeWE : Cursors.SizeAll;
                        return;
                    }

                    if (CanMoveByHand(HandKind.Track))
                    {
                        foreach (var hold in Notes.Holds.Reverse())
                        {
                            if (GetClickableRectFromNotePosition(hold.EndNote.Tick, hold.LaneIndex, hold.Width).Contains(pos))
                            {
                                Cursor = Cursors.SizeNS;
                                return;
                            }

                            RectangleF rect = GetClickableRectFromNotePosition(hold.StartTick, hold.LaneIndex, hold.Width);
                            if (!rect.Contains(pos)) continue;
                            RectangleF left = rect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                            RectangleF right = rect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                            Cursor = (left.Contains(pos) || right.Contains(pos)) ? Cursors.SizeWE : Cursors.SizeAll;
                            return;
                        }
                    }

                    foreach (var crush in Notes.Crushes.Reverse())
                    {
                        if (crush.CrushLanes.Count == 0) continue;

                        var lane = crush.CrushLanes[0];
                        RectangleF endRect = GetClickableRectFromNotePosition(lane.EndTick, lane.EndLaneIndex, lane.EndWidth);
                        if (endRect.Contains(pos))
                        {
                            RectangleF left = endRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                            RectangleF right = endRect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                            Cursor = (left.Contains(pos) || right.Contains(pos)) ? Cursors.SizeWE : Cursors.SizeNS;
                            return;
                        }

                        RectangleF startRect = GetClickableRectFromNotePosition(lane.StartTick, lane.StartLaneIndex, lane.StartWidth);
                        if (!startRect.Contains(pos)) continue;
                        RectangleF startLeft = startRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                        RectangleF startRight = startRect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                        Cursor = (startLeft.Contains(pos) || startRight.Contains(pos)) ? Cursors.SizeWE : Cursors.SizeAll;
                        return;
                    }

                    // SLA 节点光标检测
                    foreach (var sla in Notes.Slas.Reverse())
                    {
                        if (GetClickableRectFromNotePosition(sla.EndTick, sla.LaneIndex, sla.Width).Contains(pos))
                        {
                            Cursor = Cursors.SizeNS;
                            return;
                        }

                        RectangleF rect = GetClickableRectFromNotePosition(sla.StartTick, sla.LaneIndex, sla.Width);
                        if (!rect.Contains(pos)) continue;
                        RectangleF left = rect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                        RectangleF right = rect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                        Cursor = (left.Contains(pos) || right.Contains(pos)) ? Cursors.SizeWE : Cursors.SizeAll;
                        return;
                    }

                    Cursor = Cursors.Default;
                })
                .Subscribe();

            var dragSubscription = mouseDown
                .SelectMany(p => mouseMove.TakeUntil(mouseUp).TakeUntil(mouseUp)
                    .CombineLatest(Observable.Interval(TimeSpan.FromMilliseconds(200)).TakeUntil(mouseUp), (q, r) => q)
                    .Sample(TimeSpan.FromMilliseconds(200), new ControlScheduler(this))
                    .Do(q =>
                    {
                        // コントロール端にドラッグされたらスクロールする
                        if (q.Y <= ClientSize.Height * 0.1)
                        {
                            HeadTick += UnitBeatTick;
                            DragScroll?.Invoke(this, EventArgs.Empty);
                        }
                        else if (q.Y >= ClientSize.Height * 0.9)
                        {
                            HeadTick -= HeadTick + PaddingHeadTick < UnitBeatTick ? HeadTick + PaddingHeadTick : UnitBeatTick;
                            DragScroll?.Invoke(this, EventArgs.Empty);
                        }
                    })).Subscribe();

            var editSubscription = mouseDown
                .Where(p => Editable)
                .Where(p => p.Button == MouseButtons.Left && EditMode == EditMode.Edit)
                .SelectMany(p =>
                {
                    int tailTick = TailTick;
                    var from = p.Location;
                    Matrix matrix = GetDrawingMatrix(new Matrix());
                    matrix.Invert();
                    PointF scorePos = matrix.TransformPoint(p.Location);

                    // そもそも描画領域外であれば何もしない
                    // 曲线控制点（手柄）不限制可动范围，拖出轨道范围后仍要能点中：点中手柄时不受此限制
                    RectangleF scoreRect = new RectangleF(Constants.LaneMin * (UnitLaneWidth + BorderThickness), GetYPositionFromTick(HeadTick), LaneWidth, GetYPositionFromTick(TailTick) - GetYPositionFromTick(HeadTick));
                    bool hitsCurveHandle = CanMoveByHand(HandKind.Track) && Notes.Slides
                        .Where(q => q.StartTick <= tailTick && q.StartTick + q.GetDuration() >= HeadTick && CanMoveSlideByHand(q))
                        .SelectMany(q => q.StepNotes)
                        .Any(q => q.IsCurve && !IsHiddenJoint(q) && GetClickableRectFromNotePosition(q.Tick, q.LaneIndex, q.Width).Contains(scorePos));
                    if (!scoreRect.Contains(scorePos) && !hitsCurveHandle) return Observable.Empty<MouseEventArgs>();

                    IObservable<MouseEventArgs> moveTappableNoteHandler(TappableBase note)
                    {
                        int beforeLaneIndex = note.LaneIndex;
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                note.Tick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), 0);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                int laneIndex = beforeLaneIndex + xdiff;
                                note.LaneIndex = Math.Min(Constants.LaneMaxExclusive - note.Width, Math.Max(Constants.LaneMin, laneIndex));
                                Cursor.Current = Cursors.SizeAll;
                            })
                            .Finally(() => Cursor.Current = Cursors.Default);
                    }

                    IObservable<MouseEventArgs> tappableNoteLeftThumbHandler(TappableBase note)
                    {
                        var beforePos = new ChangeShortNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                // laneIndex + width 在左拇指操作中保持为常量 beforePos.LaneIndex + beforePos.Width
                                int sum = beforePos.LaneIndex + beforePos.Width;
                                int minLane = Constants.LaneMin;
                                int maxLane = sum - 1; // width >= 1 需要
                                xdiff = Math.Min(beforePos.Width - 1, Math.Max(minLane - beforePos.LaneIndex, xdiff));
                                int laneIndex = beforePos.LaneIndex + xdiff;
                                int width = sum - laneIndex;
                                // 最终 clamp 确保两组约束同时满足
                                laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                width = Math.Min(Constants.LaneMaxExclusive - laneIndex, Math.Max(1, width));
                                laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                note.SetPosition(laneIndex, width);
                                Cursor.Current = Cursors.SizeWE;
                            })
                            .Finally(() =>
                            {
                                Cursor.Current = Cursors.Default;
                                LastWidth = note.Width;
                            });
                    }

                    IObservable<MouseEventArgs> tappableNoteRightThumbHandler(TappableBase note)
                    {
                        int beforeWidth = note.Width;
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                int width = beforeWidth + xdiff;
                                note.Width = Math.Min(Constants.LaneMaxExclusive - note.LaneIndex, Math.Max(1, width));
                                Cursor.Current = Cursors.SizeWE;
                            })
                            .Finally(() =>
                            {
                                Cursor.Current = Cursors.Default;
                                LastWidth = note.Width;
                            });
                    }


                    IObservable<MouseEventArgs> shortNoteHandler(TappableBase note)
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(note);
                        bool resizable = !IsFixedWidthNote(note);
                        // ノートの左側
                        if (resizable && rect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            var beforePos = new ChangeShortNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                            var bulletsBefore = CaptureBulletsOn(note);
                            return KeepBulletsOnDamage(note, tappableNoteLeftThumbHandler(note))
                                .Finally(() =>
                                {
                                    var afterPos = new ChangeShortNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(WithBulletChanges(new ChangeShortNoteWidthOperation(note, beforePos, afterPos), bulletsBefore));
                                });
                        }

                        // ノートの右側
                        if (resizable && rect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            var beforePos = new ChangeShortNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                            var bulletsBefore = CaptureBulletsOn(note);
                            return KeepBulletsOnDamage(note, tappableNoteRightThumbHandler(note))
                                .Finally(() =>
                                {
                                    var afterPos = new ChangeShortNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(WithBulletChanges(new ChangeShortNoteWidthOperation(note, beforePos, afterPos), bulletsBefore));
                                });
                        }

                        // ノート本体
                        if (rect.Contains(scorePos))
                        {
                            var beforePos = new MoveShortNoteOperation.NotePosition(note.Tick, note.LaneIndex);
                            return moveTappableNoteHandler(note)
                                .Finally(() =>
                                {
                                    var afterPos = new MoveShortNoteOperation.NotePosition(note.Tick, note.LaneIndex);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveShortNoteOperation(note, beforePos, afterPos));
                                });
                        }

                        return null;
                    }

                    IObservable<MouseEventArgs> holdDurationHandler(Hold hold)
                    {
                        return mouseMove.TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                hold.Duration = (int)Math.Max(QuantizeTick, GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)) - hold.StartTick);
                                Cursor.Current = Cursors.SizeNS;
                            })
                            .Finally(() => Cursor.Current = Cursors.Default);
                    }

                    IObservable<MouseEventArgs> lineDragHandler(Line line, LineStep step)
                    {
                        return mouseMove.TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                step.TickOffset = (int)Math.Max(QuantizeTick, GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)) - line.StartTick);
                                step.PositionOffset = SnapLinePosition(currentScorePos.X) - line.Position;
                                Invalidate();
                                Cursor.Current = Cursors.SizeNS;
                            })
                            .Finally(() => Cursor.Current = Cursors.Default);
                    }

                    IObservable<MouseEventArgs> slaDurationHandler(SlaNote sla)
                    {
                        return mouseMove.TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                sla.Duration = (int)Math.Max(QuantizeTick, GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)) - sla.StartTick);
                                Invalidate();
                                Cursor.Current = Cursors.SizeNS;
                            })
                            .Finally(() => Cursor.Current = Cursors.Default);
                    }

                    // 曲线控制点（手柄）不限制可动范围（与 Core 一致，只对非曲线 StepTap 验证）
                    bool isStepWithinLanes(Slide.StepTap step, int laneIndexOffset, int widthChange) =>
                        step.IsCurve || Slide.StepTap.IsWithinLanes(step.ParentNote.StartLaneIndex + laneIndexOffset, step.ParentNote.StartWidth + widthChange);

                    IObservable<MouseEventArgs> leftSlideStepNoteHandler(Slide.StepTap step)
                    {
                        var beforeStepPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);

                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                // 左端可越过右端（宽度变为 0 或负数）；拖出轨道范围时往回收到范围内
                                while (xdiff != 0 && !isStepWithinLanes(step, beforeStepPos.LaneIndexOffset + xdiff, beforeStepPos.WidthChange - xdiff))
                                    xdiff -= Math.Sign(xdiff);
                                step.SetPosition(beforeStepPos.LaneIndexOffset + xdiff, beforeStepPos.WidthChange - xdiff);
                                Cursor.Current = Cursors.SizeWE;
                            })
                            .Finally(() =>
                            {
                                Cursor.Current = Cursors.Default;
                                var afterPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);
                                if (beforeStepPos == afterPos) return;
                                OperationManager.Push(new MoveSlideStepNoteOperation(step, beforeStepPos, afterPos));
                            });
                    }

                    IObservable<MouseEventArgs> rightSlideStepNoteHandler(Slide.StepTap step)
                    {
                        var beforeStepPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);

                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                // 右端可越过左端（宽度变为 0 或负数）；拖出轨道范围时往回收到范围内
                                while (xdiff != 0 && !isStepWithinLanes(step, beforeStepPos.LaneIndexOffset, beforeStepPos.WidthChange + xdiff))
                                    xdiff -= Math.Sign(xdiff);
                                step.WidthChange = beforeStepPos.WidthChange + xdiff;
                                Cursor.Current = Cursors.SizeWE;
                            })
                            .Finally(() =>
                            {
                                Cursor.Current = Cursors.Default;
                                var afterPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);
                                if (beforeStepPos == afterPos) return;
                                OperationManager.Push(new MoveSlideStepNoteOperation(step, beforeStepPos, afterPos));
                            });
                    }

                    // 挿入時のハンドラにも流用するのでFinallyつけられない
                        IObservable<MouseEventArgs> moveSlideStepNoteHandler(Slide.StepTap step)
                        {
                            if (step == null)
                                return Observable.Empty<MouseEventArgs>();
                        var beforeStepPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);
                        var offsets = new HashSet<int>(step.ParentNote.StepNotes.Select(q => q.TickOffset));
                        bool isMaxOffsetStep = step.TickOffset == offsets.Max();
                        offsets.Remove(step.TickOffset);
                        int maxOffset = offsets.OrderByDescending(q => q).FirstOrDefault();
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int offset = GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)) - step.ParentNote.StartTick;
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                int laneIndexOffset = beforeStepPos.LaneIndexOffset + xdiff;
                                // 宽度可为 0 或负数：按两端中较左/较右的一端夹到轨道范围内；曲线控制点（手柄）不限制
                                if (!step.IsCurve)
                                    laneIndexOffset = Math.Min(Constants.LaneMaxExclusive - step.ParentNote.StartLaneIndex - Math.Max(0, step.Width),
                                        Math.Max(Constants.LaneMin - step.ParentNote.StartLaneIndex - Math.Min(0, step.Width), laneIndexOffset));
                                step.LaneIndexOffset = laneIndexOffset;
                                // 最終Step以降に移動はさせないし同じTickに置かせもしない
                                if ((!isMaxOffsetStep && offset > maxOffset) || offsets.Contains(offset) || offset <= 0) return;
                                // 最終Stepは手前のStepより前に動かさない……
                                if (isMaxOffsetStep && offset <= maxOffset) return;
                                step.TickOffset = offset;
                                Cursor.Current = Cursors.SizeAll;
                            });
                    }

                    // SLIDE-Curve / SLIDE-RGB 工具下单击（未移动）曲线手柄：Curve 系按 Curve → Symmetry → Fit → Stair → Function 切换，
                    // RGB 系按 无 → 红 → 绿 → 蓝 → 红绿 → 绿蓝 → 红蓝 切换（场地 Slide：无 → 左墙 → 右墙）
                    IObservable<MouseEventArgs> withCurveTypeCycle(IObservable<MouseEventArgs> handler, Slide.StepTap step)
                    {
                        if (!IsSlideCurveToolActive || !step.IsCurve) return handler;
                        var beforeStepPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);
                        return handler.Finally(() =>
                        {
                            var afterPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);
                            if (beforeStepPos != afterPos) return;
                            OperationManager.InvokeAndPush(new ChangeSlideStepCurveTypeOperation(step, step.CurveType, SlideCurveTypes.Next(step.CurveType, step.ParentNote.IsField)));
                            Invalidate();
                        });
                    }

                    IObservable<MouseEventArgs> slideHandler(Slide slide)
                    {
                        foreach (var step in slide.StepNotes.Where(q => !IsHiddenJoint(q)).OrderByDescending(q => q.TickOffset))
                        {
                            RectangleF stepRect = GetClickableRectFromNotePosition(step.Tick, step.LaneIndex, step.Width);
                            var beforeStepPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);

                            if (stepRect.Contains(scorePos))
                            {
                                // 宽度为负时右端在左侧，画面左边对应右端；宽度为 0 时两端重合，按左端处理
                                bool flipped = step.Width < 0;
                                if (stepRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                                {
                                    return withCurveTypeCycle(flipped ? rightSlideStepNoteHandler(step) : leftSlideStepNoteHandler(step), step);
                                }

                                if (stepRect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                                {
                                    return withCurveTypeCycle(flipped ? leftSlideStepNoteHandler(step) : rightSlideStepNoteHandler(step), step);
                                }

                                if (stepRect.Contains(scorePos))
                                {
                                    return withCurveTypeCycle(moveSlideStepNoteHandler(step)
                                        .Finally(() =>
                                        {
                                            Cursor.Current = Cursors.Default;
                                            var afterPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);
                                            if (beforeStepPos == afterPos) return;
                                            OperationManager.Push(new MoveSlideStepNoteOperation(step, beforeStepPos, afterPos));
                                        }), step);
                                }
                            }
                        }

                        RectangleF startRect = GetClickableRectFromNotePosition(slide.StartNote.Tick, slide.StartNote.LaneIndex, slide.StartNote.Width);

                        // 起点宽度须 >= 1，中继点宽度可为 0 或负数；拖出合法范围时把 xdiff 往回收到合法位置
                        var beforePos = new MoveSlideOperation.NotePosition(slide.StartTick, slide.StartLaneIndex, slide.StartWidth);
                        if (startRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    while (xdiff != 0 && !slide.IsValidPosition(beforePos.StartLaneIndex + xdiff, beforePos.StartWidth - xdiff))
                                        xdiff -= Math.Sign(xdiff);
                                    slide.SetPosition(beforePos.StartLaneIndex + xdiff, beforePos.StartWidth - xdiff);
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    RememberSlideWidth(slide);
                                    var afterPos = new MoveSlideOperation.NotePosition(slide.StartTick, slide.StartLaneIndex, slide.StartWidth);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveSlideOperation(slide, beforePos, afterPos));
                                });
                        }

                        if (startRect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    while (xdiff != 0 && !slide.IsValidPosition(beforePos.StartLaneIndex, beforePos.StartWidth + xdiff))
                                        xdiff -= Math.Sign(xdiff);
                                    slide.StartWidth = beforePos.StartWidth + xdiff;
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    RememberSlideWidth(slide);
                                    var afterPos = new MoveSlideOperation.NotePosition(slide.StartTick, slide.StartLaneIndex, slide.StartWidth);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveSlideOperation(slide, beforePos, afterPos));
                                });
                        }

                        if (startRect.Contains(scorePos))
                        {
                            int beforeLaneIndex = slide.StartNote.LaneIndex;
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    slide.StartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), 0);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    while (xdiff != 0 && !slide.IsValidPosition(beforeLaneIndex + xdiff, slide.StartWidth))
                                        xdiff -= Math.Sign(xdiff);
                                    slide.StartLaneIndex = beforeLaneIndex + xdiff;
                                    Cursor.Current = Cursors.SizeAll;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    RememberSlideWidth(slide);
                                    var afterPos = new MoveSlideOperation.NotePosition(slide.StartTick, slide.StartLaneIndex, slide.StartWidth);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveSlideOperation(slide, beforePos, afterPos));
                                });
                        }

                        return null;
                    }

                    IObservable<MouseEventArgs> slaHandler(SlaNote sla)
                    {
                        // SLA length change (end rect)
                        if (GetClickableRectFromNotePosition(sla.EndTick, sla.LaneIndex, sla.Width).Contains(scorePos))
                        {
                            int beforeDuration = sla.Duration;
                            return slaDurationHandler(sla)
                                .Finally(() =>
                                {
                                    if (beforeDuration == sla.Duration) return;
                                    OperationManager.Push(new ChangeSlaNoteDurationOperation(sla, beforeDuration, sla.Duration));
                                });
                        }

                        RectangleF startRect = GetClickableRectFromNotePosition(sla.StartTick, sla.LaneIndex, sla.Width);
                        var beforePos = new MoveSlaNoteOperation.NotePosition(sla.StartTick, sla.LaneIndex, sla.Width);

                        if (startRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    int sum = beforePos.LaneIndex + beforePos.Width;
                                    xdiff = Math.Min(beforePos.Width - 1, Math.Max(Constants.LaneMin - beforePos.LaneIndex, xdiff));
                                    int laneIndex = beforePos.LaneIndex + xdiff;
                                    int width = sum - laneIndex;
                                    laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                    width = Math.Min(Constants.LaneMaxExclusive - laneIndex, Math.Max(1, width));
                                    laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                    sla.SetPosition(laneIndex, width);
                                    Invalidate();
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = sla.Width;
                                    var afterPos = new MoveSlaNoteOperation.NotePosition(sla.StartTick, sla.LaneIndex, sla.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveSlaNoteOperation(sla, beforePos, afterPos));
                                });
                        }

                        if (startRect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    sla.Width = Math.Min(Constants.LaneMaxExclusive - sla.LaneIndex, Math.Max(1, beforePos.Width + xdiff));
                                    Invalidate();
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = sla.Width;
                                    var afterPos = new MoveSlaNoteOperation.NotePosition(sla.StartTick, sla.LaneIndex, sla.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveSlaNoteOperation(sla, beforePos, afterPos));
                                });
                        }

                        if (startRect.Contains(scorePos))
                        {
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    sla.StartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), 0);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    int laneIndex = beforePos.LaneIndex + xdiff;
                                    sla.LaneIndex = Math.Min(Constants.LaneMaxExclusive - sla.Width, Math.Max(Constants.LaneMin, laneIndex));
                                    Cursor.Current = Cursors.SizeAll;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = sla.Width;
                                    var afterPos = new MoveSlaNoteOperation.NotePosition(sla.StartTick, sla.LaneIndex, sla.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveSlaNoteOperation(sla, beforePos, afterPos));
                                });
                        }

                        return null;
                    }

                    IObservable<MouseEventArgs> holdHandler(Hold hold)
                    {
                        // HOLD長さ変更
                        if (GetClickableRectFromNotePosition(hold.EndNote.Tick, hold.LaneIndex, hold.Width).Contains(scorePos))
                        {
                            int beforeDuration = hold.Duration;
                            return holdDurationHandler(hold)
                                .Finally(() =>
                                {
                                    if (beforeDuration == hold.Duration) return;
                                    OperationManager.Push(new ChangeHoldDurationOperation(hold, beforeDuration, hold.Duration));
                                });
                        }

                        RectangleF startRect = GetClickableRectFromNotePosition(hold.StartTick, hold.LaneIndex, hold.Width);

                        var beforePos = new MoveHoldOperation.NotePosition(hold.StartTick, hold.LaneIndex, hold.Width);
                        if (startRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                int sum = beforePos.LaneIndex + beforePos.Width;
                                xdiff = Math.Min(beforePos.Width - 1, Math.Max(Constants.LaneMin - beforePos.LaneIndex, xdiff));
                                int laneIndex = beforePos.LaneIndex + xdiff;
                                int width = sum - laneIndex;
                                laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                width = Math.Min(Constants.LaneMaxExclusive - laneIndex, Math.Max(1, width));
                                laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                hold.SetPosition(laneIndex, width);
                                Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = hold.Width;
                                    var afterPos = new MoveHoldOperation.NotePosition(hold.StartTick, hold.LaneIndex, hold.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveHoldOperation(hold, beforePos, afterPos));
                                });
                        }

                        if (startRect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    int width = beforePos.Width + xdiff;
                                    hold.Width = Math.Min(Constants.LaneMaxExclusive - hold.LaneIndex, Math.Max(1, width));
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = hold.Width;
                                    var afterPos = new MoveHoldOperation.NotePosition(hold.StartTick, hold.LaneIndex, hold.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveHoldOperation(hold, beforePos, afterPos));
                                });
                        }

                        if (startRect.Contains(scorePos))
                        {
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    hold.StartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), 0);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    int laneIndex = beforePos.LaneIndex + xdiff;
                                    hold.LaneIndex = Math.Min(Constants.LaneMaxExclusive - hold.Width, Math.Max(Constants.LaneMin, laneIndex));
                                    Cursor.Current = Cursors.SizeAll;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = hold.Width;
                                    var afterPos = new MoveHoldOperation.NotePosition(hold.StartTick, hold.LaneIndex, hold.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new MoveHoldOperation(hold, beforePos, afterPos));
                                });
                        }

                        return null;
                    }

                    IObservable<MouseEventArgs> crushHandler(Crush crush)
                    {
                        if (crush.CrushLanes.Count == 0) return null;

                        // CRUSHの終了点（endRect）をクリック→長さ変更または幅変更
                        var endRect = GetClickableRectFromNotePosition(crush.CrushLanes[0].EndTick, crush.CrushLanes[0].EndLaneIndex, crush.CrushLanes[0].EndWidth);
                        if (endRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            int beforeWidth = crush.CrushLanes[0].EndWidth;
                            int beforeLaneIndex = crush.CrushLanes[0].EndLaneIndex;
                            var beforePos = new ChangeCrushEndPositionOperation.NotePosition(crush.EndTick, beforeLaneIndex, beforeWidth);
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    int sum = beforeLaneIndex + beforeWidth;
                                    xdiff = Math.Min(beforeWidth - 1, Math.Max(Constants.LaneMin - beforeLaneIndex, xdiff));
                                    int laneIndex = beforeLaneIndex + xdiff;
                                    int width = sum - laneIndex;
                                    laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                    width = Math.Min(Constants.LaneMaxExclusive - laneIndex, Math.Max(1, width));
                                    laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                    crush.CrushLanes[0].EndWidth = Math.Min(Constants.LaneMaxExclusive - laneIndex, Math.Max(1, width));
                                    crush.CrushLanes[0].EndLaneIndex = Math.Min(Constants.LaneMaxExclusive - crush.CrushLanes[0].EndWidth, Math.Max(Constants.LaneMin, laneIndex));
                                    crush.RegenerateNotes();
                                    Invalidate();
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = crush.CrushLanes[0].EndWidth;
                                    var afterPos = new ChangeCrushEndPositionOperation.NotePosition(
                                        crush.EndTick,
                                        crush.CrushLanes[0].EndLaneIndex,
                                        crush.CrushLanes[0].EndWidth);
                                    if (beforePos != afterPos)
                                        OperationManager.Push(new ChangeCrushEndPositionOperation(crush, beforePos, afterPos));
                                });
                        }

                        if (endRect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            int beforeWidth = crush.CrushLanes[0].EndWidth;
                            var beforePos = new ChangeCrushEndPositionOperation.NotePosition(
                                crush.EndTick,
                                crush.CrushLanes[0].EndLaneIndex,
                                beforeWidth);
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    crush.CrushLanes[0].EndWidth = Math.Min(Constants.LaneMaxExclusive - crush.CrushLanes[0].EndLaneIndex, Math.Max(1, beforeWidth + xdiff));
                                    crush.RegenerateNotes();
                                    Invalidate();
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = crush.CrushLanes[0].EndWidth;
                                    var afterPos = new ChangeCrushEndPositionOperation.NotePosition(
                                        crush.EndTick,
                                        crush.CrushLanes[0].EndLaneIndex,
                                        crush.CrushLanes[0].EndWidth);
                                    if (beforePos != afterPos)
                                        OperationManager.Push(new ChangeCrushEndPositionOperation(crush, beforePos, afterPos));
                                });
                        }

                        if (endRect.Contains(scorePos))
                        {
                            int beforeEndTick = crush.EndTick;
                            int beforeEndLaneIndex = crush.CrushLanes[0].EndLaneIndex;
                            int beforeEndWidth = crush.CrushLanes[0].EndWidth;
                            var beforePos = new ChangeCrushEndPositionOperation.NotePosition(beforeEndTick, beforeEndLaneIndex, beforeEndWidth);
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int newEndTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), crush.StartTick + (int)QuantizeTick);
                                    crush.CrushLanes[0].EndTick = newEndTick;
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    crush.CrushLanes[0].EndLaneIndex = Math.Min(Constants.LaneMaxExclusive - crush.CrushLanes[0].EndWidth, Math.Max(Constants.LaneMin, beforeEndLaneIndex + xdiff));
                                    crush.RegenerateNotes();
                                    Invalidate();
                                    Cursor.Current = Cursors.SizeNS;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = crush.CrushLanes[0].EndWidth;
                                    var afterPos = new ChangeCrushEndPositionOperation.NotePosition(
                                        crush.EndTick,
                                        crush.CrushLanes[0].EndLaneIndex,
                                        crush.CrushLanes[0].EndWidth);
                                    if (beforePos != afterPos)
                                        OperationManager.Push(new ChangeCrushEndPositionOperation(crush, beforePos, afterPos));
                                });
                        }

                        // CRUSHの始点（startRect）をクリック→全体移動または幅変更
                        RectangleF startRect = GetClickableRectFromNotePosition(crush.CrushLanes[0].StartTick, crush.CrushLanes[0].StartLaneIndex, crush.CrushLanes[0].StartWidth);
                        if (startRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            int beforeLaneIndex = crush.CrushLanes[0].StartLaneIndex;
                            int beforeWidth = crush.CrushLanes[0].StartWidth;
                            int beforeEndLaneIndex = crush.CrushLanes[0].EndLaneIndex;
                            int beforeEndWidth = crush.CrushLanes[0].EndWidth;
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                int sum = beforeLaneIndex + beforeWidth;
                                xdiff = Math.Min(beforeWidth - 1, Math.Max(Constants.LaneMin - beforeLaneIndex, xdiff));
                                int laneIndex = beforeLaneIndex + xdiff;
                                int width = sum - laneIndex;
                                laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                width = Math.Min(Constants.LaneMaxExclusive - laneIndex, Math.Max(1, width));
                                laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                crush.CrushLanes[0].StartLaneIndex = laneIndex;
                                crush.CrushLanes[0].StartWidth = width;
                                crush.CrushLanes[0].EndLaneIndex = laneIndex;
                                crush.CrushLanes[0].EndWidth = width;
                                    crush.RegenerateNotes();
                                    Invalidate();
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = crush.CrushLanes[0].StartWidth;
                                    var op = new ChangeCrushStartWidthOperation(crush, beforeLaneIndex, beforeWidth, beforeEndLaneIndex, beforeEndWidth);
                                    op.AfterStartLaneIndex = crush.CrushLanes[0].StartLaneIndex;
                                    op.AfterStartWidth = crush.CrushLanes[0].StartWidth;
                                    op.AfterEndLaneIndex = crush.CrushLanes[0].EndLaneIndex;
                                    op.AfterEndWidth = crush.CrushLanes[0].EndWidth;
                                    if (beforeLaneIndex != op.AfterStartLaneIndex || beforeWidth != op.AfterStartWidth)
                                        OperationManager.Push(op);
                                });
                        }

                        if (startRect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            int beforeWidth = crush.CrushLanes[0].StartWidth;
                            int beforeLaneIndex = crush.CrushLanes[0].StartLaneIndex;
                            int beforeEndLaneIndex = crush.CrushLanes[0].EndLaneIndex;
                            int beforeEndWidth = crush.CrushLanes[0].EndWidth;
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    int width = beforeWidth + xdiff;
                                    crush.CrushLanes[0].StartWidth = Math.Min(Constants.LaneMaxExclusive - crush.CrushLanes[0].StartLaneIndex, Math.Max(1, width));
                                    crush.CrushLanes[0].EndWidth = crush.CrushLanes[0].StartWidth;
                                    crush.RegenerateNotes();
                                    Invalidate();
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = crush.CrushLanes[0].StartWidth;
                                    var op = new ChangeCrushStartWidthOperation(crush, beforeLaneIndex, beforeWidth, beforeEndLaneIndex, beforeEndWidth);
                                    op.AfterStartLaneIndex = crush.CrushLanes[0].StartLaneIndex;
                                    op.AfterStartWidth = crush.CrushLanes[0].StartWidth;
                                    op.AfterEndLaneIndex = crush.CrushLanes[0].EndLaneIndex;
                                    op.AfterEndWidth = crush.CrushLanes[0].EndWidth;
                                    if (beforeWidth != op.AfterStartWidth)
                                        OperationManager.Push(op);
                                });
                        }

                        if (startRect.Contains(scorePos))
                        {
                            int beforeLaneIndex = crush.CrushLanes[0].StartLaneIndex;
                            int beforeStartTick = crush.StartTick;
                            int beforeEndTick = crush.EndTick;
                            var beforePos = new MoveCrushOperation.NotePosition(crush.StartTick, crush.EndTick, crush.CrushLanes[0].StartLaneIndex);
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int newStartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), 0);
                                    int delta = newStartTick - beforeStartTick;
                                    crush.StartTick = newStartTick;
                                    crush.EndTick = beforeEndTick + delta;
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    int laneIndex = beforeLaneIndex + xdiff;
                                    laneIndex = Math.Min(Constants.LaneMaxExclusive - crush.CrushLanes[0].StartWidth, Math.Max(Constants.LaneMin, laneIndex));
                                    crush.CrushLanes[0].StartLaneIndex = laneIndex;
                                    crush.CrushLanes[0].EndLaneIndex = laneIndex;
                                    crush.RegenerateNotes();
                                    Invalidate();
                                    Cursor.Current = Cursors.SizeAll;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = crush.CrushLanes[0].StartWidth;
                                    var afterPos = new MoveCrushOperation.NotePosition(crush.StartTick, crush.EndTick, crush.CrushLanes[0].StartLaneIndex);
                                    if (beforePos != afterPos)
                                        OperationManager.Push(new MoveCrushOperation(crush, beforePos, afterPos));
                                });
                        }

                        return null;
                    }

                    IObservable<MouseEventArgs> surfaceNotesHandler()
                    {
                        if (CanMoveByHand(HandKind.Track))
                        {
                            foreach (var note in EditableDamages.Reverse().Where(q => q.Tick >= HeadTick && q.Tick <= tailTick))
                            {
                                var subscription = shortNoteHandler(note);
                                if (subscription != null) return subscription;
                            }

                            foreach (var note in Notes.ExTaps.Reverse().Where(q => q.Tick >= HeadTick && q.Tick <= tailTick))
                            {
                                var subscription = shortNoteHandler(note);
                                if (subscription != null) return subscription;
                            }
                        }

                        foreach (var note in Notes.Taps.Reverse().Where(q => q.Tick >= HeadTick && q.Tick <= tailTick))
                        {
                            var subscription = shortNoteHandler(note);
                            if (subscription != null) return subscription;
                        }

                        if (CanMoveByHand(HandKind.Track))
                        {
                            foreach (var note in Notes.Flicks.Reverse().Where(q => q.Tick >= HeadTick && q.Tick <= tailTick))
                            {
                                var subscription = shortNoteHandler(note);
                                if (subscription != null) return subscription;
                            }
                        }

                        if (CanMoveByHand(HandKind.Track))
                        {
                            foreach (var note in Notes.Slides.Reverse().Where(q => q.StartTick <= tailTick && q.StartTick + q.GetDuration() >= HeadTick && CanMoveSlideByHand(q)))
                            {
                                var subscription = slideHandler(note);
                                if (subscription != null) return subscription;
                            }

                            foreach (var note in Notes.Holds.Reverse().Where(q => q.StartTick <= tailTick && q.StartTick + q.GetDuration() >= HeadTick))
                            {
                                var subscription = holdHandler(note);
                                if (subscription != null) return subscription;
                            }
                        }

                        foreach (var crush in Notes.Crushes.Reverse().Where(q => q.StartTick <= tailTick && q.EndTick >= HeadTick))
                        {
                            var subscription = crushHandler(crush);
                            if (subscription != null) return subscription;
                        }

                        foreach (var sla in Notes.Slas.Reverse().Where(q => q.StartTick <= tailTick && q.EndTick >= HeadTick))
                        {
                            var subscription = slaHandler(sla);
                            if (subscription != null) return subscription;
                        }

                        return null;
                    }

                    // CHIP / LONG（绑定在线上的音符）：拖动时吸附到最近的线
                    IObservable<MouseEventArgs> lineBoundMoveHandler(LineBoundNote note)
                    {
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int tick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), 0);
                                LineRef line;
                                if (!TryFindLineAt(currentScorePos, tick, out line)) return;
                                int duration = note is LineLong movingLong ? movingLong.EndTick - movingLong.StartTick : 0;
                                if (duration > 0 && !line.Host.TryGetLinePosition(line.Color, line.Ordinal, tick + duration, out _)) return;
                                note.Bind(line.Host, line.Color, line.Ordinal);
                                MoveBoundNoteTo(note, tick);
                                Cursor.Current = Cursors.SizeAll;
                            })
                            .Finally(() => Cursor.Current = Cursors.Default);
                    }

                    IObservable<MouseEventArgs> lineLongEndHandler(LineLong lineLong)
                    {
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int tick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), lineLong.StartTick + (int)QuantizeTick);
                                if (!lineLong.TryGetPosition(tick, out _)) return; // 不能超出宿主
                                lineLong.EndTick = tick;
                                Cursor.Current = Cursors.SizeNS;
                            })
                            .Finally(() => Cursor.Current = Cursors.Default);
                    }

                    IObservable<MouseEventArgs> pushBoundChange(IObservable<MouseEventArgs> source, LineBoundNote note, string description)
                    {
                        var before = note.CaptureState();
                        return source.Finally(() =>
                        {
                            var after = note.CaptureState();
                            if (!after.SameAs(before)) OperationManager.Push(new ChangeLineBoundNoteOperation(note, before, after, description));
                        });
                    }

                    // BULLET：时间继承 Damage，只能在所在的 Damage 上横向移动（吸附到 lane 边界，不超出 Damage 两端）
                    void dragBullet(Bullet bullet, int beforeLaneOffset, PointF currentScorePos)
                    {
                        int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                        bullet.LaneOffset = beforeLaneOffset + xdiff;
                    }

                    IObservable<MouseEventArgs> bulletMoveHandler(Bullet bullet)
                    {
                        int beforeLaneOffset = bullet.LaneOffset;
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                dragBullet(bullet, beforeLaneOffset, GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location));
                                Cursor.Current = Cursors.SizeWE;
                            })
                            .Finally(() => Cursor.Current = Cursors.Default);
                    }

                    // 手持 BULLET 时按在子弹上：单击轮换样式；按住不动一段时间后进入调速（滚轮改变速度）；按住拖动则横向移动
                    IObservable<MouseEventArgs> bulletPressHandler(Bullet bullet)
                    {
                        var before = bullet.CaptureState();
                        int beforeLaneOffset = bullet.LaneOffset;
                        bool dragging = false;
                        var dragSize = SystemInformation.DragSize;
                        var longPress = Observable.Timer(BulletLongPressDelay, new ControlScheduler(this))
                            .Subscribe(_ =>
                            {
                                SpeedEditingBullet = bullet;
                                Invalidate();
                            });
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                if (SpeedEditingBullet == bullet) return; // 调速中不移动
                                if (!dragging)
                                {
                                    if (Math.Abs(q.X - from.X) <= dragSize.Width / 2 && Math.Abs(q.Y - from.Y) <= dragSize.Height / 2) return;
                                    dragging = true;
                                    longPress.Dispose();
                                }
                                dragBullet(bullet, beforeLaneOffset, GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location));
                                Cursor.Current = Cursors.SizeWE;
                            })
                            .Finally(() =>
                            {
                                longPress.Dispose();
                                bool speedEdited = SpeedEditingBullet == bullet;
                                SpeedEditingBullet = null;
                                Cursor.Current = Cursors.Default;
                                string description;
                                if (dragging) description = "移动 BULLET";
                                else if (speedEdited) description = "改变 BULLET 速度";
                                else
                                {
                                    bullet.Variant = BulletVariants.Next(bullet.Variant);
                                    description = "切换 BULLET 样式";
                                }
                                var after = bullet.CaptureState();
                                if (!after.SameAs(before)) OperationManager.Push(new ChangeBulletOperation(bullet, before, after, description));
                                Invalidate();
                            });
                    }

                    // BULLET は最上層に描画されるので最初に判定（手持过滤开启且手上是轨道时不动子弹）
                    var hitBullet = CanMoveByHand(HandKind.Object) ? HitTestBullet(scorePos) : null;
                    if (hitBullet != null)
                    {
                        if (NewNoteType == NoteType.Bullet) return bulletPressHandler(hitBullet);
                        var beforeBullet = hitBullet.CaptureState();
                        return bulletMoveHandler(hitBullet).Finally(() =>
                        {
                            var afterBullet = hitBullet.CaptureState();
                            if (!afterBullet.SameAs(beforeBullet)) OperationManager.Push(new ChangeBulletOperation(hitBullet, beforeBullet, afterBullet, "移动 BULLET"));
                        });
                    }

                    if (NewNoteType == NoteType.Bullet)
                    {
                        // 子弹只能放在 Damage 上：放到点击处的 Damage 上，时间继承 Damage；附近没有 Damage 就不放置
                        var damageToPlace = FindDamageAt(scorePos);
                        if (damageToPlace == null) return Observable.Empty<MouseEventArgs>();
                        var newBullet = new Bullet(damageToPlace, GetBulletLaneIndex(scorePos.X) - damageToPlace.LaneIndex)
                        {
                            Variant = NewBulletVariant
                        };
                        // 同一位置已有子弹时不重复放置
                        if (Notes.Bullets.Any(q => q.Damage == damageToPlace && q.LaneOffset == newBullet.LaneOffset)) return Observable.Empty<MouseEventArgs>();
                        Notes.Add(newBullet);
                        Invalidate();
                        return bulletMoveHandler(newBullet)
                            .Finally(() => OperationManager.Push(new InsertBulletOperation(Notes, newBullet)));
                    }

                    // EX 工具：点在 CHIP/LONG 本体上就切换它的 EX化(XTP/XHD)；
                    // 否则点在场地 Slide / Pattern 的墙上，就切换点击处前后两个节点之间那段的 exside(LBK)。
                    // 一次点击即完成（不进入拖动），手持过滤对 EX 工具不生效。
                    if (NewNoteType == NoteType.ExTool)
                    {
                        foreach (var lineLong in Notes.LineLongs.Reverse())
                        {
                            RectangleF rect;
                            if ((TryGetLineBoundRect(lineLong, lineLong.StartTick, out rect) && rect.Contains(scorePos))
                                || (TryGetLineBoundRect(lineLong, lineLong.EndTick, out rect) && rect.Contains(scorePos)))
                            {
                                lineLong.IsEx = !lineLong.IsEx;
                                OperationManager.Push(new ToggleLineBoundExOperation(lineLong));
                                Invalidate();
                                return Observable.Empty<MouseEventArgs>();
                            }
                        }
                        foreach (var chip in Notes.LineChips.Reverse())
                        {
                            RectangleF rect;
                            if (TryGetLineBoundRect(chip, chip.Tick, out rect) && rect.Contains(scorePos))
                            {
                                chip.IsEx = !chip.IsEx;
                                OperationManager.Push(new ToggleLineBoundExOperation(chip));
                                Invalidate();
                                return Observable.Empty<MouseEventArgs>();
                            }
                        }

                        int exTick = Math.Max(GetTickFromYPosition(scorePos.Y), 0);
                        IExSideHost wallHost;
                        LineKind wallSide;
                        if (TryFindWallAt(scorePos, exTick, out wallHost, out wallSide))
                        {
                            int segStart, segEnd;
                            if (TryGetSegmentAt(wallHost, exTick, out segStart, out segEnd))
                            {
                                OperationManager.Push(ChangeExSideOperation.Toggle(wallHost, wallSide, segStart, segEnd));
                                Invalidate();
                            }
                        }
                        return Observable.Empty<MouseEventArgs>();
                    }

                    if (CanMoveByHand(HandKind.Object))
                    {
                        foreach (var lineLong in Notes.LineLongs.Reverse())
                        {
                            RectangleF rect;
                            if (TryGetLineBoundRect(lineLong, lineLong.EndTick, out rect) && rect.Contains(scorePos))
                                return pushBoundChange(lineLongEndHandler(lineLong), lineLong, "改变 LONG 长度");
                            if (TryGetLineBoundRect(lineLong, lineLong.StartTick, out rect) && rect.Contains(scorePos))
                                return pushBoundChange(lineBoundMoveHandler(lineLong), lineLong, "移动 LONG");
                        }

                        foreach (var chip in Notes.LineChips.Reverse())
                        {
                            RectangleF rect;
                            if (TryGetLineBoundRect(chip, chip.Tick, out rect) && rect.Contains(scorePos))
                                return pushBoundChange(lineBoundMoveHandler(chip), chip, "移动 CHIP");
                        }
                    }

                    if (NewNoteType == NoteType.LineChip || NewNoteType == NoteType.LineLong)
                    {
                        int tick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), 0);
                        LineRef line;
                        // 附近没有可绑定的线（含曲线 Slide）就不放置
                        if (!TryFindLineAt(scorePos, tick, out line)) return Observable.Empty<MouseEventArgs>();

                        if (NewNoteType == NoteType.LineChip)
                        {
                            var chip = new LineChip(line.Host, line.Color, line.Ordinal, tick);
                            Notes.Add(chip);
                            Invalidate();
                            return lineBoundMoveHandler(chip)
                                .Finally(() => OperationManager.Push(new InsertLineChipOperation(Notes, chip)));
                        }

                        int endTick = tick + (int)QuantizeTick;
                        if (!line.Host.TryGetLinePosition(line.Color, line.Ordinal, endTick, out _)) return Observable.Empty<MouseEventArgs>();
                        var newLong = new LineLong(line.Host, line.Color, line.Ordinal, tick, endTick);
                        Notes.Add(newLong);
                        Invalidate();
                        return lineLongEndHandler(newLong)
                            .Finally(() => OperationManager.Push(new InsertLineLongOperation(Notes, newLong)));
                    }

                    {
                        var subscription = surfaceNotesHandler();
                        if (subscription != null) return subscription;
                    }

                    // CRUSH creation (CrushLane) with drag-to-extend
                    if (NewNoteType == NoteType.Crush)
                    {
                        int startTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), 0);
                        int laneIndex = GetNewNoteLaneIndex(scorePos.X, LastWidth);
                        var (initialDuration, crushQuantize, startHeight, endHeight) = GetCrushVariantParameters();

                        var crush = new Crush();
                        crush.QuantizeTick = crushQuantize;
                        var lane = new CrushLane
                        {
                            StartTick = startTick,
                            EndTick = startTick + initialDuration,
                            StartLaneIndex = laneIndex,
                            EndLaneIndex = laneIndex,
                            StartWidth = LastWidth,
                            EndWidth = LastWidth,
                            StartHeight = startHeight,
                            EndHeight = endHeight
                        };
                        crush.CrushLanes.Add(lane);
                        crush.RegenerateNotes();
                        Notes.Add(crush);
                        Invalidate();

                        // Holdと同じようにドラッグで長さ変更
                        int beforeEndTick = crush.EndTick;
                        var insertOp = new InsertCrushOperation(Notes, crush);
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int newTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), startTick + (int)QuantizeTick);
                                if (crush.CrushLanes.Count > 0)
                                {
                                    crush.CrushLanes[0].EndTick = newTick;
                                    crush.CrushLanes[0].EndLaneIndex = crush.CrushLanes[0].StartLaneIndex;
                                    crush.CrushLanes[0].EndWidth = crush.CrushLanes[0].StartWidth;
                                    crush.RegenerateNotes();
                                    Invalidate();
                                }
                                Cursor.Current = Cursors.SizeNS;
                            })
                            .Finally(() =>
                            {
                                Cursor.Current = Cursors.Default;
                                if (beforeEndTick != crush.EndTick)
                                OperationManager.Push(new CompositeOperation("添加 CRUSH", new IOperation[] { insertOp, new ChangeCrushEndTickOperation(crush, beforeEndTick, crush.EndTick) }));
                                else
                                    OperationManager.Push(insertOp);
                            });
                    }

                    // なんもねえなら追加だァ！
                    if ((NoteType.Tap | NoteType.ExTap | NoteType.Flick | NoteType.Damage).HasFlag(NewNoteType))
                    {
                        TappableBase newNote = null;
                        IOperation op = null;
                        switch (NewNoteType)
                        {
                            case NoteType.Tap:
                                var tap = new Tap();
                                Notes.Add(tap);
                                newNote = tap;
                                op = new InsertTapOperation(Notes, tap);
                                break;

                            case NoteType.ExTap:
                                var extap = new ExTap();
                                Notes.Add(extap);
                                newNote = extap;
                                op = new InsertExTapOperation(Notes, extap);
                                break;

                            case NoteType.Flick:
                                var flick = new Flick() { Direction = NewFlickDirection };
                                Notes.Add(flick);
                                newNote = flick;
                                op = new InsertFlickOperation(Notes, flick);
                                break;

                            case NoteType.Damage:
                                var damage = new Damage();
                                Notes.Add(damage);
                                newNote = damage;
                                op = new InsertDamageOperation(Notes, damage);
                                break;
                        }
                        newNote.Tick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), 0);
                        int fixedWidth = GetFixedWidth(newNote);
                        if (fixedWidth > 0)
                        {
                            // BELL / FLICK：幅固定
                            // BELL は中心が位置を表すので最も近いレーン境界へ、FLICK はクリック位置を中心に置く
                            float laneStep = UnitLaneWidth + BorderThickness;
                            int lane = newNote is ExTap
                                ? (int)Math.Floor(scorePos.X / laneStep + 0.5f)
                                : (int)Math.Floor(scorePos.X / laneStep - (fixedWidth - 1) / 2f);
                            newNote.SetPosition(Math.Min(Constants.LaneMaxExclusive - fixedWidth, Math.Max(Constants.LaneMin, lane)), fixedWidth);
                        }
                        else
                        {
                            // 宽度与位置一起设置（同 SLIDE）
                            newNote.SetPosition(GetNewNoteLaneIndex(scorePos.X, LastWidth), LastWidth);
                        }
                        Invalidate();
                        return moveTappableNoteHandler(newNote)
                            .Finally(() => OperationManager.Push(op));
                    }
                    else
                    {
                        switch (NewNoteType)
                        {
                            case NoteType.Hold:
                                var hold = new Hold
                                {
                                    StartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), 0),
                                    Duration = (int)QuantizeTick,
                                    Variant = NewHoldVariant
                                };
                                // 段落变体的宽度只能是 WidthUnit 的倍数，初始取最小单位；宽度与位置一起设置（同 SLIDE）
                                int holdWidth = NewHoldVariant == HoldVariant.Normal ? LastWidth : HoldVariants.WidthUnit(NewHoldVariant);
                                hold.SetPosition(GetNewNoteLaneIndex(scorePos.X, holdWidth), holdWidth);
                                Notes.Add(hold);
                                Invalidate();
                                return holdDurationHandler(hold)
                                    .Finally(() => OperationManager.Push(new InsertHoldOperation(Notes, hold)));

                            case NoteType.Line:
                                var newLine = new Line
                                {
                                    StartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), 0),
                                    Position = SnapLinePosition(scorePos.X),
                                    Kind = NewLineKind
                                };
                                if (NewLineKind == LineKind.Other) newLine.OtherColor = NewLineColor;
                                var newLineStep = new LineStep { TickOffset = (int)QuantizeTick };
                                newLine.Steps.Add(newLineStep);
                                Notes.Add(newLine);
                                Invalidate();
                                return lineDragHandler(newLine, newLineStep)
                                    .Finally(() => OperationManager.Push(new InsertLineOperation(Notes, newLine)));

                            case NoteType.SlaNote:
                                var sla = new SlaNote
                                {
                                    StartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), 0),
                                    LaneIndex = GetNewNoteLaneIndex(scorePos.X, LastWidth),
                                    Width = LastWidth,
                                    Duration = (int)QuantizeTick,
                                    Channel = 0
                                };
                                Notes.Add(sla);
                                Invalidate();
                                return slaDurationHandler(sla)
                                    .Finally(() => OperationManager.Push(new InsertSlaNoteOperation(Notes, sla)));

                            case NoteType.Slide:
                                // 中継点（既存のSlideのパス上にStepTapを追加）
                                foreach (var note in Notes.Slides.Reverse())
                                {
                                    // 变体(场地等)与普通 Slide 互不吸附：只向同一变体的 Slide 添加中继点，
                                    // 否则在场地内画红绿蓝线会变成给场地加中继点
                                    if (note.Variant != NewSlideVariant) continue;
                                    var bg = new Slide.TapBase[] { note.StartNote }.Concat(note.StepNotes.OrderBy(q => q.Tick)).ToList();
                                    // 检测本体（有曲线时按画面上的曲线，见 SlideBodyContains）+ slide 末尾延伸区域
                                    {
                                        if (SlideBodyContains(note, scorePos))
                                        {
                                            int tickOffset = GetQuantizedTick(GetTickFromYPosition(scorePos.Y)) - note.StartTick;
                                            if (tickOffset != 0 && !note.StepNotes.Any(q => q.TickOffset == tickOffset))
                                            {
                                                int width = note.StepNotes.OrderBy(q => q.TickOffset).LastOrDefault(q => q.TickOffset <= tickOffset)?.Width ?? note.StartWidth;
                                                int laneIndex = (int)(scorePos.X / (UnitLaneWidth + BorderThickness)) - width / 2;
                                                laneIndex = Math.Min(Constants.LaneMaxExclusive - Math.Max(0, width), Math.Max(Constants.LaneMin - Math.Min(0, width), laneIndex));
                                                var newStep = new Slide.StepTap(note)
                                                {
                                                    TickOffset = tickOffset,
                                                    IsVisible = IsNewSlideStepVisible,
                                                    CurveType = NewSlideStepCurveType
                                                };
                                                newStep.SetPosition(laneIndex - note.StartLaneIndex, width - note.StartWidth);
                                                note.StepNotes.Add(newStep);
                                                Invalidate();
                                                return moveSlideStepNoteHandler(newStep)
                                                    .Finally(() => OperationManager.Push(new InsertSlideStepNoteOperation(note, newStep)));
                                            }
                                        }
                                    }

                                    // 检测 slide 末尾区域（最后一个 StepTap 下方）
                                    // 用最后一个 step 的宽度向下延伸检测
                                    var lastStep = bg[bg.Count - 1];
                                    float lastY = GetYPositionFromTick(lastStep.Tick);
                                    if (scorePos.Y < lastY) // 点击位置在最后一个 step 下方
                                    {
                                        float x0 = (UnitLaneWidth + BorderThickness) * lastStep.LaneIndex;
                                        float x1 = (UnitLaneWidth + BorderThickness) * (lastStep.LaneIndex + lastStep.Width);
                                        if (scorePos.X >= x0 && scorePos.X <= x1)
                                        {
                                            int tickOffset = GetQuantizedTick(GetTickFromYPosition(scorePos.Y)) - note.StartTick;
                                            if (tickOffset > lastStep.Tick - note.StartTick && !note.StepNotes.Any(q => q.TickOffset == tickOffset))
                                            {
                                                int laneIndex = (int)(scorePos.X / (UnitLaneWidth + BorderThickness)) - lastStep.Width / 2;
                                                laneIndex = Math.Min(Constants.LaneMaxExclusive - Math.Max(0, lastStep.Width), Math.Max(Constants.LaneMin - Math.Min(0, lastStep.Width), laneIndex));
                                                var newStep = new Slide.StepTap(note)
                                                {
                                                    TickOffset = tickOffset,
                                                    IsVisible = IsNewSlideStepVisible,
                                                    CurveType = NewSlideStepCurveType
                                                };
                                                newStep.SetPosition(laneIndex - note.StartLaneIndex, lastStep.Width - note.StartWidth);
                                                note.StepNotes.Add(newStep);
                                                Invalidate();
                                                return moveSlideStepNoteHandler(newStep)
                                                    .Finally(() => OperationManager.Push(new InsertSlideStepNoteOperation(note, newStep)));
                                            }
                                        }
                                    }
                                }

                                // 新規SLIDE
                                // 场地 Slide 的宽度单独记忆；激光的宽度只能取 widthID 对应的档位
                                int slideWidth = NewSlideVariant == SlideVariant.Field ? LastFieldWidth
                                    : NewSlideVariant == SlideVariant.Beam ? BeamWidths.NearestWidth(LastSlideWidth)
                                    : LastSlideWidth;
                                var slide = new Slide()
                                {
                                    StartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), 0),
                                    // 激光的发射偏移默认为 0（普通激光），在 Note Property Manager 中修改
                                    Variant = NewSlideVariant
                                };
                                if (slide.IsColorful)
                                {
                                    slide.ColorfulColorId = NewColorfulColorId;
                                    slide.ColorfulCustomColor = NewColorfulCustomColor;
                                }
                                // 宽度与位置一起设置：单独先设宽度时起点仍在 lane 0，宽度超过 LaneMaxExclusive 会抛异常
                                slide.SetPosition(GetNewNoteLaneIndex(scorePos.X, slideWidth), slideWidth);
                                var step = new Slide.StepTap(slide) { TickOffset = (int)QuantizeTick };
                                slide.StepNotes.Add(step);
                                Notes.Add(slide);
                                Invalidate();
                                return moveSlideStepNoteHandler(step)
                                    .Finally(() => OperationManager.Push(new InsertSlideOperation(Notes, slide)));
                        }
                    }
                    return Observable.Empty<MouseEventArgs>();
                }).Subscribe(p => Invalidate());

            IObservable<MouseEventArgs> rangeSelection(PointF startPos)
            {
                SelectedRange = new SelectionRange()
                {
                    StartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(startPos.Y)), 0),
                    Duration = 0,
                    StartLaneIndex = 0,
                    SelectedLanesCount = 0
                };

                return mouseMove.TakeUntil(mouseUp)
                    .Do(q =>
                    {
                        Matrix currentMatrix = GetDrawingMatrix(new Matrix());
                        currentMatrix.Invert();
                        var scorePos = currentMatrix.TransformPoint(q.Location);

                        int laneLow = AllowOutOfBoundsSelection ? Constants.LaneMin : 0;
                        int laneHigh = AllowOutOfBoundsSelection ? Constants.LaneMaxExclusive - 1 : Constants.LanesCount - 1;
                        int startLaneIndex = Math.Min(Math.Max((int)startPos.X / (UnitLaneWidth + BorderThickness), laneLow), laneHigh);
                        int endLaneIndex = Math.Min(Math.Max((int)scorePos.X / (UnitLaneWidth + BorderThickness), laneLow), laneHigh);
                        int endTick = GetQuantizedTick(GetTickFromYPosition(scorePos.Y));

                        SelectedRange = new SelectionRange()
                        {
                            StartTick = SelectedRange.StartTick,
                            Duration = endTick - SelectedRange.StartTick,
                            StartLaneIndex = Math.Min(startLaneIndex, endLaneIndex),
                            SelectedLanesCount = Math.Abs(endLaneIndex - startLaneIndex) + 1
                        };
                    });
            }

            var eraseSubscription = mouseDown
                .Where(p => Editable)
                .Where(p => p.Button == MouseButtons.Left && EditMode == EditMode.Erase)
                .SelectMany(p =>
                {
                    Matrix startMatrix = GetDrawingMatrix(new Matrix());
                    startMatrix.Invert();
                    PointF startScorePos = startMatrix.TransformPoint(p.Location);
                    return rangeSelection(startScorePos)
                        .Count()
                        .Zip(mouseUp, (q, r) => new { Pos = r.Location, Count = q });
                })
                .Do(p =>
                {
                    if (p.Count > 0) // ドラッグで範囲選択された
                    {
                        RemoveSelectedNotes();
                        SelectedRange = SelectionRange.Empty;
                        return;
                    }

                    Matrix matrix = GetDrawingMatrix(new Matrix());
                    matrix.Invert();
                    PointF scorePos = matrix.TransformPoint(p.Pos);

                    // BULLET（最上層）
                    var bullet = HitTestBullet(scorePos);
                    if (bullet != null)
                    {
                        Notes.Remove(bullet);
                        OperationManager.Push(new RemoveBulletOperation(Notes, bullet));
                        return;
                    }

                    // CHIP / LONG
                    foreach (var chip in Notes.LineChips.Reverse())
                    {
                        RectangleF rect;
                        if (!TryGetLineBoundRect(chip, chip.Tick, out rect) || !rect.Contains(scorePos)) continue;
                        Notes.Remove(chip);
                        OperationManager.Push(new RemoveLineChipOperation(Notes, chip));
                        return;
                    }
                    foreach (var lineLong in Notes.LineLongs.Reverse())
                    {
                        RectangleF startRect, endRect;
                        bool hit = (TryGetLineBoundRect(lineLong, lineLong.StartTick, out startRect) && startRect.Contains(scorePos))
                            || (TryGetLineBoundRect(lineLong, lineLong.EndTick, out endRect) && endRect.Contains(scorePos));
                        if (!hit) continue;
                        Notes.Remove(lineLong);
                        OperationManager.Push(new RemoveLineLongOperation(Notes, lineLong));
                        return;
                    }

                    foreach (var note in EditableDamages.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                        if (rect.Contains(scorePos))
                        {
                            var op = new RemoveDamageOperation(Notes, note);
                            Notes.Remove(note);
                            OperationManager.Push(op);
                            return;
                        }
                    }

                    foreach (var note in Notes.ExTaps.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(note);
                        if (rect.Contains(scorePos))
                        {
                            var op = new RemoveExTapOperation(Notes, note);
                            Notes.Remove(note);
                            OperationManager.Push(op);
                            return;
                        }
                    }

                    foreach (var note in Notes.Taps.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                        if (rect.Contains(scorePos))
                        {
                            var op = new RemoveTapOperation(Notes, note);
                            Notes.Remove(note);
                            OperationManager.Push(op);
                            return;
                        }
                    }

                    foreach (var note in Notes.Flicks.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                        if (rect.Contains(scorePos))
                        {
                            var op = new RemoveFlickOperation(Notes, note);
                            Notes.Remove(note);
                            OperationManager.Push(op);
                            return;
                        }
                    }

                    foreach (var slide in Notes.Slides.Reverse())
                    {
                        foreach (var step in slide.StepNotes.OrderBy(q => q.TickOffset).Take(slide.StepNotes.Count - 1).Where(q => !IsHiddenJoint(q)))
                        {
                            RectangleF rect = GetClickableRectFromNotePosition(step.Tick, step.LaneIndex, step.Width);
                            if (rect.Contains(scorePos))
                            {
                                slide.StepNotes.Remove(step);
                                OperationManager.Push(new RemoveSlideStepNoteOperation(slide, step));
                                return;
                            }
                        }

                        RectangleF startRect = GetClickableRectFromNotePosition(slide.StartTick, slide.StartLaneIndex, slide.StartWidth);
                        if (startRect.Contains(scorePos))
                        {
                            var op = new RemoveSlideOperation(Notes, slide);
                            Notes.Remove(slide);
                            OperationManager.Push(op);
                            return;
                        }
                    }

                    // CRUSH erase
                    foreach (var crush in Notes.Crushes.Reverse())
                    {
                        foreach (var lane in crush.CrushLanes)
                        {
                            RectangleF startRect = GetClickableRectFromNotePosition(lane.StartTick, lane.StartLaneIndex, lane.StartWidth);
                            RectangleF endRect = GetClickableRectFromNotePosition(lane.EndTick, lane.EndLaneIndex, lane.EndWidth);
                            if (startRect.Contains(scorePos) || endRect.Contains(scorePos))
                            {
                                Notes.Remove(crush);
                                OperationManager.Push(new RemoveCrushOperation(Notes, crush));
                                return;
                            }
                        }
                    }

                    foreach (var hold in Notes.Holds.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(hold.StartTick, hold.LaneIndex, hold.Width);
                        if (rect.Contains(scorePos))
                        {
                            var op = new RemoveHoldOperation(Notes, hold);
                            Notes.Remove(hold);
                            OperationManager.Push(op);
                            return;
                        }
                    }

                    // SLA erase
                    foreach (var sla in Notes.Slas.Reverse())
                    {
                        RectangleF startRect = GetClickableRectFromNotePosition(sla.StartTick, sla.LaneIndex, sla.Width);
                        RectangleF endRect = GetClickableRectFromNotePosition(sla.EndTick, sla.LaneIndex, sla.Width);
                        if (startRect.Contains(scorePos) || endRect.Contains(scorePos))
                        {
                            Notes.Remove(sla);
                            OperationManager.Push(new RemoveSlaNoteOperation(Notes, sla));
                            return;
                        }
                    }
                })
                .Subscribe(p => Invalidate());

            var selectSubscription = mouseDown
                .Where(p => Editable)
                .Where(p => p.Button == MouseButtons.Left && EditMode == EditMode.Select)
                .SelectMany(p =>
                {
                    Matrix startMatrix = GetDrawingMatrix(new Matrix());
                    startMatrix.Invert();
                    PointF startScorePos = startMatrix.TransformPoint(p.Location);

                    if (GetSelectionRect().Contains(Point.Ceiling(startScorePos)))
                    {
                        int minTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? SelectedRange.Duration : 0);
                        int maxTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? 0 : SelectedRange.Duration);
                        int startTick = SelectedRange.StartTick;
                        int startLaneIndex = SelectedRange.StartLaneIndex;
                        int endLaneIndex = SelectedRange.StartLaneIndex + SelectedRange.SelectedLanesCount;

                        var selectedNotes = GetSelectedNotes();
                        // 手持过滤：拖动选区时只移动与手上种类一致的音符，避免想动轨道却拖走了绑定在线上的物件
                        if (FilterOperationsByHand)
                        {
                            if (CurrentHand == HandKind.Object)
                            {
                                // 子弹只能随 Damage 移动，Damage 不动时子弹也不动
                                selectedNotes.Holds.Clear();
                                selectedNotes.Slides.Clear();
                                selectedNotes.Damages.Clear();
                                selectedNotes.ExTaps.Clear();
                                selectedNotes.Flicks.Clear();
                            }
                            else if (CurrentHand == HandKind.Track)
                            {
                                selectedNotes.LineChips.Clear();
                                selectedNotes.LineLongs.Clear();
                            }
                        }

                        var dicShortNotes = selectedNotes.GetShortNotes().ToDictionary(q => q, q => new MoveShortNoteOperation.NotePosition(q.Tick, q.LaneIndex));
                        var dicHolds = selectedNotes.Holds.ToDictionary(q => q, q => new MoveHoldOperation.NotePosition(q.StartTick, q.LaneIndex, q.Width));
                        var dicSlides = selectedNotes.Slides.ToDictionary(q => q, q => new MoveSlideOperation.NotePosition(q.StartTick, q.StartLaneIndex, q.StartWidth));
                        var dicSlas = selectedNotes.Slas.ToDictionary(q => q, q => new MoveSlaNoteOperation.NotePosition(q.StartTick, q.LaneIndex, q.Width));
                        // 宿主一起移动的绑定音符自动跟随；其余的按 tick/lane 差重新吸附到最近的线
                        var movedHosts = new HashSet<ILineHost>(selectedNotes.Slides.Cast<ILineHost>().Concat(selectedNotes.Holds));
                        var dicBound = selectedNotes.LineChips.Cast<LineBoundNote>().Concat(selectedNotes.LineLongs)
                            .Where(q => !movedHosts.Contains(q.Host))
                            .ToDictionary(q => q, q =>
                            {
                                int tick = GetBoundStartTick(q);
                                float pos;
                                q.TryGetPosition(tick, out pos);
                                return new { State = q.CaptureState(), Tick = tick, Position = pos };
                            });
                        // 子弹的位置相对 Damage 保存，随 Damage 移动，不单独处理

                        // 選択範囲移動
                        return mouseMove.TakeUntil(mouseUp).Do(q =>
                        {
                            Matrix currentMatrix = GetDrawingMatrix(new Matrix());
                            currentMatrix.Invert();
                            var scorePos = currentMatrix.TransformPoint(q.Location);

                            int xdiff = (int)((scorePos.X - startScorePos.X) / (UnitLaneWidth + BorderThickness));
                            int laneIndex = startLaneIndex + xdiff;

                            int selLaneLow = AllowOutOfBoundsSelection ? Constants.LaneMin : 0;
                            int selLaneHigh = AllowOutOfBoundsSelection ? Constants.LaneMaxExclusive - SelectedRange.SelectedLanesCount : Constants.LanesCount - SelectedRange.SelectedLanesCount;
                            SelectedRange = new SelectionRange()
                            {
                                StartTick = startTick + Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y) - GetTickFromYPosition(startScorePos.Y)), -startTick - (SelectedRange.Duration < 0 ? SelectedRange.Duration : 0)),
                                Duration = SelectedRange.Duration,
                                StartLaneIndex = Math.Min(Math.Max(laneIndex, selLaneLow), selLaneHigh),
                                SelectedLanesCount = SelectedRange.SelectedLanesCount
                            };

                            foreach (var item in dicShortNotes)
                            {
                                item.Key.Tick = item.Value.Tick + (SelectedRange.StartTick - startTick);
                                item.Key.LaneIndex = item.Value.LaneIndex + (SelectedRange.StartLaneIndex - startLaneIndex);
                            }

                            // ロングノーツは全体が範囲内に含まれているもののみを対象にするので範囲外移動は考えてない
                            foreach (var item in dicHolds)
                            {
                                item.Key.StartTick = item.Value.StartTick + (SelectedRange.StartTick - startTick);
                                item.Key.LaneIndex = item.Value.LaneIndex + (SelectedRange.StartLaneIndex - startLaneIndex);
                            }

                            foreach (var item in dicSlides)
                            {
                                item.Key.StartTick = item.Value.StartTick + (SelectedRange.StartTick - startTick);
                                item.Key.StartLaneIndex = item.Value.StartLaneIndex + (SelectedRange.StartLaneIndex - startLaneIndex);
                            }

                            foreach (var item in dicSlas)
                            {
                                item.Key.StartTick = item.Value.StartTick + (SelectedRange.StartTick - startTick);
                                item.Key.LaneIndex = item.Value.LaneIndex + (SelectedRange.StartLaneIndex - startLaneIndex);
                            }

                            foreach (var item in dicBound)
                            {
                                item.Key.RestoreState(item.Value.State);
                                int newTick = Math.Max(item.Value.Tick + (SelectedRange.StartTick - startTick), 0);
                                LineRef line;
                                if (LineHostHelper.TryFindNearestLine(GetLineHosts(), newTick, item.Value.Position + (SelectedRange.StartLaneIndex - startLaneIndex), 0.5f, out line))
                                    item.Key.Bind(line.Host, line.Color, line.Ordinal);
                                MoveBoundNoteTo(item.Key, newTick);
                            }

                            // AIR-ACTIONはOffsetの管理面倒で実装できませんでした。許せ

                            Invalidate();
                        })
                        .Finally(() =>
                        {
                            var opShortNotes = dicShortNotes.Select(q =>
                            {
                                var after = new MoveShortNoteOperation.NotePosition(q.Key.Tick, q.Key.LaneIndex);
                                return new MoveShortNoteOperation(q.Key, q.Value, after);
                            });

                            var opHolds = dicHolds.Select(q =>
                            {
                                var after = new MoveHoldOperation.NotePosition(q.Key.StartTick, q.Key.LaneIndex, q.Key.Width);
                                return new MoveHoldOperation(q.Key, q.Value, after);
                            });

                            var opSlides = dicSlides.Select(q =>
                            {
                                var after = new MoveSlideOperation.NotePosition(q.Key.StartTick, q.Key.StartLaneIndex, q.Key.StartWidth);
                                return new MoveSlideOperation(q.Key, q.Value, after);
                            });

                            var opSlas = dicSlas.Select(q =>
                            {
                                var after = new MoveSlaNoteOperation.NotePosition(q.Key.StartTick, q.Key.LaneIndex, q.Key.Width);
                                return new MoveSlaNoteOperation(q.Key, q.Value, after);
                            });

                            var opBound = dicBound
                                .Select(q => new { Note = q.Key, Before = q.Value.State, After = q.Key.CaptureState() })
                                .Where(q => !q.After.SameAs(q.Before))
                                .Select(q => new ChangeLineBoundNoteOperation(q.Note, q.Before, q.After));

                            // 同じ位置に戻ってきたら操作扱いにしない
                            if (startTick == SelectedRange.StartTick && startLaneIndex == SelectedRange.StartLaneIndex) return;
                            OperationManager.Push(new CompositeOperation("移动音符", opShortNotes.Cast<IOperation>().Concat(opHolds).Concat(opSlides).Concat(opSlas).Concat(opBound).ToList()));
                        });
                    }
                    else
                    {
                        // 範囲選択
                        CurrentTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(startScorePos.Y)), 0);
                        return rangeSelection(startScorePos);
                    }
                }).Subscribe();

            Subscriptions.Add(mouseMoveSubscription);
            Subscriptions.Add(dragSubscription);
            Subscriptions.Add(editSubscription);
            Subscriptions.Add(eraseSubscription);
            Subscriptions.Add(selectSubscription);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Matrix matrix = GetDrawingMatrix(new Matrix());
            matrix.Invert();

            if (EditMode == EditMode.Select && Editable)
            {
                var scorePos = matrix.TransformPoint(e.Location);
                Cursor = GetSelectionRect().Contains(scorePos) ? Cursors.SizeAll : Cursors.Default;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            // 长按子弹调速中：滚轮每格 ±0.02，不滚动谱面
            if (SpeedEditingBullet != null)
            {
                bulletWheelDelta += e.Delta;
                int notches = bulletWheelDelta / SystemInformation.MouseWheelScrollDelta;
                bulletWheelDelta -= notches * SystemInformation.MouseWheelScrollDelta;
                if (notches != 0)
                {
                    SpeedEditingBullet.Speed += BulletSpeedWheelStep * notches;
                    Invalidate();
                }
                if (e is HandledMouseEventArgs handled) handled.Handled = true;
                return;
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);

            if (e.Button == MouseButtons.Right)
            {
                EditMode = EditMode == EditMode.Edit ? EditMode.Select : EditMode.Edit;
            }
        }

        private static Color GetHoldVariantColor(HoldVariant variant)
        {
            switch (variant)
            {
                case HoldVariant.Key3: return Color.FromArgb(90, 0, 200, 255);
                case HoldVariant.Key4: return Color.FromArgb(90, 255, 140, 0);
                case HoldVariant.Key5: return Color.FromArgb(90, 255, 230, 0);
                default: return Color.FromArgb(90, 255, 0, 200);
            }
        }

        private Color GetLineColor(Line line)
        {
            return GetLineKindColor(line.Kind, line.OtherColor);
        }

        private Color GetLineKindColor(LineKind kind, Color otherColor)
        {
            switch (kind)
            {
                case LineKind.LeftSide: return ColorProfile.FieldSlideLeftColor;
                case LineKind.RightSide: return ColorProfile.FieldSlideRightColor;
                case LineKind.Red: return ColorProfile.SlideLeftEdgeColor;
                case LineKind.Green: return ColorProfile.SlideLineColor;
                case LineKind.Blue: return ColorProfile.SlideRightEdgeColor;
                default: return otherColor;
            }
        }

        private static Color BlendColor(Color color, Color target, float t)
        {
            return Color.FromArgb(color.A,
                (int)(color.R + (target.R - color.R) * t),
                (int)(color.G + (target.G - color.G) * t),
                (int)(color.B + (target.B - color.B) * t));
        }

        /// <summary>chip 的宽度（px）。</summary>
        private float LineBoundNoteWidth { get { return (UnitLaneWidth + BorderThickness) * 1.6f; } }

        /// <summary>CHIP / LONG 的绘制宽度：开启「原版按键宽度」时为判定宽度的 1.875 倍。</summary>
        private float LineBoundDrawWidth { get { return LineBoundNoteWidth * (OriginalTapWidth ? 1.875f : 1f); } }

        /// <summary>
        /// chip（以及 long 的头尾）的形状（<see cref="NoteGraphics.GetLineBoundShape"/>）。
        /// </summary>
        private PointF[] GetLineBoundShape(LineKind kind, float x, float y, float heightScale)
        {
            return NoteGraphics.GetLineBoundShape(kind, x, y, LineBoundDrawWidth, ShortNoteHeight * heightScale);
        }

        private void DrawFlickNote(Graphics g, RectangleF rect, FlickDirection direction)
        {
            g.DrawFlick(rect, direction, UnitLaneWidth + BorderThickness, ShortNoteHeight, ColorProfile.BorderColor);
        }

        private void FillLineBoundShape(Graphics g, PointF[] shape, Color color, bool isEx = false)
        {
            g.FillLineBoundShape(shape, color, isEx);
        }

        /// <summary>
        /// 场地 Slide / Pattern 的墙上标记为 exside 的区间：在墙壁线的位置盖一条更亮、更宽 1px 的线（<see cref="NoteGraphics.DrawExWall"/>）。
        /// </summary>
        private void DrawExSideOverlays(DrawingContext dc, int tailTick)
        {
            var g = dc.Graphics;
            var prevMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float laneUnit = UnitLaneWidth + BorderThickness;

            foreach (var host in GetExSideHosts())
            {
                foreach (var side in new[] { LineKind.LeftSide, LineKind.RightSide })
                {
                    foreach (var range in host.GetExSideRanges(side))
                    {
                        if (range.EndTick < HeadTick || range.StartTick > tailTick) continue;

                        // 沿线取点：区间起终点 + 宿主转折点
                        var ticks = new List<int> { range.StartTick };
                        ticks.AddRange(host.GetLineBreakTicks().Where(t => t > range.StartTick && t < range.EndTick));
                        ticks.Add(range.EndTick);

                        var points = new List<PointF>();
                        foreach (int t in ticks.Distinct().OrderBy(t => t))
                        {
                            float pos;
                            if (host.TryGetLinePosition(side, 0, t, out pos)) points.Add(new PointF(laneUnit * pos, GetYPositionFromTick(t)));
                        }
                        if (points.Count < 2) continue;

                        dc.DrawExWall(points.ToArray(), side == LineKind.RightSide, ShortNoteHeight, BorderThickness);
                    }
                }
            }

            g.SmoothingMode = prevMode;
        }

        /// <summary>
        /// 绑定在线上的 chip / long 的描画。
        /// long：头部为 chip，尾部为浅色 chip，中间是沿线的身体，中心有一条发光线。
        /// 墙上的 long 身体贴着墙画在场内一侧，发光线画在墙上。
        /// </summary>
        private void DrawLineBoundNotes(DrawingContext dc, int tailTick)
        {
            var g = dc.Graphics;
            var prevMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float laneUnit = UnitLaneWidth + BorderThickness;
            // 编辑器样式：宽头 + 细身体；「原版按键宽度」下身体与头同宽（同原版）
            float bodyWidth = OriginalTapWidth ? LineBoundDrawWidth : LineBoundDrawWidth * 0.6f;

            foreach (var lg in Notes.LineLongs.Where(p => p.EndTick >= HeadTick && p.StartTick <= tailTick && p.Host != null))
            {
                // 沿线取点：起终点 + 宿主转折点
                var ticks = new List<int> { lg.StartTick };
                ticks.AddRange(lg.Host.GetLineBreakTicks().Where(t => t > lg.StartTick && t < lg.EndTick));
                ticks.Add(lg.EndTick);
                var points = new List<PointF>();
                foreach (int t in ticks.Distinct().OrderBy(t => t))
                {
                    float pos;
                    if (lg.TryGetPosition(t, out pos)) points.Add(new PointF(laneUnit * pos, GetYPositionFromTick(t)));
                }
                if (points.Count < 2) continue;

                // 身体的左右边相对线的偏移：普通线居中，墙则从墙向场内展开
                float leftOffset, rightOffset;
                if (lg.Color == LineKind.LeftSide) { leftOffset = 0; rightOffset = bodyWidth; }
                else if (lg.Color == LineKind.RightSide) { leftOffset = -bodyWidth; rightOffset = 0; }
                else { leftOffset = -bodyWidth / 2; rightOffset = bodyWidth / 2; }

                var body = points.Select(p => new PointF(p.X + leftOffset, p.Y))
                    .Concat(points.AsEnumerable().Reverse().Select(p => new PointF(p.X + rightOffset, p.Y)))
                    .ToArray();
                // 发光线与线本身（墙则为墙）重合，便于看清绑定在哪条线上
                var glow = points.ToArray();

                var color = GetLineKindColor(lg.Color, Color.White);
                using (var bodyBrush = new SolidBrush(Color.FromArgb(190, color)))
                using (var edgePen = new Pen(BlendColor(color, Color.Black, 0.4f), 1))
                using (var glowPen = new Pen(Color.FromArgb(230, BlendColor(color, Color.White, 0.6f)), Math.Max(1.5f, bodyWidth * 0.25f)) { LineJoin = LineJoin.Round })
                {
                    g.FillPolygon(bodyBrush, body);
                    g.DrawPolygon(edgePen, body);
                    g.DrawLines(glowPen, glow);
                }

                // 尾（浅色）→ 头（chip），头画在最上层
                var last = points[points.Count - 1];
                FillLineBoundShape(g, GetLineBoundShape(lg.Color, last.X, last.Y, 0.8f), BlendColor(color, Color.White, 0.4f), lg.IsEx);
                FillLineBoundShape(g, GetLineBoundShape(lg.Color, points[0].X, points[0].Y, 1f), color, lg.IsEx);
            }

            foreach (var chip in Notes.LineChips.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick && p.Host != null))
            {
                float pos;
                if (!chip.TryGetPosition(chip.Tick, out pos)) continue;
                var shape = GetLineBoundShape(chip.Color, laneUnit * pos, GetYPositionFromTick(chip.Tick), 1f);
                FillLineBoundShape(g, shape, GetLineKindColor(chip.Color, Color.White), chip.IsEx);
            }

            g.SmoothingMode = prevMode;
        }

        /// <summary>
        /// Line(場地境界、赤/緑/青の線など)を描画します。
        /// </summary>
        private void DrawLineNotes(DrawingContext dc, int tailTick)
        {
            var prevMode = dc.Graphics.SmoothingMode;
            dc.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var line in Notes.Lines.Where(p => p.StartTick <= tailTick && p.StartTick + p.GetDuration() >= HeadTick))
            {
                var points = line.GetPoints()
                    .Select(p => new PointF((UnitLaneWidth + BorderThickness) * p.Position, GetYPositionFromTick(p.Tick)))
                    .ToArray();
                if (points.Length < 2) continue;
                using (var pen = new Pen(GetLineColor(line), ShortNoteHeight * 0.4f))
                {
                    dc.Graphics.DrawLines(pen, points);
                }
            }
            dc.Graphics.SmoothingMode = prevMode;
        }

        /// <summary>
        /// Slide 背景の表示範囲内の点（曲線はベイク後、表示範囲を挟む前後 1 点まで）。描く区間が無ければ null。
        /// Fit / RGB 分割の Slide は単色線ごとに描くのでここでは扱わない（呼び出し側で分岐）。
        /// </summary>
        private List<SlideStepElement> GetSlideBackgroundSteps(Slide slide, int tailTick)
        {
            float unit = UnitLaneWidth + BorderThickness;
            if (slide.StepNotes.Any(p => p.IsCurve))
            {
                // ベイク結果はキャッシュ済み。表示範囲を挟む前後1点まで含めて画面端まで線を繋げる
                var baked = GetBakedCurve(slide);
                int first = LowerBound(baked.Ticks, HeadTick + 1) - 1; // Tick <= HeadTick の最後
                int last = LowerBound(baked.Ticks, tailTick);          // Tick >= tailTick の最初
                if (first < 0) first = 0;
                if (last >= baked.Ticks.Length) last = baked.Ticks.Length - 1;
                if (last <= first) return null;

                var curveSteps = new List<SlideStepElement>(last - first + 1);
                for (int i = first; i <= last; i++)
                {
                    curveSteps.Add(new SlideStepElement
                    {
                        Point = new PointF(unit * baked.Lanes[i], GetYPositionFromTick(baked.Ticks[i])),
                        Width = unit * baked.Widths[i] - BorderThickness
                    });
                }
                return curveSteps;
            }

            // 通常の直線スライド
            var bg = new Slide.TapBase[] { slide.StartNote }.Concat(slide.StepNotes.OrderBy(p => p.Tick)).ToList();

            int stepHead = bg.LastOrDefault(p => p.Tick <= HeadTick)?.Tick ?? bg[0].Tick;
            int stepTail = bg.FirstOrDefault(p => p.Tick >= tailTick)?.Tick ?? bg[bg.Count - 1].Tick;

            return bg
                .Where(p => p.Tick >= stepHead && p.Tick <= stepTail)
                .Select(p => new SlideStepElement()
                {
                    Point = new PointF(unit * p.LaneIndex, GetYPositionFromTick(p.Tick)),
                    Width = unit * p.Width - BorderThickness
                })
                .ToList();
        }

        /// <summary>
        /// 单独的墙（只有一侧墙的场地 Slide）的场地范围：左墙的左侧保持场地外的灰色、右侧到 lane 24 为黑色；右墙反之。
        /// 作用域：横向只在游戏区域 0〜24 内（墙出界时被裁掉），纵向只在这面墙的 tick 区间内。
        /// 分层绘制：先画所有单墙的黑色，再在每面单墙的外侧盖回灰色，这样左右单墙同时存在时只有两墙之间是黑色；
        /// 完整场地与墙线在之后照常绘制（<see cref="DrawSlideBackgrounds"/>），不会被灰色盖住。
        /// </summary>
        private void DrawSingleWallAreas(DrawingContext dc, List<Slide> slides, int tailTick, float gameLaneWidth)
        {
            var walls = new List<Tuple<PointF[], bool>>(); // (墙所在的点, 是否为左墙)
            foreach (var slide in slides.Where(p => p.IsSingleWall))
            {
                var steps = GetSlideBackgroundSteps(slide, tailTick);
                if (steps == null || steps.Count < 2) continue;
                var ordered = steps.OrderBy(p => p.Point.Y).ToList();
                bool isLeft = !SlideMissingColors.Lacks(slide.MissingColor, LineKind.LeftSide);
                var points = ordered
                    .Select(p => isLeft ? p.Point : new PointF(p.Point.X + p.Width, p.Point.Y))
                    .ToArray();
                walls.Add(Tuple.Create(points, isLeft));
            }
            if (walls.Count == 0) return;

            var g = dc.Graphics;
            var prevMode = g.SmoothingMode;
            var prevClip = g.Clip;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float headY = GetYPositionFromTick(HeadTick), tailY = GetYPositionFromTick(tailTick);
            float margin = ClientSize.Height;
            g.SetClip(new RectangleF(0, Math.Min(headY, tailY) - margin, gameLaneWidth, Math.Abs(tailY - headY) + margin * 2), CombineMode.Intersect);

            // 墙与 x = edge 之间的区域
            PointF[] areaTo(PointF[] wall, float edge) =>
                wall.Concat(wall.Reverse().Select(p => new PointF(edge, p.Y))).ToArray();

            using (var bodyBrush = new SolidBrush(dc.ColorProfile.FieldSlideBodyColor))
            using (var outsideBrush = new SolidBrush(BackColor))
            {
                foreach (var wall in walls)
                    g.FillPolygon(bodyBrush, areaTo(wall.Item1, wall.Item2 ? gameLaneWidth : 0));
                foreach (var wall in walls)
                    g.FillPolygon(outsideBrush, areaTo(wall.Item1, wall.Item2 ? 0 : gameLaneWidth));
            }

            g.Clip = prevClip;
            prevClip.Dispose();
            g.SmoothingMode = prevMode;
        }

        /// <summary>
        /// Slide背景を描画します。filter に合う Slide のみ描画します（場地Slide・通常Slide・激光を別々の層で描くため）。
        /// </summary>
        private void DrawSlideBackgrounds(DrawingContext dc, List<Slide> slides, int tailTick, Func<Slide, bool> filter)
        {
            foreach (var slide in slides.Where(filter))
            {
                var visibleSteps = new Slide.TapBase[] { slide.StartNote }.Concat(slide.StepNotes.Where(p => p.IsVisible).OrderBy(p => p.Tick)).ToList();

                int visibleHead = visibleSteps.LastOrDefault(p => p.Tick <= HeadTick)?.Tick ?? visibleSteps[0].Tick;
                int visibleTail = visibleSteps.FirstOrDefault(p => p.Tick >= tailTick)?.Tick ?? visibleSteps[visibleSteps.Count - 1].Tick;

                var visibleStepPos = visibleSteps
                    .Where(p => p.Tick >= visibleHead && p.Tick <= visibleTail)
                    .Select(p => GetYPositionFromTick(p.Tick));

                if (slide.IsFit || slide.IsRgbSplit)
                {
                    // Slide-Fit 预览：源 Slide 作为编辑用模板，实际背景绘制为两条交叉编织路径。
                    // RGB 手柄的普通 Slide：红绿蓝各自弯曲，按烘焙后的单色 Slide 绘制（已缓存）。
                    var strands = slide.IsFit ? slide.BakeFitZigzag() : slide.GetRgbStrands().Values.ToList();
                    foreach (var strand in strands)
                    {
                        var strandPoints = new Slide.TapBase[] { strand.StartNote }
                            .Concat(strand.StepNotes.OrderBy(p => p.Tick))
                            .ToList();
                        int strandHead = strandPoints.LastOrDefault(p => p.Tick <= HeadTick)?.Tick
                            ?? strandPoints[0].Tick;
                        int strandTail = strandPoints.FirstOrDefault(p => p.Tick >= tailTick)?.Tick
                            ?? strandPoints[strandPoints.Count - 1].Tick;
                        var strandSteps = strandPoints
                            .Where(p => p.Tick >= strandHead && p.Tick <= strandTail)
                            .Select(p => new SlideStepElement
                            {
                                Point = new PointF(
                                    (UnitLaneWidth + BorderThickness) * p.LaneIndex,
                                    GetYPositionFromTick(p.Tick)),
                                Width = (UnitLaneWidth + BorderThickness) * p.Width - BorderThickness
                            })
                            .ToList();
                        var strandVisibleStepPos = strandPoints
                            .Where(p => p.IsTap || ((Slide.StepTap)p).IsVisible)
                            .Select(p => GetYPositionFromTick(p.Tick));

                        dc.DrawSlideBackground(
                            strandSteps,
                            strandVisibleStepPos,
                            ShortNoteHeight,
                            slide.IsColorful ? slide.ColorfulDisplayColor : slide.CenterlineColor,
                            slide.Variant,
                            strand.MissingColor,
                            UnitLaneWidth + BorderThickness);
                    }
                    continue;
                }

                var steps = GetSlideBackgroundSteps(slide, tailTick);
                if (steps == null) continue;

                dc.DrawSlideBackground(steps, visibleStepPos, ShortNoteHeight,
                    slide.IsColorful ? slide.ColorfulDisplayColor : slide.CenterlineColor,
                    slide.Variant, slide.MissingColor, UnitLaneWidth + BorderThickness);

                if (slide.IsBeam && slide.BeamShootOffset != 0 && slide.StartTick >= HeadTick && slide.StartTick <= tailTick)
                {
                    // 倾斜激光：起点中心偏移 BeamShootOffset 个 XUnit（= 半个 lane）处为发射位置
                    float center = slide.StartLaneIndex + slide.StartWidth / 2f;
                    float y = GetYPositionFromTick(slide.StartTick);
                    dc.DrawBeamShootMarker(
                        new PointF((UnitLaneWidth + BorderThickness) * (center + slide.BeamShootOffset / 2f), y),
                        new PointF((UnitLaneWidth + BorderThickness) * center, y),
                        ShortNoteHeight);
                }
            }
        }

        /// <summary>
        /// PATTERN(段落变体 HOLD)の Ongeki Check 後の姿を返します。Check が置換できない HOLD(不可用/宽度或位置不合法)は false。
        /// </summary>
        private bool TryGetPatternPreview(Hold hold, out HoldVariants.CompileResult result)
        {
            result = null;
            if (!HoldVariants.IsAvailable(hold.Variant) || !HoldVariants.IsValidWidth(hold.Variant, hold.Width)) return false;
            if (hold.LaneIndex < 0 || hold.LaneIndex + hold.Width > Constants.LanesCount) return false;
            result = HoldVariants.Compile(hold);
            return true;
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            base.OnPaint(pe);

            // ControlStyles.Opaque により背景は自動描画されないため、場地外の色で明示的に塗りつぶす
            pe.Graphics.Clear(BackColor);

            // Y軸の正方向をTick増加方向として描画 (y = 0 はコントロール下端)
            // コントロールの中心に描画したいなら後でTranslateしといてね
            var prevMatrix = pe.Graphics.Transform;
            pe.Graphics.Transform = GetDrawingMatrix(prevMatrix);

            var dc = new DrawingContext(pe.Graphics, ColorProfile);

            float laneWidth = LaneWidth;
            float gameLaneWidth = UnitLaneWidth * Constants.LanesCount + BorderThickness * (Constants.LanesCount - 1);
            int tailTick = HeadTick + (int)(ClientSize.Height * UnitBeatTick / UnitBeatHeight);

            var slides = Notes.Slides.Where(p => p.StartTick <= tailTick && p.StartTick + p.GetDuration() >= HeadTick).ToList();
            var holds = Notes.Holds.Where(p => p.StartTick <= tailTick && p.StartTick + p.GetDuration() >= HeadTick).ToList();

            // PATTERN(段落变体)：显示 Ongeki Check 之后的样子（场地 + 红绿蓝 Slide），不再画 HOLD 本体
            var patternHolds = new HashSet<Hold>();
            var patternSlides = new HashSet<Slide>();
            foreach (var hold in holds.Where(p => p.Variant != HoldVariant.Normal))
            {
                HoldVariants.CompileResult preview;
                if (!TryGetPatternPreview(hold, out preview)) continue;
                patternHolds.Add(hold);
                slides.Add(preview.Field);
                slides.AddRange(preview.Slides);
                patternSlides.Add(preview.Field);
                foreach (var ps in preview.Slides) patternSlides.Add(ps);
            }

            // 場地Slide(最下層)：单独的墙的场地范围先画，完整场地与墙线画在上面
            DrawSingleWallAreas(dc, slides, tailTick, gameLaneWidth);
            DrawSlideBackgrounds(dc, slides, tailTick, p => p.IsField);

            // レーン分割線描画
            using (var lightPen = new Pen(LaneBorderLightColor, BorderThickness))
            using (var darkPen = new Pen(LaneBorderDarkColor, BorderThickness))
            {
                // ゲーム内の有効レーン（0〜LanesCount-1）のみグリッド線を描画
                // 拡張レーンにはグリッド線なし（ノート配置は可能）
                // 奇数番目の境界と三分割線（LanesCount/3, 2*LanesCount/3）は暗色
                int thirdStep = Constants.LanesCount / 3;
                for (int i = 0; i <= Constants.LanesCount; i++)
                {
                    bool isThird = i % thirdStep == 0 && i > 0 && i < Constants.LanesCount;
                    float x = i * (UnitLaneWidth + BorderThickness);
                    pe.Graphics.DrawLine(i % 2 != 0 || isThird ? darkPen : lightPen, x, GetYPositionFromTick(HeadTick), x, GetYPositionFromTick(tailTick));
                }
            }


            // 時間ガイドの描画
            // そのイベントが含まれる小節(ただし[小節開始Tick, 小節開始Tick + 小節Tick)の範囲)からその拍子を適用
            var sigs = ScoreEvents.TimeSignatureChangeEvents.OrderBy(p => p.Tick).ToList();

            using (var beatPen = new Pen(BeatLineColor, BorderThickness))
            using (var barPen = new Pen(BarLineColor, BorderThickness))
            {
                // 最初の拍子
                int firstBarLength = UnitBeatTick * 4 * sigs[0].Numerator / sigs[0].Denominator;
                int barTick = UnitBeatTick * 4;

                for (int i = HeadTick / (barTick / sigs[0].Denominator); sigs.Count < 2 || i * barTick / sigs[0].Denominator < sigs[1].Tick / firstBarLength * firstBarLength; i++)
                {
                    int tick = i * barTick / sigs[0].Denominator;
                    float y = GetYPositionFromTick(tick);
                    pe.Graphics.DrawLine(i % sigs[0].Numerator == 0 ? barPen : beatPen, 0, y, gameLaneWidth, y);
                    if (tick > tailTick) break;
                }

                // その後の拍子
                int pos = 0;
                for (int j = 1; j < sigs.Count; j++)
                {
                    int prevBarLength = barTick * sigs[j - 1].Numerator / sigs[j - 1].Denominator;
                    int currentBarLength = barTick * sigs[j].Numerator / sigs[j].Denominator;
                    pos += (sigs[j].Tick - pos) / prevBarLength * prevBarLength;
                    if (pos > tailTick) break;
                    for (int i = HeadTick - pos < 0 ? 0 : (HeadTick - pos) / (barTick / sigs[j].Denominator); pos + i * (barTick / sigs[j].Denominator) < tailTick; i++)
                    {
                        if (j < sigs.Count - 1 && i * barTick / sigs[j].Denominator >= (sigs[j + 1].Tick - pos) / currentBarLength * currentBarLength) break;
                        float y = GetYPositionFromTick(pos + i * barTick / sigs[j].Denominator);
                        pe.Graphics.DrawLine(i % sigs[j].Numerator == 0 ? barPen : beatPen, 0, y, gameLaneWidth, y);
                    }
                }
            }

            using (var posPen = new Pen(Color.FromArgb(196, 0, 0)))
            {
                float y = GetYPositionFromTick(CurrentTick);
                pe.Graphics.DrawLine(posPen, -UnitLaneWidth * 2, y, gameLaneWidth, y);
            }

            // ノート描画
            // ロングノーツ背景
            // HOLD
            foreach (var hold in holds)
            {
                var holdRect = new RectangleF(
                    (UnitLaneWidth + BorderThickness) * hold.LaneIndex + BorderThickness,
                    GetYPositionFromTick(hold.StartTick),
                    (UnitLaneWidth + BorderThickness) * hold.Width - BorderThickness,
                    GetYPositionFromTick(hold.Duration) - GetYPositionFromTick(0)
                    );
                if (patternHolds.Contains(hold))
                {
                    // PATTERN：只描出范围，内容由检查后的预览 Slide 表现
                    using (var outline = new Pen(GetHoldVariantColor(hold.Variant)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
                        pe.Graphics.DrawRectangle(outline, holdRect.X, holdRect.Y, holdRect.Width, holdRect.Height);
                    continue;
                }
                dc.DrawHoldBackground(holdRect);
                if (hold.Variant != HoldVariant.Normal)
                {
                    // 段落变体(无法预览时)：叠加一层区分色，并在上方写出 N-key
                    using (var tint = new SolidBrush(GetHoldVariantColor(hold.Variant)))
                        pe.Graphics.FillRectangle(tint, holdRect);
                }
            }

            // SLA
            foreach (var sla in Notes.Slas.Where(p => p.StartTick <= tailTick && p.EndTick >= HeadTick))
            {
                var chanColor = GetSlaChannelColor(sla.Channel);
                dc.DrawSlaBackground(new RectangleF(
                    (UnitLaneWidth + BorderThickness) * sla.LaneIndex + BorderThickness,
                    GetYPositionFromTick(sla.StartTick),
                    (UnitLaneWidth + BorderThickness) * sla.Width - BorderThickness,
                    GetYPositionFromTick(sla.Duration) - GetYPositionFromTick(0)
                ), chanColor);
            }

            // SLIDE (場地Slideは最下層で描画済み)
            DrawSlideBackgrounds(dc, slides, tailTick, p => p.Variant == SlideVariant.Normal);
            // 彩色线画在 Slide 之上
            DrawSlideBackgrounds(dc, slides, tailTick, p => p.IsColorful);
            // 激光（半透明）画在 Slide 之上
            DrawSlideBackgrounds(dc, slides, tailTick, p => p.IsBeam);
            DrawLineNotes(dc, tailTick);
            DrawExSideOverlays(dc, tailTick);

            // 中継点
            foreach (var hold in holds)
            {
                if (patternHolds.Contains(hold)) continue;
                dc.DrawHoldEnd(GetRectFromNotePosition(hold.StartTick + hold.Duration, hold.LaneIndex, hold.Width));
            }

            foreach (var slide in slides)
            {
                if (patternSlides.Contains(slide)) continue; // PATTERN 预览不画终点（避免双端点）
                var orderedSteps = slide.StepNotes.OrderBy(p => p.TickOffset).ToList();
                for (int i = 0; i < orderedSteps.Count; i++)
                {
                    var step = orderedSteps[i];
                    RectangleF rect = GetRectFromNotePosition(step.Tick, step.LaneIndex, step.Width);
                    bool isLastStep = (i == orderedSteps.Count - 1);
                    if (!isLastStep && HideSlideJointsAndDamages) continue;
                    if (!step.IsVisible)
                    {
                        dc.DrawSlideStepInvisible(rect);
                        continue;
                    }
                    switch (step.CurveType)
                    {
                        case SlideCurveType.Curve: dc.DrawSlideCurve(rect); break;
                        case SlideCurveType.Symmetry: dc.DrawSlideSymmetry(rect); break;
                        case SlideCurveType.Fit: dc.DrawSlideFitCurve(rect); break;
                        case SlideCurveType.Stair: dc.DrawSlideStair(rect); break;
                        case SlideCurveType.Function: dc.DrawSlideFunction(rect); break;
                        default:
                            if (SlideCurveTypes.IsRgb(step.CurveType)) dc.DrawSlideRgb(rect, step.CurveType);
                            else dc.DrawSlideStep(rect);
                            break;
                    }
                }
            }

            // 始点
            foreach (var hold in holds)
            {
                if (patternHolds.Contains(hold)) continue;
                dc.DrawHoldBegin(GetRectFromNotePosition(hold.StartTick, hold.LaneIndex, hold.Width));
            }

            foreach (var slide in slides)
            {
                dc.DrawSlideBegin(GetRectFromNotePosition(slide.StartTick, slide.StartNote.LaneIndex, slide.StartWidth));
            }

            // TAP, BELL(ExTAP), FLICK, DAMAGE
            foreach (var note in Notes.Flicks.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
            {
                DrawFlickNote(pe.Graphics, GetRectFromNotePosition(note.Tick, note.LaneIndex, note.Width), note.Direction);
            }

            // CHIP / LONG 画在 FLICK 之上，否则 FLICK 会盖住键和墙键
            DrawLineBoundNotes(dc, tailTick);

            foreach (var note in Notes.Taps.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
            {
                dc.DrawTap(GetRectFromNotePosition(note.Tick, note.LaneIndex, note.Width));
            }

            foreach (var note in Notes.ExTaps.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
            {
                // 与子弹同一画法的黄色圆环，中心落在 lane 边界上
                pe.Graphics.DrawBullet(GetBulletCenter(note.Tick, note.LaneIndex), BulletDisplayWidth, BulletShape.Circle, NoteGraphics.BellColor, true);
            }

            if (!HideDamageNotes && !HideSlideJointsAndDamages)
            {
                foreach (var note in Notes.Damages.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
                {
                    dc.DrawDamage(GetRectFromNotePosition(note.Tick, note.LaneIndex, note.Width));
                }
            }

            // 长按调速中的子弹：轨迹预览画在子弹下层
            if (SpeedEditingBullet != null) DrawBulletTrajectoryPreview(pe.Graphics, SpeedEditingBullet);

            DrawBullets(pe.Graphics, tailTick);

            // CRUSH（ライン＋自動生成ノート）
            // 中间块不足2个时（例如 quantizeTick=0），从 CrushLane 起始→结束画直线
            foreach (var crush in Notes.Crushes.Where(p => DrawFlatHeightNotes && p.StartTick <= tailTick && p.EndTick >= HeadTick))
            {
                crush.RegenerateNotes();
                var visibleNotes = crush.GeneratedNotes.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick).OrderBy(p => p.Tick).ToList();

                // 获取该 Crush 的第一个 CrushLane 的颜色作为线段颜色
                // 如果设置了 LaneColor 则使用该颜色，否则使用默认 CrushLineColor
                Color lineColor = dc.ColorProfile.CrushLineColor;
                if (crush.CrushLanes.Count > 0 && crush.CrushLanes[0].LaneColor != Color.Empty)
                    lineColor = crush.CrushLanes[0].LaneColor;

                if (visibleNotes.Count >= 2)
                {
                    // 有中间块：画折线连接各点
                    for (int i = 0; i < visibleNotes.Count - 1; i++)
                    {
                        var from = visibleNotes[i];
                        var to = visibleNotes[i + 1];
                        float x1 = (UnitLaneWidth + BorderThickness) * (from.LaneIndex + from.Width / 2f);
                        float y1 = GetYPositionFromTick(from.Tick);
                        float x2 = (UnitLaneWidth + BorderThickness) * (to.LaneIndex + to.Width / 2f);
                        float y2 = GetYPositionFromTick(to.Tick);
                        dc.DrawCrushLine(x1, y1, x2, y2, ShortNoteHeight, lineColor);
                    }
                }
                else
                {
                    // 无中间块（quantizeTick=0）：从每个CrushLane的Start到End画直线
                    foreach (var lane in crush.CrushLanes)
                    {
                        float x1 = (UnitLaneWidth + BorderThickness) * (lane.StartLaneIndex + lane.StartWidth / 2f);
                        float y1 = GetYPositionFromTick(lane.StartTick);
                        float x2 = (UnitLaneWidth + BorderThickness) * (lane.EndLaneIndex + lane.EndWidth / 2f);
                        float y2 = GetYPositionFromTick(lane.EndTick);
                        dc.DrawCrushLine(x1, y1, x2, y2, ShortNoteHeight, lineColor);
                    }
                }

                foreach (var crushNote in visibleNotes)
                {
                    dc.DrawCrushNote(GetRectFromNotePosition(crushNote.Tick, crushNote.LaneIndex, crushNote.Width));
                }
            }

            // 選択範囲描画
            if (Editable) DrawSelectionRange(pe.Graphics);

            // Y軸反転させずにTick = 0をY軸原点とする座標系へ
            pe.Graphics.Transform = GetDrawingMatrix(prevMatrix, false);

            using (var font = new Font("MS Gothic", 8))
            {
                SizeF strSize = pe.Graphics.MeasureString("000", font);

                
                foreach (var hold in holds.Where(p => p.Variant != HoldVariant.Normal))
                {
                    string text = HoldVariants.DisplayName(hold.Variant) + (HoldVariants.IsAvailable(hold.Variant) ? "" : " (N/A)");
                    var labelPoint = new PointF((UnitLaneWidth + BorderThickness) * hold.LaneIndex + 2, -GetYPositionFromTick(hold.StartTick + hold.Duration) + 1);
                    pe.Graphics.DrawString(text, font, Brushes.White, labelPoint);
                }

                // 小節番号描画
                int barTick = UnitBeatTick * 4;
                int barCount = 0;
                int pos = 0;

                for (int j = 0; j < sigs.Count; j++)
                {
                    if (pos > tailTick) break;
                    int currentBarLength = (UnitBeatTick * 4) * sigs[j].Numerator / sigs[j].Denominator;
                    for (int i = 0; pos + i * currentBarLength < tailTick; i++)
                    {
                        if (j < sigs.Count - 1 && i * currentBarLength >= (sigs[j + 1].Tick - pos) / currentBarLength * currentBarLength) break;

                        int tick = pos + i * currentBarLength;
                        barCount++;
                        if (tick < HeadTick) continue;
                        var point = new PointF(-strSize.Width, -GetYPositionFromTick(tick) - strSize.Height);
                        pe.Graphics.DrawString(string.Format("{0:000}", barCount), font, Brushes.White, point);
                    }

                    if (j < sigs.Count - 1)
                        pos += (sigs[j + 1].Tick - pos) / currentBarLength * currentBarLength;
                }

                float rightBase = (UnitLaneWidth + BorderThickness) * Constants.LanesCount + strSize.Width / 3;

                // BPM描画
                using (var bpmBrush = new SolidBrush(Color.FromArgb(0, 192, 0)))
                {
                    foreach (var item in ScoreEvents.BpmChangeEvents.Where(p => p.Tick >= HeadTick && p.Tick < tailTick))
                    {
                        var point = new PointF(rightBase, -GetYPositionFromTick(item.Tick) - strSize.Height);
                        pe.Graphics.DrawString(Regex.Replace(item.Bpm.ToString(), @"\.0$", "").PadLeft(3), font, Brushes.Lime, point);
                    }
                }

                // 拍子記号描画
                using (var sigBrush = new SolidBrush(Color.FromArgb(216, 116, 0)))
                {
                    foreach (var item in sigs.Where(p => p.Tick >= HeadTick && p.Tick < tailTick))
                    {
                        var point = new PointF(rightBase + strSize.Width, -GetYPositionFromTick(item.Tick) - strSize.Height);
                        pe.Graphics.DrawString(string.Format("{0}/{1}", item.Numerator, item.Denominator), font, sigBrush, point);
                    }
                }

                // ハイスピ描画（グループ別の色で表示）
                {
                    foreach (var item in ScoreEvents.HighSpeedChangeEvents.Where(p => p.Tick >= HeadTick && p.Tick < tailTick))
                    {
                        var point = new PointF(rightBase + strSize.Width * 2, -GetYPositionFromTick(item.Tick) - strSize.Height);
                        using (var hsBrush = new SolidBrush(GetSlaChannelColor(item.Group)))
                        {
                            string text = item.Group == 0
                                ? string.Format("x{0: 0.00;-0.00}", item.SpeedRatio)
                                : string.Format("[{0}]x{1: 0.00;-0.00}", GroupToLetter(item.Group), item.SpeedRatio);
                            pe.Graphics.DrawString(text, font, hsBrush, point);
                        }
                    }
                }

                // BOSS WAVE描画（时间上最后一个导出为 BOSS，其余为 WAVE2；放在变速文字右边避免重叠）
                {
                    var lastWave = ScoreEvents.BossWaveEvents.OrderBy(p => p.Tick).LastOrDefault();
                    using (var bossBrush = new SolidBrush(Color.FromArgb(230, 50, 50)))
                    using (var waveBrush = new SolidBrush(Color.FromArgb(255, 128, 192)))
                    {
                        foreach (var item in ScoreEvents.BossWaveEvents.Where(p => p.Tick >= HeadTick && p.Tick < tailTick))
                        {
                            var point = new PointF(rightBase + strSize.Width * 5, -GetYPositionFromTick(item.Tick) - strSize.Height);
                            bool isBoss = item == lastWave;
                            pe.Graphics.DrawString(isBoss ? "BOSS" : "WAVE2", font, isBoss ? bossBrush : waveBrush, point);
                        }
                    }
                }

                // 长按调速中的子弹：右边显示速度
                if (SpeedEditingBullet != null)
                {
                    var bullet = SpeedEditingBullet;
                    var center = GetBulletCenter(bullet.Tick, bullet.LaneIndex);
                    float halfWidth = NoteGraphics.GetBulletSize(bullet.Variant, BulletDisplayWidth).Width / 2;
                    string text = bullet.Speed.ToString("0.00####", System.Globalization.CultureInfo.InvariantCulture);
                    var textSize = pe.Graphics.MeasureString(text, font);
                    var point = new PointF(center.X + halfWidth + 2, -center.Y - textSize.Height / 2);
                    using (var back = new SolidBrush(Color.FromArgb(160, 0, 0, 0)))
                        pe.Graphics.FillRectangle(back, new RectangleF(point, textSize));
                    pe.Graphics.DrawString(text, font, Brushes.White, point);
                }
            }

            pe.Graphics.Transform = prevMatrix;
        }

        /// <summary>
        /// SLAチャンネル（またはSLPグループ）に対応する色を取得します。
        /// </summary>
        private Color GetSlaChannelColor(int channel)
        {
            if (channel < 0 || channel >= ColorProfile.SlaChannelColors.Length)
                return Color.FromArgb(128, 128, 128);
            return ColorProfile.SlaChannelColors[channel];
        }

        /// <summary>
        /// グループ番号を表示用の文字に変換します。
        /// 0〜9はそのまま、10〜14はA〜Eに変換します。
        /// </summary>
        private static string GroupToLetter(int group)
        {
            if (group >= 0 && group <= 9)
                return group.ToString();
            if (group >= 10 && group <= 14)
                return ((char)('A' + group - 10)).ToString();
            return group.ToString();
        }

        private Matrix GetDrawingMatrix(Matrix baseMatrix)
        {
            return GetDrawingMatrix(baseMatrix, true);
        }

        private Matrix GetDrawingMatrix(Matrix baseMatrix, bool flipY)
        {
            Matrix matrix = baseMatrix.Clone();
            if (flipY)
            {
                // 反転してY軸増加方向を時間軸に
                matrix.Scale(1, -1);
            }
            // ずれたコントロール高さ分を補正
            matrix.Translate(0, ClientSize.Height - 1, MatrixOrder.Append);
            // 水平方向に対してゲーム領域（0〜15）を中央に寄せる
            // 左側（-8〜-1）と右側（16〜23）に拡張領域が広がる
            float glw = UnitLaneWidth * Constants.LanesCount + BorderThickness * (Constants.LanesCount - 1);
            matrix.Translate((ClientSize.Width - glw) / 2, 0);

            return matrix;
        }

        private float GetYPositionFromTick(int tick)
        {
            return (tick - HeadTick) * UnitBeatHeight / UnitBeatTick;
        }

        protected int GetTickFromYPosition(float y)
        {
            return (int)(y * UnitBeatTick / UnitBeatHeight) + HeadTick;
        }

        protected int GetQuantizedTick(int tick)
        {
            var sigs = ScoreEvents.TimeSignatureChangeEvents.OrderBy(p => p.Tick).ToList();

            int head = 0;
            for (int i = 0; i < sigs.Count; i++)
            {
                int barTick = UnitBeatTick * 4 * sigs[i].Numerator / sigs[i].Denominator;

                if (i < sigs.Count - 1)
                {
                    int nextHead = head + (sigs[i + 1].Tick - head) / barTick * barTick;
                    if (tick >= nextHead)
                    {
                        head = nextHead;
                        continue;
                    }
                }

                int headBarTick = head + (tick - head) / barTick * barTick;
                int offsetCount = (int)Math.Round((float)(tick - headBarTick) / QuantizeTick);
                int maxOffsetCount = (int)(barTick / QuantizeTick);
                int remnantTick = barTick - (int)(maxOffsetCount * QuantizeTick);
                return headBarTick + ((tick - headBarTick >= barTick - remnantTick / 2) ? barTick : (int)(offsetCount * QuantizeTick));
            }

            throw new InvalidOperationException();
        }

        private RectangleF GetRectFromNotePosition(int tick, int laneIndex, int width)
        {
            if (width <= 0)
            {
                // Slide 中继点宽度可为 0 或负数（右端在左端左侧）：取两端之间的区间，左右各补 1/4 lane 以便看见和点中
                float left = (UnitLaneWidth + BorderThickness) * (laneIndex + width);
                float right = (UnitLaneWidth + BorderThickness) * laneIndex;
                float pad = UnitLaneWidth / 4f;
                return new RectangleF(left - pad, GetYPositionFromTick(tick) - ShortNoteHeight / 2, right - left + pad * 2, ShortNoteHeight);
            }

            return new RectangleF(
                (UnitLaneWidth + BorderThickness) * laneIndex + BorderThickness,
                GetYPositionFromTick(tick) - ShortNoteHeight / 2,
                (UnitLaneWidth + BorderThickness) * width - BorderThickness,
                ShortNoteHeight
                );
        }

        private RectangleF GetClickableRectFromNotePosition(int tick, int laneIndex, int width)
        {
            return GetRectFromNotePosition(tick, laneIndex, width).Expand(1, 3);
        }

        /// <summary>
        /// BELL(ExTAP) は左端ではなく中心が位置を表すため、描画/当たり判定用の矩形を半グリッド左へずらす。
        /// 他のノートは <see cref="GetRectFromNotePosition(int, int, int)"/> と同じ。
        /// </summary>
        private RectangleF GetRectFromNotePosition(INotePosition note)
        {
            RectangleF rect = GetRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
            if (note is ExTap) rect.Offset(-(UnitLaneWidth + BorderThickness) / 2f, 0);
            return rect;
        }

        private RectangleF GetClickableRectFromNotePosition(INotePosition note)
        {
            return GetRectFromNotePosition(note).Expand(1, 3);
        }

        private int GetNewNoteLaneIndex(float xpos, int width)
        {
            int newNoteLaneIndex = (int)Math.Round(xpos / (UnitLaneWidth + BorderThickness) - width / 2);
            return Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, newNoteLaneIndex));
        }

        private Rectangle GetSelectionRect()
        {
            int minTick = SelectedRange.Duration < 0 ? SelectedRange.StartTick + SelectedRange.Duration : SelectedRange.StartTick;
            int maxTick = SelectedRange.Duration < 0 ? SelectedRange.StartTick : SelectedRange.StartTick + SelectedRange.Duration;
            var start = new Point(SelectedRange.StartLaneIndex * (UnitLaneWidth + BorderThickness), (int)GetYPositionFromTick(minTick) - ShortNoteHeight);
            var end = new Point((SelectedRange.StartLaneIndex + SelectedRange.SelectedLanesCount) * (UnitLaneWidth + BorderThickness), (int)GetYPositionFromTick(maxTick) + ShortNoteHeight);
            return new Rectangle(start.X, start.Y, end.X - start.X, end.Y - start.Y);
        }

        protected void DrawSelectionRange(Graphics g)
        {
            Rectangle selectedRect = GetSelectionRect();
            g.DrawXorRectangle(PenStyles.Dot, g.Transform.TransformPoint(selectedRect.Location), g.Transform.TransformPoint(selectedRect.Location + selectedRect.Size));
        }

        /// <summary>chip / long 可以绑定的宿主：Slide（Fit 除外，曲线 Slide 沿烘焙后的曲线）、PATTERN、Line。</summary>
        private IEnumerable<ILineHost> GetLineHosts()
        {
            return Notes.Slides.Where(p => !p.IsBindingDisabled).Cast<ILineHost>()
                .Concat(Notes.Holds.Where(p => p.Variant != HoldVariant.Normal))
                .Concat(Notes.Lines);
        }

        /// <summary>tick 处离 scorePos 最近的线（1.5 lane 以内）。</summary>
        private bool TryFindLineAt(PointF scorePos, int tick, out LineRef line)
        {
            return LineHostHelper.TryFindNearestLine(GetLineHosts(), tick, scorePos.X / (UnitLaneWidth + BorderThickness), 1.5f, out line);
        }

        /// <summary>可以有 exside 标记的墙的宿主：场地 Slide（Fit 除外）与 Pattern(变体 HOLD)。LINE 的墙暂不支持。</summary>
        private IEnumerable<IExSideHost> GetExSideHosts()
        {
            return Notes.Slides.Where(p => p.IsField && !p.IsBindingDisabled).Cast<IExSideHost>()
                .Concat(Notes.Holds.Where(p => p.Variant != HoldVariant.Normal));
        }

        /// <summary>EX 工具：scorePos 附近（1.5 lane 以内）tick 处最近的墙（LeftSide/RightSide）。</summary>
        private bool TryFindWallAt(PointF scorePos, int tick, out IExSideHost host, out LineKind side)
        {
            host = null;
            side = LineKind.LeftSide;
            float x = scorePos.X / (UnitLaneWidth + BorderThickness);
            float best = 1.5f;
            bool found = false;
            foreach (var h in GetExSideHosts())
            {
                foreach (var kind in new[] { LineKind.LeftSide, LineKind.RightSide })
                {
                    float pos;
                    if (!h.TryGetLinePosition(kind, 0, tick, out pos)) continue;
                    float d = Math.Abs(pos - x);
                    if (d > best) continue;
                    best = d;
                    host = h;
                    side = kind;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>
        /// 宿主 host 上，tick 落在相邻哪两个分段点之间（Pattern 只有起止两个节点，即整段长度；曲线 Slide 按非曲线节点分段）。
        /// 没有落在任何一段里（tick 超出宿主的时间范围）时返回 false。
        /// </summary>
        private static bool TryGetSegmentAt(IExSideHost host, int tick, out int startTick, out int endTick)
        {
            var ticks = host.GetExSideSegmentTicks().Distinct().OrderBy(t => t).ToList();
            for (int i = 0; i < ticks.Count - 1; i++)
            {
                if (tick >= ticks[i] && tick <= ticks[i + 1])
                {
                    startTick = ticks[i];
                    endTick = ticks[i + 1];
                    return true;
                }
            }
            startTick = endTick = 0;
            return false;
        }

        /// <summary>绑定音符在 tick 处的点击判定范围。</summary>
        private bool TryGetLineBoundRect(LineBoundNote note, int tick, out RectangleF rect)
        {
            rect = RectangleF.Empty;
            float pos;
            if (!note.TryGetPosition(tick, out pos)) return false;
            float x = (UnitLaneWidth + BorderThickness) * pos;
            float w = LineBoundNoteWidth;
            float h = ShortNoteHeight * 1.4f;
            // 墙上的音符向场内伸出
            float left = note.Color == LineKind.LeftSide ? x : note.Color == LineKind.RightSide ? x - w : x - w / 2;
            rect = new RectangleF(left, GetYPositionFromTick(tick) - h / 2, w, h).Expand(1, 3);
            return true;
        }

        private static int GetBoundStartTick(LineBoundNote note)
        {
            return note is LineChip chip ? chip.Tick : ((LineLong)note).StartTick;
        }

        /// <summary>把绑定音符的起点移到 tick（long 保持长度）。</summary>
        private static void MoveBoundNoteTo(LineBoundNote note, int tick)
        {
            if (note is LineChip chip)
            {
                chip.Tick = tick;
                return;
            }
            var lineLong = (LineLong)note;
            int duration = lineLong.EndTick - lineLong.StartTick;
            lineLong.StartTick = tick;
            lineLong.EndTick = lineLong.StartTick + duration;
        }

        /// <summary>子弹的显示宽度（圆形的直径）= 1 lane。</summary>
        private float BulletDisplayWidth { get { return UnitLaneWidth + BorderThickness; } }

        /// <summary>子弹的中心。与 BELL 一样落在 lane 边界上。</summary>
        private PointF GetBulletCenter(int tick, int laneIndex)
        {
            return new PointF((UnitLaneWidth + BorderThickness) * laneIndex + BorderThickness / 2f, GetYPositionFromTick(tick));
        }

        private RectangleF GetBulletRect(Bullet bullet)
        {
            var center = GetBulletCenter(bullet.Tick, bullet.LaneIndex);
            var size = NoteGraphics.GetBulletSize(bullet.Variant, BulletDisplayWidth);
            return new RectangleF(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);
        }

        /// <summary>scorePos 处的子弹（后放的画在上层，优先命中）。</summary>
        private Bullet HitTestBullet(PointF scorePos)
        {
            int tailTick = TailTick;
            return Notes.Bullets.Reverse().FirstOrDefault(p => p.Tick >= HeadTick && p.Tick <= tailTick && GetBulletRect(p).Expand(1, 2).Contains(scorePos));
        }

        private static int ClampBulletLaneIndex(int laneIndex)
        {
            return Math.Min(Constants.LaneMaxExclusive - 1, Math.Max(Constants.LaneMin, laneIndex));
        }

        /// <summary>离 x 最近的 lane 边界（与 BELL 相同）。</summary>
        private int GetBulletLaneIndex(float x)
        {
            return ClampBulletLaneIndex((int)Math.Floor(x / (UnitLaneWidth + BorderThickness) + 0.5f));
        }

        /// <summary>
        /// 放置子弹用：点击处的 Damage。横向在 Damage 两端（各向外半格）以内，
        /// 纵向离 Damage 最近且不超过 1 lane 宽的那个（子弹以 Damage 为中心上下伸出约这么多）。没有时返回 null。
        /// </summary>
        private Damage FindDamageAt(PointF scorePos)
        {
            float laneStep = UnitLaneWidth + BorderThickness;
            int tailTick = TailTick;
            Damage nearest = null;
            float best = BulletDisplayWidth;
            foreach (var damage in Notes.Damages.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
            {
                if (scorePos.X < laneStep * (damage.LaneIndex - 0.5f) || scorePos.X > laneStep * (damage.LaneIndex + damage.Width + 0.5f)) continue;
                float distance = Math.Abs(GetYPositionFromTick(damage.Tick) - scorePos.Y);
                if (distance > best) continue;
                best = distance;
                nearest = damage;
            }
            return nearest;
        }

        /// <summary>note が DAMAGE なら、その上の子弹の状态快照。否则为空。</summary>
        private Dictionary<Bullet, BulletState> CaptureBulletsOn(TappableBase note)
        {
            var damage = note as Damage;
            return Notes.Bullets.Where(p => damage != null && p.Damage == damage).ToDictionary(p => p, p => p.CaptureState());
        }

        /// <summary>
        /// DAMAGE の幅変更中：上面的子弹保持绝对位置（重新计算相对左端的偏移），
        /// 并且 Damage 不能缩到把子弹留在外面。note 不是 DAMAGE 或上面没有子弹时原样返回 source。
        /// </summary>
        private IObservable<MouseEventArgs> KeepBulletsOnDamage(TappableBase note, IObservable<MouseEventArgs> source)
        {
            var damage = note as Damage;
            var lanes = Notes.Bullets.Where(p => damage != null && p.Damage == damage).ToDictionary(p => p, p => p.LaneIndex);
            if (lanes.Count == 0) return source;
            int minLane = lanes.Values.Min();
            int maxLane = lanes.Values.Max();
            return source.Do(p =>
            {
                int left = Math.Min(damage.LaneIndex, minLane);
                int right = Math.Max(damage.LaneIndex + damage.Width, maxLane);
                damage.SetPosition(left, right - left);
                foreach (var item in lanes) item.Key.LaneOffset = item.Value - left;
            });
        }

        /// <summary>把 Damage 的幅変更操作与其上子弹的偏移变化合成一个操作。</summary>
        private static IOperation WithBulletChanges(IOperation op, Dictionary<Bullet, BulletState> bulletsBefore)
        {
            var changes = bulletsBefore
                .Where(p => !p.Key.CaptureState().SameAs(p.Value))
                .Select(p => (IOperation)new ChangeBulletOperation(p.Key, p.Value, p.Key.CaptureState(), "调整 BULLET 位置"))
                .ToList();
            if (changes.Count == 0) return op;
            return new CompositeOperation(op.Description, new[] { op }.Concat(changes).ToList());
        }

        /// <summary>轨迹预览的分段（命中前的毫秒数）：0〜400 亮灰，400〜700 红，更早为暗灰。</summary>
        private const double BulletPreviewNearMs = 400;
        private const double BulletPreviewFarMs = 700;

        /// <summary>
        /// 子弹轨迹预览（v2.7）：从发射点到落点的一条线，纵轴是谱面时间。
        /// 官方渲染器里子弹在 x 上从发射点线性移动到落点，飞行时间 = note 可见时间 ÷ 速度；
        /// 可见时间按 700ms（常见调速 400〜700ms 的慢端）算，所以发射点在命中前 700ms ÷ 速度处，速度 10 时只有 70ms。
        /// 发射点（xUnit，1 lane = 2，x = 2 * lane - 24）：直线 UPS = 子弹 x + PlaceOffset；中心 CEN = PlaceOffset；
        /// 敌机 ENE 的敌机位置在编辑器里未知，按敌机在中心（同 CEN）近似。随机偏移不计。
        /// 速度 0 的子弹一直停在落点，不画。
        /// </summary>
        private void DrawBulletTrajectoryPreview(Graphics g, Bullet bullet)
        {
            var damage = bullet.Damage;
            if (damage == null || bullet.Speed <= 0) return;

            TimeCalculator calc;
            try
            {
                calc = new TimeCalculator(UnitBeatTick, ScoreEvents.BpmChangeEvents);
            }
            catch (ArgumentException)
            {
                return; // tick 0 没有 BPM
            }

            double flightMs = BulletPreviewFarMs / (double)bullet.Speed;
            float targetLane = bullet.LaneIndex;
            float spawnLane = damage.Shooter == BulletShooter.Straight
                ? targetLane + damage.PlaceOffset / 2f
                : Constants.LanesCount / 2f + damage.PlaceOffset / 2f;
            double hitTime = calc.GetTimeFromTick(bullet.Tick);
            float unit = UnitLaneWidth + BorderThickness;

            // 命中前 ms 毫秒时子弹的位置。按时间采样，BPM 变化处轨迹会折弯。
            PointF pointAt(double ms)
            {
                float lane = targetLane + (spawnLane - targetLane) * (float)(ms / flightMs);
                int tick = calc.GetTickFromTime(hitTime - ms / 1000);
                return new PointF(unit * lane + BorderThickness / 2f, GetYPositionFromTick(tick));
            }

            float penWidth = Math.Max(2f, BorderThickness * 2);
            void drawSegment(double fromMs, double toMs, Color color)
            {
                if (toMs <= fromMs) return;
                int steps = Math.Max(1, Math.Min(200, (int)Math.Ceiling((toMs - fromMs) / 5)));
                var points = Enumerable.Range(0, steps + 1).Select(i => pointAt(fromMs + (toMs - fromMs) * i / steps)).ToArray();
                using (var pen = new Pen(color, penWidth) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLines(pen, points);
            }

            var smoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            drawSegment(BulletPreviewFarMs, flightMs, Color.FromArgb(200, 110, 110, 110));
            drawSegment(BulletPreviewNearMs, Math.Min(BulletPreviewFarMs, flightMs), Color.FromArgb(230, 235, 60, 60));
            drawSegment(0, Math.Min(BulletPreviewNearMs, flightMs), Color.FromArgb(230, 225, 225, 225));

            // 发射点：空心小圆
            var spawn = pointAt(flightMs);
            float r = BulletDisplayWidth / 4;
            using (var pen = new Pen(Color.FromArgb(230, 225, 225, 225), Math.Max(1f, BorderThickness)))
                g.DrawEllipse(pen, spawn.X - r, spawn.Y - r, r * 2, r * 2);
            g.SmoothingMode = smoothing;
        }

        private void DrawBullets(Graphics g, int tailTick)
        {
            foreach (var bullet in Notes.Bullets.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
            {
                g.DrawBullet(GetBulletCenter(bullet.Tick, bullet.LaneIndex), BulletDisplayWidth, bullet.Variant, true);
            }
        }

        public Core.NoteCollection GetSelectedNotes()
        {
            int minTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? SelectedRange.Duration : 0);
            int maxTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? 0 : SelectedRange.Duration);
            int startLaneIndex = SelectedRange.StartLaneIndex;
            int endLaneIndex = SelectedRange.StartLaneIndex + SelectedRange.SelectedLanesCount;

            var c = new Core.NoteCollection();

            bool contained(INotePosition p) => p.Tick >= minTick && p.Tick <= maxTick & p.LaneIndex >= startLaneIndex && p.LaneIndex + p.Width <= endLaneIndex;
            c.Taps.AddRange(Notes.Taps.Where(p => contained(p)));
            c.ExTaps.AddRange(Notes.ExTaps.Where(p => contained(p)));
            c.Flicks.AddRange(Notes.Flicks.Where(p => contained(p)));
            c.Damages.AddRange(Notes.Damages.Where(p => contained(p)));
            c.Holds.AddRange(Notes.Holds.Where(p => p.StartTick >= minTick && p.StartTick + p.Duration <= maxTick && p.LaneIndex >= startLaneIndex && p.LaneIndex + p.Width <= endLaneIndex));
            c.Slides.AddRange(Notes.Slides.Where(p => p.StartTick >= minTick && p.StartTick + p.GetDuration() <= maxTick && p.StartLaneIndex >= startLaneIndex && p.StartLaneIndex + p.StartWidth <= endLaneIndex && p.StepNotes.All(r => r.IsCurve || (r.LaneIndex >= startLaneIndex && r.LaneIndex + r.Width <= endLaneIndex))));
            // 曲线手柄（IsCurve）可以拖出界，不参与范围判定，否则带出界手柄的 SLIDE / 墙永远框选不到、复制为空
            c.Slas.AddRange(Notes.Slas.Where(p => p.StartTick >= minTick && p.EndTick <= maxTick && p.LaneIndex >= startLaneIndex && p.LaneIndex + p.Width <= endLaneIndex));

            c.Crushes.AddRange(Notes.Crushes.Where(p => p.CrushLanes.Count > 0 && p.CrushLanes.All(lane =>
                lane.StartTick >= minTick
                && lane.EndTick <= maxTick
                && lane.StartLaneIndex >= startLaneIndex
                && lane.StartLaneIndex + lane.StartWidth <= endLaneIndex
                && lane.EndLaneIndex >= startLaneIndex
                && lane.EndLaneIndex + lane.EndWidth <= endLaneIndex)));

            // 绑定音符：宿主被选中时随宿主一起选中；否则看音符自身是否在范围内
            var selectedHosts = new HashSet<ILineHost>(c.Slides.Cast<ILineHost>().Concat(c.Holds));
            bool boundContained(LineBoundNote note, int tick)
            {
                float pos;
                return tick >= minTick && tick <= maxTick && note.TryGetPosition(tick, out pos) && pos >= startLaneIndex && pos <= endLaneIndex;
            }
            c.LineChips.AddRange(Notes.LineChips.Where(p => selectedHosts.Contains(p.Host) || boundContained(p, p.Tick)));
            c.LineLongs.AddRange(Notes.LineLongs.Where(p => selectedHosts.Contains(p.Host) || (boundContained(p, p.StartTick) && boundContained(p, p.EndTick))));

            // 子弹：位置是 lane 边界
            c.Bullets.AddRange(Notes.Bullets.Where(p => p.Tick >= minTick && p.Tick <= maxTick && p.LaneIndex >= startLaneIndex && p.LaneIndex <= endLaneIndex));
            return c;
        }

        public void SelectAll()
        {
            SelectedRange = new SelectionRange()
            {
                StartTick = 0,
                Duration = Notes.GetLastTick(),
                StartLaneIndex = 0,
                SelectedLanesCount = Constants.LanesCount
            };
        }

        public void SelectToEnd()
        {
            SelectedRange = new SelectionRange()
            {
                StartTick = CurrentTick,
                Duration = Notes.GetLastTick() - CurrentTick,
                StartLaneIndex = 0,
                SelectedLanesCount = Constants.LanesCount
            };
        }

        public void SelectToBeginning()
        {
            SelectedRange = new SelectionRange()
            {
                StartTick = 0,
                Duration = CurrentTick,
                StartLaneIndex = 0,
                SelectedLanesCount = Constants.LanesCount
            };
        }

        public void CutSelectedNotes()
        {
            var hand = CurrentHand;
            CopySelectedNotes();
            RemoveNotes(GetSelectedNotesForHand(hand));
        }

        /// <summary>
        /// 复制与手上种类无关：范围内的全部音符（含 LINE），轨道上的绑定音符与 Damage 上的子弹随宿主一并复制。
        /// 粘贴时才按手上的种类取用（见 <see cref="PasteForHand"/>）。
        /// </summary>
        public void CopySelectedNotes()
        {
            var notes = GetSelectedNotes();
            notes.Lines.AddRange(GetSelectedLines());
            CopyNotesToClipboard(notes, SelectedRange.StartTick + Math.Min(SelectedRange.Duration, 0));
        }

        /// <summary>
        /// 把 notes 复制到剪贴板（与 Ctrl+C 相同的格式），startTick 为粘贴时对齐到光标的基准 tick。
        /// 轨道上的绑定音符与 Damage 上的子弹随宿主一并复制。notes 会被修改。
        /// </summary>
        private void CopyNotesToClipboard(Core.NoteCollection notes, int startTick)
        {
            AddRiders(notes);
            var objects = CaptureObjects(startTick, notes);

            // 几何剪贴板（手持轨道 / 原版粘贴用）里放不下宿主不在复制范围内的绑定音符和子弹，它们只能手持物件粘贴
            var hosts = new HashSet<ILineHost>(notes.Slides.Cast<ILineHost>().Concat(notes.Holds).Concat(notes.Lines));
            var damages = new HashSet<Damage>(notes.Damages);
            notes.LineChips.RemoveAll(p => !hosts.Contains(p.Host));
            notes.LineLongs.RemoveAll(p => !hosts.Contains(p.Host));
            notes.Bullets.RemoveAll(p => !damages.Contains(p.Damage));

            objectClipboard = objects;
            var dataObject = new DataObject();
            dataObject.SetData(new SelectionData(startTick, UnitBeatTick, notes));
            dataObject.SetData(ObjectClipboardFormat, objects.Token);
            Clipboard.SetDataObject(dataObject, true);
        }

        public void PasteNotes()
        {
            var op = PasteForHand(false);
            if (op == null) return;
            OperationManager.Push(op);
            Invalidate();
        }

        public void PasteFlippedNotes()
        {
            var op = PasteForHand(true);
            if (op == null) return;
            OperationManager.Push(op);
            Invalidate();
        }

        #region 按手上种类的复制/粘贴/镜像

        /// <summary>
        /// 选中范围内、与手上种类对应的音符（剪切 / 镜像用）。
        /// 物件：CHIP / LONG / BULLET；轨道：HOLD(段落) / SLIDE / LINE / DAMAGE / BELL / FLICK；None（手上不明确）：全部（含 LINE）。
        /// 轨道上的 CHIP / LONG、Damage 上的子弹不在轨道组里（剪切时由宿主删除一并移走，镜像时保持配置随宿主移动）。
        /// </summary>
        private Core.NoteCollection GetSelectedNotesForHand(HandKind hand)
        {
            var selected = GetSelectedNotes();
            selected.Lines.AddRange(GetSelectedLines());
            switch (hand)
            {
                case HandKind.Object:
                    return ObjectGroupOf(selected);
                case HandKind.Track:
                    return TrackGroupOf(selected);
                default:
                    return selected;
            }
        }

        /// <summary>
        /// 把谱面上绑定在 notes 内轨道（HOLD / SLIDE / LINE）上的 CHIP / LONG、notes 内 Damage 上的子弹补进 notes（已在其中的不重复加入）。
        /// </summary>
        private void AddRiders(Core.NoteCollection notes)
        {
            var hosts = new HashSet<ILineHost>(notes.Slides.Cast<ILineHost>().Concat(notes.Holds).Concat(notes.Lines));
            var bound = new HashSet<LineBoundNote>(notes.LineChips.Cast<LineBoundNote>().Concat(notes.LineLongs));
            notes.LineChips.AddRange(Notes.LineChips.Where(p => hosts.Contains(p.Host) && !bound.Contains(p)));
            notes.LineLongs.AddRange(Notes.LineLongs.Where(p => hosts.Contains(p.Host) && !bound.Contains(p)));
            var damages = new HashSet<Damage>(notes.Damages);
            var bullets = new HashSet<Bullet>(notes.Bullets);
            notes.Bullets.AddRange(Notes.Bullets.Where(p => damages.Contains(p.Damage) && !bullets.Contains(p)));
        }

        /// <summary>notes 中的物件组：CHIP / LONG / BULLET。</summary>
        private static Core.NoteCollection ObjectGroupOf(Core.NoteCollection notes)
        {
            var res = new Core.NoteCollection();
            res.LineChips.AddRange(notes.LineChips);
            res.LineLongs.AddRange(notes.LineLongs);
            res.Bullets.AddRange(notes.Bullets);
            return res;
        }

        /// <summary>notes 中的轨道组：HOLD / SLIDE / LINE / DAMAGE / BELL / FLICK。</summary>
        private static Core.NoteCollection TrackGroupOf(Core.NoteCollection notes)
        {
            var res = new Core.NoteCollection();
            res.Holds.AddRange(notes.Holds);
            res.Slides.AddRange(notes.Slides);
            res.Lines.AddRange(notes.Lines);
            res.Damages.AddRange(notes.Damages);
            res.ExTaps.AddRange(notes.ExTaps);
            res.Flicks.AddRange(notes.Flicks);
            return res;
        }

        /// <summary>所有点都在选中范围内的 Line。</summary>
        private IEnumerable<Line> GetSelectedLines()
        {
            int minTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? SelectedRange.Duration : 0);
            int maxTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? 0 : SelectedRange.Duration);
            int startLaneIndex = SelectedRange.StartLaneIndex;
            int endLaneIndex = SelectedRange.StartLaneIndex + SelectedRange.SelectedLanesCount;
            return Notes.Lines.Where(p => p.GetPoints().All(q => q.Tick >= minTick && q.Tick <= maxTick && q.Position >= startLaneIndex && q.Position <= endLaneIndex)).ToList();
        }

        /// <summary>
        /// 只留下轨道组（HOLD / SLIDE / LINE / DAMAGE / BELL / FLICK），以及绑定在这些轨道上的 CHIP / LONG、Damage 上的子弹。
        /// </summary>
        private static void KeepTracksOnly(Core.NoteCollection notes)
        {
            notes.Taps.Clear();
            notes.Crushes.Clear();
            notes.Slas.Clear();
            // 绑定音符跟随宿主；宿主不在粘贴数据里时丢弃（子弹由 PasteNotes 按 Damage 清理）
            var hosts = new HashSet<ILineHost>(notes.Slides.Cast<ILineHost>().Concat(notes.Holds).Concat(notes.Lines));
            notes.LineChips.RemoveAll(p => !hosts.Contains(p.Host));
            notes.LineLongs.RemoveAll(p => !hosts.Contains(p.Host));
        }

        /// <summary>
        /// 按手上的种类粘贴（复制的内容与手上种类无关）。
        /// 物件：CHIP / LONG 粘回原来的轨道、子弹粘到目标时间的 Damage 上；flip 时配置镜像（宿主不动）。
        /// 轨道：轨道组按几何位置粘贴，绑定音符与子弹随宿主；flip 时完整镜像（见 <see cref="FlipNotes"/>）。
        /// None：原版逻辑，粘贴全部；flip 时同样完整镜像。
        /// </summary>
        private IOperation PasteForHand(bool flip)
        {
            switch (CurrentHand)
            {
                case HandKind.Object:
                    return PasteObjects(flip);

                case HandKind.Track:
                    return PasteNotes(p =>
                    {
                        KeepTracksOnly(p.SelectedNotes);
                        if (flip) FlipNotes(p.SelectedNotes);
                    });

                default:
                    // 手上既不是物件也不是轨道：按原版逻辑粘贴范围内的全部音符
                    return PasteNotes(p =>
                    {
                        if (flip) FlipNotes(p.SelectedNotes);
                    });
            }
        }

        private const string ObjectClipboardFormat = "onEDitor.ObjectClipboard";

        /// <summary>
        /// 复制内容中物件组（CHIP / LONG / BULLET）的进程内记录，供手持物件粘贴。
        /// 系统剪贴板里的数据经过序列化，宿主是副本；这里保留对谱面上宿主轨道本身的引用，粘贴时要求同一条轨道仍在谱面上。
        /// 系统剪贴板里另放一个令牌，用来判断这份记录是否仍对应最近一次复制的内容。
        /// </summary>
        private sealed class ObjectClipboardData
        {
            public string Token { get; } = Guid.NewGuid().ToString();
            public int StartTick { get; set; }
            public int TicksPerBeat { get; set; }
            public List<BoundObjectEntry> Bound { get; } = new List<BoundObjectEntry>();
            public List<BulletEntry> Bullets { get; } = new List<BulletEntry>();
        }

        private sealed class BoundObjectEntry
        {
            public ILineHost Host;
            public LineKind Color;
            public int Ordinal;
            public int StartTick;
            public int EndTick;
            public bool IsLong;
            public bool IsEx;
        }

        /// <summary>子弹在复制时的位置（绝对 tick、所在 lane 边界、相对 Damage 左端的偏移）与外观。</summary>
        private sealed class BulletEntry
        {
            public int Tick;
            public int LaneIndex;
            public int LaneOffset;
            public decimal Speed;
            public BulletVariant Variant;
        }

        private ObjectClipboardData objectClipboard;

        /// <summary>记下复制内容中的 CHIP / LONG（连同谱面上的宿主）与子弹，供手持物件粘贴。</summary>
        private ObjectClipboardData CaptureObjects(int startTick, Core.NoteCollection notes)
        {
            var data = new ObjectClipboardData() { StartTick = startTick, TicksPerBeat = UnitBeatTick };
            foreach (var chip in notes.LineChips)
                data.Bound.Add(new BoundObjectEntry() { Host = chip.Host, Color = chip.Color, Ordinal = chip.Ordinal, StartTick = chip.Tick, EndTick = chip.Tick, IsEx = chip.IsEx });
            foreach (var lineLong in notes.LineLongs)
                data.Bound.Add(new BoundObjectEntry() { Host = lineLong.Host, Color = lineLong.Color, Ordinal = lineLong.Ordinal, StartTick = lineLong.StartTick, EndTick = lineLong.EndTick, IsLong = true, IsEx = lineLong.IsEx });
            foreach (var bullet in notes.Bullets.Where(p => p.Damage != null))
                data.Bullets.Add(new BulletEntry() { Tick = bullet.Tick, LaneIndex = bullet.LaneIndex, LaneOffset = bullet.LaneOffset, Speed = bullet.Speed, Variant = bullet.Variant });
            return data;
        }

        /// <summary>粘贴子弹用：tick 处的 Damage，有多个时优先横向覆盖 laneIndex 的那个。没有时返回 null。</summary>
        private Damage FindDamageAtTick(int tick, int laneIndex)
        {
            var candidates = Notes.Damages.Where(p => p.Tick == tick).ToList();
            return candidates.FirstOrDefault(p => laneIndex >= p.LaneIndex && laneIndex <= p.LaneIndex + p.Width) ?? candidates.FirstOrDefault();
        }

        /// <summary>
        /// 粘贴物件（配置粘贴）。CHIP / LONG 粘到原来的轨道上（时间平移），轨道已被删除或不覆盖目标时间的跳过；
        /// 子弹粘到目标时间的 Damage 上，保持相对 Damage 左端的偏移，目标时间没有 Damage 或 Damage 不够宽的跳过。
        /// flip 时 CHIP / LONG 红↔蓝、左墙↔右墙换线，子弹在所在 Damage 内左右翻转。
        /// </summary>
        private IOperation PasteObjects(bool flip)
        {
            var obj = Clipboard.GetDataObject();
            if (obj == null || !obj.GetDataPresent(ObjectClipboardFormat)) return null;

            var data = objectClipboard;
            if (data == null || data.Token != obj.GetData(ObjectClipboardFormat) as string) return null;

            double tickFactor = UnitBeatTick / (double)data.TicksPerBeat;
            int scale(int tick) => (int)(tick * tickFactor);
            int offset = CurrentTick - scale(data.StartTick);
            var liveHosts = new HashSet<ILineHost>(Notes.Slides.Cast<ILineHost>().Concat(Notes.Holds).Concat(Notes.Lines));
            var ops = new List<IOperation>();
            int skipped = 0;

            foreach (var entry in data.Bound)
            {
                int startTick = scale(entry.StartTick) + offset;
                int endTick = scale(entry.EndTick) + offset;
                var color = entry.Color;
                int ordinal = entry.Ordinal;
                if (startTick < 0 || !liveHosts.Contains(entry.Host))
                {
                    skipped++;
                    continue;
                }
                if (flip) MirrorLineRef(entry.Host, startTick, ref color, ref ordinal);
                if (!entry.Host.TryGetLinePosition(color, ordinal, startTick, out _) || !entry.Host.TryGetLinePosition(color, ordinal, endTick, out _))
                {
                    skipped++;
                    continue;
                }
                if (entry.IsLong) ops.Add(new InsertLineLongOperation(Notes, new LineLong(entry.Host, color, ordinal, startTick, endTick) { IsEx = entry.IsEx }));
                else ops.Add(new InsertLineChipOperation(Notes, new LineChip(entry.Host, color, ordinal, startTick) { IsEx = entry.IsEx }));
            }

            // 同一 Damage 的同一位置已有子弹时不重复放置
            var occupied = new HashSet<Tuple<Damage, int>>(Notes.Bullets.Select(p => Tuple.Create(p.Damage, p.LaneOffset)));
            foreach (var entry in data.Bullets)
            {
                var damage = FindDamageAtTick(scale(entry.Tick) + offset, entry.LaneIndex);
                if (damage == null || entry.LaneOffset > damage.Width)
                {
                    skipped++;
                    continue;
                }
                int laneOffset = flip ? damage.Width - entry.LaneOffset : entry.LaneOffset;
                if (!occupied.Add(Tuple.Create(damage, laneOffset))) continue;
                ops.Add(new InsertBulletOperation(Notes, new Bullet(damage, laneOffset) { Speed = entry.Speed, Variant = entry.Variant }));
            }

            if (skipped > 0)
            {
                MessageBox.Show(this, string.Format("有 {0} 个物件粘贴失败：对应的轨道 / Damage 不存在或不覆盖粘贴后的时间。\n（需要连同轨道一起粘贴时，请手持轨道粘贴。）", skipped),
                    "粘贴物件", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            if (ops.Count == 0) return null;
            var composite = new CompositeOperation("粘贴物件", ops);
            composite.Redo();
            return composite;
        }

        /// <summary>
        /// 物件镜像（配置镜像）：宿主不动。CHIP / LONG 红↔蓝、左墙↔右墙换线（同色多条时序号反转，即几何镜像），
        /// 换线后不在线上的保持不变；子弹在所在 Damage 内左右翻转。
        /// </summary>
        private IOperation MirrorObjects(Core.NoteCollection notes)
        {
            var ops = MirrorBoundNotes(notes.LineChips.Cast<LineBoundNote>().Concat(notes.LineLongs), "镜像物件");
            ops.AddRange(MirrorBullets(notes.Bullets, "镜像物件"));
            return ops.Count == 0 ? null : new CompositeOperation("镜像物件", ops);
        }

        /// <summary>
        /// CHIP / LONG 换到同一宿主上的镜像线（红↔蓝、左墙↔右墙，同色多条时序号反转）。宿主上没有镜像线时保持不变。
        /// </summary>
        private List<IOperation> MirrorBoundNotes(IEnumerable<LineBoundNote> notes, string description)
        {
            var ops = new List<IOperation>();
            foreach (var note in notes.ToList())
            {
                if (note.Host == null) continue;
                int startTick = GetBoundStartTick(note);
                int endTick = note is LineLong lineLong ? lineLong.EndTick : startTick;
                var color = note.Color;
                int ordinal = note.Ordinal;
                MirrorLineRef(note.Host, startTick, ref color, ref ordinal);
                if (color == note.Color && ordinal == note.Ordinal) continue;
                if (!note.Host.TryGetLinePosition(color, ordinal, startTick, out _) || !note.Host.TryGetLinePosition(color, ordinal, endTick, out _)) continue;

                var before = note.CaptureState();
                note.Bind(note.Host, color, ordinal);
                ops.Add(new ChangeLineBoundNoteOperation(note, before, note.CaptureState(), description));
            }
            return ops;
        }

        /// <summary>子弹在所在 Damage 的范围内左右翻转。</summary>
        private static List<IOperation> MirrorBullets(IEnumerable<Bullet> bullets, string description)
        {
            var ops = new List<IOperation>();
            foreach (var bullet in bullets.Where(p => p.Damage != null).ToList())
            {
                var before = bullet.CaptureState();
                bullet.LaneOffset = bullet.Damage.Width - bullet.LaneOffset;
                var after = bullet.CaptureState();
                if (!after.SameAs(before)) ops.Add(new ChangeBulletOperation(bullet, before, after, description));
            }
            return ops;
        }

        /// <summary>
        /// 同一宿主内的镜像线：红↔蓝、左墙↔右墙、绿不变。
        /// 同色线条数一致时序号反转（5key/6key 段落里最左的红 ↔ 最右的蓝）；宿主没有目标色的线（如单独的 Line）时保持原样。
        /// </summary>
        private static void MirrorLineRef(ILineHost host, int tick, ref LineKind color, ref int ordinal)
        {
            LineKind target;
            switch (color)
            {
                case LineKind.Red: target = LineKind.Blue; break;
                case LineKind.Blue: target = LineKind.Red; break;
                case LineKind.LeftSide: target = LineKind.RightSide; break;
                case LineKind.RightSide: target = LineKind.LeftSide; break;
                default: target = color; break;
            }

            var sourceColor = color;
            var lines = LineHostHelper.GetLinesAt(host, tick).Select(p => p.Key).ToList();
            int sourceCount = lines.Count(p => p.Color == sourceColor);
            int targetCount = lines.Count(p => p.Color == target);
            if (targetCount == 0) return;

            if (sourceCount == targetCount) ordinal = targetCount - 1 - ordinal;
            else ordinal = Math.Min(ordinal, targetCount - 1);
            color = target;
        }

        #endregion

        /// <summary>
        /// クリップボードにコピーされたノーツをペーストしてその操作を表す<see cref="IOperation"/>を返します。
        /// ペーストするノーツがない場合はnullを返します。
        /// </summary>
        /// <param name="action">選択データに対して適用するアクション</param>
        /// <returns>ペースト操作を表す<see cref="IOperation"/></returns>
        protected IOperation PasteNotes(Action<SelectionData> action)
        {
            var obj = Clipboard.GetDataObject();
            if (obj == null || !obj.GetDataPresent(typeof(SelectionData))) return null;

            var data = obj.GetData(typeof(SelectionData)) as SelectionData;
            if (data.IsEmpty) return null;

            double tickFactor = UnitBeatTick / (double)data.TicksPerBeat;
            int originTick = (int)(data.StartTick * tickFactor);
            if (data.TicksPerBeat != UnitBeatTick)
                data.SelectedNotes.UpdateTicksPerBeat(tickFactor);

            foreach (var note in data.SelectedNotes.GetShortNotes())
            {
                note.Tick = note.Tick - originTick + CurrentTick;
            }

            foreach (var hold in data.SelectedNotes.Holds)
            {
                hold.StartTick = hold.StartTick - originTick + CurrentTick;
            }

            foreach (var slide in data.SelectedNotes.Slides)
            {
                slide.StartTick = slide.StartTick - originTick + CurrentTick;
            }

            foreach (var line in data.SelectedNotes.Lines)
            {
                line.StartTick = Math.Max(0, line.StartTick - originTick + CurrentTick);
            }

            foreach (var crush in data.SelectedNotes.Crushes)
            {
                int offset = CurrentTick - originTick;
                foreach (var lane in crush.CrushLanes)
                {
                    lane.StartTick = lane.StartTick + offset;
                    lane.EndTick = lane.EndTick + offset;
                }
                crush.RegenerateNotes();
            }

            action(data);
            // 子弹的时间与位置都随 Damage，Damage 平移后自动跟随；Damage 不在粘贴数据里的子弹丢弃
            data.SelectedNotes.RemoveOrphanBullets();

            var op = data.SelectedNotes.Taps.Select(p => new InsertTapOperation(Notes, p)).Cast<IOperation>()
                .Concat(data.SelectedNotes.ExTaps.Select(p => new InsertExTapOperation(Notes, p)))
                .Concat(data.SelectedNotes.Flicks.Select(p => new InsertFlickOperation(Notes, p)))
                .Concat(data.SelectedNotes.Damages.Select(p => new InsertDamageOperation(Notes, p)))
                .Concat(data.SelectedNotes.Bullets.Select(p => new InsertBulletOperation(Notes, p)))
                .Concat(data.SelectedNotes.Holds.Select(p => new InsertHoldOperation(Notes, p)))
                .Concat(data.SelectedNotes.Slides.Select(p => new InsertSlideOperation(Notes, p)))
                .Concat(data.SelectedNotes.Crushes.Select(p => new InsertCrushOperation(Notes, p)))
                // 绑定音符的 tick 相对宿主保存，宿主平移后自动跟随
                .Concat(data.SelectedNotes.LineChips.Select(p => new InsertLineChipOperation(Notes, p)))
                .Concat(data.SelectedNotes.LineLongs.Select(p => new InsertLineLongOperation(Notes, p)))
                .Concat(data.SelectedNotes.Lines.Select(p => new InsertLineOperation(Notes, p)))
                .ToList();
            // action で種類を絞った結果、何も残らなかった
            if (op.Count == 0) return null;
            var composite = new CompositeOperation("从剪贴板粘贴", op);
            composite.Redo(); // 追加書くの面倒になったので許せ
            return composite;
        }

        /// <summary>
        /// 网络接口用的选区音符：选区内的全部音符（含 LINE），轨道上的绑定音符与 Damage 上的子弹随宿主一并算入，
        /// 宿主不在集合内的 CHIP / LONG、Damage 不在集合内的 BULLET 去掉。
        /// GET 返回的集合与 PUT 替换掉的集合一致，不会出现“删了插不回”。
        /// </summary>
        public Core.NoteCollection GetSelectedNotesForApi()
        {
            var notes = GetSelectedNotes();
            notes.Lines.AddRange(GetSelectedLines());
            AddRiders(notes);

            var hosts = new HashSet<ILineHost>(notes.Slides.Cast<ILineHost>().Concat(notes.Holds).Concat(notes.Lines));
            var damages = new HashSet<Damage>(notes.Damages);
            notes.LineChips.RemoveAll(p => !hosts.Contains(p.Host));
            notes.LineLongs.RemoveAll(p => !hosts.Contains(p.Host));
            notes.Bullets.RemoveAll(p => !damages.Contains(p.Damage));
            return notes;
        }

        public void ReplaceSelectedNotes(Core.NoteCollection replacement)
        {
            if (replacement == null) throw new ArgumentNullException(nameof(replacement));

            var selected = GetSelectedNotesForApi();
            replacement.RemoveOrphanBullets();
            replacement.RemoveOrphanLineNotes();
            // 绑定音符与子弹先于宿主删除（宿主删除时 stash 为空，撤销能对称恢复），插入时在宿主之后
            var operations = selected.Bullets.Select(p => new RemoveBulletOperation(Notes, p)).Cast<IOperation>()
                .Concat(selected.LineChips.Select(p => new RemoveLineChipOperation(Notes, p)))
                .Concat(selected.LineLongs.Select(p => new RemoveLineLongOperation(Notes, p)))
                .Concat(selected.Taps.Select(p => new RemoveTapOperation(Notes, p)))
                .Concat(selected.ExTaps.Select(p => new RemoveExTapOperation(Notes, p)))
                .Concat(selected.Flicks.Select(p => new RemoveFlickOperation(Notes, p)))
                .Concat(selected.Damages.Select(p => new RemoveDamageOperation(Notes, p)))
                .Concat(selected.Holds.Select(p => new RemoveHoldOperation(Notes, p)))
                .Concat(selected.Slides.Select(p => new RemoveSlideOperation(Notes, p)))
                .Concat(selected.Lines.Select(p => new RemoveLineOperation(Notes, p)))
                .Concat(selected.Crushes.Select(p => new RemoveCrushOperation(Notes, p)))
                .Concat(selected.Slas.Select(p => new RemoveSlaNoteOperation(Notes, p)))
                .Concat(replacement.Taps.Select(p => new InsertTapOperation(Notes, p)))
                .Concat(replacement.ExTaps.Select(p => new InsertExTapOperation(Notes, p)))
                .Concat(replacement.Flicks.Select(p => new InsertFlickOperation(Notes, p)))
                .Concat(replacement.Damages.Select(p => new InsertDamageOperation(Notes, p)))
                .Concat(replacement.Bullets.Select(p => new InsertBulletOperation(Notes, p)))
                .Concat(replacement.Holds.Select(p => new InsertHoldOperation(Notes, p)))
                .Concat(replacement.Slides.Select(p => new InsertSlideOperation(Notes, p)))
                .Concat(replacement.Lines.Select(p => new InsertLineOperation(Notes, p)))
                .Concat(replacement.LineChips.Select(p => new InsertLineChipOperation(Notes, p)))
                .Concat(replacement.LineLongs.Select(p => new InsertLineLongOperation(Notes, p)))
                .Concat(replacement.Crushes.Select(p => new InsertCrushOperation(Notes, p)))
                .Concat(replacement.Slas.Select(p => new InsertSlaNoteOperation(Notes, p)))
                .ToList();

            if (operations.Count == 0) return;
            OperationManager.InvokeAndPush(new CompositeOperation("通过网络接口替换选中音符", operations));
            Invalidate();
        }

        /// <summary>
        /// 把一段音符集合（模板片段）平移到当前 CurrentTick 处插入。
        /// 片段自身的最早起始 tick 会重定位到 CurrentTick，lane 保持片段值；越界位置会被钳制。
        /// </summary>
        public void InsertFragmentAtCurrent(Core.NoteCollection fragment)
        {
            if (fragment == null) throw new ArgumentNullException(nameof(fragment));

            // 计算片段最早起始 tick
            int origin = int.MaxValue;
            void Min(int tick)
            {
                if (tick >= 0 && tick < origin) origin = tick;
            }
            foreach (var n in fragment.GetShortNotes()) Min(n.Tick);
            foreach (var h in fragment.Holds) Min(h.StartTick);
            foreach (var s in fragment.Slides) Min(s.StartTick);
            foreach (var sla in fragment.Slas) Min(sla.StartTick);
            foreach (var cs in fragment.Crushes) Min(cs.StartTick);
            foreach (var line in fragment.Lines) Min(line.StartTick);
            if (origin == int.MaxValue) origin = 0;

            int offset = CurrentTick - origin;

            foreach (var n in fragment.GetShortNotes()) n.Tick += offset;
            foreach (var h in fragment.Holds) h.StartTick += offset;
            foreach (var s in fragment.Slides) s.StartTick += offset;
            // 绑定音符的 tick 相对宿主保存，宿主平移后自动跟随
            foreach (var line in fragment.Lines) line.StartTick = Math.Max(0, line.StartTick + offset);
            foreach (var sla in fragment.Slas) sla.StartTick += offset;
            foreach (var cs in fragment.Crushes)
            {
                foreach (var lane in cs.CrushLanes)
                {
                    lane.StartTick += offset;
                    lane.EndTick += offset;
                }
                cs.RegenerateNotes();
            }

            ClampFragment(fragment);
            // 子弹随 Damage 平移
            fragment.RemoveOrphanBullets();
            fragment.RemoveOrphanLineNotes();

            var ops = fragment.Taps.Select(p => new InsertTapOperation(Notes, p)).Cast<IOperation>()
                .Concat(fragment.ExTaps.Select(p => new InsertExTapOperation(Notes, p)))
                .Concat(fragment.Flicks.Select(p => new InsertFlickOperation(Notes, p)))
                .Concat(fragment.Damages.Select(p => new InsertDamageOperation(Notes, p)))
                .Concat(fragment.Bullets.Select(p => new InsertBulletOperation(Notes, p)))
                .Concat(fragment.Holds.Select(p => new InsertHoldOperation(Notes, p)))
                .Concat(fragment.Slides.Select(p => new InsertSlideOperation(Notes, p)))
                .Concat(fragment.Lines.Select(p => new InsertLineOperation(Notes, p)))
                .Concat(fragment.LineChips.Select(p => new InsertLineChipOperation(Notes, p)))
                .Concat(fragment.LineLongs.Select(p => new InsertLineLongOperation(Notes, p)))
                .Concat(fragment.Slas.Select(p => new InsertSlaNoteOperation(Notes, p)))
                .Concat(fragment.Crushes.Select(p => new InsertCrushOperation(Notes, p)))
                .ToList();
            if (ops.Count == 0) return;

            OperationManager.InvokeAndPush(new CompositeOperation("插入模板", ops));
            Invalidate();

            // 便利：把刚插入的片段设为选区，便于即时修改
            int lastTick = ComputeFragmentLastTick(fragment);
            if (lastTick > CurrentTick)
            {
                SelectedRange = new SelectionRange()
                {
                    StartTick = CurrentTick,
                    Duration = lastTick - CurrentTick,
                    StartLaneIndex = 0,
                    SelectedLanesCount = Constants.LanesCount
                };
            }
        }

        private static int ComputeFragmentLastTick(Core.NoteCollection fragment)
        {
            int last = int.MinValue;
            void Max(int tick)
            {
                if (tick > last) last = tick;
            }
            foreach (var n in fragment.GetShortNotes()) Max(n.Tick);
            foreach (var b in fragment.Bullets) Max(b.Tick);
            foreach (var h in fragment.Holds) Max(h.StartTick + h.Duration);
            foreach (var s in fragment.Slides) Max(s.StartTick + s.GetDuration());
            foreach (var sla in fragment.Slas) Max(sla.EndTick);
            foreach (var cs in fragment.Crushes) Max(cs.EndTick);
            foreach (var line in fragment.Lines) Max(line.StartTick + line.GetDuration());
            return last == int.MinValue ? 0 : last;
        }

        private static void ClampFragment(Core.NoteCollection fragment)
        {
            foreach (var note in fragment.GetShortNotes())
            {
                if (note.Width > Constants.LaneExtCount) note.Width = Constants.LaneExtCount;
                int maxLane = Constants.LaneMaxExclusive - Math.Max(1, note.Width);
                note.LaneIndex = Math.Max(Constants.LaneMin, Math.Min(note.LaneIndex, Math.Max(Constants.LaneMin, maxLane)));
            }
            foreach (var hold in fragment.Holds)
            {
                if (hold.Width > Constants.LaneExtCount) hold.Width = Constants.LaneExtCount;
                int maxLane = Constants.LaneMaxExclusive - Math.Max(1, hold.Width);
                hold.LaneIndex = Math.Max(Constants.LaneMin, Math.Min(hold.LaneIndex, Math.Max(Constants.LaneMin, maxLane)));
            }
            foreach (var crush in fragment.Crushes)
            {
                foreach (var lane in crush.CrushLanes)
                {
                    if (lane.StartWidth > Constants.LaneExtCount) lane.StartWidth = Constants.LaneExtCount;
                    if (lane.EndWidth > Constants.LaneExtCount) lane.EndWidth = Constants.LaneExtCount;
                    if (lane.StartWidth >= 1)
                        lane.StartLaneIndex = Math.Max(Constants.LaneMin, Math.Min(lane.StartLaneIndex, Constants.LaneMaxExclusive - lane.StartWidth));
                    if (lane.EndWidth >= 1)
                        lane.EndLaneIndex = Math.Max(Constants.LaneMin, Math.Min(lane.EndLaneIndex, Constants.LaneMaxExclusive - lane.EndWidth));
                }
                crush.RegenerateNotes();
            }
        }

        /// <summary>
        /// EX化选区：选区内的 CHIP/LONG 全部切换 EX化，选区完整覆盖(tick 与 lane 都在选区内)的墙段全部切换 exside。
        /// 只要有一项当前关闭就把所有项都打开；全部已打开时才整体关闭（类似全选复选框的三态逻辑）。
        /// </summary>
        public void ToggleExForSelection()
        {
            int minTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? SelectedRange.Duration : 0);
            int maxTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? 0 : SelectedRange.Duration);
            int startLaneIndex = SelectedRange.StartLaneIndex;
            int endLaneIndex = SelectedRange.StartLaneIndex + SelectedRange.SelectedLanesCount;

            var selected = GetSelectedNotes();
            var chipLongItems = selected.LineChips.Cast<LineBoundNote>().Concat(selected.LineLongs).ToList();

            // 选区完整覆盖的墙段：tick 范围在选区内，且两端的位置都在选区的 lane 范围内
            var wallSegments = new List<Tuple<IExSideHost, LineKind, int, int>>();
            foreach (var host in GetExSideHosts())
            {
                var ticks = host.GetExSideSegmentTicks().Distinct().OrderBy(t => t).ToList();
                for (int i = 0; i < ticks.Count - 1; i++)
                {
                    int segStart = ticks[i], segEnd = ticks[i + 1];
                    if (segStart < minTick || segEnd > maxTick) continue;
                    foreach (var side in new[] { LineKind.LeftSide, LineKind.RightSide })
                    {
                        float posStart, posEnd;
                        if (!host.TryGetLinePosition(side, 0, segStart, out posStart) || !host.TryGetLinePosition(side, 0, segEnd, out posEnd)) continue;
                        if (posStart < startLaneIndex || posStart > endLaneIndex || posEnd < startLaneIndex || posEnd > endLaneIndex) continue;
                        wallSegments.Add(Tuple.Create(host, side, segStart, segEnd));
                    }
                }
            }

            if (chipLongItems.Count == 0 && wallSegments.Count == 0) return;

            bool anyOff = chipLongItems.Any(p => !p.IsEx)
                || wallSegments.Any(p => !ExSideHelper.Contains(p.Item1.GetExSideRanges(p.Item2), p.Item3, p.Item4));
            bool targetOn = anyOff;

            var ops = new List<IOperation>();
            foreach (var note in chipLongItems)
            {
                if (note.IsEx == targetOn) continue;
                note.IsEx = targetOn;
                ops.Add(new ToggleLineBoundExOperation(note));
            }
            foreach (var seg in wallSegments)
            {
                bool isOn = ExSideHelper.Contains(seg.Item1.GetExSideRanges(seg.Item2), seg.Item3, seg.Item4);
                if (isOn == targetOn) continue;
                ops.Add(ChangeExSideOperation.Toggle(seg.Item1, seg.Item2, seg.Item3, seg.Item4));
            }

            if (ops.Count == 0) return;
            OperationManager.Push(new CompositeOperation(targetOn ? "EX化选区" : "取消选区 EX化", ops));
            Invalidate();
        }

        public void RemoveSelectedNotes()
        {
            RemoveNotes(GetSelectedNotes());
        }

        private void RemoveNotes(Core.NoteCollection selected)
        {
            var taps = selected.Taps.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveTapOperation(Notes, p);
            });
            var extaps = selected.ExTaps.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveExTapOperation(Notes, p);
            });
            var flicks = selected.Flicks.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveFlickOperation(Notes, p);
            });
            var damages = selected.Damages.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveDamageOperation(Notes, p);
            });
            var holds = selected.Holds.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveHoldOperation(Notes, p);
            });
            var slides = selected.Slides.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveSlideOperation(Notes, p);
            });

            var crushes = selected.Crushes.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveCrushOperation(Notes, p);
            });

            var slas = selected.Slas.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveSlaNoteOperation(Notes, p);
            });

            // 绑定音符先于宿主删除（宿主删除时剩下的绑定音符由 NoteCollection 一并移走）
            var lineChips = selected.LineChips.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveLineChipOperation(Notes, p);
            });
            var lineLongs = selected.LineLongs.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveLineLongOperation(Notes, p);
            });

            // Line は剪切（GetSelectedNotesForHand）でのみ含まれる
            var lines = selected.Lines.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveLineOperation(Notes, p);
            });

            // 子弹先于 Damage 删除（Damage 删除时剩下的子弹由 NoteCollection 一并移走）
            var bullets = selected.Bullets.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveBulletOperation(Notes, p);
            });

            var opList = lineChips.Cast<IOperation>().Concat(lineLongs).Concat(bullets)
                .Concat(taps).Concat(extaps).Concat(flicks).Concat(damages)
                .Concat(holds).Concat(slides).Concat(lines).Concat(crushes).Concat(slas)
                .ToList();

            if (opList.Count == 0) return;
            OperationManager.Push(new CompositeOperation("删除选中范围内音符", opList));
            Invalidate();
        }

        public void RemoveSelectedEvents()
        {
            int minTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? SelectedRange.Duration : 0);
            int maxTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? 0 : SelectedRange.Duration);
            bool isContained(EventBase p) => p.Tick != 0 && minTick <= p.Tick && maxTick >= p.Tick;
            var events = ScoreEvents;

            var bpmOp = events.BpmChangeEvents.Where(p => isContained(p)).ToList().Select(p =>
            {
                return new RemoveEventOperation<BpmChangeEvent>(events.BpmChangeEvents, p);
            });

            var speedOp = events.HighSpeedChangeEvents.Where(p => isContained(p)).ToList().Select(p =>
            {
                return new RemoveEventOperation<HighSpeedChangeEvent>(events.HighSpeedChangeEvents, p);
            });

            var signatureOp = events.TimeSignatureChangeEvents.Where(p => isContained(p)).ToList().Select(p =>
            {
                return new RemoveEventOperation<TimeSignatureChangeEvent>(events.TimeSignatureChangeEvents, p);
            });

            var bossWaveOp = events.BossWaveEvents.Where(p => isContained(p)).ToList().Select(p =>
            {
                return new RemoveEventOperation<BossWaveEvent>(events.BossWaveEvents, p);
            });

            OperationManager.InvokeAndPush(new CompositeOperation("删除事件", bpmOp.Cast<IOperation>().Concat(speedOp).Concat(signatureOp).Concat(bossWaveOp).ToList()));
            Invalidate();
        }

        public void FlipSelectedNotes()
        {
            var hand = CurrentHand;
            var selected = GetSelectedNotesForHand(hand);
            // 物件：配置镜像（宿主不动，CHIP / LONG 换线，子弹在 Damage 内翻转）；
            // 轨道 / 手上不明确：完整镜像，宿主上的绑定音符与子弹随宿主一起镜像
            if (hand != HandKind.Object) AddRiders(selected);
            var op = hand == HandKind.Object ? MirrorObjects(selected) : FlipNotes(selected);
            if (op == null) return;
            OperationManager.Push(op);
            Invalidate();
        }

        /// <summary>
        /// 指定のコレクション内のノーツを反転してその操作を表す<see cref="IOperation"/>を返します。
        /// 反転するノーツがない場合はnullを返します。
        /// 完整镜像：轨道 / Damage 等几何翻转（SLIDE 的缺色、左右墙的 exside 一起换边），
        /// 再把 notes 内绑在被翻转宿主上的 CHIP / LONG 换到镜像线、Damage 上的子弹在 Damage 内翻转。
        /// </summary>
        /// <param name="notes">反転対象となるノーツを含む<see cref="Core.NoteCollection"/></param>
        /// <returns>反転操作を表す<see cref="IOperation"/></returns>
        protected IOperation FlipNotes(Core.NoteCollection notes)
        {
            var dicShortNotes = notes.GetShortNotes().ToDictionary(q => q, q => new MoveShortNoteOperation.NotePosition(q.Tick, q.LaneIndex));
            var dicSlides = notes.Slides;
            var crushes = notes.Crushes;
            var opShortNotes = dicShortNotes.Select(p =>
            {
                p.Key.LaneIndex = GetMirroredLaneIndex(p.Key);
                var after = new MoveShortNoteOperation.NotePosition(p.Key.Tick, p.Key.LaneIndex);
                return new MoveShortNoteOperation(p.Key, p.Value, after);
            });

            var opHolds = notes.Holds.Select(p =>
            {
                p.Flip();
                return new FlipHoldOperation(p);
            });

            var opSlides = dicSlides.Select(p =>
            {
                p.Flip();
                return new FlipSlideOperation(p);
            });

            var opCrushes = crushes.Select(p =>
            {
                p.Flip();
                return new FlipCrushOperation(p);
            });

            // FLICK は位置だけでなく方向も左右反転
            var opFlicks = notes.Flicks.Select(p =>
            {
                p.FlipDirection();
                return new FlipFlickDirectionOperation(p);
            });

            var opLines = notes.Lines.Select(p =>
            {
                p.Flip();
                return new FlipLineOperation(p);
            });

            var opList = opShortNotes.Cast<IOperation>()
                .Concat(opHolds)
                .Concat(opSlides)
                .Concat(opCrushes)
                .Concat(opFlicks)
                .Concat(opLines)
                .ToList();

            // 宿主翻转（SLIDE 缺色已换边）之后再换线：绑定音符与子弹的位置相对宿主保存，只翻转宿主时它们的配置不变，
            // 所以在这里一起做配置镜像，结果才是完整的镜像
            var flippedHosts = new HashSet<ILineHost>(notes.Slides.Cast<ILineHost>().Concat(notes.Holds).Concat(notes.Lines));
            var flippedDamages = new HashSet<Damage>(notes.Damages);
            opList.AddRange(MirrorBoundNotes(notes.LineChips.Cast<LineBoundNote>().Concat(notes.LineLongs).Where(p => flippedHosts.Contains(p.Host)), "翻转音符"));
            opList.AddRange(MirrorBullets(notes.Bullets.Where(p => flippedDamages.Contains(p.Damage)), "翻转 BULLET"));
            return opList.Count == 0 ? null : new CompositeOperation("翻转音符", opList);
        }

        /// <summary>
        /// 左右镜像后的 LaneIndex。BELL 的位置是 lane 边界（宽度只用于显示），按边界镜像；
        /// 其余按 [LaneIndex, LaneIndex + Width] 区间镜像。
        /// </summary>
        private static int GetMirroredLaneIndex(TappableBase note)
        {
            if (note is ExTap) return Math.Max(Constants.LaneMin, Math.Min(Constants.LaneMaxExclusive - note.Width, Constants.LanesCount - note.LaneIndex));
            return Constants.LanesCount - note.LaneIndex - note.Width;
        }


        public void Initialize()
        {
            SelectedRange = SelectionRange.Empty;
            CurrentTick = SelectedRange.StartTick;
            Invalidate();
        }

        public void Initialize(Score score)
        {
            Initialize();
            UpdateScore(score);
        }

        public void UpdateScore(Score score)
        {
            UnitBeatTick = score.TicksPerBeat;
            if (NoteCollectionCache.ContainsKey(score))
            {
                Notes = NoteCollectionCache[score];
            }
            else
            {
                Notes = new NoteCollection(score.Notes);
                NoteCollectionCache.Add(score, Notes);
            }
            ScoreEvents = score.Events;
            Invalidate();
        }

        /// <summary>
        /// キャッシュをバイパスして Score のノートを強制的に再読み込みします。
        /// C2S ベイク後など、Score オブジェクト参照は同じだが
        /// 内部のノートが書き換わっている場合に使用します。
        /// </summary>
        public void RefreshFromScore(Score score)
        {
            UnitBeatTick = score.TicksPerBeat;
            Notes = new NoteCollection(score.Notes);
            NoteCollectionCache[score] = Notes;
            ScoreEvents = score.Events;
            Invalidate();
        }

        public class NoteCollection
        {
            public event EventHandler NoteChanged;

            private Core.NoteCollection source = new Core.NoteCollection();


            /// <summary>
            /// 删除宿主(Slide/HOLD/Line)时一并移走的绑定音符。宿主被加回(撤销)时恢复。
            /// </summary>
            private Dictionary<ILineHost, List<LineBoundNote>> BoundNoteStash { get; } = new Dictionary<ILineHost, List<LineBoundNote>>();

            /// <summary>
            /// 删除 Damage 时一并移走的子弹。Damage 被加回(撤销)时恢复。
            /// </summary>
            private Dictionary<Damage, List<Bullet>> BulletStash { get; } = new Dictionary<Damage, List<Bullet>>();

            public IReadOnlyCollection<Tap> Taps { get { return source.Taps; } }
            public IReadOnlyCollection<ExTap> ExTaps { get { return source.ExTaps; } }
            public IReadOnlyCollection<Hold> Holds { get { return source.Holds; } }
            public IReadOnlyCollection<Slide> Slides { get { return source.Slides; } }
            public IReadOnlyCollection<Flick> Flicks { get { return source.Flicks; } }
            public IReadOnlyCollection<Damage> Damages { get { return source.Damages; } }
            public IReadOnlyCollection<Bullet> Bullets { get { return source.Bullets; } }
            public IReadOnlyCollection<Crush> Crushes { get { return source.Crushes; } }
            public IReadOnlyCollection<SlaNote> Slas { get { return source.Slas; } }
            public IReadOnlyCollection<Line> Lines { get { return source.Lines; } }
            public IReadOnlyCollection<LineChip> LineChips { get { return source.LineChips; } }
            public IReadOnlyCollection<LineLong> LineLongs { get { return source.LineLongs; } }

            public NoteCollection(Core.NoteCollection src)
            {
                Load(src);
            }

            public void Add(Tap note)
            {
                source.Taps.Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(ExTap note)
            {
                source.ExTaps.Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(Hold note)
            {
                source.Holds.Add(note);
                RestoreBoundNotes(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(Slide note)
            {
                source.Slides.Add(note);
                RestoreBoundNotes(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(Flick note)
            {
                source.Flicks.Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(Damage note)
            {
                source.Damages.Add(note);
                RestoreBullets(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(Bullet note)
            {
                if (source.Bullets.Contains(note)) return;
                source.Bullets.Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(Crush note)
            {
                source.Crushes.Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(SlaNote note)
            {
                source.Slas.Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(Line note)
            {
                source.Lines.Add(note);
                RestoreBoundNotes(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(LineChip note)
            {
                if (source.LineChips.Contains(note)) return;
                source.LineChips.Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(LineLong note)
            {
                if (source.LineLongs.Contains(note)) return;
                source.LineLongs.Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(Tap note)
            {
                source.Taps.Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(ExTap note)
            {
                source.ExTaps.Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(Hold note)
            {
                source.Holds.Remove(note);
                StashBoundNotes(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(Slide note)
            {
                source.Slides.Remove(note);
                StashBoundNotes(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(Flick note)
            {
                source.Flicks.Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(Damage note)
            {
                source.Damages.Remove(note);
                StashBullets(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(Bullet note)
            {
                source.Bullets.Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(Crush note)
            {
                source.Crushes.Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(SlaNote note)
            {
                source.Slas.Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(Line note)
            {
                source.Lines.Remove(note);
                StashBoundNotes(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(LineChip note)
            {
                source.LineChips.Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(LineLong note)
            {
                source.LineLongs.Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            /// <summary>绑定在指定宿主上的 chip / long。</summary>
            public IEnumerable<LineBoundNote> GetBoundNotes(ILineHost host)
            {
                return source.LineChips.Where(p => p.Host == host).Cast<LineBoundNote>()
                    .Concat(source.LineLongs.Where(p => p.Host == host));
            }

            private void StashBoundNotes(ILineHost host)
            {
                var bound = GetBoundNotes(host).ToList();
                if (bound.Count == 0) return;
                foreach (var note in bound)
                {
                    if (note is LineChip chip) source.LineChips.Remove(chip);
                    else if (note is LineLong lineLong) source.LineLongs.Remove(lineLong);
                }
                BoundNoteStash[host] = bound;
            }

            private void RestoreBoundNotes(ILineHost host)
            {
                List<LineBoundNote> bound;
                if (!BoundNoteStash.TryGetValue(host, out bound)) return;
                BoundNoteStash.Remove(host);
                foreach (var note in bound)
                {
                    if (note is LineChip chip) { if (!source.LineChips.Contains(chip)) source.LineChips.Add(chip); }
                    else if (note is LineLong lineLong) { if (!source.LineLongs.Contains(lineLong)) source.LineLongs.Add(lineLong); }
                }
            }

            private void StashBullets(Damage damage)
            {
                var bound = source.Bullets.Where(p => p.Damage == damage).ToList();
                if (bound.Count == 0) return;
                foreach (var bullet in bound) source.Bullets.Remove(bullet);
                BulletStash[damage] = bound;
            }

            private void RestoreBullets(Damage damage)
            {
                List<Bullet> bound;
                if (!BulletStash.TryGetValue(damage, out bound)) return;
                BulletStash.Remove(damage);
                foreach (var bullet in bound)
                {
                    if (!source.Bullets.Contains(bullet)) source.Bullets.Add(bullet);
                }
            }

            public int GetLastTick()
            {
                return source.GetLastTick();
            }


            public void Load(Core.NoteCollection collection)
            {
                Clear();

                foreach (var note in collection.Taps) Add(note);
                foreach (var note in collection.ExTaps) Add(note);
                foreach (var note in collection.Holds) Add(note);
                foreach (var note in collection.Slides) Add(note);
                foreach (var note in collection.Flicks) Add(note);
                foreach (var note in collection.Damages) Add(note);
                foreach (var note in collection.Bullets) Add(note);
                foreach (var note in collection.Crushes) Add(note);
                foreach (var note in collection.Slas) Add(note);
                foreach (var note in collection.Lines) Add(note);
                foreach (var note in collection.LineChips) Add(note);
                foreach (var note in collection.LineLongs) Add(note);
            }

            public void Clear()
            {
                source = new Core.NoteCollection();

                BoundNoteStash.Clear();
                BulletStash.Clear();

                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void UpdateTicksPerBeat(double factor)
            {
                source.UpdateTicksPerBeat(factor);
            }
        }
    }

    public enum EditMode
    {
        Select,
        Edit,
        Erase
    }

    /// <summary>手上（NewNoteType）的种类，决定剪切/粘贴/镜像的作用对象（复制总是复制全部）。</summary>
    public enum HandKind
    {
        /// <summary>手上既不是物件也不是轨道（TAP / EX / SLA / CRUSH）：剪切/粘贴/镜像按原版逻辑作用于范围内全部音符。</summary>
        None,
        /// <summary>物件（被绑类，配置镜像）：CHIP / LONG / BULLET。</summary>
        Object,
        /// <summary>轨道（位置镜像）：HOLD(含段落) / SLIDE(含场地、激光) / LINE / DAMAGE / BELL / FLICK。</summary>
        Track
    }

    [Flags]
    public enum NoteType
    {
        Tap = 1,
        ExTap = 1 << 1,
        Hold = 1 << 2,
        Slide = 1 << 3,
        Flick = 1 << 6,
        Damage = 1 << 7,
        Crush = 1 << 9,
        SlaNote = 1 << 11,
        Line = 1 << 13,
        LineChip = 1 << 14,
        LineLong = 1 << 15,
        Bullet = 1 << 16,
        ExTool = 1 << 17
    }

    /// <summary>
    /// SLIDE 系ツールで追加する Step ノートの種類。
    /// </summary>
    public enum SlideStepMode
    {
        /// <summary>SLIDE：不可視の中継点。</summary>
        Hidden,
        /// <summary>SLIDE-Step：可視の中継点。</summary>
        Visible,
        /// <summary>SLIDE-Curve：ベジェ制御点（Ongeki Check で烘焙されて曲線になる）。</summary>
        Curve,
        /// <summary>SLIDE-RGB：RGB 手柄（红绿蓝 / 左右墙各自弯曲，单击切换弯曲的颜色）。</summary>
        Rgb
    }

    [Serializable]
    public class SelectionData
    {
        private string serializedText = null;

        [NonSerialized]
        private InnerData Data;

        public int StartTick
        {
            get
            {
                CheckRestored();
                return Data.StartTick;
            }
        }

        public Core.NoteCollection SelectedNotes
        {
            get
            {
                CheckRestored();
                return Data.SelectedNotes;
            }
        }

        public bool IsEmpty
        {
            get
            {
                CheckRestored();
                return SelectedNotes.GetShortNotes().Count() == 0 && SelectedNotes.Holds.Count == 0 && SelectedNotes.Slides.Count == 0 && SelectedNotes.Crushes.Count == 0 && SelectedNotes.Lines.Count == 0 && SelectedNotes.Bullets.Count == 0;
            }
        }

        public int TicksPerBeat
        {
            get
            {
                CheckRestored();
                return Data.TicksPerBeat;
            }
        }

        public SelectionData()
        {
        }

        public SelectionData(int startTick, int ticksPerBeat, NoteCollection notes)
        {
            Data = new InnerData(startTick, ticksPerBeat, notes);
            serializedText = Newtonsoft.Json.JsonConvert.SerializeObject(Data, SerializerSettings);
        }

        protected void CheckRestored()
        {
            if (Data == null) Restore();
        }

        protected void Restore()
        {
            Data = Newtonsoft.Json.JsonConvert.DeserializeObject<InnerData>(serializedText, SerializerSettings);
        }

        protected static Newtonsoft.Json.JsonSerializerSettings SerializerSettings = new Newtonsoft.Json.JsonSerializerSettings()
        {
            ReferenceLoopHandling = Newtonsoft.Json.ReferenceLoopHandling.Serialize,
            PreserveReferencesHandling = Newtonsoft.Json.PreserveReferencesHandling.Objects,
            TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Auto,
            ContractResolver = new Newtonsoft.Json.Serialization.DefaultContractResolver() { IgnoreSerializableAttribute = true }
        };

        [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
        protected class InnerData
        {
            [Newtonsoft.Json.JsonProperty]
            private int startTick;

            [Newtonsoft.Json.JsonProperty]
            private int ticksPerBeat;

            [Newtonsoft.Json.JsonProperty]
            private NoteCollection selectedNotes;

            public int StartTick => startTick;
            public int TicksPerBeat => ticksPerBeat;
            public NoteCollection SelectedNotes => selectedNotes;

            public InnerData(int startTick, int ticksPerBeat, NoteCollection notes)
            {
                this.startTick = startTick;
                this.ticksPerBeat = ticksPerBeat;
                selectedNotes = notes;
            }
        }
    }

    internal static class UIExtensions
    {
        public static Core.NoteCollection Reposit(this NoteView.NoteCollection collection)
        {
            var res = new NoteCollection();
            res.Taps = collection.Taps.ToList();
            res.ExTaps = collection.ExTaps.ToList();
            res.Holds = collection.Holds.ToList();
            res.Slides = collection.Slides.ToList();
            res.Flicks = collection.Flicks.ToList();
            res.Damages = collection.Damages.ToList();
            res.Bullets = collection.Bullets.ToList();
            res.Crushes = collection.Crushes.ToList();
            res.Slas = collection.Slas.ToList();
            res.Lines = collection.Lines.ToList();
            res.LineChips = collection.LineChips.ToList();
            res.LineLongs = collection.LineLongs.ToList();
            return res;
        }
    }
}
