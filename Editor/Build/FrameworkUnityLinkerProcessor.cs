using System.IO;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 在 IL2CPP 托管代码裁剪阶段显式向 UnityLinker 注入框架内置的 link.xml。
    /// </summary>
    internal sealed class FrameworkUnityLinkerProcessor : IUnityLinkerProcessor
    {
        private const string LINKXMLPATH =
            "Packages/com.alloy.framework/Runtime/Framework/link.xml"; // 框架防裁剪配置文件路径。

        /// <summary>使用默认执行顺序。</summary>
        public int callbackOrder => 0;

        /// <summary>
        /// 返回框架内置 link.xml 的绝对路径供 UnityLinker 读取。
        /// </summary>
        /// <param name="report">当前构建报告。</param>
        /// <param name="data">UnityLinker 构建管线数据。</param>
        /// <returns>存在时返回框架 link.xml 绝对路径，否则返回 null。</returns>
        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            string fullPath = Path.GetFullPath(LINKXMLPATH);
            return File.Exists(fullPath) ? fullPath : null;
        }
    }
}
