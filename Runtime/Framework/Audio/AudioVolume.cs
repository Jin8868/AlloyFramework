using System;

namespace AlloyFramework.Audio
{
    public enum EAudioVolumeChannel
    {
        Master,
        BGM,
        SFX
    }

    public sealed partial class AudioManager
    {
        private float m_masterVolume = 1; // 所有播放实例的主音量。
        private float m_bgmVolume = 1; // 背景音乐音量。
        private float m_sfxVolume = 1; // 音效音量。

        /// <summary>设置所有播放实例的主音量。</summary>
        /// <param name="volume">0 到 1 的音量。</param>
        /// <returns>音量设置结果。</returns>
        /// <exception cref="ArgumentOutOfRangeException">音量不在 0 到 1 范围内。</exception>
        public AudioOperationResult SetMasterVolume(float volume)
        {
            return SetVolume(EAudioVolumeChannel.Master, volume);
        }

        /// <summary>获取主音量。</summary>
        /// <returns>当前主音量。</returns>
        public float GetMasterVolume() { return m_masterVolume; }

        /// <summary>设置背景音乐音量。</summary>
        /// <param name="volume">0 到 1 的音量。</param>
        /// <returns>音量设置结果。</returns>
        /// <exception cref="ArgumentOutOfRangeException">音量不在 0 到 1 范围内。</exception>
        public AudioOperationResult SetBGMVolume(float volume) { return SetVolume(EAudioVolumeChannel.BGM, volume); }

        /// <summary>获取背景音乐音量。</summary>
        /// <returns>当前背景音乐音量。</returns>
        public float GetBGMVolume() { return m_bgmVolume; }

        /// <summary>设置音效音量。</summary>
        /// <param name="volume">0 到 1 的音量。</param>
        /// <returns>音量设置结果。</returns>
        /// <exception cref="ArgumentOutOfRangeException">音量不在 0 到 1 范围内。</exception>
        public AudioOperationResult SetSFXVolume(float volume) { return SetVolume(EAudioVolumeChannel.SFX, volume); }

        /// <summary>获取音效音量。</summary>
        /// <returns>当前音效音量。</returns>
        public float GetSFXVolume() { return m_sfxVolume; }

        /// <summary>设置音量分类，并立即应用到活跃播放。</summary>
        /// <param name="channel">音量分类。</param>
        /// <param name="volume">0 到 1 的音量。</param>
        /// <returns>音量设置结果。</returns>
        /// <exception cref="ArgumentOutOfRangeException">音量分类或音量值无效。</exception>
        public AudioOperationResult SetVolume(EAudioVolumeChannel channel, float volume)
        {
            ValidateVolume(volume);
            switch (channel)
            {
                case EAudioVolumeChannel.Master: m_masterVolume = volume; break;
                case EAudioVolumeChannel.BGM: m_bgmVolume = volume; break;
                case EAudioVolumeChannel.SFX: m_sfxVolume = volume; break;
                default: throw new ArgumentOutOfRangeException(nameof(channel));
            }

            foreach (Playback playback in m_playbacks.Values) { ApplyVolume(playback); }
            return default;
        }

        /// <summary>获取当前音量分类的音量。</summary>
        /// <param name="channel">音量分类。</param>
        /// <returns>0 到 1 的音量。</returns>
        /// <exception cref="ArgumentOutOfRangeException">音量分类无效。</exception>
        public float GetVolume(EAudioVolumeChannel channel)
        {
            switch (channel)
            {
                case EAudioVolumeChannel.Master: return m_masterVolume;
                case EAudioVolumeChannel.BGM: return m_bgmVolume;
                case EAudioVolumeChannel.SFX: return m_sfxVolume;
                default: throw new ArgumentOutOfRangeException(nameof(channel));
            }
        }

        /// <summary>设置单个播放实例的独立音量。</summary>
        /// <param name="playID">播放标识。</param>
        /// <param name="volume">0 到 1 的音量。</param>
        /// <returns>音量设置结果。</returns>
        /// <exception cref="ArgumentOutOfRangeException">音量不在 0 到 1 范围内。</exception>
        public AudioOperationResult SetVolume(long playID, float volume)
        {
            ValidateVolume(volume);
            if (!m_playbacks.TryGetValue(playID, out Playback playback))
            {
                return new AudioOperationResult(EAudioError.NotReady, "播放实例已结束或不存在。");
            }

            playback.Volume = volume;
            ApplyVolume(playback);
            return default;
        }

        /// <summary>获取播放实例的独立音量。</summary>
        /// <param name="playID">播放标识。</param>
        /// <returns>当前实例音量。实例不存在时返回默认音量 1。</returns>
        public float GetVolume(long playID) { return TryGetVolume(playID, out float volume) ? volume : 1; }

        /// <summary>查询播放实例的独立音量。</summary>
        /// <param name="playID">播放标识。</param>
        /// <param name="volume">返回实例音量。</param>
        /// <returns>是否找到活跃播放。</returns>
        public bool TryGetVolume(long playID, out float volume)
        {
            bool found = m_playbacks.TryGetValue(playID, out Playback playback);
            volume = found ? playback.Volume : 1;
            return found;
        }

        private void ApplyVolume(Playback playback)
        {
            if (!playback.Source) { return; }
            float category = playback.IsBGM ? m_bgmVolume : GetVolume(playback.Cue.Channel);
            float fade = playback.State == EAudioPlaybackState.Stopping
                ? playback.FadeRemaining / playback.FadeDuration : 1;
            playback.Source.volume = m_masterVolume * category * playback.Volume * fade;
        }

        private static void ValidateVolume(float volume)
        {
            if (!(volume >= 0 && volume <= 1)) { throw new ArgumentOutOfRangeException(nameof(volume)); }
        }
    }
}
