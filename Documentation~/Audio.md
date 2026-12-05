# 框架音频（Unity AudioSource）

框架内置轻量级原生音频模块，直接基于 Unity `AudioSource` 与 `AudioClip` 工作，无需第三方音频中间件，兼容桌面、移动端、WebGL 与微信小游戏。

## 生命周期与注册

音频系统由 `FrameworkStartupPipeline` 中的 `AudioLifecycleManager` 自动初始化和逆序关闭，持久化根节点为 `[AlloyFramework] Audio`。

业务在启动阶段将业务音频键注册到 `AudioManager.Instance`：

```csharp
// 绑定 YooAsset 资源包中的 AudioClip（按需加载并引用计数）
AudioManager.Instance.Register("ui.click", "Audio/SFX/Click", EAudioVolumeChannel.SFX);
AudioManager.Instance.Register("bgm.main", "Audio/BGM/MainTheme", EAudioVolumeChannel.BGM, loop: true);

// 或直接绑定已持有的 AudioClip
AudioManager.Instance.Register("ui.pop", directClip, EAudioVolumeChannel.SFX);
```

## 预加载与作用域

- `CreateScope(name)`：创建 `AudioScope`，在界面或关卡退出时 `Dispose()`，自动停止该作用域内的播放并释放预加载引用。
- `PreloadAudioAsync(key, scope, cancellationToken)`：提前加载 `AudioClip`，引用保留至 `scope` 释放或音频会话关闭。

## 播放、进度与音量控制

- **播放**：`Play(key)`、`PlayAudio(key, options, onStarted, cancellationToken)`、`PlayAudioAsync(...)`
- **背景音乐**：`PlayBGM(key, options)`（自动切换并停止上一首托管 BGM）、`StopBGM()`
- **实例控制**：`PauseAudio(playID)`、`ResumeAudio(playID)`、`StopAudio(playID, fadeOutSeconds)`、`SeekAudio(playID, timeMs)`、`TryGetAudioPosition(playID, out timeMs)`
- **空间发声**：在 `AudioPlayOptions` 中传入固定 `Position` 或跟随 `Transform` 的 `AudioEmitter`
- **音量**：支持 `Master`、`BGM`、`SFX` 三通道音量（`SetVolume` / `GetVolume`）与单次播放实例音量（`SetVolume(playID, volume)`）
- **事件通知**：通过 `EventSystem` 派发 `Audio.Started`、`Audio.Ended`、`Audio.Failed`（载荷为 `AudioPlaybackNotification`）

## 编辑器调试

通过菜单 `★AlloyFramework★/音频/音频调试面板` 打开调试窗口，可在运行期实时调节三通道与单实例音量、手动触发音效/BGM、查看活跃播放进度与近期结束历史。
