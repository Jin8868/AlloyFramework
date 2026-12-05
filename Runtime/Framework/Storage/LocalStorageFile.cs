using System;
using System.IO;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
#if UNITY_ANDROID && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace AlloyFramework.Storage
{
    internal static class LocalStorageFile
    {
        private const int BUFFERLENGTH = 4096; // 本地文件流的默认缓冲区大小。
        private static readonly Encoding m_textEncoding = new UTF8Encoding(false); // 新存档使用无 BOM 的 UTF-8。

#if UNITY_ANDROID && !UNITY_EDITOR
        [DllImport("libc", EntryPoint = "rename", SetLastError = true)]
        private static extern int RenameFile(string sourcePath, string destinationPath);
#endif

        internal static async UniTask<string> ReadTextAsync(string path, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
                await UniTask.CompletedTask;
                string content = File.ReadAllText(path, m_textEncoding);
#else
                using var stream = new FileStream(
                    path, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFERLENGTH, true);
                using var reader = new StreamReader(stream, m_textEncoding);
                string content = await reader.ReadToEndAsync();
#endif
                cancellationToken.ThrowIfCancellationRequested();
                return content;
            }
            catch (FileNotFoundException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return null;
            }
        }

        internal static async UniTask WriteTextAsync(string path, string content, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // 临时文件与目标文件放在同一目录，确保提交可以使用原子重命名。
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temporaryPath = Path.Combine(directory, $".alloy-save-{Guid.NewGuid():N}.tmp");
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
            var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
#else
            var stream = new FileStream(
                temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BUFFERLENGTH, true);
#endif
            try
            {
                using (stream)
                {
                    await WriteTemporaryFileAsync(stream, content, cancellationToken);
                }

                // 最后一次检查取消发生在提交前，成功提交的写入始终返回成功。
                cancellationToken.ThrowIfCancellationRequested();
                Commit(temporaryPath, path);
            }
            catch
            {
                TryDeleteTemporaryFile(temporaryPath);
                throw;
            }
        }

        internal static void Delete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (DirectoryNotFoundException)
            {
                // 存档目录尚未创建，目标已处于删除状态。
            }
        }

        private static async UniTask WriteTemporaryFileAsync(
            FileStream stream,
            string content,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var writer = new StreamWriter(stream, m_textEncoding, BUFFERLENGTH, true);
#if (UNITY_WEBGL || UNITY_WEIXINMINIGAME) && !UNITY_EDITOR
            await UniTask.CompletedTask;
            writer.Write(content);
            writer.Flush();
            stream.Flush();
#else
            await writer.WriteAsync(content);
            cancellationToken.ThrowIfCancellationRequested();
            await writer.FlushAsync();
            stream.Flush(true);
#endif
        }

        private static void Commit(string temporaryPath, string path)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Android 使用同目录的 POSIX rename 覆盖目标，旧文件与新文件之间没有缺失窗口。
            if (RenameFile(temporaryPath, path) != 0)
            {
                int error = Marshal.GetLastWin32Error();
                throw new IOException($"无法提交本地存档，系统错误码为 {error}。");
            }
#else
            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, null);
            }
            else
            {
                File.Move(temporaryPath, path);
            }
#endif
        }

        private static void TryDeleteTemporaryFile(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // 清理失败时保留原始异常，方便定位写入或提交失败的原因。
            }
            catch (UnauthorizedAccessException)
            {
                // 清理失败时保留原始异常。
            }
        }
    }
}
