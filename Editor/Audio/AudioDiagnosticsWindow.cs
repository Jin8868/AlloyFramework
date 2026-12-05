using AlloyFramework.Audio;
using UnityEditor;
using UnityEngine;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 在编辑器中查看和手动调试框架原生音频播放与音量状态。
    /// </summary>
    internal sealed class AudioDiagnosticsWindow : EditorWindow
    {
        private string m_audioKey = string.Empty; // 手动触发播放的业务音频键。
        private Vector2 m_scrollPosition; // 播放列表滚动位置。

        [MenuItem("★AlloyFramework★/音频/音频调试面板")]
        private static void OpenWindow()
        {
            GetWindow<AudioDiagnosticsWindow>("框架音频");
        }

        private void OnInspectorUpdate()
        {
            Repaint();
        }

        private void OnGUI()
        {
            AudioManager manager = AudioManager.Instance;
            EditorGUILayout.LabelField("后端", manager.BackendName ?? "尚未初始化");
            EditorGUILayout.LabelField("就绪", manager.IsReady.ToString());
            m_audioKey = EditorGUILayout.TextField("音频键", m_audioKey);

            // 仅在运行时音频系统就绪后开放手动控制。
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !manager.IsReady))
            {
                DrawChannelVolume(manager, EAudioVolumeChannel.Master, "总音量");
                DrawChannelVolume(manager, EAudioVolumeChannel.BGM, "BGM 音量");
                DrawChannelVolume(manager, EAudioVolumeChannel.SFX, "音效音量");

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("播放音效") && !string.IsNullOrWhiteSpace(m_audioKey))
                    {
                        manager.PlayAudio(m_audioKey);
                    }

                    if (GUILayout.Button("播放 BGM") && !string.IsNullOrWhiteSpace(m_audioKey))
                    {
                        manager.PlayBGM(m_audioKey);
                    }

                    if (GUILayout.Button("停止 BGM"))
                    {
                        manager.StopBGM();
                    }
                }
            }

            // 展示活跃实例与最近结束的播放快照。
            m_scrollPosition = EditorGUILayout.BeginScrollView(m_scrollPosition);
            foreach (AudioPlaybackInfo playback in manager.GetPlaybackSnapshots())
            {
                DrawPlaybackSnapshot(manager, playback);
            }

            EditorGUILayout.EndScrollView();
        }

        private static void DrawPlaybackSnapshot(AudioManager manager, AudioPlaybackInfo playback)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"{playback.PlayID} | {playback.Key} | Scope={playback.ScopeID}");
                string positionText = manager.TryGetAudioPosition(playback.PlayID, out int timeMs)
                    ? $" | 进度={timeMs} ms"
                    : string.Empty;
                EditorGUILayout.LabelField(
                    $"{playback.State} | {playback.EndReason} | {playback.Result.Error}{positionText}");

                if (!playback.Result.IsSuccess && !string.IsNullOrEmpty(playback.Result.Message))
                {
                    EditorGUILayout.HelpBox(playback.Result.Message, MessageType.Error);
                }

                if (!manager.TryGetVolume(playback.PlayID, out float volume))
                {
                    return;
                }

                float selectedVolume = EditorGUILayout.Slider("单次音量", volume, 0f, 1f);
                if (!Mathf.Approximately(selectedVolume, volume))
                {
                    manager.SetVolume(playback.PlayID, selectedVolume);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("暂停"))
                    {
                        manager.PauseAudio(playback.PlayID);
                    }

                    if (GUILayout.Button("恢复"))
                    {
                        manager.ResumeAudio(playback.PlayID);
                    }

                    if (GUILayout.Button("停止"))
                    {
                        manager.StopAudio(playback.PlayID);
                    }
                }
            }
        }

        private static void DrawChannelVolume(AudioManager manager, EAudioVolumeChannel channel, string label)
        {
            float volume = manager.GetVolume(channel);
            float selectedVolume = EditorGUILayout.Slider(label, volume, 0f, 1f);
            if (!Mathf.Approximately(selectedVolume, volume))
            {
                manager.SetVolume(channel, selectedVolume);
            }
        }
    }
}
