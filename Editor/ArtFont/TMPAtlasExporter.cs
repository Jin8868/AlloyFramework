using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using TMPro.EditorUtilities;
using UnityEditor;
using UnityEngine;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 导出 TextMeshPro 字体图集并配置各平台的纹理格式。
    /// </summary>
    internal sealed class TMPAtlasExporter : EditorWindow
    {
        private const string WINDOWTITLE = "TMP SDF 图集导出";
        private static readonly string[] m_sizeLabels = { "512", "1024", "2048", "4096", "8192" }; // 尺寸选项。
        private static readonly int[] m_sizeValues = { 512, 1024, 2048, 4096, 8192 }; // 对应的纹理像素上限。
        private static readonly FieldInfo m_cachedAtlasField = typeof(TMP_FontAsset).GetField(
            "m_AtlasTexture", BindingFlags.Instance | BindingFlags.NonPublic); // TMP 3.x 的首页图集缓存。
        [SerializeField] private TMP_FontAsset m_targetFont; // 要导出的字体资产。
        [SerializeField] private bool m_showPreview = true; // 是否展开图集预览。
        [SerializeField] private int m_maxTextureSize = 4096; // 所有平台的纹理尺寸上限。
        [SerializeField] private TextureImporterFormat m_standaloneFormat = TextureImporterFormat.Alpha8; // 桌面格式。
        [SerializeField] private TextureImporterFormat m_iPhoneFormat = TextureImporterFormat.ASTC_6x6; // iOS 格式。
        [SerializeField] private TextureImporterFormat m_androidFormat = TextureImporterFormat.ASTC_6x6; // 安卓格式。
        private Vector2 m_scrollPosition; // 窗口的滚动位置。

        [MenuItem("★AlloyFramework★/UI/TMP SDF 图集导出", false, 121)]
        private static void Open()
        {
            TMPAtlasExporter window = GetWindow<TMPAtlasExporter>(WINDOWTITLE);
            window.minSize = new Vector2(450, 520);
        }

        private void OnGUI()
        {
            using (var scroll = new EditorGUILayout.ScrollViewScope(m_scrollPosition))
            {
                m_scrollPosition = scroll.scrollPosition;
                m_targetFont = (TMP_FontAsset)EditorGUILayout.ObjectField(
                    "目标字体", m_targetFont, typeof(TMP_FontAsset), false);

                Texture2D[] atlases = m_targetFont != null ? m_targetFont.atlasTextures : null;
                Texture2D atlas = atlases != null && atlases.Length > 0 ? atlases[0] : null;
                if (atlas != null && (atlas.width <= 0 || atlas.height <= 0))
                {
                    atlas = null;
                }

                DrawFontInfo(atlas);
                DrawImportSettings();
                DrawActions(atlas, atlases);
                DrawPreview(atlas);
            }
        }

        private void DrawFontInfo(Texture2D atlas)
        {
            if (m_targetFont == null)
            {
                return;
            }

            if (atlas == null)
            {
                EditorGUILayout.HelpBox("当前字体没有可导出的图集。", MessageType.Info);
                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.ObjectField("当前图集", atlas, typeof(Texture2D), false);
                }

                EditorGUILayout.LabelField($"尺寸 {atlas.width} × {atlas.height}    格式 {atlas.format}");
                EditorGUILayout.LabelField($"字符数 {m_targetFont.characterTable?.Count ?? 0}");
                EditorGUILayout.LabelField("资源路径", AssetDatabase.GetAssetPath(atlas));
                if (m_targetFont.material != null && m_targetFont.material.shader != null)
                {
                    EditorGUILayout.LabelField("着色器", m_targetFont.material.shader.name);
                }
            }
        }

        private void DrawImportSettings()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("纹理导入设置", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                m_maxTextureSize = EditorGUILayout.IntPopup(
                    "最大尺寸", m_maxTextureSize, m_sizeLabels, m_sizeValues);
                m_standaloneFormat = (TextureImporterFormat)EditorGUILayout.EnumPopup(
                    "Standalone", m_standaloneFormat);
                m_iPhoneFormat = (TextureImporterFormat)EditorGUILayout.EnumPopup("iOS", m_iPhoneFormat);
                m_androidFormat = (TextureImporterFormat)EditorGUILayout.EnumPopup("Android", m_androidFormat);
            }
        }

        private void DrawActions(Texture2D atlas, Texture2D[] atlases)
        {
            if (m_targetFont != null && GUILayout.Button("打开字体图集生成器"))
            {
                TMPro_FontAssetCreatorWindow.ShowFontAtlasCreatorWindow(m_targetFont);
            }

            // 只替换静态单页图集，保留动态字体的字形写入和多页字体的字形索引。
            bool canReplace = atlas != null && atlases.Length == 1 &&
                              m_targetFont.atlasPopulationMode == AtlasPopulationMode.Static;
            if (atlas != null && !canReplace)
            {
                EditorGUILayout.HelpBox("动态字体和多页字体可以单独导出首页图集。", MessageType.Info);
            }

            using (new EditorGUI.DisabledScope(!canReplace))
            {
                if (GUILayout.Button("导出并替换图集"))
                {
                    ExportAndAssign(atlas);
                }
            }

            using (new EditorGUI.DisabledScope(atlas == null))
            {
                if (GUILayout.Button("单独导出当前图集"))
                {
                    ExportOnly(atlas);
                }
            }
        }

        private void DrawPreview(Texture2D atlas)
        {
            m_showPreview = EditorGUILayout.Foldout(m_showPreview, "图集预览", true);
            if (!m_showPreview || atlas == null)
            {
                return;
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField("原图");
                    Rect previewRect = GUILayoutUtility.GetAspectRect(1);
                    EditorGUI.DrawTextureTransparent(previewRect, atlas, ScaleMode.ScaleToFit);
                }

                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField("距离场（Alpha）");
                    Rect previewRect = GUILayoutUtility.GetAspectRect(1);
                    EditorGUI.DrawTextureAlpha(previewRect, atlas, ScaleMode.ScaleToFit);
                }
            }
        }

        private void ExportAndAssign(Texture2D atlas)
        {
            string fontPath = AssetDatabase.GetAssetPath(m_targetFont);
            if (!fontPath.StartsWith("Assets/", StringComparison.Ordinal))
            {
                EditorUtility.DisplayDialog(WINDOWTITLE, "请使用 Assets 目录中的字体资产。", "确定");
                return;
            }

            string atlasPath = Path.ChangeExtension(fontPath, null) + "_Atlas.png";
            string sourcePath = AssetDatabase.GetAssetPath(atlas);
            bool isCurrentPNG = string.Equals(sourcePath, atlasPath, StringComparison.Ordinal);
            if (!EditorUtility.DisplayDialog(
                    WINDOWTITLE, $"将配置纹理导入设置并把图集赋值给字体：\n{atlasPath}\n同名文件会被覆盖。",
                    "继续", "取消"))
            {
                return;
            }

            try
            {
                // 预先检查尺寸和格式，避免导入时缩放图集或丢失距离场。
                ValidateImportSettings(atlas);
                EditorUtility.DisplayProgressBar(WINDOWTITLE, "正在导出并导入纹理", 0.35f);
                if (!isCurrentPNG)
                {
                    EnsureDifferentPath(atlas, atlasPath);
                    WritePNG(atlas, atlasPath);
                }

                Texture2D replacement = ImportAtlas(atlasPath, atlas.width, atlas.height);
                EditorUtility.DisplayProgressBar(WINDOWTITLE, "正在更新字体资产", 0.8f);
                if (!isCurrentPNG)
                {
                    AssignAtlas(atlas, replacement, fontPath);
                }

                TMPro_EventManager.ON_FONT_PROPERTY_CHANGED(true, m_targetFont);
            }
            catch (Exception exception)
            {
                ReportError(exception);
                return;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            EditorUtility.DisplayDialog(WINDOWTITLE, $"已配置字体图集：\n{atlasPath}", "确定");
        }

        private void ExportOnly(Texture2D atlas)
        {
            string path = EditorUtility.SaveFilePanel(
                WINDOWTITLE, Application.dataPath, $"{m_targetFont.name}_SDF_Texture", "png");
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                // 工程内的 PNG 使用平台设置。工程外只写入文件。
                string assetsDirectory = Application.dataPath.Replace('\\', '/') + "/";
                string assetPath = path.StartsWith(assetsDirectory, StringComparison.OrdinalIgnoreCase)
                    ? "Assets/" + path.Substring(assetsDirectory.Length)
                    : null;
                EnsureDifferentPath(atlas, path);
                if (assetPath != null)
                {
                    ValidateImportSettings(atlas);
                }

                WritePNG(atlas, path);
                if (assetPath != null)
                {
                    ImportAtlas(assetPath, atlas.width, atlas.height);
                }

                EditorUtility.DisplayDialog(WINDOWTITLE, $"图集已导出：\n{path}", "确定");
            }
            catch (Exception exception)
            {
                ReportError(exception);
            }
        }

        private static void EnsureDifferentPath(Texture2D atlas, string destinationPath)
        {
            string sourcePath = AssetDatabase.GetAssetPath(atlas);
            if (!string.IsNullOrEmpty(sourcePath) &&
                string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(destinationPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("请选择与当前图集不同的导出路径。");
            }
        }

        private void ValidateImportSettings(Texture2D atlas)
        {
            if (Mathf.Max(atlas.width, atlas.height) > m_maxTextureSize)
            {
                throw new InvalidOperationException("最大尺寸应至少等于图集最长边，以保留字形像素坐标。");
            }

            ValidateFormat(m_standaloneFormat);
            ValidateFormat(m_iPhoneFormat);
            ValidateFormat(m_androidFormat);
        }

        private static void ValidateFormat(TextureImporterFormat format)
        {
            if (format == TextureImporterFormat.Automatic)
            {
                return;
            }

            // SDF 着色器读取 Alpha 通道，排除只存储颜色数据的压缩格式。
            string formatName = format.ToString();
            bool hasAlpha = formatName.StartsWith("ASTC_", StringComparison.Ordinal) ||
                            formatName.StartsWith("RGBA", StringComparison.Ordinal) ||
                            formatName.StartsWith("ARGB", StringComparison.Ordinal) ||
                            formatName.StartsWith("BC7", StringComparison.Ordinal) ||
                            formatName.Contains("_RGBA") ||
                            formatName.Contains("_ARGB") ||
                            format == TextureImporterFormat.Alpha8 ||
                            format == TextureImporterFormat.DXT5 ||
                            format == TextureImporterFormat.DXT5Crunched;
            if (!hasAlpha)
            {
                throw new InvalidOperationException($"导入格式 {format} 必须保留 Alpha 通道。");
            }
        }

        private Texture2D ImportAtlas(string path, int width, int height)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
            {
                throw new InvalidOperationException($"无法读取纹理导入设置：{path}");
            }

            // 保留距离值和原始尺寸，避免透明像素处理、颜色空间转换和 NPOT 缩放。
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.isReadable = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.sRGBTexture = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = m_maxTextureSize;
            SetPlatformSettings(importer, "Standalone", m_standaloneFormat);
            SetPlatformSettings(importer, "iPhone", m_iPhoneFormat);
            SetPlatformSettings(importer, "Android", m_androidFormat);
            importer.SaveAndReimport();

            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null || texture.width != width || texture.height != height)
            {
                throw new InvalidOperationException($"导入后的纹理尺寸必须与原图集一致：{width} × {height}。");
            }

            return texture;
        }

        private void SetPlatformSettings(TextureImporter importer, string platform, TextureImporterFormat format)
        {
            TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(platform);
            settings.overridden = true;
            settings.format = format;
            settings.maxTextureSize = m_maxTextureSize;
            settings.textureCompression = TextureImporterCompression.Compressed;
            settings.compressionQuality = 50;
            settings.allowsAlphaSplitting = false;
            importer.SetPlatformTextureSettings(settings);
        }

        private void AssignAtlas(Texture2D oldAtlas, Texture2D replacement, string fontPath)
        {
            const string UNDONAME = "替换 TMP 字体图集";
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UNDONAME);

            try
            {
                // 查找当前字体的材质预设，在移除内嵌图集前更新其纹理引用。
                bool isEmbedded = AssetDatabase.IsSubAsset(oldAtlas) &&
                                  AssetDatabase.GetAssetPath(oldAtlas) == fontPath;
                HashSet<Material> materials = FindAtlasMaterials(oldAtlas, isEmbedded);
                Undo.RegisterCompleteObjectUndo(m_targetFont, UNDONAME);
                m_targetFont.atlasTextures = new[] { replacement };
                m_cachedAtlasField?.SetValue(m_targetFont, null);

                foreach (Material material in materials)
                {
                    if (material == null || material.mainTexture != oldAtlas)
                    {
                        continue;
                    }

                    Undo.RecordObject(material, UNDONAME);
                    material.mainTexture = replacement;
                    EditorUtility.SetDirty(material);
                }

                // 仅删除此字体拥有的内嵌图集，保留外部资源。
                if (isEmbedded)
                {
                    Undo.DestroyObjectImmediate(oldAtlas);
                }

                EditorUtility.SetDirty(m_targetFont);
                AssetDatabase.SaveAssets();
                Undo.CollapseUndoOperations(undoGroup);
            }
            catch
            {
                Undo.RevertAllDownToGroup(undoGroup);
                m_cachedAtlasField?.SetValue(m_targetFont, null);
                throw;
            }
        }

        private HashSet<Material> FindAtlasMaterials(Texture2D atlas, bool isEmbedded)
        {
            var materials = new HashSet<Material>();
            if (m_targetFont.material != null)
            {
                materials.Add(m_targetFont.material);
            }

            // 内嵌图集属于当前字体。按实际纹理引用查找预设，兼容自定义材质命名。
            if (isEmbedded)
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                    {
                        if (asset is Material material && material.mainTexture == atlas)
                        {
                            materials.Add(material);
                        }
                    }
                }
            }

            return materials;
        }

        private static void WritePNG(Texture2D atlas, string path)
        {
            string sourcePath = AssetDatabase.GetAssetPath(atlas);
            if (string.Equals(Path.GetExtension(sourcePath), ".png", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(sourcePath))
            {
                // 优先复制源 PNG，重复导出时避免将平台压缩误差写回文件。
                File.Copy(sourcePath, path, true);
                return;
            }

            RenderTexture previous = RenderTexture.active;
            RenderTexture renderTexture = RenderTexture.GetTemporary(
                atlas.width, atlas.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Texture2D readableTexture = null;
            try
            {
                // GPU 读取兼容不可读的内嵌图集，并使用线性空间保留距离场数据。
                Graphics.Blit(atlas, renderTexture);
                RenderTexture.active = renderTexture;
                readableTexture = new Texture2D(atlas.width, atlas.height, TextureFormat.RGBA32, false, true);
                readableTexture.ReadPixels(new Rect(0, 0, atlas.width, atlas.height), 0, 0, false);
                byte[] png = readableTexture.EncodeToPNG();
                if (png == null || png.Length == 0)
                {
                    throw new InvalidOperationException("无法将图集编码为 PNG。");
                }

                File.WriteAllBytes(path, png);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(renderTexture);
                if (readableTexture != null)
                {
                    DestroyImmediate(readableTexture);
                }
            }
        }

        private static void ReportError(Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog(WINDOWTITLE, exception.Message, "确定");
        }
    }
}
