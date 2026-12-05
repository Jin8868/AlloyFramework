using System;

namespace AlloyFramework
{
    /// <summary>主包内嵌的资源发布身份，用于定位与当前 Player 兼容的远端资源。</summary>
    [Serializable]
    public sealed class HotUpdatePlayerIdentity
    {
        /// <summary>主包目标平台。</summary>
        public string Platform;

        /// <summary>主包内嵌的资源发布基线标识。</summary>
        public string BaselineID;
    }
}
