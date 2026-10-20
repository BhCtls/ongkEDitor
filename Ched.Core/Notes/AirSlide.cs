using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ched.Core;

namespace Ched.Core.Notes
{
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class AirSlide : ColorfulLongNoteBase, ILongNote
    {
        // AirSlide 与 Air / AirAction 一致，持久化对母音符 (IAirable) 的引用。
        // 这样保存→重新打开后绑定仍精确存在（包括多个 IAirable 在同一位置重合的谱面），
        // 复制粘贴时剪贴板里维持 $ref，也让移动/翻转时母音符能被跟随。
        // 若读入的引用指向不在乐谱中的对象（历史文件/选区局部数据遗留的幽灵），
        // 由 NoteCollection.ResolveAirSlideParents 的位置兜底逻辑重新按起点定位或固化本地起点处理。
        [Newtonsoft.Json.JsonProperty]
        private IAirable parentNote;
        [Newtonsoft.Json.JsonProperty]
        private float startHeight = 5.0f;
        [Newtonsoft.Json.JsonProperty]
        private List<AirSlideNote> airSlideNotes = new List<AirSlideNote>();
        [Newtonsoft.Json.JsonProperty]
        private int startTick;
        [Newtonsoft.Json.JsonProperty]
        private int startLaneIndex;
        [Newtonsoft.Json.JsonProperty]
        private int startWidth = 1;
        [Newtonsoft.Json.JsonProperty]
        private bool isFitCurve;

        public IAirable ParentNote
        {
            get { return parentNote; }
        }

        /// <summary>
        /// 起点が親ノートによって決定されるかどうかを取得します。
        /// true の場合、StartTick/StartLaneIndex/StartWidth の setter に書き込んだ値は
        /// 親ノートが外れるまで表示に反映されません。位置を実際に変更するには
        /// <see cref="SetStartPosition(int, int)"/> を使用してください。
        /// </summary>
        public bool IsStartBound
        {
            get { return parentNote != null; }
        }

        /// <summary>
        /// 親ノートに束縛されている場合はその位置を、そうでない場合はローカル値を返します。
        /// setter はローカルのフォールバック値のみを書き換えます（親ノートは変更しません）。
        /// </summary>
        public int StartTick
        {
            get
            {
                if (parentNote != null) return parentNote.Tick;
                return startTick;
            }
            set { startTick = value; }
        }

        /// <summary>
        /// デシリアライズ用に生のstartTickを取得します。
        /// </summary>
        public int RawStartTick
        {
            get { return startTick; }
        }

        /// <summary>
        /// 親ノートの有無に関わらず、ローカルに固化された startLaneIndex を取得します。
        /// 検証用（親ノートの正当な位置に隠されてしまう不正値を検出するため）。
        /// </summary>
        public int RawStartLaneIndex
        {
            get { return startLaneIndex; }
        }

        /// <summary>
        /// 親ノートの有無に関わらず、ローカルに固化された startWidth を取得します。
        /// </summary>
        public int RawStartWidth
        {
            get { return startWidth; }
        }

        /// <inheritdoc cref="StartTick"/>
        public int StartLaneIndex
        {
            get
            {
                if (parentNote != null) return parentNote.LaneIndex;
                return startLaneIndex;
            }
            set { startLaneIndex = value; }
        }

        /// <inheritdoc cref="StartTick"/>
        public int StartWidth
        {
            get
            {
                if (parentNote != null) return parentNote.Width;
                return startWidth;
            }
            set { startWidth = value; }
        }

        /// <summary>
        /// 获取或设置是否启用 Catmull-Rom 样条插值（与 Slide.IsFitCurve 对应）。
        /// 为 true 时使用通过所有锚点的 Catmull-Rom 样条进行插值。
        /// </summary>
        public bool IsFitCurve
        {
            get { return isFitCurve; }
            set { isFitCurve = value; }
        }

        /// <summary>
        /// 翻转此 AirSlide。
        /// 反转所有中继点的 LaneIndex（相对于起始位置）。
        /// </summary>
        public void Flip()
        {
            startLaneIndex = Constants.LanesCount - StartLaneIndex - StartWidth;
            foreach (var note in airSlideNotes)
            {
                note.LaneIndex = Constants.LanesCount - note.LaneIndex - note.Width;
            }
        }

        /// <summary>
        /// 切断与父 note 的绑定，将父 note 的当前值固化到本地字段。
        /// 复制粘贴/镜像翻转后调用，避免 AirSlide 依赖旧的 parentNote。
        /// </summary>
        public void DetachParent()
        {
            if (parentNote != null)
            {
                startTick = parentNote.Tick;
                startLaneIndex = parentNote.LaneIndex;
                startWidth = parentNote.Width;
                parentNote = null;
            }
        }

        /// <summary>
        /// 重新绑定父音符。将本地固化的 startTick/startLaneIndex/startWidth 清空，改为引用新的父音符。
        /// </summary>
        /// <param name="newParent">要绑定到的父音符。</param>
        public void RebindParent(IAirable newParent)
        {
            if (newParent == null) throw new ArgumentNullException("newParent");
            parentNote = newParent;
            // 清空本地固化值，使 StartTick/StartLaneIndex/StartWidth 从父音符获取
            startTick = newParent.Tick;
            startLaneIndex = newParent.LaneIndex;
            startWidth = newParent.Width;
        }

        /// <summary>
        /// 候補の中から現在の起点位置 (tick, lane, width) に一致する親ノートを一意に特定して再束縛します。
        /// 一致が 0 件または複数件の場合は何も変更せず false を返します。
        /// シリアライズ往復で親ノートの参照が失われた（譜面に存在しない複製を指している）AirSlide の
        /// 修復に使用します。呼び出し側は false のときの方針（<see cref="DetachParent"/> か破棄か）を決めてください。
        /// </summary>
        public bool TryRebindParent(IEnumerable<IAirable> candidates)
        {
            if (candidates == null) throw new ArgumentNullException("candidates");
            int tick = StartTick;
            int lane = StartLaneIndex;
            int width = StartWidth;
            var matched = candidates
                .Where(p => p != null && p.Tick == tick && p.LaneIndex == lane && p.Width == width)
                .Take(2)
                .ToList();
            if (matched.Count != 1) return false;
            RebindParent(matched[0]);
            return true;
        }

        /// <summary>
        /// 起点の位置と幅をアトミックに設定します。
        /// 親ノートに束縛されている場合は先に <see cref="DetachParent"/> して起点を独立させます
        /// （C2S 書き出し時に tick/lane/width の一致する親ノートへ自動的に再束縛されます）。
        /// </summary>
        /// <param name="laneIndex">起点のレーン番号。</param>
        /// <param name="width">起点のレーン幅。</param>
        /// <exception cref="ArgumentOutOfRangeException">位置または幅が範囲外の場合。</exception>
        public void SetStartPosition(int laneIndex, int width)
        {
            CheckPosition(laneIndex, width);
            DetachParent();
            startLaneIndex = laneIndex;
            startWidth = width;
        }

        /// <summary>
        /// レーン位置と幅が編集可能範囲に収まっているか検証します。
        /// </summary>
        private static void CheckPosition(int laneIndex, int width)
        {
            if (width < 1 || width > Constants.LaneExtCount)
                throw new ArgumentOutOfRangeException("width", "Invalid width.");
            if (laneIndex < Constants.LaneMin || laneIndex + width > Constants.LaneMaxExclusive)
                throw new ArgumentOutOfRangeException("laneIndex", "Invalid lane index.");
        }

        /// <summary>
        /// ベイク結果の中継点を生成します。
        /// lane と width は個別の setter ではなく <see cref="TappableBase.SetPosition"/> でまとめて設定します
        /// （個別に代入すると中間状態が不正になり、描画スレッド上で例外が発生し得ます）。
        /// </summary>
        private static AirSlideNote CreateBakedNote(int tick, int laneIndex, int width, float height, bool visible)
        {
            var note = new AirSlideNote
            {
                Tick = tick,
                Height = height,
                Visible = visible,
                IsCurve = false
            };
            int clampedLane = ClampLaneIndex(laneIndex, width);
            note.SetPosition(clampedLane, ClampLaneWidth(clampedLane, width));
            return note;
        }

        public float StartHeight
        {
            get { return startHeight; }
            set { startHeight = value; }
        }

        public List<AirSlideNote> AirSlideNotes
        {
            get { return airSlideNotes; }
        }

        /// <summary>
        /// このAirSlideの最後の中継点のTickを取得します。
        /// </summary>
        public int EndTick
        {
            get
            {
                if (airSlideNotes.Count > 0)
                    return airSlideNotes.Max(n => n.Tick);
                return StartTick;
            }
        }

        /// <summary>
        /// シリアライズ用。
        /// </summary>
        public AirSlide()
        {
        }

        public AirSlide(IAirable parent)
        {
            parentNote = parent;
        }

        [System.Runtime.Serialization.OnSerializing]
        private void OnSerializing(System.Runtime.Serialization.StreamingContext context)
        {
            if (parentNote == null) return;
            startTick = parentNote.Tick;
            startLaneIndex = parentNote.LaneIndex;
            startWidth = parentNote.Width;
        }

        [System.Runtime.Serialization.OnDeserialized]
        private void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
        {
            SanitizeInPlace();
        }

        public int GetDuration()
        {
            if (airSlideNotes.Count == 0) return 0;
            return airSlideNotes.Max(p => p.Tick) - StartTick;
        }

        /// <summary>
        /// この AirSlide 全体の幾何的な整合性を検証します。
        /// 中継点は起点との相対関係を持たない絶対座標なので、
        /// 点ごとの範囲チェックだけでは「各点は合法だが全体は破綻している」状態を検出できません。
        /// 外部入力（ネットワーク API、インポート）を受け入れる境界で必ず呼び出してください。
        /// </summary>
        /// <exception cref="ArgumentException">幾何が不正な場合。</exception>
        public void ValidateGeometry()
        {
            // 親ノートに束縛されていると StartLaneIndex は親の正当な位置を返すため、
            // ローカルに固化された値も併せて検証する。
            ValidateStartPosition(RawStartLaneIndex, RawStartWidth, "AIR-SLIDE 起点（本地值）");
            ValidateStartPosition(StartLaneIndex, StartWidth, "AIR-SLIDE 起点");
            if (RawStartTick < 0) throw new ArgumentException("AIR-SLIDE 起点 tick 不能为负数。");
            if (StartTick < 0) throw new ArgumentException("AIR-SLIDE 起点 tick 不能为负数。");
            ValidateHeight(StartHeight, "AIR-SLIDE 起点");

            if (airSlideNotes.Count == 0)
                throw new ArgumentException("AIR-SLIDE 至少需要一个中继点。");

            var ticks = new HashSet<int>();
            foreach (var note in airSlideNotes)
            {
                ValidateStartPosition(note.LaneIndex, note.Width, "AIR-SLIDE 中继点");
                if (note.Tick <= StartTick)
                    throw new ArgumentException("AIR-SLIDE 中继点 tick 必须大于起点 tick。");
                if (!ticks.Add(note.Tick))
                    throw new ArgumentException("AIR-SLIDE 中继点 tick 不能重复。");
                ValidateHeight(note.Height, "AIR-SLIDE 中继点");
            }
        }

        private static void ValidateStartPosition(int laneIndex, int width, string name)
        {
            if (width < 1 || width > Constants.LaneExtCount)
                throw new ArgumentException(name + " width 超出范围。");
            if (laneIndex < Constants.LaneMin || laneIndex + width > Constants.LaneMaxExclusive)
                throw new ArgumentException(name + " laneIndex 超出范围。");
        }

        private static void ValidateHeight(float height, string name)
        {
            if (float.IsNaN(height) || float.IsInfinity(height))
                throw new ArgumentException(name + " height 必须是有限数值。");
            if (height < 0f)
                throw new ArgumentException(name + " height 不能为负数。");
        }

        /// <summary>
        /// 幾何を可能な範囲で修復します（例外を投げません）。
        /// 範囲外の lane/width をクランプし、起点以前・重複 tick の中継点を破棄し、tick 昇順に整列します。
        /// 「失敗させるより直したい」経路（インポート、貼り付け、ベイク前処理）で使用します。
        /// </summary>
        /// <returns>修正または破棄された中継点の数。</returns>
        public int NormalizeGeometry()
        {
            int changes = SanitizeInPlace();

            var ticks = new HashSet<int>();
            var kept = new List<AirSlideNote>();
            foreach (var note in airSlideNotes.OrderBy(p => p.Tick))
            {
                if (note.Tick <= StartTick || !ticks.Add(note.Tick))
                {
                    changes++;
                    continue;
                }

                kept.Add(note);
            }

            if (kept.Count != airSlideNotes.Count || !kept.SequenceEqual(airSlideNotes))
            {
                airSlideNotes.Clear();
                airSlideNotes.AddRange(kept);
            }

            return changes;
        }

        /// <summary>
        /// JSON から直接フィールドへ書き込まれた値を安全な範囲へクランプします。
        /// 読み込み時にデータを失わないよう、中継点の削除や並べ替えは行いません。
        /// </summary>
        private int SanitizeInPlace()
        {
            int changes = 0;

            if (airSlideNotes == null)
            {
                airSlideNotes = new List<AirSlideNote>();
                changes++;
            }

            int clampedLane = ClampLaneIndex(RawStartLaneIndex, RawStartWidth);
            int clampedWidth = ClampLaneWidth(clampedLane, RawStartWidth);
            if (clampedLane != RawStartLaneIndex || clampedWidth != RawStartWidth)
            {
                startLaneIndex = clampedLane;
                startWidth = clampedWidth;
                changes++;
            }
            if (startTick < 0) { startTick = 0; changes++; }
            if (float.IsNaN(startHeight) || float.IsInfinity(startHeight) || startHeight < 0f)
            {
                startHeight = 0f;
                changes++;
            }

            for (int i = airSlideNotes.Count - 1; i >= 0; i--)
            {
                var note = airSlideNotes[i];
                if (note == null)
                {
                    airSlideNotes.RemoveAt(i);
                    changes++;
                    continue;
                }

                if (note.Tick < 0)
                {
                    note.Tick = 0;
                    changes++;
                }
                int lane = ClampLaneIndex(note.LaneIndex, note.Width);
                int width = ClampLaneWidth(lane, note.Width);
                if (lane != note.LaneIndex || width != note.Width)
                {
                    note.SetPosition(lane, width);
                    changes++;
                }
                if (float.IsNaN(note.Height) || float.IsInfinity(note.Height) || note.Height < 0f)
                {
                    note.Height = 0f;
                    changes++;
                }
            }

            return changes;
        }

        /// <summary>
        /// レーン番号を編集可能範囲にクランプします。
        /// 例外を投げられない文脈（描画スレッドなど）で位置を正規化するために使用します。
        /// 幅も併せて <see cref="ClampLaneWidth"/> でクランプしてください。
        /// </summary>
        public static int ClampLaneIndex(int laneIndex, int width)
        {
            int maxLane = Constants.LaneMaxExclusive - Math.Max(1, Math.Min(width, Constants.LaneExtCount));
            return Math.Min(Math.Max(laneIndex, Constants.LaneMin), Math.Max(Constants.LaneMin, maxLane));
        }

        /// <summary>
        /// レーン幅を編集可能範囲にクランプします。laneIndex は先にクランプ済みである必要があります。
        /// </summary>
        public static int ClampLaneWidth(int laneIndex, int width)
        {
            return Math.Min(Math.Max(width, 1), Constants.LaneMaxExclusive - laneIndex);
        }

        /// <summary>
        /// ベジェ制御点をベイクし、折れ線セグメント用 AirSlideNote リストを返します（ched331 互換）。
        /// 
        /// 各 IsCurve 制御点ごとに、前中後3点の二次ベジェ曲線を生成し、
        /// RemoveIllegalNotes で簡略化してから直線中継点として出力します。
        /// bake 後は IsCurve 制御点が除去されます。
        /// </summary>
        public List<AirSlideNote> BakeCurves()
        {
            NormalizeGeometry();
            var notes = new List<AirSlideNote>(airSlideNotes);
            var notesOrdered = notes.OrderBy(p => p.Tick).ToList();
            var curvePosList = notesOrdered.Where(p => p.IsCurve).ToList();

            if (curvePosList.Any())
            {
                // 处理每个控制点，跳过最后一个点（没有下一个点作为终点）
                foreach (var curvePos in curvePosList)
                {
                    int pos = notesOrdered.IndexOf(curvePos);

                    // 如果控制点是最后一个点，没有后续点作为贝塞尔终点，跳过
                    if (pos + 1 >= notesOrdered.Count)
                        continue;

                    // 计算 width：取前一个点的 Width
                    int width = (pos - 1 == -1) ? StartWidth : notesOrdered[pos - 1].Width;

                    // 构建 3 点：前一个点, 控制点, 后一个点
                    var pointList = new List<Tuple<int, int>>();
                    for (int i = pos - 1; i < pos + 2; i++)
                    {
                        int laneIndex;
                        int tick;
                        if (i == -1)
                        {
                            laneIndex = StartLaneIndex;
                            tick = StartTick;
                        }
                        else
                        {
                            laneIndex = notesOrdered[i].LaneIndex;
                            tick = notesOrdered[i].Tick;
                        }
                        pointList.Add(Tuple.Create(laneIndex, tick));
                    }

                    // 高度与 lane/tick 使用同一个二次贝塞尔参数。
                    int segmentStartTick = pos == 0 ? StartTick : notesOrdered[pos - 1].Tick;
                    float startH = pos == 0 ? StartHeight : notesOrdered[pos - 1].Height;
                    float controlH = curvePos.Height;
                    float endH = notesOrdered[pos + 1].Height;
                    int segmentEndTick = notesOrdered[pos + 1].Tick;
                    double controlTimeRatio = (double)(curvePos.Tick - segmentStartTick)
                        / (segmentEndTick - segmentStartTick);
                    double linearControlHeight = startH + (endH - startH) * controlTimeRatio;
                    bool needsHeightSamples = Math.Abs(controlH - linearControlHeight) > 0.00001;

                    // 高度没有额外弯曲时保留原有的几何节点，避免改变曲线形状。
                    var bezierPoints = BezierUtils.CalculateQuadraticBezierPoints(pointList);
                    var resultPoints = RemoveIllegalNotes(bezierPoints, width);
                    if (needsHeightSamples)
                    {
                        var segmentStart = new AirPosition
                        {
                            Tick = segmentStartTick,
                            LaneIndex = pos == 0 ? StartLaneIndex : notesOrdered[pos - 1].LaneIndex,
                            Width = width
                        };
                        var segmentEnd = new AirPosition
                        {
                            Tick = segmentEndTick,
                            LaneIndex = notesOrdered[pos + 1].LaneIndex,
                            Width = notesOrdered[pos + 1].Width
                        };
                        var geometryPoints = new List<AirPosition>();
                        var lastPosition = segmentStart;
                        foreach (var point in resultPoints.Where(p => p.Tick > segmentStartTick && p.Tick < segmentEndTick)
                            .OrderBy(p => p.Tick))
                        {
                            if (point.LaneIndex == lastPosition.LaneIndex && point.Width == lastPosition.Width)
                                continue;
                            geometryPoints.Add(point);
                            lastPosition = point;
                        }
                        if (geometryPoints.Count <= 1)
                        {
                            FillAirSlideHeightSamples(geometryPoints, segmentStart, segmentEnd);
                            resultPoints = geometryPoints;
                        }
                        // 宽度烘焙已有多个有效节点时，保持全部原始节点和位置。
                    }

                    foreach (var rp in resultPoints)
                    {
                        if (rp.Tick != StartTick)
                        {
                            double t = GetQuadraticParameterAtTick(segmentStartTick, curvePos.Tick, segmentEndTick, rp.Tick);
                            double u = 1 - t;
                            float height = (float)Math.Round(
                                u * u * startH + 2 * u * t * controlH + t * t * endH,
                                1, MidpointRounding.AwayFromZero);
                            notes.Add(CreateBakedNote(rp.Tick, rp.LaneIndex, rp.Width, height, false));
                        }
                    }
                }

                // 删除所有 IsCurve 控制点
                notes.RemoveAll(p => p.IsCurve);
            }

            return notes.OrderBy(p => p.Tick).ToList();
        }

        private static double GetQuadraticParameterAtTick(int startTick, int controlTick, int endTick, int tick)
        {
            // 控制点不一定在时间中点，不能直接把时间比例当作贝塞尔参数。
            double low = 0;
            double high = 1;
            for (int i = 0; i < 32; i++)
            {
                double t = (low + high) / 2;
                double u = 1 - t;
                double curveTick = u * u * startTick + 2 * u * t * controlTick + t * t * endTick;
                if (curveTick < tick) low = t;
                else high = t;
            }
            return (low + high) / 2;
        }

        private static void FillAirSlideHeightSamples(List<AirPosition> points, AirPosition start, AirPosition end)
        {
            var all = new List<AirPosition> { start };
            all.AddRange(points);
            all.Add(end);
            while (all.Count < 5)
            {
                int gapIndex = -1;
                int largestGap = 1;
                for (int i = 0; i < all.Count - 1; i++)
                {
                    int gap = all[i + 1].Tick - all[i].Tick;
                    if (gap > largestGap)
                    {
                        gapIndex = i;
                        largestGap = gap;
                    }
                }
                // Distinct integer ticks are impossible when the interval is too short.
                if (gapIndex < 0) break;

                var from = all[gapIndex];
                var to = all[gapIndex + 1];
                int tick = from.Tick + (to.Tick - from.Tick) / 2;
                double ratio = (double)(tick - from.Tick) / (to.Tick - from.Tick);
                int width = (int)Math.Round(from.Width + (to.Width - from.Width) * ratio);
                int lane = (int)Math.Round(from.LaneIndex + (to.LaneIndex - from.LaneIndex) * ratio);
                width = Math.Max(1, width);
                lane = ClampLaneIndex(lane, width);
                width = ClampLaneWidth(lane, width);
                all.Insert(gapIndex + 1, new AirPosition { Tick = tick, LaneIndex = lane, Width = width });
            }
            points.Clear();
            points.AddRange(all.Skip(1).Take(all.Count - 2));
        }

        /// <summary>
        /// Catmull-Rom 样条插值（与 Slide.BakeFitCurve 对应）。
        /// 使用所有 AirSlideNote 作为锚点进行 Catmull-Rom → 三次贝塞尔插值，
        /// 生成经过所有锚点的光滑曲线路径。起始点（StartNote 位置）和结束点都被包含。
        /// height 使用线性插值。
        /// </summary>
        public List<AirSlideNote> BakeFitCurve()
        {
            NormalizeGeometry();
            var anchorNotes = AirSlideNotes.OrderBy(p => p.Tick).ToList();
            if (anchorNotes.Count < 1) return new List<AirSlideNote>();

            // 构建锚点列表（含起始点）
            var anchorTicks = new List<int> { 0 };
            var anchorLanes = new List<int> { 0 };
            var anchorWidths = new List<int> { 0 };
            var anchorHeights = new List<float> { StartHeight };
            foreach (var s in anchorNotes)
            {
                anchorTicks.Add(s.Tick - StartTick);
                anchorLanes.Add(s.LaneIndex - StartLaneIndex);
                anchorWidths.Add(s.Width - StartWidth);
                anchorHeights.Add(s.Height);
            }

            var result = new List<AirSlideNote>();

            for (int i = 0; i < anchorTicks.Count - 1; i++)
            {
                int prevIdx = i > 0 ? i - 1 : i;
                int nextNextIdx = i + 2 < anchorTicks.Count ? i + 2 : i + 1;

                double prevLane = StartLaneIndex + anchorLanes[prevIdx];
                double prevTick = StartTick + anchorTicks[prevIdx];
                double currLane = StartLaneIndex + anchorLanes[i];
                double currTick = StartTick + anchorTicks[i];
                double nextLane = StartLaneIndex + anchorLanes[i + 1];
                double nextTick = StartTick + anchorTicks[i + 1];
                double next2Lane = StartLaneIndex + anchorLanes[nextNextIdx];
                double next2Tick = StartTick + anchorTicks[nextNextIdx];

                double c0x = currLane, c0y = currTick;
                double c1x = currLane + (nextLane - prevLane) / 6.0;
                double c1y = currTick + (nextTick - prevTick) / 6.0;
                double c2x = nextLane - (next2Lane - currLane) / 6.0;
                double c2y = nextTick - (next2Tick - currTick) / 6.0;
                double c3x = nextLane, c3y = nextTick;

                // 采样三次贝塞尔（10001 点）
                var samplePoints = new List<Tuple<double, double>>();
                for (int s = 0; s < 10001; s++)
                {
                    double t = s / 10000.0;
                    double t2 = t * t;
                    double t3 = t2 * t;
                    double u = 1.0 - t;
                    double u2 = u * u;
                    double u3 = u2 * u;

                    double x = u3 * c0x + 3.0 * u2 * t * c1x + 3.0 * u * t2 * c2x + t3 * c3x;
                    double y = u3 * c0y + 3.0 * u2 * t * c1y + 3.0 * u * t2 * c2y + t3 * c3y;
                    samplePoints.Add(Tuple.Create(x, y));
                }

                // 段起始和结束的宽度/高度（绝对）
                int segStartWidth = StartWidth + anchorWidths[i];
                int segEndWidth = StartWidth + anchorWidths[i + 1];
                float segStartH = anchorHeights[i];
                float segEndH = anchorHeights[i + 1];
                int segStartTick = (int)currTick;
                int segEndTick = (int)nextTick;

                var simplified = RemoveIllegalNotesWithWidthHeight(
                    samplePoints, segStartWidth, segEndWidth,
                    segStartH, segEndH, segStartTick, segEndTick);

                foreach (var rp in simplified)
                {
                    if (rp.Tick != StartTick)
                    {
                        result.Add(CreateBakedNote(rp.Tick, rp.LaneIndex, rp.Width, rp.Height, false));
                    }
                }
            }

            // 追加终点（最后一个锚点）
            if (anchorNotes.Count > 0)
            {
                var lastAnchor = anchorNotes.Last();
                if (!result.Any(r => r.Tick == lastAnchor.Tick))
                {
                    result.Add(CreateBakedNote(lastAnchor.Tick, lastAnchor.LaneIndex, lastAnchor.Width, lastAnchor.Height, true));
                }
            }

            return result.OrderBy(p => p.Tick).ToList();
        }

        /// <summary>
        /// 简化贝塞尔插值点（带宽度+高度线性插值版本，用于 AirSlide BakeFitCurve）。
        /// </summary>
        private List<AirPositionHeight> RemoveIllegalNotesWithWidthHeight(
            List<Tuple<double, double>> resultList,
            int startWidth, int endWidth,
            float startHeight, float endHeight,
            double startTickAbs, double endTickAbs)
        {
            const int TickThreshold = 40;

            int LastTick = (int)resultList[resultList.Count - 1].Item2;
            int FirstTick = (int)resultList[0].Item2;
            var tickSet = new HashSet<int>();
            var resList = new List<AirPositionHeight>();

            double prevLaneIndex = Constants.LaneMin;
            int prevTick = 0;

            foreach (var tuple in resultList.Take(resultList.Count - 1).Skip(1))
            {
                double laneIndex = Math.Round(tuple.Item1, 2);
                int tick = (int)Math.Round(tuple.Item2 / (double)Slide.BaseTick) * Slide.BaseTick;

                // 线性插值宽度 + 高度
                double segLen = endTickAbs - startTickAbs;
                double ratio = segLen > 0 ? (tick - startTickAbs) / segLen : 0.5;
                int width = (int)Math.Round(startWidth + (endWidth - startWidth) * ratio);
                float height = (float)(startHeight + (endHeight - startHeight) * ratio);
                if (width < 1) width = 1;

                if (laneIndex < Constants.LaneMin)
                {
                    int newWidth = (int)laneIndex + width;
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

                bool keep = laneIndex >= Constants.LaneMin && laneIndex <= Constants.LaneMaxExclusive
                    && laneIndex == Math.Floor(laneIndex)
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
                    resList.Add(new AirPositionHeight
                    {
                        Tick = tick,
                        LaneIndex = (int)laneIndex,
                        Width = width,
                        Height = height
                    });
                }
            }

            return resList;
        }

        /// <summary>
        /// 简化贝塞尔插值点（ched331 RemoveIllegalNotes 兼容）。
        /// </summary>
        private List<AirPosition> RemoveIllegalNotes(List<Tuple<double, double>> resultList, int startWidth)
        {
            const int TickThreshold = 40;

            int LastTick = (int)resultList[resultList.Count - 1].Item2;
            int FirstTick = (int)resultList[0].Item2;
            var tickSet = new HashSet<int>();
            var resList = new List<AirPosition>();

            double prevLaneIndex = Constants.LaneMin;
            int prevTick = 0;

            foreach (var tuple in resultList.Take(resultList.Count - 1).Skip(1))
            {
                int width = startWidth;
                double laneIndex = Math.Round(tuple.Item1, 2);
                int tick = (int)Math.Round(tuple.Item2 / (double)Slide.BaseTick) * Slide.BaseTick;

                // 边界钳制
                if (laneIndex < Constants.LaneMin)
                {
                    int newWidth = (int)laneIndex + startWidth;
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

                bool keep = laneIndex >= Constants.LaneMin && laneIndex <= Constants.LaneMaxExclusive
                    && laneIndex == Math.Floor(laneIndex)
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
                    resList.Add(new AirPosition
                    {
                        Tick = tick,
                        LaneIndex = (int)laneIndex,
                        Width = width
                    });
                }
            }

            return resList;
        }

        #region 内部类型

        private class AirPosition
        {
            public int Tick { get; set; }
            public int LaneIndex { get; set; }
            public int Width { get; set; }
        }

        private class AirPositionHeight
        {
            public int Tick { get; set; }
            public int LaneIndex { get; set; }
            public int Width { get; set; }
            public float Height { get; set; }
        }

        #endregion
    }

    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class AirSlideNote : TappableBase
    {
        [Newtonsoft.Json.JsonProperty]
        private float height = 5.0f;
        [Newtonsoft.Json.JsonProperty]
        private bool visible = true;
        [Newtonsoft.Json.JsonProperty]
        private bool isCurve;

        public float Height
        {
            get { return height; }
            set { height = value; }
        }

        public bool Visible
        {
            get { return visible; }
            set { visible = value; }
        }

        /// <summary>
        /// ベジェ曲線の制御点かどうかを設定します。
        /// </summary>
        public bool IsCurve
        {
            get { return isCurve; }
            set { isCurve = value; }
        }

        public override string ToString()
        {
            return string.Format("AirSlideNote [Tick={0}, Lane={1}]", Tick, LaneIndex);
        }
    }
}
