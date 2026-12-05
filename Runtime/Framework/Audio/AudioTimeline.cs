using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace AlloyFramework.Audio
{
    public sealed partial class AudioManager
    {
        /// <summary>停止指定播放，包括尚未完成的起播请求。</summary>
        /// <param name="playID">播放标识。</param>
        /// <param name="fadeOutSeconds">活跃播放的淡出时间，单位为秒。</param>
        /// <returns>是否找到活跃播放。</returns>
        public bool StopAudio(long playID, float fadeOutSeconds = 0)
        {
            if (!m_playbacks.TryGetValue(playID, out Playback playback)) { return false; }

            if (playback.State == EAudioPlaybackState.Playing && fadeOutSeconds > 0 &&
                !float.IsInfinity(fadeOutSeconds))
            {
                playback.State = EAudioPlaybackState.Stopping;
                playback.FadeDuration = fadeOutSeconds;
                playback.FadeRemaining = fadeOutSeconds;
                return true;
            }

            Finish(playback, EAudioEndReason.Stopped);
            return true;
        }

        /// <summary>暂停指定播放并保留进度。</summary>
        /// <param name="playID">播放标识。</param>
        /// <returns>是否已暂停。</returns>
        public bool PauseAudio(long playID)
        {
            if (!m_playbacks.TryGetValue(playID, out Playback playback) || !playback.Source) { return false; }
            if (playback.State == EAudioPlaybackState.Paused) { return true; }
            if (playback.State != EAudioPlaybackState.Playing || !playback.Source.isPlaying) { return false; }

            playback.Source.Pause();
            playback.State = EAudioPlaybackState.Paused;
            return true;
        }

        /// <summary>从暂停位置恢复指定播放。</summary>
        /// <param name="playID">播放标识。</param>
        /// <returns>是否已恢复播放。</returns>
        public bool ResumeAudio(long playID)
        {
            if (!m_playbacks.TryGetValue(playID, out Playback playback) || !playback.Source) { return false; }
            if (playback.State == EAudioPlaybackState.Playing) { return true; }
            if (playback.State != EAudioPlaybackState.Paused) { return false; }

            playback.Source.UnPause();
            playback.State = EAudioPlaybackState.Playing;
            return true;
        }

        /// <summary>将已起播的实例移动到指定时间。</summary>
        /// <param name="playID">播放标识。</param>
        /// <param name="timeMs">目标时间，单位为毫秒，超出长度时定位到最后一个样本。</param>
        /// <returns>是否应用了定位。</returns>
        public bool SeekAudio(long playID, int timeMs)
        {
            if (timeMs < 0 || !TryGetPositionSource(playID, out AudioSource source)) { return false; }
            source.timeSamples = ToSample(source.clip, timeMs);
            return true;
        }

        /// <summary>读取活跃播放的当前进度。</summary>
        /// <param name="playID">播放标识。</param>
        /// <param name="timeMs">返回当前位置，单位为毫秒。</param>
        /// <returns>实例是否保有可读的播放位置。</returns>
        public bool TryGetAudioPosition(long playID, out int timeMs)
        {
            timeMs = 0;
            if (!TryGetPositionSource(playID, out AudioSource source)) { return false; }
            timeMs = (int)(source.timeSamples * 1000L / source.clip.frequency);
            return true;
        }

        /// <summary>更新空间位置、淡出与自然结束的实例。</summary>
        /// <param name="deltaTime">受时间缩放影响的帧间隔。</param>
        /// <param name="unscaledDeltaTime">用于淡出的实际帧间隔。</param>
        public void OnUpdate(float deltaTime, float unscaledDeltaTime)
        {
            // 结束通知可能引发新的播放或停止其他实例，遍历独立快照。
            m_updateBuffer.AddRange(m_playbacks.Values);
            try
            {
                foreach (Playback playback in m_updateBuffer)
                {
                    if (!playback.Source || playback.State == EAudioPlaybackState.Paused) { continue; }
                    AudioEmitter emitter = playback.Options.Emitter;
                    if (emitter != null)
                    {
                        if (!emitter.IsValid)
                        {
                            Finish(playback, EAudioEndReason.Stopped);
                            continue;
                        }

                        if (emitter.Target) { playback.Source.transform.position = emitter.Target.position; }
                    }

                    if (!playback.Source.isPlaying && !AudioListener.pause)
                    {
                        EAudioEndReason reason = playback.State == EAudioPlaybackState.Stopping
                            ? EAudioEndReason.Stopped : EAudioEndReason.Completed;
                        Finish(playback, reason);
                        continue;
                    }

                    if (playback.State != EAudioPlaybackState.Stopping) { continue; }
                    playback.FadeRemaining -= unscaledDeltaTime;
                    if (playback.FadeRemaining <= 0) { Finish(playback, EAudioEndReason.Stopped); }
                    else { ApplyVolume(playback); }
                }
            }
            finally
            {
                m_updateBuffer.Clear();
            }
        }

        private Playback RequestPlayback(string key, AudioPlayOptions? options, Action<AudioStartResult> onStarted,
            CancellationToken cancellationToken, bool isBGM)
        {
            RequireReady();
            ValidateKey(key);
            AudioPlayOptions effective = options.GetValueOrDefault();
            ValidateScope(effective.Scope);
            float volume = effective.Volume ?? 1;
            ValidateVolume(volume);
            if (effective.StartTimeMs < 0) { throw new ArgumentOutOfRangeException(nameof(options)); }

            m_cues.TryGetValue(key, out Cue cue);
            Playback playback = new Playback
            {
                ID = ++m_nextID,
                Key = key,
                Cue = cue,
                Options = effective,
                Volume = volume,
                IsBGM = isBGM,
                Callback = onStarted,
                State = EAudioPlaybackState.Preparing,
                Cancellation = LinkCancellation(effective.Scope, cancellationToken)
            };

            m_playbacks.Add(playback.ID, playback);
            if (isBGM && cue != null)
            {
                long previousID = m_bgmID;
                m_bgmID = playback.ID;
                StopAudio(previousID);
            }

            PreparePlaybackAsync(playback).Forget();
            return playback;
        }

        private async UniTask PreparePlaybackAsync(Playback playback)
        {
            CancellationTokenSource cancellation = playback.Cancellation;
            try
            {
                cancellation.Token.ThrowIfCancellationRequested();
                if (playback.Cue == null)
                {
                    Finish(playback, EAudioEndReason.Unknown,
                        new AudioOperationResult(EAudioError.UnknownKey, $"未注册音频键：{playback.Key}"));
                    return;
                }

                EAudioReadinessMode readiness = playback.Options.ReadinessMode ?? EAudioReadinessMode.LoadIfNeeded;
                if (readiness == EAudioReadinessMode.RequireReady && !playback.Cue.Clip)
                {
                    Finish(playback, EAudioEndReason.Unknown,
                        new AudioOperationResult(EAudioError.NotReady, $"音频尚未预加载：{playback.Key}"));
                    return;
                }

                // 资源加载可以跨帧；在访问场景前再次验证请求与发声目标。
                AudioClip clip = await RetainClipAsync(playback.Cue, readiness, cancellation.Token);
                if (cancellation.IsCancellationRequested)
                {
                    playback.Cue.Release();
                    cancellation.Token.ThrowIfCancellationRequested();
                }

                playback.HasClip = true;
                AudioEmitter emitter = playback.Options.Emitter;
                if (emitter != null && !emitter.IsValid)
                {
                    Finish(playback, EAudioEndReason.Stopped,
                        new AudioOperationResult(EAudioError.Cancelled, "发声目标已释放。"));
                    return;
                }

                StartPlayback(playback, clip);
            }
            catch (OperationCanceledException)
            {
                Finish(playback, EAudioEndReason.Stopped,
                    new AudioOperationResult(EAudioError.Cancelled, "音频请求已取消。"));
            }
            catch (Exception exception)
            {
                EAudioError error = playback.HasClip ? EAudioError.BackendFailure : EAudioError.ResourceFailure;
                Finish(playback, EAudioEndReason.Unknown, new AudioOperationResult(error, exception.Message));
            }
            finally
            {
                playback.Cancellation = null;
                cancellation.Dispose();
            }
        }

        private void StartPlayback(Playback playback, AudioClip clip)
        {
            // 每个实例独立占用发声对象，确保暂停、定位与音量互不影响。
            AudioSource source = RentSource();
            playback.Source = source;
            source.clip = clip;
            source.loop = playback.IsBGM || playback.Cue.Loop;
            AudioEmitter emitter = playback.Options.Emitter;
            Vector3? position = playback.Options.Position;
            source.spatialBlend = emitter != null || position.HasValue ? 1 : 0;
            source.transform.position = emitter?.Target ? emitter.Target.position
                : emitter?.Position ?? position ?? Vector3.zero;
            ApplyVolume(playback);
            source.timeSamples = ToSample(clip, playback.Options.StartTimeMs);
            source.Play();
            playback.State = EAudioPlaybackState.Playing;
            Publish(AudioEventNames.STARTED, playback.Snapshot);
            NotifyStart(playback, default);
        }

        private AudioSource RentSource()
        {
            while (m_sources.Count > 0)
            {
                AudioSource source = m_sources.Pop();
                if (source) { return source; }
            }

            GameObject sourceObject = new GameObject("AudioSource");
            sourceObject.transform.SetParent(m_root.transform, false);
            AudioSource created = sourceObject.AddComponent<AudioSource>();
            created.playOnAwake = false;
            return created;
        }

        private void ReturnSource(AudioSource source)
        {
            if (!source) { return; }
            source.Stop();
            source.clip = null;
            if (IsReady && m_sources.Count < POOLLIMIT) { m_sources.Push(source); }
            else { UnityEngine.Object.Destroy(source.gameObject); }
        }

        private bool TryGetPositionSource(long playID, out AudioSource source)
        {
            source = null;
            if (!m_playbacks.TryGetValue(playID, out Playback playback) || !playback.Source ||
                !playback.Source.clip ||
                (!playback.Source.isPlaying && playback.State != EAudioPlaybackState.Paused && !AudioListener.pause))
            {
                return false;
            }

            source = playback.Source;
            return true;
        }

        private static int ToSample(AudioClip clip, int timeMs)
        {
            long sample = timeMs * (long)clip.frequency / 1000;
            return (int)Math.Min(sample, Math.Max(0, clip.samples - 1));
        }

        private void Finish(Playback playback, EAudioEndReason reason, AudioOperationResult result = default)
        {
            if (!m_playbacks.Remove(playback.ID)) { return; }

            // 释放实例和片段后再发出通知，允许订阅者立即发起新的播放。
            bool preparing = playback.State == EAudioPlaybackState.Preparing;
            playback.State = result.IsSuccess ? EAudioPlaybackState.Ended : EAudioPlaybackState.Failed;
            playback.EndReason = reason;
            playback.Result = result;
            if (playback.ID == m_bgmID) { m_bgmID = 0; }
            ReturnSource(playback.Source);
            playback.Source = null;
            if (playback.HasClip)
            {
                playback.HasClip = false;
                playback.Cue.Release();
            }

            AudioPlaybackInfo snapshot = playback.Snapshot;
            m_history.Add(playback.ID, snapshot);
            m_historyOrder.Enqueue(playback.ID);
            if (m_historyOrder.Count > HISTORYLIMIT) { m_history.Remove(m_historyOrder.Dequeue()); }
            if (preparing)
            {
                playback.Cancellation?.Cancel();
                AudioOperationResult startResult = result.IsSuccess
                    ? new AudioOperationResult(EAudioError.Cancelled, "音频在起播前已停止。") : result;
                NotifyStart(playback, startResult);
            }

            Publish(result.IsSuccess ? AudioEventNames.ENDED : AudioEventNames.FAILED, snapshot);
            if (!result.IsSuccess && result.Error != EAudioError.Cancelled)
            {
                AlloyDebug.Error($"[Audio] {playback.Key} ({playback.ID}): {result.Message}");
            }
        }

        private static void NotifyStart(Playback playback, AudioOperationResult result)
        {
            AudioStartResult startResult = new AudioStartResult(playback.ID, result);
            Action<AudioStartResult> callback = playback.Callback;
            playback.Callback = null;
            playback.Start.TrySetResult(startResult);
            try { callback?.Invoke(startResult); }
            catch (Exception exception) { AlloyDebug.Error(exception); }
        }

        private static void Publish(string key, AudioPlaybackInfo playback)
        {
            try { EventSystem.Instance.SendEvent(key, new AudioPlaybackNotification(playback)); }
            catch (Exception exception) { AlloyDebug.Error(exception); }
        }

        private sealed class Playback
        {
            internal long ID;
            internal string Key;
            internal Cue Cue;
            internal AudioPlayOptions Options;
            internal bool HasClip;
            internal bool IsBGM;
            internal AudioSource Source;
            internal float Volume;
            internal float FadeDuration;
            internal float FadeRemaining;
            internal Action<AudioStartResult> Callback;
            internal CancellationTokenSource Cancellation;
            internal EAudioPlaybackState State;
            internal EAudioEndReason EndReason = EAudioEndReason.Unknown;
            internal AudioOperationResult Result;
            internal readonly UniTaskCompletionSource<AudioStartResult> Start =
                new UniTaskCompletionSource<AudioStartResult>();

            internal AudioPlaybackInfo Snapshot =>
                new AudioPlaybackInfo(ID, Key, Options.Scope?.ID ?? 0, State, EndReason, Result);
        }
    }
}
