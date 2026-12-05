using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace AlloyFramework.Audio
{
    public sealed partial class AudioManager : IUpdateable
    {
        private const int HISTORYLIMIT = 128; // 保留最近的终止状态供业务查询。
        private const int POOLLIMIT = 16; // 限制空闲发声对象占用。
        private static readonly AudioManager m_instance = new AudioManager(); // 全局业务入口。
        private readonly Dictionary<string, Cue> m_cues =
            new Dictionary<string, Cue>(StringComparer.Ordinal); // 已注册的音频键定义。
        private readonly Dictionary<long, Playback> m_playbacks = new Dictionary<long, Playback>(); // 活跃播放。
        private readonly Dictionary<long, AudioPlaybackInfo> m_history =
            new Dictionary<long, AudioPlaybackInfo>(); // 已完成播放。
        private readonly Queue<long> m_historyOrder = new Queue<long>(); // 历史淘汰顺序。
        private readonly HashSet<AudioScope> m_scopes = new HashSet<AudioScope>(); // 当前会话的作用域。
        private readonly Stack<AudioSource> m_sources = new Stack<AudioSource>(); // 可复用的发声对象。
        private readonly List<Playback> m_updateBuffer = new List<Playback>(); // 回调期间允许增删活跃播放。
        private CancellationTokenSource m_session; // 会话取消信号。
        private GameObject m_root; // 持久化发声对象根节点。
        private long m_nextID; // 跨会话单调递增的播放及作用域标识。
        private long m_bgmID; // 专用背景音乐入口当前管理的播放。
        private int m_pendingLoads; // 尚未完成资源交接的请求数。
        private bool m_shuttingDown; // 顺序关闭期间禁止新建会话。

        private AudioManager() { }

        public static AudioManager Instance => m_instance;
        public bool IsReady => m_session != null && m_root;
        public string BackendName => IsReady ? nameof(AudioSource) : null;
        public bool SupportsTimeline => IsReady;

        /// <summary>将业务键绑定到资源系统中的音频片段。</summary>
        /// <param name="key">业务音频键。</param>
        /// <param name="location">音频片段资源地址。</param>
        /// <param name="channel">所属音量分类。</param>
        /// <param name="loop">是否循环播放。</param>
        /// <param name="packageName">资源包名称，省略时使用默认包。</param>
        /// <exception cref="ArgumentException">键或资源地址为空，或已注册同名键。</exception>
        /// <exception cref="ArgumentOutOfRangeException">音量分类无效。</exception>
        /// <exception cref="InvalidOperationException">音频管理器尚未初始化。</exception>
        public void Register(string key, string location, EAudioVolumeChannel channel = EAudioVolumeChannel.SFX,
            bool loop = false, string packageName = null)
        {
            if (string.IsNullOrWhiteSpace(location))
            {
                throw new ArgumentException("音频资源地址不能为空。", nameof(location));
            }

            AddCue(key, new Cue(channel, loop, location, packageName ?? ResourceSettings.DefaultPackageName, null));
        }

        /// <summary>将业务键绑定到场景或配置直接引用的片段。</summary>
        /// <param name="key">业务音频键。</param>
        /// <param name="clip">Unity 音频片段，由调用方保持引用。</param>
        /// <param name="channel">所属音量分类。</param>
        /// <param name="loop">是否循环播放。</param>
        /// <exception cref="ArgumentException">键为空或已注册同名键。</exception>
        /// <exception cref="ArgumentNullException">音频片段为空。</exception>
        /// <exception cref="ArgumentOutOfRangeException">音量分类无效。</exception>
        /// <exception cref="InvalidOperationException">音频管理器尚未初始化。</exception>
        public void Register(string key, AudioClip clip, EAudioVolumeChannel channel = EAudioVolumeChannel.SFX,
            bool loop = false)
        {
            if (!clip) { throw new ArgumentNullException(nameof(clip)); }
            AddCue(key, new Cue(channel, loop, null, null, clip));
        }

        /// <summary>创建一组需要一起结束的播放和预加载的作用域。</summary>
        /// <param name="name">用于诊断的名称。</param>
        /// <returns>由业务释放的作用域。</returns>
        /// <exception cref="InvalidOperationException">音频管理器尚未初始化。</exception>
        public AudioScope CreateScope(string name = null)
        {
            RequireReady();
            AudioScope scope = new AudioScope(this, ++m_nextID, name);
            m_scopes.Add(scope);
            return scope;
        }

        /// <summary>加载音频片段，并将资源引用保留到作用域或音频会话结束。</summary>
        /// <param name="key">已注册的音频键。</param>
        /// <param name="scope">持有资源引用的作用域，省略时由当前会话持有。</param>
        /// <param name="cancellationToken">取消本次预加载的令牌。</param>
        /// <returns>预加载任务。</returns>
        /// <exception cref="InvalidOperationException">音频尚未初始化、键未注册或资源加载失败。</exception>
        /// <exception cref="ObjectDisposedException">作用域已经结束。</exception>
        /// <exception cref="OperationCanceledException">预加载被取消。</exception>
        public async UniTask PreloadAudioAsync(string key, AudioScope scope = null,
            CancellationToken cancellationToken = default)
        {
            RequireReady();
            ValidateScope(scope);
            if (string.IsNullOrWhiteSpace(key) || !m_cues.TryGetValue(key, out Cue cue))
            {
                throw new InvalidOperationException($"未注册音频键：{key}");
            }

            using CancellationTokenSource cancellation = LinkCancellation(scope, cancellationToken);
            await RetainClipAsync(cue, EAudioReadinessMode.LoadIfNeeded, cancellation.Token);
            if (cancellation.IsCancellationRequested)
            {
                cue.Release();
                cancellation.Token.ThrowIfCancellationRequested();
            }

            // 同一持有方只保留一份引用，避免重复预加载累积引用计数。
            if (scope != null)
            {
                scope.Track(cue);
                return;
            }

            if (cue.Pinned) { cue.Release(); }
            cue.Pinned = true;
        }

        /// <summary>按业务键请求播放，资源就绪后自动起播。</summary>
        /// <param name="key">已注册的音频键。</param>
        /// <returns>用于控制播放的标识。</returns>
        /// <exception cref="InvalidOperationException">音频管理器尚未初始化。</exception>
        /// <exception cref="ArgumentException">音频键为空。</exception>
        public long Play(string key) { return PlayAudio(key); }

        /// <summary>请求一次音频播放。</summary>
        /// <param name="key">已注册的音频键。</param>
        /// <param name="options">播放位置、起播时间和作用域等可选配置。</param>
        /// <param name="onStarted">提交起播或报告失败的回调。</param>
        /// <param name="cancellationToken">在起播之前取消本次请求的令牌。</param>
        /// <returns>可立即用于停止或查询的播放标识。</returns>
        /// <exception cref="InvalidOperationException">音频管理器尚未初始化。</exception>
        /// <exception cref="ArgumentException">音频键为空。</exception>
        /// <exception cref="ObjectDisposedException">作用域已经结束。</exception>
        public long PlayAudio(string key, AudioPlayOptions? options = null,
            Action<AudioStartResult> onStarted = null, CancellationToken cancellationToken = default)
        {
            Playback playback = RequestPlayback(key, options, onStarted, cancellationToken, false);
            return playback.ID;
        }

        /// <summary>请求播放并等待成功提交给 Unity。</summary>
        /// <param name="key">已注册的音频键。</param>
        /// <param name="options">播放位置、起播时间和作用域等可选配置。</param>
        /// <param name="cancellationToken">在起播之前取消本次请求的令牌。</param>
        /// <returns>成功起播的播放标识。</returns>
        /// <exception cref="InvalidOperationException">音频尚未初始化或未能起播。</exception>
        /// <exception cref="ArgumentException">音频键为空。</exception>
        /// <exception cref="ObjectDisposedException">作用域已经结束。</exception>
        /// <exception cref="OperationCanceledException">起播请求被取消。</exception>
        public async UniTask<long> PlayAudioAsync(string key, AudioPlayOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Playback playback = RequestPlayback(key, options, null, cancellationToken, false);
            AudioStartResult result = await playback.Start.Task;
            if (result.Result.Error == EAudioError.Cancelled) { throw new OperationCanceledException(); }
            if (!result.Result.IsSuccess) { throw new InvalidOperationException(result.Result.Message); }
            return result.PlayID;
        }

        /// <summary>切换由管理器控制的循环背景音乐。</summary>
        /// <param name="key">已注册的背景音乐键。</param>
        /// <param name="options">起播时间和作用域等可选配置。</param>
        /// <returns>新背景音乐播放的标识。</returns>
        /// <exception cref="InvalidOperationException">音频管理器尚未初始化。</exception>
        /// <exception cref="ArgumentException">音频键为空。</exception>
        /// <exception cref="ObjectDisposedException">作用域已经结束。</exception>
        public long PlayBGM(string key, AudioPlayOptions? options = null)
        {
            return RequestPlayback(key, options, null, default, true).ID;
        }

        /// <summary>停止由背景音乐入口控制的当前播放。</summary>
        public void StopBGM() { StopAudio(m_bgmID); }

        /// <summary>获取当前或最近结束的播放状态。</summary>
        /// <param name="playID">播放标识。</param>
        /// <param name="info">返回状态快照。</param>
        /// <returns>是否找到播放记录。</returns>
        public bool TryGetPlayback(long playID, out AudioPlaybackInfo info)
        {
            if (!m_playbacks.TryGetValue(playID, out Playback playback))
            {
                return m_history.TryGetValue(playID, out info);
            }

            info = playback.Snapshot;
            return true;
        }

        /// <summary>收集活跃播放与近期历史记录。</summary>
        /// <returns>当前播放与历史状态快照。</returns>
        public AudioPlaybackInfo[] GetPlaybackSnapshots()
        {
            AudioPlaybackInfo[] snapshots = new AudioPlaybackInfo[m_playbacks.Count + m_history.Count];
            int index = 0;
            foreach (Playback playback in m_playbacks.Values) { snapshots[index++] = playback.Snapshot; }
            foreach (long playID in m_historyOrder) { snapshots[index++] = m_history[playID]; }
            return snapshots;
        }

        internal void Initialize(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsReady) { return; }
            if (m_shuttingDown) { throw new InvalidOperationException("音频管理器正在关闭。"); }

            m_root = new GameObject("[AlloyFramework] Audio");
            UnityEngine.Object.DontDestroyOnLoad(m_root);
            m_session = new CancellationTokenSource();
        }

        internal async UniTask ShutdownAsync()
        {
            m_shuttingDown = true;
            try
            {
                ShutdownImmediately();
                while (m_pendingLoads > 0) { await UniTask.Yield(); }
            }
            finally
            {
                m_shuttingDown = false;
            }
        }

        internal void ShutdownImmediately()
        {
            CancellationTokenSource session = m_session;
            if (session == null) { return; }
            m_session = null;

            // 先终止所有请求，再释放预加载引用和发声对象。
            foreach (Playback playback in new List<Playback>(m_playbacks.Values))
            {
                Finish(playback, EAudioEndReason.Shutdown);
            }

            foreach (AudioScope scope in new List<AudioScope>(m_scopes)) { scope.Dispose(); }
            session.Cancel();
            session.Dispose();

            foreach (Cue cue in m_cues.Values)
            {
                if (cue.Pinned) { cue.Release(); }
            }

            m_cues.Clear();
            m_history.Clear();
            m_historyOrder.Clear();
            m_sources.Clear();
            if (m_root) { UnityEngine.Object.Destroy(m_root); }
            m_root = null;
        }

        internal void DisposeScope(AudioScope scope)
        {
            if (!m_scopes.Remove(scope)) { return; }
            foreach (Playback playback in new List<Playback>(m_playbacks.Values))
            {
                if (playback.Options.Scope == scope) { Finish(playback, EAudioEndReason.ScopeDisposed); }
            }
        }

        private void AddCue(string key, Cue cue)
        {
            RequireReady();
            ValidateKey(key);
            if (cue.Channel != EAudioVolumeChannel.BGM && cue.Channel != EAudioVolumeChannel.SFX)
            {
                throw new ArgumentOutOfRangeException("channel");
            }

            m_cues.Add(key, cue);
        }

        private void RequireReady()
        {
            if (!IsReady) { throw new InvalidOperationException("音频管理器尚未初始化。"); }
        }

        private static void ValidateKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) { throw new ArgumentException("音频键不能为空。", nameof(key)); }
        }

        private void ValidateScope(AudioScope scope)
        {
            if (scope != null && !m_scopes.Contains(scope)) { throw new ObjectDisposedException(nameof(AudioScope)); }
        }

        private CancellationTokenSource LinkCancellation(AudioScope scope, CancellationToken cancellationToken)
        {
            if (scope == null)
            {
                return CancellationTokenSource.CreateLinkedTokenSource(m_session.Token, cancellationToken);
            }

            return CancellationTokenSource.CreateLinkedTokenSource(m_session.Token, scope.Token, cancellationToken);
        }

        private async UniTask<AudioClip> RetainClipAsync(Cue cue, EAudioReadinessMode readiness,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AudioClip clip = cue.Clip;
            if (clip)
            {
                cue.Retain();
                return clip;
            }

            if (readiness == EAudioReadinessMode.RequireReady)
            {
                throw new InvalidOperationException("音频片段尚未预加载。");
            }

            // 并行请求共享第一个成功取得的租约；其他租约立即归还给资源系统。
            ++m_pendingLoads;
            IAssetHandle<AudioClip> handle = null;
            try
            {
                handle = await ResourceManager.Instance.LoadAssetAsync<AudioClip>(
                    cue.Location, cue.PackageName, cancellationToken: cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (handle == null || !handle.Asset)
                {
                    throw new InvalidOperationException($"无法加载音频片段：{cue.Location}");
                }

                if (cue.Handle == null)
                {
                    cue.Handle = handle;
                    handle = null;
                }

                clip = cue.Clip;
                cue.Retain();
                return clip;
            }
            finally
            {
                handle?.Dispose();
                --m_pendingLoads;
            }
        }

        internal sealed class Cue
        {
            private readonly AudioClip m_directClip; // 配置直接引用的音频片段。
            private int m_references; // 活跃播放和预加载持有的引用数。

            internal EAudioVolumeChannel Channel { get; }
            internal bool Loop { get; }
            internal string Location { get; }
            internal string PackageName { get; }
            internal bool Pinned { get; set; }
            internal IAssetHandle<AudioClip> Handle { get; set; }
            internal AudioClip Clip => m_directClip ? m_directClip : Handle?.Asset;

            internal Cue(EAudioVolumeChannel channel, bool loop, string location, string packageName, AudioClip clip)
            {
                Channel = channel;
                Loop = loop;
                Location = location;
                PackageName = packageName;
                m_directClip = clip;
            }

            internal void Retain() { ++m_references; }

            internal void Release()
            {
                if (--m_references != 0) { return; }
                IAssetHandle<AudioClip> handle = Handle;
                Handle = null;
                handle?.Dispose();
            }
        }
    }
}
