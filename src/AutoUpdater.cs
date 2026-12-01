using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwiftClean
{
    public sealed class UpdateManifestInfo
    {
        public string ProductId = "swiftclean";
        public string LatestVersion = "";
        public string PublishedAt = "";
        public string Summary = "";
        public string ExeUrl = "";
        public string FallbackExeUrl = "";
        public string WebUrl = "https://qingyumin.github.io/#swiftclean";
        public string Sha256 = "";
        public string RsaSignature = "";
        public long SizeBytes;
        public List<string> Changelog = new List<string>();
        public string ResolvedFromEndpoint = "";
    }

    public static class AutoUpdater
    {
        public const string CurrentAppVersion = "8.7.1";
        public const string StudioPortalUrl = "https://qingyumin.github.io/swiftclean/";
        public const string ProductAnchorUrl = "https://qingyumin.github.io/swiftclean/";
        public const string OnlineManualUrl = "https://qingyumin.github.io/releases/swiftclean/manual.html";

        /// <summary>
        /// 解析图文动图使用手册目标：
        /// 1) 仅当当前 exe 同级目录同时部署了完整离线便携包（含手册 HTML + images/ 图库文件夹）时，优先打开本地离线完整版；
        /// 2) 单文件 SwiftClean.exe 或极速包（无本地 images/ 图包）默认直接跳转官网在线高清图文 + GIF 动图手册，实现 0 KB 体积增长与零裂图、零临时残留。
        /// </summary>
        public static string ResolveManualTarget(string exeDir, string sectionAnchor, out bool isRemoteUrl)
        {
            string cleanAnchor = string.IsNullOrEmpty(sectionAnchor) ? "" : sectionAnchor.Trim().TrimStart('#');
            if (!string.IsNullOrEmpty(exeDir))
            {
                try
                {
                    string imgDir = Path.Combine(exeDir, "images");
                    if (Directory.Exists(imgDir))
                    {
                        string[] localNames = new string[] { "使用手册_敏清SwiftClean图文指南.html", "UserManual.html" };
                        for (int i = 0; i < localNames.Length; i++)
                        {
                            string candidate = Path.Combine(exeDir, localNames[i]);
                            if (File.Exists(candidate))
                            {
                                isRemoteUrl = false;
                                return candidate;
                            }
                        }
                    }
                }
                catch { }
            }

            isRemoteUrl = true;
            return string.IsNullOrEmpty(cleanAnchor)
                ? OnlineManualUrl
                : (OnlineManualUrl + "#" + cleanAnchor);
        }

        // 作者离线私钥对应的唯一 RSA-2048 验证公钥（私钥仅留存开发者本机，防 CDN/DNS 劫持投毒）
        public const string AuthorRsaPublicKeyXml =
            "<RSAKeyValue><Modulus>vXYD5Dbb3pu7J3nzutznvDtcpByz45Gk9aVaYTePyS2D4e+W7Pa7GihrGl53YgAkIJDW/YxsLg9cpJ2nn2R2gyc22TAI4rgyiML5BOcDeYe7Rnt1KYyLz7sTZJxWrFNbFRex6PwTluh2XFPRoAMv+95C4tkfTkt044fv/HGZvgme993TbWgDTdnAHGHIxYXzsus58lwIYpiXD6v71s5/sWcrQE9Qae3aL2WbrRenMVIv9oeqNAFdY/HFf0vQTTo2xobHI6gda8C2YKCCJnz6rifSFa0zRa2w3rw4BwceKr/4hSJUyjxpkEKkrk00mD3vsHpd//sb8YoIfAXB9ILCkQ==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

        // 多源容灾清单：1. GitHub Pages 官方主站 (Fastly CDN 实时生效) → 2. GitHub Raw 实时源 → 3. jsDelivr 全球镜像兜底
        private static readonly string[] DefaultFeedEndpoints = new string[]
        {
            "https://qingyumin.github.io/releases/swiftclean/version.json",
            "https://raw.githubusercontent.com/Qingyumin/Qingyumin.github.io/main/releases/swiftclean/version.json",
            "https://cdn.jsdelivr.net/gh/Qingyumin/Qingyumin.github.io@main/releases/swiftclean/version.json"
        };

        private static string GetDisableFlagFilePath()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(exeDir, "SwiftClean.no-update-check");
        }

        public static bool IsAutoCheckEnabled()
        {
            try
            {
                return !File.Exists(GetDisableFlagFilePath());
            }
            catch
            {
                return true;
            }
        }

        public static void SetAutoCheckEnabled(bool enabled)
        {
            try
            {
                string flagPath = GetDisableFlagFilePath();
                if (enabled)
                {
                    if (File.Exists(flagPath))
                        File.Delete(flagPath);
                }
                else
                {
                    File.WriteAllText(flagPath, "disabled", Encoding.UTF8);
                }
            }
            catch { }
        }

        private static void EnsureTls12Enabled()
        {
            try
            {
                // SecurityProtocolType.Tls12 = 3072, Tls11 = 768
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)768;
            }
            catch { }
        }

        /// <summary>
        /// 启动后异步清理上一次自更新重命名留下的 .old_up 备份文件，严格保障「零残留」
        /// </summary>
        public static void CleanupStaleSelfUpdateBackupsAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Thread.Sleep(900);
                    string exePath = Assembly.GetExecutingAssembly().Location;
                    if (string.IsNullOrEmpty(exePath)) return;
                    string dir = Path.GetDirectoryName(exePath);
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

                    string[] oldFiles = Directory.GetFiles(dir, "SwiftClean.exe.old*");
                    for (int i = 0; i < oldFiles.Length; i++)
                    {
                        for (int retry = 0; retry < 4; retry++)
                        {
                            try
                            {
                                File.Delete(oldFiles[i]);
                                break;
                            }
                            catch
                            {
                                Thread.Sleep(400);
                            }
                        }
                    }
                }
                catch { }
            });
        }

        /// <summary>
        /// 语义版本号对比：vA > vB 返回 1，相等返回 0，vA < vB 返回 -1
        /// </summary>
        public static int CompareVersions(string vA, string vB)
        {
            int[] a = ParseVersionParts(vA);
            int[] b = ParseVersionParts(vB);
            int len = Math.Max(a.Length, b.Length);
            for (int i = 0; i < len; i++)
            {
                int va = i < a.Length ? a[i] : 0;
                int vb = i < b.Length ? b[i] : 0;
                if (va > vb) return 1;
                if (va < vb) return -1;
            }
            return 0;
        }

        private static int[] ParseVersionParts(string ver)
        {
            if (string.IsNullOrEmpty(ver)) return new int[] { 0, 0, 0 };
            string clean = ver.Trim();
            if (clean.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                clean = clean.Substring(1);
            int dashIdx = clean.IndexOf('-');
            if (dashIdx > 0) clean = clean.Substring(0, dashIdx);

            string[] segs = clean.Split('.');
            int[] nums = new int[segs.Length];
            for (int i = 0; i < segs.Length; i++)
            {
                int n;
                if (int.TryParse(segs[i], out n)) nums[i] = n;
            }
            return nums;
        }

        public static UpdateManifestInfo CheckForUpdate(string customEndpointOverride, int timeoutMs)
        {
            EnsureTls12Enabled();
            List<string> endpoints = new List<string>();
            if (!string.IsNullOrEmpty(customEndpointOverride))
            {
                endpoints.Add(customEndpointOverride);
            }
            else
            {
                string envUrl = Environment.GetEnvironmentVariable("SWIFTCLEAN_UPDATE_URL");
                if (!string.IsNullOrEmpty(envUrl))
                    endpoints.Add(envUrl);
                endpoints.AddRange(DefaultFeedEndpoints);
            }

            for (int i = 0; i < endpoints.Count; i++)
            {
                string url = endpoints[i];
                try
                {
                    string sep = url.IndexOf('?') >= 0 ? "&" : "?";
                    string noCacheUrl = url + sep + "t=" + (DateTime.UtcNow.Ticks / 600000000L);
                    string json = FetchSmallTextHttp(noCacheUrl, timeoutMs);
                    if (string.IsNullOrEmpty(json)) continue;

                    UpdateManifestInfo info = ParseManifestJson(json);
                    if (info != null && !string.IsNullOrEmpty(info.LatestVersion))
                    {
                        info.ResolvedFromEndpoint = url;
                        if (CompareVersions(info.LatestVersion, CurrentAppVersion) > 0)
                            return info;
                        // 若首个镜像节点因 CDN 缓存尚未刷新而返回旧版本号，继续核验下一权威节点，杜绝漏报新版本
                        if (!string.IsNullOrEmpty(customEndpointOverride))
                            return null;
                    }
                }
                catch
                {
                    // 断网、DNS 污染或超时：静默切换下一镜像源，绝不打扰用户
                }
            }
            return null;
        }

        private static string FetchSmallTextHttp(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "SwiftClean-UpdateProbe/" + CurrentAppVersion;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.KeepAlive = false;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 300)
                    return null;
                using (Stream st = resp.GetResponseStream())
                {
                    if (st == null) return null;
                    using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                    {
                        char[] buf = new char[32768];
                        int read = sr.ReadBlock(buf, 0, buf.Length);
                        return read > 0 ? new string(buf, 0, read) : "";
                    }
                }
            }
        }

        public static UpdateManifestInfo ParseManifestJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            UpdateManifestInfo m = new UpdateManifestInfo();
            m.ProductId = ExtractJsonString(json, "productId", "swiftclean");
            m.LatestVersion = ExtractJsonString(json, "latestVersion", "");
            m.PublishedAt = ExtractJsonString(json, "publishedAt", "");
            m.Summary = ExtractJsonString(json, "summary", "");
            m.ExeUrl = ExtractJsonString(json, "exeUrl", "");
            m.FallbackExeUrl = ExtractJsonString(json, "fallbackExeUrl", "");
            m.WebUrl = ExtractJsonString(json, "webUrl", ProductAnchorUrl);
            m.Sha256 = ExtractJsonString(json, "sha256", "").ToUpperInvariant();
            m.RsaSignature = ExtractJsonString(json, "rsaSignature", "");

            long sz;
            string szRaw = ExtractJsonNumber(json, "sizeBytes");
            if (long.TryParse(szRaw, out sz)) m.SizeBytes = sz;

            Match arrMatch = Regex.Match(json, "\"changelog\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            if (arrMatch.Success)
            {
                MatchCollection items = Regex.Matches(arrMatch.Groups[1].Value, "\"((?:\\\\.|[^\"\\\\])*)\"");
                foreach (Match it in items)
                {
                    string line = UnescapeJsonString(it.Groups[1].Value);
                    if (!string.IsNullOrEmpty(line))
                        m.Changelog.Add(line);
                }
            }
            return m;
        }

        private static string ExtractJsonString(string json, string key, string fallback)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
            if (!m.Success) return fallback;
            return UnescapeJsonString(m.Groups[1].Value);
        }

        private static string ExtractJsonNumber(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*([0-9]+)");
            return m.Success ? m.Groups[1].Value : "0";
        }

        private static string UnescapeJsonString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\\"", "\"")
                    .Replace("\\\\", "\\")
                    .Replace("\\/", "/")
                    .Replace("\\r", "\r")
                    .Replace("\\n", "\n")
                    .Replace("\\t", "\t");
        }

        public static string BuildCanonicalSignPayload(string productId, string latestVersion, string sha256Upper)
        {
            return string.Format("{0}|{1}|{2}",
                (productId ?? "swiftclean").Trim().ToLowerInvariant(),
                (latestVersion ?? "").Trim(),
                (sha256Upper ?? "").Trim().ToUpperInvariant());
        }

        public static bool VerifyRsaSignature(string productId, string latestVersion, string sha256Upper, string base64Sig, string publicKeyXml)
        {
            if (string.IsNullOrEmpty(base64Sig) || string.IsNullOrEmpty(publicKeyXml))
                return false;
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(BuildCanonicalSignPayload(productId, latestVersion, sha256Upper));
                byte[] sig = Convert.FromBase64String(base64Sig.Trim());
                using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
                {
                    rsa.FromXmlString(publicKeyXml);
                    using (SHA256Managed sha = new SHA256Managed())
                    {
                        return rsa.VerifyData(data, sha, sig);
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        public static string ComputeFileSha256Upper(string filePath)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (SHA256Managed sha = new SHA256Managed())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("X2"));
                return sb.ToString();
            }
        }

        /// <summary>
        /// 下载新版单文件客户端，执行 PE 头 + SHA-256 + RSA-2048 三重防篡改核验，并通过运行态重命名完成无黑框原子替换
        /// </summary>
        public static bool DownloadVerifyAndStageUpdate(
            UpdateManifestInfo manifest,
            string targetExePath,
            bool requireAuthorRsa,
            out string errorMessage)
        {
            errorMessage = "";
            if (manifest == null || string.IsNullOrEmpty(manifest.ExeUrl) || string.IsNullOrEmpty(manifest.Sha256))
            {
                errorMessage = "更新清单缺少直链包地址或 SHA-256 校验值，请打开产品官网手动下载。";
                return false;
            }

            if (requireAuthorRsa)
            {
                if (!VerifyRsaSignature(manifest.ProductId, manifest.LatestVersion, manifest.Sha256, manifest.RsaSignature, AuthorRsaPublicKeyXml))
                {
                    errorMessage = "新版数字签名核验未通过（疑似网络缓存劫持），已安全拦截本次替换。";
                    return false;
                }
            }

            EnsureTls12Enabled();
            string targetDir = Path.GetDirectoryName(targetExePath);
            if (string.IsNullOrEmpty(targetDir))
            {
                errorMessage = "无法解析当前程序所在目录。";
                return false;
            }

            string tempDownloadPath = Path.Combine(targetDir, "SwiftClean.exe.new_" + Process.GetCurrentProcess().Id);
            string[] candidateUrls = string.IsNullOrEmpty(manifest.FallbackExeUrl)
                ? new string[] { manifest.ExeUrl }
                : new string[] { manifest.ExeUrl, manifest.FallbackExeUrl };

            bool downloaded = false;
            for (int u = 0; u < candidateUrls.Length; u++)
            {
                try
                {
                    if (File.Exists(tempDownloadPath)) File.Delete(tempDownloadPath);
                    DownloadBinaryHttp(candidateUrls[u], tempDownloadPath, 15000);
                    if (File.Exists(tempDownloadPath) && new FileInfo(tempDownloadPath).Length > 65536)
                    {
                        downloaded = true;
                        break;
                    }
                }
                catch { }
            }

            if (!downloaded)
            {
                try { if (File.Exists(tempDownloadPath)) File.Delete(tempDownloadPath); } catch { }
                errorMessage = "下载新版安装包超时（可能受当前网络限制），请点击打开官网下载。";
                return false;
            }

            try
            {
                // 1. 核验有效 Win32 PE 'MZ' 头（防止网关返回 HTML 报错页伪装成 .exe）
                byte[] header = new byte[2];
                using (FileStream fs = new FileStream(tempDownloadPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Read(header, 0, 2) < 2 || header[0] != 0x4D || header[1] != 0x5A)
                    {
                        errorMessage = "下载文件并非合法的 Windows 原生可执行程序，已自动丢弃。";
                        return false;
                    }
                }

                // 2. 严格比对 SHA-256 摘要
                string actualSha = ComputeFileSha256Upper(tempDownloadPath);
                if (!string.Equals(actualSha, manifest.Sha256.Trim().ToUpperInvariant(), StringComparison.Ordinal))
                {
                    errorMessage = "下载文件 SHA-256 哈希校验不一致，已安全中止升级并清理临时包。";
                    return false;
                }

                // 3. Windows NT 内核运行态重命名原子自替换（0 外部 updater.exe、0 黑框闪烁）
                string backupOldPath = targetExePath + ".old_up";
                if (File.Exists(backupOldPath))
                {
                    try { File.Delete(backupOldPath); }
                    catch { backupOldPath = targetExePath + ".old_" + DateTime.UtcNow.Ticks; }
                }

                if (File.Exists(targetExePath))
                    File.Move(targetExePath, backupOldPath);

                try
                {
                    File.Move(tempDownloadPath, targetExePath);
                }
                catch (Exception moveEx)
                {
                    // 若移入失败，立即把原程序名改回来保证零损坏回滚
                    if (!File.Exists(targetExePath) && File.Exists(backupOldPath))
                    {
                        try { File.Move(backupOldPath, targetExePath); } catch { }
                    }
                    errorMessage = "替换新版文件失败（目录可能受只读权限保护）：" + moveEx.Message;
                    return false;
                }

                return true;
            }
            finally
            {
                try { if (File.Exists(tempDownloadPath)) File.Delete(tempDownloadPath); } catch { }
            }
        }

        private static void DownloadBinaryHttp(string url, string savePath, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "SwiftClean-AutoUpdater/" + CurrentAppVersion;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 300)
                    throw new IOException("HTTP " + (int)resp.StatusCode);
                using (Stream netStream = resp.GetResponseStream())
                using (FileStream outFs = new FileStream(savePath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buffer = new byte[32768];
                    int read;
                    while (netStream != null && (read = netStream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        outFs.Write(buffer, 0, read);
                    }
                }
            }
        }
    }
}
