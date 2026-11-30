using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SwiftClean
{
    public enum StagnantTier
    {
        HighRedundant = 0, // A级 80~98分：高确信呆滞冗余（解压双份包 / 死工程构建壳 / 陈年安装包镜像）
        ColdLargeAsset = 1, // B级 45~79分：沉睡大体积冷资产（半年~两年以上零改动大文件/冷目录）
        TreasureHint = 2    // C级 12~28分：岁月珍藏自动降权护盾（老照片/合同/设计原稿，建议一键白名单）
    }

    public sealed class StagnantWhitelistEntry
    {
        public string NormalizedPath { get; set; }
        public string DisplayName { get; set; }
        public string TagLabel { get; set; }
        public long SizeBytes { get; set; }
        public bool IsDirectory { get; set; }
        public string AddedAt { get; set; }

        public StagnantWhitelistEntry()
        {
            NormalizedPath = "";
            DisplayName = "";
            TagLabel = "重要资产";
            AddedAt = "";
        }
    }

    public sealed class StagnantWhitelistPayload
    {
        public int SchemaVersion { get; set; }
        public List<StagnantWhitelistEntry> Entries { get; set; }

        public StagnantWhitelistPayload()
        {
            SchemaVersion = 1;
            Entries = new List<StagnantWhitelistEntry>();
        }
    }

    /// <summary>
    /// 极轻量持久化标签与免扰白名单库（%LOCALAPPDATA%\SwiftClean\stagnant-whitelist.json）
    /// 支持单文件与父目录前缀继承豁免，零注册表写入、零后台驻留
    /// </summary>
    public static class StagnantTagStore
    {
        public static readonly string[] PresetTags = new string[]
        {
            "重要资产",
            "合同资料",
            "珍贵影像",
            "项目归档"
        };

        public static string GetDefaultStorePath()
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localApp, "SwiftClean\\stagnant-whitelist.json");
        }

        public static string NormalizePathKey(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return "";
            string p = fullPath.Trim().Replace('/', '\\');
            if (p.Length > 3)
                p = p.TrimEnd('\\');
            return p;
        }

        public static List<StagnantWhitelistEntry> LoadEntries(string customStorePath)
        {
            string path = string.IsNullOrEmpty(customStorePath) ? GetDefaultStorePath() : customStorePath;
            try
            {
                if (!File.Exists(path))
                    return new List<StagnantWhitelistEntry>();

                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(json))
                    return new List<StagnantWhitelistEntry>();

                JavaScriptSerializer js = new JavaScriptSerializer();
                StagnantWhitelistPayload payload = js.Deserialize<StagnantWhitelistPayload>(json);
                if (payload != null && payload.Entries != null)
                    return payload.Entries;
            }
            catch
            {
            }
            return new List<StagnantWhitelistEntry>();
        }

        public static bool SaveEntries(List<StagnantWhitelistEntry> entries, string customStorePath)
        {
            string path = string.IsNullOrEmpty(customStorePath) ? GetDefaultStorePath() : customStorePath;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                StagnantWhitelistPayload payload = new StagnantWhitelistPayload();
                payload.SchemaVersion = 1;
                payload.Entries = entries ?? new List<StagnantWhitelistEntry>();

                JavaScriptSerializer js = new JavaScriptSerializer();
                File.WriteAllText(path, js.Serialize(payload), Encoding.UTF8);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool AddOrUpdateTag(string fullPath, string tagLabel, long sizeBytes, bool isDirectory, string customStorePath)
        {
            string norm = NormalizePathKey(fullPath);
            if (string.IsNullOrEmpty(norm)) return false;

            string tag = string.IsNullOrEmpty(tagLabel) ? "重要文件" : tagLabel.Trim();
            List<StagnantWhitelistEntry> list = LoadEntries(customStorePath);
            StagnantWhitelistEntry existing = null;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(NormalizePathKey(list[i].NormalizedPath), norm, StringComparison.OrdinalIgnoreCase))
                {
                    existing = list[i];
                    break;
                }
            }

            string disp = Path.GetFileName(norm);
            if (string.IsNullOrEmpty(disp)) disp = norm;

            if (existing != null)
            {
                existing.TagLabel = tag;
                if (sizeBytes > 0) existing.SizeBytes = sizeBytes;
                existing.IsDirectory = isDirectory;
                existing.AddedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            }
            else
            {
                StagnantWhitelistEntry item = new StagnantWhitelistEntry();
                item.NormalizedPath = norm;
                item.DisplayName = disp;
                item.TagLabel = tag;
                item.SizeBytes = sizeBytes;
                item.IsDirectory = isDirectory;
                item.AddedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                list.Insert(0, item);
            }

            return SaveEntries(list, customStorePath);
        }

        public static bool RemoveTag(string fullPath, string customStorePath)
        {
            string norm = NormalizePathKey(fullPath);
            if (string.IsNullOrEmpty(norm)) return false;

            List<StagnantWhitelistEntry> list = LoadEntries(customStorePath);
            bool removed = false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (string.Equals(NormalizePathKey(list[i].NormalizedPath), norm, StringComparison.OrdinalIgnoreCase))
                {
                    list.RemoveAt(i);
                    removed = true;
                }
            }
            if (removed)
                SaveEntries(list, customStorePath);
            return removed;
        }
    }

    public sealed class StagnantWhitelistMatcher
    {
        private readonly HashSet<string> _exactPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _dirPrefixes = new List<string>();
        public readonly List<StagnantWhitelistEntry> Entries;

        public StagnantWhitelistMatcher(List<StagnantWhitelistEntry> entries)
        {
            Entries = entries ?? new List<StagnantWhitelistEntry>();
            for (int i = 0; i < Entries.Count; i++)
            {
                string norm = StagnantTagStore.NormalizePathKey(Entries[i].NormalizedPath);
                if (string.IsNullOrEmpty(norm)) continue;
                _exactPaths.Add(norm);
                if (Entries[i].IsDirectory)
                {
                    _dirPrefixes.Add(norm.TrimEnd('\\') + "\\");
                }
            }
        }

        public bool IsWhitelisted(string fullPath)
        {
            string norm = StagnantTagStore.NormalizePathKey(fullPath);
            if (string.IsNullOrEmpty(norm)) return false;
            if (_exactPaths.Contains(norm)) return true;
            for (int i = 0; i < _dirPrefixes.Count; i++)
            {
                if (norm.StartsWith(_dirPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    public sealed class DataDriveTargetInfo
    {
        public string Key { get; set; }       // e.g. "ALL" | "D:\\" | "E:\\" | "SINGLE_C_USER"
        public string Title { get; set; }     // e.g. "D: 盘"
        public string RootPath { get; set; }
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
        public bool IsSingleDriveFallback { get; set; }
    }

    public sealed class StagnantItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string FullPath { get; set; }
        public string DriveLabel { get; set; }
        public bool IsDirectory { get; set; }
        public long Bytes { get; set; }
        public int FileCount { get; set; }
        public int IdleDays { get; set; }
        public DateTime LastActivityLocal { get; set; }
        public int StagnantScore { get; set; }
        public StagnantTier Tier { get; set; }
        public string CategoryBadge { get; set; }
        public string AgingBadge { get; set; }
        public string ReasonAdvice { get; set; }
        public bool IsAutoTreasure { get; set; }
        public bool IsRemoved { get; set; }

        public StagnantItem()
        {
            Id = "";
            Name = "";
            FullPath = "";
            DriveLabel = "";
            CategoryBadge = "";
            AgingBadge = "";
            ReasonAdvice = "";
        }
    }

    public sealed class StagnantScanReport
    {
        public string SelectedDriveKey { get; set; }
        public string ScopeTitle { get; set; }
        public List<DataDriveTargetInfo> AvailableTargets { get; set; }
        public List<StagnantItem> Items { get; set; }
        public List<StagnantWhitelistEntry> WhitelistEntries { get; set; }
        public long HighRedundantBytes { get; set; }
        public int HighRedundantCount { get; set; }
        public long ColdAssetBytes { get; set; }
        public int ColdAssetCount { get; set; }
        public long TreasureHintBytes { get; set; }
        public int TreasureHintCount { get; set; }
        public int ScannedFileCount { get; set; }
        public int SkippedWhitelistedCount { get; set; }
        public long ElapsedMs { get; set; }
        public bool UsedSingleDriveFallback { get; set; }

        public StagnantScanReport()
        {
            SelectedDriveKey = "ALL";
            ScopeTitle = "数据盘空间分析";
            AvailableTargets = new List<DataDriveTargetInfo>();
            Items = new List<StagnantItem>();
            WhitelistEntries = new List<StagnantWhitelistEntry>();
        }
    }

    /// <summary>
    /// v8.6 数据盘「库龄呆滞盘点」核心引擎：
    /// 采用「沉默天数（库龄）× 文件品类形态」双因子交叉评分，只读扫描建议，绝不自动勾选删除；
    /// 自动识别解压双份压缩包、死工程构建壳、陈年安装包镜像，并为老照片/合同原稿自动降权加护盾。
    /// </summary>
    public static class DataDriveStagnantEngine
    {
        private static readonly HashSet<string> _skipRootDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "$RECYCLE.BIN",
            "System Volume Information",
            "Recovery",
            "MSOCache",
            "Config.Msi",
            "PerfLogs",
            "Windows",
            "Windows.old",
            "Program Files",
            "Program Files (x86)",
            "ProgramData",
            "Boot",
            "EFI",
            "Documents and Settings",
            "SwiftClean_后悔仓",
            ".SwiftClean_Vault",
            "SwiftClean_Relocated",
            "OneDriveTemp"
        };

        private static readonly HashSet<string> _skipMetaDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".git",
            ".svn",
            ".hg",
            "$PatchCache$"
        };

        private static readonly HashSet<string> _regenerableBuildDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "node_modules",
            "target",
            ".gradle",
            ".venv",
            "venv",
            "obj",
            ".next",
            ".nuxt",
            ".parcel-cache",
            ".turbo",
            "Pods",
            "__pycache__"
        };

        private static readonly HashSet<string> _archiveExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".zip", ".7z", ".rar", ".tar", ".tgz", ".gz", ".bz2", ".xz"
        };

        private static readonly HashSet<string> _installerAndDumpExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".iso", ".img", ".msi", ".msp", ".dmg", ".pkg", ".apk", ".xapk",
            ".dmp", ".hdmp", ".bak", ".old", ".crdownload", ".part", ".xltd"
        };

        private static readonly HashSet<string> _photoExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".heic", ".heif", ".raw", ".cr2", ".cr3", ".nef", ".arw", ".dng", ".orf", ".rw2"
        };

        private static readonly HashSet<string> _docDesignExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".pdf",
            ".psd", ".ai", ".indd", ".dwg", ".dxf", ".fig", ".sketch", ".xmind", ".rp"
        };

        private static readonly string[] _treasurePathKeywords = new string[]
        {
            "照片", "相册", "婚礼", "家庭", "宝宝", "旅行", "纪念", "毕业", "全家福", "原片",
            "合同", "协议", "发票", "税单", "证书", "证件", "简历", "论文", "标书", "专利", "账本", "重要", "珍藏",
            "photo", "photos", "camera", "wedding", "family", "contract", "contracts", "invoice", "resume", "thesis"
        };

        private static readonly string[] _installerNameKeywords = new string[]
        {
            "setup", "install", "installer", "driver", "patch", "update", "win64", "x64", "amd64",
            "安装包", "安装程序", "驱动", "补丁", "官方版", "正式版"
        };

        public static string GetTopCapsuleDriveLabel()
        {
            List<DataDriveTargetInfo> targets = DiscoverTargetDrives();
            List<string> letters = new List<string>();
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].IsSingleDriveFallback || targets[i].Key == "ALL") continue;
                string root = targets[i].RootPath ?? "";
                if (root.Length >= 2 && root[1] == ':')
                    letters.Add(root.Substring(0, 2).ToUpperInvariant());
            }

            if (letters.Count == 0)
                return "冷文件分析";
            if (letters.Count == 1)
                return letters[0] + " 盘空间分析";
            if (letters.Count == 2)
                return letters[0] + "/" + letters[1] + " 空间分析";
            return letters[0] + "/" + letters[1] + "+ 空间分析";
        }

        public static List<DataDriveTargetInfo> DiscoverTargetDrives()
        {
            List<DataDriveTargetInfo> list = new List<DataDriveTargetInfo>();
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    DriveInfo d = drives[i];
                    if (!d.IsReady) continue;
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                    string root = d.Name;
                    if (string.IsNullOrEmpty(root)) continue;
                    if (root.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase)) continue;
                    if (d.TotalSize < 4294967296L) continue; // 忽略 <4GB 小引导U盘

                    DataDriveTargetInfo info = new DataDriveTargetInfo();
                    info.Key = root.ToUpperInvariant();
                    info.RootPath = root;
                    info.TotalBytes = d.TotalSize;
                    info.FreeBytes = d.AvailableFreeSpace;
                    info.Title = root.Substring(0, 2).ToUpperInvariant() + " 盘";
                    info.IsSingleDriveFallback = false;
                    list.Add(info);
                }
            }
            catch
            {
            }

            if (list.Count == 0)
            {
                // 单 C 盘笔记本优雅回退：只读透视用户桌面/下载/文档/视频下的长期未动大文件，绝不碰系统与 AppData
                DataDriveTargetInfo single = new DataDriveTargetInfo();
                single.Key = "SINGLE_C_USER";
                single.RootPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                single.Title = "个人目录冷文件";
                single.IsSingleDriveFallback = true;
                try
                {
                    DriveInfo cDrive = new DriveInfo("C");
                    if (cDrive.IsReady)
                    {
                        single.TotalBytes = cDrive.TotalSize;
                        single.FreeBytes = cDrive.AvailableFreeSpace;
                    }
                }
                catch { }
                list.Add(single);
            }

            return list;
        }

        public static StagnantScanReport Scan(string selectedDriveKey, string customTestRoot, string customWhitelistPath)
        {
            Stopwatch sw = Stopwatch.StartNew();
            Win32Native.ScanCancelRequested = false;

            StagnantScanReport rep = new StagnantScanReport();
            bool isTestMode = !string.IsNullOrEmpty(customTestRoot);

            List<StagnantWhitelistEntry> wlEntries = StagnantTagStore.LoadEntries(customWhitelistPath);
            rep.WhitelistEntries = wlEntries;
            StagnantWhitelistMatcher wlMatcher = new StagnantWhitelistMatcher(wlEntries);

            List<string> scanRoots = new List<string>();
            if (isTestMode)
            {
                scanRoots.Add(customTestRoot);
                DataDriveTargetInfo ti = new DataDriveTargetInfo();
                ti.Key = "TEST";
                ti.Title = "测试数据盘";
                ti.RootPath = customTestRoot;
                rep.AvailableTargets.Add(ti);
                rep.SelectedDriveKey = "TEST";
                rep.ScopeTitle = "测试数据盘空间分析";
            }
            else
            {
                List<DataDriveTargetInfo> targets = DiscoverTargetDrives();
                rep.AvailableTargets = targets;
                string key = string.IsNullOrEmpty(selectedDriveKey) ? "ALL" : selectedDriveKey;
                rep.SelectedDriveKey = key;

                if (targets.Count == 1 && targets[0].IsSingleDriveFallback)
                {
                    rep.UsedSingleDriveFallback = true;
                    rep.SelectedDriveKey = "SINGLE_C_USER";
                    rep.ScopeTitle = "个人目录冷文件分析（本机无其他分区）";
                    string[] specialFolders = new string[]
                    {
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads",
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
                    };
                    for (int i = 0; i < specialFolders.Length; i++)
                    {
                        if (!string.IsNullOrEmpty(specialFolders[i]) && Directory.Exists(specialFolders[i]))
                            scanRoots.Add(specialFolders[i]);
                    }
                }
                else
                {
                    for (int i = 0; i < targets.Count; i++)
                    {
                        if (key == "ALL" || string.Equals(targets[i].Key, key, StringComparison.OrdinalIgnoreCase))
                        {
                            scanRoots.Add(targets[i].RootPath);
                        }
                    }
                    if (scanRoots.Count == 0 && targets.Count > 0)
                    {
                        rep.SelectedDriveKey = "ALL";
                        for (int i = 0; i < targets.Count; i++)
                            scanRoots.Add(targets[i].RootPath);
                    }
                    if (rep.SelectedDriveKey == "ALL" && scanRoots.Count == 1 && scanRoots[0].Length >= 2)
                    {
                        rep.ScopeTitle = scanRoots[0].Substring(0, 2).ToUpperInvariant() + " 盘空间分析";
                    }
                    else
                    {
                        rep.ScopeTitle = (rep.SelectedDriveKey == "ALL")
                            ? string.Format("全部数据盘空间分析（共 {0} 个盘）", scanRoots.Count)
                            : (rep.SelectedDriveKey.Substring(0, 2) + " 盘空间分析");
                    }
                }
            }

            long minArchiveDupBytes = isTestMode ? (128L * 1024L) : (15L * 1024L * 1024L);
            long minInstallerBytes  = isTestMode ? (128L * 1024L) : (20L * 1024L * 1024L);
            long minBuildShellBytes = isTestMode ? (256L * 1024L) : (40L * 1024L * 1024L);
            long minColdFileBytes   = isTestMode ? (256L * 1024L) : (80L * 1024L * 1024L);
            long minColdDirBytes    = isTestMode ? (512L * 1024L) : (150L * 1024L * 1024L);

            DateTime nowUtc = DateTime.UtcNow;
            List<StagnantItem> candidates = new List<StagnantItem>();
            HashSet<string> coveredPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int scannedFiles = 0;
            int skippedWl = 0;

            for (int r = 0; r < scanRoots.Count; r++)
            {
                if (Win32Native.ScanCancelRequested) break;
                ScanSingleRoot(
                    scanRoots[r],
                    isTestMode,
                    nowUtc,
                    wlMatcher,
                    minArchiveDupBytes,
                    minInstallerBytes,
                    minBuildShellBytes,
                    minColdFileBytes,
                    minColdDirBytes,
                    candidates,
                    coveredPrefixes,
                    ref scannedFiles,
                    ref skippedWl);
            }

            // 正交去重：若某整个父级冷目录已入围，则不再重复列出其子文件；若子级存在高确信构建壳/双份包，则优先保留高确信精确项
            candidates.Sort(delegate(StagnantItem a, StagnantItem b)
            {
                int tierCmp = ((int)a.Tier).CompareTo((int)b.Tier);
                if (tierCmp != 0) return tierCmp;
                int scoreCmp = b.StagnantScore.CompareTo(a.StagnantScore);
                if (scoreCmp != 0) return scoreCmp;
                return b.Bytes.CompareTo(a.Bytes);
            });

            List<StagnantItem> deduped = OrthogonalDedup(candidates, 240);
            for (int i = 0; i < deduped.Count; i++)
            {
                StagnantItem it = deduped[i];
                it.Id = "STAG_" + (i + 1).ToString();
                if (it.Tier == StagnantTier.HighRedundant)
                {
                    rep.HighRedundantCount++;
                    rep.HighRedundantBytes += it.Bytes;
                }
                else if (it.Tier == StagnantTier.ColdLargeAsset)
                {
                    rep.ColdAssetCount++;
                    rep.ColdAssetBytes += it.Bytes;
                }
                else
                {
                    rep.TreasureHintCount++;
                    rep.TreasureHintBytes += it.Bytes;
                }
            }

            rep.Items = deduped;
            rep.ScannedFileCount = scannedFiles;
            rep.SkippedWhitelistedCount = skippedWl;
            sw.Stop();
            rep.ElapsedMs = sw.ElapsedMilliseconds;
            return rep;
        }

        private sealed class FolderRollupMetrics
        {
            public long TotalBytes;
            public int FileCount;
            public long MaxHotFileTimeUtc;
            public int PhotoAndDocCount;
            public bool ContainsSubBuildShellHit;
        }

        private static void ScanSingleRoot(
            string rootPath,
            bool isTestMode,
            DateTime nowUtc,
            StagnantWhitelistMatcher wlMatcher,
            long minArchiveDupBytes,
            long minInstallerBytes,
            long minBuildShellBytes,
            long minColdFileBytes,
            long minColdDirBytes,
            List<StagnantItem> outItems,
            HashSet<string> coveredPrefixes,
            ref int scannedFiles,
            ref int skippedWl)
        {
            if (string.IsNullOrEmpty(rootPath) || !Directory.Exists(rootPath))
                return;

            string driveTag = (rootPath.Length >= 2 && rootPath[1] == ':') ? rootPath.Substring(0, 2).ToUpperInvariant() : "DATA";
            WalkDirectoryRecursive(
                rootPath.Length > 3 ? rootPath.TrimEnd('\\') : rootPath,
                0,
                driveTag,
                isTestMode,
                nowUtc,
                wlMatcher,
                minArchiveDupBytes,
                minInstallerBytes,
                minBuildShellBytes,
                minColdFileBytes,
                minColdDirBytes,
                outItems,
                ref scannedFiles,
                ref skippedWl);
        }

        private static FolderRollupMetrics WalkDirectoryRecursive(
            string dirPath,
            int depth,
            string driveTag,
            bool isTestMode,
            DateTime nowUtc,
            StagnantWhitelistMatcher wlMatcher,
            long minArchiveDupBytes,
            long minInstallerBytes,
            long minBuildShellBytes,
            long minColdFileBytes,
            long minColdDirBytes,
            List<StagnantItem> outItems,
            ref int scannedFiles,
            ref int skippedWl)
        {
            FolderRollupMetrics rollup = new FolderRollupMetrics();
            if (Win32Native.ScanCancelRequested || scannedFiles > 260000)
                return rollup;

            if (wlMatcher.IsWhitelisted(dirPath))
            {
                skippedWl++;
                return rollup;
            }

            List<Win32Native.FastRawEntry> entries = new List<Win32Native.FastRawEntry>(32);
            Win32Native.EnumerateSingleDirFast(dirPath, entries);
            if (entries.Count == 0)
                return rollup;

            HashSet<string> childDirNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool dirHasDll = false;

            for (int i = 0; i < entries.Count; i++)
            {
                Win32Native.FastRawEntry e = entries[i];
                if (e.IsDirectory)
                {
                    childDirNames.Add(e.Name);
                }
                else
                {
                    string ext = Path.GetExtension(e.Name);
                    if (string.Equals(ext, ".dll", StringComparison.OrdinalIgnoreCase))
                        dirHasDll = true;
                }
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (Win32Native.ScanCancelRequested || scannedFiles > 260000)
                    break;

                Win32Native.FastRawEntry e = entries[i];
                string full = dirPath.EndsWith("\\") ? (dirPath + e.Name) : (dirPath + "\\" + e.Name);

                if (wlMatcher.IsWhitelisted(full))
                {
                    skippedWl++;
                    continue;
                }

                if (e.IsDirectory)
                {
                    if (depth == 0 && _skipRootDirs.Contains(e.Name))
                        continue;
                    if (_skipMetaDirs.Contains(e.Name) || _skipRootDirs.Contains(e.Name))
                        continue;

                    // 规则 A2：识别陈年项目的可再生依赖/构建壳（node_modules / target / .venv / obj 等）
                    if (_regenerableBuildDirs.Contains(e.Name))
                    {
                        FolderRollupMetrics shellMetrics = FastMeasureSubtree(full, ref scannedFiles);
                        if (shellMetrics.TotalBytes >= minBuildShellBytes && shellMetrics.MaxHotFileTimeUtc > 0)
                        {
                            int shellIdleDays = ComputeIdleDays(nowUtc, shellMetrics.MaxHotFileTimeUtc);
                            if (shellIdleDays >= 90)
                            {
                                StagnantItem shellItem = new StagnantItem();
                                shellItem.Name = Path.GetFileName(dirPath.TrimEnd('\\')) + "\\" + e.Name;
                                shellItem.FullPath = full;
                                shellItem.DriveLabel = driveTag;
                                shellItem.IsDirectory = true;
                                shellItem.Bytes = shellMetrics.TotalBytes;
                                shellItem.FileCount = shellMetrics.FileCount;
                                shellItem.IdleDays = shellIdleDays;
                                shellItem.LastActivityLocal = SafeFromFileTimeLocal(shellMetrics.MaxHotFileTimeUtc);
                                shellItem.Tier = StagnantTier.HighRedundant;
                                shellItem.StagnantScore = Math.Min(96, 84 + Math.Min(8, shellIdleDays / 60) + (shellMetrics.TotalBytes >= 536870912L ? 4 : 2));
                                shellItem.CategoryBadge = "闲置工程依赖";
                                shellItem.AgingBadge = FormatAgingBadge(shellIdleDays);
                                shellItem.ReasonAdvice = "工程超过 " + shellIdleDays + " 天未活跃 · 仅列出可重新安装的依赖/编译目录，同级源码 100% 保留";
                                outItems.Add(shellItem);
                                rollup.ContainsSubBuildShellHit = true;
                            }
                        }
                        rollup.TotalBytes += shellMetrics.TotalBytes;
                        rollup.FileCount += shellMetrics.FileCount;
                        if (shellMetrics.MaxHotFileTimeUtc > rollup.MaxHotFileTimeUtc)
                            rollup.MaxHotFileTimeUtc = shellMetrics.MaxHotFileTimeUtc;
                        continue;
                    }

                    if (depth < 5)
                    {
                        FolderRollupMetrics sub = WalkDirectoryRecursive(
                            full,
                            depth + 1,
                            driveTag,
                            isTestMode,
                            nowUtc,
                            wlMatcher,
                            minArchiveDupBytes,
                            minInstallerBytes,
                            minBuildShellBytes,
                            minColdFileBytes,
                            minColdDirBytes,
                            outItems,
                            ref scannedFiles,
                            ref skippedWl);

                        rollup.TotalBytes += sub.TotalBytes;
                        rollup.FileCount += sub.FileCount;
                        rollup.PhotoAndDocCount += sub.PhotoAndDocCount;
                        if (sub.ContainsSubBuildShellHit)
                            rollup.ContainsSubBuildShellHit = true;
                        if (sub.MaxHotFileTimeUtc > rollup.MaxHotFileTimeUtc)
                            rollup.MaxHotFileTimeUtc = sub.MaxHotFileTimeUtc;
                    }
                    else
                    {
                        FolderRollupMetrics deep = FastMeasureSubtree(full, ref scannedFiles);
                        rollup.TotalBytes += deep.TotalBytes;
                        rollup.FileCount += deep.FileCount;
                        rollup.PhotoAndDocCount += deep.PhotoAndDocCount;
                        if (deep.MaxHotFileTimeUtc > rollup.MaxHotFileTimeUtc)
                            rollup.MaxHotFileTimeUtc = deep.MaxHotFileTimeUtc;
                    }
                }
                else
                {
                    if (e.Bytes <= 0) continue;
                    scannedFiles++;
                    rollup.TotalBytes += e.Bytes;
                    rollup.FileCount++;

                    long hotFt = e.LastWriteFileTimeUtc > e.CreationFileTimeUtc ? e.LastWriteFileTimeUtc : e.CreationFileTimeUtc;
                    // 注意：复制文件到其他盘时 CreationTime 可能是拷贝当天，而老安装包修改时间很早；对呆滞判断取较近的活跃时刻最保守防误判！
                    if (hotFt <= 0) hotFt = e.LastWriteFileTimeUtc;
                    if (hotFt > rollup.MaxHotFileTimeUtc)
                        rollup.MaxHotFileTimeUtc = hotFt;

                    string ext = Path.GetExtension(e.Name) ?? "";
                    if (_photoExts.Contains(ext) || _docDesignExts.Contains(ext))
                        rollup.PhotoAndDocCount++;

                    int idleDays = ComputeIdleDays(nowUtc, hotFt);
                    if (idleDays < 30) continue;

                    // 规则 A1：解压后双份遗留压缩包（同目录存在同名文件夹）
                    if (e.Bytes >= minArchiveDupBytes && _archiveExts.Contains(ext))
                    {
                        string stem = StripArchiveStem(e.Name);
                        if (!string.IsNullOrEmpty(stem) && childDirNames.Contains(stem))
                        {
                            StagnantItem dupZip = new StagnantItem();
                            dupZip.Name = e.Name;
                            dupZip.FullPath = full;
                            dupZip.DriveLabel = driveTag;
                            dupZip.IsDirectory = false;
                            dupZip.Bytes = e.Bytes;
                            dupZip.FileCount = 1;
                            dupZip.IdleDays = idleDays;
                            dupZip.LastActivityLocal = SafeFromFileTimeLocal(hotFt);
                            dupZip.Tier = StagnantTier.HighRedundant;
                            dupZip.StagnantScore = Math.Min(98, 91 + Math.Min(5, idleDays / 60) + (e.Bytes >= 209715200L ? 2 : 0));
                            dupZip.CategoryBadge = "解压后双份残留";
                            dupZip.AgingBadge = FormatAgingBadge(idleDays);
                            dupZip.ReasonAdvice = "同目录已存在解压后的同名文件夹「" + stem + "」，原压缩包属于双份冗余占用";
                            outItems.Add(dupZip);
                            continue;
                        }
                    }

                    // 规则 A3：陈年独立安装包 / 系统镜像 / 崩溃转储与旧备份残片
                    if (e.Bytes >= minInstallerBytes && idleDays >= 60)
                    {
                        bool isInstOrDump = _installerAndDumpExts.Contains(ext);
                        bool isStandaloneSetupExe = false;
                        if (!isInstOrDump && string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) && idleDays >= 90)
                        {
                            // 若目录中含 .dll，说明是便携/已安装软件目录，严禁将其主程序 .exe 判为安装包！
                            if (!dirHasDll || HasAnyKeyword(e.Name, _installerNameKeywords))
                                isStandaloneSetupExe = !dirHasDll;
                        }

                        if (isInstOrDump || isStandaloneSetupExe)
                        {
                            StagnantItem inst = new StagnantItem();
                            inst.Name = e.Name;
                            inst.FullPath = full;
                            inst.DriveLabel = driveTag;
                            inst.IsDirectory = false;
                            inst.Bytes = e.Bytes;
                            inst.FileCount = 1;
                            inst.IdleDays = idleDays;
                            inst.LastActivityLocal = SafeFromFileTimeLocal(hotFt);
                            inst.Tier = StagnantTier.HighRedundant;
                            inst.StagnantScore = Math.Min(94, 80 + Math.Min(10, idleDays / 45) + (e.Bytes >= 536870912L ? 4 : 1));
                            inst.CategoryBadge = (string.Equals(ext, ".iso", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".img", StringComparison.OrdinalIgnoreCase))
                                ? "旧系统镜像"
                                : (string.Equals(ext, ".bak", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".old", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".dmp", StringComparison.OrdinalIgnoreCase)
                                    ? "旧转储备份"
                                    : "闲置旧安装包");
                            inst.AgingBadge = FormatAgingBadge(idleDays);
                            inst.ReasonAdvice = "已连续 " + idleDays + " 天未使用的安装/镜像/备份文件，确认无需保留后可移入回收站";
                            outItems.Add(inst);
                            continue;
                        }
                    }

                    // 规则 B1 / C1：半年以上零改动的大体积单体文件（视频素材、历史归档大包、冷模型权重等）
                    if (e.Bytes >= minColdFileBytes && idleDays >= 180)
                    {
                        bool treasure = IsTreasureCandidate(full, ext, 1, (_photoExts.Contains(ext) || _docDesignExts.Contains(ext)) ? 1 : 0);
                        StagnantItem coldF = new StagnantItem();
                        coldF.Name = e.Name;
                        coldF.FullPath = full;
                        coldF.DriveLabel = driveTag;
                        coldF.IsDirectory = false;
                        coldF.Bytes = e.Bytes;
                        coldF.FileCount = 1;
                        coldF.IdleDays = idleDays;
                        coldF.LastActivityLocal = SafeFromFileTimeLocal(hotFt);
                        coldF.IsAutoTreasure = treasure;
                        coldF.AgingBadge = FormatAgingBadge(idleDays);

                        if (treasure)
                        {
                            coldF.Tier = StagnantTier.TreasureHint;
                            coldF.StagnantScore = 18;
                            coldF.CategoryBadge = "疑似个人原稿";
                            coldF.ReasonAdvice = "虽已 " + idleDays + " 天未修改，但疑似个人影像或重要文档原稿，可一键打上白名单标签长期免扰";
                        }
                        else
                        {
                            coldF.Tier = StagnantTier.ColdLargeAsset;
                            coldF.StagnantScore = ComputeColdAssetScore(idleDays, e.Bytes);
                            coldF.CategoryBadge = "长期未动大文件";
                            coldF.ReasonAdvice = "连续 " + idleDays + " 天未修改的大体积冷文件，建议定位确认是否仍需保留";
                        }
                        outItems.Add(coldF);
                    }
                }
            }

            // 规则 B2 / C2：对 depth 1~2 的整块沉睡大目录汇总（目录内所有文件均 >= 180 天零改动零新增）
            if ((depth == 1 || depth == 2) && rollup.TotalBytes >= minColdDirBytes && rollup.FileCount >= 2 && rollup.MaxHotFileTimeUtc > 0 && !rollup.ContainsSubBuildShellHit)
            {
                int dirIdleDays = ComputeIdleDays(nowUtc, rollup.MaxHotFileTimeUtc);
                if (dirIdleDays >= 180)
                {
                    bool dirTreasure = IsTreasureCandidate(dirPath, "", rollup.FileCount, rollup.PhotoAndDocCount);
                    StagnantItem coldDir = new StagnantItem();
                    coldDir.Name = Path.GetFileName(dirPath.TrimEnd('\\'));
                    coldDir.FullPath = dirPath;
                    coldDir.DriveLabel = driveTag;
                    coldDir.IsDirectory = true;
                    coldDir.Bytes = rollup.TotalBytes;
                    coldDir.FileCount = rollup.FileCount;
                    coldDir.IdleDays = dirIdleDays;
                    coldDir.LastActivityLocal = SafeFromFileTimeLocal(rollup.MaxHotFileTimeUtc);
                    coldDir.IsAutoTreasure = dirTreasure;
                    coldDir.AgingBadge = FormatAgingBadge(dirIdleDays);

                    if (dirTreasure)
                    {
                        coldDir.Tier = StagnantTier.TreasureHint;
                        coldDir.StagnantScore = 16;
                        coldDir.CategoryBadge = "个人原稿目录";
                        coldDir.ReasonAdvice = string.Format("整目录 {0} 个文件已 {1} 天未变动，含大量影像/文档原稿，建议打标加入白名单免扰", rollup.FileCount, dirIdleDays);
                    }
                    else
                    {
                        coldDir.Tier = StagnantTier.ColdLargeAsset;
                        coldDir.StagnantScore = ComputeColdAssetScore(dirIdleDays, rollup.TotalBytes);
                        coldDir.CategoryBadge = "长期未动目录";
                        coldDir.ReasonAdvice = string.Format("整个文件夹（共 {0} 个文件）已连续 {1} 天无任何新增或修改", rollup.FileCount, dirIdleDays);
                    }
                    outItems.Add(coldDir);
                }
            }

            return rollup;
        }

        private static FolderRollupMetrics FastMeasureSubtree(string rootDir, ref int scannedFiles)
        {
            FolderRollupMetrics m = new FolderRollupMetrics();
            Stack<KeyValuePair<string, int>> stack = new Stack<KeyValuePair<string, int>>();
            stack.Push(new KeyValuePair<string, int>(rootDir, 0));
            List<Win32Native.FastRawEntry> buf = new List<Win32Native.FastRawEntry>(64);

            while (stack.Count > 0 && !Win32Native.ScanCancelRequested && scannedFiles <= 280000)
            {
                KeyValuePair<string, int> cur = stack.Pop();
                Win32Native.EnumerateSingleDirFast(cur.Key, buf);
                for (int i = 0; i < buf.Count; i++)
                {
                    Win32Native.FastRawEntry e = buf[i];
                    if (e.IsDirectory)
                    {
                        if (cur.Value < 16 && !_skipMetaDirs.Contains(e.Name))
                        {
                            string sub = cur.Key.EndsWith("\\") ? (cur.Key + e.Name) : (cur.Key + "\\" + e.Name);
                            stack.Push(new KeyValuePair<string, int>(sub, cur.Value + 1));
                        }
                    }
                    else
                    {
                        if (e.Bytes <= 0) continue;
                        scannedFiles++;
                        m.FileCount++;
                        m.TotalBytes += e.Bytes;
                        long hot = e.LastWriteFileTimeUtc > e.CreationFileTimeUtc ? e.LastWriteFileTimeUtc : e.CreationFileTimeUtc;
                        if (hot > m.MaxHotFileTimeUtc)
                            m.MaxHotFileTimeUtc = hot;

                        string ext = Path.GetExtension(e.Name) ?? "";
                        if (_photoExts.Contains(ext) || _docDesignExts.Contains(ext))
                            m.PhotoAndDocCount++;
                    }
                }
            }
            return m;
        }

        private static List<StagnantItem> OrthogonalDedup(List<StagnantItem> sorted, int maxCount)
        {
            List<StagnantItem> result = new List<StagnantItem>();
            List<string> acceptedDirs = new List<string>();
            List<string> acceptedPaths = new List<string>();
            HashSet<string> exactSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < sorted.Count; i++)
            {
                StagnantItem cur = sorted[i];
                string norm = StagnantTagStore.NormalizePathKey(cur.FullPath);
                if (string.IsNullOrEmpty(norm) || exactSeen.Contains(norm))
                    continue;

                // 1. 若其某个祖先目录已经被收录，则子项不再重复叠加
                bool coveredByParent = false;
                for (int d = 0; d < acceptedDirs.Count; d++)
                {
                    if (norm.StartsWith(acceptedDirs[d], StringComparison.OrdinalIgnoreCase))
                    {
                        coveredByParent = true;
                        break;
                    }
                }
                if (coveredByParent) continue;

                // 2. 若当前项是目录，而它的子项此前作为更高优项（如高确信双份包/安装包）已被收录，则跳过外层笼统目录避免双重统计
                if (cur.IsDirectory)
                {
                    string dirPrefix = norm.TrimEnd('\\') + "\\";
                    bool hasHigherPriorityChild = false;
                    for (int p = 0; p < acceptedPaths.Count; p++)
                    {
                        if (acceptedPaths[p].StartsWith(dirPrefix, StringComparison.OrdinalIgnoreCase))
                        {
                            hasHigherPriorityChild = true;
                            break;
                        }
                    }
                    if (hasHigherPriorityChild) continue;
                    acceptedDirs.Add(dirPrefix);
                }

                exactSeen.Add(norm);
                acceptedPaths.Add(norm);
                result.Add(cur);
                if (result.Count >= maxCount)
                    break;
            }
            return result;
        }

        private static string StripArchiveStem(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return "";
            if (fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
                return fileName.Substring(0, fileName.Length - 7);
            if (fileName.EndsWith(".tar.xz", StringComparison.OrdinalIgnoreCase))
                return fileName.Substring(0, fileName.Length - 7);
            if (fileName.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase))
                return fileName.Substring(0, fileName.Length - 8);
            return Path.GetFileNameWithoutExtension(fileName) ?? "";
        }

        private static bool IsTreasureCandidate(string fullPath, string singleExt, int totalFiles, int photoDocFiles)
        {
            if (HasAnyKeyword(fullPath, _treasurePathKeywords))
                return true;
            if (!string.IsNullOrEmpty(singleExt) && (_photoExts.Contains(singleExt) || _docDesignExts.Contains(singleExt)))
                return true;
            if (totalFiles >= 2 && photoDocFiles * 100 >= totalFiles * 45)
                return true;
            return false;
        }

        private static bool HasAnyKeyword(string text, string[] keywords)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string low = text.ToLowerInvariant();
            for (int i = 0; i < keywords.Length; i++)
            {
                if (low.IndexOf(keywords[i], StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        private static int ComputeColdAssetScore(int idleDays, long bytes)
        {
            int ageScore = 46;
            if (idleDays >= 730) ageScore = 66;
            else if (idleDays >= 365) ageScore = 57;
            else if (idleDays >= 270) ageScore = 51;

            int volBonus = 0;
            if (bytes >= 5368709120L) volBonus = 12;      // >= 5 GB
            else if (bytes >= 1073741824L) volBonus = 9;  // >= 1 GB
            else if (bytes >= 536870912L) volBonus = 6;   // >= 500 MB
            else volBonus = 3;

            return Math.Min(79, ageScore + volBonus);
        }

        private static string FormatAgingBadge(int idleDays)
        {
            if (idleDays >= 730)
                return string.Format("2年+化石 ({0}天)", idleDays);
            if (idleDays >= 365)
                return string.Format("1年以上未动 ({0}天)", idleDays);
            if (idleDays >= 180)
                return string.Format("半年未动 ({0}天)", idleDays);
            return string.Format("{0}天未动", idleDays);
        }

        private static int ComputeIdleDays(DateTime nowUtc, long fileTimeUtc)
        {
            if (fileTimeUtc <= 0) return 0;
            try
            {
                DateTime dt = DateTime.FromFileTimeUtc(fileTimeUtc);
                if (dt > nowUtc) return 0;
                return (int)(nowUtc - dt).TotalDays;
            }
            catch
            {
                return 0;
            }
        }

        private static DateTime SafeFromFileTimeLocal(long fileTimeUtc)
        {
            if (fileTimeUtc <= 0) return DateTime.Now;
            try
            {
                return DateTime.FromFileTimeUtc(fileTimeUtc).ToLocalTime();
            }
            catch
            {
                return DateTime.Now;
            }
        }
    }
}
