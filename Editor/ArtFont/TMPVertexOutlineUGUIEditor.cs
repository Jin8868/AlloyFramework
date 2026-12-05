using TMPro;
using UnityEditor;
using UnityEngine;

namespace AlloyFramework.Editor
{
    [CustomEditor(typeof(TMPVertexOutlineUGUI))]
    [CanEditMultipleObjects]
    public sealed class TMPVertexOutlineUGUIEditor : UnityEditor.Editor
    {
        private SerializedProperty m_effectMode; // 当前顶点效果类型。
        private SerializedProperty m_outlineColor; // 描边颜色。
        private SerializedProperty m_outlineWidth; // 描边粗细。
        private SerializedProperty m_outlineDirection; // 描边方向。
        private SerializedProperty m_shadowColor; // 阴影颜色。
        private SerializedProperty m_shadowOffset; // 阴影偏移。
        private SerializedProperty m_shadowStrength; // 阴影强度。
        private SerializedProperty m_enableBend; // 是否启用弯曲。
        private SerializedProperty m_bendStrength; // 弯曲强度。
        private SerializedProperty m_bendCurve; // 弯曲曲线。

        private void OnEnable()
        {
            // 使用序列化属性支持多选、撤销与预制体覆盖。
            m_effectMode = serializedObject.FindProperty("m_effectMode");
            m_outlineColor = serializedObject.FindProperty("m_outlineColor");
            m_outlineWidth = serializedObject.FindProperty("m_outlineWidth");
            m_outlineDirection = serializedObject.FindProperty("m_outlineDirection");
            m_shadowColor = serializedObject.FindProperty("m_shadowColor");
            m_shadowOffset = serializedObject.FindProperty("m_shadowOffset");
            m_shadowStrength = serializedObject.FindProperty("m_shadowStrength");
            m_enableBend = serializedObject.FindProperty("m_enableBend");
            m_bendStrength = serializedObject.FindProperty("m_bendStrength");
            m_bendCurve = serializedObject.FindProperty("m_bendCurve");
        }

        /// <summary>
        /// 绘制顶点描边、阴影与弯曲设置。
        /// </summary>
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawMaterialStatusWarning();

            // 多选的效果类型统一后，再显示该类型专有的设置。
            EditorGUILayout.PropertyField(m_effectMode, EditorGUIUtility.TrTextContent("效果类型"));
            if (!m_effectMode.hasMultipleDifferentValues)
            {
                DrawEffectSettings((ETMPVertexEffectMode)m_effectMode.intValue);
            }

            EditorGUILayout.Space(6f);
            EditorGUILayout.PropertyField(m_enableBend, EditorGUIUtility.TrTextContent("启用弯曲"));
            bool showBendSettings = !m_enableBend.hasMultipleDifferentValues && m_enableBend.boolValue;
            if (showBendSettings)
            {
                EditorGUILayout.PropertyField(m_bendStrength, EditorGUIUtility.TrTextContent("弯曲强度"));
                EditorGUILayout.PropertyField(m_bendCurve, EditorGUIUtility.TrTextContent("弯曲曲线"));
            }

            // 先提交当前界面的输入，再允许预设覆盖弯曲曲线。
            if (serializedObject.ApplyModifiedProperties())
            {
                foreach (Object selectedObject in targets)
                {
                    TMPVertexOutlineUGUI effect = (TMPVertexOutlineUGUI)selectedObject;
                    EnsureMaterialForActiveEffect(effect);
                    effect.ApplyVertexEffect();
                }
            }

            if (showBendSettings)
            {
                DrawBendPresetButtons();
            }
        }

        private void DrawMaterialStatusWarning()
        {
            if (!HasAnyMismatchedMaterial())
            {
                return;
            }

            // 切换 TMP 字体后，TMP 会把材质重置为默认着色器，导致顶点描边/阴影参数不生效。
            EditorGUILayout.HelpBox(
                "当前 TMP 材质未使用顶点描边着色器或与当前字体图集不匹配，描边与阴影参数不会生效。",
                MessageType.Warning);
            if (GUILayout.Button("同步当前字体的顶点描边材质"))
            {
                SyncMaterialsForTargets();
            }

            EditorGUILayout.Space(4f);
        }

        private bool HasAnyMismatchedMaterial()
        {
            foreach (Object selectedObject in targets)
            {
                TMPVertexOutlineUGUI effect = selectedObject as TMPVertexOutlineUGUI;
                if (effect == null || effect.EffectMode == ETMPVertexEffectMode.None)
                {
                    continue;
                }

                TextMeshProUGUI text = effect.GetComponent<TextMeshProUGUI>();
                if (text != null && !TMPVertexOutlineUGUICreator.HasMatchingVertexOutlineMaterial(text))
                {
                    return true;
                }
            }

            return false;
        }

        private void SyncMaterialsForTargets()
        {
            foreach (Object selectedObject in targets)
            {
                TMPVertexOutlineUGUI effect = selectedObject as TMPVertexOutlineUGUI;
                if (effect == null)
                {
                    continue;
                }

                TextMeshProUGUI text = effect.GetComponent<TextMeshProUGUI>();
                if (text != null)
                {
                    TMPVertexOutlineUGUICreator.ApplyVertexOutlineToText(text, "同步 TMP 顶点描边材质");
                }
            }
        }

        private static void EnsureMaterialForActiveEffect(TMPVertexOutlineUGUI effect)
        {
            if (effect == null || effect.EffectMode == ETMPVertexEffectMode.None)
            {
                return;
            }

            TextMeshProUGUI text = effect.GetComponent<TextMeshProUGUI>();
            if (text != null && !TMPVertexOutlineUGUICreator.HasMatchingVertexOutlineMaterial(text))
            {
                TMPVertexOutlineUGUICreator.ApplyVertexOutlineToText(text, "同步 TMP 顶点描边材质");
            }
        }

        private void DrawEffectSettings(ETMPVertexEffectMode mode)
        {
            switch (mode)
            {
                case ETMPVertexEffectMode.Outline:
                    EditorGUILayout.PropertyField(m_outlineColor, EditorGUIUtility.TrTextContent("描边颜色"));
                    EditorGUILayout.PropertyField(m_outlineWidth, EditorGUIUtility.TrTextContent("描边粗细"));
                    EditorGUILayout.PropertyField(m_outlineDirection, EditorGUIUtility.TrTextContent("描边方向"));
                    break;
                case ETMPVertexEffectMode.Shadow:
                    EditorGUILayout.PropertyField(m_shadowColor, EditorGUIUtility.TrTextContent("阴影颜色"));
                    EditorGUILayout.PropertyField(m_shadowOffset, EditorGUIUtility.TrTextContent("阴影偏移"));
                    EditorGUILayout.PropertyField(m_shadowStrength, EditorGUIUtility.TrTextContent("阴影强度"));
                    break;
            }
        }

        private void DrawBendPresetButtons()
        {
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("弯曲预设", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawPresetButton("拱形", ETMPVertexBendPreset.Arch);
                DrawPresetButton("倒拱形", ETMPVertexBendPreset.InvertedArch);
                DrawPresetButton("正弦", ETMPVertexBendPreset.Sine);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                DrawPresetButton("余弦", ETMPVertexBendPreset.Cosine);
                DrawPresetButton("波浪", ETMPVertexBendPreset.Wave);
            }
        }

        private void DrawPresetButton(string label, ETMPVertexBendPreset preset)
        {
            if (!GUILayout.Button(label))
            {
                return;
            }

            // 将本次预设应用作为一次多对象撤销操作。
            Undo.RecordObjects(targets, "应用 TMP 弯曲预设");
            foreach (Object selectedObject in targets)
            {
                TMPVertexOutlineUGUI effect = (TMPVertexOutlineUGUI)selectedObject;
                effect.SetBendPreset(preset);
                PrefabUtility.RecordPrefabInstancePropertyModifications(effect);
            }

            serializedObject.Update();
        }
    }
}
