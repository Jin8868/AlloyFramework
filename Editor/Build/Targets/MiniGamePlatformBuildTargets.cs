using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 微信与抖音小游戏共享的 WebGL 构建基底，通过 IMiniGameExporter 调度具体平台转换 SDK。
    /// </summary>
    internal abstract class MiniGamePlatformBuildTargetBase : PlatformBuildTargetBase
    {
        /// <summary>对应的 Unity BuildTarget。</summary>
        public override BuildTarget UnityTarget => BuildTarget.WebGL;

        /// <summary>对应的 Unity BuildTargetGroup。</summary>
        public override BuildTargetGroup TargetGroup => BuildTargetGroup.WebGL;

        /// <summary>小游戏启用按指纹跳过未变更内置资源包的增量构建。</summary>
        public override bool UseIncrementalPackageBuild => true;

        /// <summary>未检测到 SDK 时提示的推荐插件说明。</summary>
        protected abstract string MissingSdkHint { get; }

        /// <summary>
        /// 配置小游戏共用的 OpenGLES3 图形后端与代码裁剪。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        public override void ConfigurePlayerSettings(FrameworkBuildContext context)
        {
            base.ConfigurePlayerSettings(context);
            ConfigureWebGLGraphicsAPI();
        }

        /// <summary>
        /// 优先调用已注册的小游戏转换 SDK 导出器；编辑器未安装 SDK 时可按需输出同配置 WebGL 包验证体积。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <returns>小游戏导出目录或 WebGL 构建目录绝对路径。</returns>
        /// <exception cref="BuildFailedException">无可用 SDK 且未选择回退 WebGL 构建。</exception>
        public override string ExportPlayer(FrameworkBuildContext context)
        {
            IMiniGameExporter exporter = FindBestExporter(Platform);
            if (exporter != null)
            {
                return exporter.Export(context);
            }

            // 批处理或 CI 模式下无转换 SDK 时直接报错；交互编辑器允许输出同配置 WebGL 包验证包体。
            if (Application.isBatchMode)
            {
                throw new BuildFailedException($"未检测到{DisplayName}转换 SDK。{MissingSdkHint}");
            }

            bool buildWebGLFallback = EditorUtility.DisplayDialog(
                $"一键打包 - {DisplayName}",
                $"当前工程尚未检测到{DisplayName}转换 SDK。\n{MissingSdkHint}\n\n" +
                "是否先按相同 WebGL2 与裁剪配置输出标准 WebGL 包（用于快速验证编译与包体大小）？",
                "构建 WebGL 包",
                "取消");
            if (!buildWebGLFallback)
            {
                throw new BuildFailedException($"已取消{DisplayName}打包：缺少转换 SDK。");
            }

            string webglDirectory = Path.Combine(context.OutputDirectory, "webgl");
            return RunUnityBuildPlayer(context, webglDirectory);
        }

        private static IMiniGameExporter FindBestExporter(EFrameworkBuildPlatform platform)
        {
            IMiniGameExporter best = null;
            foreach (Type type in TypeCache.GetTypesDerivedFrom<IMiniGameExporter>())
            {
                if (type.IsAbstract || type.IsInterface || type.ContainsGenericParameters)
                {
                    continue;
                }

                if (!(Activator.CreateInstance(type) is IMiniGameExporter candidate))
                {
                    continue;
                }

                if (candidate.Platform != platform || !candidate.IsAvailable)
                {
                    continue;
                }

                if (best == null || candidate.Priority > best.Priority)
                {
                    best = candidate;
                }
            }

            return best;
        }
    }

    /// <summary>
    /// 微信小游戏一键打包策略（打包微小）。
    /// </summary>
    internal sealed class WeChatMiniGameBuildTarget : MiniGamePlatformBuildTargetBase
    {
        /// <summary>平台标识。</summary>
        public override EFrameworkBuildPlatform Platform => EFrameworkBuildPlatform.WeChatMiniGame;

        /// <summary>中文平台名称。</summary>
        public override string DisplayName => "微信小游戏";

        /// <summary>相对于工程根目录的输出目录。</summary>
        public override string RelativeOutputDirectory => "BuildArtifacts/WeChat";

        /// <summary>缺少微信 SDK 时的提示文案。</summary>
        protected override string MissingSdkHint =>
            "请先安装微信小游戏转换插件（com.qq.weixin.minigame），或实现 IMiniGameExporter。";
    }

    /// <summary>
    /// 抖音小游戏一键打包策略（打包抖小）。
    /// </summary>
    internal sealed class DouyinMiniGameBuildTarget : MiniGamePlatformBuildTargetBase
    {
        /// <summary>平台标识。</summary>
        public override EFrameworkBuildPlatform Platform => EFrameworkBuildPlatform.DouyinMiniGame;

        /// <summary>中文平台名称。</summary>
        public override string DisplayName => "抖音小游戏";

        /// <summary>相对于工程根目录的输出目录。</summary>
        public override string RelativeOutputDirectory => "BuildArtifacts/Douyin";

        /// <summary>缺少抖音 SDK 时的提示文案。</summary>
        protected override string MissingSdkHint =>
            "请先安装字节跳动小游戏转换工具（BGDT / StarkSDK），或为项目实现 IMiniGameExporter（Platform = DouyinMiniGame）。";
    }

    /// <summary>
    /// 通过反射自动适配字节跳动官方小游戏导出入口的默认导出器；工程也可注册更高优先级的自定义导出器覆盖。
    /// </summary>
    internal sealed class DouyinReflectionMiniGameExporter : IMiniGameExporter
    {
        private static readonly string[] m_candidateTypes =
        {
            "TTSDK.Tool.API",
            "StarkSDKSpace.Tool.API",
            "ByteGame.BuildTool.ByteGameBuilder"
        }; // 常见的抖音小游戏官方编辑器导出入口类型名。
        private static readonly string[] m_candidateMethods =
        {
            "BuildWebGL",
            "Build",
            "DoExport"
        }; // 常见的无参导出方法名。

        /// <summary>适配平台为抖音小游戏。</summary>
        public EFrameworkBuildPlatform Platform => EFrameworkBuildPlatform.DouyinMiniGame;

        /// <summary>默认反射适配优先级低于显式 SDK 适配器。</summary>
        public int Priority => 50;

        /// <summary>当前域中存在可调用的抖音官方导出入口时返回 true。</summary>
        public bool IsAvailable => FindExportMethod() != null;

        /// <summary>
        /// 调用反射发现的抖音小游戏官方导出入口并输出目录路径。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <returns>抖音小游戏输出目录绝对路径。</returns>
        /// <exception cref="BuildFailedException">反射调用导出入口失败。</exception>
        public string Export(FrameworkBuildContext context)
        {
            MethodInfo method = FindExportMethod();
            if (method == null)
            {
                throw new BuildFailedException("未找到可用的抖音小游戏导出入口。");
            }

            Directory.CreateDirectory(context.OutputDirectory);
            string previousPythonUtf8 = Environment.GetEnvironmentVariable("PYTHONUTF8");
            try
            {
                Environment.SetEnvironmentVariable("PYTHONUTF8", "1");
                method.Invoke(null, null);
            }
            catch (Exception exception)
            {
                throw new BuildFailedException($"抖音小游戏导出失败：{exception.GetBaseException().Message}");
            }
            finally
            {
                Environment.SetEnvironmentVariable("PYTHONUTF8", previousPythonUtf8);
            }

            return context.OutputDirectory;
        }

        private static MethodInfo FindExportMethod()
        {
            var assemblies = new List<Assembly>(AppDomain.CurrentDomain.GetAssemblies());
            foreach (string typeName in m_candidateTypes)
            {
                foreach (Assembly assembly in assemblies)
                {
                    Type type = assembly.GetType(typeName, false);
                    if (type == null)
                    {
                        continue;
                    }

                    foreach (string methodName in m_candidateMethods)
                    {
                        MethodInfo method = type.GetMethod(
                            methodName,
                            BindingFlags.Public | BindingFlags.Static,
                            null,
                            Type.EmptyTypes,
                            null);
                        if (method != null)
                        {
                            return method;
                        }
                    }
                }
            }

            return null;
        }
    }
}
