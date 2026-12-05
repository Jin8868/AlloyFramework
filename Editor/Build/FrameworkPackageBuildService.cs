using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 提供供一键打包、补丁生成与小游戏导出复用的 YooAsset 资源包构建服务。
    /// </summary>
    public static class FrameworkPackageBuildService
    {
        private const string COLLECTORSETTINGPATH =
            "Assets/Settings/YooAsset/AssetBundleCollectorSetting.asset"; // YooAsset 收集器配置文件路径。

        /// <summary>
        /// 按指定版本号构建目标资源包，并按需同步到 StreamingAssets。
        /// </summary>
        /// <param name="packageName">YooAsset 资源包名称。</param>
        /// <param name="version">本次构建的包版本号。</param>
        /// <param name="copyBuildin">是否清空并复制到 StreamingAssets 内置目录。</param>
        /// <returns>构建成功的包输出目录路径。</returns>
        /// <exception cref="BuildFailedException">构建校验或管线执行失败。</exception>
        public static string Build(string packageName, string version, bool copyBuildin)
        {
            AssetBundleCollectorSettingData.Setting.CheckPackageConfigError(packageName);
            bool isDefaultAssetBundle = packageName == ResourceSettings.DefaultPackageName;
            string pipelineName = (isDefaultAssetBundle
                ? EBuildPipeline.ScriptableBuildPipeline
                : EBuildPipeline.RawFileBuildPipeline).ToString();

            BuildParameters parameters;
            if (isDefaultAssetBundle)
            {
                parameters = new ScriptableBuildParameters
                {
                    EnableSharePackRule = true,
                    VerifyBuildingResult = true,
                    FileNameStyle = AssetBundleBuilderSetting.GetPackageFileNameStyle(packageName, pipelineName),
                    CompressOption = AssetBundleBuilderSetting.GetPackageCompressOption(packageName, pipelineName),
                    ClearBuildCacheFiles = AssetBundleBuilderSetting.GetPackageClearBuildCache(
                        packageName, pipelineName),
                    UseAssetDependencyDB = AssetBundleBuilderSetting.GetPackageUseAssetDependencyDB(
                        packageName, pipelineName),
                    EncryptionServices = CreateService<IEncryptionServices>(
                        AssetBundleBuilderSetting.GetPackageEncyptionServicesClassName(packageName, pipelineName)),
                    ManifestProcessServices = CreateService<IManifestProcessServices>(
                        AssetBundleBuilderSetting.GetPackageManifestProcessServicesClassName(
                            packageName, pipelineName)),
                    ManifestRestoreServices = CreateService<IManifestRestoreServices>(
                        AssetBundleBuilderSetting.GetPackageManifestRestoreServicesClassName(
                            packageName, pipelineName)),
                    BuiltinShadersBundleName = DefaultPackRule.CreateShadersPackRuleResult().GetBundleName(
                        packageName, AssetBundleCollectorSettingData.Setting.UniqueBundleName)
                };
            }
            else
            {
                parameters = new RawFileBuildParameters
                {
                    FileNameStyle = EFileNameStyle.HashName,
                    IncludePathInHash = true
                };
            }

            // 主包复制全部内置资源；热更补丁不改动 StreamingAssets。
            parameters.BuildOutputRoot = AssetBundleBuilderHelper.GetDefaultBuildOutputRoot();
            parameters.BuildinFileRoot = AssetBundleBuilderHelper.GetStreamingAssetsRoot();
            parameters.BuildPipeline = pipelineName;
            parameters.BuildBundleType = (int)(isDefaultAssetBundle
                ? EBuildBundleType.AssetBundle
                : EBuildBundleType.RawBundle);
            parameters.BuildTarget = EditorUserBuildSettings.activeBuildTarget;
            parameters.PackageName = packageName;
            parameters.PackageVersion = version;
            parameters.BuildinFileCopyOption = copyBuildin
                ? EBuildinFileCopyOption.ClearAndCopyAll
                : EBuildinFileCopyOption.None;
            parameters.BuildinFileCopyParams = string.Empty;

            YooAsset.Editor.BuildResult result = isDefaultAssetBundle
                ? new ScriptableBuildPipeline().Run(parameters, true)
                : new RawFileBuildPipeline().Run(parameters, true);
            if (!result.Success)
            {
                throw new BuildFailedException($"{packageName} 构建失败：{result.ErrorInfo}");
            }

            return result.OutputPackageDirectory;
        }

        /// <summary>
        /// 按资源文件指纹增量检查并构建内置资源包，无变更时跳过重复构建。
        /// </summary>
        /// <param name="projectRoot">Unity 工程根目录绝对路径。</param>
        /// <param name="buildTarget">目标构建平台。</param>
        /// <param name="packageName">资源包名称。</param>
        /// <param name="version">需要重打时使用的版本号。</param>
        /// <returns>发生重打时返回新输出目录，跳过重打时返回 null。</returns>
        public static string EnsureBuiltIncrementally(
            string projectRoot,
            BuildTarget buildTarget,
            string packageName,
            string version)
        {
            string catalogPath = Path.Combine(
                Application.streamingAssetsPath, "yoo", packageName, "BuildinCatalog.bytes");
            string stampPath = Path.Combine(
                projectRoot, "Library", $"AlloyBuildStamp_{buildTarget}_{packageName}.txt");
            string currentFingerprint = ComputePackageFingerprint(projectRoot, buildTarget, packageName);

            // 内置目录完整且指纹与上次同平台构建一致时直接复用。
            if (File.Exists(catalogPath) && File.Exists(stampPath))
            {
                string previousFingerprint = File.ReadAllText(stampPath, Encoding.UTF8).Trim();
                if (string.Equals(previousFingerprint, currentFingerprint, StringComparison.Ordinal))
                {
                    Debug.Log($"[Build] {packageName} ({buildTarget}) 资源无变更，跳过重打 YooAsset 资源包。");
                    return null;
                }
            }

            string outputDirectory = Build(packageName, version, true);
            Directory.CreateDirectory(Path.GetDirectoryName(stampPath));
            File.WriteAllText(stampPath, currentFingerprint, new UTF8Encoding(false));
            return outputDirectory;
        }

        private static string ComputePackageFingerprint(
            string projectRoot,
            BuildTarget buildTarget,
            string packageName)
        {
            var entries = new List<string>
            {
                "Target:" + buildTarget,
                "Package:" + packageName
            };

            AppendFileEntry(entries, projectRoot, Path.Combine(projectRoot, COLLECTORSETTINGPATH));

            AssetBundleCollectorPackage targetPackage = null;
            foreach (AssetBundleCollectorPackage package in AssetBundleCollectorSettingData.Setting.Packages)
            {
                if (package.PackageName == packageName)
                {
                    targetPackage = package;
                    break;
                }
            }

            if (targetPackage != null)
            {
                foreach (AssetBundleCollectorGroup group in targetPackage.Groups)
                {
                    foreach (AssetBundleCollector collector in group.Collectors)
                    {
                        if (string.IsNullOrWhiteSpace(collector.CollectPath))
                        {
                            continue;
                        }

                        string fullPath = Path.Combine(projectRoot, collector.CollectPath);
                        if (Directory.Exists(fullPath))
                        {
                            AppendDirectoryEntries(entries, projectRoot, fullPath);
                        }
                        else if (File.Exists(fullPath))
                        {
                            AppendFileEntry(entries, projectRoot, fullPath);
                        }
                    }
                }
            }

            entries.Sort(StringComparer.Ordinal);
            using (SHA256 algorithm = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(string.Join("\n", entries));
                byte[] hash = algorithm.ComputeHash(bytes);
                var builder = new StringBuilder(hash.Length * 2);
                for (int index = 0; index < hash.Length; index++)
                {
                    builder.Append(hash[index].ToString("x2", CultureInfo.InvariantCulture));
                }

                return builder.ToString();
            }
        }

        private static void AppendDirectoryEntries(List<string> entries, string projectRoot, string directoryPath)
        {
            foreach (string filePath in Directory.GetFiles(directoryPath, "*", SearchOption.AllDirectories))
            {
                AppendFileEntry(entries, projectRoot, filePath);
            }
        }

        private static void AppendFileEntry(List<string> entries, string projectRoot, string filePath)
        {
            if (!File.Exists(filePath))
            {
                return;
            }

            var info = new FileInfo(filePath);
            string relativePath = filePath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase)
                ? filePath.Substring(projectRoot.Length).TrimStart('\\', '/')
                : filePath;
            entries.Add($"{relativePath.Replace('\\', '/')}|{info.Length}|{info.LastWriteTimeUtc.Ticks}");
        }

        private static T CreateService<T>(string className) where T : class
        {
            if (string.IsNullOrEmpty(className))
            {
                return null;
            }

            foreach (Type type in EditorTools.GetAssignableTypes(typeof(T)))
            {
                if (type.FullName == className)
                {
                    return Activator.CreateInstance(type) as T;
                }
            }

            throw new BuildFailedException($"无法创建资源构建服务：{className}");
        }
    }
}
