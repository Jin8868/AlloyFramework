using System;
using AlloyFramework.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AlloyFramework.GM
{
    /// <summary>提供打开 GM 面板与展示实时帧率的预制体入口。</summary>
    public sealed class GMEntryView : UIView
    {
        [SerializeField]
        private Text m_entryLabel; // 入口按钮上的帧率文字。
        private float m_elapsed; // 当前采样窗口累计的真实时长。
        private int m_frames; // 当前采样窗口累计的帧数。
        private int m_displayedFPS = -1; // 最近一次写入界面的帧率数值。

        private void OnEnable()
        {
            m_elapsed = 0f;
            m_frames = 0;
        }

        private void Update()
        {
            if (m_entryLabel == null)
            {
                return;
            }

            // 按真实帧间隔计算一秒平均值，仅在显示值改变时刷新文本。
            m_elapsed += Time.unscaledDeltaTime;
            m_frames++;
            if (m_elapsed < 1f)
            {
                return;
            }

            int fps = Mathf.RoundToInt(m_frames / m_elapsed);
            m_elapsed = 0f;
            m_frames = 0;
            if (fps == m_displayedFPS)
            {
                return;
            }

            m_displayedFPS = fps;
            m_entryLabel.text = $"GM   {fps} FPS";
        }

        internal Button GetOpenButton()
        {
            var button = transform.Find("SafeAreaContent/btn_open")?.GetComponent<Button>();
            if (button == null)
            {
                throw new InvalidOperationException("GM 入口预制体缺少 SafeAreaContent/btn_open 上的 Button。");
            }

            return button;
        }
    }
}
