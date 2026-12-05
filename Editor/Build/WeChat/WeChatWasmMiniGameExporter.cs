using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using WeChatWASM;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 基于微信小游戏转换插件（com.qq.weixin.minigame）的导出适配器。
    /// </summary>
    internal sealed class WeChatWasmMiniGameExporter : IMiniGameExporter
    {
        /// <summary>适配微信小游戏平台。</summary>
        public EFrameworkBuildPlatform Platform => EFrameworkBuildPlatform.WeChatMiniGame;

        /// <summary>显式 SDK 导出器优先级高于反射和回退方案。</summary>
        public int Priority => 100;

        /// <summary>当前程序集仅在安装微信插件时编译，因此恒为可用。</summary>
        public bool IsAvailable => true;

        /// <summary>
        /// 执行微信小游戏生成与转换，并在未配置 CDN 时自动写入本地 YooAsset 分包与 XHR 拦截。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <returns>生成的 minigame 目录绝对路径。</returns>
        /// <exception cref="BuildFailedException">转换插件返回错误。</exception>
        public string Export(FrameworkBuildContext context)
        {
            string exportRoot = context.OutputDirectory;
            string relativeOutput = "BuildArtifacts/WeChat";
            WXEditorScriptObject config = UnityUtil.GetEditorConf();
            config.CompileOptions.Webgl2 = true;
            if (string.IsNullOrWhiteSpace(config.ProjectConf.projectName))
            {
                config.ProjectConf.projectName = PlayerSettings.productName;
            }

            if (string.IsNullOrWhiteSpace(config.ProjectConf.CDN))
            {
                config.ProjectConf.assetLoadType = 1;
            }

            config.ProjectConf.relativeDST = relativeOutput;
            config.ProjectConf.DST = exportRoot;
            config.CompileOptions.DeleteStreamingAssets = false;
            config.SDKOptions.PreloadWXFont = false;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            string previousPythonUtf8 = Environment.GetEnvironmentVariable("PYTHONUTF8");
            try
            {
                // 强制 Emscripten 使用 UTF-8 读写临时 JS，避免中文 Windows 默认 GBK 解码失败。
                Environment.SetEnvironmentVariable("PYTHONUTF8", "1");
                WXConvertCore.WXExportError exportResult = WXConvertCore.DoExport(true);
                if (exportResult != WXConvertCore.WXExportError.SUCCEED)
                {
                    throw new BuildFailedException($"微信小游戏生成并转换失败：{exportResult}");
                }

                // 未配置 CDN 时自动同步 YooAsset 本地分包与 XHR 拦截脚本。
                if (string.IsNullOrWhiteSpace(config.ProjectConf.CDN))
                {
                    WeChatLocalYooPackagePostProcessor.ApplyToExport(exportRoot);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("PYTHONUTF8", previousPythonUtf8);
                // 清空本机绝对路径，避免污染受 Git 跟踪的 MiniGameConfig.asset。
                config.ProjectConf.DST = string.Empty;
                EditorUtility.SetDirty(config);
                AssetDatabase.SaveAssets();
            }

            return Path.Combine(exportRoot, "minigame");
        }
    }
}
