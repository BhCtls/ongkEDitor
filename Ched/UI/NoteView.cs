using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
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
        public event EventHandler AirDirectionChanged;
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
        private AirDirection airDirection = new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Center);
        private CrushVariantKind crushVariant = CrushVariantKind.Unchanged;
        private AirDirection smartAirDirection = new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Center);
        private readonly HashSet<Air> initializedSmartAirCycles = new HashSet<Air>();
        private bool isNewSlideStepVisible = true;
        private bool isNewSlideStepCurve;
        private bool isNewSlideStepFit;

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
                if (!value) EndAirSlideHeightGesture();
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
                if (value != EditMode.Edit) EndAirSlideHeightGesture();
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
                if (value != NoteType.AirSlide) EndAirSlideHeightGesture();
                if (value == NoteType.SmartAir && newNoteType != NoteType.SmartAir)
                    initializedSmartAirCycles.Clear();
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

        /// <summary>
        /// 手持过滤：开启时，音符的拖动/移动只作用于“手上”的种类（物件 / 轨道），避免误拖另一类音符。
        /// 关闭时（默认）为原版操作逻辑。复制/剪切/粘贴/镜像不受此开关影响，始终按手上的种类执行。
        /// </summary>
        public bool FilterOperationsByHand { get; set; } = false;

        /// <summary>手持过滤开启，且手上有明确的种类（物件 / 轨道）。</summary>
        private bool IsHandFilterActive => FilterOperationsByHand && CurrentHand != HandKind.None;

        /// <summary>手持过滤开启时，是否允许拖动/移动指定种类的音符。</summary>
        private bool CanMoveByHand(HandKind kind) => !IsHandFilterActive || CurrentHand == kind;

        /// <summary>
        /// 当前手上（NewNoteType）的种类。
        /// 物件：CHIP / LONG / BELL(ExTAP) / FLICK；轨道：HOLD(含段落) / SLIDE / LINE。
        /// </summary>
        public HandKind CurrentHand
        {
            get
            {
                switch (NewNoteType)
                {
                    case NoteType.LineChip:
                    case NoteType.LineLong:
                    case NoteType.ExTap:
                    case NoteType.Flick:
                        return HandKind.Object;
                    case NoteType.Hold:
                    case NoteType.Slide:
                    case NoteType.SlideCurve:
                    case NoteType.Line:
                        return HandKind.Track;
                    default:
                        return HandKind.None;
                }
            }
        }

        /// <summary>BELL(ExTAP) の固定幅。</summary>
        public const int BellWidth = 1;

        /// <summary>
        /// FLICK の固定幅（暂定 8 lane = 24k 的三分之一，待对照 OngekiFumenEditor 修正）。
        /// </summary>
        public const int FlickWidth = 8;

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
        private Color newLineColor = Color.White;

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
        /// 新たに追加するSlideのStepノートの可視性を設定します。
        /// </summary>
        public bool IsNewSlideStepVisible
        {
            get { return isNewSlideStepVisible; }
            set
            {
                isNewSlideStepVisible = value;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// 新たに追加するSlideのStepノートがベジェ制御点かどうかを設定します。
        /// </summary>
        public bool IsNewSlideStepCurve
        {
            get { return isNewSlideStepCurve; }
            set
            {
                isNewSlideStepCurve = value;
                if (value) isNewSlideStepFit = false;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// 新たに追加するStepノートがフィット曲線の可視アンカーポイントかどうかを設定します。
        /// IsNewSlideStepCurve と排他的であり、true に設定すると IsNewSlideStepCurve を false にします。
        /// </summary>
        public bool IsNewSlideStepFit
        {
            get { return isNewSlideStepFit; }
            set
            {
                isNewSlideStepFit = value;
                if (value) isNewSlideStepCurve = false;
                NewNoteTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// 折線 Slide にベジェ曲線 / フィット曲線の制御点を追加する状態に切り替えます。
        /// 制御点は Ongeki Check（C2S チェック）で烘焙されて初めて実際の曲線になります。
        /// NewNoteType の変更で Slide の変体が Normal に戻るため、切り替え前の変体を復元します。
        /// </summary>
        public void SetSlideCurveMode(bool isFit)
        {
            var variant = NewSlideVariant;
            NewNoteType = isFit ? NoteType.SlideCurve : NoteType.Slide;
            IsNewSlideStepVisible = true;
            IsNewSlideStepCurve = !isFit;
            IsNewSlideStepFit = isFit;
            NewSlideVariant = variant;
        }

        /// <summary>
        /// ベジェ曲線の補間点をセグメントごとに計算します。
        /// 各可視アンカーポイント間で、その間に配置された IsCurve 制御点を用いて
        /// De Casteljau アルゴリズムによりベジェ補間を行います。
        /// </summary>
        /// <param name="allStepTaps">スライドの全 StepTap リスト</param>
        /// <returns>全セグメントのベジェ補間点を連結したリスト（オフセット座標）</returns>
        public List<SlideStepElement> CalculateBezierPoints(List<Slide.StepTap> allStepTaps, int startLaneIndex, int startWidth)
        {
            // 再利用：Slide.BakeCurves と同じベジェ補間＋簡略化パイプラインを使う
            var slide = new Slide();
            slide.SetPosition(startLaneIndex, startWidth);
            foreach (var s in allStepTaps)
            {
                // StepTap 自体は他と共有しないので、一時的に親を変えても問題ない
                var step = new Slide.StepTap(slide);
                step.TickOffset = s.TickOffset;
                step.IsVisible = s.IsVisible;
                step.IsCurve = s.IsCurve;
                step.SetPosition(s.LaneIndexOffset, s.WidthChange);
                slide.StepNotes.Add(step);
            }
            var baked = slide.BakeCurves();
            return baked.Select(p => new SlideStepElement
            {
                Point = new PointF(p.LaneIndexOffset, p.TickOffset),
                Width = p.WidthChange
            }).ToList();
        }

        /// <summary>
        /// IsFitCurve モード下生成两条交叉编织的预览路径。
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
                step.IsCurve = s.IsCurve;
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
        /// AirSlide用のベジェ曲線補間点を計算します。
        /// 再利用：AirSlide.BakeCurves と同じベジェ補間＋簡略化パイプラインを使います。
        /// </summary>
        public List<SlideStepElement> CalculateAirSlideBezierPoints(List<AirSlideNote> allNotes, int startLaneIndex, int startWidth, int startTick, float startHeight = 5f)
        {
            // AirSlide の BakeCurves を直接呼ぶ
            // ここは描画スレッド上なので例外を投げてはいけません（未処理例外はプロセスを終了させます）。
            // lane/width は SetPosition でまとめて設定し、不正な組み合わせは BakeCurves 内の
            // NormalizeGeometry がクランプします。
            var airSlide = new AirSlide();
            int clampedStartLane = AirSlide.ClampLaneIndex(startLaneIndex, startWidth);
            airSlide.SetStartPosition(clampedStartLane, AirSlide.ClampLaneWidth(clampedStartLane, startWidth));
            airSlide.StartTick = Math.Max(startTick, 0);
            airSlide.StartHeight = startHeight;
            foreach (var n in allNotes)
            {
                var note = new AirSlideNote();
                note.Tick = Math.Max(n.Tick, 0);
                int clampedLane = AirSlide.ClampLaneIndex(n.LaneIndex, n.Width);
                note.SetPosition(clampedLane, AirSlide.ClampLaneWidth(clampedLane, n.Width));
                note.Height = n.Height;
                note.Visible = n.Visible;
                note.IsCurve = n.IsCurve;
                airSlide.AirSlideNotes.Add(note);
            }
            var baked = airSlide.BakeCurves();
            return baked.Select(p => new SlideStepElement
            {
                Point = new PointF(p.LaneIndex, p.Tick - startTick),
                Width = p.Width
            }).ToList();
        }

        /// <summary>
        /// 追加するAIRの方向を設定します。
        /// </summary>
        public AirDirection AirDirection
        {
            get { return airDirection; }
            set
            {
                airDirection = value;
                AirDirectionChanged?.Invoke(this, EventArgs.Empty);
            }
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
        /// AIR-ACTION挿入時に未追加のAIRを追加するかどうか指定します。
        /// </summary>
        public bool InsertAirWithAirAction { get; set; }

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
                AirUpColor = Color.FromArgb(28, 206, 22),
                AirDownColor = Color.FromArgb(192, 21, 216),
                AirActionColor = new GradientColor(Color.FromArgb(146, 0, 192), Color.FromArgb(212, 92, 255)),
                AirHoldLineColor = Color.FromArgb(216, 0, 196, 0),
                AirStepColor = new GradientColor(Color.FromArgb(6, 180, 10), Color.FromArgb(80, 224, 64)),
                CrushColor = new GradientColor(Color.FromArgb(128, 0, 128), Color.FromArgb(200, 0, 200)),
                CrushLineColor = Color.FromArgb(160, 0, 160),
                AirSlideLineColor = Color.FromArgb(212, 92, 255),
                AirSlideCurveColor = new GradientColor(Color.FromArgb(0, 209, 178), Color.FromArgb(0, 255, 200)),
                AirSlideBackgroundColor = Color.FromArgb(0, 180, 20)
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

                    var airActions = Notes.AirActions.Reverse()
                        .SelectMany(q => q.ActionNotes.Where(r => visibleTick(q.StartTick + r.Offset)))
                        .Select(q => GetClickableRectFromNotePosition(q.ParentNote.StartTick + q.Offset, q.ParentNote.ParentNote.LaneIndex, q.ParentNote.ParentNote.Width));

                    var shortNotes = Enumerable.Empty<TappableBase>()
                        .Concat(Notes.Damages.Reverse())
                        .Concat(Notes.Taps.Reverse())
                        .Where(q => visibleTick(q.Tick))
                        .Select(q => GetClickableRectFromNotePosition(q.Tick, q.LaneIndex, q.Width));

                    // BELL / FLICK は幅固定なので端をつかんでも移動のみ
                    if (CanMoveByHand(HandKind.Object))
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
                        ? Notes.Slides.Reverse()
                            .SelectMany(q => q.StepNotes.OrderByDescending(r => r.TickOffset).Concat(new LongNoteTapBase[] { q.StartNote }))
                            .Where(q => visibleTick(q.Tick))
                            .Select(q => GetClickableRectFromNotePosition(q.Tick, q.LaneIndex, q.Width))
                        : Enumerable.Empty<RectangleF>();

                    foreach (RectangleF rect in airActions)
                    {
                        if (!rect.Contains(pos)) continue;
                        Cursor = Cursors.SizeNS;
                        return;
                    }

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

                    // AIR-SLIDE 节点光标检测
                    foreach (var airSlide in Notes.AirSlides.Reverse())
                    {
                        foreach (var note in airSlide.AirSlideNotes)
                        {
                            if (!visibleTick(note.Tick)) continue;
                            RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                            if (!rect.Contains(pos)) continue;
                            RectangleF left = rect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                            RectangleF right = rect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth);
                            Cursor = (left.Contains(pos) || right.Contains(pos)) ? Cursors.SizeWE : Cursors.SizeAll;
                            return;
                        }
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
                    RectangleF scoreRect = new RectangleF(Constants.LaneMin * (UnitLaneWidth + BorderThickness), GetYPositionFromTick(HeadTick), LaneWidth, GetYPositionFromTick(TailTick) - GetYPositionFromTick(HeadTick));
                    if (!scoreRect.Contains(scorePos)) return Observable.Empty<MouseEventArgs>();

                    IObservable<MouseEventArgs> actionNoteHandler(AirAction.ActionNote action)
                    {
                        var offsets = new HashSet<int>(action.ParentNote.ActionNotes.Select(q => q.Offset));
                        offsets.Remove(action.Offset);
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int offset = GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)) - action.ParentNote.ParentNote.Tick;
                                if (offset <= 0 || offsets.Contains(offset)) return;
                                action.Offset = offset;
                                Cursor.Current = Cursors.SizeNS;
                            }).Finally(() => Cursor.Current = Cursors.Default);
                    }

                    // AIR-ACTION
                    foreach (var note in Notes.AirActions.Reverse())
                    {
                        foreach (var action in note.ActionNotes)
                        {
                            RectangleF noteRect = GetClickableRectFromNotePosition(note.ParentNote.Tick + action.Offset, note.ParentNote.LaneIndex, note.ParentNote.Width);
                            if (noteRect.Contains(scorePos))
                            {
                                int beforeOffset = action.Offset;
                                return actionNoteHandler(action)
                                    .Finally(() =>
                                    {
                                        if (beforeOffset == action.Offset) return;
                                        OperationManager.Push(new ChangeAirActionOffsetOperation(action, beforeOffset, action.Offset));
                                    });
                            }
                        }
                    }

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
                            return tappableNoteLeftThumbHandler(note)
                                .Finally(() =>
                                {
                                    var afterPos = new ChangeShortNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new ChangeShortNoteWidthOperation(note, beforePos, afterPos));
                                });
                        }

                        // ノートの右側
                        if (resizable && rect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            var beforePos = new ChangeShortNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                            return tappableNoteRightThumbHandler(note)
                                .Finally(() =>
                                {
                                    var afterPos = new ChangeShortNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                    if (beforePos == afterPos) return;
                                    OperationManager.Push(new ChangeShortNoteWidthOperation(note, beforePos, afterPos));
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

                    IObservable<MouseEventArgs> leftSlideStepNoteHandler(Slide.StepTap step)
                    {
                        var beforeStepPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);

                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                int laneIndexOffset = beforeStepPos.LaneIndexOffset + xdiff;
                                int widthChange = beforeStepPos.WidthChange - xdiff;
                                if (step.IsCurve)
                                {
                                    // IsCurve: 拡張範囲 -16 .. 31 (StartLaneIndex起点で相対値)
                                    laneIndexOffset = Math.Min(Constants.LaneMaxExclusive - step.ParentNote.StartLaneIndex - (step.ParentNote.StartWidth + widthChange),
                                        Math.Max(Constants.LaneMin - step.ParentNote.StartLaneIndex, laneIndexOffset));
                                    widthChange = Math.Min(Constants.LaneMaxExclusive - step.ParentNote.StartLaneIndex,
                                        Math.Max(Constants.LaneMin - step.ParentNote.StartLaneIndex - laneIndexOffset, widthChange));
                                }
                                else
                                {
                                    laneIndexOffset = Math.Min(Constants.LaneMaxExclusive - step.ParentNote.StartLaneIndex - (step.ParentNote.StartWidth + widthChange),
                                        Math.Max(Constants.LaneMin - step.ParentNote.StartLaneIndex, laneIndexOffset));
                                    widthChange = Math.Min(Constants.LaneMaxExclusive - step.ParentNote.StartLaneIndex,
                                        Math.Max(Constants.LaneMin - step.ParentNote.StartLaneIndex - laneIndexOffset, widthChange));
                                }
                                step.SetPosition(laneIndexOffset, widthChange);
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
                                int widthChange = beforeStepPos.WidthChange + xdiff;
                                if (step.IsCurve)
                                {
                                    // IsCurve: 拡張範囲 -16 .. 31
                                    step.WidthChange = Math.Min(Constants.LaneMaxExclusive - step.LaneIndexOffset - step.ParentNote.StartLaneIndex + step.ParentNote.StartWidth,
                                        Math.Max(Constants.LaneMin - step.LaneIndexOffset - step.ParentNote.StartLaneIndex + step.ParentNote.StartWidth, widthChange));
                                }
                                else
                                {
                                    step.WidthChange = Math.Min(Constants.LaneMaxExclusive - step.LaneIndex - step.ParentNote.StartWidth,
                                        Math.Max(1 - step.ParentNote.StartWidth, widthChange));
                                }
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
                                if (step.IsCurve)
                                {
                                    // IsCurve: 拡張範囲 -16 .. 31
                                    laneIndexOffset = Math.Min(Constants.LaneMaxExclusive - step.ParentNote.StartLaneIndex - (step.ParentNote.StartWidth + step.WidthChange),
                                        Math.Max(Constants.LaneMin - step.ParentNote.StartLaneIndex, laneIndexOffset));
                                }
                                else
                                {
                                    laneIndexOffset = Math.Min(Constants.LaneMaxExclusive - step.ParentNote.StartLaneIndex - step.Width,
                                        Math.Max(Constants.LaneMin - step.ParentNote.StartLaneIndex, laneIndexOffset));
                                }
                                step.LaneIndexOffset = laneIndexOffset;
                                // 最終Step以降に移動はさせないし同じTickに置かせもしない
                                if ((!isMaxOffsetStep && offset > maxOffset) || offsets.Contains(offset) || offset <= 0) return;
                                // 最終Stepは手前のStepより前に動かさない……
                                if (isMaxOffsetStep && offset <= maxOffset) return;
                                step.TickOffset = offset;
                                Cursor.Current = Cursors.SizeAll;
                            });
                    }

                    IObservable<MouseEventArgs> slideHandler(Slide slide)
                    {
                        foreach (var step in slide.StepNotes.OrderByDescending(q => q.TickOffset))
                        {
                            RectangleF stepRect = GetClickableRectFromNotePosition(step.Tick, step.LaneIndex, step.Width);
                            var beforeStepPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);

                            if (stepRect.Contains(scorePos))
                            {
                                if (stepRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                                {
                                    return leftSlideStepNoteHandler(step);
                                }

                                if (stepRect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                                {
                                    return rightSlideStepNoteHandler(step);
                                }

                                if (stepRect.Contains(scorePos))
                                {
                                    return moveSlideStepNoteHandler(step)
                                        .Finally(() =>
                                        {
                                            Cursor.Current = Cursors.Default;
                                            var afterPos = new MoveSlideStepNoteOperation.NotePosition(step.TickOffset, step.LaneIndexOffset, step.WidthChange);
                                            if (beforeStepPos == afterPos) return;
                                            OperationManager.Push(new MoveSlideStepNoteOperation(step, beforeStepPos, afterPos));
                                        });
                                }
                            }
                        }

                        RectangleF startRect = GetClickableRectFromNotePosition(slide.StartNote.Tick, slide.StartNote.LaneIndex, slide.StartNote.Width);

                        var nonCurveSteps = slide.StepNotes.Where(q => !q.IsCurve).ToList();
                        int leftStepLaneIndexOffset = nonCurveSteps.Count == 0 ? 0 : Math.Min(0, nonCurveSteps.Min(q => q.LaneIndexOffset));
                        int rightStepLaneIndexOffset = nonCurveSteps.Count == 0 ? 0 : Math.Max(0, nonCurveSteps.Max(q => q.LaneIndexOffset + q.WidthChange)); // 最も右にあるStepNoteの右端に対するStartNoteの右端からのオフセット
                        int minWidthChange = nonCurveSteps.Count == 0 ? 0 : Math.Min(0, nonCurveSteps.Min(q => q.WidthChange));

                        var beforePos = new MoveSlideOperation.NotePosition(slide.StartTick, slide.StartLaneIndex, slide.StartWidth);
                        if (startRect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                        {
                            return mouseMove
                                .TakeUntil(mouseUp)
                                .Do(q =>
                                {
                                    var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                    int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                    int sum = beforePos.StartLaneIndex + beforePos.StartWidth;
                                    int minLaneStep = Constants.LaneMin - leftStepLaneIndexOffset;
                                    xdiff = Math.Min(beforePos.StartWidth + minWidthChange - 1, Math.Max(minLaneStep - beforePos.StartLaneIndex, xdiff));
                                    int laneIndex = beforePos.StartLaneIndex + xdiff;
                                    int width = sum - laneIndex;
                                    // clamp
                                    laneIndex = Math.Min(Constants.LaneMaxExclusive - rightStepLaneIndexOffset, Math.Max(Constants.LaneMin - leftStepLaneIndexOffset, laneIndex));
                                    width = Math.Min(Constants.LaneMaxExclusive - laneIndex - leftStepLaneIndexOffset, Math.Max(1 - minWidthChange, width));
                                    laneIndex = Math.Min(Constants.LaneMaxExclusive - rightStepLaneIndexOffset, Math.Max(Constants.LaneMin - leftStepLaneIndexOffset, laneIndex));
                                    slide.SetPosition(laneIndex, width);
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = slide.StartWidth;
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
                                    int width = beforePos.StartWidth + xdiff;
                                    slide.StartWidth = Math.Min(Constants.LaneMaxExclusive - slide.StartLaneIndex - rightStepLaneIndexOffset, Math.Max(1 - minWidthChange, width));
                                    Cursor.Current = Cursors.SizeWE;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = slide.StartWidth;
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
                                    int laneIndex = beforeLaneIndex + xdiff;
                                    slide.StartLaneIndex = Math.Min(Constants.LaneMaxExclusive - slide.StartWidth - rightStepLaneIndexOffset, Math.Max(Constants.LaneMin - leftStepLaneIndexOffset, laneIndex));
                                    Cursor.Current = Cursors.SizeAll;
                                })
                                .Finally(() =>
                                {
                                    Cursor.Current = Cursors.Default;
                                    LastWidth = slide.StartWidth;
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

                    IObservable<MouseEventArgs> airSlideNoteHandlerBody(AirSlideNote note, IOperation insertOperation = null)
                    {
                        var beforePos = new MoveAirSlideNoteOperation.NotePosition(note.Tick, note.LaneIndex);
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                note.Tick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), 0);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                note.LaneIndex = Math.Min(Constants.LaneMaxExclusive - note.Width, Math.Max(Constants.LaneMin, beforePos.LaneIndex + xdiff));
                                Cursor.Current = Cursors.SizeAll;
                            })
                            .Finally(() =>
                            {
                                Cursor.Current = Cursors.Default;
                                var afterPos = new MoveAirSlideNoteOperation.NotePosition(note.Tick, note.LaneIndex);
                                IOperation moveOperation = beforePos == afterPos
                                    ? null
                                    : new MoveAirSlideNoteOperation(note, beforePos, afterPos);

                                if (insertOperation != null)
                                {
                                    var operations = moveOperation == null
                                        ? new[] { insertOperation }
                                        : new[] { insertOperation, moveOperation };
                                    OperationManager.Push(new CompositeOperation("添加 AIR-SLIDE 中继点", operations));
                                }
                                else if (moveOperation != null)
                                {
                                    OperationManager.Push(moveOperation);
                                }
                            });
                    }

                    IObservable<MouseEventArgs> airSlideNoteLeftThumbHandler(AirSlideNote note)
                    {
                        int beforeWidth = note.Width;
                        int beforeLaneIndex = note.LaneIndex;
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
                                note.SetPosition(laneIndex, width);
                                Cursor.Current = Cursors.SizeWE;
                            })
                            .Finally(() =>
                            {
                                Cursor.Current = Cursors.Default;
                                LastWidth = note.Width;
                            });
                    }

                    IObservable<MouseEventArgs> airSlideNoteRightThumbHandler(AirSlideNote note)
                    {
                        int beforeWidth = note.Width;
                        return mouseMove
                            .TakeUntil(mouseUp)
                            .Do(q =>
                            {
                                var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                note.Width = Math.Min(Constants.LaneMaxExclusive - note.LaneIndex, Math.Max(1, beforeWidth + xdiff));
                                Cursor.Current = Cursors.SizeWE;
                            })
                            .Finally(() =>
                            {
                                Cursor.Current = Cursors.Default;
                                LastWidth = note.Width;
                            });
                    }

                    IObservable<MouseEventArgs> surfaceNotesHandler()
                    {
                        foreach (var note in Notes.Damages.Reverse().Where(q => q.Tick >= HeadTick && q.Tick <= tailTick))
                        {
                            var subscription = shortNoteHandler(note);
                            if (subscription != null) return subscription;
                        }

                        if (CanMoveByHand(HandKind.Object))
                        {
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

                        if (CanMoveByHand(HandKind.Object))
                        {
                            foreach (var note in Notes.Flicks.Reverse().Where(q => q.Tick >= HeadTick && q.Tick <= tailTick))
                            {
                                var subscription = shortNoteHandler(note);
                                if (subscription != null) return subscription;
                            }
                        }

                        if (CanMoveByHand(HandKind.Track))
                        {
                            foreach (var note in Notes.Slides.Reverse().Where(q => q.StartTick <= tailTick && q.StartTick + q.GetDuration() >= HeadTick))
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

                        // AIR-SLIDE 中继点（surfaceNotesHandler 中也需处理）
                        foreach (var airSlide in Notes.AirSlides.Reverse().Where(q => q.StartTick <= tailTick && q.EndTick >= HeadTick))
                        {
                            foreach (var note in airSlide.AirSlideNotes.OrderByDescending(n => n.Tick).Where(q => q.Tick >= HeadTick && q.Tick <= tailTick))
                            {
                                RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                                if (!rect.Contains(scorePos)) continue;

                                if (rect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                                {
                                    var beforePos = new ChangeAirSlideNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                    return airSlideNoteLeftThumbHandler(note)
                                        .Finally(() =>
                                        {
                                            var afterPos = new ChangeAirSlideNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                            if (beforePos == afterPos) return;
                                            OperationManager.Push(new ChangeAirSlideNoteWidthOperation(note, beforePos, afterPos));
                                        });
                                }

                                if (rect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                                {
                                    var beforePos = new ChangeAirSlideNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                    return airSlideNoteRightThumbHandler(note)
                                        .Finally(() =>
                                        {
                                            var afterPos = new ChangeAirSlideNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                            if (beforePos == afterPos) return;
                                            OperationManager.Push(new ChangeAirSlideNoteWidthOperation(note, beforePos, afterPos));
                                        });
                                }

                                return airSlideNoteHandlerBody(note);
                            }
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

                    // AIR系もしくはAIR-SLIDE編集時（SlideCurveも含む）
                    if ((NoteType.Air | NoteType.SmartAir | NoteType.AirAction | NoteType.AirSlide | NoteType.SlideCurve).HasFlag(NewNoteType))
                    {
                        var airables = Enumerable.Empty<IAirable>()
                            .Concat(Notes.Damages.Reverse())
                            .Concat(Notes.ExTaps.Reverse())
                            .Concat(Notes.Taps.Reverse())
                            .Concat(Notes.Flicks.Reverse())
                            .Concat(Notes.Slides.Reverse().Select(q => q.StepNotes.OrderByDescending(r => r.TickOffset).First()))
                            .Concat(Notes.Holds.Reverse().Select(q => q.EndNote));

                        AirDirection resolveSmartAirDirection(IAirable note)
                        {
                            // Keep the last direction until an edge note is clicked or an AIR is cycled.
                            if (note.LaneIndex == 0)
                                smartAirDirection = new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Left);
                            else if (note.LaneIndex + note.Width == Constants.LanesCount)
                                smartAirDirection = new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Right);

                            return smartAirDirection;
                        }

                        AirDirection getNextSmartAirDirection(Air air)
                        {
                            bool startsFromLeftUp = air.HorizontalDirection == HorizontalAirDirection.Center
                                || (!initializedSmartAirCycles.Contains(air)
                                    && air.VerticalDirection == VerticalAirDirection.Up
                                    && air.HorizontalDirection == HorizontalAirDirection.Right);
                            initializedSmartAirCycles.Add(air);

                            if (startsFromLeftUp)
                                return new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Left);

                            if (air.VerticalDirection == VerticalAirDirection.Up)
                            {
                                return air.HorizontalDirection == HorizontalAirDirection.Left
                                    ? new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Right)
                                    : new AirDirection(VerticalAirDirection.Down, HorizontalAirDirection.Right);
                            }

                            return air.HorizontalDirection == HorizontalAirDirection.Right
                                ? new AirDirection(VerticalAirDirection.Down, HorizontalAirDirection.Left)
                                : new AirDirection(VerticalAirDirection.Up, HorizontalAirDirection.Left);
                        }

                        IObservable<MouseEventArgs> cycleExistingSmartAirHandler()
                        {
                            foreach (var air in Notes.Airs.Reverse())
                            {
                                RectangleF noteRect = GetClickableRectFromNotePosition(air.Tick, air.LaneIndex, air.Width);
                                RectangleF airRect = NoteGraphics.GetAirRect(GetRectFromNotePosition(air.Tick, air.LaneIndex, air.Width));
                                if (!noteRect.Contains(scorePos) && !airRect.Contains(scorePos)) continue;

                                return mouseMove
                                    .TakeUntil(mouseUp)
                                    .Count()
                                    .Zip(mouseUp, (q, r) => new { Args = r, Count = q })
                                    .Where(q => q.Count == 0)
                                    .Select(q => q.Args)
                                    .Do(q =>
                                    {
                                        var before = new AirDirection(air.VerticalDirection, air.HorizontalDirection);
                                        var after = getNextSmartAirDirection(air);
                                        smartAirDirection = after;
                                        var operation = new ChangeAirDirectionOperation(air, before, after);
                                        operation.Redo();
                                        OperationManager.Push(operation);
                                        Invalidate();
                                    });
                            }
                            return null;
                        }

                        IObservable<MouseEventArgs> addAirHandler(bool useSmartDirection = false)
                        {
                            foreach (var note in airables)
                            {
                                RectangleF rect = GetClickableRectFromNotePosition(note);
                                if (rect.Contains(scorePos))
                                {
                                    // 既に配置されていれば追加しない
                                    if (Notes.GetReferencedAir(note).Count() > 0) break;
                                    return mouseMove
                                        .TakeUntil(mouseUp)
                                        .Count()
                                        .Zip(mouseUp, (q, r) => new { Args = r, Count = q })
                                        .Where(q => q.Count == 0)
                                        .Select(q => q.Args)
                                        .Do(q =>
                                        {
                                            var direction = useSmartDirection ? resolveSmartAirDirection(note) : AirDirection;
                                            var air = new Air(note)
                                            {
                                                VerticalDirection = direction.VerticalDirection,
                                                HorizontalDirection = direction.HorizontalDirection
                                            };
                                            Notes.Add(air);
                                            Invalidate();
                                            OperationManager.Push(new InsertAirOperation(Notes, air));
                                        });
                                }
                            }
                            return null;
                        }

                        IObservable<MouseEventArgs> addAirActionHandler()
                        {
                            foreach (var note in Notes.AirActions.Reverse())
                            {
                                var size = new SizeF(UnitLaneWidth / 2, GetYPositionFromTick(note.ActionNotes.Max(q => q.Offset)) - GetYPositionFromTick(0));
                                var rect = new RectangleF(
                                    (UnitLaneWidth + BorderThickness) * (note.ParentNote.LaneIndex + note.ParentNote.Width / 2f) - size.Width / 2,
                                    GetYPositionFromTick(note.ParentNote.Tick),
                                    size.Width, size.Height);
                                if (rect.Contains(scorePos))
                                {
                                    int offset = GetQuantizedTick(GetTickFromYPosition(scorePos.Y)) - note.ParentNote.Tick;
                                    if (offset > 0 && !note.ActionNotes.Any(q => q.Offset == offset))
                                    {
                                        var action = new AirAction.ActionNote(note) { Offset = offset };
                                        note.ActionNotes.Add(action);
                                        Invalidate();
                                        return actionNoteHandler(action)
                                            .Finally(() => OperationManager.Push(new InsertAirActionNoteOperation(note, action)));
                                    }
                                }
                            }

                            foreach (var note in airables)
                            {
                                RectangleF rect = GetClickableRectFromNotePosition(note);
                                if (rect.Contains(scorePos))
                                {
                                    // 既に配置されていれば追加しない
                                    if (Notes.GetReferencedAirAction(note).Count() > 0) break;
                                    var airAction = new AirAction(note);
                                    var action = new AirAction.ActionNote(airAction) { Offset = (int)QuantizeTick };
                                    airAction.ActionNotes.Add(action);
                                    var op = new InsertAirActionOperation(Notes, airAction);
                                    IOperation comp = InsertAirWithAirAction && Notes.GetReferencedAir(note).Count() == 0 ? (IOperation)new CompositeOperation("添加 AIR 与 AIR-ACTION", new IOperation[] { new InsertAirOperation(Notes, new Air(note)), op }) : op;
                                    comp.Redo();
                                    Invalidate();
                                    return actionNoteHandler(action)
                                        .Finally(() => OperationManager.Push(comp));
                                }
                            }

                            // AirSlideのパス上をクリックした場合は可視中継点を追加
                            var addVisibleResult = airSlideAddRelayNoteHandler(true, false);
                            if (addVisibleResult != null) return addVisibleResult;

                            return null;
                        }

                        IObservable<MouseEventArgs> airSlideAddRelayNoteHandler(bool visible, bool allowCurve)
                        {
                            // AirSlideのパス上に中継点を追加
                            foreach (var airSlide in Notes.AirSlides.Reverse())
                            {
                                var sortedNotes = airSlide.AirSlideNotes.OrderBy(s => s.Tick).ToList();
                                // 始点と最初の中継点の間
                                if (sortedNotes.Count >= 1)
                                {
                                    var first = sortedNotes[0];
                                    if (IsAirSlideSegmentHit(airSlide.StartTick, airSlide.StartLaneIndex, airSlide.StartWidth,
                                        first.Tick, first.LaneIndex, first.Width, scorePos))
                                    {
                                        int newTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), airSlide.StartTick + (int)QuantizeTick);
                                        if (!sortedNotes.Any(s => s.Tick == newTick))
                                        {
                                            int width = sortedNotes.LastOrDefault(s => s.Tick <= newTick)?.Width ?? airSlide.StartWidth;
                                            int laneIndex = (int)(scorePos.X / (UnitLaneWidth + BorderThickness)) - width / 2;
                                            laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                            var newNote = new AirSlideNote
                                            {
                                                Tick = newTick,
                                                LaneIndex = laneIndex,
                                                Width = width,
                                                Height = airSlide.StartHeight,
                                                Visible = visible,
                                                IsCurve = allowCurve && (IsNewSlideStepCurve || IsNewSlideStepFit)
                                            };
                                            if (allowCurve && IsNewSlideStepFit)
                                                airSlide.IsFitCurve = true;
                                            var insertOp = new InsertAirSlideNoteOperation(airSlide, newNote);
                                            airSlide.AirSlideNotes.Add(newNote);
                                            Invalidate();
                                            return airSlideNoteHandlerBody(newNote, insertOp);
                                        }
                                    }
                                }
                                // 中継点間
                                for (int i = 0; i < sortedNotes.Count - 1; i++)
                                {
                                    var segFrom = sortedNotes[i];
                                    var segTo = sortedNotes[i + 1];
                                    if (IsAirSlideSegmentHit(segFrom.Tick, segFrom.LaneIndex, segFrom.Width,
                                        segTo.Tick, segTo.LaneIndex, segTo.Width, scorePos))
                                    {
                                        int newTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), segFrom.Tick + (int)QuantizeTick);
                                        if (newTick < segTo.Tick && !sortedNotes.Any(s => s.Tick == newTick))
                                        {
                                            int width = segFrom.Width;
                                            int laneIndex = (int)(scorePos.X / (UnitLaneWidth + BorderThickness)) - width / 2;
                                            laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                            var newNote = new AirSlideNote
                                            {
                                                Tick = newTick,
                                                LaneIndex = laneIndex,
                                                Width = width,
                                                Height = airSlide.StartHeight,
                                                Visible = visible,
                                                IsCurve = allowCurve && (IsNewSlideStepCurve || IsNewSlideStepFit)
                                            };
                                            if (allowCurve && IsNewSlideStepFit)
                                                airSlide.IsFitCurve = true;
                                            var insertOp = new InsertAirSlideNoteOperation(airSlide, newNote);
                                            airSlide.AirSlideNotes.Add(newNote);
                                            Invalidate();
                                            return airSlideNoteHandlerBody(newNote, insertOp);
                                        }
                                    }
                                }
                            }
                            return null;
                        }

                        IObservable<MouseEventArgs> airSlideEditHandler()
                        {
                            // 既存のAirSlide中継点の操作
                            foreach (var airSlide in Notes.AirSlides.Reverse().Where(q => q.StartTick <= tailTick && q.EndTick >= HeadTick))
                            {
                                foreach (var note in airSlide.AirSlideNotes.OrderByDescending(n => n.Tick).Where(q => q.Tick >= HeadTick && q.Tick <= tailTick))
                                {
                                    RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                                    if (rect.Contains(scorePos))
                                    {
                                        if (rect.GetLeftThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                                        {
                                            var beforePos = new ChangeAirSlideNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                            return airSlideNoteLeftThumbHandler(note)
                                                .Finally(() =>
                                                {
                                                    var afterPos = new ChangeAirSlideNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                                    if (beforePos == afterPos) return;
                                                    OperationManager.Push(new ChangeAirSlideNoteWidthOperation(note, beforePos, afterPos));
                                                });
                                        }

                                        if (rect.GetRightThumb(EdgeHitWidthRate, MinimumEdgeHitWidth).Contains(scorePos))
                                        {
                                            var beforePos = new ChangeAirSlideNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                            return airSlideNoteRightThumbHandler(note)
                                                .Finally(() =>
                                                {
                                                    var afterPos = new ChangeAirSlideNoteWidthOperation.NotePosition(note.LaneIndex, note.Width);
                                                    if (beforePos == afterPos) return;
                                                    OperationManager.Push(new ChangeAirSlideNoteWidthOperation(note, beforePos, afterPos));
                                                });
                                        }

                                        return airSlideNoteHandlerBody(note);
                                    }
                                }
                            }

                            // AirSlideのパス上に不可視中継点を追加
                            var addInvisibleResult = airSlideAddRelayNoteHandler(false, true);
                            if (addInvisibleResult != null) return addInvisibleResult;

                        // 親ノートへのAIR-SLIDE新規追加
                            foreach (var note in airables)
                            {
                                RectangleF rect = GetClickableRectFromNotePosition(note);
                                if (rect.Contains(scorePos))
                                {
                                    // 既に配置されていれば追加しない
                                    if (Notes.AirSlides.Any(s => s.ParentNote == note)) break;

                                    var airSlide = new AirSlide(note);
                                    var endPoint = new AirSlideNote
                                    {
                                        Tick = note.Tick + (int)QuantizeTick,
                                        LaneIndex = note.LaneIndex,
                                        Width = note.Width,
                                        Height = airSlide.StartHeight,
                                        Visible = true
                                    };
                                    airSlide.AirSlideNotes.Add(endPoint);
                                    var insertOperations = new List<IOperation>();
                                    bool insertAir = InsertAirWithAirAction && !Notes.GetReferencedAir(note).Any();
                                    if (insertAir)
                                    {
                                        var air = new Air(note);
                                        Notes.Add(air);
                                        insertOperations.Add(new InsertAirOperation(Notes, air));
                                    }
                                    Notes.Add(airSlide);
                                    var insertAirSlideOp = new InsertAirSlideOperation(Notes, airSlide);
                                    insertOperations.Add(insertAirSlideOp);
                                    Invalidate();

                                    // ドラッグで終了点の位置を編集（Slide作成と同じパターン）
                                    var beforePos = new MoveAirSlideNoteOperation.NotePosition(endPoint.Tick, endPoint.LaneIndex);
                                    return mouseMove
                                        .TakeUntil(mouseUp)
                                        .Do(q =>
                                        {
                                            var currentScorePos = GetDrawingMatrix(new Matrix()).GetInvertedMatrix().TransformPoint(q.Location);
                                            endPoint.Tick = Math.Max(GetQuantizedTick(GetTickFromYPosition(currentScorePos.Y)), note.Tick + (int)QuantizeTick);
                                            int xdiff = (int)((currentScorePos.X - scorePos.X) / (UnitLaneWidth + BorderThickness));
                                            endPoint.LaneIndex = Math.Min(Constants.LaneMaxExclusive - endPoint.Width, Math.Max(Constants.LaneMin, beforePos.LaneIndex + xdiff));
                                            Cursor.Current = Cursors.SizeAll;
                                            Invalidate();
                                        })
                                        .Finally(() =>
                                        {
                                            Cursor.Current = Cursors.Default;
                                            var afterPos = new MoveAirSlideNoteOperation.NotePosition(endPoint.Tick, endPoint.LaneIndex);
                                            if (!(beforePos == afterPos))
                                                insertOperations.Add(new MoveAirSlideNoteOperation(endPoint, beforePos, afterPos));
                                            OperationManager.Push(insertOperations.Count == 1
                                                ? (IOperation)insertAirSlideOp
                                                : new CompositeOperation(insertAir ? "添加 AIR 与 AIR-SLIDE" : "添加 AIR-SLIDE", insertOperations));
                                        });
                                }
                            }
                            return null;
                        }

                        switch (NewNoteType)
                        {
                            case NoteType.Air:
                                // クリック後MouseMoveするならノーツ操作 / MouseUpならAIR追加
                                return Observable.Merge(surfaceNotesHandler() ?? Observable.Empty<MouseEventArgs>(), addAirHandler() ?? Observable.Empty<MouseEventArgs>());

                            case NoteType.SmartAir:
                                return Observable.Merge(
                                    surfaceNotesHandler() ?? Observable.Empty<MouseEventArgs>(),
                                    cycleExistingSmartAirHandler() ?? Observable.Empty<MouseEventArgs>(),
                                    addAirHandler(true) ?? Observable.Empty<MouseEventArgs>());

                            case NoteType.AirAction:
                                // AIR-ACTION追加時はその後のドラッグをハンドルする
                                return addAirActionHandler() ?? surfaceNotesHandler() ?? Observable.Empty<MouseEventArgs>();

                            case NoteType.AirSlide:
                                return airSlideEditHandler() ?? Observable.Empty<MouseEventArgs>();

                        case NoteType.SlideCurve:
                            {
                                // 尝试编辑现有 Surface Notes（Slide step 编辑等）
                                var surfaceResult = surfaceNotesHandler();
                                if (surfaceResult != null) return surfaceResult;
                                // 未命中，继续到后段检测 Slide / AirSlide 路径
                                break;
                            }
                        }
                    }
                    else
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
                            newNote.Width = LastWidth;
                            newNote.LaneIndex = GetNewNoteLaneIndex(scorePos.X, newNote.Width);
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
                                    // 段落变体的宽度只能是 WidthUnit 的倍数，初始取最小单位
                                    Width = NewHoldVariant == HoldVariant.Normal ? LastWidth : HoldVariants.WidthUnit(NewHoldVariant),
                                    Duration = (int)QuantizeTick,
                                    Variant = NewHoldVariant
                                };
                                hold.LaneIndex = GetNewNoteLaneIndex(scorePos.X, hold.Width);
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
                            case NoteType.SlideCurve:
                                // SlideCurve / SlideFit 模式：优先检测 AirSlide 路径，在其上添加曲线控制点
                                if (IsNewSlideStepCurve || IsNewSlideStepFit)
                                {
                                    foreach (var airSlide in Notes.AirSlides.Reverse())
                                    {
                                        var sortedNotes = airSlide.AirSlideNotes.OrderBy(s => s.Tick).ToList();
                                        var airSlideHit = false;

                                        // 始点与第一个中继点之间
                                        if (sortedNotes.Count >= 1)
                                        {
                                            var first = sortedNotes[0];
                                            if (IsAirSlideSegmentHit(airSlide.StartTick, airSlide.StartLaneIndex, airSlide.StartWidth,
                                                first.Tick, first.LaneIndex, first.Width, scorePos))
                                            {
                                                int newTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), airSlide.StartTick + (int)QuantizeTick);
                                                if (!sortedNotes.Any(s => s.Tick == newTick))
                                                {
                                                    int width = sortedNotes.LastOrDefault(s => s.Tick <= newTick)?.Width ?? airSlide.StartWidth;
                                                    int laneIndex = (int)(scorePos.X / (UnitLaneWidth + BorderThickness)) - width / 2;
                                                    laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                                    var newNote = new AirSlideNote
                                                    {
                                                        Tick = newTick,
                                                        LaneIndex = laneIndex,
                                                        Width = width,
                                                        Height = airSlide.StartHeight,
                                                        Visible = IsNewSlideStepVisible,
                                                        IsCurve = IsNewSlideStepCurve || IsNewSlideStepFit
                                                    };
                                                    if (IsNewSlideStepFit)
                                                        airSlide.IsFitCurve = true;
                                                    var insertOp = new InsertAirSlideNoteOperation(airSlide, newNote);
                                                    airSlide.AirSlideNotes.Add(newNote);
                                                    Invalidate();
                                                    airSlideHit = true;
                                                    OperationManager.Push(insertOp);
                                                    return Observable.Empty<MouseEventArgs>();
                                                }
                                            }
                                        }

                                        if (airSlideHit) break;

                                        // 中继点之间
                                        for (int i = 0; i < sortedNotes.Count - 1; i++)
                                        {
                                            var segFrom = sortedNotes[i];
                                            var segTo = sortedNotes[i + 1];
                                            if (IsAirSlideSegmentHit(segFrom.Tick, segFrom.LaneIndex, segFrom.Width,
                                                segTo.Tick, segTo.LaneIndex, segTo.Width, scorePos))
                                            {
                                                int newTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), segFrom.Tick + (int)QuantizeTick);
                                                if (newTick < segTo.Tick && !sortedNotes.Any(s => s.Tick == newTick))
                                                {
                                                    int width = segFrom.Width;
                                                    int laneIndex = (int)(scorePos.X / (UnitLaneWidth + BorderThickness)) - width / 2;
                                                    laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                                    var newNote = new AirSlideNote
                                                    {
                                                        Tick = newTick,
                                                        LaneIndex = laneIndex,
                                                        Width = width,
                                                        Height = airSlide.StartHeight,
                                                        Visible = IsNewSlideStepVisible,
                                                        IsCurve = IsNewSlideStepCurve || IsNewSlideStepFit
                                                    };
                                                    if (IsNewSlideStepFit)
                                                        airSlide.IsFitCurve = true;
                                                    var insertOp = new InsertAirSlideNoteOperation(airSlide, newNote);
                                                    airSlide.AirSlideNotes.Add(newNote);
                                                    Invalidate();
                                                    airSlideHit = true;
                                                    OperationManager.Push(insertOp);
                                                    return Observable.Empty<MouseEventArgs>();
                                                }
                                            }
                                        }

                                        if (airSlideHit) break;
                                    }
                                }

                                // 中継点（既存のSlideのパス上にStepTapを追加）
                                // 添加曲线控制点时，只有未命中 AirSlide 才检测 Slide 背景
                                foreach (var note in Notes.Slides.Reverse())
                                {
                                    // 变体(场地等)与普通 Slide 互不吸附：只向同一变体的 Slide 添加中继点，
                                    // 否则在场地内画红绿蓝线会变成给场地加中继点
                                    if (note.Variant != NewSlideVariant) continue;
                                    var bg = new Slide.TapBase[] { note.StartNote }.Concat(note.StepNotes.OrderBy(q => q.Tick)).ToList();
                                    // 检测所有段 + slide 末尾延伸区域
                                    for (int i = 0; i < bg.Count - 1; i++)
                                    {
                                        var path = NoteGraphics.GetSlideBackgroundPath(
                                            (UnitLaneWidth + BorderThickness) * bg[i].Width - BorderThickness,
                                            (UnitLaneWidth + BorderThickness) * bg[i + 1].Width - BorderThickness,
                                            (UnitLaneWidth + BorderThickness) * bg[i].LaneIndex,
                                            GetYPositionFromTick(bg[i].Tick),
                                            (UnitLaneWidth + BorderThickness) * bg[i + 1].LaneIndex,
                                            GetYPositionFromTick(bg[i + 1].Tick));
                                        if (path.PathPoints.ContainsPoint(scorePos))
                                        {
                                            int tickOffset = GetQuantizedTick(GetTickFromYPosition(scorePos.Y)) - note.StartTick;
                                            if (tickOffset != 0 && !note.StepNotes.Any(q => q.TickOffset == tickOffset))
                                            {
                                                int width = note.StepNotes.OrderBy(q => q.TickOffset).LastOrDefault(q => q.TickOffset <= tickOffset)?.Width ?? note.StartWidth;
                                                int laneIndex = (int)(scorePos.X / (UnitLaneWidth + BorderThickness)) - width / 2;
                                                laneIndex = Math.Min(Constants.LaneMaxExclusive - width, Math.Max(Constants.LaneMin, laneIndex));
                                                var newStep = new Slide.StepTap(note)
                                                {
                                                    TickOffset = tickOffset,
                                                    IsVisible = IsNewSlideStepVisible,
                                                    IsCurve = IsNewSlideStepCurve
                                                };
                                                if (IsNewSlideStepFit)
                                                {
                                                    note.IsFitCurve = true;
                                                    newStep.IsCurve = false;
                                                }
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
                                                laneIndex = Math.Min(Constants.LaneMaxExclusive - lastStep.Width, Math.Max(Constants.LaneMin, laneIndex));
                                                var newStep = new Slide.StepTap(note)
                                                {
                                                    TickOffset = tickOffset,
                                                    IsVisible = IsNewSlideStepVisible,
                                                    IsCurve = IsNewSlideStepCurve
                                                };
                                                if (IsNewSlideStepFit)
                                                {
                                                    note.IsFitCurve = true;
                                                    newStep.IsCurve = false;
                                                }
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
                                var slide = new Slide()
                                {
                                    StartTick = Math.Max(GetQuantizedTick(GetTickFromYPosition(scorePos.Y)), 0),
                                    StartWidth = LastWidth,
                                    IsFitCurve = false,
                                    Variant = NewSlideVariant
                                };
                                slide.StartLaneIndex = GetNewNoteLaneIndex(scorePos.X, slide.StartWidth);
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

                    IEnumerable<IOperation> removeReferencedAirs(IAirable airable)
                    {
                        var airs = Notes.GetReferencedAir(airable).ToList().Select(q =>
                        {
                            Notes.Remove(q);
                            return new RemoveAirOperation(Notes, q);
                        }).ToList();
                        var airActions = Notes.GetReferencedAirAction(airable).ToList().Select(q =>
                        {
                            Notes.Remove(q);
                            return new RemoveAirActionOperation(Notes, q);
                        }).ToList();

                        return airs.Cast<IOperation>().Concat(airActions);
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

                    foreach (var note in Notes.Airs.Reverse())
                    {
                        RectangleF rect = NoteGraphics.GetAirRect(GetRectFromNotePosition(note.ParentNote.Tick, note.ParentNote.LaneIndex, note.ParentNote.Width));
                        if (rect.Contains(scorePos))
                        {
                            Notes.Remove(note);
                            OperationManager.Push(new RemoveAirOperation(Notes, note));
                            return;
                        }
                    }

                    foreach (var note in Notes.AirActions.Reverse())
                    {
                        foreach (var action in note.ActionNotes)
                        {
                            RectangleF rect = GetClickableRectFromNotePosition(note.StartTick + action.Offset, note.ParentNote.LaneIndex, note.ParentNote.Width);
                            if (rect.Contains(scorePos))
                            {
                                if (note.ActionNotes.Count == 1)
                                {
                                    Notes.Remove(note);
                                    OperationManager.Push(new RemoveAirActionOperation(Notes, note));
                                }
                                else
                                {
                                    note.ActionNotes.Remove(action);
                                    OperationManager.Push(new RemoveAirActionNoteOperation(note, action));
                                }
                                return;
                            }
                        }
                    }

                    foreach (var note in Notes.Damages.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                        if (rect.Contains(scorePos))
                        {
                            var airOp = removeReferencedAirs(note).ToList();
                            var op = new RemoveDamageOperation(Notes, note);
                            Notes.Remove(note);
                            if (airOp.Count > 0)
                            {
                                OperationManager.Push(new CompositeOperation(op.Description, new IOperation[] { op }.Concat(airOp)));
                            }
                            else
                            {
                                OperationManager.Push(op);
                            }
                            return;
                        }
                    }

                    foreach (var note in Notes.ExTaps.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(note);
                        if (rect.Contains(scorePos))
                        {
                            var airOp = removeReferencedAirs(note).ToList();
                            var op = new RemoveExTapOperation(Notes, note);
                            Notes.Remove(note);
                            if (airOp.Count > 0)
                            {
                                OperationManager.Push(new CompositeOperation(op.Description, new IOperation[] { op }.Concat(airOp)));
                            }
                            else
                            {
                                OperationManager.Push(op);
                            }
                            return;
                        }
                    }

                    foreach (var note in Notes.Taps.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                        if (rect.Contains(scorePos))
                        {
                            var airOp = removeReferencedAirs(note).ToList();
                            var op = new RemoveTapOperation(Notes, note);
                            Notes.Remove(note);
                            if (airOp.Count > 0)
                            {
                                OperationManager.Push(new CompositeOperation(op.Description, new IOperation[] { op }.Concat(airOp)));
                            }
                            else
                            {
                                OperationManager.Push(op);
                            }
                            return;
                        }
                    }

                    foreach (var note in Notes.Flicks.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                        if (rect.Contains(scorePos))
                        {
                            var airOp = removeReferencedAirs(note).ToList();
                            var op = new RemoveFlickOperation(Notes, note);
                            Notes.Remove(note);
                            if (airOp.Count > 0)
                            {
                                OperationManager.Push(new CompositeOperation(op.Description, new IOperation[] { op }.Concat(airOp)));
                            }
                            else
                            {
                                OperationManager.Push(op);
                            }
                            return;
                        }
                    }

                    foreach (var slide in Notes.Slides.Reverse())
                    {
                        foreach (var step in slide.StepNotes.OrderBy(q => q.TickOffset).Take(slide.StepNotes.Count - 1))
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
                            var airOp = slide.StepNotes.SelectMany(q => removeReferencedAirs(q)).ToList();
                            var op = new RemoveSlideOperation(Notes, slide);
                            Notes.Remove(slide);
                            if (airOp.Count > 0)
                            {
                                OperationManager.Push(new CompositeOperation(op.Description, new IOperation[] { op }.Concat(airOp)));
                            }
                            else
                            {
                                OperationManager.Push(op);
                            }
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

                    // AIR-SLIDE erase
                    foreach (var airSlide in Notes.AirSlides.Reverse())
                    {
                        foreach (var note in airSlide.AirSlideNotes)
                        {
                            RectangleF rect = GetClickableRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
                            if (rect.Contains(scorePos))
                            {
                                if (airSlide.AirSlideNotes.Count <= 1)
                                {
                                    Notes.Remove(airSlide);
                                    OperationManager.Push(new RemoveAirSlideOperation(Notes, airSlide));
                                }
                                else
                                {
                                    airSlide.AirSlideNotes.Remove(note);
                                    // Note: no dedicated operation for removing a single relay point
                                }
                                return;
                            }
                        }
                        // Also check parent note position for airSlide
                        RectangleF parentRect = GetClickableRectFromNotePosition(airSlide.StartTick, airSlide.StartLaneIndex, airSlide.StartWidth);
                        if (parentRect.Contains(scorePos))
                        {
                            Notes.Remove(airSlide);
                            OperationManager.Push(new RemoveAirSlideOperation(Notes, airSlide));
                            return;
                        }
                    }

                    foreach (var hold in Notes.Holds.Reverse())
                    {
                        RectangleF rect = GetClickableRectFromNotePosition(hold.StartTick, hold.LaneIndex, hold.Width);
                        if (rect.Contains(scorePos))
                        {
                            var airOp = removeReferencedAirs(hold.EndNote).ToList();
                            var op = new RemoveHoldOperation(Notes, hold);
                            Notes.Remove(hold);
                            if (airOp.Count > 0)
                            {
                                OperationManager.Push(new CompositeOperation(op.Description, new IOperation[] { op }.Concat(airOp)));
                            }
                            else
                            {
                                OperationManager.Push(op);
                            }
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
                                selectedNotes.Holds.Clear();
                                selectedNotes.Slides.Clear();
                            }
                            else if (CurrentHand == HandKind.Track)
                            {
                                selectedNotes.ExTaps.Clear();
                                selectedNotes.Flicks.Clear();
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
            if (HandleAirSlideHeightMouseMove(e)) return;
            base.OnMouseMove(e);
            Matrix matrix = GetDrawingMatrix(new Matrix());
            matrix.Invert();

            if (EditMode == EditMode.Select && Editable)
            {
                var scorePos = matrix.TransformPoint(e.Location);
                Cursor = GetSelectionRect().Contains(scorePos) ? Cursors.SizeAll : Cursors.Default;
            }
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

        /// <summary>
        /// chip（以及 long 的头尾）的形状。红绿蓝线上是以线为中心的小平行四边形；
        /// 墙上是贴着墙、向场内伸出的梯形（墙侧较高）。
        /// </summary>
        private PointF[] GetLineBoundShape(LineKind kind, float x, float y, float heightScale)
        {
            float h = ShortNoteHeight * heightScale;
            float w = LineBoundNoteWidth;
            if (kind == LineKind.LeftSide || kind == LineKind.RightSide)
            {
                float inward = kind == LineKind.LeftSide ? 1 : -1;
                return new[]
                {
                    new PointF(x, y - h * 0.5f),
                    new PointF(x + inward * w, y - h * 0.25f),
                    new PointF(x + inward * w, y + h * 0.25f),
                    new PointF(x, y + h * 0.5f)
                };
            }
            float skew = h * 0.5f;
            return new[]
            {
                new PointF(x - w / 2 + skew, y - h / 2),
                new PointF(x + w / 2 + skew, y - h / 2),
                new PointF(x + w / 2 - skew, y + h / 2),
                new PointF(x - w / 2 - skew, y + h / 2)
            };
        }

        private void DrawFlickNote(Graphics g, RectangleF rect, FlickDirection direction)
        {
            var prevMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = rect.Left + rect.Width / 2;
            float cy = rect.Top + rect.Height / 2;
            float halfW = Math.Max(rect.Width, (UnitLaneWidth + BorderThickness) * 2) / 2;
            float halfH = ShortNoteHeight * 0.8f;
            float dir = direction == FlickDirection.Left ? -1 : 1;
            // 矢じり（先端）と後ろの軸
            var arrow = new[]
            {
                new PointF(cx + dir * halfW, cy),
                new PointF(cx + dir * halfW * 0.1f, cy - halfH),
                new PointF(cx + dir * halfW * 0.1f, cy - halfH * 0.45f),
                new PointF(cx - dir * halfW, cy - halfH * 0.45f),
                new PointF(cx - dir * halfW, cy + halfH * 0.45f),
                new PointF(cx + dir * halfW * 0.1f, cy + halfH * 0.45f),
                new PointF(cx + dir * halfW * 0.1f, cy + halfH)
            };
            var color = direction == FlickDirection.Left ? Color.FromArgb(255, 90, 200) : Color.FromArgb(80, 190, 255);
            using (var brush = new SolidBrush(Color.FromArgb(230, color)))
            using (var edge = new Pen(Color.White, 1.5f) { LineJoin = LineJoin.Round })
            {
                g.FillPolygon(brush, arrow);
                g.DrawPolygon(edge, arrow);
            }
            g.SmoothingMode = prevMode;
        }

        private void FillLineBoundShape(Graphics g, PointF[] shape, Color color)
        {
            using (var brush = new SolidBrush(color))
            using (var edge = new Pen(Color.White, 1))
            {
                g.FillPolygon(brush, shape);
                g.DrawPolygon(edge, shape);
                // 中间的横线：左右两边中点的连线，两端各缩进 20%，不碰到边
                var left = new PointF((shape[0].X + shape[3].X) / 2, (shape[0].Y + shape[3].Y) / 2);
                var right = new PointF((shape[1].X + shape[2].X) / 2, (shape[1].Y + shape[2].Y) / 2);
                const float inset = 0.2f;
                var from = new PointF(left.X + (right.X - left.X) * inset, left.Y + (right.Y - left.Y) * inset);
                var to = new PointF(right.X - (right.X - left.X) * inset, right.Y - (right.Y - left.Y) * inset);
                using (var bar = new Pen(BlendColor(color, Color.White, 0.6f), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(bar, from, to);
            }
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
            float bodyWidth = LineBoundNoteWidth * 0.6f;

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
                FillLineBoundShape(g, GetLineBoundShape(lg.Color, last.X, last.Y, 0.8f), BlendColor(color, Color.White, 0.4f));
                FillLineBoundShape(g, GetLineBoundShape(lg.Color, points[0].X, points[0].Y, 1f), color);
            }

            foreach (var chip in Notes.LineChips.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick && p.Host != null))
            {
                float pos;
                if (!chip.TryGetPosition(chip.Tick, out pos)) continue;
                var shape = GetLineBoundShape(chip.Color, laneUnit * pos, GetYPositionFromTick(chip.Tick), 1f);
                FillLineBoundShape(g, shape, GetLineKindColor(chip.Color, Color.White));
            }

            g.SmoothingMode = prevMode;
        }

        /// <summary>
        /// 4key PATTERN の彩色線（红 1u / 绿 2u・4u / 蓝 5u）。4key は内部 Slide を持たないので線を直接描く。
        /// </summary>
        private void DrawKey4PatternLines(DrawingContext dc, IEnumerable<Hold> patternHolds)
        {
            float lineWidth = ShortNoteHeight * 0.4f;
            foreach (var hold in patternHolds.Where(p => p.Variant == HoldVariant.Key4))
            {
                float y1 = GetYPositionFromTick(hold.StartTick);
                float y2 = GetYPositionFromTick(hold.StartTick + hold.Duration);
                foreach (var line in HoldVariants.GetKey4Lines(hold))
                {
                    float x = (UnitLaneWidth + BorderThickness) * line.Value;
                    using (var pen = new Pen(GetLineKindColor(line.Key, Color.White), lineWidth))
                        dc.Graphics.DrawLine(pen, x, y1, x, y2);
                }
            }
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
        /// Slide背景を描画します。fieldPass が true なら場地Slide(変体)のみ、false なら通常Slideのみ描画します。
        /// </summary>
        private void DrawSlideBackgrounds(DrawingContext dc, List<Slide> slides, int tailTick, bool fieldPass)
        {
            foreach (var slide in slides.Where(p => (p.Variant != SlideVariant.Normal) == fieldPass))
            {
                var visibleSteps = new Slide.TapBase[] { slide.StartNote }.Concat(slide.StepNotes.Where(p => p.IsVisible).OrderBy(p => p.Tick)).ToList();

                int visibleHead = visibleSteps.LastOrDefault(p => p.Tick <= HeadTick)?.Tick ?? visibleSteps[0].Tick;
                int visibleTail = visibleSteps.FirstOrDefault(p => p.Tick >= tailTick)?.Tick ?? visibleSteps[visibleSteps.Count - 1].Tick;

                var visibleStepPos = visibleSteps
                    .Where(p => p.Tick >= visibleHead && p.Tick <= visibleTail)
                    .Select(p => GetYPositionFromTick(p.Tick));

                if (slide.IsFitCurve)
                {
                    // Slide-Fit 预览：源 Slide 作为编辑用模板，实际背景绘制为两条交叉编织路径。
                    foreach (var strand in slide.BakeFitZigzag())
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
                            slide.CenterlineColor,
                            slide.Variant);
                    }
                    continue;
                }

                IEnumerable<SlideStepElement> steps;
                bool hasCurve = slide.StepNotes.Any(p => p.IsCurve);

                if (hasCurve)
                {
                    var orderedStepTaps = slide.StepNotes.OrderBy(p => p.TickOffset).ToList();

                    // 手動制御点: De Casteljau補間で曲線経路を生成
                    List<SlideStepElement> bezierPoints = CalculateBezierPoints(
                        orderedStepTaps,
                        slide.StartLaneIndex,
                        slide.StartWidth);

                    var allPoints = new List<SlideStepElement>
                    {
                        // 開始点
                        new SlideStepElement
                        {
                            Point = new PointF((UnitLaneWidth + BorderThickness) * slide.StartLaneIndex,
                                               GetYPositionFromTick(slide.StartTick)),
                            Width = (UnitLaneWidth + BorderThickness) * slide.StartWidth - BorderThickness
                        }
                    };
                    // ベジェ補間点（オフセット座標 → 絶対座標に変換）
                    allPoints.AddRange(bezierPoints.Select(p => new SlideStepElement
                    {
                        Point = new PointF(
                            (UnitLaneWidth + BorderThickness) * (slide.StartLaneIndex + p.Point.X),
                            GetYPositionFromTick(slide.StartTick + (int)p.Point.Y)),
                        Width = (UnitLaneWidth + BorderThickness) * (slide.StartWidth + p.Width) - BorderThickness
                    }));

                    // 表示範囲内の点のみにフィルタ
                    float clipHeadY = GetYPositionFromTick(Math.Max(slide.StartTick, HeadTick));
                    float clipTailY = GetYPositionFromTick(Math.Min(slide.StartTick + slide.GetDuration(), tailTick));
                    steps = allPoints.Where(p => p.Point.Y >= clipHeadY && p.Point.Y <= clipTailY).ToList();

                    if (!steps.Any()) continue;
                }
                else
                {
                    // 通常の直線スライド
                    var bg = new Slide.TapBase[] { slide.StartNote }.Concat(slide.StepNotes.OrderBy(p => p.Tick)).ToList();

                    int stepHead = bg.LastOrDefault(p => p.Tick <= HeadTick)?.Tick ?? bg[0].Tick;
                    int stepTail = bg.FirstOrDefault(p => p.Tick >= tailTick)?.Tick ?? bg[bg.Count - 1].Tick;

                    steps = bg
                        .Where(p => p.Tick >= stepHead && p.Tick <= stepTail)
                        .Select(p => new SlideStepElement()
                        {
                            Point = new PointF((UnitLaneWidth + BorderThickness) * p.LaneIndex, GetYPositionFromTick(p.Tick)),
                            Width = (UnitLaneWidth + BorderThickness) * p.Width - BorderThickness
                        });
                }

                dc.DrawSlideBackground(steps, visibleStepPos, ShortNoteHeight, slide.CenterlineColor, slide.Variant);
            }
        }

        /// <summary>
        /// PATTERN(段落变体 HOLD)の Ongeki Check 後の姿を返します。Check が置換できない HOLD(不可用/宽度或位置不合法/挂有 AIR)は false。
        /// 4key は Check で置換しないが、その上に音符を書けるようプレビュー(場地)は表示する。
        /// </summary>
        private bool TryGetPatternPreview(Hold hold, out HoldVariants.CompileResult result)
        {
            result = null;
            if (!HoldVariants.IsAvailable(hold.Variant) || !HoldVariants.IsValidWidth(hold.Variant, hold.Width)) return false;
            if (hold.LaneIndex < 0 || hold.LaneIndex + hold.Width > Constants.LanesCount) return false;
            bool hasAir = new IAirable[] { hold.StartNote, hold.EndNote }.Any(p =>
                Notes.GetReferencedAir(p).Any() || Notes.GetReferencedAirAction(p).Any() || Notes.AirSlides.Any(a => a.ParentNote == p));
            if (hasAir) return false;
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

            // 場地Slide(最下層)
            DrawSlideBackgrounds(dc, slides, tailTick, true);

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
            DrawSlideBackgrounds(dc, slides, tailTick, false);
            DrawKey4PatternLines(dc, patternHolds);
            DrawLineNotes(dc, tailTick);
            DrawLineBoundNotes(dc, tailTick);

            var airs = Notes.Airs.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick).ToList();
            var airActions = Notes.AirActions.Where(p => p.StartTick <= tailTick && p.StartTick + p.GetDuration() >= HeadTick).ToList();

            // AIR-ACTION(ガイド線)
            foreach (var note in airActions)
            {
                dc.DrawAirHoldLine(
                    (UnitLaneWidth + BorderThickness) * (note.ParentNote.LaneIndex + note.ParentNote.Width / 2f),
                    GetYPositionFromTick(note.StartTick),
                    GetYPositionFromTick(note.StartTick + note.GetDuration()),
                    ShortNoteHeight);
            }

            // ロングノーツ終点AIR
            foreach (var note in airs)
            {
                if (!(note.ParentNote is LongNoteTapBase)) continue;
                RectangleF rect = GetRectFromNotePosition(note.ParentNote.Tick, note.ParentNote.LaneIndex, note.ParentNote.Width);
                dc.DrawAirStep(rect);
            }

            // 中継点
            foreach (var hold in holds)
            {
                if (patternHolds.Contains(hold)) continue;
                if (Notes.GetReferencedAir(hold.EndNote).Count() > 0) continue; // AIR付き終点
                dc.DrawHoldEnd(GetRectFromNotePosition(hold.StartTick + hold.Duration, hold.LaneIndex, hold.Width));
            }

            foreach (var slide in slides)
            {
                if (patternSlides.Contains(slide)) continue; // PATTERN 预览不画终点（避免双端点）
                var orderedSteps = slide.StepNotes.OrderBy(p => p.TickOffset).ToList();
                for (int i = 0; i < orderedSteps.Count; i++)
                {
                    var step = orderedSteps[i];
                    if (Notes.GetReferencedAir(step).Count() > 0) break; // AIR付き終点
                    RectangleF rect = GetRectFromNotePosition(step.Tick, step.LaneIndex, step.Width);
                    bool isLastStep = (i == orderedSteps.Count - 1);
                    if (!step.IsVisible)
                        dc.DrawSlideStepInvisible(rect);
                    else if (!isLastStep && slide.IsFitCurve)
                        dc.DrawSlideFitCurve(rect);
                    else if (step.IsCurve)
                        dc.DrawSlideCurve(rect);
                    else
                        dc.DrawSlideStep(rect);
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

            foreach (var note in Notes.Taps.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
            {
                dc.DrawTap(GetRectFromNotePosition(note.Tick, note.LaneIndex, note.Width));
            }

            foreach (var note in Notes.ExTaps.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
            {
                dc.DrawBell(GetRectFromNotePosition(note));
            }

            foreach (var note in Notes.Damages.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
            {
                dc.DrawDamage(GetRectFromNotePosition(note.Tick, note.LaneIndex, note.Width));
            }

            // AIR-ACTION(ActionNote)
            foreach (var action in airActions)
            {
                foreach (var note in action.ActionNotes)
                {
                    dc.DrawAirAction(GetRectFromNotePosition(action.StartTick + note.Offset, action.ParentNote.LaneIndex, action.ParentNote.Width).Expand(-ShortNoteHeight * 0.28f));
                }
            }

            // AIR
            foreach (var note in airs)
            {
                RectangleF rect = GetRectFromNotePosition(note.ParentNote.Tick, note.ParentNote.LaneIndex, note.ParentNote.Width);
                dc.DrawAir(rect, note.VerticalDirection, note.HorizontalDirection,
                    note.LaneColor != Color.Empty ? (Color?)note.LaneColor : null);
            }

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

            // AIR-SLIDE（背景+ライン＋中継点）
            foreach (var airSlide in Notes.AirSlides
                .Where(p => DrawFlatHeightNotes && p.StartTick <= tailTick && p.EndTick >= HeadTick)
                .OrderBy(p => p.StartTick))
            {
                var allNotes = airSlide.AirSlideNotes.OrderBy(p => p.Tick).ToList();
                bool hasCurve = allNotes.Any(p => p.IsCurve);

                List<SlideStepElement> bgSteps;
                if (hasCurve)
                {
                    // ベジェ曲線制御点あり: De Casteljau補間で曲線経路を生成
                    var bezierPoints = CalculateAirSlideBezierPoints(allNotes, airSlide.StartLaneIndex, airSlide.StartWidth, airSlide.StartTick, airSlide.StartHeight);

                    var allPoints = new List<SlideStepElement>
                    {
                        // 開始点
                        new SlideStepElement
                        {
                            Point = new PointF((UnitLaneWidth + BorderThickness) * airSlide.StartLaneIndex,
                                               GetYPositionFromTick(airSlide.StartTick)),
                            Width = (UnitLaneWidth + BorderThickness) * airSlide.StartWidth - BorderThickness
                        }
                    };
                    // ベジェ補間点（絶対座標）
                    allPoints.AddRange(bezierPoints.Select(p => new SlideStepElement
                    {
                        Point = new PointF(
                            (UnitLaneWidth + BorderThickness) * p.Point.X,
                            GetYPositionFromTick(airSlide.StartTick + (int)p.Point.Y)),
                        Width = (UnitLaneWidth + BorderThickness) * p.Width - BorderThickness
                    }));

                    // 表示範囲内の点のみにフィルタ
                    float clipHeadY = GetYPositionFromTick(Math.Max(airSlide.StartTick, HeadTick));
                    float clipTailY = GetYPositionFromTick(Math.Min(airSlide.EndTick, tailTick));
                    bgSteps = allPoints.Where(p => p.Point.Y >= clipHeadY && p.Point.Y <= clipTailY).ToList();
                }
                else
                {
                    // 通常の直線AirSlide
                    bgSteps = new List<SlideStepElement>();
                    bgSteps.Add(new SlideStepElement
                    {
                        Point = new PointF((UnitLaneWidth + BorderThickness) * airSlide.StartLaneIndex,
                                           GetYPositionFromTick(airSlide.StartTick)),
                        Width = (UnitLaneWidth + BorderThickness) * airSlide.StartWidth - BorderThickness
                    });
                    bgSteps.AddRange(allNotes.Select(n => new SlideStepElement
                    {
                        Point = new PointF((UnitLaneWidth + BorderThickness) * n.LaneIndex,
                                           GetYPositionFromTick(n.Tick)),
                        Width = (UnitLaneWidth + BorderThickness) * n.Width - BorderThickness
                    }));
                }

                if (!bgSteps.Any()) continue;
                dc.DrawAirSlideBackground(bgSteps);

                // ラインを描画（ベジェ有りの場合は補間点を使用）
                // AIR-ACTIONのガイド線と同じスタイル（AirHoldLineColor）を使用
                Color airSlideLineColor = ColorProfile.AirHoldLineColor;
                if (airSlide.LaneColor != Color.Empty)
                    airSlideLineColor = airSlide.LaneColor;
                var lineSteps = bgSteps.OrderBy(p => p.Point.Y).ToList();
                for (int i = 0; i < lineSteps.Count - 1; i++)
                {
                    var from = lineSteps[i];
                    var to = lineSteps[i + 1];
                    float x1 = from.Point.X + from.Width / 2f;
                    float y1 = from.Point.Y;
                    float x2 = to.Point.X + to.Width / 2f;
                    float y2 = to.Point.Y;
                    dc.DrawAirSlide(x1, y1, x2, y2, ShortNoteHeight, airSlideLineColor);
                }

                // 中継点を描画（三態: 不可視→白色外枠, 制御点→青緑色, 可視→紫色）
                foreach (var airSlideNote in allNotes.Where(p => p.Tick >= HeadTick && p.Tick <= tailTick))
                {
                    RectangleF rect = GetRectFromNotePosition(airSlideNote.Tick, airSlideNote.LaneIndex, airSlideNote.Width);
                    if (!airSlideNote.Visible)
                        dc.DrawAirSlideNoteInvisible(rect);
                    else if (airSlideNote.IsCurve)
                        dc.DrawAirSlideCurve(rect);
                    else
                        dc.DrawAirAction(rect.Expand(-ShortNoteHeight * 0.28f));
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
            }

            pe.Graphics.Transform = prevMatrix;
            DrawAirSlideHeightHint(pe.Graphics);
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
        private RectangleF GetRectFromNotePosition(IAirable note)
        {
            RectangleF rect = GetRectFromNotePosition(note.Tick, note.LaneIndex, note.Width);
            if (note is ExTap) rect.Offset(-(UnitLaneWidth + BorderThickness) / 2f, 0);
            return rect;
        }

        private RectangleF GetClickableRectFromNotePosition(IAirable note)
        {
            return GetRectFromNotePosition(note).Expand(1, 3);
        }

        private bool IsAirSlideSegmentHit(int fromTick, int fromLaneIndex, int fromWidth,
            int toTick, int toLaneIndex, int toWidth, PointF position)
        {
            float laneStep = UnitLaneWidth + BorderThickness;
            using (var path = NoteGraphics.GetSlideBackgroundPath(
                laneStep * fromWidth - BorderThickness,
                laneStep * toWidth - BorderThickness,
                laneStep * fromLaneIndex,
                GetYPositionFromTick(fromTick),
                laneStep * toLaneIndex,
                GetYPositionFromTick(toTick)))
            {
                return path.PathPoints.ContainsPoint(position);
            }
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

        /// <summary>chip / long 可以绑定的宿主：Slide（曲线除外）、PATTERN、Line。</summary>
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

        public Core.NoteCollection GetSelectedNotes()
        {
            int minTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? SelectedRange.Duration : 0);
            int maxTick = SelectedRange.StartTick + (SelectedRange.Duration < 0 ? 0 : SelectedRange.Duration);
            int startLaneIndex = SelectedRange.StartLaneIndex;
            int endLaneIndex = SelectedRange.StartLaneIndex + SelectedRange.SelectedLanesCount;

            var c = new Core.NoteCollection();

            bool contained(IAirable p) => p.Tick >= minTick && p.Tick <= maxTick & p.LaneIndex >= startLaneIndex && p.LaneIndex + p.Width <= endLaneIndex;
            c.Taps.AddRange(Notes.Taps.Where(p => contained(p)));
            c.ExTaps.AddRange(Notes.ExTaps.Where(p => contained(p)));
            c.Flicks.AddRange(Notes.Flicks.Where(p => contained(p)));
            c.Damages.AddRange(Notes.Damages.Where(p => contained(p)));
            c.Holds.AddRange(Notes.Holds.Where(p => p.StartTick >= minTick && p.StartTick + p.Duration <= maxTick && p.LaneIndex >= startLaneIndex && p.LaneIndex + p.Width <= endLaneIndex));
            c.Slides.AddRange(Notes.Slides.Where(p => p.StartTick >= minTick && p.StartTick + p.GetDuration() <= maxTick && p.StartLaneIndex >= startLaneIndex && p.StartLaneIndex + p.StartWidth <= endLaneIndex && p.StepNotes.All(r => r.LaneIndex >= startLaneIndex && r.LaneIndex + r.Width <= endLaneIndex)));
            c.Slas.AddRange(Notes.Slas.Where(p => p.StartTick >= minTick && p.EndTick <= maxTick && p.LaneIndex >= startLaneIndex && p.LaneIndex + p.Width <= endLaneIndex));

            var airables = c.GetShortNotes().Cast<IAirable>()
                .Concat(c.Holds.Select(p => p.EndNote))
                .Concat(c.Slides.SelectMany(p => p.StepNotes))
                .ToList();
            c.Airs.AddRange(airables.SelectMany(p => Notes.GetReferencedAir(p)));
            // AIR-ACTIONはとりあえず全コピー
            c.AirActions.AddRange(airables.SelectMany(p => Notes.GetReferencedAirAction(p)));

            // AIR-SLIDEは親ノートが選択範囲に含まれている場合のみ選択されたものとして扱います。
            // 親ノートを含む自己完結した選択にすることで、貼り付け/API書き戻し時に
            // 保存済み起点から同じ親ノートへ一意に再束縛できます。
            var selectedAirables = new HashSet<IAirable>(airables
                .Concat(c.Holds.Select(p => p.StartNote))
                .Concat(c.Slides.Select(p => p.StartNote)));
            c.AirSlides.AddRange(Notes.AirSlides.Where(p => p.StartTick >= minTick && p.EndTick <= maxTick
                && p.StartLaneIndex >= startLaneIndex && p.StartLaneIndex + p.StartWidth <= endLaneIndex
                && p.AirSlideNotes.All(r => r.LaneIndex >= startLaneIndex && r.LaneIndex + r.Width <= endLaneIndex)
                && (p.ParentNote == null || selectedAirables.Contains(p.ParentNote))));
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

        public void CopySelectedNotes()
        {
            var hand = CurrentHand;
            if (hand == HandKind.Object)
            {
                CopySelectedObjects();
                return;
            }

            var notes = GetSelectedNotesForHand(hand);
            // 复制轨道时，绑定在被复制轨道（HOLD / SLIDE / LINE）上的 CHIP / LONG 一并复制
            var hosts = new HashSet<ILineHost>(notes.Slides.Cast<ILineHost>().Concat(notes.Holds).Concat(notes.Lines));
            if (hand == HandKind.Track)
            {
                var copied = new HashSet<LineBoundNote>(notes.LineChips.Cast<LineBoundNote>().Concat(notes.LineLongs));
                notes.LineChips.AddRange(Notes.LineChips.Where(p => hosts.Contains(p.Host) && !copied.Contains(p)));
                notes.LineLongs.AddRange(Notes.LineLongs.Where(p => hosts.Contains(p.Host) && !copied.Contains(p)));
            }
            // 宿主不在复制范围内的绑定音符无法单独粘贴
            notes.LineChips.RemoveAll(p => !hosts.Contains(p.Host));
            notes.LineLongs.RemoveAll(p => !hosts.Contains(p.Host));
            var data = new SelectionData(SelectedRange.StartTick + Math.Min(SelectedRange.Duration, 0), UnitBeatTick, notes);
            Clipboard.SetDataObject(data, true);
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
        /// 选中范围内、与手上种类对应的音符。
        /// 物件：BELL / FLICK / CHIP / LONG；轨道：HOLD(含段落) / SLIDE / LINE；None（手上不明确）：原版（不含 LINE）。
        /// 轨道上绑定的 CHIP / LONG 不在这里加入（剪切/删除时只删轨道，由宿主删除一并移走），复制时另行补上。
        /// </summary>
        private Core.NoteCollection GetSelectedNotesForHand(HandKind hand)
        {
            var selected = GetSelectedNotes();
            if (hand == HandKind.None) return selected;

            var res = new Core.NoteCollection();
            if (hand == HandKind.Object)
            {
                res.ExTaps.AddRange(selected.ExTaps);
                res.Flicks.AddRange(selected.Flicks);
                res.LineChips.AddRange(selected.LineChips);
                res.LineLongs.AddRange(selected.LineLongs);
            }
            else
            {
                res.Holds.AddRange(selected.Holds);
                res.Slides.AddRange(selected.Slides);
                res.Lines.AddRange(GetSelectedLines());
            }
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

        /// <summary>只留下轨道（HOLD / SLIDE / LINE）以及绑定在这些轨道上的 CHIP / LONG。</summary>
        private static void KeepTracksOnly(Core.NoteCollection notes)
        {
            notes.Taps.Clear();
            notes.ExTaps.Clear();
            notes.Flicks.Clear();
            notes.Damages.Clear();
            notes.Airs.Clear();
            notes.AirActions.Clear();
            notes.AirSlides.Clear();
            notes.Crushes.Clear();
            notes.Slas.Clear();
            // 绑定音符跟随宿主；宿主不在粘贴数据里时丢弃
            var hosts = new HashSet<ILineHost>(notes.Slides.Cast<ILineHost>().Concat(notes.Holds).Concat(notes.Lines));
            notes.LineChips.RemoveAll(p => !hosts.Contains(p.Host));
            notes.LineLongs.RemoveAll(p => !hosts.Contains(p.Host));
        }

        /// <summary>
        /// 只留下不依赖轨道的物件（BELL / FLICK）。
        /// 经过剪贴板序列化的 CHIP / LONG 的宿主是副本而不是谱面上的轨道，无法保证“同一条轨道还在”，因此丢弃。
        /// </summary>
        private static void KeepFreeObjectsOnly(Core.NoteCollection notes)
        {
            notes.Taps.Clear();
            notes.Damages.Clear();
            notes.Holds.Clear();
            notes.Slides.Clear();
            notes.Lines.Clear();
            notes.Airs.Clear();
            notes.AirActions.Clear();
            notes.AirSlides.Clear();
            notes.Crushes.Clear();
            notes.Slas.Clear();
            notes.LineChips.Clear();
            notes.LineLongs.Clear();
        }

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
        /// 物件的剪贴板（进程内）。CHIP / LONG 保留对宿主轨道本身的引用，粘贴时要求同一条轨道仍在谱面上。
        /// 系统剪贴板里只放一个令牌，用来判断这份数据是否仍是最近一次复制的内容。
        /// </summary>
        private sealed class ObjectClipboardData
        {
            public string Token { get; } = Guid.NewGuid().ToString();
            public int StartTick { get; set; }
            public List<BoundObjectEntry> Bound { get; } = new List<BoundObjectEntry>();
            public List<TappableBase> Free { get; } = new List<TappableBase>();
        }

        private sealed class BoundObjectEntry
        {
            public ILineHost Host;
            public LineKind Color;
            public int Ordinal;
            public int StartTick;
            public int EndTick;
            public bool IsLong;
        }

        private ObjectClipboardData objectClipboard;

        private static TappableBase CloneFreeObject(TappableBase note)
        {
            TappableBase clone;
            if (note is Flick flick) clone = new Flick() { Direction = flick.Direction };
            else clone = new ExTap() { ExTapType = ((ExTap)note).ExTapType };
            clone.Tick = note.Tick;
            clone.SetPosition(note.LaneIndex, note.Width);
            return clone;
        }

        private void CopySelectedObjects()
        {
            var notes = GetSelectedNotesForHand(HandKind.Object);
            var data = new ObjectClipboardData() { StartTick = SelectedRange.StartTick + Math.Min(SelectedRange.Duration, 0) };
            foreach (var chip in notes.LineChips)
                data.Bound.Add(new BoundObjectEntry() { Host = chip.Host, Color = chip.Color, Ordinal = chip.Ordinal, StartTick = chip.Tick, EndTick = chip.Tick });
            foreach (var lineLong in notes.LineLongs)
                data.Bound.Add(new BoundObjectEntry() { Host = lineLong.Host, Color = lineLong.Color, Ordinal = lineLong.Ordinal, StartTick = lineLong.StartTick, EndTick = lineLong.EndTick, IsLong = true });
            foreach (var note in notes.ExTaps.Cast<TappableBase>().Concat(notes.Flicks))
                data.Free.Add(CloneFreeObject(note));

            objectClipboard = data;
            var dataObject = new DataObject();
            dataObject.SetData(ObjectClipboardFormat, data.Token);
            Clipboard.SetDataObject(dataObject, true);
        }

        /// <summary>
        /// 粘贴物件。CHIP / LONG 粘到原来的轨道上（时间平移），轨道已被删除或不覆盖目标时间的跳过。
        /// flip 时红↔蓝、左墙↔右墙换线，BELL / FLICK 左右镜像。
        /// </summary>
        private IOperation PasteObjects(bool flip)
        {
            var obj = Clipboard.GetDataObject();
            if (obj == null) return null;

            // 系统剪贴板里是普通的复制数据：只取 BELL / FLICK
            if (!obj.GetDataPresent(ObjectClipboardFormat))
            {
                if (!obj.GetDataPresent(typeof(SelectionData))) return null;
                return PasteNotes(p =>
                {
                    KeepFreeObjectsOnly(p.SelectedNotes);
                    if (flip) FlipNotes(p.SelectedNotes);
                });
            }

            var data = objectClipboard;
            if (data == null || data.Token != obj.GetData(ObjectClipboardFormat) as string) return null;

            int offset = CurrentTick - data.StartTick;
            var liveHosts = new HashSet<ILineHost>(Notes.Slides.Cast<ILineHost>().Concat(Notes.Holds).Concat(Notes.Lines));
            var ops = new List<IOperation>();
            int skipped = 0;

            foreach (var entry in data.Bound)
            {
                int startTick = entry.StartTick + offset;
                int endTick = entry.EndTick + offset;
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
                if (entry.IsLong) ops.Add(new InsertLineLongOperation(Notes, new LineLong(entry.Host, color, ordinal, startTick, endTick)));
                else ops.Add(new InsertLineChipOperation(Notes, new LineChip(entry.Host, color, ordinal, startTick)));
            }

            foreach (var free in data.Free)
            {
                int tick = free.Tick + offset;
                if (tick < 0)
                {
                    skipped++;
                    continue;
                }
                var note = CloneFreeObject(free);
                note.Tick = tick;
                if (flip)
                {
                    note.LaneIndex = Constants.LanesCount - note.LaneIndex - note.Width;
                    (note as Flick)?.FlipDirection();
                }
                if (note is Flick flick) ops.Add(new InsertFlickOperation(Notes, flick));
                else ops.Add(new InsertExTapOperation(Notes, (ExTap)note));
            }

            if (skipped > 0)
            {
                MessageBox.Show(this, string.Format("有 {0} 个物件粘贴失败：对应轨道不存在或不覆盖粘贴后的时间。\n（需要粘贴全轨道时，请手持轨道进行复制。）", skipped),
                    "粘贴物件", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            if (ops.Count == 0) return null;
            var composite = new CompositeOperation("粘贴物件", ops);
            composite.Redo();
            return composite;
        }

        /// <summary>
        /// 物件镜像：轨道不动，CHIP / LONG 红↔蓝、左墙↔右墙换线（同色多条时序号反转，即几何镜像），
        /// BELL / FLICK 左右镜像。换线后不在线上的物件保持不变。
        /// </summary>
        private IOperation MirrorObjects(Core.NoteCollection notes)
        {
            var ops = new List<IOperation>();

            foreach (var note in notes.LineChips.Cast<LineBoundNote>().Concat(notes.LineLongs))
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
                ops.Add(new ChangeLineBoundNoteOperation(note, before, note.CaptureState(), "镜像物件"));
            }

            foreach (var note in notes.ExTaps.Cast<TappableBase>().Concat(notes.Flicks))
            {
                var before = new MoveShortNoteOperation.NotePosition(note.Tick, note.LaneIndex);
                note.LaneIndex = Constants.LanesCount - note.LaneIndex - note.Width;
                ops.Add(new MoveShortNoteOperation(note, before, new MoveShortNoteOperation.NotePosition(note.Tick, note.LaneIndex)));
                if (note is Flick flick)
                {
                    flick.FlipDirection();
                    ops.Add(new FlipFlickDirectionOperation(flick));
                }
            }

            return ops.Count == 0 ? null : new CompositeOperation("镜像物件", ops);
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

            // Line は「手上が轨道」の时のみ复制される
            foreach (var line in data.SelectedNotes.Lines)
            {
                line.StartTick = Math.Max(0, line.StartTick - originTick + CurrentTick);
            }

            foreach (var airSlide in data.SelectedNotes.AirSlides)
            {
                if (airSlide.ParentNote != null)
                {
                    // 有父音符：保留 parentNote 引用，getter 自动跟随已偏移的父音符
                    // 不调用 DetachParent()，否则会固化偏移前的旧值
                }
                else
                {
                    // 无父音符（已脱绑）：直接偏移 local startTick
                    airSlide.StartTick = airSlide.StartTick - originTick + CurrentTick;
                }
                // 偏移所有中继点的 tick（绝对坐标）
                foreach (var note in airSlide.AirSlideNotes)
                {
                    note.Tick = note.Tick - originTick + CurrentTick;
                }
            }

            foreach (var airAction in data.SelectedNotes.AirActions)
            {
                // AIR-ACTIONの親ノート復元できないんやった……クソ設計だわ……
                var notes = airAction.ActionNotes.Select(p => new AirAction.ActionNote(airAction) { Offset = p.Offset }).ToList();
                airAction.ActionNotes.Clear();
                airAction.ActionNotes.AddRange(notes);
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

            var op = data.SelectedNotes.Taps.Select(p => new InsertTapOperation(Notes, p)).Cast<IOperation>()
                .Concat(data.SelectedNotes.ExTaps.Select(p => new InsertExTapOperation(Notes, p)))
                .Concat(data.SelectedNotes.Flicks.Select(p => new InsertFlickOperation(Notes, p)))
                .Concat(data.SelectedNotes.Damages.Select(p => new InsertDamageOperation(Notes, p)))
                .Concat(data.SelectedNotes.Holds.Select(p => new InsertHoldOperation(Notes, p)))
                .Concat(data.SelectedNotes.Slides.Select(p => new InsertSlideOperation(Notes, p)))
                .Concat(data.SelectedNotes.Airs.Select(p => new InsertAirOperation(Notes, p)))
                .Concat(data.SelectedNotes.AirActions.Select(p => new InsertAirActionOperation(Notes, p)))
                .Concat(data.SelectedNotes.AirSlides.Select(p => new InsertAirSlideOperation(Notes, p)))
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
        /// 差し替えるAIR-SLIDEの親ノートを、実際に譜面に残る/挿入されるノートへ解決します。
        /// JSON往復後のAIR-SLIDEは親ノートを持たず保存済み起点だけを持つため、tick/lane/width が一致する実ノートへ
        /// 再束縛し、特定できない場合は <see cref="AirSlide.DetachParent"/> で起点をローカルに固化します
        /// （C2S書き出し時に一致する親ノートへ自動的に再束縛されます）。
        /// </summary>
        private void ResolveReplacementAirSlideParents(Core.NoteCollection removed, Core.NoteCollection replacement)
        {
            if (replacement.AirSlides.Count == 0) return;

            // 操作後に譜面に存在するノート = 既存 - 削除される選択範囲 + 挿入される差し替え
            var surviving = new HashSet<IAirable>(Notes.GetAirables());
            surviving.ExceptWith(removed.GetAirables());
            surviving.UnionWith(replacement.GetAirables());

            foreach (var airSlide in replacement.AirSlides)
            {
                if (surviving.Contains(airSlide.ParentNote)) continue;
                if (!airSlide.TryRebindParent(surviving)) airSlide.DetachParent();
            }
        }

        public void ReplaceSelectedNotes(Core.NoteCollection replacement)
        {
            if (replacement == null) throw new ArgumentNullException(nameof(replacement));

            var selected = GetSelectedNotes();
            ResolveReplacementAirSlideParents(selected, replacement);
            foreach (var airSlide in replacement.AirSlides)
                airSlide.NormalizeGeometry();
            var operations = selected.Airs.Select(p => new RemoveAirOperation(Notes, p)).Cast<IOperation>()
                .Concat(selected.AirActions.Select(p => new RemoveAirActionOperation(Notes, p)))
                .Concat(selected.AirSlides.Select(p => new RemoveAirSlideOperation(Notes, p)))
                .Concat(selected.Taps.Select(p => new RemoveTapOperation(Notes, p)))
                .Concat(selected.ExTaps.Select(p => new RemoveExTapOperation(Notes, p)))
                .Concat(selected.Flicks.Select(p => new RemoveFlickOperation(Notes, p)))
                .Concat(selected.Damages.Select(p => new RemoveDamageOperation(Notes, p)))
                .Concat(selected.Holds.Select(p => new RemoveHoldOperation(Notes, p)))
                .Concat(selected.Slides.Select(p => new RemoveSlideOperation(Notes, p)))
                .Concat(selected.Crushes.Select(p => new RemoveCrushOperation(Notes, p)))
                .Concat(selected.Slas.Select(p => new RemoveSlaNoteOperation(Notes, p)))
                .Concat(replacement.Taps.Select(p => new InsertTapOperation(Notes, p)))
                .Concat(replacement.ExTaps.Select(p => new InsertExTapOperation(Notes, p)))
                .Concat(replacement.Flicks.Select(p => new InsertFlickOperation(Notes, p)))
                .Concat(replacement.Damages.Select(p => new InsertDamageOperation(Notes, p)))
                .Concat(replacement.Holds.Select(p => new InsertHoldOperation(Notes, p)))
                .Concat(replacement.Slides.Select(p => new InsertSlideOperation(Notes, p)))
                .Concat(replacement.Crushes.Select(p => new InsertCrushOperation(Notes, p)))
                .Concat(replacement.Slas.Select(p => new InsertSlaNoteOperation(Notes, p)))
                .Concat(replacement.Airs.Select(p => new InsertAirOperation(Notes, p)))
                .Concat(replacement.AirActions.Select(p => new InsertAirActionOperation(Notes, p)))
                .Concat(replacement.AirSlides.Select(p => new InsertAirSlideOperation(Notes, p)))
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

            // 计算片段最早起始 tick（不含由其父音符决定的 Air 等）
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
            foreach (var asl in fragment.AirSlides)
                if (asl.ParentNote == null) Min(asl.RawStartTick);
            if (origin == int.MaxValue) origin = 0;

            int offset = CurrentTick - origin;

            foreach (var n in fragment.GetShortNotes()) n.Tick += offset;
            foreach (var h in fragment.Holds) h.StartTick += offset;
            foreach (var s in fragment.Slides) s.StartTick += offset;
            foreach (var sla in fragment.Slas) sla.StartTick += offset;
            foreach (var asl in fragment.AirSlides)
            {
                // 有父音符时由其父音符驱动；此处父音符也在片段中被平移。
                if (asl.ParentNote == null) asl.StartTick = asl.RawStartTick + offset;
                foreach (var note in asl.AirSlideNotes) note.Tick += offset;
            }
            // Air / AirAction 的坐标由其父音符决定，父音符在上述循环/上级集合已被平移到 CurrentTick，
            // 无需（也无法）单独平移 Air 自身。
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
            foreach (var asl in fragment.AirSlides.Where(p => p.ParentNote == null))
                asl.DetachParent();

            var ops = fragment.Taps.Select(p => new InsertTapOperation(Notes, p)).Cast<IOperation>()
                .Concat(fragment.ExTaps.Select(p => new InsertExTapOperation(Notes, p)))
                .Concat(fragment.Flicks.Select(p => new InsertFlickOperation(Notes, p)))
                .Concat(fragment.Damages.Select(p => new InsertDamageOperation(Notes, p)))
                .Concat(fragment.Holds.Select(p => new InsertHoldOperation(Notes, p)))
                .Concat(fragment.Slides.Select(p => new InsertSlideOperation(Notes, p)))
                .Concat(fragment.Slas.Select(p => new InsertSlaNoteOperation(Notes, p)))
                .Concat(fragment.Crushes.Select(p => new InsertCrushOperation(Notes, p)))
                .Concat(fragment.Airs.Select(p => new InsertAirOperation(Notes, p)))
                .Concat(fragment.AirActions.Select(p => new InsertAirActionOperation(Notes, p)))
                .Concat(fragment.AirSlides.Select(p => new InsertAirSlideOperation(Notes, p)))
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
            foreach (var h in fragment.Holds) Max(h.StartTick + h.Duration);
            foreach (var s in fragment.Slides) Max(s.StartTick + s.GetDuration());
            foreach (var sla in fragment.Slas) Max(sla.EndTick);
            foreach (var cs in fragment.Crushes) Max(cs.EndTick);
            foreach (var asl in fragment.AirSlides) Max(asl.EndTick);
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

        public void RemoveSelectedNotes()
        {
            RemoveNotes(GetSelectedNotes());
        }

        private void RemoveNotes(Core.NoteCollection selected)
        {
            var airs = selected.Airs.ToList().Select(p =>
            {
                Notes.Remove(p);
                return new RemoveAirOperation(Notes, p);
            });
            var airActions = selected.AirActions.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveAirActionOperation(Notes, p);
            }).ToList();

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

            var airSlides = selected.AirSlides.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveAirSlideOperation(Notes, p);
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

            // Line は「手上が轨道」の剪切でのみ含まれる
            var lines = selected.Lines.Select(p =>
            {
                Notes.Remove(p);
                return new RemoveLineOperation(Notes, p);
            });

            var opList = lineChips.Cast<IOperation>().Concat(lineLongs)
                .Concat(taps).Concat(extaps).Concat(flicks).Concat(damages)
                .Concat(holds).Concat(slides).Concat(lines).Concat(airSlides).Concat(crushes).Concat(slas)
                .Concat(airs).Concat(airActions)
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

            OperationManager.InvokeAndPush(new CompositeOperation("删除事件", bpmOp.Cast<IOperation>().Concat(speedOp).Concat(signatureOp).ToList()));
            Invalidate();
        }

        public void FlipSelectedNotes()
        {
            var hand = CurrentHand;
            var selected = GetSelectedNotesForHand(hand);
            // 物件：红↔蓝换线（轨道不动）；轨道/原版：几何镜像
            var op = hand == HandKind.Object ? MirrorObjects(selected) : FlipNotes(selected);
            if (op == null) return;
            OperationManager.Push(op);
            Invalidate();
        }

        /// <summary>
        /// 指定のコレクション内のノーツを反転してその操作を表す<see cref="IOperation"/>を返します。
        /// 反転するノーツがない場合はnullを返します。
        /// </summary>
        /// <param name="notes">反転対象となるノーツを含む<see cref="Core.NoteCollection"/></param>
        /// <returns>反転操作を表す<see cref="IOperation"/></returns>
        protected IOperation FlipNotes(Core.NoteCollection notes)
        {
            var dicShortNotes = notes.GetShortNotes().ToDictionary(q => q, q => new MoveShortNoteOperation.NotePosition(q.Tick, q.LaneIndex));
            var dicHolds = notes.Holds.ToDictionary(q => q, q => new MoveHoldOperation.NotePosition(q.StartTick, q.LaneIndex, q.Width));
            var dicSlides = notes.Slides;
            var dicAirSlides = notes.AirSlides;
            var crushes = notes.Crushes;
            var referenced = new NoteCollection(notes);
            var airs = notes.GetShortNotes().Cast<IAirable>()
                .Concat(notes.Holds.Select(p => p.EndNote))
                .Concat(notes.Slides.Select(p => p.StepNotes.OrderByDescending(q => q.TickOffset).First()))
                .SelectMany(p => referenced.GetReferencedAir(p));

            var opShortNotes = dicShortNotes.Select(p =>
            {
                p.Key.LaneIndex = Constants.LanesCount - p.Key.LaneIndex - p.Key.Width;
                var after = new MoveShortNoteOperation.NotePosition(p.Key.Tick, p.Key.LaneIndex);
                return new MoveShortNoteOperation(p.Key, p.Value, after);
            });

            var opHolds = dicHolds.Select(p =>
            {
                p.Key.LaneIndex = Constants.LanesCount - p.Key.LaneIndex - p.Key.Width;
                var after = new MoveHoldOperation.NotePosition(p.Key.StartTick, p.Key.LaneIndex, p.Key.Width);
                return new MoveHoldOperation(p.Key, p.Value, after);
            });

            var opSlides = dicSlides.Select(p =>
            {
                p.Flip();
                return new FlipSlideOperation(p);
            });

            var opAirSlides = dicAirSlides.Select(p =>
            {
                var operation = new FlipAirSlideOperation(p);
                operation.Redo();
                return operation;
            });

            var opCrushes = crushes.Select(p =>
            {
                p.Flip();
                return new FlipCrushOperation(p);
            });

            var opAirs = airs.Select(p =>
            {
                p.Flip();
                return new FlipAirHorizontalDirectionOperation(p);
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
                .Concat(opAirSlides)
                .Concat(opCrushes)
                .Concat(opAirs)
                .Concat(opFlicks)
                .Concat(opLines)
                .ToList();
            return opList.Count == 0 ? null : new CompositeOperation("翻转音符", opList);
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
            EndAirSlideHeightGesture();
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
            EndAirSlideHeightGesture();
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

            private Dictionary<IAirable, HashSet<Air>> AirDictionary { get; } = new Dictionary<IAirable, HashSet<Air>>();
            private Dictionary<IAirable, HashSet<AirAction>> AirActionDictionary { get; } = new Dictionary<IAirable, HashSet<AirAction>>();

            /// <summary>
            /// 删除宿主(Slide/HOLD/Line)时一并移走的绑定音符。宿主被加回(撤销)时恢复。
            /// </summary>
            private Dictionary<ILineHost, List<LineBoundNote>> BoundNoteStash { get; } = new Dictionary<ILineHost, List<LineBoundNote>>();

            public IReadOnlyCollection<Tap> Taps { get { return source.Taps; } }
            public IReadOnlyCollection<ExTap> ExTaps { get { return source.ExTaps; } }
            public IReadOnlyCollection<Hold> Holds { get { return source.Holds; } }
            public IReadOnlyCollection<Slide> Slides { get { return source.Slides; } }
            public IReadOnlyCollection<Air> Airs { get { return source.Airs; } }
            public IReadOnlyCollection<AirAction> AirActions { get { return source.AirActions; } }
            public IReadOnlyCollection<Flick> Flicks { get { return source.Flicks; } }
            public IReadOnlyCollection<Damage> Damages { get { return source.Damages; } }
            public IReadOnlyCollection<Crush> Crushes { get { return source.Crushes; } }
            public IReadOnlyCollection<AirSlide> AirSlides { get { return source.AirSlides; } }
            public IReadOnlyCollection<SlaNote> Slas { get { return source.Slas; } }
            public IReadOnlyCollection<Line> Lines { get { return source.Lines; } }
            public IReadOnlyCollection<LineChip> LineChips { get { return source.LineChips; } }
            public IReadOnlyCollection<LineLong> LineLongs { get { return source.LineLongs; } }

            public NoteCollection(Core.NoteCollection src)
            {
                Load(src);
            }

            public IEnumerable<IAirable> GetAirables()
            {
                return source.GetAirables();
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

            public void Add(Air note)
            {
                source.Airs.Add(note);
                if (!AirDictionary.ContainsKey(note.ParentNote))
                    AirDictionary.Add(note.ParentNote, new HashSet<Air>());
                AirDictionary[note.ParentNote].Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(AirAction note)
            {
                source.AirActions.Add(note);
                if (!AirActionDictionary.ContainsKey(note.ParentNote))
                    AirActionDictionary.Add(note.ParentNote, new HashSet<AirAction>());
                AirActionDictionary[note.ParentNote].Add(note);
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
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(Crush note)
            {
                source.Crushes.Add(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Add(AirSlide note)
            {
                source.AirSlides.Add(note);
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

            public void Remove(Air note)
            {
                source.Airs.Remove(note);
                AirDictionary[note.ParentNote].Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(AirAction note)
            {
                source.AirActions.Remove(note);
                AirActionDictionary[note.ParentNote].Remove(note);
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
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(Crush note)
            {
                source.Crushes.Remove(note);
                NoteChanged?.Invoke(this, EventArgs.Empty);
            }

            public void Remove(AirSlide note)
            {
                source.AirSlides.Remove(note);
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

            public IEnumerable<Air> GetReferencedAir(IAirable note)
            {
                if (!AirDictionary.ContainsKey(note)) return Enumerable.Empty<Air>();
                return AirDictionary[note];
            }

            public IEnumerable<AirAction> GetReferencedAirAction(IAirable note)
            {
                if (!AirActionDictionary.ContainsKey(note)) return Enumerable.Empty<AirAction>();
                return AirActionDictionary[note];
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
                foreach (var note in collection.Airs) Add(note);
                foreach (var note in collection.AirActions) Add(note);
                foreach (var note in collection.Flicks) Add(note);
                foreach (var note in collection.Damages) Add(note);
                foreach (var note in collection.Crushes) Add(note);
                foreach (var note in collection.AirSlides) Add(note);
                foreach (var note in collection.Slas) Add(note);
                foreach (var note in collection.Lines) Add(note);
                foreach (var note in collection.LineChips) Add(note);
                foreach (var note in collection.LineLongs) Add(note);
            }

            public void Clear()
            {
                source = new Core.NoteCollection();

                AirDictionary.Clear();
                AirActionDictionary.Clear();
                BoundNoteStash.Clear();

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

    /// <summary>手上（NewNoteType）的种类，决定复制/粘贴/镜像的作用对象。</summary>
    public enum HandKind
    {
        /// <summary>手上既不是物件也不是轨道：复制/粘贴/镜像按原版逻辑作用于范围内全部音符。</summary>
        None,
        /// <summary>物件：CHIP / LONG / BELL / FLICK。</summary>
        Object,
        /// <summary>轨道：HOLD(含段落) / SLIDE / LINE。</summary>
        Track
    }

    [Flags]
    public enum NoteType
    {
        Tap = 1,
        ExTap = 1 << 1,
        Hold = 1 << 2,
        Slide = 1 << 3,
        Air = 1 << 4,
        AirAction = 1 << 5,
        Flick = 1 << 6,
        Damage = 1 << 7,
        SlideCurve = 1 << 8,
        Crush = 1 << 9,
        AirSlide = 1 << 10,
        SlaNote = 1 << 11,
        SmartAir = 1 << 12,
        Line = 1 << 13,
        LineChip = 1 << 14,
        LineLong = 1 << 15
    }

    public struct AirDirection
    {
        public VerticalAirDirection VerticalDirection { get; }
        public HorizontalAirDirection HorizontalDirection { get; }

        public AirDirection(VerticalAirDirection verticalDirection, HorizontalAirDirection horizontaiDirection)
        {
            VerticalDirection = verticalDirection;
            HorizontalDirection = horizontaiDirection;
        }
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
                return SelectedNotes.GetShortNotes().Count() == 0 && SelectedNotes.Holds.Count == 0 && SelectedNotes.Slides.Count == 0 && SelectedNotes.Airs.Count == 0 && SelectedNotes.AirActions.Count == 0 && SelectedNotes.AirSlides.Count == 0 && SelectedNotes.Crushes.Count == 0 && SelectedNotes.Lines.Count == 0;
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
            res.Airs = collection.Airs.ToList();
            res.AirActions = collection.AirActions.ToList();
            res.Flicks = collection.Flicks.ToList();
            res.Damages = collection.Damages.ToList();
            res.Crushes = collection.Crushes.ToList();
            res.AirSlides = collection.AirSlides.ToList();
            res.Slas = collection.Slas.ToList();
            res.Lines = collection.Lines.ToList();
            res.LineChips = collection.LineChips.ToList();
            res.LineLongs = collection.LineLongs.ToList();
            return res;
        }
    }
}
