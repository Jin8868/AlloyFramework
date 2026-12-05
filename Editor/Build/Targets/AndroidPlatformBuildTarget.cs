using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine.Rendering;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 安卓平台一键打包策略（IL2CPP + ARM64 + 高级代码裁剪）。
    /// </summary>
    internal sealed class AndroidPlatformBuildTarget : PlatformBuildTargetBase
    {
        /// <summary>平台标识。</summary>
        public override EFrameworkBuildPlatform Platform => EFrameworkBuildPlatform.Android;

        /// <summary>中文平台名称。</summary>
        public override string DisplayName => "安卓";

        /// <summary>对应的 Unity BuildTarget。</summary>
        public override BuildTarget UnityTarget => BuildTarget.Android;

        /// <summary>对应的 Unity BuildTargetGroup。</summary>
        public override BuildTargetGroup TargetGroup => BuildTargetGroup.Android;

        /// <summary>相对于工程根目录的输出目录。</summary>
        public override string RelativeOutputDirectory => "BuildArtifacts/Android";

        /// <summary>
        /// 校验安卓构建选项，要求关闭 Export Project 以直接输出安装包。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <exception cref="BuildFailedException">已开启 Export Project 导出工程模式。</exception>
        public override void ValidateEnvironment(FrameworkBuildContext context)
        {
            if (EditorUserBuildSettings.exportAsGoogleAndroidProject)
            {
                throw new BuildFailedException("一键打包安卓需要关闭 Export Project，直接生成 APK 或 AAB。");
            }
        }

        /// <summary>
        /// 配置安卓 IL2CPP、OpenGLES3 单图形后端、ARM64、包体裁剪与最低 SDK 版本。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        public override void ConfigurePlayerSettings(FrameworkBuildContext context)
        {
            base.ConfigurePlayerSettings(context);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.High);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.Android, ApiCompatibilityLevel.NET_Unity_4_8);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel24)
            {
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            }
        }

        /// <summary>
        /// 构建安卓 APK 或 AAB 安装包。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <returns>生成的安装包绝对路径。</returns>
        public override string ExportPlayer(FrameworkBuildContext context)
        {
            string extension = EditorUserBuildSettings.buildAppBundle ? ".aab" : ".apk";
            string outputPath = Path.Combine(context.OutputDirectory, GetSafeProductName() + extension);
            return RunUnityBuildPlayer(context, outputPath);
        }
    }
}
