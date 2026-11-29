using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace AlloyFramework.Editor
{
    internal sealed class FrameworkModuleWindow : EditorWindow
    {
        private const string CONFIGURATIONPATH = "ProjectSettings/AlloyModules.json"; // 项目模块声明。
        private const string INSTALLERPATHVARIABLE = "ALLOY_MODULE_INSTALLER"; // 子进程使用的脚本路径。
        private const string MODULEIDVARIABLE = "ALLOY_MODULE_ID"; // 传给安装器的模块标识。
        private ModuleConfiguration m_configuration; // 当前项目声明的模块配置。
        private string m_projectRoot; // 当前 Unity 项目的根目录。
        private string m_installerPath; // 项目声明的切换脚本绝对路径。
        private string m_configurationMessage; // 配置未提供或无效时的说明。
        private string m_operationError; // 最近一次切换失败的说明。
        private Vector2 m_scrollPosition; // 模块列表的滚动位置。

        [MenuItem("★AlloyFramework★/模块管理", false, 2)]
        private static void Open()
        {
            var window = GetWindow<FrameworkModuleWindow>("框架模块");
            window.minSize = new Vector2(360, 220);
        }

        private void OnEnable()
        {
            m_projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            LoadConfiguration();
        }

        private void OnGUI()
        {
            if (GUILayout.Button("刷新模块列表", GUILayout.Width(110)))
            {
                LoadConfiguration();
            }

            if (!string.IsNullOrEmpty(m_configurationMessage))
            {
                EditorGUILayout.HelpBox(m_configurationMessage, MessageType.Info);
            }

            if (!string.IsNullOrEmpty(m_operationError))
            {
                EditorGUILayout.HelpBox(m_operationError, MessageType.Error);
            }

            if (m_configuration == null)
            {
                return;
            }

            m_scrollPosition = EditorGUILayout.BeginScrollView(m_scrollPosition);
            using (new EditorGUI.DisabledScope(
                       EditorApplication.isPlayingOrWillChangePlaymode ||
                       EditorApplication.isCompiling ||
                       EditorApplication.isUpdating))
            {
                foreach (var module in m_configuration.Modules)
                {
                    DrawModule(module);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawModule(ModuleEntry module)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(module.Title, module.Enabled ? "已启用" : "已停用");
                    if (GUILayout.Button(module.Enabled ? "停用" : "启用", GUILayout.Width(65)))
                    {
                        // 等待当前界面绘制完成后再修改资产和包依赖。
                        EditorApplication.delayCall += () => ChangeModule(module.ID, !module.Enabled);
                    }
                }

                if (!string.IsNullOrWhiteSpace(module.Description))
                {
                    EditorGUILayout.LabelField(module.Description, EditorStyles.wordWrappedLabel);
                }
            }
        }

        private void LoadConfiguration()
        {
            m_configuration = null;
            m_installerPath = null;
            m_configurationMessage = null;
            try
            {
                var configurationPath = Path.Combine(m_projectRoot, CONFIGURATIONPATH);
                if (!File.Exists(configurationPath))
                {
                    m_configurationMessage = $"当前项目未提供模块配置（{CONFIGURATIONPATH}）。";
                    return;
                }

                // 校验项目配置后再开放切换入口，避免模块标识歧义或启动无效安装器。
                var configuration = JsonUtility.FromJson<ModuleConfiguration>(File.ReadAllText(configurationPath));
                if (configuration == null || string.IsNullOrWhiteSpace(configuration.Installer))
                {
                    throw new InvalidDataException("未指定模块切换脚本。");
                }

                if (configuration.Modules == null || configuration.Modules.Length == 0)
                {
                    m_configurationMessage = "当前项目未声明可切换的模块。";
                    return;
                }

                var moduleIDs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var module in configuration.Modules)
                {
                    if (module == null ||
                        string.IsNullOrWhiteSpace(module.ID) ||
                        string.IsNullOrWhiteSpace(module.Title) ||
                        !moduleIDs.Add(module.ID))
                    {
                        throw new InvalidDataException("模块必须具有非空的名称和唯一的 ID。");
                    }
                }

                var installerPath = Path.GetFullPath(Path.Combine(m_projectRoot, configuration.Installer));
                if (!File.Exists(installerPath) ||
                    !string.Equals(Path.GetExtension(installerPath), ".ps1", StringComparison.OrdinalIgnoreCase))
                {
                    throw new FileNotFoundException($"找不到模块切换脚本：{installerPath}");
                }

                m_installerPath = installerPath;
                m_configuration = configuration;
            }
            catch (Exception exception)
            {
                m_configurationMessage = $"无法读取模块配置：{exception.Message}";
            }
        }

        private void ChangeModule(string moduleID, bool enabled)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling ||
                EditorApplication.isUpdating)
            {
                return;
            }

            m_operationError = null;
            LoadConfiguration();
            if (m_configuration == null ||
                Array.Find(m_configuration.Modules, module => module.ID == moduleID) is not ModuleEntry currentModule ||
                currentModule.Enabled == enabled)
            {
                Repaint();
                return;
            }

            // 包清单和程序集引用由项目脚本一次更新，避免编辑器导入中间状态。
            EditorUtility.DisplayProgressBar("框架模块", $"正在{(enabled ? "启用" : "停用")} {currentModule.Title}…", 0.5f);
            EditorApplication.LockReloadAssemblies();
            try
            {
                AssetDatabase.DisallowAutoRefresh();
                try
                {
                    RunInstaller(moduleID, enabled);
                }
                finally
                {
                    AssetDatabase.AllowAutoRefresh();
                }

                // 脚本成功后重新解析包依赖，并用其写入的项目配置刷新面板。
                LoadConfiguration();
                Client.Resolve();
                AssetDatabase.Refresh();
            }
            catch (Exception exception)
            {
                m_operationError = $"切换 {currentModule.Title} 失败：{exception.Message}";
                Debug.LogError(m_operationError);
            }
            finally
            {
                EditorApplication.UnlockReloadAssemblies();
                EditorUtility.ClearProgressBar();
                Repaint();
            }
        }

        private void RunInstaller(string moduleID, bool enabled)
        {
            // 通过子进程环境传递路径和 ID，避免用户数据被解析为 PowerShell 命令。
            var enabledValue = enabled ? "1" : "0";
            var command = "$ErrorActionPreference = 'Stop'; " +
                          "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; " +
                          $"try {{ & $env:{INSTALLERPATHVARIABLE} -Module $env:{MODULEIDVARIABLE} " +
                          $"-Enabled {enabledValue}; exit $LASTEXITCODE }} " +
                          "catch { [Console]::Error.WriteLine($_.ToString()); exit 1 }";
            var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
            var executable = Application.platform == RuntimePlatform.WindowsEditor
                ? Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")
                : "pwsh";

            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = $"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass " +
                            $"-EncodedCommand {encodedCommand}",
                WorkingDirectory = m_projectRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            startInfo.EnvironmentVariables[INSTALLERPATHVARIABLE] = m_installerPath;
            startInfo.EnvironmentVariables[MODULEIDVARIABLE] = moduleID;

            // 并行读取两个输出流，避免任一缓冲区写满后阻塞脚本进程。
            using var process = Process.Start(startInfo);
            if (process == null)
            {
                throw new InvalidOperationException("无法启动 PowerShell。");
            }

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            var output = outputTask.GetAwaiter().GetResult().Trim();
            var error = errorTask.GetAwaiter().GetResult().Trim();
            if (process.ExitCode != 0)
            {
                var details = string.IsNullOrEmpty(error) ? output : error;
                throw new InvalidOperationException($"PowerShell 退出码 {process.ExitCode}。\n{details}");
            }

            if (!string.IsNullOrEmpty(output))
            {
                Debug.Log(output);
            }

            if (!string.IsNullOrEmpty(error))
            {
                Debug.LogWarning(error);
            }
        }

        [Serializable]
        private sealed class ModuleConfiguration
        {
            /// <summary>相对于 Unity 项目根目录的模块切换脚本。</summary>
            public string Installer;

            /// <summary>当前项目提供的模块。</summary>
            public ModuleEntry[] Modules;
        }

        [Serializable]
        private sealed class ModuleEntry
        {
            /// <summary>传入项目切换脚本的唯一标识。</summary>
            public string ID;

            /// <summary>面板展示的模块名称。</summary>
            public string Title;

            /// <summary>面板展示的模块用途。</summary>
            public string Description;

            /// <summary>模块在项目中是否已启用。</summary>
            public bool Enabled;
        }
    }
}
