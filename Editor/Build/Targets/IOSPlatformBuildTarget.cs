using System.IO;
using UnityEditor;
using UnityEditor.Build;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// iOS 平台一键打包策略（IL2CPP + 高级代码裁剪 + Xcode 工程导出）。
    /// </summary>
    internal sealed class IOSPlatformBuildTarget : PlatformBuildTargetBase
    {
        /// <summary>平台标识。</summary>
        public override EFrameworkBuildPlatform Platform => EFrameworkBuildPlatform.IOS;

        /// <summary>中文平台名称。</summary>
        public override string DisplayName => "iOS";

        /// <summary>对应的 Unity BuildTarget。</summary>
        public override BuildTarget UnityTarget => BuildTarget.iOS;

        /// <summary>对应的 Unity BuildTargetGroup。</summary>
        public override BuildTargetGroup TargetGroup => BuildTargetGroup.iOS;

        /// <summary>相对于工程根目录的输出目录。</summary>
        public override string RelativeOutputDirectory => "BuildArtifacts/iOS";

        /// <summary>
        /// 配置 iOS IL2CPP、包体裁剪与脚本 API 兼容级别。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        public override void ConfigurePlayerSettings(FrameworkBuildContext context)
        {
            base.ConfigurePlayerSettings(context);
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.iOS, ManagedStrippingLevel.High);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.iOS, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.iOS, ApiCompatibilityLevel.NET_Unity_4_8);
        }

        /// <summary>
        /// 导出可交由 Xcode 编译归档的 iOS 工程目录。
        /// </summary>
        /// <param name="context">当前打包上下文。</param>
        /// <returns>生成的 Xcode 工程目录绝对路径。</returns>
        public override string ExportPlayer(FrameworkBuildContext context)
        {
            string outputDirectory = Path.Combine(context.OutputDirectory, GetSafeProductName());
            return RunUnityBuildPlayer(context, outputDirectory);
        }
    }
}
