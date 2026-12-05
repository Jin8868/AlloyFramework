using System.Collections.Generic;
using AlloyFramework.GM;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEventSystem = UnityEngine.EventSystems.EventSystem;

namespace AlloyFramework
{
    /// <summary>
    /// 框架内置的游戏内日志查看器控制器，统一通过 GM 开关控制手势与快捷键，并在启动异常或 GM 面板中响应打开请求。
    /// </summary>
    [DefaultExecutionOrder(-12000)]
    [RequireComponent(typeof(Reporter))]
    public sealed class FrameworkLogViewer : MonoBehaviour, IStartupLogViewer
    {
        internal const string RESOURCEPATH = "AlloyFramework/FrameworkLogViewer"; // 框架内置日志预制体资源路径。
        private const float INPUTCHECKINTERVAL = 0.25f; // 限制全场景输入与画布节点扫描频率。
        private static FrameworkLogViewer m_instance; // 独立于业务资源系统的唯一日志窗口实例。
        private readonly List<Canvas> m_hiddenCanvases = new List<Canvas>(); // 仅记录本窗口临时隐藏的画布。
        private Reporter m_reporter; // 当前对象上的日志收集与绘制器。
        private IGMProvider m_gmProvider; // 当前业务入口提供的 GM 状态契约。
        private UnityEventSystem m_ownedEventSystem; // 场景尚无输入节点时使用的持久化回退。
        private float m_nextInputCheck; // 下一次允许扫描输入节点和新增画布的实时时刻。
        private bool m_wasVisible; // 上一帧已经同步到画布的窗口可见状态。

        /// <summary>日志窗口当前是否正在显示。</summary>
        public static bool IsWindowVisible => m_instance != null &&
            m_instance.m_reporter != null && m_instance.m_reporter.show;

        /// <summary>框架内置日志查看器是否已安装。</summary>
        public static bool IsInstalled => m_instance != null;

        /// <summary>日志窗口当前是否可见。</summary>
        public bool IsVisible => m_reporter != null && m_reporter.show;

        private bool AllowManualTrigger => Application.isEditor ||
            (m_gmProvider != null && m_gmProvider.IsGMEnabled);

        /// <summary>
        /// 打开框架内置日志窗口，不依赖业务资源包初始化完成。
        /// </summary>
        public static void ShowWindowStatic()
        {
            if (m_instance == null || !m_instance.isActiveAndEnabled) return;
            m_instance.ShowWindow();
        }

        /// <summary>
        /// 关闭框架内置日志窗口并恢复临时隐藏的游戏画布。
        /// </summary>
        public static void HideWindowStatic()
        {
            if (m_instance == null) return;
            m_instance.HideWindow();
        }

        /// <summary>
        /// 打开日志窗口。
        /// </summary>
        public void Show()
        {
            ShowWindow();
        }

        internal void BindGMProvider(IGMProvider gmProvider)
        {
            m_gmProvider = gmProvider;
            if (m_reporter != null)
            {
                m_reporter.allowGestureToShow = AllowManualTrigger;
            }
        }

        private void Awake()
        {
            // 重复进入启动场景时复用原收集器，避免第二份实例重置静态状态。
            if (m_instance != null && m_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            m_instance = this;
            m_reporter = GetComponent<Reporter>();
            m_reporter.allowGestureToShow = AllowManualTrigger;
            DontDestroyOnLoad(gameObject);
        }

        private void OnEnable()
        {
            if (m_instance != this) return;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Canvas.willRenderCanvases += OnWillRenderCanvases;
            m_nextInputCheck = 0f;
        }

        private void Start()
        {
            if (m_instance != this) return;
            EnsureInput();
        }

        private void OnDisable()
        {
            if (m_instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Canvas.willRenderCanvases -= OnWillRenderCanvases;
            HideWindow();
            if (m_ownedEventSystem != null) m_ownedEventSystem.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (m_instance != this) return;
            RestoreCanvases();
            m_gmProvider = null;
            m_instance = null;
        }

        private void Update()
        {
            if (m_instance != this) return;

            // 仅在编辑器或业务开启 GM 时允许通过 F8 快捷键和画圈手势唤出日志。
            bool allowShortcut = AllowManualTrigger;
            if (m_reporter != null) m_reporter.allowGestureToShow = allowShortcut;
            if (allowShortcut && Input.GetKeyDown(KeyCode.F8)) ToggleWindow();

            if (Time.unscaledTime < m_nextInputCheck) return;
            m_nextInputCheck = Time.unscaledTime + INPUTCHECKINTERVAL;
            EnsureInput();
            if (IsVisible) HideOtherCanvases();
        }

        private void LateUpdate()
        {
            if (m_instance != this) return;
            SynchronizeVisibility();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            m_nextInputCheck = 0f;
            if (IsVisible) HideOtherCanvases();
        }

        private void ToggleWindow()
        {
            if (IsVisible) HideWindow();
            else ShowWindow();
        }

        private void ShowWindow()
        {
            if (m_reporter == null || !m_reporter.Initialized)
            {
                Debug.LogWarning("[FrameworkLogViewer] 收到打开请求，但日志收集器尚未初始化。");
                return;
            }

            m_reporter.doShow();
            SynchronizeVisibility();
        }

        private void HideWindow()
        {
            if (m_reporter != null && m_reporter.show)
            {
                m_reporter.show = false;
                gameObject.SendMessage("OnHideReporter", SendMessageOptions.DontRequireReceiver);
            }

            SynchronizeVisibility();
        }

        private void SynchronizeVisibility()
        {
            bool visible = IsVisible;
            if (visible == m_wasVisible) return;
            m_wasVisible = visible;
            if (visible) HideOtherCanvases();
            else RestoreCanvases();
        }

        private void HideOtherCanvases()
        {
            // GUI.depth 无法盖过 UGUI Overlay；仅临时隐藏当前已启用的画布。
            Canvas[] canvases = FindObjectsOfType<Canvas>();
            foreach (Canvas canvas in canvases)
            {
                if (!canvas.enabled) continue;
                if (!m_hiddenCanvases.Contains(canvas)) m_hiddenCanvases.Add(canvas);
                canvas.enabled = false;
            }
        }

        private void OnWillRenderCanvases()
        {
            if (!IsVisible) return;
            foreach (Canvas canvas in m_hiddenCanvases)
            {
                if (canvas != null && canvas.enabled) canvas.enabled = false;
            }
        }

        private void RestoreCanvases()
        {
            foreach (Canvas canvas in m_hiddenCanvases)
            {
                if (canvas != null) canvas.enabled = true;
            }

            m_hiddenCanvases.Clear();
        }

        private void EnsureInput()
        {
            // 优先使用游戏自己的输入节点，回退节点只在场景没有可用 EventSystem 时启用。
            UnityEventSystem current = UnityEventSystem.current;
            if (current != null && current != m_ownedEventSystem && current.isActiveAndEnabled)
            {
                if (m_ownedEventSystem != null) m_ownedEventSystem.gameObject.SetActive(false);
                return;
            }

            UnityEventSystem[] eventSystems = FindObjectsOfType<UnityEventSystem>();
            foreach (UnityEventSystem eventSystem in eventSystems)
            {
                if (eventSystem == m_ownedEventSystem || !eventSystem.isActiveAndEnabled) continue;
                if (m_ownedEventSystem != null) m_ownedEventSystem.gameObject.SetActive(false);
                UnityEventSystem.current = eventSystem;
                return;
            }

            if (m_ownedEventSystem == null)
            {
                var inputRoot = new GameObject("LogViewerInput",
                    typeof(UnityEventSystem), typeof(StandaloneInputModule));
                inputRoot.transform.SetParent(transform, false);
                m_ownedEventSystem = inputRoot.GetComponent<UnityEventSystem>();
            }

            m_ownedEventSystem.gameObject.SetActive(true);
            UnityEventSystem.current = m_ownedEventSystem;
        }

        private void OnGUI()
        {
            if (m_instance != this || m_reporter == null || !m_reporter.Initialized) return;
            int previousDepth = GUI.depth;
            GUI.depth = -10000;
            try
            {
                m_reporter.OnGUIDraw();
            }
            finally
            {
                GUI.depth = previousDepth;
                SynchronizeVisibility();
            }
        }
    }
}
