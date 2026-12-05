using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AlloyFramework.Ads
{
    /// <summary>使用独立画布显示广告进度和开发模拟面板。</summary>
    internal sealed class AdOverlay : MonoBehaviour
    {
        private const float PROGRESSRAMP = 3f; // 进度条接近 99% 的时间系数。
        private static readonly Color32 m_panelColor = new Color32(21, 32, 49, 255); // 对话框底色。
        private static readonly Color32 m_trackColor = new Color32(50, 65, 86, 255); // 进度条槽底色。
        private static readonly Color32 m_accentColor = new Color32(49, 119, 212, 255); // 主按钮和进度颜色。
        private Text m_progressLabel; // 当前模拟进度的百分比。
        private RectTransform m_progressFill; // 通过锚点延伸的进度条填充区。
        private RectTransform m_panel; // 显示标题及交互控件的主体区域。
        private Font m_font; // 内置字体，可随运行时创建界面使用。
        private int m_progress = -1; // 最近写入界面的整数进度。

        internal static AdOverlay CreateLoading(UnityAction cancel)
        {
            var overlay = Create("Loading ad", 236f);
            overlay.m_progressLabel = overlay.CreateText("Progress", string.Empty, 36);
            SetRow(overlay.m_progressLabel.rectTransform, 81f, 43f);
            var track = overlay.CreateImage("Track", overlay.m_panel, m_trackColor, false);
            SetRow(track.rectTransform, 131f, 10f);
            overlay.m_progressFill = overlay.CreateImage("Fill", track.rectTransform, m_accentColor, false)
                .rectTransform;
            overlay.SetProgress(0f);
            overlay.AddButton("Cancel", 169f, m_trackColor, cancel);
            return overlay;
        }

        internal static AdOverlay CreateRewardSimulation(UnityAction complete, UnityAction close)
        {
            var overlay = Create("Rewarded ad (simulation)", 261f);
            overlay.AddButton("Complete viewing", 71f, m_accentColor, complete);
            overlay.AddButton("Close early", 132f, m_trackColor, close);
            overlay.AddButton("Simulate failure", 193f, m_trackColor, close);
            return overlay;
        }

        internal static AdOverlay CreateInterstitial(UnityAction close)
        {
            var overlay = Create("Interstitial ad (simulation)", 147f);
            overlay.AddButton("Close", 79f, m_trackColor, close);
            return overlay;
        }

        internal void SetProgress(float elapsed)
        {
            int progress = Mathf.Min(99, Mathf.FloorToInt(100f * (1f - Mathf.Exp(-elapsed / PROGRESSRAMP))));
            if (m_progress == progress) return;

            m_progress = progress;
            m_progressLabel.text = progress + "%";
            SetAnchors(m_progressFill, Vector2.zero, new Vector2(progress / 100f, 1f));
        }

        private static AdOverlay Create(string title, float height)
        {
            // 使用最高排序的独立画布，遮罩拦截加载和模拟期间的游戏输入。
            var root = new GameObject("[AlloyFramework] Ad Overlay",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Object.DontDestroyOnLoad(root);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(640f, 760f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var overlay = root.AddComponent<AdOverlay>();
            overlay.m_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var dimmer = overlay.CreateImage("Dimmer", root.transform, new Color32(0, 0, 0, 185), true);
            SetAnchors(dimmer.rectTransform, Vector2.zero, Vector2.one);
            overlay.m_panel = overlay.CreateImage("Panel", dimmer.rectTransform, m_panelColor, false).rectTransform;
            var center = new Vector2(0.5f, 0.5f);
            SetAnchors(overlay.m_panel, center, center);
            overlay.m_panel.sizeDelta = new Vector2(440f, height);
            SetRow(overlay.CreateText("Title", title, 27).rectTransform, 17f, 41f);
            return overlay;
        }

        private void AddButton(string caption, float top, Color32 color, UnityAction clicked)
        {
            var surface = CreateImage(caption + " Button", m_panel, color, true);
            SetRow(surface.rectTransform, top, 48f);
            var button = surface.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.onClick.AddListener(clicked);

            var label = CreateText(caption, caption, 23);
            label.rectTransform.SetParent(surface.rectTransform, false);
            SetAnchors(label.rectTransform, Vector2.zero, Vector2.one);
        }

        private Image CreateImage(string objectName, Transform parent, Color32 color, bool raycastTarget)
        {
            var surface = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            surface.transform.SetParent(parent, false);
            var image = surface.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = raycastTarget;
            return image;
        }

        private Text CreateText(string objectName, string content, int fontSize)
        {
            var element = new GameObject(objectName, typeof(RectTransform), typeof(Text));
            element.transform.SetParent(m_panel, false);
            var label = element.GetComponent<Text>();
            label.font = m_font;
            label.text = content;
            label.fontSize = fontSize;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
            return label;
        }

        private static void SetRow(RectTransform rect, float top, float height)
        {
            SetAnchors(rect, new Vector2(0f, 1f), Vector2.one);
            rect.offsetMin = new Vector2(27f, -top - height);
            rect.offsetMax = new Vector2(-27f, -top);
        }

        private static void SetAnchors(RectTransform rect, Vector2 minimum, Vector2 maximum)
        {
            rect.anchorMin = minimum;
            rect.anchorMax = maximum;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
