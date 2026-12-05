using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace AlloyFramework.Storage
{
    /// <summary>提供按键管理的本地文本存储。</summary>
    public interface ILocalStorage
    {
        /// <summary>读取已保存的文本。</summary>
        /// <param name="key">单段存档名，可以包含文件扩展名。</param>
        /// <param name="cancellationToken">本次读取的取消令牌。</param>
        /// <returns>已保存的文本。键不存在时返回 null。</returns>
        /// <exception cref="ArgumentException">键无效。</exception>
        /// <exception cref="IOException">存储读取失败。</exception>
        /// <exception cref="OperationCanceledException">操作已取消。</exception>
        UniTask<string> ReadTextAsync(string key, CancellationToken cancellationToken = default);

        /// <summary>保存文本，覆盖该键原有的内容。</summary>
        /// <param name="key">单段存档名，可以包含文件扩展名。</param>
        /// <param name="content">需要保存的文本，可以是空字符串。</param>
        /// <param name="cancellationToken">提交前用于取消写入的令牌。</param>
        /// <returns>文本提交完成的任务。</returns>
        /// <exception cref="ArgumentException">键无效。</exception>
        /// <exception cref="ArgumentNullException">文本为 null。</exception>
        /// <exception cref="IOException">存储写入失败。</exception>
        /// <exception cref="OperationCanceledException">操作在提交前取消。</exception>
        UniTask WriteTextAsync(string key, string content, CancellationToken cancellationToken = default);

        /// <summary>删除已保存的文本，键不存在时直接完成。</summary>
        /// <param name="key">单段存档名，可以包含文件扩展名。</param>
        /// <param name="cancellationToken">删除前用于取消操作的令牌。</param>
        /// <returns>删除完成的任务。</returns>
        /// <exception cref="ArgumentException">键无效。</exception>
        /// <exception cref="IOException">存储删除失败。</exception>
        /// <exception cref="OperationCanceledException">操作在删除前取消。</exception>
        UniTask DeleteAsync(string key, CancellationToken cancellationToken = default);
    }
}
