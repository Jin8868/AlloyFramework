using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 统一编排安卓、iOS、微信小游戏、抖音小游戏的一键打包与热更新补丁发布流程。
    /// </summary>
    public static class FrameworkBuildPipeline
    {
        private const string MENUROOT = "★AlloyFramework★/一键打包/"; // 一键打包统一菜单根路径。
        private static readonly Dictionary<EFrameworkBuildPlatform, IPlatformBuildTarget> m_targets =
            new Dictionary<EFrameworkBuildPlatform, IPlatformBuildTarget>
            {
                { EFrameworkBuildPlatform.Android, new AndroidPlatformBuildTarget() },
                { EFrameworkBuildPlatform.IOS, new IOSPlatformBuildTarget() },
                { EFrameworkBuildPlatform.WeChatMiniGame, new WeChatMiniGameBuildTarget() },
                { EFrameworkBuildPlatform.DouyinMiniGame, new DouyinMiniGameBuildTarget() }
            }; // 内置四端平台构建策略表。
        private static bool m_isRunning; // 防止同一编辑器实例并发执行构建。
        private static string m_currentStep; // 当前执行步骤名称，用于日志定位。
        private static Stopwatch m_stepTimer; // 当前步骤耗时计时器。

        [MenuItem(MENUROOT + "打包安卓", false, 50)]
        private static void BuildAndroidMenu()
        {
            Build(EFrameworkBuildPlatform.Android);
        }

        [MenuItem(MENUROOT + "打包IOS", false, 51)]
        private static void BuildIOSMenu()
        {
            Build(EFrameworkBuildPlatform.IOS);
        }

        [MenuItem(MENUROOT + "打包微小", false, 52)]
        private static void BuildWeChatMiniGameMenu()
        {
            Build(EFrameworkBuildPlatform.WeChatMiniGame);
        }

        [MenuItem(MENUROOT + "打包抖小", false, 53)]
        private static void BuildDouyinMiniGameMenu()
        {
            Build(EFrameworkBuildPlatform.DouyinMiniGame);
        }

        [MenuItem(MENUROOT + "生成热更新补丁", false, 70)]
        private static void BuildPatchMenu()
        {
            BuildPatch();
        }

        /// <summary>
        /// 按指定平台执行一键完整打包（切平台、校验、构建内置资源、出包并按需发布本地清单）。
        /// </summary>
        /// <param name="platform">目标平台类型。</param>
        /// <returns>生成的安装包或导出工程目录绝对路径。</returns>
        /// <exception cref="BuildFailedException">环境不满足、目标模块缺失或构建失败。</exception>
        public static string Build(EFrameworkBuildPlatform platform)
        {
            if (!m_targets.TryGetValue(platform, out IPlatformBuildTarget target))
            {
                throw new BuildFailedException($"未注册目标平台构建策略：{platform}");
            }

            CheckEditorState();
            m_isRunning = true;
            var totalTimer = Stopwatch.StartNew();
            BeginStep("环境检查与目标切换", target.DisplayName);
            try
            {
                AssetDatabase.SaveAssets();
                EnsureTargetSupportedAndActive(target.TargetGroup, target.UnityTarget);
                FrameworkBootSettings settings = FrameworkBootSettingsLoader.Load();
                string[] scenes = CollectEnabledScenes();
                string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string outputDirectory = Path.GetFullPath(Path.Combine(projectRoot, target.RelativeOutputDirectory));
                string releaseID = CreateReleaseID();

                var context = new FrameworkBuildContext(
                    target.Platform,
                    target.UnityTarget,
                    target.TargetGroup,
                    settings,
                    projectRoot,
                    outputDirectory,
                    releaseID,
                    scenes);

                target.ValidateEnvironment(context);
                target.ConfigurePlayerSettings(context);
                AssetDatabase.SaveAssets();
                EndStep("完成", $"平台={target.DisplayName} ({target.UnityTarget})，资源模式={settings.ResourceMode}");

                List<IFrameworkBuildExtension> extensions = DiscoverExtensions();
                InvokeBeforeBuildPackages(extensions, context, false);
                BuildPackages(context, target.UseIncrementalPackageBuild, true);

                BeginStep("平台出包与导出", target.DisplayName);
                string artifactPath = target.ExportPlayer(context);
                EndStep("完成", $"产物={artifactPath}");

                if (settings.ResourceMode == EGameResourceMode.HotUpdate && context.BuiltPackages.Count > 0)
                {
                    BeginStep("发布本地资源清单", $"渠道={settings.Channel}");
                    string published = PublishRelease(context);
                    EndStep("完成", $"版本={context.ReleaseID}，目录={published}");
                }

                InvokeAfterBuild(extensions, context, artifactPath, false);
                Debug.Log(
                    $"[Build][全部完成] {target.DisplayName} | 总耗时={totalTimer.Elapsed.TotalSeconds:F1}秒 | {artifactPath}");
                if (!Application.isBatchMode)
                {
                    EditorUtility.RevealInFinder(artifactPath);
                }

                return artifactPath;
            }
            catch (Exception exception)
            {
                EndStep("失败", exception.Message);
                Debug.LogError($"[Build][构建失败] {target.DisplayName} | 总耗时={totalTimer.Elapsed.TotalSeconds:F1}秒");
                Debug.LogException(exception);
                throw;
            }
            finally
            {
                ResetState();
            }
        }

        /// <summary>
        /// 为当前激活构建目标生成热更新资源补丁，并发布到本地 LocalCDN 目录。
        /// </summary>
        /// <returns>发布完成的版本目录绝对路径。</returns>
        /// <exception cref="BuildFailedException">环境不满足或补丁构建失败。</exception>
        public static string BuildPatch()
        {
            CheckEditorState();
            m_isRunning = true;
            var totalTimer = Stopwatch.StartNew();
            BuildTarget unityTarget = EditorUserBuildSettings.activeBuildTarget;
            BuildTargetGroup targetGroup = BuildPipeline.GetBuildTargetGroup(unityTarget);
            BeginStep("热更新补丁检查", unityTarget.ToString());
            try
            {
                AssetDatabase.SaveAssets();
                if (!BuildPipeline.IsBuildTargetSupported(targetGroup, unityTarget))
                {
                    throw new BuildFailedException($"缺少 {unityTarget} 平台模块，请通过 Unity Hub 安装。");
                }

                FrameworkBootSettings settings = FrameworkBootSettingsLoader.Load();
                string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string releaseID = CreateReleaseID();
                var context = new FrameworkBuildContext(
                    ResolvePlatformFromUnityTarget(unityTarget),
                    unityTarget,
                    targetGroup,
                    settings,
                    projectRoot,
                    Path.GetFullPath(Path.Combine(projectRoot, "BuildArtifacts", "LocalCDN")),
                    releaseID,
                    CollectEnabledScenes());
                EndStep("完成", $"平台={unityTarget}，渠道={settings.Channel}");

                List<IFrameworkBuildExtension> extensions = DiscoverExtensions();
                InvokeBeforeBuildPackages(extensions, context, true);
                BuildPackages(context, false, false);

                BeginStep("发布热更新补丁", $"版本={context.ReleaseID}");
                string published = PublishRelease(context);
                EndStep("完成", $"输出={published}");

                InvokeAfterBuild(extensions, context, published, true);
                Debug.Log($"[Build][补丁完成] {unityTarget} | 总耗时={totalTimer.Elapsed.TotalSeconds:F1}秒 | {published}");
                return published;
            }
            catch (Exception exception)
            {
                EndStep("失败", exception.Message);
                Debug.LogError($"[Build][补丁失败] 总耗时={totalTimer.Elapsed.TotalSeconds:F1}秒");
                Debug.LogException(exception);
                throw;
            }
            finally
            {
                ResetState();
            }
        }

        private static void EnsureTargetSupportedAndActive(BuildTargetGroup targetGroup, BuildTarget target)
        {
            if (!BuildPipeline.IsBuildTargetSupported(targetGroup, target))
            {
                throw new BuildFailedException($"缺少 {target} 平台模块，请通过 Unity Hub 安装对应模块后重试。");
            }

            if (EditorUserBuildSettings.activeBuildTarget != target)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(targetGroup, target))
                {
                    throw new BuildFailedException($"无法切换到目标平台：{target}");
                }
            }
        }

        private static string[] CollectEnabledScenes()
        {
            var scenes = new List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled && !string.IsNullOrWhiteSpace(scene.path))
                {
                    scenes.Add(scene.path);
                }
            }

            if (scenes.Count == 0)
            {
                throw new BuildFailedException("Build Settings 中没有启用的启动场景，请至少启用 Boot.unity。");
            }

            return scenes.ToArray();
        }

        private static void BuildPackages(FrameworkBuildContext context, bool incremental, bool copyBuildin)
        {
            var packageNames = new List<string>(context.ExtraPackages)
            {
                ResourceSettings.DefaultPackageName
            };

            for (int index = 0; index < packageNames.Count; index++)
            {
                string packageName = packageNames[index];
                BeginStep($"构建资源包 ({index + 1}/{packageNames.Count})", packageName);
                string version = CreateReleaseID();
                string outputDirectory = incremental && copyBuildin
                    ? FrameworkPackageBuildService.EnsureBuiltIncrementally(
                        context.ProjectRoot, context.UnityTarget, packageName, version)
                    : FrameworkPackageBuildService.Build(packageName, version, copyBuildin);
                if (!string.IsNullOrEmpty(outputDirectory))
                {
                    context.BuiltPackages.Add(new FrameworkBuiltPackageInfo
                    {
                        PackageName = packageName,
                        Version = version,
                        OutputDirectory = outputDirectory
                    });
                    EndStep("完成", $"版本={version}，目录={Path.GetFullPath(outputDirectory)}");
                }
                else
                {
                    EndStep("跳过", $"{packageName} 无资源变更，复用已有内置资源");
                }
            }
        }

        private static string PublishRelease(FrameworkBuildContext context)
        {
            string root = Path.Combine(
                context.ProjectRoot,
                "BuildArtifacts",
                "LocalCDN",
                context.UnityTarget.ToString(),
                context.BootSettings.Channel);
            if (!string.IsNullOrEmpty(context.BaselineID))
            {
                root = Path.Combine(root, "baselines", context.BaselineID);
            }

            string destination = Path.Combine(root, "releases", context.ReleaseID);
            var manifest = new FrameworkReleaseManifest
            {
                Platform = context.UnityTarget.ToString(),
                ReleaseID = context.ReleaseID,
                Packages = new FrameworkReleasePackage[context.BuiltPackages.Count]
            };

            for (int index = 0; index < context.BuiltPackages.Count; index++)
            {
                FrameworkBuiltPackageInfo info = context.BuiltPackages[index];
                manifest.Packages[index] = new FrameworkReleasePackage
                {
                    Name = info.PackageName,
                    Version = info.Version
                };
            }

            string json = JsonUtility.ToJson(manifest, true);
            string staging = Path.Combine(root, "staging", context.ReleaseID);
            if (Directory.Exists(destination))
            {
                throw new BuildFailedException("发布目录已存在，拒绝覆盖不可变版本：" + destination);
            }

            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }

            Directory.CreateDirectory(staging);
            for (int index = 0; index < context.BuiltPackages.Count; index++)
            {
                FrameworkBuiltPackageInfo info = context.BuiltPackages[index];
                string copyPath = Path.Combine(staging, info.PackageName);
                CopyDirectory(info.OutputDirectory, copyPath);
            }

            File.WriteAllText(Path.Combine(staging, "release-manifest.json"), json);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            Directory.Move(staging, destination);

            // 完整发布提交后原子替换 release.json 指针。
            string pointer = Path.Combine(root, "release.json");
            string pending = pointer + ".pending";
            File.WriteAllText(pending, json);
            if (File.Exists(pointer))
            {
                File.Replace(pending, pointer, null);
            }
            else
            {
                File.Move(pending, pointer);
            }

            return destination;
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string relative = file.Substring(source.TrimEnd('/', '\\').Length).TrimStart('/', '\\');
                string target = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, false);
            }
        }

        private static List<IFrameworkBuildExtension> DiscoverExtensions()
        {
            var extensions = new List<IFrameworkBuildExtension>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<IFrameworkBuildExtension>())
            {
                if (type.IsAbstract || type.IsInterface || type.ContainsGenericParameters)
                {
                    continue;
                }

                if (Activator.CreateInstance(type) is IFrameworkBuildExtension extension)
                {
                    extensions.Add(extension);
                }
            }

            extensions.Sort((left, right) => left.Order.CompareTo(right.Order));
            return extensions;
        }

        private static void InvokeBeforeBuildPackages(
            List<IFrameworkBuildExtension> extensions,
            FrameworkBuildContext context,
            bool isPatch)
        {
            foreach (IFrameworkBuildExtension extension in extensions)
            {
                extension.OnBeforeBuildPackages(context, isPatch);
            }
        }

        private static void InvokeAfterBuild(
            List<IFrameworkBuildExtension> extensions,
            FrameworkBuildContext context,
            string artifactPath,
            bool isPatch)
        {
            foreach (IFrameworkBuildExtension extension in extensions)
            {
                extension.OnAfterBuild(context, artifactPath, isPatch);
            }
        }

        private static EFrameworkBuildPlatform ResolvePlatformFromUnityTarget(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.Android:
                    return EFrameworkBuildPlatform.Android;
                case BuildTarget.iOS:
                    return EFrameworkBuildPlatform.IOS;
                default:
                    return EFrameworkBuildPlatform.WeChatMiniGame;
            }
        }

        private static string CreateReleaseID()
        {
            return DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        }

        private static void CheckEditorState()
        {
            if (m_isRunning || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                throw new BuildFailedException("请先退出运行模式并等待脚本编译完成，不能并发执行构建。");
            }
        }

        private static void BeginStep(string step, string detail)
        {
            m_currentStep = step;
            m_stepTimer = Stopwatch.StartNew();
            Debug.Log($"[Build][开始] {step} | {detail}");
        }

        private static void EndStep(string status, string detail)
        {
            double seconds = m_stepTimer == null ? 0d : m_stepTimer.Elapsed.TotalSeconds;
            string message = $"[Build][{status}] {m_currentStep} | 耗时={seconds:F1}秒 | {detail}";
            if (status == "失败")
            {
                Debug.LogError(message);
            }
            else
            {
                Debug.Log(message);
            }

            m_stepTimer?.Stop();
        }

        private static void ResetState()
        {
            m_isRunning = false;
            m_currentStep = null;
            m_stepTimer = null;
            EditorUtility.ClearProgressBar();
        }
    }
}
