using System;

namespace AlloyFramework
{
    /// <summary>
    /// 一次不可变资源发布的清单描述，由运行时启动与编辑器出包共同读写。
    /// </summary>
    [Serializable]
    public sealed class FrameworkReleaseManifest
    {
        /// <summary>Unity 构建目标平台名称。</summary>
        public string Platform;

        /// <summary>不可变发布目录标识。</summary>
        public string ReleaseID;

        /// <summary>本次发布固定使用的资源包版本集合。</summary>
        public FrameworkReleasePackage[] Packages;
    }

    /// <summary>
    /// 发布清单中的单个 YooAsset 资源包版本记录。
    /// </summary>
    [Serializable]
    public sealed class FrameworkReleasePackage
    {
        /// <summary>资源包名称。</summary>
        public string Name;

        /// <summary>资源包清单版本号。</summary>
        public string Version;
    }
}
