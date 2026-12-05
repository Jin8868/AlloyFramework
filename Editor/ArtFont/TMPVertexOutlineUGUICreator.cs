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
        private const string RESDIRECTORY = "Assets/Res"; // 项目统一资源根目录。
        private const string MATERIALROOTDIRECTORY = RESDIRECTORY + "/Materials"; // 项目材质资源目录。
        private const string MATERIALDIRECTORY = MATERIALROOTDIRECTORY + "/TMP"; // 生成的 TMP 顶点描边材质目录。
        private const string CREATEUNDO = "创建 TMP 顶点描边文本"; // 创建命令的撤销名称。
        private const string APPLYUNDO = "添加 TMP 顶点描边"; // 转换现有文本的撤销名称。
        private const string APPLYMENU = "★AlloyFramework★/UI/为所选 TMP 文本添加顶点描边"; // 转换命令路径。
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

            Material material = GetOrCreateVertexOutlineMaterial(font, font != null ? font.material : null);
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

        internal static bool HasMatchingVertexOutlineMaterial(TextMeshProUGUI text)
        {
            if (text == null || text.font == null || text.fontSharedMaterial == null)
            {
                return false;
            }

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(SHADERPATH);
            if (shader == null || text.fontSharedMaterial.shader != shader)
            {
                return false;
            }

            Texture fontAtlas = text.font.material != null ? text.font.material.mainTexture : text.font.atlasTexture;
            return fontAtlas == null || text.fontSharedMaterial.mainTexture == fontAtlas;
        }

        internal static bool ApplyVertexOutlineToText(TextMeshProUGUI text, string undoName)
        {
            if (text == null)
            {
                return false;
            }

            Material sourceMaterial = text.font != null && text.font.material != null
                ? text.font.material
                : text.fontSharedMaterial;
            Material material = GetOrCreateVertexOutlineMaterial(text.font, sourceMaterial);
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

        private static Material GetOrCreateVertexOutlineMaterial(TMP_FontAsset font, Material sourceMaterial)
        {
            // 需要 SDF 图集及其对应的材质参数，才能沿用字体的正确采样设置。
            if (font == null || font.material == null)
            {
                Debug.LogError("请先导入 TMP Essential Resources，并为文本指定 TMP SDF 字体资源。");
                return null;
            }

            if (sourceMaterial == null)
            {
                sourceMaterial = font.material;
            }

            if (!sourceMaterial.HasProperty("_GradientScale") || sourceMaterial.mainTexture == null)
            {
                Debug.LogError("TMP 顶点描边需要带有图集的 SDF 字体材质。", sourceMaterial);
                return null;
            }

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(SHADERPATH);
            if (shader == null)
            {
                Debug.LogError($"找不到 TMP 顶点描边着色器：{SHADERPATH}");
                return null;
            }

            if (sourceMaterial.shader == shader)
            {
                return sourceMaterial;
            }

            // 同一源材质共用生成结果，避免同名字体或材质预设覆盖彼此。
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sourceMaterial, out string guid, out long localID))
            {
                Debug.LogError("请将 TMP 源材质保存为项目资源后再添加顶点描边。", sourceMaterial);
                return null;
            }

            string materialPath = $"{MATERIALDIRECTORY}/{guid}-{localID} Vertex Outline.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material != null && material.shader == shader)
            {
                // 字体图集更换时，同步原有材质，保持场景中的引用有效。
                if (material.mainTexture != sourceMaterial.mainTexture)
                {
                    material.CopyPropertiesFromMaterial(sourceMaterial);
                    material.mainTexture = sourceMaterial.mainTexture;
                    EditorUtility.SetDirty(material);
                    AssetDatabase.SaveAssetIfDirty(material);
                }

                return material;
            }

            if (!AssetDatabase.IsValidFolder(RESDIRECTORY))
            {
                AssetDatabase.CreateFolder("Assets", "Res");
            }

            if (!AssetDatabase.IsValidFolder(MATERIALROOTDIRECTORY))
            {
                AssetDatabase.CreateFolder(RESDIRECTORY, "Materials");
            }

            if (!AssetDatabase.IsValidFolder(MATERIALDIRECTORY))
            {
                AssetDatabase.CreateFolder(MATERIALROOTDIRECTORY, "TMP");
            }

            // 保存共享材质，保证场景和预制体重载后仍能使用对应图集。
            material = new Material(sourceMaterial);
            material.shader = shader;
            material.mainTexture = sourceMaterial.mainTexture;
            material.name = $"{sourceMaterial.name} Vertex Outline";
            AssetDatabase.CreateAsset(material, AssetDatabase.GenerateUniqueAssetPath(materialPath));
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }
    }
}
