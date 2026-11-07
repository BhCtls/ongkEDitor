using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Notes
{
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class Hold : MovableLongNoteBase, IExSideHost
    {
        [Newtonsoft.Json.JsonProperty]
        private int laneIndex;
        [Newtonsoft.Json.JsonProperty]
        private int width = 1;
        [Newtonsoft.Json.JsonProperty]
        private int duration = 1;

        [Newtonsoft.Json.JsonProperty]
        private HoldVariant variant;

        [Newtonsoft.Json.JsonProperty]
        private StartTap startNote;
        [Newtonsoft.Json.JsonProperty]
        private EndTap endNote;

        [Newtonsoft.Json.JsonProperty]
        private List<ExSideSpan> exSideLeftRanges = new List<ExSideSpan>();
        [Newtonsoft.Json.JsonProperty]
        private List<ExSideSpan> exSideRightRanges = new List<ExSideSpan>();

        /// <summary>
        /// ノートの配置されるレーン番号を設定します。。
        /// </summary>
        public int LaneIndex
        {
            get { return laneIndex; }
            set
            {
                CheckPosition(value, Width);
                laneIndex = value;
            }
        }

        /// <summary>
        /// ノートのレーン幅を設定します。
        /// </summary>
        public int Width
        {
            get { return width; }
            set
            {
                CheckPosition(LaneIndex, value);
                width = value;
            }
        }

        /// <summary>
        /// ノートの長さを設定します。
        /// </summary>
        public int Duration
        {
            get { return duration; }
            set
            {
                if (duration == value) return;
                if (duration <= 0) throw new ArgumentOutOfRangeException("value", "value must be positive.");
                duration = value;
            }
        }

        protected void CheckPosition(int laneIndex, int width)
        {
            if (width < 1 || width > Constants.LaneExtCount)
                throw new ArgumentOutOfRangeException("width", "Invalid width.");
            if (laneIndex < Constants.LaneMin || laneIndex + width > Constants.LaneMaxExclusive)
                throw new ArgumentOutOfRangeException("laneIndex", "Invalid lane index.");
        }

        public void SetPosition(int laneIndex, int width)
        {
            CheckPosition(laneIndex, width);
            this.laneIndex = laneIndex;
            this.width = width;
        }

        /// <summary>
        /// 左右镜像（以游戏区 0〜LanesCount 的中心为轴）。段落的线布局左右对称，不需要改；
        /// 左右墙上的 exside 区间互换（绑在线上的音符由调用方换线）。
        /// </summary>
        public void Flip()
        {
            laneIndex = Constants.LanesCount - laneIndex - width;
            var left = exSideLeftRanges;
            exSideLeftRanges = exSideRightRanges;
            exSideRightRanges = left;
        }

        /// <summary>
        /// HOLD 的变体（N-key 段落指示）。Ongeki 检查时会被替换为场地与 Line。
        /// </summary>
        public HoldVariant Variant
        {
            get { return variant; }
            set { variant = Enum.IsDefined(typeof(HoldVariant), value) ? value : HoldVariant.Normal; }
        }

        public StartTap StartNote { get { return startNote; } }
        public EndTap EndNote { get { return endNote; } }

        public Hold()
        {
            startNote = new StartTap(this);
            endNote = new EndTap(this);
        }

        public override int GetDuration()
        {
            return Duration;
        }

        /// <summary>PATTERN(段落变体)的线。普通 HOLD 没有线。</summary>
        public bool TryGetLinePosition(LineKind kind, int ordinal, int tick, out float position)
        {
            position = 0;
            if (tick < StartTick || tick > StartTick + Duration) return false;
            return HoldVariants.TryGetLinePosition(this, kind, ordinal, out position);
        }

        public IEnumerable<int> GetLineBreakTicks()
        {
            return new[] { StartTick, StartTick + Duration };
        }

        public IEnumerable<int> GetExSideSegmentTicks()
        {
            return GetLineBreakTicks();
        }

        /// <summary>
        /// 指定墙(LeftSide/RightSide)上标记为 exside 的区间（绝对 tick）。
        /// Pattern 只有起点/终点两个节点，因此只可能有一整段（整个 HOLD 长度）。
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

        /// <summary>旧格式的 exside 区间是绝对 tick，读入后换算成相对起点的偏移。</summary>
        [System.Runtime.Serialization.OnDeserialized]
        private void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
        {
            foreach (var span in exSideLeftRanges.Concat(exSideRightRanges)) span.ResolveLegacy(StartTick);
        }

        [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
        public abstract class TapBase : LongNoteTapBase
        {
            protected Hold parent;

            public override int LaneIndex { get { return parent.LaneIndex; } }

            public override int Width { get { return parent.Width; } }

            public TapBase(Hold parent)
            {
                this.parent = parent;
            }
        }

        public class StartTap : TapBase
        {
            public override int Tick { get { return parent.StartTick; } }

            public override bool IsTap { get { return true; } }

            public StartTap(Hold parent) : base(parent)
            {
            }
        }

        public class EndTap : TapBase
        {
            public override bool IsTap { get { return false; } }

            public override int Tick { get { return parent.StartTick + parent.Duration; } }

            public EndTap(Hold parent) : base(parent)
            {
            }
        }
    }
}
