using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 框架一键打包支持的目标平台枚举。
    /// </summary>
    public enum EFrameworkBuildPlatform
    {
        Android,
        IOS,
        WeChatMiniGame,
        DouyinMiniGame
    }

    /// <summary>
    /// 单次构建已生成的资源包目录与版本记录。
    /// </summary>
    public sealed class FrameworkBuiltPackageInfo
    {
        /// <summary>YooAsset 资源包名称。</summary>
        public string PackageName;

        /// <summary>本次生成的版本号。</summary>
        public string Version;

        /// <summary>构建产物所在目录路径。</summary>
        public string OutputDirectory;
    }

    /// <summary>
    /// 贯穿单次一键打包全流程的共享上下文。
    /// </summary>
    public sealed class FrameworkBuildContext
    {
        private readonly List<string> m_extraPackages = new List<string>(); // 扩展模块声明的额外资源包名。
        private readonly List<FrameworkBuiltPackageInfo> m_builtPackages =
            new List<FrameworkBuiltPackageInfo>(); // 本轮已完成构建的资源包记录。

        /// <summary>
        /// 创建单次打包上下文。
        /// </summary>
        /// <param name="platform">目标平台类型。</param>
        /// <param name="unityTarget">对应的 Unity 构建目标。</param>
        /// <param name="targetGroup">对应的 Unity 构建目标组。</param>
        /// <param name="bootSettings">通过校验的项目启动配置。</param>
        /// <param name="projectRoot">Unity 工程根目录绝对路径。</param>
        /// <param name="outputDirectory">本次平台产物输出根目录绝对路径。</param>
        /// <param name="releaseID">本次构建的唯一版本标识。</param>
        /// <param name="enabledScenes">Build Settings 中启用的场景路径列表。</param>
        public FrameworkBuildContext(
            EFrameworkBuildPlatform platform,
            BuildTarget unityTarget,
            BuildTargetGroup targetGroup,
            FrameworkBootSettings bootSettings,
            string projectRoot,
            string outputDirectory,
            string releaseID,
            string[] enabledScenes)
        {
            Platform = platform;
            UnityTarget = unityTarget;
            TargetGroup = targetGroup;
            BootSettings = bootSettings ?? throw new ArgumentNullException(nameof(bootSettings));
            ProjectRoot = projectRoot ?? throw new ArgumentNullException(nameof(projectRoot));
            OutputDirectory = outputDirectory ?? throw new ArgumentNullException(nameof(outputDirectory));
            ReleaseID = releaseID ?? throw new ArgumentNullException(nameof(releaseID));
            EnabledScenes = enabledScenes ?? throw new ArgumentNullException(nameof(enabledScenes));
        }

        /// <summary>当前打包平台枚举。</summary>
        public EFrameworkBuildPlatform Platform { get; }

        /// <summary>Unity 构建目标。</summary>
        public BuildTarget UnityTarget { get; }

        /// <summary>Unity 构建目标组。</summary>
        public BuildTargetGroup TargetGroup { get; }

        /// <summary>当前项目的启动配置资产。</summary>
        public FrameworkBootSettings BootSettings { get; }

        /// <summary>Unity 工程根目录绝对路径。</summary>
        public string ProjectRoot { get; }

        /// <summary>平台产物输出根目录绝对路径。</summary>
        public string OutputDirectory { get; }

        /// <summary>本次发布的唯一版本标识。</summary>
        public string ReleaseID { get; }

        /// <summary>可选的主包基线标识，由扩展模块按需填充。</summary>
        public string BaselineID { get; set; }

        /// <summary>本次参与构建的启用场景路径。</summary>
        public string[] EnabledScenes { get; }

        /// <summary>扩展模块注册的额外内置资源包名称列表。</summary>
        public IReadOnlyList<string> ExtraPackages => m_extraPackages;

        /// <summary>本轮已构建完成的资源包记录列表。</summary>
        public List<FrameworkBuiltPackageInfo> BuiltPackages => m_builtPackages;

        /// <summary>
        /// 注册一个需要在 Player 构建前一并打包的额外 YooAsset 资源包。
        /// </summary>
        /// <param name="packageName">额外资源包名称。</param>
        public void AddExtraPackage(string packageName)
        {
            if (string.IsNullOrWhiteSpace(packageName) ||
                packageName == ResourceSettings.DefaultPackageName ||
                m_extraPackages.Contains(packageName))
            {
                return;
            }

            m_extraPackages.Add(packageName);
        }
    }

    /// <summary>
    /// 抽象单个目标平台的一键打包策略。
    /// </summary>
    public interface IPlatformBuildTarget
    {
        /// <summary>平台标识。</summary>
        EFrameworkBuildPlatform Platform { get; }

        /// <summary>用于日志与提示展示的中文平台名称。</summary>
        string DisplayName { get; }

        /// <summary>对应的 Unity BuildTarget。</summary>
        BuildTarget UnityTarget { get; }

        /// <summary>对应的 Unity BuildTargetGroup。</summary>
        BuildTargetGroup TargetGroup { get; }

        /// <summary>相对于工程根目录的输出路径。</summary>
        string RelativeOutputDirectory { get; }

        /// <summary>该平台是否支持通过增量指纹跳过未变更的内置资源重打。</summary>
        bool UseIncrementalPackageBuild { get; }

        /// <summary>
        /// 在切换平台后、构建资源包前校验平台环境参数。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        void ValidateEnvironment(FrameworkBuildContext context);

        /// <summary>
        /// 配置该平台所需的 PlayerSettings 与渲染后端参数。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        void ConfigurePlayerSettings(FrameworkBuildContext context);

        /// <summary>
        /// 执行最终 Player 构建或小游戏工程导出。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <returns>生成的安装包或导出目录路径。</returns>
        string ExportPlayer(FrameworkBuildContext context);
    }

    /// <summary>
    /// 小游戏转换 SDK 导出器契约，供微信、抖音等转换工具按需实现。
    /// </summary>
    public interface IMiniGameExporter
    {
        /// <summary>适配的小游戏平台类型。</summary>
        EFrameworkBuildPlatform Platform { get; }

        /// <summary>导出器优先级，数值越大越优先选用。</summary>
        int Priority { get; }

        /// <summary>当前环境中该 SDK 导出器是否可用。</summary>
        bool IsAvailable { get; }

        /// <summary>
        /// 执行小游戏生成与转换流程。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <returns>最终生成的小游戏目录路径。</returns>
        string Export(FrameworkBuildContext context);
    }

    /// <summary>
    /// 可选构建扩展钩子，供主分支重度模块（如音频或热更代码准备）无侵入挂载。
    /// </summary>
    public interface IFrameworkBuildExtension
    {
        /// <summary>扩展执行顺序，数值越小越先执行。</summary>
        int Order { get; }

        /// <summary>
        /// 在构建 YooAsset 资源包前执行准备逻辑。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <param name="isPatch">当前是否为仅构建补丁流程。</param>
        void OnBeforeBuildPackages(FrameworkBuildContext context, bool isPatch);

        /// <summary>
        /// 在平台导出或补丁发布完成后执行收尾逻辑。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <param name="artifactPath">最终产物路径。</param>
        /// <param name="isPatch">当前是否为仅构建补丁流程。</param>
        void OnAfterBuild(FrameworkBuildContext context, string artifactPath, bool isPatch);
    }

    /// <summary>
    /// 提供各目标平台共享的 PlayerSettings 配置与标准 BuildPipeline 调用辅助。
    /// </summary>
    public abstract class PlatformBuildTargetBase : IPlatformBuildTarget
    {
        /// <summary>平台标识。</summary>
        public abstract EFrameworkBuildPlatform Platform { get; }

        /// <summary>中文平台名称。</summary>
        public abstract string DisplayName { get; }

        /// <summary>对应的 Unity BuildTarget。</summary>
        public abstract BuildTarget UnityTarget { get; }

        /// <summary>对应的 Unity BuildTargetGroup。</summary>
        public abstract BuildTargetGroup TargetGroup { get; }

        /// <summary>相对于工程根目录的输出目录。</summary>
        public abstract string RelativeOutputDirectory { get; }

        /// <summary>默认每次完整出包重新同步内置资源，小游戏子类可覆盖为增量模式。</summary>
        public virtual bool UseIncrementalPackageBuild => false;

        /// <summary>
        /// 校验平台构建环境，子类可按需覆写额外约束。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        public virtual void ValidateEnvironment(FrameworkBuildContext context)
        {
        }

        /// <summary>
        /// 配置当前平台的公共裁剪与 HTTP 策略。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        public virtual void ConfigurePlayerSettings(FrameworkBuildContext context)
        {
            PlayerSettings.stripEngineCode = true;
            if (context.BootSettings.ResourceMode == EGameResourceMode.HotUpdate &&
                context.BootSettings.ServerURL.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            }
        }

        /// <summary>
        /// 执行最终平台导出。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <returns>产物路径。</returns>
        public abstract string ExportPlayer(FrameworkBuildContext context);

        /// <summary>
        /// 调用 Unity 标准 BuildPipeline.BuildPlayer 并校验构建结果。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <param name="locationPathName">输出文件或目录路径。</param>
        /// <returns>构建成功的完整路径。</returns>
        protected static string RunUnityBuildPlayer(FrameworkBuildContext context, string locationPathName)
        {
            string parentDirectory = Path.GetDirectoryName(locationPathName);
            if (!string.IsNullOrEmpty(parentDirectory))
            {
                Directory.CreateDirectory(parentDirectory);
            }

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = context.EnabledScenes,
                target = context.UnityTarget,
                targetGroup = context.TargetGroup,
                locationPathName = locationPathName,
                options = ResolveStandardBuildOptions()
            });

            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new BuildFailedException($"{context.Platform} 构建失败：{report.summary.result}");
            }

            return Path.GetFullPath(locationPathName);
        }

        /// <summary>
        /// 读取当前 EditorUserBuildSettings 中的开发与调试选项。
        /// </summary>
        /// <returns>组合后的 BuildOptions。</returns>
        protected static BuildOptions ResolveStandardBuildOptions()
        {
            BuildOptions options = BuildOptions.None;
            if (EditorUserBuildSettings.development)
            {
                options |= BuildOptions.Development;
                if (EditorUserBuildSettings.allowDebugging)
                {
                    options |= BuildOptions.AllowDebugging;
                }

                if (EditorUserBuildSettings.connectProfiler)
                {
                    options |= BuildOptions.ConnectWithProfiler;
                }
            }

            return options;
        }

        /// <summary>
        /// 配置小游戏共用的 WebGL2 图形后端。
        /// </summary>
        protected static void ConfigureWebGLGraphicsAPI()
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
        }

        /// <summary>
        /// 获取清理非法路径字符后的项目英文/安全文件名前缀。
        /// </summary>
        /// <returns>可用于输出文件名的产品名称。</returns>
        protected static string GetSafeProductName()
        {
            string rawName = string.IsNullOrWhiteSpace(PlayerSettings.productName)
                ? "Game"
                : PlayerSettings.productName.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                rawName = rawName.Replace(invalid, '_');
            }

            return string.IsNullOrWhiteSpace(rawName) ? "Game" : rawName;
        }
    }
}
