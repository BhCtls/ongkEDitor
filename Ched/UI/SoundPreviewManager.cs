using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;

namespace Ched.UI
{
    /// <remarks>
    /// 公開メソッドはUIスレッド経由での操作前提でスレッドセーフではない。
    /// </remarks>
    public class SoundPreviewManager : IDisposable
    {
        /// <summary>
        /// 打音のストリームを先に作っておく数。同時に鳴る打音の数の目安です。
        /// </summary>
        private const int ClapPrewarmCount = 8;
        /// <summary>
        /// WaitSeconds で、Sleep をやめて待ち続けるまでの残り時間 (ms)。
        /// </summary>
        private const int SleepMarginMs = 20;

        public event EventHandler<TickUpdatedEventArgs> TickUpdated;
        public event EventHandler Started;
        public event EventHandler Finished;
        public event EventHandler ExceptionThrown;

        private int CurrentTick { get; set; }
        private SoundManager SoundManager { get; } = new SoundManager();
        private ISoundPreviewContext PreviewContext { get; set; }
        private LinkedListNode<int?> TickElement;
        private LinkedListNode<BpmChangeEvent> BpmElement;
        private int LastSystemTick { get; set; }
        private int InitialTick { get; set; }
        private int StartTick { get; set; }
        private int EndTick { get; set; }
        private double elapsedTick;
        private Control SyncControl { get; }
        private Timer Timer { get; } = new Timer() { Interval = 4 };
        /// <summary>
        /// 出力デバイスの切替(ヘッドホンの抜き差しなど)を検出するための監視タイマー。
        /// </summary>
        private Timer DeviceWatchdogTimer { get; } = new Timer() { Interval = 1000 };

        public bool Playing { get; private set; }
        public bool IsStopAtLastNote { get; set; }
        public bool IsSupported { get { return SoundManager.IsSupported; } }

        private bool disposed;

        public SoundPreviewManager(Control syncControl)
        {
            SyncControl = syncControl;
            Timer.Tick += Tick;
            DeviceWatchdogTimer.Tick += DeviceWatchdogTick;
            SoundManager.ExceptionThrown += (s, e) =>
            {
                try
                {
                    SyncControl.InvokeIfRequired(() =>
                    {
                        if (disposed) return;
                        Stop();
                        ExceptionThrown?.Invoke(this, EventArgs.Empty);
                    });
                }
                catch (InvalidOperationException)
                {
                    // フォーム破棄後は Invoke できない。終了時に落とさないよう無視する。
                }
            };
            // アプリ起動中は常にデバイスの切替を監視する
            DeviceWatchdogTimer.Start();
        }

        /// <summary>
        /// 出力デバイスが切り替わっていたら BASS を再初期化します。
        /// 再生中でないときに呼ばれることを想定しています。
        /// </summary>
        private void DeviceWatchdogTick(object sender, EventArgs e)
        {
            if (!IsSupported || Playing) return;
            try
            {
                SoundManager.EnsureDevice();
            }
            catch (Exception ex)
            {
                Program.DumpExceptionTo(ex, "sound_exception.json");
            }
        }

        public bool Start(ISoundPreviewContext context, int startTick)
        {
            if (Playing) throw new InvalidOperationException();
            if (context == null) throw new ArgumentNullException("context");
            PreviewContext = context;

            // 再生開始前に必ず現在の出力デバイスへ追従させる
            // (デバイス切替後にアプリを再起動しなくても再生できるようにする)
            // 再初期化された場合、登録済みストリームは破棄されているが、
            // 直後の Register で必要な音源を作り直すのでここでは何もしない。
            SoundManager.EnsureDevice();

            bool hasMusicSource = !string.IsNullOrEmpty(context.MusicSource?.FilePath);
            // 打音は先に複数のストリームを作っておき、再生時にファイルを開かずに済ませる
            SoundManager.Register(context.ClapSource.FilePath, context.Speed, ClapPrewarmCount);
            if (hasMusicSource) SoundManager.Register(context.MusicSource.FilePath, context.Speed, 1);

            var timeCalculator = new TimeCalculator(context.TicksPerBeat, context.BpmDefinitions);
            var ticks = new SortedSet<int>(context.GetGuideTicks()).ToList();
            TickElement = new LinkedList<int?>(ticks.Where(p => p >= startTick).OrderBy(p => p).Select(p => new int?(p))).First;
            BpmElement = new LinkedList<BpmChangeEvent>(context.BpmDefinitions.OrderBy(p => p.Tick)).First;

            // 打音の有無に関係なく、譜面の最後のノートまで再生する
            int lastNoteTick = Math.Max(context.GetLastNoteTick(), startTick);
            EndTick = IsStopAtLastNote || !hasMusicSource
                ? lastNoteTick
                : timeCalculator.GetTickFromTime(SoundManager.GetDuration(context.MusicSource.FilePath));
            if (EndTick < startTick) return false;

            // スタート時まで進める
            while (TickElement != null && TickElement.Value < startTick) TickElement = TickElement.Next;
            while (BpmElement.Next != null && BpmElement.Next.Value.Tick <= startTick) BpmElement = BpmElement.Next;

            int clapLatencyTick = GetLatencyTick(context.ClapSource.Latency, BpmElement.Value.Bpm);
            InitialTick = startTick - clapLatencyTick;
            CurrentTick = InitialTick;
            StartTick = startTick;

            double startTime = timeCalculator.GetTimeFromTick(startTick);
            double headGap = hasMusicSource ? Math.Max(-context.MusicSource.Latency - startTime, 0) : 0;
            elapsedTick = 0;
            Task.Run(() =>
            {
                // 再生位置の移動とバッファの先読みは、時刻の基準を決める前に済ませておく。
                // 音楽の再生開始の直前に行うと、その分だけ音楽が遅れてしまう。
                SoundManager.PreparedSound preparedMusic = hasMusicSource
                    ? SoundManager.Prepare(context.MusicSource.FilePath, startTime + context.MusicSource.Latency, context.MusicSource.Volume, context.Speed)
                    : null;

                LastSystemTick = Environment.TickCount;
                SyncControl.Invoke((MethodInvoker)(() => Timer.Start()));

                if (!hasMusicSource) return;
                WaitSeconds(Math.Max((context.ClapSource.Latency + headGap) / context.Speed, 0));
                if (!Playing) return;
                SoundManager.Start(preparedMusic);
            })
            .ContinueWith(p =>
            {
                if (p.Exception != null)
                {
                    Program.DumpExceptionTo(p.Exception, "sound_exception.json");
                    ExceptionThrown?.Invoke(this, EventArgs.Empty);
                }
            });

            Playing = true;
            Started?.Invoke(this, EventArgs.Empty);
            return true;
        }

        public void Stop()
        {
            Timer.Stop();
            Playing = false;
            SoundManager.StopAll();
            Finished?.Invoke(this, EventArgs.Empty);
        }
        private void Tick(object sender, EventArgs e)
        {
            // Stop 直後にキューに残っていた Tick が実行されると、
            // 停止したのに打音が鳴ってしまうため、ここで弾く。
            if (!Playing || disposed) return;

            int now = Environment.TickCount;
            int elapsed = now - LastSystemTick;
            LastSystemTick = now;

            elapsedTick += PreviewContext.TicksPerBeat * BpmElement.Value.Bpm * elapsed * PreviewContext.Speed / 60 / 1000;
            CurrentTick = (int)(InitialTick + elapsedTick);
            if (CurrentTick >= StartTick)
                TickUpdated?.Invoke(this, new TickUpdatedEventArgs(Math.Max(CurrentTick, 0)));

            while (BpmElement.Next != null && BpmElement.Next.Value.Tick <= CurrentTick) BpmElement = BpmElement.Next;

            if (CurrentTick >= EndTick + PreviewContext.TicksPerBeat)
            {
                Stop();
                return; // 終了直後に打音を鳴らさない
            }

            int latencyTick = GetLatencyTick(PreviewContext.ClapSource.Latency, BpmElement.Value.Bpm);
            if (TickElement == null || TickElement.Value - latencyTick > CurrentTick) return;
            while (TickElement != null && TickElement.Value - latencyTick <= CurrentTick)
            {
                TickElement = TickElement.Next;
            }

            SoundManager.Play(PreviewContext.ClapSource.FilePath, 0, PreviewContext.ClapSource.Volume, PreviewContext.Speed);
        }

        /// <summary>
        /// 指定した秒数だけ待ちます。Thread.Sleep は 15ms 前後の単位でしか待てないため、
        /// 残りが少なくなったら Sleep をやめて待ち続け、終了時刻のずれを抑えます。
        /// </summary>
        private static void WaitSeconds(double seconds)
        {
            if (seconds <= 0) return;
            var stopwatch = Stopwatch.StartNew();
            double targetMs = seconds * 1000;
            while (true)
            {
                double remainMs = targetMs - stopwatch.Elapsed.TotalMilliseconds;
                if (remainMs <= 0) return;
                if (remainMs > SleepMarginMs) System.Threading.Thread.Sleep((int)(remainMs - SleepMarginMs));
                else System.Threading.Thread.Yield();
            }
        }

        private int GetLatencyTick(double latency, double bpm)
        {
            return (int)(PreviewContext.TicksPerBeat * latency * bpm / 60);
        }

        public void Dispose()
        {
            disposed = true;
            DeviceWatchdogTimer.Stop();
            DeviceWatchdogTimer.Dispose();
            Timer.Stop();
            Timer.Dispose();
            SoundManager.Dispose();
        }
    }

    public interface ISoundPreviewContext
    {
        int TicksPerBeat { get; }
        double Speed { get; }
        IEnumerable<int> GetGuideTicks();
        /// <summary>打音の有無に関係ない、譜面全体の最後のノートの tick。</summary>
        int GetLastNoteTick();
        IEnumerable<BpmChangeEvent> BpmDefinitions { get; }
        SoundSource MusicSource { get; }
        SoundSource ClapSource { get; }
    }

    public class SoundPreviewContext : ISoundPreviewContext
    {
        private Core.Score score;

        public int TicksPerBeat => score.TicksPerBeat;
        public double Speed { get; private set; } = 1.0;
        public IEnumerable<BpmChangeEvent> BpmDefinitions => score.Events.BpmChangeEvents;
        public SoundSource MusicSource { get; }
        public SoundSource ClapSource { get; }

        public SoundPreviewContext(Core.Score score, SoundSource musicSource, SoundSource clapSource)
        {
            this.score = score;
            MusicSource = musicSource;
            ClapSource = clapSource;
            Speed = Configuration.ApplicationSettings.Default.IsSlowDownPreviewEnabled ? 0.5 : 1.0;
        }

        public IEnumerable<int> GetGuideTicks() => GetGuideTicks(score.Notes);

        public int GetLastNoteTick() => score.Notes.GetLastTick();

        /// <summary>
        /// 打音を鳴らす tick。HOLD 段落(N-key)と Slide / 場地 Slide は打音の対象外。
        /// </summary>
        private IEnumerable<int> GetGuideTicks(Core.NoteCollection notes)
        {
            var shortNotesTick = notes.GetShortNotes().Select(p => p.Tick);
            var holdsTick = notes.Holds.Where(p => p.Variant == HoldVariant.Normal).SelectMany(p => new int[] { p.StartTick, p.StartTick + p.Duration });
            var lineChipsTick = notes.LineChips.Select(p => p.Tick);
            var lineLongsTick = notes.LineLongs.SelectMany(p => new int[] { p.StartTick, p.EndTick });

            return shortNotesTick.Concat(holdsTick).Concat(lineChipsTick).Concat(lineLongsTick);
        }
    }

    public class TickUpdatedEventArgs : EventArgs
    {
        public int Tick { get; }

        public TickUpdatedEventArgs(int tick)
        {
            Tick = tick;
        }
    }
}
