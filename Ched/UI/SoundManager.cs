using System;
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
        readonly HashSet<int> playing = new HashSet<int>();
        readonly HashSet<SYNCPROC> syncProcs = new HashSet<SYNCPROC>();
        readonly Dictionary<string, Queue<int>> handles = new Dictionary<string, Queue<int>>();
        readonly Dictionary<string, double> durations = new Dictionary<string, double>();
        readonly object initLock = new object();

        /// <summary>
        /// BASS が初期化済みかどうか。
        /// </summary>
        private bool initialised;
        /// <summary>
        /// BASS が初期化されている出力デバイスの識別子。デバイス切替の検出に使用します。
        /// </summary>
        private string initialisedDeviceId;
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
            lock (initLock)
            {
                if (disposed) return;
                disposed = true;
                ReleaseStreamsInternal();
                Bass.BASS_Stop();
                Bass.BASS_PluginFree(0);
                Bass.BASS_Free();
                initialised = false;
                initialisedDeviceId = null;
            }
        }

        public SoundManager()
        {
            EnsureDevice();
        }

        /// <summary>
        /// 現在のシステム既定の出力デバイスを BASS_Init に渡す device 番号として取得します。
        /// BASS は device = -1 を渡すと「システム既定デバイス」を使用するため、常に -1 を返します。
        /// 実際にどのデバイスが選択されたかは <see cref="GetDefaultDeviceId"/> で判定します。
        /// </summary>
        private static int GetDefaultDevice()
        {
            return -1;
        }

        /// <summary>
        /// 既定出力デバイスの識別子を取得します。デバイスの抜き差しや切替の検出に使用します。
        /// 有効な再生デバイスが無い場合は null を返します。
        /// </summary>
        private static string GetDefaultDeviceId()
        {
            var info = Bass.BASS_GetDeviceInfo(-1);
            if (info == null) return null;
            if ((info.flags & BASSDeviceInfo.BASS_DEVICE_ENABLED) == 0) return null;
            if ((info.flags & BASSDeviceInfo.BASS_DEVICE_INPUT) != 0) return null;
            return info.id ?? info.name ?? string.Empty;
        }

        /// <summary>
        /// BASS が現在のデフォルト出力デバイスで初期化されていることを保証します。
        /// デバイスが切り替わっている(例: ヘッドホンの抜き差し)場合は、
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

            string currentId = GetDefaultDeviceId();
            // デバイス ID が取得できない場合は初期化状態そのままで再初期化しない
            // (取得失敗を「切替」と誤検出して毎回再初期化するのを防ぐ)
            bool needsReinit = !initialised || (currentId != null && currentId != initialisedDeviceId);

            if (!needsReinit) return false;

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
                initialisedDeviceId = null;
                return false;
            }

            initialised = true;
            initialisedDeviceId = GetDefaultDeviceId();
            return true;
        }

        /// <summary>
        /// 現在 BASS が使用している出力デバイスの識別子を取得します。未初期化なら null。
        /// </summary>
        public string GetCurrentDeviceId()
        {
            lock (initLock) return initialisedDeviceId;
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

            foreach (string path in paths.Distinct())
            {
                if (!System.IO.File.Exists(path)) continue;
                try
                {
                    RegisterCore(path);
                }
                catch (Exception)
                {
                    // 1 つの音源が壊れていても他の音源の再生を妨げない
                }
            }
        }

        public void Register(string path)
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

                RegisterCore(path);
            }
        }

        /// <summary>
        /// ストリームを登録します。必ず initLock を保持した状態で呼び出してください。
        /// </summary>
        private void RegisterCore(string path)
        {
            lock (handles)
            {
                if (handles.ContainsKey(path)) return;
                int handle = GetHandle(path);
                long len = Bass.BASS_ChannelGetLength(handle);
                handles.Add(path, new Queue<int>());
                lock (durations) durations.Add(path, Bass.BASS_ChannelBytes2Seconds(handle, len));
            }
        }

        protected int GetHandle(string filepath)
        {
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
            Task.Run(() => PlayInternal(path, offset, volume, speed, requestId))
                .ContinueWith(p =>
                {
                    if (p.Exception != null)
                    {
                        Program.DumpExceptionTo(p.Exception, "sound_exception.json");
                        ExceptionThrown?.Invoke(this, EventArgs.Empty);
                    }
                });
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

                // 再生中の音がある場合はデバイス再初期化を行わない。
                // ここで再初期化すると再生中の音源が破棄され、プレビュー途中で音が止まってしまう。
                bool anythingPlaying;
                lock (playing) anythingPlaying = playing.Count > 0;
                if (!anythingPlaying && EnsureDeviceCore(out var releasedPaths))
                {
                    RebuildStreamsCore(releasedPaths);
                }

                // 再初期化などで登録が失われていたら、この場で作り直す
                bool registered;
                lock (handles) registered = handles.ContainsKey(path);
                if (!registered)
                {
                    if (!initialised)
                        throw new InvalidOperationException("the sound device is not available. error code: " + Bass.BASS_ErrorGetCode());
                    RegisterCore(path);
                }

                Queue<int> freelist;
                lock (handles)
                {
                    if (!handles.ContainsKey(path)) throw new InvalidOperationException("sound source was not registered.");
                    freelist = handles[path];
                }

                int handle;
                lock (freelist)
                {
                    if (freelist.Count > 0) handle = freelist.Dequeue();
                    else
                    {
                        handle = GetHandle(path);

                        var proc = new SYNCPROC((h, channel, data, user) =>
                        {
                            lock (freelist) freelist.Enqueue(handle);
                        });

                        int syncHandle;
                        syncHandle = Bass.BASS_ChannelSetSync(handle, BASSSync.BASS_SYNC_END, 0, proc, IntPtr.Zero);
                        if (syncHandle == 0) throw new InvalidOperationException("cannot set sync");
                        lock (syncProcs) syncProcs.Add(proc); // avoid GC
                    }
                }

                lock (playing) playing.Add(handle);
                Bass.BASS_ChannelSetPosition(handle, offset);
                Bass.BASS_ChannelSetAttribute(handle, BASSAttribute.BASS_ATTRIB_VOL, (float)volume);
                Bass.BASS_ChannelSetAttribute(handle, BASSAttribute.BASS_ATTRIB_TEMPO, (float)((speed - 1.0) * 100));
                Bass.BASS_ChannelPlay(handle, false);
            }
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

                lock (playing)
                {
                    foreach (int handle in playing)
                    {
                        Bass.BASS_ChannelStop(handle);
                    }
                    playing.Clear();
                }
            }
        }

        public double GetDuration(string path)
        {
            Register(path);
            double duration;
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
