using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 在编辑器构建与本地测试工具中唯一定位并校验项目的 FrameworkBootSettings 资产。
    /// </summary>
    public static class FrameworkBootSettingsLoader
    {
        /// <summary>
        /// 加载项目内唯一的启动配置资产并执行必填项校验。
        /// </summary>
        /// <returns>通过校验的项目启动配置资产。</returns>
        /// <exception cref="BuildFailedException">未找到配置、存在多份配置或配置与 Resources 路径不一致。</exception>
        public static FrameworkBootSettings Load()
        {
            string[] guids = AssetDatabase.FindAssets("t:FrameworkBootSettings", new[] { "Assets" });
            if (guids == null || guids.Length == 0)
            {
                throw new BuildFailedException("Assets 目录下未找到 FrameworkBootSettings 启动配置资产。");
            }

            if (guids.Length > 1)
            {
                throw new BuildFailedException("Assets 目录下存在多份 FrameworkBootSettings 资产，请只保留唯一入口配置。");
            }

            string assetPath = AssetDatabase.GUIDToAssetPath(guids[0]);
            FrameworkBootSettings settings = AssetDatabase.LoadAssetAtPath<FrameworkBootSettings>(assetPath);
            if (settings == null)
            {
                throw new BuildFailedException($"无法加载启动配置资产：{assetPath}");
            }

            try
            {
                settings.Validate();
            }
            catch (InvalidOperationException exception)
            {
                throw new BuildFailedException(exception.Message);
            }

            if (Resources.Load<FrameworkBootSettings>(settings.BuildConfigurationResourcePath) != settings)
            {
                throw new BuildFailedException(
                    $"启动配置资产必须位于 Resources/{settings.BuildConfigurationResourcePath}。");
            }

            return settings;
        }
    }
}
