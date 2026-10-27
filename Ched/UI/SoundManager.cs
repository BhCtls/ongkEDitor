using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Un4seen.Bass;
using Un4seen.Bass.AddOn.Fx;

namespace Ched.UI
{
    public class SoundManager : IDisposable
    {
        /// <summary>
        /// 再生バッファの更新周期 (ms)。短いほど再生開始・パラメータ変更の反映が速い。BASS の既定値は 100。
        /// </summary>
        private const int UpdatePeriodMs = 10;
        /// <summary>
        /// 再生バッファの長さ (ms)。BASS の既定値は 500。音が途切れる環境では大きくしてください。
        /// </summary>
        private const int PlaybackBufferMs = 100;
        /// <summary>
        /// 速度変更(テンポ変更)用のストリームを登録するキーの接尾辞。Windows のパスには使えない文字を使用します。
        /// </summary>
        private const string TempoKeySuffix = "|tempo";

        /// <summary>
        /// 再生中(または再生準備済み)のハンドルと、再生が終わったときに返却する先の空きリスト。
        /// </summary>
        readonly Dictionary<int, Queue<int>> playing = new Dictionary<int, Queue<int>>();
        readonly HashSet<SYNCPROC> syncProcs = new HashSet<SYNCPROC>();
        /// <summary>
        /// 再生に使い回すハンドルの空きリスト。キーは <see cref="GetKey"/> で作ります。
        /// </summary>
        readonly Dictionary<string, Queue<int>> handles = new Dictionary<string, Queue<int>>();
        readonly Dictionary<string, double> durations = new Dictionary<string, double>();
        readonly object initLock = new object();
        /// <summary>
        /// 再生要求を発行順に処理するキュー。スレッドプールの待ちによる再生タイミングのばらつきを避けます。
        /// </summary>
        readonly BlockingCollection<Action> playQueue = new BlockingCollection<Action>();

        /// <summary>
        /// BASS が初期化済みかどうか。
        /// </summary>
        private bool initialised;
        /// <summary>
        /// 発行済みの再生要求に振った通し番号。initLock で保護します。
        /// </summary>
        private int playRequestId;
        /// <summary>
        /// この番号以下の再生要求はキャンセル済みであることを示します。initLock で保護します。
        /// </summary>
        private int stoppedRequestId;
        private bool disposed;

        public bool IsSupported { get; private set; } = true;

        public event EventHandler ExceptionThrown;

        public void Dispose()
        {
            if (!IsSupported) return;
            playQueue.CompleteAdding();
            lock (initLock)
            {
                if (disposed) return;
                disposed = true;
                ReleaseStreamsInternal();
                Bass.BASS_Stop();
                Bass.BASS_PluginFree(0);
                Bass.BASS_Free();
                initialised = false;
            }
        }

        static SoundManager()
        {
            // 「Default」デバイスを一覧に加える。BASS_Init(-1) がこのデバイスを選ぶようになり、
            // Windows 7 以降ではシステム既定の出力デバイスの切替に BASS が自動で追従する。
            // これを有効にしないと、-1 は初期化時点の既定デバイスに固定されてしまい、
            // その後にデバイスを切り替えても音が元のデバイスから出続ける。
            // この設定は BASS_Init / BASS_GetDeviceInfo より前にしか変更できない。
            Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_DEV_DEFAULT, true);

            // 再生開始時に先読みで作るバッファを小さくし、開始までの遅延を減らす。
            // バッファ長は、以降に作成するストリームにのみ反映される。
            Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_UPDATEPERIOD, UpdatePeriodMs);
            Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_BUFFER, PlaybackBufferMs);
        }

        public SoundManager()
        {
            EnsureDevice();
            new Thread(PlayLoop) { IsBackground = true, Name = "SoundManager.Play", Priority = ThreadPriority.AboveNormal }.Start();
        }

        /// <summary>
        /// 再生要求を発行順に処理します。
        /// </summary>
        private void PlayLoop()
        {
            foreach (var action in playQueue.GetConsumingEnumerable())
            {
                try
                {
                    action();
                }
                catch (ObjectDisposedException)
                {
                    // 破棄後に残っていた要求は無視する
                }
                catch (Exception ex)
                {
                    Program.DumpExceptionTo(ex, "sound_exception.json");
                    ExceptionThrown?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// BASS_Init に渡す device 番号を取得します。
        /// BASS_CONFIG_DEV_DEFAULT を有効にしているため、-1 は「Default」デバイスを指します。
        /// </summary>
        private static int GetDefaultDevice()
        {
            return -1;
        }

        /// <summary>
        /// 初期化済みの出力デバイスがまだ使用可能かどうかを調べます。
        /// 「Default」デバイスは既定デバイスの切替には自動で追従するため、
        /// ここでは取り外しなどでデバイス自体が無効になった場合を検出します。
        /// </summary>
        private static bool IsInitialisedDeviceUsable()
        {
            int device = Bass.BASS_GetDevice();
            if (device < 0) return false;
            var info = Bass.BASS_GetDeviceInfo(device);
            return info != null && (info.flags & BASSDeviceInfo.BASS_DEVICE_ENABLED) != 0;
        }

        /// <summary>
        /// BASS が使用可能な出力デバイスで初期化されていることを保証します。
        /// 未初期化、またはデバイスが無効になっている場合は、
        /// 既存のストリームを破棄して再初期化します。
        /// </summary>
        /// <returns>再初期化が発生し、ストリームの再生成が必要な場合は true。</returns>
        public bool EnsureDevice()
        {
            CheckSupported();
            lock (initLock) return EnsureDeviceCore(out _);
        }

        /// <summary>
        /// デバイスの再初期化本体。必ず initLock を保持した状態で呼び出してください。
        /// 再初期化した場合は、失われたストリームの登録パスを <paramref name="releasedPaths"/> に返します。
        /// </summary>
        private bool EnsureDeviceCore(out List<string> releasedPaths)
        {
            releasedPaths = null;
            if (disposed) return false;

            if (initialised && IsInitialisedDeviceUsable()) return false;

            // 破棄する前に登録パスを控える (再初期化後に作り直すため)
            lock (handles) releasedPaths = handles.Keys.ToList();

            // 既存の再生・ストリームをすべて破棄してから再初期化する
            ReleaseStreamsInternal();
            Bass.BASS_Stop();
            Bass.BASS_Free();

            if (!Bass.BASS_Init(GetDefaultDevice(), 44100, BASSInit.BASS_DEVICE_DEFAULT, IntPtr.Zero))
            {
                // 一時的な失敗で以降ずっと再生不能にならないよう、
                // IsSupported は落とさず初期化済みフラグのみ戻す。
                initialised = false;
                return false;
            }

            initialised = true;
            return true;
        }

        /// <summary>
        /// 保持しているストリームをすべて解放します (デバイス再初期化の前処理)。
        /// </summary>
        private void ReleaseStreamsInternal()
        {
            // 先にストリームを破棄してから、コールバックの参照を手放す。
            // BASS がまだ sync を保持している間にデリゲートを GC させると、
            // ネイティブ側から解放済みデリゲートが呼ばれて落ちる恐れがある。
            lock (handles)
            {
                foreach (var queue in handles.Values)
                {
                    lock (queue)
                    {
                        while (queue.Count > 0)
                        {
                            int handle = queue.Dequeue();
                            Bass.BASS_StreamFree(handle);
                        }
                    }
                }
                handles.Clear();
            }
            lock (playing) playing.Clear();
            lock (syncProcs) syncProcs.Clear();
            lock (durations) durations.Clear();
        }

        /// <summary>
        /// 登録済みのストリームを現在のデバイスで作り直します。
        /// デバイス切替後に呼び出してください。
        /// </summary>
        public void RebuildStreams()
        {
            CheckSupported();
            lock (initLock)
            {
                if (disposed || !initialised) return;
                List<string> registered;
                lock (handles) registered = handles.Keys.ToList();
                RebuildStreamsCore(registered);
            }
        }

        /// <summary>
        /// 指定したパスのストリームを現在のデバイスで作り直します。
        /// 必ず initLock を保持した状態で呼び出してください。
        /// </summary>
        private void RebuildStreamsCore(IEnumerable<string> paths)
        {
            if (disposed || !initialised || paths == null) return;

            // 速度変更用のストリームは、必要になった時点で PlayInternal が作り直す
            foreach (string path in paths.Select(GetPath).Distinct())
            {
                if (!System.IO.File.Exists(path)) continue;
                try
                {
                    RegisterCore(path, 1.0, 1);
                }
                catch (Exception)
                {
                    // 1 つの音源が壊れていても他の音源の再生を妨げない
                }
            }
        }

        public void Register(string path)
        {
            Register(path, 1.0, 1);
        }

        /// <summary>
        /// 音源を登録し、再生時にファイルを開かずに済むよう、指定した数のストリームを先に作っておきます。
        /// </summary>
        /// <param name="speed">再生速度。1.0 以外のときは速度変更用のストリームを使います。</param>
        /// <param name="prewarm">先に作っておくストリームの数。同時に鳴らす最大数の目安です。</param>
        public void Register(string path, double speed, int prewarm)
        {
            CheckSupported();
            lock (initLock)
            {
                if (disposed) throw new ObjectDisposedException(nameof(SoundManager));

                // 未初期化ならここで初期化を試みる。
                // 黙って登録を諦めると、後の再生時に「登録されていない」という
                // 分かりにくいエラーになってしまうため、失敗はここで明示する。
                if (!initialised && !EnsureDeviceCore(out _))
                {
                    throw new InvalidOperationException("cannot initialize the sound device. error code: " + Bass.BASS_ErrorGetCode());
                }

                RegisterCore(path, speed, prewarm);
            }
        }

        private static bool NeedsTempo(double speed)
        {
            return Math.Abs(speed - 1.0) > 1e-6;
        }

        private static string GetKey(string path, double speed)
        {
            return NeedsTempo(speed) ? path + TempoKeySuffix : path;
        }

        private static string GetPath(string key)
        {
            return key.EndsWith(TempoKeySuffix, StringComparison.Ordinal) ? key.Substring(0, key.Length - TempoKeySuffix.Length) : key;
        }

        /// <summary>
        /// ストリームを登録します。必ず initLock を保持した状態で呼び出してください。
        /// </summary>
        private void RegisterCore(string path, double speed, int prewarm)
        {
            string key = GetKey(path, speed);
            bool tempo = NeedsTempo(speed);

            Queue<int> freelist;
            lock (handles) handles.TryGetValue(key, out freelist);
            if (freelist == null)
            {
                freelist = new Queue<int>();
                int first = CreatePlayHandle(path, tempo, freelist);
                lock (durations)
                {
                    if (!durations.ContainsKey(path))
                        durations.Add(path, Bass.BASS_ChannelBytes2Seconds(first, Bass.BASS_ChannelGetLength(first)));
                }
                freelist.Enqueue(first);
                lock (handles) handles[key] = freelist;
            }

            int count;
            lock (freelist) count = freelist.Count;
            for (; count < prewarm; count++)
            {
                int handle = CreatePlayHandle(path, tempo, freelist);
                lock (freelist) freelist.Enqueue(handle);
            }
        }

        /// <summary>
        /// 再生用のストリームを作り、再生終了時に <paramref name="freelist"/> へ戻る仕組みを付けます。
        /// </summary>
        private int CreatePlayHandle(string path, bool tempo, Queue<int> freelist)
        {
            int handle = GetHandle(path, tempo);

            var proc = new SYNCPROC((h, channel, data, user) => ReturnToFreelist(handle, freelist));
            if (Bass.BASS_ChannelSetSync(handle, BASSSync.BASS_SYNC_END, 0, proc, IntPtr.Zero) == 0)
            {
                Bass.BASS_StreamFree(handle);
                throw new InvalidOperationException("cannot set sync");
            }
            lock (syncProcs) syncProcs.Add(proc); // avoid GC
            return handle;
        }

        /// <summary>
        /// 再生が終わったハンドルを空きリストへ戻します。
        /// StopAll が先に返却済みの場合は、二重に登録しません。
        /// </summary>
        private void ReturnToFreelist(int handle, Queue<int> freelist)
        {
            bool wasPlaying;
            lock (playing) wasPlaying = playing.Remove(handle);
            if (wasPlaying) lock (freelist) freelist.Enqueue(handle);
        }

        protected int GetHandle(string filepath, bool tempo)
        {
            if (!tempo)
            {
                // 速度を変えないときは、テンポ変更の処理を挟まず直接再生する
                int handle = Bass.BASS_StreamCreateFile(filepath, 0, 0, BASSFlag.BASS_DEFAULT);
                if (handle == 0)
                    throw new ArgumentException("cannot create a stream. error code: " + Bass.BASS_ErrorGetCode() + ", path: " + filepath);
                return handle;
            }

            int rawHandle = Bass.BASS_StreamCreateFile(filepath, 0, 0, BASSFlag.BASS_STREAM_DECODE);
            if (rawHandle == 0)
                throw new ArgumentException("cannot create a stream. error code: " + Bass.BASS_ErrorGetCode() + ", path: " + filepath);

            int tempoHandle = BassFx.BASS_FX_TempoCreate(rawHandle, BASSFlag.BASS_FX_FREESOURCE);
            if (tempoHandle == 0)
            {
                // 失敗したデコードストリームを解放してから通知する (リーク防止)
                Bass.BASS_StreamFree(rawHandle);
                throw new ArgumentException("cannot create a tempo stream. error code: " + Bass.BASS_ErrorGetCode() + ", path: " + filepath);
            }
            return tempoHandle;
        }

        public void Play(string path)
        {
            Play(path, 0, 1.0, 1.0);
        }

        public void Play(string path, double offset, double volume = 1.0, double speed = 1.0)
        {
            CheckSupported();
            // 発行順の通し番号を振る。StopAll より前に発行された再生要求が
            // 遅れて実行され「停止したのに鳴り続ける」のを防ぐ。
            int requestId;
            lock (initLock) requestId = ++playRequestId;
            try
            {
                playQueue.Add(() => PlayInternal(path, offset, volume, speed, requestId));
            }
            catch (InvalidOperationException)
            {
                // 破棄後の再生要求は無視する
            }
        }

        /// <summary>
        /// 再生の準備だけを済ませた音。<see cref="Start(PreparedSound)"/> で即座に再生を始められます。
        /// </summary>
        public sealed class PreparedSound
        {
            internal int Handle { get; }
            internal int RequestId { get; }

            internal PreparedSound(int handle, int requestId)
            {
                Handle = handle;
                RequestId = requestId;
            }
        }

        /// <summary>
        /// 再生位置の移動とバッファの先読みを済ませておきます。
        /// 実際の再生は <see cref="Start(PreparedSound)"/> で行います。
        /// 再生開始の直前にこれらを行うと、数十 ms 遅れることがあるため、時間に余裕のあるうちに呼び出してください。
        /// </summary>
        public PreparedSound Prepare(string path, double offset, double volume = 1.0, double speed = 1.0)
        {
            CheckSupported();
            lock (initLock)
            {
                if (disposed) throw new ObjectDisposedException(nameof(SoundManager));
                int requestId = ++playRequestId;
                int handle = PrepareHandle(path, offset, volume, speed);
                // 再生開始時に初期データの生成待ちが起きないよう、バッファを先に満たしておく
                Bass.BASS_ChannelUpdate(handle, PlaybackBufferMs);
                return new PreparedSound(handle, requestId);
            }
        }

        /// <summary>
        /// <see cref="Prepare"/> で準備した音の再生を始めます。準備後に StopAll されていた場合は何もしません。
        /// </summary>
        public void Start(PreparedSound sound)
        {
            CheckSupported();
            if (sound == null) throw new ArgumentNullException(nameof(sound));
            lock (initLock)
            {
                if (disposed) throw new ObjectDisposedException(nameof(SoundManager));
                if (sound.RequestId <= stoppedRequestId) return;
                Bass.BASS_ChannelPlay(sound.Handle, false);
            }
        }

        private void PlayInternal(string path, double offset, double volume, double speed, int requestId)
        {
            // デバイス再初期化と直列化する。
            // ここで EnsureDevice するだけでは、直後に監視タイマーが再初期化して
            // 取得済みハンドルが無効になる競合が起きるため、initLock で一括して保護する。
            lock (initLock)
            {
                if (disposed) throw new ObjectDisposedException(nameof(SoundManager));

                // この要求より後に StopAll されている場合は再生しない
                if (requestId <= stoppedRequestId) return;

                int handle = PrepareHandle(path, offset, volume, speed);
                Bass.BASS_ChannelPlay(handle, false);
            }
        }

        /// <summary>
        /// 空きリストからストリームを取り出し、再生位置と音量を設定して再生中として登録します (再生はしません)。
        /// 必ず initLock を保持した状態で呼び出してください。
        /// </summary>
        private int PrepareHandle(string path, double offset, double volume, double speed)
        {
            // 初期化に失敗したままなら、ここで再初期化を試みる。
            // 出力デバイスの追従は再生開始前の EnsureDevice と監視タイマーが行うので、再生のたびには調べない。
            if (!initialised && EnsureDeviceCore(out var releasedPaths))
            {
                RebuildStreamsCore(releasedPaths);
            }
            if (!initialised)
                throw new InvalidOperationException("the sound device is not available. error code: " + Bass.BASS_ErrorGetCode());

            string key = GetKey(path, speed);
            bool tempo = NeedsTempo(speed);

            // 再初期化などで登録が失われていたら、この場で作り直す
            Queue<int> freelist;
            lock (handles) handles.TryGetValue(key, out freelist);
            if (freelist == null)
            {
                RegisterCore(path, speed, 1);
                lock (handles) freelist = handles[key];
            }

            int handle = 0;
            bool found;
            lock (freelist)
            {
                found = freelist.Count > 0;
                if (found) handle = freelist.Dequeue();
            }
            // 空きが無いのは、同時に鳴らす数が先読みした数を超えたときだけ
            if (!found) handle = CreatePlayHandle(path, tempo, freelist);

            lock (playing) playing[handle] = freelist;
            Bass.BASS_ChannelSetPosition(handle, offset);
            Bass.BASS_ChannelSetAttribute(handle, BASSAttribute.BASS_ATTRIB_VOL, (float)volume);
            if (tempo) Bass.BASS_ChannelSetAttribute(handle, BASSAttribute.BASS_ATTRIB_TEMPO, (float)((speed - 1.0) * 100));
            return handle;
        }

        public void StopAll()
        {
            CheckSupported();
            // 再初期化 (initLock 保持) と直列化する。
            // 破棄済みのハンドルを停止してしまう事故を防ぐ。
            lock (initLock)
            {
                // これ以前に発行された再生要求をすべて無効化する
                stoppedRequestId = playRequestId;

                KeyValuePair<int, Queue<int>>[] stopping;
                lock (playing)
                {
                    stopping = playing.ToArray();
                    playing.Clear();
                }

                foreach (var pair in stopping)
                {
                    Bass.BASS_ChannelStop(pair.Key);
                    // BASS_ChannelStop では終了の同期が呼ばれず、返却されないままになってしまうため、ここで空きリストへ戻す。
                    // 戻さないと、プレビューのたびにストリームを作り直すことになる。
                    lock (pair.Value) pair.Value.Enqueue(pair.Key);
                }
            }
        }

        public double GetDuration(string path)
        {
            double duration;
            lock (durations)
            {
                if (durations.TryGetValue(path, out duration)) return duration;
            }
            Register(path);
            lock (durations)
            {
                if (durations.TryGetValue(path, out duration)) return duration;
            }
            // KeyNotFoundException ではなく原因の分かる例外を投げる
            throw new InvalidOperationException("the duration of the sound source is not available. path: " + path);
        }

        protected void CheckSupported()
        {
            if (IsSupported) return;
            throw new NotSupportedException("The sound engine is not supported.");
        }
    }

    /// <summary>
    /// 音源を表すクラスです。
    /// </summary>
    [Serializable]
    public class SoundSource
    {
        public static readonly IReadOnlyCollection<string> SupportedExtensions = new string[] { ".wav", ".mp3", ".ogg" };

        /// <summary>
        /// この音源における遅延時間を取得します。
        /// この値は、タイミングよく音声が出力されるまでの秒数です。
        /// </summary>
        public double Latency { get; set; }

        public string FilePath { get; set; }

        private double volume = 1.0;
        public double Volume
        {
            get => volume;
            set
            {
                if (volume < 0 || volume > 1.0)
                    throw new ArgumentOutOfRangeException("value");
                volume = value;
            }
        }

        public SoundSource()
        {
        }

        public SoundSource(string path, double latency)
        {
            FilePath = path;
            Latency = latency;
        }
    }
}
