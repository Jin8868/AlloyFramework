using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlloyFramework.Ads
{
    /// <summary>管理小游戏广告、加载界面和激励回调。请在 Unity 主线程调用。</summary>
    public sealed class AdManager : FrameworkSystem, IAdService, IUpdateable
    {
        private const float LOADTIMEOUT = 15f; // 等待平台加载或展示广告的时限。
        private const float PLAYTIMEOUT = 300f; // 平台关闭事件丢失时回收活动请求的时限。
        private const float SIMULATIONDELAY = 1.2f; // 模拟器首次加载广告的时长。
        private const string DEFAULTSHORTVIDEOID = "reward_15s"; // 15 秒激励视频默认广告位标识。
        private const string DEFAULTLONGVIDEOID = "reward_30s"; // 30 秒激励视频默认广告位标识。
        private static bool m_isRewardedVideoEnabled = true; // 全局激励视频开关，关闭时自动隐藏全部广告按钮。
        private static string m_shortRewardedVideoID = DEFAULTSHORTVIDEOID; // 15 秒激励视频配置广告位。
        private static string m_longRewardedVideoID = DEFAULTLONGVIDEOID; // 30 秒激励视频配置广告位。
        private static Font m_overlayFont; // 外部可选注入的广告加载弹窗字体。
        private Action<bool> m_rewardCallback; // 当前激励广告唯一待结算的回调。
        private AdOverlay m_overlay; // 用于拦截游戏界面输入的广告界面。
        private string m_bannerID; // 当前场景要求展示的横幅广告标识。
        private string m_simulatedRewardID; // 开发模拟器已缓存的激励广告标识。
        private EAdFormat m_activeFormat; // 占用全屏广告通道的广告类型。
        private float m_startedAt; // 当前全屏广告请求开始的实时时间。
        private float m_deadline; // 当前加载或播放阶段的截止时间。
        private bool m_isOpeningCached; // 广告物料是否已就绪并处于拉起原生播放器阶段。
        private bool m_isPlaying; // 平台已开始播放或开发模拟器已打开。
        private bool m_isReady; // 当前服务是否接受新广告请求。

        internal AdManager()
        {
        }

        /// <summary>框架启动后可使用的广告服务。</summary>
        public static AdManager Instance { get; private set; }

        /// <summary>全局激励视频开关变更事件，参数为最新开关状态。</summary>
        public static event Action<bool> RewardedVideoEnabledChanged;

        /// <summary>当前全局激励视频是否处于开启状态。</summary>
        public static bool IsRewardedVideoEnabled => m_isRewardedVideoEnabled;

        /// <summary>外部注入的广告加载弹窗字体，为空时自动回退系统字体。</summary>
        internal static Font OverlayFont => m_overlayFont;

        /// <summary>设置全局激励视频开关，关闭时将自动隐藏所有挂载 UIAdButton 的广告按钮。</summary>
        /// <param name="enabled">true 为开启激励视频，false 为全局关闭并隐藏按钮。</param>
        public static void SetRewardedVideoEnabled(bool enabled)
        {
            if (m_isRewardedVideoEnabled == enabled)
            {
                return;
            }

            m_isRewardedVideoEnabled = enabled;
            Action<bool> handler = RewardedVideoEnabledChanged;
            if (handler != null)
            {
                handler(enabled);
            }
        }

        /// <summary>配置指定时长档位的默认激励视频广告单元标识。</summary>
        /// <param name="duration">激励视频时长档位。</param>
        /// <param name="adUnitID">平台广告单元标识。</param>
        public static void SetRewardedVideoID(ERewardVideoDuration duration, string adUnitID)
        {
            string normalized = string.IsNullOrWhiteSpace(adUnitID)
                ? (duration == ERewardVideoDuration.Short15s ? DEFAULTSHORTVIDEOID : DEFAULTLONGVIDEOID)
                : adUnitID;
            if (duration == ERewardVideoDuration.Short15s)
            {
                m_shortRewardedVideoID = normalized;
            }
            else
            {
                m_longRewardedVideoID = normalized;
            }
        }

        /// <summary>获取指定时长档位对应的默认激励视频广告单元标识。</summary>
        /// <param name="duration">激励视频时长档位。</param>
        /// <returns>对应的广告单元标识。</returns>
        public static string GetRewardedVideoID(ERewardVideoDuration duration)
        {
            return duration == ERewardVideoDuration.Short15s
                ? m_shortRewardedVideoID
                : m_longRewardedVideoID;
        }

        /// <summary>设置广告加载进度弹窗使用的字体，用于小游戏环境显式指定中文字体。</summary>
        /// <param name="font">要使用的字体资源；传入 null 时恢复默认回退策略。</param>
        public static void SetOverlayFont(Font font)
        {
            m_overlayFont = font;
        }

        /// <summary>
        /// 初始化广告服务并注册主循环与场景切换回调。
        /// </summary>
        /// <param name="context">当前框架上下文。</param>
        /// <param name="cancellationToken">用于取消初始化的令牌。</param>
        /// <returns>初始化完成的任务。</returns>
        /// <exception cref="OperationCanceledException">初始化已取消。</exception>
        public override UniTask InitializeAsync(FrameworkContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GameLoop.Register(this);
            SceneManager.activeSceneChanged += HandleSceneChanged;
            m_isReady = true;
            Instance = this;
            return UniTask.CompletedTask;
        }

        /// <summary>
        /// 停止接收新广告请求并清理当前活动广告实例。
        /// </summary>
        public override void Shutdown()
        {
            if (!m_isReady) return;

            // 先停止接收新请求，避免业务回调在释放过程中再次创建广告。
            m_isReady = false;
            if (ReferenceEquals(Instance, this)) Instance = null;
            SceneManager.activeSceneChanged -= HandleSceneChanged;
            GameLoop.Unregister(this);
            ResetAds();
        }

        /// <summary>
        /// 展示指定广告位的插屏广告。
        /// </summary>
        /// <param name="id">平台广告单元标识。</param>
        public void ShowInterstitial(string id)
        {
            if (!CanStart(id)) return;

            // 开发模拟仅作用于编辑器和受支持平台的开发包。
            PrepareFullscreen(EAdFormat.Interstitial);
            try
            {
                if (AdPlatform.IsSimulation)
                {
                    EnterPlayback();
                    m_overlay = AdOverlay.CreateInterstitial(CloseSimulation);
                    return;
                }

                if (AdPlatform.StartInterstitial(id) == EAdStatus.Failed) CompleteFullscreen(false);
            }
            catch (Exception exception)
            {
                AlloyDebug.Error(exception);
                CancelFullscreen();
            }
        }

        /// <summary>
        /// 展示指定广告位的横幅广告，传入空标识时隐藏当前横幅。
        /// </summary>
        /// <param name="id">平台广告单元标识。</param>
        public void ShowBanner(string id)
        {
            if (!m_isReady) return;

            m_bannerID = string.IsNullOrWhiteSpace(id) ? null : id;
            ApplyBanner();
        }

        /// <summary>
        /// 按激励视频时长档位展示默认配置的激励视频广告。
        /// </summary>
        /// <param name="duration">激励视频时长档位。</param>
        /// <param name="callback">完整观看时返回 true，取消或失败时返回 false。</param>
        public void ShowRewardedVideo(ERewardVideoDuration duration, Action<bool> callback)
        {
            ShowRewardedVideo(GetRewardedVideoID(duration), callback);
        }

        /// <summary>
        /// 展示激励视频广告，并在本次请求结束时回调一次完整观看结果。
        /// </summary>
        /// <param name="id">平台广告单元标识。</param>
        /// <param name="callback">完整观看时返回 true，取消或失败时返回 false。</param>
        public void ShowRewardedVideo(string id, Action<bool> callback)
        {
            if (callback == null) return;
            if (!m_isRewardedVideoEnabled || !CanStart(id))
            {
                InvokeRewardCallback(callback, false);
                return;
            }

            m_rewardCallback = callback;
            PrepareFullscreen(EAdFormat.RewardedVideo);
            try
            {
                // 缓存命中直接打开广告，只有等待加载时才展示环形进度界面。
                if (AdPlatform.IsSimulation)
                {
                    if (m_simulatedRewardID == id)
                    {
                        EnterPlayback();
                        m_overlay = AdOverlay.CreateRewardSimulation(CompleteSimulation, CloseSimulation);
                    }
                    else
                    {
                        m_simulatedRewardID = id;
                        m_overlay = AdOverlay.CreateLoading();
                    }
                    return;
                }

                var status = AdPlatform.StartRewardedVideo(id);
                if (status == EAdStatus.Failed)
                {
                    CompleteFullscreen(false);
                }
                else if (status == EAdStatus.Loading || status == EAdStatus.OpeningCached)
                {
                    m_isOpeningCached = status == EAdStatus.OpeningCached;
                    m_overlay = AdOverlay.CreateLoading();
                }
            }
            catch (Exception exception)
            {
                AlloyDebug.Error(exception);
                CancelFullscreen();
            }
        }

        /// <inheritdoc />
        void IUpdateable.OnUpdate(float deltaTime, float unscaledDeltaTime)
        {
            if (m_activeFormat == EAdFormat.None) return;

            try
            {
                // 原生消息在主线程逐帧收取，超时仅作用于尚未结算的请求。
                if (AdPlatform.IsSimulation) UpdateSimulation();
                else UpdateNativeStatus(AdPlatform.ReadFullscreenStatus());
                if (m_activeFormat == EAdFormat.None) return;

                if (Time.realtimeSinceStartup >= m_deadline)
                {
                    CancelFullscreen();
                    return;
                }

                if (!m_isPlaying && m_overlay != null)
                {
                    m_overlay.AdvanceLoadingProgress(unscaledDeltaTime, m_isOpeningCached);
                }
            }
            catch (Exception exception)
            {
                AlloyDebug.Error(exception);
                CancelFullscreen();
            }
        }

        private bool CanStart(string id)
        {
            return m_isReady && m_activeFormat == EAdFormat.None && !string.IsNullOrWhiteSpace(id);
        }

        private void PrepareFullscreen(EAdFormat format)
        {
            m_activeFormat = format;
            m_startedAt = Time.realtimeSinceStartup;
            m_deadline = m_startedAt + LOADTIMEOUT;
            m_isOpeningCached = false;
            ApplyBanner();
        }

        private void UpdateSimulation()
        {
            if (m_isPlaying || Time.realtimeSinceStartup - m_startedAt < SIMULATIONDELAY) return;

            if (m_overlay != null)
            {
                m_overlay.SetProgress(1f);
            }

            EnterPlayback();
            m_overlay = AdOverlay.CreateRewardSimulation(CompleteSimulation, CloseSimulation);
        }

        private void UpdateNativeStatus(EAdStatus status)
        {
            switch (status)
            {
                case EAdStatus.OpeningCached:
                    m_isOpeningCached = true;
                    break;
                case EAdStatus.Showing:
                    if (!m_isPlaying)
                    {
                        if (m_overlay != null)
                        {
                            m_overlay.SetProgress(1f);
                        }

                        EnterPlayback();
                    }
                    break;
                case EAdStatus.Completed:
                    CompleteFullscreen(true);
                    break;
                case EAdStatus.Failed:
                    CompleteFullscreen(false);
                    break;
            }
        }

        private void EnterPlayback()
        {
            m_isPlaying = true;
            m_deadline = Time.realtimeSinceStartup + PLAYTIMEOUT;
            ReleaseOverlay();
        }

        private void CompleteSimulation() => CompleteFullscreen(true);

        private void CloseSimulation() => CompleteFullscreen(false);

        private void CancelFullscreen()
        {
            if (m_activeFormat == EAdFormat.None) return;
            if (AdPlatform.IsSimulation && !m_isPlaying) m_simulatedRewardID = null;
            ReleaseNativeFullscreen();
            CompleteFullscreen(false);
        }

        private void CompleteFullscreen(bool completed)
        {
            // 释放广告占用和输入遮罩后再调用业务，支持回调内立即发起下一次请求。
            var callback = m_rewardCallback;
            m_rewardCallback = null;
            m_activeFormat = EAdFormat.None;
            m_isOpeningCached = false;
            m_isPlaying = false;
            ReleaseOverlay();
            ApplyBanner();
            if (callback != null) InvokeRewardCallback(callback, completed);
        }

        private void ReleaseOverlay()
        {
            if (m_overlay == null) return;
            m_overlay.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(m_overlay.gameObject);
            m_overlay = null;
        }

        private void ApplyBanner()
        {
            try
            {
                AdPlatform.SetBanner(m_bannerID, m_isReady && m_activeFormat == EAdFormat.None);
            }
            catch (Exception exception)
            {
                AlloyDebug.Error(exception);
            }
        }

        private void ReleaseNativeFullscreen()
        {
            try
            {
                AdPlatform.CancelFullscreen();
            }
            catch (Exception exception)
            {
                AlloyDebug.Error(exception);
            }
        }

        private static void InvokeRewardCallback(Action<bool> callback, bool completed)
        {
            try
            {
                callback(completed);
            }
            catch (Exception exception)
            {
                AlloyDebug.Error(exception);
            }
        }

        private void HandleSceneChanged(Scene previousScene, Scene nextScene) => ResetAds();

        private void ResetAds()
        {
            m_bannerID = null;
            m_simulatedRewardID = null;
            try
            {
                AdPlatform.Reset();
            }
            catch (Exception exception)
            {
                AlloyDebug.Error(exception);
            }
            CompleteFullscreen(false);
        }

        private enum EAdFormat
        {
            None,
            Interstitial,
            RewardedVideo
        }
    }
}
