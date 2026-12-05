using System;
using System.IO;
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
#endif

namespace AlloyFramework.Storage
{
    internal static class WeChatLocalStorage
    {
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
        private const int SUCCESS = 1; // 微信原生接口调用成功。
        private const int MISSING = 0; // 微信存储中没有该键。

        internal static bool IsAvailable => AlloyStorageIsWeChat() == SUCCESS;

        [DllImport("__Internal")]
        private static extern int AlloyStorageIsWeChat();

        [DllImport("__Internal")]
        private static extern int AlloyStorageRead(string key, out IntPtr pointer, out int length);

        [DllImport("__Internal")]
        private static extern int AlloyStorageWrite(string key, string payload);

        [DllImport("__Internal")]
        private static extern int AlloyStorageDelete(string key);

        [DllImport("__Internal")]
        private static extern void AlloyStorageFree(IntPtr pointer);

        internal static string ReadText(string key)
        {
            int status = AlloyStorageRead(key, out IntPtr pointer, out int length);
            if (status == MISSING)
            {
                return null;
            }

            if (status != SUCCESS)
            {
                throw new IOException("读取微信本地存档失败。");
            }

            // 桥接层的 JSON 包装保留文本里的空字符，微信实际保存的是原始字符串。
            try
            {
                var bytes = new byte[length];
                Marshal.Copy(pointer, bytes, 0, length);
                return JsonUtility.FromJson<TextPayload>(Encoding.UTF8.GetString(bytes)).Text;
            }
            finally
            {
                AlloyStorageFree(pointer);
            }
        }

        internal static void WriteText(string key, string content)
        {
            string payload = JsonUtility.ToJson(new TextPayload { Text = content });
            if (AlloyStorageWrite(key, payload) != SUCCESS)
            {
                throw new IOException("写入微信本地存档失败。");
            }
        }

        internal static void Delete(string key)
        {
            if (AlloyStorageDelete(key) != SUCCESS)
            {
                throw new IOException("删除微信本地存档失败。");
            }
        }

        [Serializable]
        private sealed class TextPayload
        {
            /// <summary>跨越 C# 与 JavaScript 边界的文本。</summary>
            public string Text;
        }
#else
        internal static bool IsAvailable => false;

        internal static string ReadText(string key)
        {
            throw new PlatformNotSupportedException();
        }

        internal static void WriteText(string key, string content)
        {
            throw new PlatformNotSupportedException();
        }

        internal static void Delete(string key)
        {
            throw new PlatformNotSupportedException();
        }
#endif
    }
}
