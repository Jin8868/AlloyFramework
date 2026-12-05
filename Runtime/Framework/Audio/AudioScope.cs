using System;
using System.Collections.Generic;
using System.Threading;

namespace AlloyFramework.Audio
{
    public sealed class AudioScope : IDisposable
    {
        private readonly AudioManager m_manager; // 持有此作用域的音频管理器。
        private readonly HashSet<AudioManager.Cue> m_cues = new HashSet<AudioManager.Cue>(); // 预加载的片段。
        private readonly CancellationTokenSource m_cancellation = new CancellationTokenSource(); // 取消预加载。

        public long ID { get; }
        public string Name { get; }
        public bool IsDisposed { get; private set; }
        internal CancellationToken Token => m_cancellation.Token;

        internal AudioScope(AudioManager manager, long id, string name)
        {
            m_manager = manager;
            ID = id;
            Name = name;
        }

        /// <summary>停止作用域内的播放，取消准备工作并释放预加载的资源。</summary>
        public void Dispose()
        {
            if (IsDisposed) { return; }
            IsDisposed = true;

            m_manager.DisposeScope(this);
            m_cancellation.Cancel();
            foreach (AudioManager.Cue cue in m_cues) { cue.Release(); }
            m_cues.Clear();
            m_cancellation.Dispose();
        }

        internal void Track(AudioManager.Cue cue)
        {
            if (!m_cues.Add(cue)) { cue.Release(); }
        }
    }
}
