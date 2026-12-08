using System;
using System.Collections.Generic;
using System.IO;
using System.Security;

namespace SwiftClean
{
    public sealed class ConsensusRuleDef
    {
        public string RuleId { get; set; }
        public string DomainKey { get; set; }
        public string Title { get; set; }
        public string ShortTitle { get; set; }
        public string ShortTag { get; set; }
        public string SafetyPromise { get; set; }
        public string CautionBanner { get; set; }
        public string Category { get; set; }
        public string VerifiedSources { get; set; }
        public ReclaimChannel Channel { get; set; }
        public string ChannelBadge { get; set; }
        public string ProofTemplate { get; set; }
        public string FuseTitle { get; set; }
        public string FuseDetail { get; set; }

        public string[] RelativeProbePaths { get; set; }
        public string[] SystemProbePaths { get; set; }
        public string[] RelativeProbeFiles { get; set; }
        public string[] SystemProbeFiles { get; set; }
        public string[] ChromiumUserDataRelPaths { get; set; }
        /// <summary>v8.3 嵌入式多分区 Chromium/CEF/WebView2 宿主根目录（按分区结构指纹递归验真后仅提取纯缓存）</summary>
        public string[] ChromiumPartitionHostRelPaths { get; set; }

        /// <summary>通配发现如 AppData\Local\*-updater 的父目录与后缀</summary>
        public string WildcardParentRelPath { get; set; }
        public string WildcardFolderSuffix { get; set; }

        /// <summary>两级子目录定点探针：如遍历 workspaceStorage\* 下的 chatSessions</summary>
        public string ChildSubfolderParentRelPath { get; set; }
        public string ChildSubfolderTargetName { get; set; }

        public int MinFileAgeDays { get; set; }
        /// <summary>v8.0 真机热会话保护门禁（演练沙箱保持 0 天即时验证，真机 C: 强制保护近期活跃临时文件/今日日志/下载中补丁）</summary>
        public int LiveMinFileAgeDays { get; set; }
        public string[] AllowedExtensions { get; set; }

        public string StaleSubdirParentRelPath { get; set; }
        public int StaleSubdirMinDays { get; set; }

        public bool IsProjectScanner { get; set; }
        public string ProjectArtifactDirName { get; set; }
        public string[] RequiredLockFiles { get; set; }
    }

    /// <summary>
    /// 安全底座 v4.0（L0-L4 五层熔断 + 沙箱监牢 + 十大开源方案全量共识白名单 + AI 时代膨胀治理规则）
    /// 汇聚 BleachBit / Winapp2 / Cleanmgr / OpenCleaner / PrivaZer / Mole / kondo / npkill / Czkawka / CompactGUI
    /// </summary>
    public static class SafetyAndRules
    {
        private static readonly string[] L0_FORBIDDEN_SEGMENTS = new string[]
        {
            "\\windows\\system32",
            "\\windows\\syswow64",
            "\\windows\\winsxs",
            "\\windows\\boot",
            "\\windows\\servicing",
            "\\windows\\systemapps",
            "\\efi\\",
            "\\boot\\",
            "\\recovery\\",
            "\\$recycle.bin",
            "\\system volume information",
            "\\msg\\multi\\",
            "\\msg\\file\\",
            "\\db_storage\\",
            "\\nt_data\\file\\",
            "\\nt_db\\",
            "\\filestorage\\file\\",
            "\\filestorage\\msgattach\\",
            "\\local storage\\",
            "\\session storage\\",
            "\\indexeddb\\",
            "\\extension state\\",
            "\\sync data\\",
            "\\memory-tool\\",
            "\\chat-session-resources\\",
            "\\com.lveditor.draft\\",
            "\\jianyingpro\\user data\\projects\\",
            "\\capcut\\user data\\projects\\",
            "\\cloudmusic\\music\\",
            "\\qqmusic\\song\\",
            "\\.git\\",
            "\\.svn\\",
            "\\.ssh\\",
            "\\.gnupg\\"
        };

        private static readonly string[] L0_FORBIDDEN_FILENAMES = new string[]
        {
            "cookies",
            "cookies-journal",
            "login data",
            "login data-journal",
            "web data",
            "bookmarks",
            "preferences",
            "secure preferences",
            "history",
            "favicons",
            "state.vscdb",
            "state.vscdb.backup",
            "draft_content.json",
            "draft_meta_info.json",
            "draft_agency_config.json",
            "baidunetdiskdata.db",
            "bootmgr",
            "bootnxt",
            "bcd",
            "winload.exe",
            "winload.efi",
            "winresume.efi",
            "hal.dll",
            "ntoskrnl.exe",
            "ntoskrnl_mock.exe",
            "pagefile.sys",
            "swapfile.sys",
            "hiberfil.sys",
            "_canary_manifest.json"
        };

        private static readonly string[] L0_FORBIDDEN_EXTENSIONS = new string[]
        {
            ".sys",
            ".efi",
            ".cat",
            ".wim",
            ".esd",
            ".db",
            ".db-wal",
            ".db-shm",
            ".sqlite",
            ".sqlite3",
            ".kdbx",
            ".pfx",
            ".pem",
            ".key",
            ".sln",
            ".csproj",
            ".rs",
            ".docx",
            ".xlsx",
            ".pptx",
            ".pdf",
            ".fig",
            ".psd",
            ".ai",
            ".sketch",
            ".xd",
            ".cdr",
            ".prproj",
            ".aep",
            ".dwg",
            ".blend",
            ".vhdx",
            ".vhd",
            ".vmdk",
            ".vdi",
            ".qcow2",
            ".gguf",
            ".safetensors",
            ".onnx",
            ".pth",
            ".ckpt"
        };

        /// <summary>
        /// P1-2 开源 DriverStore Explorer (RAPR) 安全白名单：仅允许清理非引导外设驱动（显卡 Display / 声卡 Media / 打印机 Printer），
        /// 100% 物理排除存储控制器 (NVMe/SATA/RAID)、主板芯片组、系统核心、USB/键鼠、网卡与固件等一切影响开机与外设输入的驱动类。
        /// </summary>
        public static bool IsSafePeripheralDriverClassGuid(string classGuid)
        {
            if (string.IsNullOrEmpty(classGuid)) return false;
            string g = classGuid.Trim().ToLowerInvariant();
            return string.Equals(g, "{4d36e968-e325-11ce-bfc1-08002be10318}", StringComparison.Ordinal) || // Display 显卡
                   string.Equals(g, "{4d36e96c-e325-11ce-bfc1-08002be10318}", StringComparison.Ordinal) || // Media 声卡
                   string.Equals(g, "{4d36e979-e325-11ce-bfc1-08002be10318}", StringComparison.Ordinal);   // Printer 打印机
        }

        /// <summary>
        /// P0-A 巨型单体文件安全门禁：任何系统组件、程序本体安装目录、UWP 包、虚拟机镜像、办公/设计原稿、数据库与活跃运行库一律锁定只读展示；
        /// 仅允许对独立归档包、冷门录屏音视频、崩溃转储、陈旧日志/安装包开启「可迁入跨盘后悔仓」（零直接物理删除）。
        /// </summary>
        public static bool IsSafeGiantFileForVault(string fullPath, int ageDays, out bool isSystemGiant, out string lockReason)
        {
            isSystemGiant = false;
            lockReason = "";
            if (string.IsNullOrEmpty(fullPath))
            {
                lockReason = "空路径保护";
                return false;
            }

            string norm = fullPath.Replace('/', '\\');
            string lower = norm.ToLowerInvariant();
            int sbMarker = lower.IndexOf("\\swiftclean_targetrange\\", StringComparison.Ordinal);
            string effectiveLower = sbMarker >= 0
                ? lower.Substring(sbMarker + "\\swiftclean_targetrange".Length)
                : lower;
            string fn = Path.GetFileName(lower);
            string ext = Path.GetExtension(lower);

            if (fn == "hiberfil.sys" || fn == "pagefile.sys" || fn == "swapfile.sys" ||
                ext == ".vhdx" || ext == ".vhd" || ext == ".vmdk")
            {
                isSystemGiant = true;
                lockReason = "不能直接硬删 · 可点右侧「去一键释放 →」安全瘦身腾出空间";
                return false;
            }

            string l0Why;
            if (IsL0ForbiddenPath(norm, out l0Why))
            {
                lockReason = "重要文件切勿删除（系统核心/聊天文档/设计原稿/大模型主体），已自动锁定保护";
                return false;
            }

            // 程序本体目录、AppData 应用运行数据区（CrashDumps 崩溃转储除外）、ProgramData 与隐藏点目录一律只读保护，严禁误移软件运行组件
            if (effectiveLower.IndexOf("\\appdata\\", StringComparison.Ordinal) >= 0 &&
                effectiveLower.IndexOf("\\appdata\\local\\crashdumps\\", StringComparison.Ordinal) < 0)
            {
                lockReason = "应用内部运行数据/组件目录 · 严禁单文件抽离（否则软件异常），已自动保护";
                return false;
            }

            string[] readOnlyProgramSegments = new string[]
            {
                "\\program files\\",
                "\\program files (x86)\\",
                "\\windowsapps\\",
                "\\programdata\\",
                "\\.copilot\\",
                "\\.vscode\\",
                "\\.cursor\\",
                "\\.gradle\\",
                "\\.cargo\\",
                "\\.nuget\\",
                "\\.conda\\",
                "\\.dsh\\",
                "\\.dsh-home\\"
            };
            for (int i = 0; i < readOnlyProgramSegments.Length; i++)
            {
                if (effectiveLower.IndexOf(readOnlyProgramSegments[i], StringComparison.Ordinal) >= 0)
                {
                    lockReason = "软件运行必需文件 · 不能直接删（否则打不开软件），已自动保护";
                    return false;
                }
            }

            // C:\Windows 下仅放行 Temp 与崩溃转储 MEMORY.DMP / Minidump，其余一律铁锁
            if (effectiveLower.IndexOf("\\windows\\", StringComparison.Ordinal) >= 0 &&
                effectiveLower.IndexOf("\\windows\\temp\\", StringComparison.Ordinal) < 0 &&
                effectiveLower.IndexOf("\\windows\\minidump\\", StringComparison.Ordinal) < 0 &&
                fn != "memory.dmp")
            {
                lockReason = "Windows 系统运行必需文件 · 切勿删除，已自动保护";
                return false;
            }

            // 运行库与模型权重分片等二进制组件默认只读，仅放行明确可归档的包/媒体/转储/日志类后缀
            string[] safeVaultExtensions = new string[]
            {
                ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".iso",
                ".mp4", ".mkv", ".mov", ".avi", ".webm", ".flv", ".wmv", ".wav", ".mp3", ".flac",
                ".dmp", ".hdmp", ".mdmp", ".log", ".etl", ".evtx", ".bak", ".old", ".tmp",
                ".msi", ".msix", ".vsix", ".apk", ".ipa"
            };
            bool extAllowed = false;
            for (int i = 0; i < safeVaultExtensions.Length; i++)
            {
                if (string.Equals(ext, safeVaultExtensions[i], StringComparison.Ordinal))
                {
                    extAllowed = true;
                    break;
                }
            }

            // 下载目录中的陈旧 .exe 安装包（>= 14 天）允许迁入后悔仓；其余路径 .exe 一律视为已安装软件主程序保护
            if (!extAllowed && ext == ".exe" && lower.IndexOf("\\downloads\\", StringComparison.Ordinal) >= 0 && ageDays >= 14)
            {
                extAllowed = true;
            }

            if (!extAllowed)
            {
                lockReason = "非归档类数据/程序组件 · 只读保护，仅支持打开目录人工核查";
                return false;
            }

            if (ageDays < 7 && ext != ".dmp" && ext != ".hdmp" && ext != ".mdmp" && ext != ".tmp")
            {
                lockReason = "近 7 天内活跃热文件 · 自动保护免移，可点「定位」查看";
                return false;
            }

            return true;
        }

        /// <summary>
        /// v8.0 Czkawka 级重复副本安全归档门禁：严禁将 AppData / ProgramData / Windows / Program Files / 隐藏点目录下的同名组件 (.pak/.dat/.dll/.exe) 标为可删副本；
        /// 仅允许对用户下载/桌面/影音/归档目录中完全相同的独立安装包、压缩包、音视频副本开启「可移入跨盘后悔仓」。
        /// </summary>
        public static bool IsSafeDuplicateCopyForVault(string fullPath, out string lockReason)
        {
            lockReason = "";
            if (string.IsNullOrEmpty(fullPath))
            {
                lockReason = "空路径保护";
                return false;
            }

            string norm = fullPath.Replace('/', '\\');
            string lower = norm.ToLowerInvariant();
            int sbMarkerDup = lower.IndexOf("\\swiftclean_targetrange\\", StringComparison.Ordinal);
            string effectiveDupLower = sbMarkerDup >= 0
                ? lower.Substring(sbMarkerDup + "\\swiftclean_targetrange".Length)
                : lower;
            string l0Why;
            if (IsL0ForbiddenPath(norm, out l0Why))
            {
                lockReason = "重要文件/原稿/数据库受 L0 铁锁保护，禁止移除副本";
                return false;
            }

            string[] protectedAppSegments = new string[]
            {
                "\\appdata\\",
                "\\programdata\\",
                "\\windows\\",
                "\\program files\\",
                "\\program files (x86)\\",
                "\\windowsapps\\",
                "\\node_modules\\",
                "\\.copilot\\",
                "\\.vscode\\",
                "\\.cursor\\",
                "\\.gradle\\",
                "\\.cargo\\",
                "\\.nuget\\",
                "\\.conda\\",
                "\\.ollama\\",
                "\\.cache\\",
                "\\.dsh\\",
                "\\.dsh-home\\"
            };
            for (int i = 0; i < protectedAppSegments.Length; i++)
            {
                if (effectiveDupLower.IndexOf(protectedAppSegments[i], StringComparison.Ordinal) >= 0)
                {
                    lockReason = "虽然内容相同，但属于不同软件各自的运行组件，不能删除，已自动保护";
                    return false;
                }
            }

            string ext = Path.GetExtension(lower);
            string[] runtimeExts = new string[]
            {
                ".dll", ".asar", ".sys", ".node", ".pyd", ".ocx", ".pak", ".so", ".dylib", ".lib", ".pdb"
            };
            for (int i = 0; i < runtimeExts.Length; i++)
            {
                if (string.Equals(ext, runtimeExts[i], StringComparison.Ordinal))
                {
                    lockReason = "程序运行动态库/资源包组件 · 自动保护免删";
                    return false;
                }
            }

            return true;
        }

        private static readonly string[] STATIC_IMMUTABLE_HARDLINK_EXTS = new string[]
        {
            ".exe", ".msi", ".msix", ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".xz", ".zst",
            ".iso", ".dmg", ".pkg", ".gguf", ".safetensors", ".onnx",
            ".mp4", ".mov", ".mkv", ".avi", ".mp3", ".flac", ".wav"
        };

        /// <summary>
        /// P2-1: 判定同内容重复副本是否允许执行「NTFS 原子硬链接无损合并（保留双端路径与文件名，物理簇合一）」。
        /// 铁律：严禁合并可变数据库（.db/.sqlite/.vhdx）、可编辑办公原稿（.docx/.xlsx/.psd/.fig）及系统/AppData 运行组件，
        /// 仅允许同 NTFS 卷内的静态安装包、归档压缩包、只读 AI 模型权重包与冷音视频媒体。
        /// </summary>
        public static bool IsSafeDuplicateForHardlinkMerge(string duplicatePath, string masterPath, out string rejectReason)
        {
            rejectReason = null;
            if (string.IsNullOrEmpty(duplicatePath) || string.IsNullOrEmpty(masterPath))
            {
                rejectReason = "路径为空";
                return false;
            }

            string fullDup, fullMaster;
            try
            {
                fullDup = Path.GetFullPath(duplicatePath);
                fullMaster = Path.GetFullPath(masterPath);
            }
            catch
            {
                rejectReason = "非法文件路径";
                return false;
            }

            if (string.Equals(fullDup, fullMaster, StringComparison.OrdinalIgnoreCase))
            {
                rejectReason = "同一文件路径无需合并";
                return false;
            }

            string rootDup = Path.GetPathRoot(fullDup) ?? "";
            string rootMaster = Path.GetPathRoot(fullMaster) ?? "";
            if (!string.Equals(rootDup, rootMaster, StringComparison.OrdinalIgnoreCase))
            {
                rejectReason = "跨盘符文件不支持同卷 NTFS 硬链接合并";
                return false;
            }

            string lowDup = fullDup.Replace('/', '\\').ToLowerInvariant();
            string lowMaster = fullMaster.Replace('/', '\\').ToLowerInvariant();
            int sbIdxDup = lowDup.IndexOf("\\swiftclean_targetrange", StringComparison.Ordinal);
            string effDup = sbIdxDup >= 0 ? lowDup.Substring(sbIdxDup + "\\swiftclean_targetrange".Length) : lowDup;
            int sbIdxMas = lowMaster.IndexOf("\\swiftclean_targetrange", StringComparison.Ordinal);
            string effMas = sbIdxMas >= 0 ? lowMaster.Substring(sbIdxMas + "\\swiftclean_targetrange".Length) : lowMaster;

            string[] forbiddenZones = new string[]
            {
                "\\windows\\", "\\program files\\", "\\program files (x86)\\", "\\programdata\\",
                "\\windowsapps\\", "\\appdata\\", "\\node_modules\\", "\\.vscode\\", "\\.cursor\\",
                "\\.copilot\\", "\\.dsh\\", "\\.dsh-home\\", "\\$recycle.bin\\", "\\system volume information\\"
            };
            for (int i = 0; i < forbiddenZones.Length; i++)
            {
                if (effDup.IndexOf(forbiddenZones[i], StringComparison.Ordinal) >= 0 ||
                    effMas.IndexOf(forbiddenZones[i], StringComparison.Ordinal) >= 0)
                {
                    rejectReason = "命中系统或软件私有运行区，禁止硬链接合并";
                    return false;
                }
            }

            string ext = (Path.GetExtension(lowDup) ?? "").ToLowerInvariant();
            bool extAllowed = false;
            for (int i = 0; i < STATIC_IMMUTABLE_HARDLINK_EXTS.Length; i++)
            {
                if (string.Equals(ext, STATIC_IMMUTABLE_HARDLINK_EXTS[i], StringComparison.Ordinal))
                {
                    extAllowed = true;
                    break;
                }
            }

            if (!extAllowed)
            {
                rejectReason = "仅对静态安装包、压缩归档、只读大模型权重与音视频开放硬链合并，可变数据库与可编辑文档严格隔离";
                return false;
            }

            return true;
        }

        public static string NormalizeRootPrefix(string rootDir)
        {
            string full = Path.GetFullPath(rootDir);
            if (!full.EndsWith(Path.DirectorySeparatorChar.ToString()))
                full += Path.DirectorySeparatorChar;
            return full;
        }

        public static bool IsStrictlyInsideRoot(string targetPath, string rootDir)
        {
            if (string.IsNullOrEmpty(targetPath) || string.IsNullOrEmpty(rootDir))
                return false;
            string normRoot = NormalizeRootPrefix(rootDir);
            string normTarget = Path.GetFullPath(targetPath);
            if (string.Equals(normTarget + Path.DirectorySeparatorChar, normRoot, StringComparison.OrdinalIgnoreCase))
                return true;
            return normTarget.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase);
        }

        public static void AssertMutationAllowed(ExecutionScope scope, string sandboxRoot, string targetFilePath)
        {
            if (scope == ExecutionScope.RealDriveAuditOnly)
            {
                throw new SecurityException("AUDIT_ONLY_LOCK: 当前处于「只读体检模式」，硬件级写锁已拒绝删除或移动操作。");
            }

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (string.IsNullOrEmpty(sandboxRoot) || !IsStrictlyInsideRoot(targetFilePath, sandboxRoot))
                {
                    throw new SecurityException("SANDBOX_JAIL_VIOLATION: 调试监牢拦截越界路径 -> " + targetFilePath);
                }
            }

            string reason;
            if (IsL0ForbiddenPath(targetFilePath, out reason))
            {
                throw new SecurityException("L0_IMMUTABLE_FUSE: 触发编译期安全底座禁区 [" + reason + "] -> " + targetFilePath);
            }
        }

        public static bool IsL0ForbiddenPath(string fullPath, out string reason)
        {
            reason = "";
            if (string.IsNullOrEmpty(fullPath))
            {
                reason = "空路径";
                return true;
            }

            string lower = fullPath.Replace('/', '\\').ToLowerInvariant();
            for (int i = 0; i < L0_FORBIDDEN_SEGMENTS.Length; i++)
            {
                if (lower.IndexOf(L0_FORBIDDEN_SEGMENTS[i], StringComparison.Ordinal) >= 0)
                {
                    reason = "命中 L0 禁区路径段 " + L0_FORBIDDEN_SEGMENTS[i];
                    return true;
                }
            }

            // 飞书 LarkShell\sdk_storage 核心保护锁：除 log 与 temp 纯日志/临时目录外，全部 UID 会话库与设置一律硬拦截
            if (lower.IndexOf("\\sdk_storage\\", StringComparison.Ordinal) >= 0 &&
                lower.IndexOf("\\sdk_storage\\log\\", StringComparison.Ordinal) < 0 &&
                lower.IndexOf("\\sdk_storage\\temp\\", StringComparison.Ordinal) < 0 &&
                !lower.EndsWith("\\sdk_storage\\log", StringComparison.Ordinal) &&
                !lower.EndsWith("\\sdk_storage\\temp", StringComparison.Ordinal))
            {
                reason = "命中 L0 飞书 sdk_storage 核心消息与账号数据禁区";
                return true;
            }

            string fileName = Path.GetFileName(lower);
            for (int i = 0; i < L0_FORBIDDEN_FILENAMES.Length; i++)
            {
                if (string.Equals(fileName, L0_FORBIDDEN_FILENAMES[i], StringComparison.Ordinal))
                {
                    reason = "命中 L0 凭证/核心保护文件名 " + fileName;
                    return true;
                }
            }

            // 特例放行 1：Windows Cleanmgr 官方资源管理器缩略图缓存 thumbcache_*.db / iconcache_*.db
            if (lower.IndexOf("\\microsoft\\windows\\explorer\\", StringComparison.Ordinal) >= 0 &&
                (fileName.StartsWith("thumbcache_", StringComparison.Ordinal) || fileName.StartsWith("iconcache_", StringComparison.Ordinal)))
            {
                return false;
            }

            // 特例放行 2：VS Code AI 编程助手归档回放缓冲目录 agentSessionData 下的 session.db（受 14 天冷度门禁与 B 级跨盘后悔舱双重保护）
            if (lower.IndexOf("\\code\\agentsessiondata\\", StringComparison.Ordinal) >= 0 &&
                (string.Equals(fileName, "session.db", StringComparison.Ordinal) ||
                 string.Equals(fileName, "session.db-wal", StringComparison.Ordinal) ||
                 string.Equals(fileName, "session.db-shm", StringComparison.Ordinal)))
            {
                return false;
            }

            string ext = Path.GetExtension(lower);

            // 特例放行 3：VS Code / Cursor / Windsurf 内部编辑时间轴影子副本目录 User\History\<hash>\ 下的超 30 天历史快照文件（非用户真实工程源码，整桶迁入后悔仓可还原）
            if ((lower.IndexOf("\\appdata\\roaming\\code\\user\\history\\", StringComparison.Ordinal) >= 0 ||
                 lower.IndexOf("\\appdata\\roaming\\cursor\\user\\history\\", StringComparison.Ordinal) >= 0 ||
                 lower.IndexOf("\\appdata\\roaming\\windsurf\\user\\history\\", StringComparison.Ordinal) >= 0) &&
                !string.Equals(ext, ".db", StringComparison.Ordinal) &&
                !string.Equals(ext, ".sqlite", StringComparison.Ordinal))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(ext))
            {
                for (int i = 0; i < L0_FORBIDDEN_EXTENSIONS.Length; i++)
                {
                    if (string.Equals(ext, L0_FORBIDDEN_EXTENSIONS[i], StringComparison.Ordinal))
                    {
                        reason = "命中 L0 受保护数据/办公/设计原稿扩展名 " + ext;
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// P1-4: 跨盘无感搬家源目录编译期安全门禁（硬拦截 UWP 容器、Windows 核心、引导区与用户配置根级目录）
        /// </summary>
        public static bool IsForbiddenJunctionRelocationSource(string sourcePath, bool isSandbox, out string rejectReason)
        {
            rejectReason = "";
            if (string.IsNullOrEmpty(sourcePath))
            {
                rejectReason = "未指定源目录路径。";
                return true;
            }

            string full;
            try
            {
                full = Path.GetFullPath(sourcePath).TrimEnd('\\', '/');
            }
            catch
            {
                rejectReason = "目录路径格式非法。";
                return true;
            }

            string root = (Path.GetPathRoot(full) ?? "").TrimEnd('\\', '/');
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            {
                rejectReason = "严禁对整个磁盘根目录建立跨盘软链。";
                return true;
            }

            string norm = (full + "\\").Replace('/', '\\').ToLowerInvariant();

            // 1. UWP / MSIX / Microsoft Store 容器（Windows Wcifs 与 AppXSVC 强校验卷序列号，跨卷软链会导致应用无法启动）
            string[] uwpSegments = new string[]
            {
                "\\windowsapps\\",
                "\\modifiablewindowsapps\\",
                "\\appdata\\local\\packages\\",
                "\\appdata\\local\\microsoft\\windowsapps\\"
            };
            for (int i = 0; i < uwpSegments.Length; i++)
            {
                if (norm.IndexOf(uwpSegments[i], StringComparison.Ordinal) >= 0)
                {
                    rejectReason = "命中微软商店 UWP/MSIX 容器禁区（系统内核强校验卷 ID，跨盘软链会导致应用闪退），已强制拦截。";
                    return true;
                }
            }

            // 2. 开机引导、内核、系统服务与系统级程序根目录硬禁区
            string[] bootAndSysPrefixes = new string[]
            {
                "c:\\windows\\",
                "c:\\efi\\",
                "c:\\boot\\",
                "c:\\recovery\\",
                "c:\\$recycle.bin\\",
                "c:\\system volume information\\",
                "c:\\programdata\\microsoft\\",
                "c:\\programdata\\lsa\\",
                "c:\\programdata\\package cache\\",
                "c:\\programdata\\ssh\\",
                "c:\\programdata\\usoshared\\",
                "c:\\programdata\\usoprivate\\"
            };
            for (int i = 0; i < bootAndSysPrefixes.Length; i++)
            {
                if (norm.StartsWith(bootAndSysPrefixes[i], StringComparison.Ordinal))
                {
                    rejectReason = "命中系统核心与开机引导禁区 (" + bootAndSysPrefixes[i].TrimEnd('\\') + ")，物理禁止跨盘搬家。";
                    return true;
                }
            }

            if (!isSandbox)
            {
                // 禁止直接搬迁整个 Program Files 或整个用户主目录 / AppData 顶层父目录
                string lowerNoSlash = full.Replace('/', '\\').ToLowerInvariant();
                if (lowerNoSlash == "c:\\program files" ||
                    lowerNoSlash == "c:\\program files (x86)" ||
                    lowerNoSlash == "c:\\programdata" ||
                    lowerNoSlash == "c:\\users")
                {
                    rejectReason = "严禁搬迁系统级顶层根文件夹，请选择具体独立软件或数据子目录。";
                    return true;
                }

                string userProf = (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) ?? "").TrimEnd('\\', '/').ToLowerInvariant();
                if (!string.IsNullOrEmpty(userProf))
                {
                    if (lowerNoSlash == userProf ||
                        lowerNoSlash == userProf + "\\appdata" ||
                        lowerNoSlash == userProf + "\\appdata\\local" ||
                        lowerNoSlash == userProf + "\\appdata\\roaming" ||
                        lowerNoSlash == userProf + "\\appdata\\locallow" ||
                        lowerNoSlash == userProf + "\\appdata\\local\\microsoft" ||
                        lowerNoSlash == userProf + "\\documents" ||
                        lowerNoSlash == userProf + "\\desktop")
                    {
                        rejectReason = "为保障用户注册表配置单元 (NTUSER.DAT) 与桌面稳定，严禁搬迁整个用户主目录或 AppData 顶层目录。";
                        return true;
                    }
                }
            }

            string l0Why;
            if (IsL0ForbiddenPath(full, out l0Why))
            {
                rejectReason = "命中 L0 安全铁锁保护区：" + l0Why;
                return true;
            }

            return false;
        }

        public static List<ConsensusRuleDef> BuildConsensusRules()
        {
            List<ConsensusRuleDef> list = new List<ConsensusRuleDef>();

            // ==================== 1. 系统与更新瞬态项 (SYS) ====================
            list.Add(new ConsensusRuleDef
            {
                RuleId = "#OS-WIN-TEMP",
                DomainKey = "SYS",
                Title = "Windows 瞬态临时目录、INetCache 与程序解压残留 (Temp)",
                ShortTitle = "系统与用户 Temp 临时文件",
                ShortTag = "Cleanmgr · BleachBit",
                SafetyPromise = "自动跳过正在运行的活跃锁文件，100% 不影响当前工作进程",
                Category = "系统官方瞬态项",
                VerifiedSources = "Windows Cleanmgr + BleachBit + OpenCleaner 共识标准",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识必清",
                ProofTemplate = "执行瞬间运行 L4 独占锁原子复检 + L3 ReparsePoint 软链诱饵跳过保护",
                FuseTitle = "L3 软链不穿透 + L4 活跃句柄自动避让",
                FuseDetail = "正在被软件占用的临时文件静默跳过，遇到 NTFS Junction 软链绝不穿透删除。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Local\\Temp",
                    "AppData\\Local\\Microsoft\\Windows\\INetCache\\IE",
                    "AppData\\Local\\SquirrelTemp"
                },
                SystemProbePaths = new string[]
                {
                    "C:\\Windows\\Temp"
                },
                LiveMinFileAgeDays = 1
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#OS-WIN-UPDATE",
                DomainKey = "SYS",
                Title = "Windows Update 补丁分发缓存与传递优化缓冲",
                ShortTitle = "系统更新补丁下载包残留",
                ShortTag = "Cleanmgr · Winapp2",
                SafetyPromise = "仅清 SoftwareDistribution\\Download 下载缓冲，不影响已安装系统更新",
                Category = "系统官方瞬态项",
                VerifiedSources = "Windows Cleanmgr (Windows Update Cleanup) + Winapp2",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识秒清",
                ProofTemplate = "仅清理补丁安装完毕后遗留的分发包缓存，不动 WinSxS 系统组件库",
                FuseTitle = "WinSxS 与近期更新分块硬隔离",
                FuseDetail = "严禁触碰 WinSxS 与 3 天内下载中的更新缓冲，仅释放已完成安装的历史补丁分发包。",
                SystemProbePaths = new string[]
                {
                    "C:\\Windows\\SoftwareDistribution\\Download",
                    "C:\\Windows\\ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization\\Cache"
                },
                LiveMinFileAgeDays = 3
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#OS-CRASH-WER",
                DomainKey = "SYS",
                Title = "蓝屏内核转储 (MEMORY.DMP / Minidump)、LiveKernelReports 与 WER 错误报告",
                ShortTitle = "蓝屏 MEMORY.DMP 与程序崩溃转储",
                ShortTag = "Cleanmgr · BleachBit",
                SafetyPromise = "历史蓝屏全量内存快照 (MEMORY.DMP) 与崩溃转储队列，清理对系统运行零负面影响",
                Category = "系统官方瞬态项",
                VerifiedSources = "Windows Cleanmgr 系统错误内存转储 + BleachBit + PrivaZer 三方验证",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识秒清",
                ProofTemplate = "清理 C:\\Windows\\MEMORY.DMP、Minidump\\*.dmp、应用 CrashDumps 与 WER 历史队列",
                FuseTitle = "纯历史诊断转储放行",
                FuseDetail = "单次蓝屏残留的 MEMORY.DMP 常达 2~16 GB，安全释放后立即腾出大片 C 盘空间。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Local\\CrashDumps",
                    "AppData\\Local\\Microsoft\\Windows\\WER\\ReportArchive",
                    "AppData\\Local\\Microsoft\\Windows\\WER\\ReportQueue",
                    "Windows\\Minidump"
                },
                SystemProbePaths = new string[]
                {
                    "C:\\ProgramData\\Microsoft\\Windows\\WER\\ReportArchive",
                    "C:\\ProgramData\\Microsoft\\Windows\\WER\\ReportQueue",
                    "C:\\Windows\\LiveKernelReports",
                    "C:\\Windows\\Minidump",
                    "C:\\Windows\\Logs\\CBS"
                },
                RelativeProbeFiles = new string[]
                {
                    "Windows\\MEMORY.DMP"
                },
                SystemProbeFiles = new string[]
                {
                    "C:\\Windows\\MEMORY.DMP"
                }
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#OS-THUMB-SHADER",
                DomainKey = "SYS",
                Title = "资源管理器缩略图与 DirectX / NVIDIA / AMD 显卡着色器缓存",
                ShortTitle = "系统缩略图与显卡着色器缓存",
                ShortTag = "Cleanmgr · Winapp2",
                SafetyPromise = "系统浏览图片或启动应用时按需自动重建，零数据损失",
                Category = "系统官方瞬态项",
                VerifiedSources = "Windows Cleanmgr Thumbnail Cache + Winapp2 GPU 规则",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识秒清",
                ProofTemplate = "清理 Explorer thumbcache_*.db 及 D3DSCache / NVIDIA / AMD / Intel 着色器缓冲",
                FuseTitle = "系统正忙句柄自动静默避让",
                FuseDetail = "资源管理器当前挂载中的活跃缩略图槽位自动跳过，陈旧膨胀槽位精准回收。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Local\\Microsoft\\Windows\\Explorer",
                    "AppData\\Local\\D3DSCache",
                    "AppData\\Local\\NVIDIA\\DXCache",
                    "AppData\\Local\\NVIDIA\\GLCache",
                    "AppData\\Local\\AMD\\DxCache",
                    "AppData\\Local\\AMD\\DxcCache",
                    "AppData\\Local\\AMD\\VkCache",
                    "AppData\\Local\\AMD\\OglCache",
                    "AppData\\Local\\Intel\\ShaderCache",
                    "AppData\\LocalLow\\NVIDIA\\PerDriverVersion\\DXCache"
                },
                SystemProbePaths = new string[]
                {
                    "C:\\ProgramData\\NVIDIA Corporation\\NV_Cache"
                }
            });

            // ==================== 2. 浏览器与渲染引擎纯缓存 (BRW) ====================
            list.Add(new ConsensusRuleDef
            {
                RuleId = "#BRW-EDGE-CACHE",
                DomainKey = "BRW",
                Title = "Microsoft Edge 全配置档网页、字节码与 GPU 缓存簇",
                ShortTitle = "Edge 网页与渲染缓存 (全账号)",
                ShortTag = "保留登录态与密码",
                SafetyPromise = "100% 保留 Cookies 登录态、保存密码、书签与浏览历史",
                Category = "浏览器纯缓存",
                VerifiedSources = "BleachBit CleanerML + Winapp2 (CC0) + Mole 三方交叉验证",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识必清",
                ProofTemplate = "扫描 Default 及全部 Profile 分身下的 Cache / Code Cache / GPUCache / Service Worker",
                FuseTitle = "L0 硬锁 Cookies 与 Login Data 密码库",
                FuseDetail = "仅清理 HTTP 静态分块与 V8 编译缓存，绝不触碰账号会话、表单密码与收藏夹。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Cache\\Cache_Data",
                    "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Code Cache",
                    "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\GPUCache"
                },
                ChromiumUserDataRelPaths = new string[]
                {
                    "AppData\\Local\\Microsoft\\Edge\\User Data"
                }
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#BRW-CHROME-ALL",
                DomainKey = "BRW",
                Title = "Chrome / Brave / Arc / Firefox / WebView2 网页与渲染缓存簇",
                ShortTitle = "Chrome 与 WebView2 渲染缓存",
                ShortTag = "保留登录态与密码",
                SafetyPromise = "严格隔离用户配置库，清理后无需重新扫码或输入账号密码",
                Category = "浏览器纯缓存",
                VerifiedSources = "BleachBit Chromium CleanerML + Winapp2 共识规则",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识秒清",
                ProofTemplate = "覆盖 Chrome / Brave 及桌面软件内置 Edge WebView2 纯网络与着色器缓存",
                FuseTitle = "全配置档登录凭证物理隔离",
                FuseDetail = "跳过 Cookies、Local Storage、IndexedDB 与插件配置。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Local\\Google\\Chrome\\User Data\\Default\\Cache\\Cache_Data",
                    "AppData\\Local\\Google\\Chrome\\User Data\\Default\\Code Cache",
                    "AppData\\Local\\Google\\Chrome\\User Data\\Default\\GPUCache"
                },
                ChromiumUserDataRelPaths = new string[]
                {
                    "AppData\\Local\\Google\\Chrome\\User Data",
                    "AppData\\Local\\BraveSoftware\\Brave-Browser\\User Data",
                    "AppData\\Local\\Microsoft\\EdgeWebView\\User Data"
                }
            });

            // ==================== 3. 研发包管理与工程构建物 (PKG) ====================
            list.Add(new ConsensusRuleDef
            {
                RuleId = "#PKG-DL-CACHE",
                DomainKey = "PKG",
                Title = "研发包管理器全局离线缓存 (npm / pnpm / Yarn / pip / uv / Conda / NuGet / Cargo / Gradle)",
                ShortTitle = "研发包管理全局离线缓存",
                ShortTag = "Mole · BleachBit",
                SafetyPromise = "仅清下载归档副本，已安装的全局命令、虚拟环境与项目依赖零影响",
                Category = "开发纯下载缓存",
                VerifiedSources = "tw93/Mole + BleachBit + OpenCleaner 开发者共识规则",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识必清",
                ProofTemplate = "清理 _cacache / pip http-cache / uv / Conda pkgs / NuGet v3-cache 等离线包副本",
                FuseTitle = "工程源码与已装环境零触碰",
                FuseDetail = "后续安装新包时按需回源拉取，彻底释放长年堆积的旧版本包镜像。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Local\\npm-cache",
                    "AppData\\Roaming\\npm-cache",
                    "AppData\\Local\\pnpm-cache",
                    "AppData\\Local\\pnpm\\cache",
                    "AppData\\Local\\pnpm\\dlx",
                    "AppData\\Local\\pnpm\\metadata-v1.3",
                    "AppData\\Local\\Yarn\\Cache",
                    "AppData\\Local\\pip\\Cache",
                    "AppData\\Local\\uv\\cache",
                    "AppData\\Local\\NuGet\\v3-cache",
                    "AppData\\Local\\go-build",
                    "AppData\\Local\\Composer\\Cache",
                    "AppData\\Local\\pypoetry\\Cache",
                    "AppData\\Local\\deno\\deps",
                    "AppData\\Local\\deno\\gen",
                    "AppData\\Local\\ms-playwright-go",
                    ".rustup\\downloads",
                    ".bun\\install\\cache",
                    ".conda\\pkgs\\cache",
                    ".cargo\\registry\\cache",
                    ".gradle\\caches\\modules-2\\files-2.1"
                }
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#DEV-NODE-MODULES",
                DomainKey = "PKG",
                Title = "前端工程陈旧依赖簇 (node_modules · 含锁文件)",
                ShortTitle = "陈旧前端工程 node_modules",
                ShortTag = "npkill · kondo 锁校验",
                SafetyPromise = "已验明存在 lock 锁文件，随时可执行 npm/pnpm install 一键完整恢复",
                Category = "可重生工程构建物",
                VerifiedSources = "voidcosmos/npkill + tbillington/kondo 锁文件强校验规则",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "可重生直清",
                ProofTemplate = "强制验明同级存在 pnpm-lock / package-lock / yarn.lock，源码分毫不改",
                FuseTitle = "kondo 工程锁文件强校验通过",
                FuseDetail = "若无锁文件则一律降级为 L级免碰铁锁，绝不误删手写模块。",
                IsProjectScanner = true,
                ProjectArtifactDirName = "node_modules",
                RequiredLockFiles = new string[] { "pnpm-lock.yaml", "package-lock.json", "yarn.lock", "bun.lockb" }
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#DEV-RUST-TARGET",
                DomainKey = "PKG",
                Title = "Rust 工程历史编译产物 (target · 含 Cargo.toml)",
                ShortTitle = "陈旧 Rust 编译产物 target",
                ShortTag = "kondo 工程锁校验",
                SafetyPromise = "强制校验同级 Cargo.toml，自动排除用户自建同名 target 业务文件夹",
                Category = "可重生工程构建物",
                VerifiedSources = "tbillington/kondo 工程清单强绑定规则",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "可重生直清",
                ProofTemplate = "存在 Cargo.toml 方可准入，彻底免疫同名办公文件夹误删",
                FuseTitle = "同名目录防误删校验通过",
                FuseDetail = "随时 cargo build 重建，不碰任何 .rs 源码与配置。",
                IsProjectScanner = true,
                ProjectArtifactDirName = "target",
                RequiredLockFiles = new string[] { "Cargo.toml" }
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#PKG-PLAYWRIGHT-BROW",
                DomainKey = "PKG",
                Title = "Playwright / Puppeteer / Cypress 自动化测试浏览器镜像包",
                ShortTitle = "自动化测试浏览器内核包 (Playwright)",
                ShortTag = "审慎 · 可重装恢复",
                SafetyPromise = "不影响日常 Edge/Chrome 浏览器；仅影响本地自动化测试脚本运行",
                CautionBanner = "审慎提醒：含 Chromium/Firefox 无头测试内核；若近期需跑自动化测试请勿勾选，清理后可通过 npx playwright install 恢复。",
                Category = "开发大体积可选缓存",
                VerifiedSources = "tw93/Mole 开发者大体积缓存治理规则",
                Channel = ReclaimChannel.CrossDriveVault,
                ChannelBadge = "B级审慎",
                ProofTemplate = "默认不自动勾选，执行时优先迁入跨盘后悔舱观察",
                FuseTitle = "B级审慎门禁 · 需人工确认勾选",
                FuseDetail = "适合长期不再运行 E2E 浏览器脚本时一次性腾出近 GB 空间。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Local\\ms-playwright",
                    "AppData\\Local\\puppeteer",
                    "AppData\\Local\\Cypress\\Cache"
                }
            });

            // ==================== 4. IDE、编辑器与 AI 编程缓滞 (IDE) ====================
            list.Add(new ConsensusRuleDef
            {
                RuleId = "#DEV-VSCODE-CACHE",
                DomainKey = "IDE",
                Title = "VS Code / Cursor / JetBrains 编译缓存、日志与旧版插件安装包",
                ShortTitle = "VS Code 与 IDE 纯运行缓存",
                ShortTag = "Winapp2 · Mole",
                SafetyPromise = "100% 保留编辑器配置、代码片段、快捷键与全部已安装扩展",
                Category = "开发工具纯缓存",
                VerifiedSources = "Winapp2 (CC0) + tw93/Mole 编辑器缓存规则",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识必清",
                ProofTemplate = "清理 CachedExtensionVSIXs / CachedData / Crashpad / logs / Cache_Data",
                FuseTitle = "用户 settings.json 与插件主体硬隔离",
                FuseDetail = "仅移除插件升级后残留的旧 .vsix 安装包、历史日志与 V8 字节码缓冲。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Roaming\\Code\\CachedData",
                    "AppData\\Roaming\\Code\\CachedExtensionVSIXs",
                    "AppData\\Roaming\\Code\\Cache\\Cache_Data",
                    "AppData\\Roaming\\Code\\Code Cache",
                    "AppData\\Roaming\\Code\\GPUCache",
                    "AppData\\Roaming\\Code\\DawnGraphiteCache",
                    "AppData\\Roaming\\Code\\Crashpad",
                    "AppData\\Roaming\\Code\\logs",
                    "AppData\\Roaming\\Cursor\\CachedData",
                    "AppData\\Roaming\\Cursor\\CachedExtensionVSIXs",
                    "AppData\\Roaming\\Cursor\\Cache\\Cache_Data",
                    "AppData\\Roaming\\Cursor\\Code Cache",
                    "AppData\\Roaming\\Cursor\\GPUCache",
                    "AppData\\Roaming\\Cursor\\logs",
                    "AppData\\Roaming\\Windsurf\\CachedData",
                    "AppData\\Roaming\\Windsurf\\Cache\\Cache_Data",
                    "AppData\\Roaming\\Windsurf\\Code Cache",
                    "AppData\\Roaming\\Windsurf\\GPUCache",
                    "AppData\\Roaming\\Windsurf\\logs",
                    "AppData\\Roaming\\Trae\\CachedData",
                    "AppData\\Roaming\\Trae\\Cache\\Cache_Data",
                    "AppData\\Roaming\\Trae\\Code Cache",
                    "AppData\\Roaming\\Trae\\GPUCache",
                    "AppData\\Roaming\\Claude\\Cache\\Cache_Data",
                    "AppData\\Roaming\\Claude\\Code Cache",
                    "AppData\\Roaming\\Claude\\GPUCache",
                    "AppData\\Roaming\\Claude\\logs"
                },
                ChromiumPartitionHostRelPaths = new string[]
                {
                    "AppData\\Roaming\\Code\\Partitions",
                    "AppData\\Roaming\\Cursor\\Partitions",
                    "AppData\\Roaming\\Windsurf\\Partitions",
                    "AppData\\Roaming\\Claude\\Partitions"
                },
                ChildSubfolderParentRelPath = "AppData\\Local\\JetBrains",
                ChildSubfolderTargetName = "caches",
                LiveMinFileAgeDays = 1
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#IDE-AI-SESSIONS-OLD",
                DomainKey = "IDE",
                Title = "AI 编程助手超过 14 天的历史回放数据库缓存 (agentSessionData)",
                ShortTitle = "AI 助手 14天+ 历史回放库缓存",
                ShortTag = "审慎高收益 · 近期保留",
                SafetyPromise = "近两周内的近期 AI 对话完整保留，仅筛除超 14 天未访问的历史回放缓冲库",
                CautionBanner = "审慎高收益：AI 插件每个会话常生成 200~400MB 回放库 (session.db)。仅筛出 ≥14 天旧缓冲并迁入 D: 盘后悔舱，随时可还原。",
                Category = "IDE 深度积压治理",
                VerifiedSources = "SwiftClean AI 时代 C盘专项膨胀治理规则",
                Channel = ReclaimChannel.CrossDriveVault,
                ChannelBadge = "跨盘后悔舱",
                ProofTemplate = "按单文件修改时间过滤 ≥14 天陈旧回放块，近 14 天活跃会话 100% 免碰",
                FuseTitle = "14 天热会话保护窗口 + 跨盘可逆归位",
                FuseDetail = "精准治理现代 AI IDE 动辄吞噬 3~10 GB C盘空间的头号隐形巨兽。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Roaming\\Code\\agentSessionData",
                    ".copilot\\logs"
                },
                MinFileAgeDays = 14
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#IDE-AI-CHATSESSIONS",
                DomainKey = "IDE",
                Title = "活跃工程内超过 14 天的陈旧 AI 聊天日志与改码工作集快照 (chatSessions / chatEditingSessions)",
                ShortTitle = "工作区内 14天+ AI 聊天与改码快照",
                ShortTag = "审慎高收益 · 近两周免碰",
                SafetyPromise = "L0 硬锁 state.vscdb 与 memory-tool，近 14 天热会话与改码上下文 100% 免碰",
                CautionBanner = "审慎高收益：工作区内两周前的旧聊天日志 (.jsonl) 与 AI 改码快照簇 (chatEditingSessions) 常膨胀至数 GB。整包迁入 D: 盘后悔舱后随时可一键还原。",
                Category = "IDE 深度积压治理",
                VerifiedSources = "SwiftClean 智能工作区子目录深潜剥离引擎",
                Channel = ReclaimChannel.CrossDriveVault,
                ChannelBadge = "跨盘后悔舱",
                ProofTemplate = "定向穿透 workspaceStorage\\*\\chatSessions 与 chatEditingSessions，仅筛 ≥14 天冷会话簇",
                FuseTitle = "state.vscdb / memory-tool 硬锁 + 14 天热会话免碰",
                FuseDetail = "解决活跃工作区内无法靠整目录淘汰释放数 GB 陈旧 AI 会话与改码快照的行业盲区。",
                ChildSubfolderParentRelPath = "AppData\\Roaming\\Code\\User\\workspaceStorage",
                ChildSubfolderTargetName = "chatSessions",
                MinFileAgeDays = 14,
                AllowedExtensions = new string[] { ".jsonl" }
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#IDE-LOCAL-HISTORY-30D",
                DomainKey = "IDE",
                Title = "编辑器超过 30 天的陈旧本地编辑时间轴快照桶 (Code / Cursor User\\History)",
                ShortTitle = "编辑器 30天+ 本地编辑历史快照",
                ShortTag = "审慎高收益 · 近30天保留",
                SafetyPromise = "近 30 天内编辑过的文件撤回时间轴 100% 完整保留，绝不触碰真实源代码工程目录",
                CautionBanner = "审慎提醒：编辑器每次保存都会在 AppData 生成一份影子副本。仅整桶筛出 ≥30 天未再编辑过的冷快照桶迁入 D: 盘后悔舱，随时可原路归位。",
                Category = "IDE 深度积压治理",
                VerifiedSources = "SwiftClean 整桶冷度一致性时间轴治理规则",
                Channel = ReclaimChannel.CrossDriveVault,
                ChannelBadge = "跨盘后悔舱",
                ProofTemplate = "校验每个 History\\<hash> 桶内最新修改时间 ≥30 天，连同 entries.json 整桶原子迁入后悔舱",
                FuseTitle = "30 天热编辑时间轴保护锁 + 整桶原子归位",
                FuseDetail = "避免散删快照导致 entries.json 断链，兼顾百 MB~GB 级空间回收与时间轴完整性。",
                StaleSubdirParentRelPath = "AppData\\Roaming\\Code\\User\\History",
                StaleSubdirMinDays = 30
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#IDE-VSCODE-STALE-WS",
                DomainKey = "IDE",
                Title = "VS Code 超过 45 天未打开的孤儿工作区快照 (workspaceStorage)",
                ShortTitle = "VS Code 45天+ 闲置工作区缓存",
                ShortTag = "审慎高收益 · 活跃免碰",
                SafetyPromise = "近 45 天内打开过的活跃工程状态 100% 保留；仅筛除远古死工作区快照",
                CautionBanner = "审慎提醒：仅清理 ≥45 天未打开过的旧工作区索引缓存，活跃工程绝对免碰，并默认迁入 D: 后悔舱。",
                Category = "IDE 深度积压治理",
                VerifiedSources = "SwiftClean 智能冷热分离引擎 + Mole IDE 治理规范",
                Channel = ReclaimChannel.CrossDriveVault,
                ChannelBadge = "跨盘后悔舱",
                ProofTemplate = "逐子目录校验 state.vscdb 最新活跃时间，严格跳过 45 天内工程",
                FuseTitle = "45 天活跃工程热保护锁",
                FuseDetail = "不碰任何真实源代码仓库，仅回收 AppData 内远古孤儿工作区状态缓存。",
                StaleSubdirParentRelPath = "AppData\\Roaming\\Code\\User\\workspaceStorage",
                StaleSubdirMinDays = 45
            });

            // ==================== 5. 国内办公协作软件缓存与全量 Electron 升级包 (IM) ====================
            list.Add(new ConsensusRuleDef
            {
                RuleId = "#IM-UPDATE-RESIDUAL",
                DomainKey = "IM",
                Title = "飞书 / WeLink / 钉钉 / Electron 桌面软件已完成升级的旧安装包 (*-updater)",
                ShortTitle = "桌面与办公软件历史升级包 (*-updater)",
                ShortTag = "Winapp2 · 零风险必清",
                SafetyPromise = "自动扫描全部 *-updater 与 update 目录遗留旧安装包，对软件运行与聊天零影响",
                Category = "国内办公与 Electron 专项",
                VerifiedSources = "Winapp2 + BleachBit Electron Updater 通配共识规则",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识必清",
                ProofTemplate = "覆盖 LarkShell\\update、WeLink\\update 及 AppData\\Local\\*-updater 全量残留包",
                FuseTitle = "聊天数据库与办公接收文档硬隔离",
                FuseDetail = "纯历史升级包残留（常达 500MB~2GB），属于 100% 安全必清垃圾。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Roaming\\LarkShell\\update",
                    "AppData\\Local\\Feishu\\update",
                    "AppData\\Roaming\\WeLink\\update",
                    "AppData\\Local\\DingTalk\\update",
                    "AppData\\Local\\Microsoft\\Teams\\packages"
                },
                WildcardParentRelPath = "AppData\\Local",
                WildcardFolderSuffix = "-updater"
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#IM-WEB-LOGS",
                DomainKey = "IM",
                Title = "办公与效率客户端内嵌 Chromium 网页渲染缓存与日志 (飞书 / WeLink / WPS / Typora)",
                ShortTitle = "办公客户端内嵌渲染缓存与日志",
                ShortTag = "保留账号与聊天记录",
                SafetyPromise = "仅清 Electron 内嵌网页渲染缓存与诊断日志，不触碰任何聊天消息与云文档",
                Category = "国内办公与 Electron 专项",
                VerifiedSources = "Winapp2 Electron & Chromium 嵌入端共识规则",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识秒清",
                ProofTemplate = "限定 Feishu User Data 纯 Cache / GPUCache / logs，硬隔离 sdk_storage 业务库",
                FuseTitle = "业务存储目录 sdk_storage 与聊天库硬隔离",
                FuseDetail = "跳过 sdk_storage 消息主体，仅回收纯日志与内嵌浏览器资源缓存。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Roaming\\LarkShell\\aha\\logs",
                    "AppData\\Roaming\\LarkShell\\sdk_storage\\log",
                    "AppData\\Roaming\\LarkShell\\CodeCache",
                    "AppData\\Roaming\\LarkShell\\GrShaderCache",
                    "AppData\\Roaming\\LarkShell\\GPUCache",
                    "AppData\\Roaming\\LarkShell\\iron\\Cache",
                    "AppData\\Roaming\\WeLink\\Cache",
                    "AppData\\Roaming\\WeLink\\GPUCache",
                    "AppData\\Roaming\\Typora\\Cache",
                    "AppData\\Roaming\\XDesk\\logs",
                    "AppData\\Roaming\\Tencent\\WeMeet\\App\\Logs",
                    "AppData\\Local\\Kingsoft\\WPS Cloud Files\\userdata\\qing\\cache",
                    "AppData\\Local\\Packages\\MSTeams_8wekyb3d8bbwe\\LocalCache\\Microsoft\\MSTeams\\EBWebView\\Default\\Cache\\Cache_Data",
                    "AppData\\Local\\Packages\\MSTeams_8wekyb3d8bbwe\\LocalCache\\Microsoft\\MSTeams\\EBWebView\\Default\\Code Cache"
                },
                ChromiumUserDataRelPaths = new string[]
                {
                    "AppData\\Local\\Feishu\\User Data"
                },
                ChromiumPartitionHostRelPaths = new string[]
                {
                    "AppData\\Roaming\\LarkShell\\aha\\users",
                    "AppData\\Roaming\\LarkShell\\Partitions",
                    "AppData\\Local\\Feishu",
                    "AppData\\Local\\DingTalk",
                    "AppData\\Roaming\\Slack\\Partitions",
                    "AppData\\Roaming\\Discord\\Partitions",
                    "AppData\\Roaming\\Notion\\Partitions",
                    "AppData\\Local\\Packages\\MSTeams_8wekyb3d8bbwe\\LocalCache\\Microsoft\\MSTeams\\EBWebView"
                },
                LiveMinFileAgeDays = 1
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#OFFICE-MEDIA-CACHE",
                DomainKey = "IM",
                Title = "Office 插件网页缓存、Adobe / 剪映媒体渲染预览缓存",
                ShortTitle = "办公与设计软件预览缓存 (Office / Adobe / 剪映)",
                ShortTag = "原稿硬锁 · 放心清",
                SafetyPromise = "100% 保护文档与设计工程原稿 (.psd/.prproj/.aep/.docx)，仅清理临时预览解码缓存",
                Category = "办公与创作缓存专项",
                VerifiedSources = "Winapp2 Office WEF / Adobe Media Cache 共识白名单",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "放心直清",
                ProofTemplate = "清理 Office WEF、Adobe Media Cache Files 与剪映特效预览缓存",
                FuseTitle = "创作工程原稿与文档 L0 铁锁隔离",
                FuseDetail = "打开工程或文档时按需重新生成预览帧，不触碰任何草稿项目与本地素材。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Local\\Microsoft\\Office\\16.0\\Wef",
                    "AppData\\Roaming\\Adobe\\Common\\Media Cache Files",
                    "AppData\\Roaming\\Adobe\\Common\\Media Cache",
                    "AppData\\Local\\JianyingPro\\User Data\\Cache\\effectCache",
                    "AppData\\Local\\JianyingPro\\User Data\\Log"
                },
                LiveMinFileAgeDays = 1
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#IM-WECHAT-APPLET",
                DomainKey = "IM",
                Title = "微信 3.9/4.0 小程序历史运行包、朋友圈流缓存与新版 QQNT 内核缓存",
                ShortTitle = "微信小程序包 · 朋友圈与 QQNT 纯缓存",
                ShortTag = "不伤聊天 · 秒清",
                SafetyPromise = "100% 保护微信/QQ 聊天记录、登录态与接收文档，仅清理已关闭的小程序历史包 (.wxapkg)、朋友圈流缓冲与 QQNT 网页缓存",
                Category = "国内社交纯缓存专项",
                VerifiedSources = "微信 3.9/4.0 xwechat + Electron QQNT 缓存架构正向白名单",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "共识秒清",
                ProofTemplate = "仅扫描 Applet 小程序包、Sns\\Cache 朋友圈缓冲与 QQNT Chromium 纯缓存，L0 死锁 Msg/File",
                FuseTitle = "聊天库与办公文件 L0 硬隔离 + 近 24h 热包免碰",
                FuseDetail = "下次点开对应小程序时毫秒级自动拉取新版，不丢任何小程序账号与聊天内容。",
                RelativeProbePaths = new string[]
                {
                    "AppData\\Roaming\\Tencent\\WeChat\\radium\\Applet\\packages",
                    "AppData\\Roaming\\Tencent\\xwechat\\radium\\Applet\\packages",
                    "AppData\\Roaming\\Tencent\\xwechat\\net\\cache",
                    "AppData\\Roaming\\QQ\\Cache\\Cache_Data",
                    "AppData\\Roaming\\QQ\\Code Cache\\js",
                    "AppData\\Roaming\\QQ\\Code Cache\\wasm",
                    "AppData\\Roaming\\QQ\\GPUCache",
                    "AppData\\Roaming\\QQ\\DawnCache"
                },
                ChromiumPartitionHostRelPaths = new string[]
                {
                    "AppData\\Roaming\\QQ\\Partitions",
                    "AppData\\Roaming\\Tencent\\xwechat\\radium\\web\\profiles"
                },
                LiveMinFileAgeDays = 1
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#IM-HARDLINK-DEDUP",
                DomainKey = "IM",
                Title = "微信 / 企微 / QQ 多群转发重复视频与归档包无损合并（0 文件删除）",
                ShortTitle = "社交多群重复视频与大附件无损合并",
                ShortTag = "不删文件 · 群聊照开",
                SafetyPromise = "采用 NTFS 原生硬链接技术合并多群转发的完全相同视频/图片/压缩包：不删任何文件，每个群聊双击照常打开，物理空间只占 1 份",
                Category = "零删除无损瘦身",
                VerifiedSources = "NTFS CreateHardLinkW + MFT FileIndex 幂等去重 + 逐字节全量对账",
                Channel = ReclaimChannel.HardLinkDedup,
                ChannelBadge = "不删文件·合并",
                ProofTemplate = "同卷 MFT FileIndex 防重检 + FileShare.None 独占核验 + 逐字节 100% 全量比对后原子硬链",
                FuseTitle = "0 裂图 0 失效 · 办公可编辑文档免碰",
                FuseDetail = "仅合并不可变视频/图片/安装包副本，绝不硬链可编辑的 Word/Excel/数据库文件。",
                RelativeProbePaths = new string[]
                {
                    "Documents\\WeChat Files",
                    "Documents\\xwechat_files",
                    "Documents\\WXWork",
                    "Documents\\Tencent Files"
                }
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#IM-WECHAT-THUMB",
                DomainKey = "IM",
                Title = "微信 / 企业微信 / QQNT 聊天预览缩略图缓存 (FileStorage\\Cache)",
                ShortTitle = "微信与企微预览缩略图缓存",
                ShortTag = "迁入 7 天后悔舱",
                SafetyPromise = "L0 硬锁保护 Msg 聊天文字记录与 File 接收的合同/表格/PDF 文档",
                CautionBanner = "审慎提示：仅迁出聊天图片缩略图缓存至跨盘 7 天后悔舱，原聊天文字与接收文件 100% 完好保留。",
                Category = "国内办公与 Electron 专项",
                VerifiedSources = "WindowsCleaner 正向子路径白名单 + 双向金丝雀硬锁",
                Channel = ReclaimChannel.CrossDriveVault,
                ChannelBadge = "跨盘7天隔离",
                ProofTemplate = "硬锁保护 Msg\\*.db 与 FileStorage\\File\\ 办公接收文档，仅处理纯缩略图",
                FuseTitle = "办公接收文档硬隔离 + 7天一键后悔归位",
                FuseDetail = "立即腾出 C 盘物理空间，7 天内随时一键原路归位。",
                RelativeProbePaths = new string[]
                {
                    "Documents\\WeChat Files",
                    "Documents\\WXWork"
                }
            });

            // ==================== 6. 下载目录陈旧安装包归档 (INST) ====================
            list.Add(new ConsensusRuleDef
            {
                RuleId = "#INST-DOWNLOADS-STALE",
                DomainKey = "INST",
                Title = "下载目录超过 30 天的陈旧软件安装包 (*.exe / *.msi / *.zip)",
                ShortTitle = "Downloads 30天+ 旧软件安装包",
                ShortTag = "审慎 · 文档设计稿免碰",
                SafetyPromise = "绝对不碰任何文档 (.pdf/.docx/.xlsx)、设计稿 (.fig/.psd) 与近 30 天新文件",
                CautionBanner = "审慎提醒：仅筛选下载文件夹中超 30 天未动过的 .exe/.msi/.vsix/.zip 安装包，可点「明细」逐个查看或排除，默认迁入 D: 后悔舱。",
                Category = "大体积安装包治理",
                VerifiedSources = "Czkawka + BleachBit 下载安装包归档最佳实践",
                Channel = ReclaimChannel.CrossDriveVault,
                ChannelBadge = "B级审慎",
                ProofTemplate = "双重白名单过滤：扩展名仅限安装包且修改时间 ≥ 30 天",
                FuseTitle = "办公/设计原稿硬锁 + 30天近期文件保护",
                FuseDetail = "优先迁往空闲大盘后悔舱，既释放 C 盘又不怕找不到老安装程序。",
                RelativeProbePaths = new string[]
                {
                    "Downloads"
                },
                MinFileAgeDays = 30,
                AllowedExtensions = new string[] { ".exe", ".msi", ".msix", ".vsix", ".7z", ".zip", ".iso" }
            });

            // ==================== 6.5 AI 大模型断点残片与算子编译缓存 (v7.7 P1-A) ====================
            list.Add(new ConsensusRuleDef
            {
                RuleId = "#AI-MODEL-RESIDUE",
                DomainKey = "IDE",
                Title = "AI 大模型未下完的断点残片与本地算子编译缓存 (Ollama / HuggingFace / Triton)",
                ShortTitle = "AI 大模型断点残片与编译缓存",
                ShortTag = "保留完整模型 · 放心清",
                SafetyPromise = "100% 保留已下载好的 .gguf / .safetensors 大模型主体，仅清理下载中断残片与编译临时缓存",
                Category = "AI 本地模型纯残余",
                VerifiedSources = "HuggingFace Hub + Ollama + Triton 开源缓存规范",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "放心直清",
                ProofTemplate = "L0 硬锁完整模型权重后缀 (.gguf/.safetensors/.onnx)，仅回收 .incomplete/.partial 与算子缓冲",
                FuseTitle = "完整模型权重 L0 铁锁保护",
                FuseDetail = "若完整大模型占用 C 盘过大，可前往「大项腾挪」将其整包无损搬到 D 盘。",
                AllowedExtensions = new string[] { ".incomplete", ".partial", ".tmp", ".lock", ".cubin", ".ptx" },
                RelativeProbePaths = new string[]
                {
                    ".cache\\huggingface\\hub",
                    ".ollama\\models\\blobs",
                    ".triton\\cache",
                    "AppData\\Local\\LM-Studio\\cache"
                }
            });

            // ==================== 6.6 P1-1 国民高频网盘、音乐流与剪映创作渲染纯缓存 ====================
            list.Add(new ConsensusRuleDef
            {
                RuleId = "#MEDIA-CLOUD-STREAM",
                DomainKey = "IM",
                Title = "国民网盘缩略图与音视频创作渲染缓存 (百度/阿里/夸克网盘 · 网易云/QQ音乐 · 剪映)",
                ShortTitle = "网盘缩略图 · 音乐试听与剪映渲染缓存",
                ShortTag = "草稿与原曲无损 · 放心清",
                SafetyPromise = "L0 物理硬锁剪映工程草稿 (Projects/com.lveditor.draft)、网盘同步区与本地已下载歌曲，仅清理缩略图、试听流与渲染代理缓冲",
                Category = "国民高频应用专项",
                VerifiedSources = "百度/阿里/夸克网盘 + 网易云/QQ音乐 + 剪映专业版纯缓存路径白名单",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "放心直清",
                ProofTemplate = "L0 硬锁 draft_content.json 与本地音乐库，仅回收 >=3 天纯预览/试听/渲染代理块",
                FuseTitle = "剪辑草稿与网盘文件 0 触碰",
                FuseDetail = "打开剪映工程时如有需要会自动重新生成渲染预览帧，原素材与时间轴毫发无损。",
                MinFileAgeDays = 3,
                RelativeProbePaths = new string[]
                {
                    "AppData\\Roaming\\baidu\\BaiduNetdisk\\thumbnails",
                    "AppData\\Roaming\\baidu\\BaiduNetdisk\\Temp",
                    "AppData\\Local\\BaiduNetdisk\\cache",
                    "AppData\\Roaming\\aliyundrive\\Cache\\Cache_Data",
                    "AppData\\Roaming\\aliyundrive\\Code Cache",
                    "AppData\\Roaming\\aliyundrive\\GPUCache",
                    "AppData\\Roaming\\aDrive\\Cache\\Cache_Data",
                    "AppData\\Roaming\\aDrive\\Code Cache",
                    "AppData\\Roaming\\aDrive\\logs",
                    "AppData\\Roaming\\QuarkCloudDrive\\Cache\\Cache_Data",
                    "AppData\\Roaming\\QuarkCloudDrive\\Code Cache",
                    "AppData\\Roaming\\QuarkCloudDrive\\GPUCache",
                    "AppData\\Local\\QuarkCloudDrive\\cache",
                    "AppData\\Local\\Netease\\CloudMusic\\Cache\\Cache",
                    "AppData\\Local\\Netease\\CloudMusic\\Cache\\Lyric",
                    "AppData\\Local\\Netease\\CloudMusic\\webdata\\Cache",
                    "AppData\\Local\\Tencent\\QQMusic\\QQMusicCache",
                    "AppData\\Roaming\\Tencent\\QQMusic\\Cache",
                    "AppData\\Local\\JianyingPro\\User Data\\Cache\\effect",
                    "AppData\\Local\\JianyingPro\\User Data\\Cache\\music",
                    "AppData\\Local\\JianyingPro\\User Data\\Cache\\RenderCache",
                    "AppData\\Local\\JianyingPro\\User Data\\ShaderCache",
                    "AppData\\Local\\CapCut\\User Data\\Cache\\RenderCache"
                }
            });

            list.Add(new ConsensusRuleDef
            {
                RuleId = "#GAME-PLATFORM-FRAG",
                DomainKey = "SYS",
                Title = "游戏平台商店网页缓存与超 14 天中断下载死残片 (Steam / Epic)",
                ShortTitle = "Steam / Epic 过期下载残片与商店缓存",
                ShortTag = "游戏与存档无损 · 放心清",
                SafetyPromise = "不触碰已安装游戏本体与本地存档，且 Steam 运行时自动跳过下载池，仅回收商店网页缓存及中断超 14 天的废弃下载临时块",
                Category = "游戏与数字发行平台",
                VerifiedSources = "Steam / Epic Games Launcher 官方缓存与陈旧 downloading 残片白名单",
                Channel = ReclaimChannel.DirectShred,
                ChannelBadge = "放心直清",
                ProofTemplate = "进程活跃检测避让正在下载的任务，仅清理 >=14 天无人续传的死残片与内嵌浏览器缓存",
                FuseTitle = "游戏本体与云存档 100% 安全",
                FuseDetail = "绝不扫描 steamapps\\common 游戏目录与 userdata 存档目录。",
                MinFileAgeDays = 14,
                RelativeProbePaths = new string[]
                {
                    "AppData\\Local\\Steam\\htmlcache\\Cache\\Cache_Data",
                    "AppData\\Local\\Steam\\htmlcache\\Code Cache",
                    "AppData\\Local\\EpicGamesLauncher\\Saved\\webcache_4430\\Cache\\Cache_Data",
                    "AppData\\Local\\EpicGamesLauncher\\Saved\\Logs",
                    "Program Files (x86)\\Steam\\appcache\\httpcache",
                    "Program Files (x86)\\Steam\\steamapps\\downloading"
                },
                SystemProbePaths = new string[]
                {
                    "C:\\Program Files (x86)\\Steam\\appcache\\httpcache",
                    "C:\\Program Files (x86)\\Steam\\steamapps\\downloading"
                }
            });

            // ==================== 7. 零删除内核透明压实 (WOF) ====================
            list.Add(new ConsensusRuleDef
            {
                RuleId = "#WOF-STATIC-TOOLS",
                DomainKey = "WOF",
                Title = "C 盘大型桌面软件与开发工具无损瘦身（Program Files & Local\\Programs · 0 文件删除）",
                ShortTitle = "大型桌面软件原地无损瘦身（不删文件）",
                ShortTag = "不删文件 · 省约35%",
                SafetyPromise = "采用 Windows 10/11 官方内置 WOF XPRESS8K 透明压缩技术，覆盖 Office / Adobe / VS / JetBrains 等大型静态软件，0 文件删除，双击照常秒开",
                Category = "零删除无损瘦身",
                VerifiedSources = "IridiumIO/CompactGUI 同源系统内置 WOF 接口 + 香农熵高熵跳过",
                Channel = ReclaimChannel.WofCompress,
                ChannelBadge = "不删文件·瘦身",
                ProofTemplate = "自动跳过高熵音视频/压缩包与已压缩文件，硬排除系统安全/杀软目录，0 文件删除",
                FuseTitle = "不删一兵一卒 · 免重装原地腾空间",
                FuseDetail = "专为无法搬家的 C:\\Program Files 大型软件设计，硬件级实时解压无感运行。",
                RelativeProbePaths = new string[]
                {
                    "Toolchains\\StaticSdkBin",
                    "AppData\\Local\\Programs",
                    "Program Files",
                    "Program Files (x86)"
                }
            });

            return list;
        }
    }
}
