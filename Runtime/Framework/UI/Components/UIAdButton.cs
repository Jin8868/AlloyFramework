using System;
using AlloyFramework.Ads;
using UnityEngine;
using UnityEngine.UI;

namespace AlloyFramework.UI
{
    /// <summary>
    /// 激励视频广告按钮组件，统一处理时长档位、全局开关显隐及点击播广告回调。
    /// </summary>
    [RequireComponent(typeof(Button))]
    public sealed class UIAdButton : MonoBehaviour
    {
        [SerializeField]
        private ERewardVideoDuration m_durationType = ERewardVideoDuration.Long30s; // 激励视频时长档位（15秒或30秒）。
        [SerializeField]
        private string m_adUnitID = string.Empty; // 可选指定广告单元标识，留空时按时长档位取默认配置。
        [SerializeField]
        private Button m_button; // 关联的 UGUI 按钮组件。
        private Action<bool> m_rewardListeners; // 观看激励视频结束后的业务回调集合。
        private bool m_hasBusinessVisible; // 业务层是否已显式设置过显隐状态。
        private bool m_businessVisible = true; // 业务层期望的显隐状态。
        private bool m_isPlaying; // 当前按钮发起的激励视频是否正在播放。
        private bool m_isInitialized; // 是否已完成按钮与全局广告开关绑定。

        /// <summary>
        /// 获取当前按钮配置的激励视频时长档位。
        /// </summary>
        public ERewardVideoDuration DurationType => m_durationType;

        /// <summary>
        /// 获取当前按钮配置的广告单元标识，留空时表示按时长档位取全局默认配置。
        /// </summary>
        public string AdUnitID => m_adUnitID;

        /// <summary>
        /// 获取关联的 UGUI 按钮组件。
        /// </summary>
        public Button Button
        {
            get
            {
                EnsureInitialized();
                return m_button;
            }
        }

        /// <summary>
        /// 获取或设置按钮当前是否可交互。
        /// </summary>
        public bool Interactable
        {
            get => Button != null && Button.interactable;
            set
            {
                if (Button != null)
                {
                    Button.interactable = value;
                }
            }
        }

        /// <summary>
        /// 当前按钮发起的激励视频是否正在播放中。
        /// </summary>
        public bool IsPlaying => m_isPlaying;

        /// <summary>
        /// 注册激励视频完成结果回调；点击按钮并完成视频流程后回调 true（完整观看）或 false（取消/失败）。
        /// </summary>
        /// <param name="listener">接收视频观看结果的业务回调。</param>
        public void AddListener(Action<bool> listener)
        {
            if (listener == null)
            {
                return;
            }

            EnsureInitialized();
            m_rewardListeners += listener;
        }

        /// <summary>
        /// 注销先前注册的激励视频结果回调。
        /// </summary>
        /// <param name="listener">待移除的业务回调。</param>
        public void RemoveListener(Action<bool> listener)
        {
            if (listener == null)
            {
                return;
            }

            m_rewardListeners -= listener;
        }

        /// <summary>
        /// 清空当前按钮已注册的全部激励视频回调。
        /// </summary>
        public void RemoveAllListeners()
        {
            m_rewardListeners = null;
        }

        /// <summary>
        /// 在运行时切换按钮的激励视频时长档位。
        /// </summary>
        /// <param name="durationType">目标时长档位。</param>
        public void SetDurationType(ERewardVideoDuration durationType)
        {
            m_durationType = durationType;
        }

        /// <summary>
        /// 在运行时覆盖按钮使用的广告单元标识，传入空串时恢复按时长档位解析。
        /// </summary>
        /// <param name="adUnitID">平台广告单元标识或业务广告位标识。</param>
        public void SetAdUnitID(string adUnitID)
        {
            m_adUnitID = adUnitID ?? string.Empty;
        }

        /// <summary>
        /// 设置业务层期望的显隐状态；最终激活状态受全局激励视频开关统一控制。
        /// </summary>
        /// <param name="visible">业务层是否希望显示该广告按钮。</param>
        public void SetVisible(bool visible)
        {
            EnsureInitialized();
            m_hasBusinessVisible = true;
            m_businessVisible = visible;
            ApplyVisibility();
        }

        private void Awake()
        {
            EnsureInitialized();
            if (!m_hasBusinessVisible)
            {
                m_hasBusinessVisible = true;
                m_businessVisible = gameObject.activeSelf;
            }

            ApplyVisibility();
        }

        private void OnDestroy()
        {
            if (m_isInitialized)
            {
                AdManager.RewardedVideoEnabledChanged -= HandleGlobalSwitchChanged;
                if (m_button != null)
                {
                    m_button.onClick.RemoveListener(HandleButtonClicked);
                }

                m_isInitialized = false;
            }

            m_rewardListeners = null;
            m_isPlaying = false;
        }

        private void EnsureInitialized()
        {
            if (m_isInitialized)
            {
                return;
            }

            m_isInitialized = true;
            if (m_button == null)
            {
                m_button = GetComponent<Button>();
            }

            if (m_button != null)
            {
                m_button.onClick.AddListener(HandleButtonClicked);
            }

            AdManager.RewardedVideoEnabledChanged += HandleGlobalSwitchChanged;
        }

        private void HandleGlobalSwitchChanged(bool isEnabled)
        {
            ApplyVisibility();
        }

        private void ApplyVisibility()
        {
            bool targetActive = m_businessVisible && AdManager.IsRewardedVideoEnabled;
            if (gameObject.activeSelf != targetActive)
            {
                gameObject.SetActive(targetActive);
            }
        }

        private void HandleButtonClicked()
        {
            // 播放中或全局开关关闭时直接拦截，防止连点重复拉起广告。
            if (m_isPlaying || !AdManager.IsRewardedVideoEnabled)
            {
                return;
            }

            if (m_button != null && !m_button.interactable)
            {
                return;
            }

            AdManager manager = AdManager.Instance;
            if (manager == null)
            {
                InvokeListeners(false);
                return;
            }

            string resolvedID = ResolveAdUnitID();
            m_isPlaying = true;
            manager.ShowRewardedVideo(resolvedID, HandleRewardCompleted);
        }

        private void HandleRewardCompleted(bool completed)
        {
            m_isPlaying = false;
            if (this == null)
            {
                return;
            }

            InvokeListeners(completed);
        }

        private void InvokeListeners(bool completed)
        {
            Action<bool> listeners = m_rewardListeners;
            if (listeners != null)
            {
                listeners(completed);
            }
        }

        private string ResolveAdUnitID()
        {
            if (!string.IsNullOrWhiteSpace(m_adUnitID))
            {
                return m_adUnitID;
            }

            return AdManager.GetRewardedVideoID(m_durationType);
        }
    }
}
