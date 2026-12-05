using System.Threading;
using Cysharp.Threading.Tasks;

namespace AlloyFramework.Audio
{
    internal sealed class AudioLifecycleManager : FrameworkSystem
    {
        /// <summary>创建音频管理器并注册每帧更新。</summary>
        /// <param name="context">当前框架上下文。</param>
        /// <param name="cancellationToken">用于取消音频初始化的令牌。</param>
        /// <returns>音频初始化任务。</returns>
        /// <exception cref="OperationCanceledException">初始化被取消。</exception>
        /// <exception cref="InvalidOperationException">上一音频会话仍在关闭。</exception>
        public override UniTask InitializeAsync(FrameworkContext context, CancellationToken cancellationToken)
        {
            AudioManager.Instance.Initialize(cancellationToken);
            GameLoop.Register(AudioManager.Instance);
            return UniTask.CompletedTask;
        }

        /// <summary>终止播放并等待正在进行的资源交接退出。</summary>
        /// <returns>音频关闭任务。</returns>
        public override async UniTask ShutdownAsync()
        {
            GameLoop.Unregister(AudioManager.Instance);
            await AudioManager.Instance.ShutdownAsync();
        }

        /// <summary>同步终止播放并释放已持有的音频资源。</summary>
        public override void Shutdown()
        {
            GameLoop.Unregister(AudioManager.Instance);
            AudioManager.Instance.ShutdownImmediately();
        }
    }
}
