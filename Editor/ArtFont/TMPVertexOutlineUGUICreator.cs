using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace AlloyFramework.Editor
{
    public static class TMPVertexOutlineUGUICreator
    {
        // 使用包内资源路径，避免项目中同名的着色器原型被误选。
        private const string SHADERPATH =
            "Packages/com.alloy.framework/Runtime/TMP/Shaders/TMP_SDF_VertexOutline.shader";
        private const string CREATEUNDO = "创建 TMP 顶点描边文本"; // 创建命令的撤销名称。
        private const string APPLYUNDO = "添加 TMP 顶点描边"; // 转换现有文本的撤销名称。
        private const string UPGRADEFONTUNDO = "升级 TMP 字体为顶点描边材质"; // 升级字体默认材质的撤销名称。
        private const string APPLYMENU = "★AlloyFramework★/UI/为所选 TMP 文本添加顶点描边"; // 转换命令路径。
        private const string UPGRADEFONTMENU = "Assets/★AlloyFramework★/升级 TMP 字体为顶点描边材质"; // 字体升级菜单路径。
        private const string DEFAULTOBJECTNAME = "tmp_text"; // 新建 TMP 顶点描边节点的默认名称。

        /// <summary>
        /// 在当前层级中创建使用顶点描边材质的 TMP 文本。
        /// </summary>
        /// <param name="menuCommand">提供层级菜单上下文的命令。</param>
        [MenuItem("GameObject/UI/★AlloyFramework★/创建 TMP 顶点描边文本", false, 13)]
        public static void CreateVertexOutlineText(MenuCommand menuCommand)
        {
            // 在创建层级对象前确认字体和材质可用。
            if (TMP_Settings.instance == null)
            {
                Debug.LogError("请先导入 TMP Essential Resources，再创建 TMP 顶点描边文本。");
                return;
            }

            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (font == null)
            {
                font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            }

            Material material = GetOrUpgradeFontMaterial(font);
            if (material == null)
            {
                return;
            }

            // 选中画布内的节点时，将新文本放在该节点下。
            GameObject context = menuCommand.context as GameObject;
            if (context == null && Selection.activeGameObject != null && Selection.activeGameObject.scene.IsValid())
            {
                context = Selection.activeGameObject;
            }

            Canvas canvas = context != null ? context.GetComponentInParent<Canvas>(true) : null;
            GameObject parent = canvas != null ? context : GetOrCreateCanvas().gameObject;
            GameObject textObject = new GameObject(
                DEFAULTOBJECTNAME, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            StageUtility.PlaceGameObjectInCurrentStage(textObject);
            GameObjectUtility.SetParentAndAlign(textObject, parent);
            Undo.RegisterCreatedObjectUndo(textObject, CREATEUNDO);

            RectTransform rectTransform = textObject.GetComponent<RectTransform>();
            Undo.RecordObject(rectTransform, CREATEUNDO);
            rectTransform.sizeDelta = new Vector2(400f, 80f);
            rectTransform.anchoredPosition = Vector2.zero;

            TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
            Undo.RecordObject(text, CREATEUNDO);
            text.font = font;
            text.text = "TMP Vertex Outline";
            text.fontSize = 36f;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            ApplyVertexOutlineMaterial(text, material, CREATEUNDO);
            Selection.activeGameObject = textObject;
        }

        [MenuItem(APPLYMENU, true)]
        private static bool ValidateAddVertexOutline()
        {
            GameObject selectedObject = Selection.activeGameObject;
            return selectedObject != null && selectedObject.scene.IsValid() &&
                selectedObject.TryGetComponent(out TextMeshProUGUI _);
        }

        [MenuItem(APPLYMENU, false, 2002)]
        private static void AddVertexOutline()
        {
            if (!ValidateAddVertexOutline())
            {
                return;
            }

            TextMeshProUGUI text = Selection.activeGameObject.GetComponent<TextMeshProUGUI>();
            ApplyVertexOutlineToText(text, APPLYUNDO);
        }

        [MenuItem(UPGRADEFONTMENU, true)]
        private static bool ValidateUpgradeSelectedFontAssets()
        {
            Object[] selectedObjects = Selection.objects;
            if (selectedObjects == null || selectedObjects.Length == 0)
            {
                return false;
            }

            for (int index = 0; index < selectedObjects.Length; index++)
            {
                if (selectedObjects[index] is TMP_FontAsset)
                {
                    return true;
                }
            }

            return false;
        }

        [MenuItem(UPGRADEFONTMENU, false, 2003)]
        private static void UpgradeSelectedFontAssets()
        {
            Object[] selectedObjects = Selection.objects;
            if (selectedObjects == null || selectedObjects.Length == 0)
            {
                return;
            }

            int upgradedCount = 0;
            for (int index = 0; index < selectedObjects.Length; index++)
            {
                TMP_FontAsset font = selectedObjects[index] as TMP_FontAsset;
                if (font != null && GetOrUpgradeFontMaterial(font) != null)
                {
                    upgradedCount++;
                }
            }

            if (upgradedCount > 0)
            {
                Debug.Log($"已完成 {upgradedCount} 个 TMP 字体默认材质的顶点描边升级。");
            }
        }

        internal static bool HasMatchingVertexOutlineMaterial(TextMeshProUGUI text)
        {
            if (text == null || text.font == null || text.font.material == null || text.fontSharedMaterial == null)
            {
                return false;
            }

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(SHADERPATH);
            if (shader == null)
            {
                return false;
            }

            // 要求文本直接复用字体默认主材质，避免额外材质导致合批中断。
            return text.fontSharedMaterial == text.font.material
                && text.fontSharedMaterial.shader == shader;
        }

        internal static bool ApplyVertexOutlineToText(TextMeshProUGUI text, string undoName)
        {
            if (text == null)
            {
                return false;
            }

            Material material = GetOrUpgradeFontMaterial(text.font);
            if (material == null)
            {
                return false;
            }

            ApplyVertexOutlineMaterial(text, material, undoName);
            return true;
        }

        private static Canvas GetOrCreateCanvas()
        {
            // 仅在当前编辑阶段内查找可用画布。
            Canvas canvas = StageUtility.GetCurrentStageHandle().FindComponentOfType<Canvas>();
            if (canvas != null)
            {
                return canvas;
            }

            GameObject canvasObject = new GameObject(
                "Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            StageUtility.PlaceGameObjectInCurrentStage(canvasObject);
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObject.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            Undo.RegisterCreatedObjectUndo(canvasObject, CREATEUNDO);
            return canvas;
        }

        private static void ApplyVertexOutlineMaterial(TextMeshProUGUI text, Material material, string undoName)
        {
            // 画布需在组件首次写入顶点数据前开启 UV3 通道。
            Canvas canvas = text.GetComponentInParent<Canvas>(true);
            if (canvas != null)
            {
                EnsureCanvasChannels(canvas, undoName);
                EnsureCanvasChannels(canvas.rootCanvas, undoName);
            }

            Undo.RecordObject(text, undoName);
            text.fontSharedMaterial = material;
            PrefabUtility.RecordPrefabInstancePropertyModifications(text);

            TMPVertexOutlineUGUI effect = text.GetComponent<TMPVertexOutlineUGUI>();
            if (effect == null)
            {
                effect = Undo.AddComponent<TMPVertexOutlineUGUI>(text.gameObject);
            }

            effect.ApplyVertexEffect();
        }

        private static void EnsureCanvasChannels(Canvas canvas, string undoName)
        {
            if (canvas == null || (canvas.additionalShaderChannels & AdditionalCanvasShaderChannels.TexCoord2) != 0)
            {
                return;
            }

            Undo.RecordObject(canvas, undoName);
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord2;
            PrefabUtility.RecordPrefabInstancePropertyModifications(canvas);
        }

        private static Material GetOrUpgradeFontMaterial(TMP_FontAsset font)
        {
            // 需要 SDF 字体及其默认主材质，所有文本共用该材质以保证合批不产生额外 DrawCall。
            if (font == null || font.material == null)
            {
                Debug.LogError("请先导入 TMP Essential Resources，并为文本指定项目内的 TMP SDF 字体资源。");
                return null;
            }

            Material fontMaterial = font.material;
            if (!fontMaterial.HasProperty("_GradientScale") || fontMaterial.mainTexture == null)
            {
                Debug.LogError("TMP 顶点描边需要带有图集的 SDF 字体材质。", fontMaterial);
                return null;
            }

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(SHADERPATH);
            if (shader == null)
            {
                Debug.LogError($"找不到 TMP 顶点描边着色器：{SHADERPATH}");
                return null;
            }

            if (fontMaterial.shader == shader)
            {
                return fontMaterial;
            }

            // 仅就地升级项目 Assets 目录下的可写字体资产，避免修改只读包资源。
            string fontPath = AssetDatabase.GetAssetPath(font);
            if (string.IsNullOrEmpty(fontPath) || !fontPath.StartsWith("Assets/"))
            {
                Debug.LogError(
                    $"字体资源不在可写的 Assets 目录中，请先在项目中创建自定义 TMP SDF 字体并设为默认字体：{fontPath}",
                    font);
                return null;
            }

            Undo.RecordObject(fontMaterial, UPGRADEFONTUNDO);
            fontMaterial.shader = shader;
            EditorUtility.SetDirty(fontMaterial);
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssetIfDirty(font);
            return fontMaterial;
        }
    }
}
