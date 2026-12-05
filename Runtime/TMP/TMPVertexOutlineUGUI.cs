using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace AlloyFramework
{
    public enum ETMPVertexEffectMode
    {
        None = 0,
        Outline = 1,
        Shadow = 2
    }

    public enum ETMPVertexBendPreset
    {
        Arch = 0,
        InvertedArch = 1,
        Sine = 2,
        Cosine = 3,
        Wave = 4
    }

    public enum ETMPVertexOutlineDirection
    {
        Inner = 0,
        Outer = 1
    }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TextMeshProUGUI))]
    public class TMPVertexOutlineUGUI : MonoBehaviour
    {
        [FormerlySerializedAs("effectMode")]
        [SerializeField]
        private ETMPVertexEffectMode m_effectMode = ETMPVertexEffectMode.Outline; // 当前顶点效果模式。

        [Header("描边")]
        [FormerlySerializedAs("outlineColor")]
        [SerializeField]
        private Color m_outlineColor = Color.black; // 描边颜色。

        [FormerlySerializedAs("outlineWidth")]
        [SerializeField, Range(0f, 1f)]
        private float m_outlineWidth = 0.1f; // 归一化描边粗细。

        // 描边扩展方向。
        [FormerlySerializedAs("outlineDirection")]
        [SerializeField]
        private ETMPVertexOutlineDirection m_outlineDirection = ETMPVertexOutlineDirection.Inner;

        [Header("阴影")]
        [FormerlySerializedAs("shadowColor")]
        [SerializeField]
        private Color m_shadowColor = Color.black; // 阴影颜色。

        [FormerlySerializedAs("shadowOffset")]
        [SerializeField]
        private Vector2 m_shadowOffset = new Vector2(0.6f, -0.6f); // 阴影采样偏移。

        [FormerlySerializedAs("shadowStrength")]
        [SerializeField, Range(0f, 1f)]
        private float m_shadowStrength = 0.6f; // 归一化阴影强度。

        [Header("弯曲")]
        [FormerlySerializedAs("enableBend")]
        [SerializeField]
        private bool m_enableBend; // 是否启用文字弯曲。

        [FormerlySerializedAs("bendStrength")]
        [SerializeField, Range(-1f, 1f)]
        private float m_bendStrength = 0.25f; // 弯曲幅度及方向。

        [FormerlySerializedAs("bendCurve")]
        [SerializeField]
        private AnimationCurve m_bendCurve = CreateArchCurve(); // 沿文本宽度采样的弯曲曲线。

        private readonly List<Vector4> m_effectChannel = new List<Vector4>(256); // 复用网格的 UV3 写入缓冲区。
        private TextMeshProUGUI m_textComponent; // 与效果组件同对象的 TMP 文本。

        /// <summary>
        /// 当前启用的像素效果类型，设置后会立即刷新文字顶点数据。
        /// </summary>
        public ETMPVertexEffectMode EffectMode
        {
            get => m_effectMode;
            set
            {
                if (m_effectMode == value)
                {
                    return;
                }

                m_effectMode = value;
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 描边颜色，设置后会立即刷新文字顶点数据。
        /// </summary>
        public Color OutlineColor
        {
            get => m_outlineColor;
            set
            {
                if (m_outlineColor == value)
                {
                    return;
                }

                m_outlineColor = value;
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 描边粗细，范围为 0 到 1，设置后会立即刷新文字顶点数据。
        /// </summary>
        public float OutlineWidth
        {
            get => m_outlineWidth;
            set
            {
                float clampedValue = Mathf.Clamp01(value);
                if (Mathf.Approximately(m_outlineWidth, clampedValue))
                {
                    return;
                }

                m_outlineWidth = clampedValue;
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 描边方向，设置后会立即刷新文字顶点数据。
        /// </summary>
        public ETMPVertexOutlineDirection OutlineDirection
        {
            get => m_outlineDirection;
            set
            {
                if (m_outlineDirection == value)
                {
                    return;
                }

                m_outlineDirection = value;
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 阴影偏移，设置后会立即刷新文字顶点数据。
        /// </summary>
        public Vector2 ShadowOffset
        {
            get => m_shadowOffset;
            set
            {
                if (m_shadowOffset == value)
                {
                    return;
                }

                m_shadowOffset = value;
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 阴影颜色，设置后会立即刷新文字顶点数据。
        /// </summary>
        public Color ShadowColor
        {
            get => m_shadowColor;
            set
            {
                if (m_shadowColor == value)
                {
                    return;
                }

                m_shadowColor = value;
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 阴影强度，范围为 0 到 1，设置后会立即刷新文字顶点数据。
        /// </summary>
        public float ShadowStrength
        {
            get => m_shadowStrength;
            set
            {
                float clampedValue = Mathf.Clamp01(value);
                if (Mathf.Approximately(m_shadowStrength, clampedValue))
                {
                    return;
                }

                m_shadowStrength = clampedValue;
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 弯曲强度，范围为 -1 到 1，设置后会立即刷新文字顶点数据。
        /// </summary>
        public float BendStrength
        {
            get => m_bendStrength;
            set
            {
                float clampedValue = Mathf.Clamp(value, -1f, 1f);
                if (Mathf.Approximately(m_bendStrength, clampedValue))
                {
                    return;
                }

                m_bendStrength = clampedValue;
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 是否启用弯曲效果，设置后会立即刷新文字顶点数据。
        /// </summary>
        public bool EnableBend
        {
            get => m_enableBend;
            set
            {
                if (m_enableBend == value)
                {
                    return;
                }

                m_enableBend = value;
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 弯曲曲线，横轴 0 到 1 对应文字从左到右，设置后会立即刷新文字顶点数据。
        /// </summary>
        public AnimationCurve BendCurve
        {
            get => m_bendCurve;
            set
            {
                m_bendCurve = value ?? CreateArchCurve();
                ApplyVertexEffect();
            }
        }

        /// <summary>
        /// 使用当前描边参数启用描边效果。
        /// </summary>
        public void ApplyVertexOutline()
        {
            SetOutline(m_outlineColor, m_outlineWidth);
        }

        /// <summary>
        /// 设置当前像素效果类型。
        /// </summary>
        /// <param name="mode">要启用的像素效果类型。</param>
        public void SetEffectMode(ETMPVertexEffectMode mode)
        {
            m_effectMode = mode;
            ApplyVertexEffect();
        }

        /// <summary>
        /// 清除描边或阴影效果，不影响弯曲开关。
        /// </summary>
        public void ClearEffect()
        {
            m_effectMode = ETMPVertexEffectMode.None;
            ApplyVertexEffect();
        }

        /// <summary>
        /// 设置并启用描边效果。
        /// </summary>
        /// <param name="color">描边颜色。</param>
        /// <param name="width">描边粗细，范围为 0 到 1。</param>
        public void SetOutline(Color color, float width)
        {
            SetOutline(color, width, m_outlineDirection);
        }

        /// <summary>
        /// 设置并启用描边效果。
        /// </summary>
        /// <param name="color">描边颜色。</param>
        /// <param name="width">描边粗细，范围为 0 到 1。</param>
        /// <param name="direction">描边方向。</param>
        public void SetOutline(Color color, float width, ETMPVertexOutlineDirection direction)
        {
            m_effectMode = ETMPVertexEffectMode.Outline;
            m_outlineColor = color;
            m_outlineWidth = Mathf.Clamp01(width);
            m_outlineDirection = direction;
            ApplyVertexEffect();
        }

        /// <summary>
        /// 设置并启用阴影效果。
        /// </summary>
        /// <param name="color">阴影颜色。</param>
        /// <param name="offset">阴影偏移。</param>
        /// <param name="strength">阴影强度，范围为 0 到 1。</param>
        public void SetShadow(Color color, Vector2 offset, float strength)
        {
            m_effectMode = ETMPVertexEffectMode.Shadow;
            m_shadowColor = color;
            m_shadowOffset = offset;
            m_shadowStrength = Mathf.Clamp01(strength);
            ApplyVertexEffect();
        }

        /// <summary>
        /// 设置是否启用弯曲效果。
        /// </summary>
        /// <param name="enabled">是否启用弯曲。</param>
        public void SetBend(bool enabled)
        {
            m_enableBend = enabled;
            ApplyVertexEffect();
        }

        /// <summary>
        /// 设置并启用弯曲效果。
        /// </summary>
        /// <param name="strength">弯曲强度，范围为 -1 到 1。</param>
        /// <param name="curve">弯曲曲线，传入 null 时使用默认拱形曲线。</param>
        public void SetBend(float strength, AnimationCurve curve)
        {
            m_enableBend = true;
            m_bendStrength = Mathf.Clamp(strength, -1f, 1f);
            m_bendCurve = curve ?? CreateArchCurve();
            ApplyVertexEffect();
        }

        /// <summary>
        /// 使用预设曲线设置并启用弯曲效果。
        /// </summary>
        /// <param name="preset">弯曲曲线预设。</param>
        public void SetBendPreset(ETMPVertexBendPreset preset)
        {
            m_bendCurve = CreatePresetCurve(preset);
            m_enableBend = true;
            ApplyVertexEffect();
        }

        /// <summary>
        /// 清除弯曲效果，不影响描边或阴影效果。
        /// </summary>
        public void ClearBend()
        {
            m_enableBend = false;
            ApplyVertexEffect();
        }

        /// <summary>
        /// 清除所有顶点效果，包括描边、阴影和弯曲。
        /// </summary>
        public void ClearAllEffects()
        {
            m_effectMode = ETMPVertexEffectMode.None;
            m_enableBend = false;
            ApplyVertexEffect();
        }

        /// <summary>
        /// 立即把当前参数重新写入 TMP 顶点数据。
        /// </summary>
        public void ApplyVertexEffect()
        {
            if (isActiveAndEnabled && m_textComponent != null)
            {
                m_textComponent.ForceMeshUpdate();
            }
        }

        private void OnEnable()
        {
            UpgradeLegacyEffectMode();
            m_textComponent = GetComponent<TextMeshProUGUI>();
            EnsureCanvasChannels();
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            ApplyVertexEffect();
        }

        private void OnDisable()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
            if (m_textComponent == null)
            {
                return;
            }

            // 停用时清除 UV3，避免 TMP 恢复显示时沿用上一次的效果。
            ClearEffectChannel();
            if (m_textComponent.isActiveAndEnabled)
            {
                m_textComponent.ForceMeshUpdate();
            }
        }

        private void OnCanvasHierarchyChanged()
        {
            if (isActiveAndEnabled)
            {
                EnsureCanvasChannels();
            }
        }

        private void OnValidate()
        {
            UpgradeLegacyEffectMode();
            m_outlineWidth = Mathf.Clamp01(m_outlineWidth);
            m_shadowStrength = Mathf.Clamp01(m_shadowStrength);
            m_bendStrength = Mathf.Clamp(m_bendStrength, -1f, 1f);
            if (m_bendCurve == null)
            {
                m_bendCurve = CreateArchCurve();
            }

            if (isActiveAndEnabled && m_textComponent != null)
            {
                m_textComponent.SetVerticesDirty();
            }
        }

        private void OnTextChanged(Object changedObject)
        {
            if (m_textComponent == null
                || changedObject != m_textComponent
                || !isActiveAndEnabled
                || !m_textComponent.isActiveAndEnabled
                || m_textComponent.renderMode != TextRenderFlags.Render)
            {
                return;
            }

            EnsureCanvasChannels();
            UpdateGeometry();
        }

        private void UpdateGeometry()
        {
            TMP_TextInfo textInfo = m_textComponent.textInfo;
            if (textInfo == null || textInfo.meshInfo == null || textInfo.characterCount == 0)
            {
                return;
            }

            // TMP 已提交这一轮原始网格，直接更新 UV3 和弯曲位置，无需再次排版。
            Bounds textBounds = m_enableBend ? m_textComponent.textBounds : default;
            Vector4 effectData = PackEffectData();
            for (int materialIndex = 0; materialIndex < textInfo.materialCount; materialIndex++)
            {
                TMP_MeshInfo meshInfo = textInfo.meshInfo[materialIndex];
                Mesh mesh = meshInfo.mesh;
                if (mesh == null || mesh.vertexCount == 0)
                {
                    continue;
                }

                if (m_enableBend)
                {
                    ApplyBend(meshInfo, textBounds);
                }

                FillChannel(m_effectChannel, mesh.vertexCount, effectData);
                mesh.SetUVs(2, m_effectChannel);
                m_textComponent.UpdateGeometry(mesh, materialIndex);
            }
        }

        private void ClearEffectChannel()
        {
            TMP_MeshInfo[] meshInfos = m_textComponent.textInfo?.meshInfo;
            if (meshInfos == null)
            {
                return;
            }

            m_effectChannel.Clear();
            foreach (TMP_MeshInfo meshInfo in meshInfos)
            {
                if (meshInfo.mesh != null)
                {
                    meshInfo.mesh.SetUVs(2, m_effectChannel);
                }
            }
        }

        private void UpgradeLegacyEffectMode()
        {
            if ((int)m_effectMode <= (int)ETMPVertexEffectMode.Shadow)
            {
                return;
            }

            // 旧版本把弯曲当成效果类型保存，现在迁移成独立开关，方便和描边或阴影叠加。
            m_effectMode = ETMPVertexEffectMode.None;
            m_enableBend = true;
        }

        private void EnsureCanvasChannels()
        {
            Canvas canvas = m_textComponent != null ? m_textComponent.canvas : GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                return;
            }

            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord2;
            Canvas rootCanvas = canvas.rootCanvas;
            if (rootCanvas != null && rootCanvas != canvas)
            {
                rootCanvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord2;
            }
        }

        private Vector4 PackEffectData()
        {
            switch (m_effectMode)
            {
                case ETMPVertexEffectMode.Outline:
                    return PackOutlineData(m_outlineColor, m_outlineWidth, m_outlineDirection);
                case ETMPVertexEffectMode.Shadow:
                    return PackShadowData(m_shadowColor, m_shadowOffset, m_shadowStrength);
                default:
                    return Vector4.zero;
            }
        }

        private static Vector4 PackOutlineData(Color color, float width, ETMPVertexOutlineDirection direction)
        {
            // 把两个 8 位数据打包进一个 0..1 的 float：
            // 高 8 位 = 描边蓝色，低 8 位 = 描边粗细。
            float packedBlueAndWidth = PackTwoBytes(color.b, width);
            float directionCode = direction == ETMPVertexOutlineDirection.Outer ? 0.1f : 0f;
            float packedModeAndDirection = (float)ETMPVertexEffectMode.Outline + directionCode;

            // x/y 存描边 R/G，z 存打包后的 B+粗细，w 标记描边模式和描边方向。
            return new Vector4(color.r, color.g, packedBlueAndWidth, packedModeAndDirection);
        }

        private static Vector4 PackShadowData(Color color, Vector2 offset, float strength)
        {
            // 阴影模式需要颜色、偏移、强度，仍然只占一个 Vector4：
            // x/y 存阴影偏移，z 打包 R/G，w 打包 B/强度 并附带阴影模式标记。
            float packedRedAndGreen = PackTwoBytes(color.r, color.g);
            float packedBlueAndStrength = PackTwoBytes(color.b, strength);
            float packedModeAndStrength = (float)ETMPVertexEffectMode.Shadow + packedBlueAndStrength * 0.1f;
            return new Vector4(offset.x, offset.y, packedRedAndGreen, packedModeAndStrength);
        }

        private static float PackTwoBytes(float highValue, float lowValue)
        {
            int highByte = Mathf.RoundToInt(Mathf.Clamp01(highValue) * 255f);
            int lowByte = Mathf.RoundToInt(Mathf.Clamp01(lowValue) * 255f);
            return ((highByte << 8) | lowByte) / 65535f;
        }

        private void ApplyBend(TMP_MeshInfo meshInfo, Bounds bounds)
        {
            Vector3[] vertices = meshInfo.vertices;
            if (vertices == null || vertices.Length == 0)
            {
                return;
            }

            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            float width = Mathf.Max(bounds.size.x, 0.001f);
            float bendScale = m_bendStrength * width * 0.25f;
            AnimationCurve curve = m_bendCurve ?? CreateArchCurve();

            for (int vertexIndex = 0; vertexIndex < meshInfo.vertexCount; vertexIndex++)
            {
                float normalizedX = Mathf.InverseLerp(min.x, max.x, vertices[vertexIndex].x);
                vertices[vertexIndex].y += curve.Evaluate(normalizedX) * bendScale;
            }

            meshInfo.mesh.vertices = vertices;
        }

        private static AnimationCurve CreatePresetCurve(ETMPVertexBendPreset preset)
        {
            switch (preset)
            {
                case ETMPVertexBendPreset.InvertedArch:
                    return new AnimationCurve(
                        new Keyframe(0f, 0f),
                        new Keyframe(0.5f, -1f),
                        new Keyframe(1f, 0f));
                case ETMPVertexBendPreset.Sine:
                    return CreateSampledCurve(0f, 0f);
                case ETMPVertexBendPreset.Cosine:
                    return CreateSampledCurve(0.25f, 0f);
                case ETMPVertexBendPreset.Wave:
                    return CreateSampledCurve(0f, 2f);
                default:
                    return CreateArchCurve();
            }
        }

        private static AnimationCurve CreateArchCurve()
        {
            return new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.5f, 1f),
                new Keyframe(1f, 0f));
        }

        private static AnimationCurve CreateSampledCurve(float phase, float frequencyOffset)
        {
            const int SAMPLECOUNT = 24;
            Keyframe[] keys = new Keyframe[SAMPLECOUNT + 1];
            float frequency = 1f + frequencyOffset;

            for (int i = 0; i <= SAMPLECOUNT; i++)
            {
                float samplePosition = i / (float)SAMPLECOUNT;
                float value = Mathf.Sin((samplePosition + phase) * Mathf.PI * 2f * frequency);
                keys[i] = new Keyframe(samplePosition, value);
            }

            return new AnimationCurve(keys);
        }

        private static void FillChannel(List<Vector4> channel, int count, Vector4 value)
        {
            channel.Clear();
            for (int i = 0; i < count; i++)
            {
                channel.Add(value);
            }
        }
    }
}

