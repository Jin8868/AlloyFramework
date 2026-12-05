using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using WeChatWASM;

namespace AlloyFramework.Editor
{
    /// <summary>
    /// 微信小游戏导出后自动将 YooAsset 内置资源打入本地分包并注入本地 XHR 适配。
    /// </summary>
    public sealed class WeChatLocalYooPackagePostProcessor : LifeCycleBase
    {
        private const string SUBPACKAGENAME = "yoo-package"; // 存放 YooAsset 内置资源的微信分包名。
        private const string PACKAGESUFFIX = ".txt"; // 微信小游戏分包白名单允许的文件后缀。
        private const string LOCALXHRFILENAME = "local-yoo-xhr.js"; // 拦截本地资源请求的脚本文件名。
        private const string LOCALXHRIMPORT = "import './local-yoo-xhr';"; // game.js 中引入的脚本语句。

        /// <summary>
        /// 微信小游戏导出完成后的生命周期回调，未配置 CDN 时自动启用本地分包加载。
        /// </summary>
        public override void exportDone()
        {
            WXEditorScriptObject config = UnityUtil.GetEditorConf();
            if (config == null || !string.IsNullOrWhiteSpace(config.ProjectConf.CDN))
            {
                return;
            }

            string exportRoot = ResolveExportRoot(config);
            if (!string.IsNullOrWhiteSpace(exportRoot))
            {
                ApplyToExport(exportRoot);
            }
        }

        /// <summary>
        /// 将导出目录中的 YooAsset 内置资源写入微信小游戏本地分包并配置本地读取脚本。
        /// </summary>
        /// <param name="exportRoot">微信小游戏导出根目录（包含 webgl 与 minigame 子目录）。</param>
        public static void ApplyToExport(string exportRoot)
        {
            string sourceYooDir = Path.Combine(exportRoot, "webgl", "StreamingAssets", "yoo");
            string minigameDir = Path.Combine(exportRoot, "minigame");
            if (!Directory.Exists(sourceYooDir) || !Directory.Exists(minigameDir))
            {
                Debug.LogWarning($"[WeChatLocalYoo] 跳过本地分包处理，缺少目录：{sourceYooDir} 或 {minigameDir}");
                return;
            }

            // 将 StreamingAssets/yoo 复制到独立微信分包，避免占用 4MB 主包空间。
            string subpackageDir = Path.Combine(minigameDir, SUBPACKAGENAME);
            if (Directory.Exists(subpackageDir))
            {
                Directory.Delete(subpackageDir, true);
            }

            CopyDirectory(sourceYooDir, subpackageDir);
            File.WriteAllText(
                Path.Combine(subpackageDir, "game.js"),
                "// YooAsset 本地资源分包入口。\n",
                new UTF8Encoding(false));

            PatchGameJson(Path.Combine(minigameDir, "game.json"));
            File.WriteAllText(
                Path.Combine(minigameDir, LOCALXHRFILENAME),
                BuildLocalXhrScript(),
                new UTF8Encoding(false));
            PatchGameJs(Path.Combine(minigameDir, "game.js"));

            Debug.Log($"[WeChatLocalYoo] 已将 YooAsset 内置资源打包到微信本地分包：{subpackageDir}");
        }

        private static string ResolveExportRoot(WXEditorScriptObject config)
        {
            if (config == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(config.ProjectConf.DST))
            {
                return config.ProjectConf.DST;
            }

            if (!string.IsNullOrWhiteSpace(config.ProjectConf.relativeDST))
            {
                return Path.GetFullPath(Path.Combine(Application.dataPath, "..", config.ProjectConf.relativeDST));
            }

            return null;
        }

        private static void CopyDirectory(string sourceDir, string destinationDir)
        {
            Directory.CreateDirectory(destinationDir);
            foreach (string filePath in Directory.GetFiles(sourceDir))
            {
                if (filePath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string fileName = Path.GetFileName(filePath);
                File.Copy(filePath, Path.Combine(destinationDir, fileName + PACKAGESUFFIX), true);
            }

            foreach (string subDir in Directory.GetDirectories(sourceDir))
            {
                string dirName = Path.GetFileName(subDir);
                CopyDirectory(subDir, Path.Combine(destinationDir, dirName));
            }
        }

        private static void PatchGameJson(string gameJsonPath)
        {
            if (!File.Exists(gameJsonPath))
            {
                throw new FileNotFoundException("未找到微信小游戏配置文件。", gameJsonPath);
            }

            string content = File.ReadAllText(gameJsonPath, Encoding.UTF8);
            if (content.IndexOf("\"" + SUBPACKAGENAME + "\"", StringComparison.Ordinal) >= 0)
            {
                return;
            }

            string subpackageEntry =
                ",\n    {\n      \"name\" : \"" + SUBPACKAGENAME + "\",\n" +
                "      \"root\" : \"" + SUBPACKAGENAME + "/\"\n    }\n  ]";
            content = Regex.Replace(
                content,
                "(\"subpackages\"\\s*:\\s*\\[[\\s\\S]*?)\\r?\\n\\s*\\]",
                match => match.Groups[1].Value + subpackageEntry,
                RegexOptions.CultureInvariant);

            string preloadEntry = ",\n    {\n      \"name\" : \"" + SUBPACKAGENAME + "\"\n    }\n  ]";
            content = Regex.Replace(
                content,
                "(\"parallelPreloadSubpackages\"\\s*:\\s*\\[[\\s\\S]*?)\\r?\\n\\s*\\]",
                match => match.Groups[1].Value + preloadEntry,
                RegexOptions.CultureInvariant);

            File.WriteAllText(gameJsonPath, content, new UTF8Encoding(false));
        }

        private static void PatchGameJs(string gameJsPath)
        {
            if (!File.Exists(gameJsPath))
            {
                throw new FileNotFoundException("未找到微信小游戏入口脚本。", gameJsPath);
            }

            string content = File.ReadAllText(gameJsPath, Encoding.UTF8);
            if (content.IndexOf(LOCALXHRIMPORT, StringComparison.Ordinal) >= 0)
            {
                return;
            }

            string anchor = "import './weapp-adapter';";
            int anchorIndex = content.IndexOf(anchor, StringComparison.Ordinal);
            if (anchorIndex >= 0)
            {
                int insertPos = anchorIndex + anchor.Length;
                content = content.Insert(insertPos, "\n" + LOCALXHRIMPORT);
            }
            else
            {
                content = LOCALXHRIMPORT + "\n" + content;
            }

            File.WriteAllText(gameJsPath, content, new UTF8Encoding(false));
        }

        private static string BuildLocalXhrScript()
        {
            return
@"// @ts-nocheck
(function installLocalYooXhr() {
  const globalObj = typeof GameGlobal !== 'undefined' ? GameGlobal : globalThis;
  const XHR = globalObj && globalObj.XMLHttpRequest;
  if (!XHR || !XHR.prototype || XHR.prototype.__localYooPatched) {
    return;
  }
  XHR.prototype.__localYooPatched = true;

  const SUBPACKAGE_NAME = '" + SUBPACKAGENAME + @"';
  const origOpen = XHR.prototype.open;
  const origSend = XHR.prototype.send;
  let subpackagePromise = null;

  function resolveLocalPath(rawUrl) {
    if (!rawUrl || typeof rawUrl !== 'string') {
      return null;
    }
    const cleanUrl = rawUrl.split('?')[0].split('#')[0];
    const match = cleanUrl.match(/StreamingAssets\/yoo\/(.+)$/i);
    if (!match || !match[1]) {
      return null;
    }
    return SUBPACKAGE_NAME + '/' + match[1] + '" + PACKAGESUFFIX + @"';
  }

  function ensureSubpackageLoaded() {
    if (subpackagePromise) {
      return subpackagePromise;
    }
    subpackagePromise = new Promise((resolve) => {
      if (typeof wx === 'undefined' || typeof wx.loadSubpackage !== 'function') {
        resolve();
        return;
      }
      wx.loadSubpackage({
        name: SUBPACKAGE_NAME,
        success: () => resolve(),
        fail: () => resolve(),
      });
    });
    return subpackagePromise;
  }

  function decodeBytesToText(buffer) {
    const bytes = new Uint8Array(buffer);
    let result = '';
    const chunkSize = 8192;
    for (let i = 0; i < bytes.length; i += chunkSize) {
      const slice = bytes.subarray(i, Math.min(i + chunkSize, bytes.length));
      result += String.fromCharCode.apply(null, slice);
    }
    return result;
  }

  function fire(xhr, type, arg) {
    const handler = xhr['on' + type];
    if (typeof handler === 'function') {
      handler.call(xhr, arg);
    }
  }

  XHR.prototype.open = function open(method, url) {
    const upperMethod = String(method || 'GET').toUpperCase();
    this.__yooLocalPath = upperMethod === 'GET' ? resolveLocalPath(url) : null;
    return origOpen.apply(this, arguments);
  };

  XHR.prototype.send = function send() {
    const localPath = this.__yooLocalPath;
    if (!localPath) {
      return origSend.apply(this, arguments);
    }
    if (this.readyState !== XHR.OPENED) {
      throw new Error(""Failed to execute 'send' on 'XMLHttpRequest': The object's state must be OPENED."");
    }

    const xhr = this;
    ensureSubpackageLoaded().then(() => {
      const fs = wx.getFileSystemManager();
      fs.readFile({
        filePath: localPath,
        success(res) {
          const buffer = res.data;
          xhr.status = 200;
          xhr.statusText = 'OK';
          fire(xhr, 'loadstart');
          xhr.readyState = XHR.HEADERS_RECEIVED;
          fire(xhr, 'readystatechange');
          xhr.readyState = XHR.LOADING;
          fire(xhr, 'readystatechange');
          if (xhr.responseType === 'arraybuffer') {
            xhr.response = buffer;
          } else {
            const text = buffer instanceof ArrayBuffer ? decodeBytesToText(buffer) : String(buffer || '');
            xhr.response = text;
            xhr.responseText = text;
          }
          xhr.readyState = XHR.DONE;
          fire(xhr, 'readystatechange');
          fire(xhr, 'load');
          fire(xhr, 'loadend');
        },
        fail(err) {
          xhr.status = 404;
          xhr.statusText = 'Not Found';
          xhr.readyState = XHR.DONE;
          fire(xhr, 'readystatechange');
          fire(xhr, 'error', err && err.errMsg ? err.errMsg : 'Local file not found: ' + localPath);
          fire(xhr, 'loadend');
        },
      });
    });
  };
})();
";
        }
    }
}
