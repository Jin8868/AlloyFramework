using System.Reflection;

namespace AlloyFramework
{
    /// <summary>
    /// 记录当前 Player 的静态业务程序集及其安装状态。
    /// </summary>
    public sealed class GameCodePreparationResult
    {
        /// <summary>提供业务入口的程序集。</summary>
        public Assembly RuntimeAssembly { get; set; }

        /// <summary>是否已完成业务配置安装。</summary>
        public bool IsCompleted { get; set; }
    }
}
