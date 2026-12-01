using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Ched.Core;
using Ched.Core.Events;
using Ched.UI;

namespace Ched.Plugins
{
    public class ScorePluginArgs : IScorePluginArgs
    {
        private Func<Score> getScoreFunc;
        private SelectionRange selectedRange;
        private int currentTick;
        private double quantizeTick;
        private Action<Score> updateScoreAction;

        public ScorePluginArgs(Func<Score> getScoreFunc, SelectionRange selectedRange, Action<Score> updateScoreAction)
            : this(getScoreFunc, selectedRange, 0, 0, updateScoreAction)
        {
        }

        public ScorePluginArgs(Func<Score> getScoreFunc, SelectionRange selectedRange, int currentTick, Action<Score> updateScoreAction)
            : this(getScoreFunc, selectedRange, currentTick, 0, updateScoreAction)
        {
        }

        public ScorePluginArgs(Func<Score> getScoreFunc, SelectionRange selectedRange, int currentTick, double quantizeTick, Action<Score> updateScoreAction)
        {
            this.getScoreFunc = getScoreFunc;
            this.selectedRange = selectedRange;
            this.currentTick = currentTick;
            this.quantizeTick = quantizeTick;
            this.updateScoreAction = updateScoreAction;
        }

        public Score GetCurrentScore() => getScoreFunc();

        public SelectionRange GetSelectedRange() => selectedRange;

        public int CurrentTick => currentTick;

        /// <summary>
        /// 编辑器当前选中的分音（量化）Tick 数。
        /// 对应工具栏中用户所选的 "N分音"（每小节等分数）换算成的网格步长。
        /// </summary>
        public double QuantizeTick => quantizeTick;

        /// <summary>
        /// 从右键菜单运行时，被右键（或选中）的 Slide 在 <see cref="Score.Notes"/>.Slides 中的下标
        /// （<see cref="GetCurrentScore"/> 返回的副本保持列表顺序，可直接按下标取）。从主菜单运行时为 null。
        /// </summary>
        public IReadOnlyList<int> ContextSlideIndices { get; set; }

        /// <summary>
        /// 从右键菜单运行时，被右键（或选中）的 Damage 在 <see cref="Score.Notes"/>.Damages 中的下标。
        /// 从主菜单运行、或右键的不是 Damage 时为 null。
        /// </summary>
        public IReadOnlyList<int> ContextDamageIndices { get; set; }

        public void UpdateScore(Score score)
        {
            CheckEventDuplicate(score.Events.BpmChangeEvents);
            CheckEventDuplicate(score.Events.TimeSignatureChangeEvents);
            CheckEventDuplicate(score.Events.HighSpeedChangeEvents);
            CheckEventDuplicate(score.Events.BossWaveEvents);
            updateScoreAction(score);
        }

        private void CheckEventDuplicate<T>(IList<T> src) where T : EventBase
        {
            var set = new HashSet<int>();
            if (src.All(p => set.Add(p.Tick))) return;
            throw new ArgumentException("There are some events in same ticks.");
        }
    }
}
