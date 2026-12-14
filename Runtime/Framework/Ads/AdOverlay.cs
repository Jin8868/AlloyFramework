using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AlloyFramework.Ads
{
    /// <summary>使用独立画布显示广告环形加载进度和开发模拟面板。</summary>
    internal sealed class AdOverlay : MonoBehaviour
    {
        private const float REWARDADFAKECAP = 0.9f; // 拉取物料阶段默认推进的假进度上限。
        private const float REWARDADFAKEDURATION = 2f; // 拉取物料阶段从 0 推进至 90% 的时长（秒）。
        private const float REWARDADSHOWCAP = 0.99f; // 物料就绪拉起原生播放器阶段的平滑推进上限。
        private const float REWARDADSHOWSPEED = 0.9f; // 拉起原生播放器阶段每秒平滑推进速率。
        private const string CARDSPRITEPATH = "AlloyFramework/Ads/AdLoadingCard"; // 圆角卡片底图资源路径。
        private const string RINGTRACKSPRITEPATH = "AlloyFramework/Ads/AdLoadingRingTrack"; // 环形底槽资源路径。
        private const string RINGFILLSPRITEPATH = "AlloyFramework/Ads/AdLoadingRingFill"; // 环形填充资源路径。
        private static readonly Color32 m_panelColor = new Color32(21, 32, 49, 255); // 模拟对话框底色。
        private static readonly Color32 m_trackColor = new Color32(50, 65, 86, 255); // 模拟按钮辅色。
        private static readonly Color32 m_accentColor = new Color32(49, 119, 212, 255); // 模拟主按钮颜色。
        private static readonly Color m_loadingDimColor = new Color(0f, 0f, 0f, 0.38f); // 环形加载全屏遮罩颜色。
        private static readonly Color m_loadingCardFallbackColor = new Color32(39, 44, 58, 240); // 无底图时的卡片回退色。
        private static readonly Color m_loadingTitleColor = new Color(0.92f, 0.96f, 1f, 0.92f); // 加载提示文案颜色。
        // 常见系统中文字体，按优先级回退。
        private static readonly string[] m_chineseFontNames =
        {
            "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Heiti SC", "Noto Sans CJK SC",
            "Noto Sans SC", "Droid Sans Fallback", "SimHei"
        };

        private Image m_ringFillImage; // 环形进度条填充图像（Radial360）。
        private Text m_percentText; // 圆环中央的百分比文本。
        private RectTransform m_panel; // 显示模拟交互控件的主体区域。
        private Font m_font; // 当前用于绘制弹窗文字的字体。
        private Font m_systemFont; // 由弹窗创建并在销毁时释放的系统动态字体。
        private float m_loadingProgress; // 当前加载弹窗显示的归一化进度。
        private int m_displayedPercent = -1; // 最近写入界面的整数百分比，避免重复拼接字符串。

        /// <summary>创建复用水排序样式的环形广告加载弹窗。</summary>
        /// <returns>挂载在独立最高层画布上的加载弹窗实例。</returns>
        internal static AdOverlay CreateLoading()
        {
            AdOverlay overlay = CreateCanvas(new Vector2(1080f, 1920f));
            overlay.m_font = overlay.ResolveDisplayFont();

            // 全屏半透遮罩拦截广告加载期间的底层界面输入。
            Image dimmer = overlay.CreateImage("Dimmer", overlay.transform, m_loadingDimColor, true);
            SetAnchors(dimmer.rectTransform, Vector2.zero, Vector2.one);

            // 居中圆角暗色卡片（350x350），九宫格拉伸。
            Sprite cardSprite = Resources.Load<Sprite>(CARDSPRITEPATH);
            Color cardColor = cardSprite != null ? Color.white : m_loadingCardFallbackColor;
            Image card = overlay.CreateImage("img_Card", dimmer.rectTransform, cardColor, false);
            card.sprite = cardSprite;
            card.type = cardSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            RectTransform cardRect = card.rectTransform;
            Vector2 center = new Vector2(0.5f, 0.5f);
            SetAnchors(cardRect, center, center);
            cardRect.anchoredPosition = Vector2.zero;
            cardRect.sizeDelta = new Vector2(350f, 350f);

            // 环形底槽（136x136，垂直居中偏上 26）。
            Sprite trackSprite = Resources.Load<Sprite>(RINGTRACKSPRITEPATH);
            Image track = overlay.CreateImage("img_RingTrack", cardRect, Color.white, false);
            track.sprite = trackSprite;
            track.preserveAspect = true;
            RectTransform trackRect = track.rectTransform;
            SetAnchors(trackRect, center, center);
            trackRect.anchoredPosition = new Vector2(0f, 26f);
            trackRect.sizeDelta = new Vector2(136f, 136f);

            // 环形 Radial360 进度填充，从顶部顺时针增长。
            Sprite fillSprite = Resources.Load<Sprite>(RINGFILLSPRITEPATH);
            Image fill = overlay.CreateImage("img_RingFill", trackRect, Color.white, false);
            fill.sprite = fillSprite;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = (int)Image.Origin360.Top;
            fill.fillClockwise = true;
            fill.fillAmount = 0f;
            fill.preserveAspect = true;
            SetAnchors(fill.rectTransform, Vector2.zero, Vector2.one);
            overlay.m_ringFillImage = fill;

            // 圆环中央百分比数字。
            Text percentText = overlay.CreateText(
                "txt_Percent", trackRect, "0%", 30, FontStyle.Bold, Color.white);
            SetAnchors(percentText.rectTransform, Vector2.zero, Vector2.one);
            overlay.m_percentText = percentText;

            // 卡片底部加载提示语。
            Text titleText = overlay.CreateText(
                "txt_Title", cardRect, "加载广告中...", 24, FontStyle.Normal, m_loadingTitleColor);
            RectTransform titleRect = titleText.rectTransform;
            Vector2 bottomCenter = new Vector2(0.5f, 0f);
            SetAnchors(titleRect, bottomCenter, bottomCenter);
            titleRect.anchoredPosition = new Vector2(0f, 44f);
            titleRect.sizeDelta = new Vector2(240f, 40f);

            overlay.ResetProgress();
            return overlay;
        }

        internal static AdOverlay CreateRewardSimulation(UnityAction complete, UnityAction close)
        {
            AdOverlay overlay = CreateSimulation("Rewarded ad (simulation)", 261f);
            overlay.AddButton("Complete viewing", 71f, m_accentColor, complete);
            overlay.AddButton("Close early", 132f, m_trackColor, close);
            overlay.AddButton("Simulate failure", 193f, m_trackColor, close);
            return overlay;
        }

        internal static AdOverlay CreateInterstitial(UnityAction close)
        {
            AdOverlay overlay = CreateSimulation("Interstitial ad (simulation)", 147f);
            overlay.AddButton("Close", 79f, m_trackColor, close);
            return overlay;
        }

        /// <summary>按水排序两阶段曲线平滑推进加载环形进度。</summary>
        /// <param name="deltaTime">非缩放帧间隔时间（秒）。</param>
        /// <param name="isOpeningCached">是否已进入拉起原生播放器阶段。</param>
        internal void AdvanceLoadingProgress(float deltaTime, bool isOpeningCached)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            // 物料就绪拉起播放器阶段平滑追赶至 99%，避免提前卡死在 100%。
            if (isOpeningCached)
            {
                if (m_loadingProgress < REWARDADSHOWCAP)
                {
                    m_loadingProgress = Mathf.MoveTowards(
                        m_loadingProgress, REWARDADSHOWCAP, deltaTime * REWARDADSHOWSPEED);
                    SetProgress(m_loadingProgress);
                }

                return;
            }

            // 拉取物料阶段 2 秒内从 0 匀速推进至 90%，未完成则停在 90% 等待就绪。
            if (m_loadingProgress < REWARDADFAKECAP)
            {
                float step = deltaTime * (REWARDADFAKECAP / REWARDADFAKEDURATION);
                m_loadingProgress = Mathf.MoveTowards(m_loadingProgress, REWARDADFAKECAP, step);
                SetProgress(m_loadingProgress);
            }
        }

        /// <summary>刷新环形进度条填充度与中央百分比文本。</summary>
        /// <param name="progress">零到一之间的归一化进度。</param>
        internal void SetProgress(float progress)
        {
            float clamped = Mathf.Clamp01(progress);
            m_loadingProgress = clamped;
            if (m_ringFillImage != null)
            {
                m_ringFillImage.fillAmount = clamped;
            }

            if (m_percentText == null)
            {
                return;
            }

            int percent = Mathf.Clamp(Mathf.RoundToInt(clamped * 100f), 0, 100);
            if (percent == m_displayedPercent)
            {
                return;
            }

            m_displayedPercent = percent;
            m_percentText.text = $"{percent}%";
        }

        private void ResetProgress()
        {
            m_displayedPercent = -1;
            m_loadingProgress = 0f;
            SetProgress(0f);
        }

        private void OnDestroy()
        {
            if (m_systemFont != null)
            {
                Destroy(m_systemFont);
                m_systemFont = null;
            }
        }

        private static AdOverlay CreateCanvas(Vector2 referenceResolution)
        {
            // 使用最高排序的独立画布，遮罩拦截加载和模拟期间的游戏输入。
            GameObject root = new GameObject("[AlloyFramework] Ad Overlay",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(root);
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = referenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return root.AddComponent<AdOverlay>();
        }

        private static AdOverlay CreateSimulation(string title, float height)
        {
            AdOverlay overlay = CreateCanvas(new Vector2(640f, 760f));
            overlay.m_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Image dimmer = overlay.CreateImage("Dimmer", overlay.transform, new Color32(0, 0, 0, 185), true);
            SetAnchors(dimmer.rectTransform, Vector2.zero, Vector2.one);
            overlay.m_panel = overlay.CreateImage("Panel", dimmer.rectTransform, m_panelColor, false).rectTransform;
            Vector2 center = new Vector2(0.5f, 0.5f);
            SetAnchors(overlay.m_panel, center, center);
            overlay.m_panel.sizeDelta = new Vector2(440f, height);
            Text titleLabel = overlay.CreateText(
                "Title", overlay.m_panel, title, 27, FontStyle.Normal, Color.white);
            SetRow(titleLabel.rectTransform, 17f, 41f);
            return overlay;
        }

        private Font ResolveDisplayFont()
        {
            if (AdManager.OverlayFont != null)
            {
                return AdManager.OverlayFont;
            }

            Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (builtin != null && builtin.HasCharacter('加'))
            {
                return builtin;
            }

            // 内置字体缺少中文字符时，按优先级回退系统已安装的中文字体。
            string[] installedNames = Font.GetOSInstalledFontNames();
            if (installedNames != null)
            {
                for (int index = 0; index < m_chineseFontNames.Length; index++)
                {
                    string fontName = m_chineseFontNames[index];
                    if (Array.IndexOf(installedNames, fontName) < 0)
                    {
                        continue;
                    }

                    m_systemFont = Font.CreateDynamicFontFromOSFont(fontName, 24);
                    if (m_systemFont != null)
                    {
                        return m_systemFont;
                    }
                }
            }

            return builtin;
        }

        private void AddButton(string caption, float top, Color32 color, UnityAction clicked)
        {
            Image surface = CreateImage(caption + " Button", m_panel, color, true);
            SetRow(surface.rectTransform, top, 48f);
            Button button = surface.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.onClick.AddListener(clicked);

            Text label = CreateText(caption, surface.rectTransform, caption, 23, FontStyle.Normal, Color.white);
            SetAnchors(label.rectTransform, Vector2.zero, Vector2.one);
        }

        private Image CreateImage(string objectName, Transform parent, Color color, bool raycastTarget)
        {
            GameObject surface = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            surface.transform.SetParent(parent, false);
            Image image = surface.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = raycastTarget;
            return image;
        }

        private Text CreateText(
            string objectName,
            Transform parent,
            string content,
            int fontSize,
            FontStyle fontStyle,
            Color color)
        {
            GameObject element = new GameObject(objectName, typeof(RectTransform), typeof(Text));
            element.transform.SetParent(parent, false);
            Text label = element.GetComponent<Text>();
            label.font = m_font;
            label.text = content;
            label.fontSize = fontSize;
            label.fontStyle = fontStyle;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = color;
            label.raycastTarget = false;
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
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
