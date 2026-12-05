using System;
using UnityEngine;

namespace AlloyFramework.Audio
{
    public enum EAudioReadinessMode { LoadIfNeeded, RequireReady }
    public enum EAudioPlaybackState { Requested, Preparing, Playing, Paused, Stopping, Ended, Failed }
    public enum EAudioEndReason { Completed, Stopped, ScopeDisposed, Shutdown, Unknown }
    public enum EAudioError
    { None, NotReady, UnknownKey, ResourceFailure, BackendFailure, UnsupportedCapability, Cancelled }
    public struct AudioPlayOptions
    {
        public AudioScope Scope { get; set; }
        public AudioEmitter Emitter { get; set; }
        public Vector3? Position { get; set; }
        public EAudioReadinessMode? ReadinessMode { get; set; }
        /// <summary>首次播放起点，单位毫秒，默认零；非零需要后端支持起点提交。</summary>
        public int StartTimeMs { get; set; }
        /// <summary>单次播放音量，范围为 0～1；未指定时使用 1。</summary>
        public float? Volume { get; set; }
    }

    public readonly struct AudioOperationResult
    {
        public bool IsSuccess => Error == EAudioError.None;
        public EAudioError Error { get; }
        public string Message { get; }

        /// <summary>创建音频操作结果。</summary>
        /// <param name="error">错误类型，None 表示成功。</param>
        /// <param name="message">错误上下文。</param>
        public AudioOperationResult(EAudioError error = EAudioError.None, string message = null)
        {
            Error = error;
            Message = message;
        }
    }

    public readonly struct AudioPlaybackInfo
    {
        public long PlayID { get; }
        public string Key { get; }
        public long ScopeID { get; }
        public EAudioPlaybackState State { get; }
        public EAudioEndReason EndReason { get; }
        public AudioOperationResult Result { get; }

        /// <summary>创建不可变播放快照。</summary>
        /// <param name="playID">框架播放标识。</param>
        /// <param name="key">事件名称。</param>
        /// <param name="scopeID">生命周期归属。</param>
        /// <param name="state">当前状态。</param>
        /// <param name="endReason">结束原因。</param>
        /// <param name="result">操作结果。</param>
        public AudioPlaybackInfo(long playID, string key, long scopeID, EAudioPlaybackState state,
            EAudioEndReason endReason, AudioOperationResult result)
        {
            PlayID = playID;
            Key = key;
            ScopeID = scopeID;
            State = state;
            EndReason = endReason;
            Result = result;
        }
    }

    public readonly struct AudioStartResult
    {
        public long PlayID { get; }
        public AudioOperationResult Result { get; }

        /// <summary>创建播放提交结果。</summary>
        /// <param name="playID">框架播放标识。</param>
        /// <param name="result">提交结果。</param>
        public AudioStartResult(long playID, AudioOperationResult result)
        {
            PlayID = playID;
            Result = result;
        }
    }

    public readonly struct AudioPlaybackNotification
    {
        public AudioPlaybackInfo Playback { get; }

        /// <summary>创建音频生命周期通知。</summary>
        /// <param name="playback">通知时的播放快照。</param>
        public AudioPlaybackNotification(AudioPlaybackInfo playback) { Playback = playback; }
    }

    public static class AudioEventNames
    {
        /// <summary>引擎已接受播放的消息名称。</summary>
        public const string STARTED = "Audio.Started";
        /// <summary>播放已结束的消息名称。</summary>
        public const string ENDED = "Audio.Ended";
        /// <summary>音频请求失败的消息名称。</summary>
        public const string FAILED = "Audio.Failed";
    }

    public sealed class AudioEmitter : IDisposable
    {
        private readonly bool m_hasTarget; // 区分固定坐标与已销毁的跟随目标。
        private bool m_disposed; // 显式释放空间发声对象。
        public Transform Target { get; }
        public Vector3 Position { get; }

        /// <summary>绑定持续跟随的空间发声目标。</summary>
        /// <param name="target">需要跟随的目标。</param>
        /// <exception cref="ArgumentNullException">目标不存在。</exception>
        public AudioEmitter(Transform target)
        {
            Target = target ? target : throw new ArgumentNullException(nameof(target));
            m_hasTarget = true;
        }

        internal AudioEmitter(Vector3 position) { Position = position; }
        public bool IsValid => !m_disposed && (!m_hasTarget || Target);
        public bool IsTransient => !m_hasTarget;

        /// <summary>释放发声对象，后端在原生声音退出后注销对象。</summary>
        public void Dispose() { m_disposed = true; }
    }

}
