using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace AlloyFramework.Storage
{
    /// <summary>在微信小游戏使用微信本地存储，在其他平台使用本地文件。</summary>
    public sealed class LocalStorage : ILocalStorage
    {
        private static readonly char[] m_invalidKeyCharacters = "<>:\"/\\|?*".ToCharArray(); // 文件名保留字符。
        private static readonly object m_gateLock = new(); // 保护所有实例共享的并发操作表。
        private static readonly Dictionary<string, KeyGate> m_keyGates =
            new(StringComparer.OrdinalIgnoreCase); // 将同一存档的读写和删除串行化。
        private readonly string m_fileDirectory; // 原生存档目录。
        private readonly string m_weChatKeyPrefix; // 加在微信存储键之前的原始前缀。
        private readonly bool m_useWeChatStorage; // 当前运行环境是否提供微信小游戏本地存储。

        /// <summary>创建本地存储实例。请在 Unity 主线程调用。</summary>
        /// <param name="weChatKeyPrefix">原样拼接到微信键前的前缀。需要分隔符时请将其包含在前缀中。</param>
        /// <param name="fileDirectory">原生存档目录。为 null 时使用 Application.persistentDataPath。</param>
        /// <exception cref="ArgumentException">微信前缀含空字符，或文件目录无效。</exception>
        public LocalStorage(string weChatKeyPrefix = "", string fileDirectory = null)
        {
            if (weChatKeyPrefix == null || weChatKeyPrefix.IndexOf('\0') >= 0)
            {
                throw new ArgumentException("微信存档键前缀无效。", nameof(weChatKeyPrefix));
            }

            m_weChatKeyPrefix = weChatKeyPrefix;
            m_useWeChatStorage = WeChatLocalStorage.IsAvailable;
            if (!m_useWeChatStorage)
            {
                m_fileDirectory = Path.GetFullPath(fileDirectory ?? Application.persistentDataPath);
            }
        }

        /// <summary>
        /// 读取指定键已保存的文本内容。
        /// </summary>
        /// <param name="key">单段存档名，可以包含文件扩展名。</param>
        /// <param name="cancellationToken">本次读取的取消令牌。</param>
        /// <returns>已保存的文本；键不存在时返回 null。</returns>
        /// <exception cref="ArgumentException">键无效。</exception>
        /// <exception cref="IOException">存储读取失败。</exception>
        /// <exception cref="OperationCanceledException">操作已取消。</exception>
        public async UniTask<string> ReadTextAsync(string key, CancellationToken cancellationToken = default)
        {
            string address = ResolveAddress(key);
            KeyGate gate = RetainGate(address);
            try
            {
                await gate.Semaphore.WaitAsync(cancellationToken);
                try
                {
                    if (m_useWeChatStorage)
                    {
                        await UniTask.SwitchToMainThread(cancellationToken);
                        cancellationToken.ThrowIfCancellationRequested();
                        return WeChatLocalStorage.ReadText(address);
                    }

                    return await LocalStorageFile.ReadTextAsync(address, cancellationToken);
                }
                finally
                {
                    gate.Semaphore.Release();
                }
            }
            finally
            {
                ReleaseGate(address, gate);
            }
        }

        /// <summary>
        /// 保存文本并覆盖该键原有的内容。
        /// </summary>
        /// <param name="key">单段存档名，可以包含文件扩展名。</param>
        /// <param name="content">需要保存的文本，允许为空字符串。</param>
        /// <param name="cancellationToken">提交前用于取消写入的令牌。</param>
        /// <returns>文本提交完成的任务。</returns>
        /// <exception cref="ArgumentException">键无效。</exception>
        /// <exception cref="ArgumentNullException">文本为 null。</exception>
        /// <exception cref="IOException">存储写入失败。</exception>
        /// <exception cref="OperationCanceledException">操作在提交前取消。</exception>
        public async UniTask WriteTextAsync(string key, string content, CancellationToken cancellationToken = default)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            string address = ResolveAddress(key);
            KeyGate gate = RetainGate(address);
            try
            {
                await gate.Semaphore.WaitAsync(cancellationToken);
                try
                {
                    if (m_useWeChatStorage)
                    {
                        await UniTask.SwitchToMainThread(cancellationToken);
                        cancellationToken.ThrowIfCancellationRequested();
                        WeChatLocalStorage.WriteText(address, content);
                        return;
                    }

                    await LocalStorageFile.WriteTextAsync(address, content, cancellationToken);
                }
                finally
                {
                    gate.Semaphore.Release();
                }
            }
            finally
            {
                ReleaseGate(address, gate);
            }
        }

        /// <summary>
        /// 删除指定键已保存的文本，键不存在时直接完成。
        /// </summary>
        /// <param name="key">单段存档名，可以包含文件扩展名。</param>
        /// <param name="cancellationToken">删除前用于取消操作的令牌。</param>
        /// <returns>删除完成的任务。</returns>
        /// <exception cref="ArgumentException">键无效。</exception>
        /// <exception cref="IOException">存储删除失败。</exception>
        /// <exception cref="OperationCanceledException">操作在删除前取消。</exception>
        public async UniTask DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            string address = ResolveAddress(key);
            KeyGate gate = RetainGate(address);
            try
            {
                await gate.Semaphore.WaitAsync(cancellationToken);
                try
                {
                    if (m_useWeChatStorage)
                    {
                        await UniTask.SwitchToMainThread(cancellationToken);
                        cancellationToken.ThrowIfCancellationRequested();
                        WeChatLocalStorage.Delete(address);
                        return;
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    LocalStorageFile.Delete(address);
                }
                finally
                {
                    gate.Semaphore.Release();
                }
            }
            finally
            {
                ReleaseGate(address, gate);
            }
        }

        private string ResolveAddress(string key)
        {
            // 统一使用单段键，防止路径穿越，也避免不同键指向同一个原生文件。
            if (string.IsNullOrWhiteSpace(key) || key.EndsWith(".", StringComparison.Ordinal) ||
                key.EndsWith(" ", StringComparison.Ordinal) || key.IndexOfAny(m_invalidKeyCharacters) >= 0)
            {
                throw new ArgumentException("存档键必须是有效的单段文件名。", nameof(key));
            }

            foreach (char character in key)
            {
                if (char.IsControl(character))
                {
                    throw new ArgumentException("存档键不能包含控制字符。", nameof(key));
                }
            }

            return m_useWeChatStorage ? m_weChatKeyPrefix + key : Path.Combine(m_fileDirectory, key);
        }

        private static KeyGate RetainGate(string address)
        {
            // 在进入等待之前保留引用，避免有等待者时移除同键的信号量。
            lock (m_gateLock)
            {
                if (!m_keyGates.TryGetValue(address, out KeyGate gate))
                {
                    gate = new KeyGate();
                    m_keyGates.Add(address, gate);
                }

                gate.UserCount++;
                return gate;
            }
        }

        private static void ReleaseGate(string address, KeyGate gate)
        {
            lock (m_gateLock)
            {
                gate.UserCount--;
                if (gate.UserCount == 0)
                {
                    m_keyGates.Remove(address);
                    gate.Semaphore.Dispose();
                }
            }
        }

        private sealed class KeyGate
        {
            internal readonly SemaphoreSlim Semaphore = new(1, 1);
            internal int UserCount;
        }
    }
}
