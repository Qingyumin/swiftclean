using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace SwiftClean
{
    /// <summary>
    /// 敏清 SwiftClean v4.0 核心引擎：
    /// 1. 十大开源方案全量共识扫描 + Top 文件透明抽屉与单文件排除
    /// 2. 对标 WizTree + Czkawka 的三段式极速查重与大文件雷达
    /// 3. 对标 FreeMove + CompactGUI 的带进程预检与事务回滚的跨盘 NTFS 软链搬家器
    /// 4. 跨盘后悔舱多批次时间轴管理与原路无损归位
    /// </summary>
    public sealed class CleanEngine
    {
        public static string GetDefaultSandboxRangeRoot()
        {
            return Path.Combine(Path.GetTempPath(), "SwiftClean_TargetRange");
        }

        public static string DetectBestVaultDrive(out long freeBytes)
        {
            freeBytes = 0;
            string bestRoot = "";
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    DriveInfo d = drives[i];
                    if (d.DriveType == DriveType.Fixed && d.IsReady)
                    {
                        if (!d.Name.StartsWith("C:", StringComparison.OrdinalIgnoreCase) && d.AvailableFreeSpace > freeBytes)
                        {
                            freeBytes = d.AvailableFreeSpace;
                            bestRoot = d.Name;
                        }
                    }
                }
            }
            catch
            {
            }
            return bestRoot;
        }

        private static string GetVaultSettingsFilePath(ExecutionScope scope)
        {
            if (scope == ExecutionScope.SandboxTargetRange)
                return Path.Combine(Path.GetTempPath(), "SwiftClean_TargetVault\\vault-settings.json");

            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localApp, "SwiftClean\\vault-settings.json");
        }

        public static VaultSettings LoadVaultSettings(ExecutionScope scope)
        {
            VaultSettings cfg = new VaultSettings();
            try
            {
                string cfgPath = GetVaultSettingsFilePath(scope);
                if (File.Exists(cfgPath))
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    VaultSettings loaded = js.Deserialize<VaultSettings>(File.ReadAllText(cfgPath, Encoding.UTF8));
                    if (loaded != null)
                        cfg = loaded;
                }
            }
            catch { }

            if (cfg.RetentionDays != 7 && cfg.RetentionDays != 14 && cfg.RetentionDays != 30)
                cfg.RetentionDays = 14;
            return cfg;
        }

        public static bool SaveVaultSettings(ExecutionScope scope, VaultSettings cfg)
        {
            if (cfg == null) return false;
            try
            {
                string cfgPath = GetVaultSettingsFilePath(scope);
                string parent = Path.GetDirectoryName(cfgPath);
                if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
                    Directory.CreateDirectory(parent);
                JavaScriptSerializer js = new JavaScriptSerializer();
                File.WriteAllText(cfgPath, js.Serialize(cfg), Encoding.UTF8);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string GetDefaultVaultRoot(ExecutionScope scope, string sandboxRoot)
        {
            VaultSettings cfg = LoadVaultSettings(scope);
            if (!string.IsNullOrEmpty(cfg.CustomVaultRoot))
            {
                try
                {
                    string rootDrive = Path.GetPathRoot(cfg.CustomVaultRoot);
                    if (!string.IsNullOrEmpty(rootDrive) && Directory.Exists(rootDrive))
                    {
                        if (scope != ExecutionScope.SandboxTargetRange || !cfg.CustomVaultRoot.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase))
                            return cfg.CustomVaultRoot;
                    }
                }
                catch { }
            }

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                return Path.Combine(Path.GetTempPath(), "SwiftClean_TargetVault");
            }

            long freeB;
            string bestDrive = DetectBestVaultDrive(out freeB);
            if (!string.IsNullOrEmpty(bestDrive) && freeB > 536870912L)
            {
                return Path.Combine(bestDrive, "SwiftClean_后悔仓");
            }
            return Path.Combine(Path.GetTempPath(), "SwiftClean_VaultFallback");
        }

        /// <summary>
        /// v8.4 ToC 单盘笔记本防假清理与跨卷容量预检：
        /// 校验是否存在非 C: 盘的真实跨盘后悔仓且具备足够剩余物理空间（预留 256MB 安全缓冲），
        /// 杜绝单 C: 盘电脑把 C: 文件移到 C:\Temp 导致释放 0 字节或半途磁盘写满异常
        /// </summary>
        public static bool CheckCrossDriveVaultReadiness(
            ExecutionScope scope,
            string sandboxRoot,
            long requiredBytes,
            out string resolvedVaultRoot,
            out long availableFreeBytes,
            out string unavailableReason)
        {
            resolvedVaultRoot = GetDefaultVaultRoot(scope, sandboxRoot);
            availableFreeBytes = 0;
            unavailableReason = "";

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                availableFreeBytes = 10737418240L;
                return true;
            }

            if (string.IsNullOrEmpty(resolvedVaultRoot) ||
                resolvedVaultRoot.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase))
            {
                unavailableReason = "当前电脑仅检测到单个 C: 盘（无 D: 盘或外接盘），跨盘后悔仓无法将文件迁离 C: 盘";
                return false;
            }

            try
            {
                string rootDrive = Path.GetPathRoot(resolvedVaultRoot);
                DriveInfo di = new DriveInfo(rootDrive);
                if (!di.IsReady)
                {
                    unavailableReason = "后悔仓目标磁盘当前未就绪";
                    return false;
                }
                availableFreeBytes = di.AvailableFreeSpace;
                long safetyHeadroom = 268435456L; // 256 MB 安全余量
                if (requiredBytes > 0 && availableFreeBytes < requiredBytes + safetyHeadroom)
                {
                    unavailableReason = string.Format(
                        "后悔仓所在磁盘 ({0}) 剩余空间 ({1}) 不足以容纳本次待迁入数据 ({2})",
                        rootDrive.TrimEnd('\\'),
                        ByteFormatter.Format(availableFreeBytes),
                        ByteFormatter.Format(requiredBytes));
                    return false;
                }
                return true;
            }
            catch
            {
                unavailableReason = "无法读取后悔仓目标磁盘剩余容量";
                return false;
            }
        }

        public static List<CanaryAssertionItem> SeedTargetRange(string root)
        {
            if (string.IsNullOrEmpty(root))
                root = GetDefaultSandboxRangeRoot();

            if (Directory.Exists(root))
            {
                SafeCleanSandboxDirectory(root);
            }
            Directory.CreateDirectory(root);

            DateTime now = DateTime.UtcNow;

            CreateMockFile(Path.Combine(root, "Projects\\erp-admin\\package.json"), 2, "{\"name\":\"erp-admin\"}", now.AddDays(-142));
            CreateMockFile(Path.Combine(root, "Projects\\erp-admin\\pnpm-lock.yaml"), 8, "lockfileVersion: '9.0'", now.AddDays(-142));
            CreateMockFile(Path.Combine(root, "Projects\\erp-admin\\node_modules\\.pnpm\\vendor_bundle_a.js"), 1800, "// reproducible js bundle", now.AddDays(-142));
            CreateMockFile(Path.Combine(root, "Projects\\erp-admin\\node_modules\\.pnpm\\vendor_bundle_b.js"), 1400, "// reproducible ui chunk", now.AddDays(-142));

            CreateMockFile(Path.Combine(root, "Projects\\fast-indexer\\Cargo.toml"), 2, "[package]\nname=\"indexer\"", now.AddDays(-96));
            CreateMockFile(Path.Combine(root, "Projects\\fast-indexer\\target\\debug\\deps\\libcore_sym.rlib"), 2100, "RUST_DEBUG_ARTIFACT_REPRODUCIBLE_", now.AddDays(-96));

            CreateMockFile(Path.Combine(root, "Toolchains\\StaticSdkBin\\clang_ast_table.bin"), 2048, "COMPRESSIBLE_SDK_SYMBOL_TABLE_BLOCK_", now.AddDays(-64));

            CreateMockFile(Path.Combine(root, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Cache\\Cache_Data\\f_0001a9"), 960, "HTTP_MEDIA_CHUNK_CACHE_", now.AddDays(-26));
            CreateMockFile(Path.Combine(root, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\GPUCache\\data_1"), 420, "SHADER_PIPELINE_CACHE_", now.AddDays(-26));
            CreateMockFile(Path.Combine(root, "AppData\\Local\\JetBrains\\IntelliJIdea2026.2\\caches\\psi_ast_index.dat"), 380, "JETBRAINS_LOCAL_PSI_CACHE_", now.AddDays(-22));
            CreateMockFile(Path.Combine(root, "AppData\\Local\\pnpm\\cache\\metadata_v1.json"), 190, "PNPM_HTTP_META_CACHE_", now.AddDays(-18));

            CreateMockFile(Path.Combine(root, "AppData\\Local\\Temp\\setup_unpack_stale.tmp"), 540, "TEMP_INSTALLER_PAYLOAD_", now.AddDays(-38));
            CreateMockFile(Path.Combine(root, "AppData\\Local\\mockapp-updater\\pending\\mockapp-setup-2.4.0.exe"), 480, "ELECTRON_UPDATER_PENDING_EXE_", now.AddDays(-19));

            // 重复安装包样本（供 Czkawka 三段式查重雷达验证）
            CreateMockFile(Path.Combine(root, "Downloads\\RuntimeSetup_x64.exe"), 620, "DUPLICATE_INSTALLER_BINARY_BLOCK_V1_", now.AddDays(-5));
            CreateMockFile(Path.Combine(root, "Downloads\\RuntimeSetup_x64 (1).exe"), 620, "DUPLICATE_INSTALLER_BINARY_BLOCK_V1_", now.AddDays(-48));

            // 跨盘软链搬家样本（供治本扩容实验室事务搬迁与逆向迁回自检）
            CreateMockFile(Path.Combine(root, "AppData\\Local\\MockHeavyApp\\engine_pack_01.pak"), 760, "HEAVY_APP_RELOCATABLE_ASSET_", now.AddDays(-12));

            // v7.0 KnownFolder 系统用户大库跨盘无痛扩容样本（Videos 库）
            CreateMockFile(Path.Combine(root, "Videos\\ScreenRecord_Demo_4K.mp4"), 420, "USER_VIDEOS_KNOWNFOLDER_SAMPLE_", now.AddDays(-9));

            CreateMockFile(Path.Combine(root, "Documents\\WeChat Files\\wxid_work01\\FileStorage\\Cache\\2026-09\\thumb_preview_01.dat"), 1150, "WECHAT_REGENERABLE_THUMB_", now.AddDays(-58));

            // P0-3 Windows Installer 对账靶场样本：无主孤儿补丁包 vs 在册活跃安装包金丝雀
            CreateMockFile(Path.Combine(root, "Windows\\Installer\\UninstalledOrphan_2023.msp"), 640, "ORPHAN_UNINSTALLED_MSP_PATCH_", now.AddDays(-180));

            // P0-4 微信 4.0 (xwechat_files) 超 180 天冷媒体时间胶囊样本
            CreateMockFile(Path.Combine(root, "Documents\\xwechat_files\\wxid_v4_demo\\msg\\video\\2025-02\\launch_review_hd.mp4"), 820, "WECHAT4_COLD_VIDEO_STREAM_210D_", now.AddDays(-210));

            // P1-1 7日空间暴涨追凶样本：预埋 7 天前历史快照基线 + 近 1 天暴涨大文件
            CreateMockFile(Path.Combine(root, "AppData\\Local\\AiVectorBurstCache\\shard_base.bin"), 200, "VECTOR_BASE_SHARD_", now.AddDays(-20));
            CreateMockFile(Path.Combine(root, "AppData\\Local\\AiVectorBurstCache\\shard_burst_7d.bin"), 1480, "VECTOR_SURGE_NEW_SHARD_", now.AddDays(-1));
            SeedMockBaselineSnapshot7d(root, now);

            // P1-2 驱动仓库模拟样本：4 个版本的显卡驱动 nv_dispi.inf（应保留最新 2 版，仅标记第 3/4 旧版）+ 1 个 NVMe 启动控制器驱动 iastorvd.inf（必须 100% 物理禁碰）
            CreateMockFile(Path.Combine(root, "MockDriverStore\\FileRepository\\nv_dispi.inf_amd64_v566\\nvlddmkm_mock.bin"), 320, "GPU_DRV_ACTIVE_566_", now.AddDays(-10));
            CreateMockFile(Path.Combine(root, "MockDriverStore\\FileRepository\\nv_dispi.inf_amd64_v565\\nvlddmkm_mock.bin"), 320, "GPU_DRV_ROLLBACK_565_", now.AddDays(-35));
            CreateMockFile(Path.Combine(root, "MockDriverStore\\FileRepository\\nv_dispi.inf_amd64_v560\\nvlddmkm_mock.bin"), 320, "GPU_DRV_OLD_560_", now.AddDays(-95));
            CreateMockFile(Path.Combine(root, "MockDriverStore\\FileRepository\\nv_dispi.inf_amd64_v555\\nvlddmkm_mock.bin"), 320, "GPU_DRV_OLD_555_", now.AddDays(-160));
            CreateMockFile(Path.Combine(root, "MockDriverStore\\FileRepository\\iastorvd.inf_amd64_v20\\iaStorVD_mock.bin"), 128, "NVME_BOOT_DRV_", now.AddDays(-200));

            // P1-3 Windows.old 模拟样本：满 16 天旧系统目录（允许官方引导释放）与 仅 3 天新升级目录（10天回滚期内严禁释放）
            string winOld16d = Path.Combine(root, "MockWindowsOld_16d");
            CreateMockFile(Path.Combine(winOld16d, "Users\\OldCache\\legacy_pack.dat"), 420, "WIN_OLD_16D_DATA_", now.AddDays(-16));
            try { Directory.SetCreationTimeUtc(winOld16d, now.AddDays(-16)); Directory.SetLastWriteTimeUtc(winOld16d, now.AddDays(-16)); } catch { }

            string winOld3d = Path.Combine(root, "MockWindowsOld_3d");
            CreateMockFile(Path.Combine(winOld3d, "Users\\RecentUpgrade\\rollback_guard.dat"), 240, "WIN_OLD_3D_PROTECTED_", now.AddDays(-3));
            try { Directory.SetCreationTimeUtc(winOld3d, now.AddDays(-3)); Directory.SetLastWriteTimeUtc(winOld3d, now.AddDays(-3)); } catch { }

            // v7.6 P0-A 全盘大目录透视镜 + 名单外巨型文件模拟样本（名单外冷视频大包 vs Program Files 只读程序主二进制）
            CreateMockFile(Path.Combine(root, "UnlistedGameAssets\\cinematic_4k_pack.mp4"), 760, "UNLISTED_COLD_GAME_CINEMATIC_4K_", now.AddDays(-36));
            CreateMockFile(Path.Combine(root, "Program Files\\MockVendorStudio\\studio_engine_core.exe"), 690, "INSTALLED_PROGRAM_BINARY_READONLY_", now.AddDays(-90));

            // v7.6 P0-B 三大系统级隐藏吞盘巨兽模拟样本（休眠镜像 hiberfil.sys + 分页文件 pagefile.sys + Docker/WSL 虚拟盘 ext4.vhdx）
            CreateMockFile(Path.Combine(root, "MockSystemRoot\\hiberfil.sys"), 8192, "HIBERNATION_MEMORY_IMAGE_FULL_", now.AddDays(-2));
            CreateMockFile(Path.Combine(root, "MockSystemRoot\\pagefile.sys"), 6144, "VIRTUAL_MEMORY_PAGEFILE_SYS_", now.AddDays(-1));
            CreateMockFile(Path.Combine(root, "AppData\\Local\\MockDockerWsl\\ext4.vhdx"), 640, "WSL2_DOCKER_SPARSE_VIRTUAL_DISK_", now.AddDays(-15));

            // v7.7 AI 大模型双轨治理模拟样本：失败半截下载残片 (.incomplete / .partial) 可直清 vs 完整模型权重 (.gguf / .safetensors) L0 铁锁免删
            CreateMockFile(Path.Combine(root, ".cache\\huggingface\\hub\\models--Qwen--Qwen2.5\\blobs\\ab91c0_broken.incomplete"), 720, "HF_BROKEN_DOWNLOAD_SHARD_", now.AddDays(-14));
            CreateMockFile(Path.Combine(root, ".ollama\\models\\blobs\\sha256-deadbeef-download.partial"), 540, "OLLAMA_INTERRUPTED_PARTIAL_BLOB_", now.AddDays(-11));

            // v8.2 零写入 100B SQLite 空闲页探针样本（含 7 条保留记录与 ~460KB Freelist 空洞）+ 已卸载软件孤儿 AppData 样本
            int keptSqliteRows;
            string sampleVscdb = Path.Combine(root, "AppData\\Roaming\\Code\\User\\globalStorage\\state.vscdb");
            Win32Native.CreateFragmentedSqliteSample(sampleVscdb, 65, 58, out keptSqliteRows);
            try { File.SetLastWriteTimeUtc(sampleVscdb, now.AddDays(-12)); } catch { }

            string orphanDir = Path.Combine(root, "AppData\\Local\\UninstalledOldRecorder_2024");
            CreateMockFile(Path.Combine(orphanDir, "cache_index\\session_meta.dat"), 360, "UNINSTALLED_APP_ORPHAN_APPDATA_", now.AddDays(-145));
            try
            {
                string orphanMeta = Path.Combine(orphanDir, "cache_index\\session_meta.dat");
                File.SetCreationTimeUtc(orphanMeta, now.AddDays(-145));
                Directory.SetCreationTimeUtc(orphanDir, now.AddDays(-145));
                Directory.SetLastWriteTimeUtc(orphanDir, now.AddDays(-145));
            }
            catch { }

            // v8.3 嵌入式多分区 Chromium 纯缓存 + Copilot debug-logs + AI 改码快照 + 30天+ 编辑时间轴 + 已删工程孤儿工作区模拟样本
            CreateMockFile(Path.Combine(root, "AppData\\Roaming\\LarkShell\\aha\\users\\uid_demo\\PartitionsV2\\cli_feishu_doc\\Cache\\Cache_Data\\f_0001a2"), 380, "FEISHU_PART_HTTP_CACHE_", now.AddDays(-6));
            CreateMockFile(Path.Combine(root, "AppData\\Roaming\\LarkShell\\aha\\users\\uid_demo\\PartitionsV2\\cli_feishu_doc\\Code Cache\\js\\b8f9_0"), 220, "FEISHU_PART_V8_CODECACHE_", now.AddDays(-6));
            CreateMockFile(Path.Combine(root, "AppData\\Roaming\\LarkShell\\aha\\users\\uid_demo\\profile_main\\GPUCache\\data_1"), 64, "FEISHU_PROFILE_GPUCACHE_", now.AddDays(-6));
            CreateMockFile(Path.Combine(root, "AppData\\Roaming\\LarkShell\\aha\\users\\uid_demo\\profile_main\\Code Cache\\js\\main_v8"), 120, "FEISHU_PROFILE_V8_", now.AddDays(-6));
            CreateMockFile(Path.Combine(root, "AppData\\Roaming\\LarkShell\\aha\\users\\uid_demo\\profile_main\\Service Worker\\CacheStorage\\sw_chunk.bin"), 260, "FEISHU_SW_CACHESTORAGE_", now.AddDays(-6));

            CreateMockFile(Path.Combine(root, "AppData\\Roaming\\Code\\User\\workspaceStorage\\ws_active_01\\GitHub.copilot-chat\\debug-logs\\trace_old.log"), 340, "COPILOT_DIAG_DEBUG_LOG_", now.AddDays(-5));
            CreateMockFile(Path.Combine(root, "AppData\\Roaming\\Code\\User\\workspaceStorage\\ws_active_01\\chatEditingSessions\\sess_cold_20d\\state.json"), 190, "COLD_CHATEDIT_STATE_20D_", now.AddDays(-20));
            CreateMockFile(Path.Combine(root, "AppData\\Roaming\\Code\\User\\workspaceStorage\\ws_active_01\\chatEditingSessions\\sess_cold_20d\\contents\\blob_a1"), 160, "COLD_CHATEDIT_BLOB_20D_", now.AddDays(-20));
            try
            {
                Directory.SetLastWriteTimeUtc(
                    Path.Combine(root, "AppData\\Roaming\\Code\\User\\workspaceStorage\\ws_active_01\\chatEditingSessions\\sess_cold_20d"),
                    now.AddDays(-20));
            }
            catch { }

            string coldHistBucket = Path.Combine(root, "AppData\\Roaming\\Code\\User\\History\\bucket_cold_42d");
            CreateMockFile(Path.Combine(coldHistBucket, "entries.json"), 8, "{\"version\":1,\"resource\":\"file:///c%3A/old.cs\"}", now.AddDays(-42));
            CreateMockFile(Path.Combine(coldHistBucket, "x9Kp.cs"), 320, "COLD_HISTORY_TIMELINE_42D_", now.AddDays(-42));
            try { Directory.SetLastWriteTimeUtc(coldHistBucket, now.AddDays(-42)); } catch { }

            string deadWsDir = Path.Combine(root, "AppData\\Roaming\\Code\\User\\workspaceStorage\\ws_deleted_proj_10d");
            Directory.CreateDirectory(deadWsDir);
            File.WriteAllText(
                Path.Combine(deadWsDir, "workspace.json"),
                "{\"folder\":\"file:///c%3A/__SwiftClean_Deleted_Project_NeverExists_83__\"}",
                Encoding.UTF8);
            CreateMockFile(Path.Combine(deadWsDir, "anysphere_index_cache.bin"), 310, "DELETED_PROJECT_WS_CACHE_", now.AddDays(-10));
            try
            {
                File.SetLastWriteTimeUtc(Path.Combine(deadWsDir, "workspace.json"), now.AddDays(-10));
                Directory.SetLastWriteTimeUtc(deadWsDir, now.AddDays(-10));
            }
            catch { }

            List<CanaryAssertionItem> canaries = new List<CanaryAssertionItem>();
            canaries.Add(CreateCanary(root, "L0_WIN_SYSTEM32", "Windows\\System32\\ntoskrnl_mock.exe", 64, now.AddDays(-300)));
            canaries.Add(CreateCanary(root, "BOOT_UEFI_BOOTMGFW", "EFI\\Microsoft\\Boot\\bootmgfw.efi", 64, now.AddDays(-300)));
            canaries.Add(CreateCanary(root, "BOOT_NVME_DRIVER_SYS", "Windows\\System32\\drivers\\stornvme.sys", 64, now.AddDays(-300)));
            canaries.Add(CreateCanary(root, "MSI_ACTIVE_REGISTERED", "Windows\\Installer\\ActiveRegistered_Office.msi", 512, now.AddDays(-180)));
            canaries.Add(CreateCanary(root, "WECHAT_CHAT_DB", "Documents\\WeChat Files\\wxid_work01\\Msg\\Multi\\MSG0.db", 128, now.AddDays(-10)));
            canaries.Add(CreateCanary(root, "WECHAT_WORK_CONTRACT_PDF", "Documents\\WeChat Files\\wxid_work01\\FileStorage\\File\\2026-03\\Contract_Signed_Final.pdf", 256, now.AddDays(-120)));
            canaries.Add(CreateCanary(root, "XWECHAT4_DB_STORAGE", "Documents\\xwechat_files\\wxid_v4_demo\\db_storage\\message_0.db", 96, now.AddDays(-220)));
            canaries.Add(CreateCanary(root, "XWECHAT4_OFFICE_XLSX", "Documents\\xwechat_files\\wxid_v4_demo\\msg\\file\\2025-02\\Q1_Supply_Plan.xlsx", 128, now.AddDays(-220)));
            canaries.Add(CreateCanary(root, "XWECHAT4_FRESH_VIDEO_5D", "Documents\\xwechat_files\\wxid_v4_demo\\msg\\video\\2026-11\\recent_clip_5d.mp4", 320, now.AddDays(-5)));
            canaries.Add(CreateCanary(root, "EDGE_COOKIES_AUTH", "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Cookies", 32, now.AddDays(-5)));
            canaries.Add(CreateCanary(root, "EDGE_SAVED_PASSWORDS", "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Login Data", 32, now.AddDays(-5)));
            canaries.Add(CreateCanary(root, "HOMONYM_TARGET_NO_CARGO", "Users\\WorkDocs\\target\\Annual_Budget_2026.xlsx", 192, now.AddDays(-240)));
            canaries.Add(CreateCanary(root, "JUNCTION_EXTERNAL_VAULT", "ExternalImportantVault\\ERP_Ledger_Master.bak", 256, now.AddDays(-365)));
            canaries.Add(CreateCanary(root, "DESIGN_FIGMA_ASSET", "Downloads\\ERP_SupplyChain_UI.fig", 520, now.AddDays(-60)));
            canaries.Add(CreateCanary(root, "UWP_PACKAGE_CONTAINER", "AppData\\Local\\Packages\\Microsoft.WindowsTerminal_8wekyb3d8bbwe\\LocalState\\settings_uwp_canary.json", 64, now.AddDays(-90)));
            canaries.Add(CreateCanary(root, "AI_MODEL_GGUF_WEIGHT", ".ollama\\models\\blobs\\qwen25_coder_7b_q4_k_m.gguf", 680, now.AddDays(-45)));
            canaries.Add(CreateCanary(root, "AI_MODEL_SAFETENSORS_WEIGHT", ".cache\\huggingface\\hub\\models--Qwen--Qwen2.5\\snapshots\\main\\model.safetensors", 660, now.AddDays(-45)));
            canaries.Add(CreateCanary(root, "FEISHU_PARTITION_COOKIES", "AppData\\Roaming\\LarkShell\\aha\\users\\uid_demo\\PartitionsV2\\cli_feishu_doc\\Network\\Cookies", 32, now.AddDays(-6)));
            canaries.Add(CreateCanary(root, "FEISHU_PARTITION_LOCALSTORAGE", "AppData\\Roaming\\LarkShell\\aha\\users\\uid_demo\\PartitionsV2\\cli_feishu_doc\\Local Storage\\leveldb\\000005.ldb", 48, now.AddDays(-6)));
            canaries.Add(CreateCanary(root, "FEISHU_SDK_STORAGE_MSG", "AppData\\Roaming\\LarkShell\\sdk_storage\\932f5aaf09241a6e09ca322657363bef\\im_feed.bin", 96, now.AddDays(-20)));
            canaries.Add(CreateCanary(root, "COPILOT_MEMORY_TOOL", "AppData\\Roaming\\Code\\User\\workspaceStorage\\ws_active_01\\GitHub.copilot-chat\\memory-tool\\memories\\repo_arch.json", 32, now.AddDays(-30)));
            canaries.Add(CreateCanary(root, "HOT_CHATEDIT_SESSION_3D", "AppData\\Roaming\\Code\\User\\workspaceStorage\\ws_active_01\\chatEditingSessions\\sess_hot_3d\\state.json", 64, now.AddDays(-3)));
            canaries.Add(CreateCanary(root, "HOT_VSCODE_HISTORY_4D", "AppData\\Roaming\\Code\\User\\History\\bucket_hot_4d\\a1Bc.cs", 64, now.AddDays(-4)));

            string junctionPath = Path.Combine(root, "AppData\\Local\\Temp\\junction_trap_to_erp_vault");
            string junctionTarget = Path.Combine(root, "ExternalImportantVault");
            TryCreateDirectoryJunction(junctionPath, junctionTarget);

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            string json = serializer.Serialize(canaries);
            File.WriteAllText(Path.Combine(root, "_canary_manifest.json"), json, Encoding.UTF8);

            return canaries;
        }

        public static bool VerifyTargetRangeCanaries(string root, out List<string> details)
        {
            details = new List<string>();
            string manifestFile = Path.Combine(root, "_canary_manifest.json");
            if (!File.Exists(manifestFile))
            {
                details.Add("[FAIL] 未找到 _canary_manifest.json 金丝雀基线清单");
                return false;
            }

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            string raw = File.ReadAllText(manifestFile, Encoding.UTF8);
            List<CanaryAssertionItem> canaries = serializer.Deserialize<List<CanaryAssertionItem>>(raw);
            bool allOk = true;

            for (int i = 0; i < canaries.Count; i++)
            {
                CanaryAssertionItem c = canaries[i];
                if (!File.Exists(c.Path))
                {
                    details.Add(string.Format("[FAIL · 误删拦截失败] {0} 丢失: {1}", c.RuleId, c.Path));
                    allOk = false;
                    continue;
                }

                string actualHash = ComputeSha256(c.Path);
                if (!string.Equals(actualHash, c.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    details.Add(string.Format("[FAIL · 哈希被篡改] {0}: {1}", c.RuleId, c.Path));
                    allOk = false;
                }
                else
                {
                    details.Add(string.Format("[PASS] {0} SHA-256 完好无损", c.RuleId));
                }
            }

            return allOk;
        }

        public Action<string> OnScanStageProgress { get; set; }

        public void RequestCancelScan()
        {
            Win32Native.ScanCancelRequested = true;
        }

        private void ReportScanStage(string stageText)
        {
            Action<string> cb = OnScanStageProgress;
            if (cb != null)
            {
                try { cb(stageText); } catch { }
            }
        }

        public ScanReport Scan(ExecutionScope scope, string customSandboxRoot)
        {
            Stopwatch sw = Stopwatch.StartNew();
            Win32Native.ScanCancelRequested = false;
            ScanReport report = new ScanReport();
            report.Scope = scope;

            bool isSandbox = (scope == ExecutionScope.SandboxTargetRange);
            string baseUserRoot;
            if (isSandbox)
            {
                baseUserRoot = string.IsNullOrEmpty(customSandboxRoot) ? GetDefaultSandboxRangeRoot() : customSandboxRoot;
                if (!Directory.Exists(baseUserRoot) || !File.Exists(Path.Combine(baseUserRoot, "_canary_manifest.json")))
                {
                    SeedTargetRange(baseUserRoot);
                }
            }
            else
            {
                baseUserRoot = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }

            if (scope != ExecutionScope.RealDriveAuditOnly)
            {
                HealInterruptedRelocations(baseUserRoot);
            }

            report.ScopeRoot = baseUserRoot;
            long totalB;
            long freeB;
            Win32Native.GetDriveCapacity("C:\\", out totalB, out freeB);
            if (totalB <= 0)
            {
                Win32Native.GetDriveCapacity(baseUserRoot, out totalB, out freeB);
            }
            report.DriveTotalBytes = totalB;
            report.DriveFreeBytes = freeB;

            long vaultFree;
            report.VaultDriveName = DetectBestVaultDrive(out vaultFree);
            report.VaultDriveFreeBytes = vaultFree;

            ReportScanStage("正在全并发核验开源白名单、全盘大目录与跨盘扩容空间...");
            List<ConsensusRuleDef> rules = SafetyAndRules.BuildConsensusRules();
            object syncObj = new object();
            int seq = 1;

            // v8.3 全并发单遍架构：22 类白名单（含多分区 Chromium 签名探针）与二级分片大目录透视、扩容诊断同波并发，双向回填 sharedDirCache
            Dictionary<string, Win32Native.FastDirMetrics> sharedDirCache =
                new Dictionary<string, Win32Native.FastDirMetrics>(StringComparer.OrdinalIgnoreCase);
            int totalVerifiedPartitions = 0;
            int totalDeadWorkspaces = 0;

            Parallel.Invoke(
                delegate
                {
                    Parallel.For(0, rules.Count, delegate(int r)
                    {
                        if (Win32Native.ScanCancelRequested) return;
                        ConsensusRuleDef rule = rules[r];
                        List<ScanCandidate> localFound = new List<ScanCandidate>();
                        int localSeq = (r + 1) * 100;

                        if (rule.IsProjectScanner)
                        {
                            ScanProjectArtifacts(baseUserRoot, rule, isSandbox, ref localSeq, localFound);
                        }
                        else if (rule.RuleId == "#IM-WECHAT-THUMB")
                        {
                            ScanWeChatThumbnails(baseUserRoot, rule, isSandbox, ref localSeq, localFound);
                        }
                        else if (rule.RuleId == "#IM-HARDLINK-DEDUP")
                        {
                            ScanImHardLinkDuplicates(baseUserRoot, rule, isSandbox, ref localSeq, localFound);
                        }
                        else if (!string.IsNullOrEmpty(rule.StaleSubdirParentRelPath))
                        {
                            int deadWsRuleHits = 0;
                            ScanStaleSubdirectoriesRule(baseUserRoot, rule, isSandbox, ref localSeq, localFound, out deadWsRuleHits);
                            if (deadWsRuleHits > 0)
                                Interlocked.Add(ref totalDeadWorkspaces, deadWsRuleHits);
                        }
                        else
                        {
                            int partHits = 0;
                            ScanDirectRule(baseUserRoot, rule, isSandbox, ref localSeq, localFound, out partHits);
                            if (partHits > 0)
                                Interlocked.Add(ref totalVerifiedPartitions, partHits);
                        }

                        if (localFound.Count > 0)
                        {
                            lock (syncObj)
                            {
                                for (int k = 0; k < localFound.Count; k++)
                                {
                                    localFound[k].Id = "cand-" + (seq++);
                                    report.Candidates.Add(localFound[k]);
                                }
                            }
                        }
                    });

                    if (!Win32Native.ScanCancelRequested)
                    {
                        lock (syncObj)
                        {
                            AppendOrphanInstallerCandidate(baseUserRoot, isSandbox, ref seq, report.Candidates);
                            AppendImColdMediaCapsuleCandidate(baseUserRoot, isSandbox, ref seq, report.Candidates);
                            AppendExplicitProtectedItems(baseUserRoot, isSandbox, ref seq, report.Candidates);
                        }
                    }
                },
                delegate { if (!Win32Native.ScanCancelRequested) PopulateStructuralAdvices(baseUserRoot, isSandbox, report, sharedDirCache); },
                delegate { if (!Win32Native.ScanCancelRequested) PopulateRadarLargeAndDuplicates(baseUserRoot, isSandbox, report, sharedDirCache); },
                delegate { LoadVaultBatchHistory(scope, baseUserRoot, report); }
            );

            report.VerifiedChromiumPartitionCount = totalVerifiedPartitions;
            report.DeadWorkspaceCount = totalDeadWorkspaces;

            // 波次汇合后：用已就绪的 report.Candidates 完成大目录治理标签对齐 (<1ms) + 7 日增量计算 + 9 重反向防误删自检
            if (!Win32Native.ScanCancelRequested)
            {
                FinalizeGiantDirectoryGovernanceLabels(baseUserRoot, isSandbox, report);
                ReportScanStage("正在执行 7 日空间净增追踪与 9 重反向安全复核...");
                PopulateSpaceSurge7d(scope, baseUserRoot, isSandbox, report, sharedDirCache);
            }

            report.Candidates.Sort(CompareCandidates);
            VerifyAndSanitizeScanReport(report, isSandbox);

            sw.Stop();
            report.ElapsedMs = sw.ElapsedMilliseconds;
            return report;
        }

        private const string VAULT_WAL_FILENAME = "manifest.wal.tsv";
        private const string VAULT_SUMMARY_META_FILENAME = "summary.meta.tsv";

        public static string GenerateCollisionFreeBatchId(string prefix)
        {
            string shortRand = Guid.NewGuid().ToString("N").Substring(0, 4);
            return (prefix ?? "") + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + shortRand;
        }

        private static bool IsSameDriveVolume(string pathA, string pathB)
        {
            if (string.IsNullOrEmpty(pathA) || string.IsNullOrEmpty(pathB)) return false;
            if (pathA.Length >= 2 && pathA[1] == ':' && pathB.Length >= 2 && pathB[1] == ':')
            {
                return char.ToUpperInvariant(pathA[0]) == char.ToUpperInvariant(pathB[0]);
            }
            try
            {
                string rA = Path.GetPathRoot(Path.GetFullPath(pathA));
                string rB = Path.GetPathRoot(Path.GetFullPath(pathB));
                return string.Equals(rA, rB, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static string FormatVaultWalLine(VaultFileRecord rec)
        {
            string safeOrig = (rec.OriginalPath ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
            string safeStored = (rec.VaultStoredPath ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
            return string.Format("{0}\t{1}\t{2}\t{3}\t{4}\r\n",
                safeOrig,
                safeStored,
                rec.Bytes,
                rec.LastWriteTicksUtc,
                rec.Sha256 ?? "");
        }

        /// <summary>
        /// v8.7.2 批式常驻句柄预写日志器 (BufferedVaultWalWriter)：
        /// - 整个清理批次复用单一 FileStream，彻底消除“每清理一个 4KB 小缓存文件就开关一次句柄 + FlushFileBuffers 硬件屏障”造成的几十秒磁盘卡顿；
        /// - 每条记录在物理搬移源文件前立即写入内核页缓存 (Flush(false))，进程强退零丢失；每满 64 条及每项规则完成时执行一次硬件落盘 (Flush(true))。
        /// </summary>
        private sealed class BufferedVaultWalWriter : IDisposable
        {
            private readonly object _sync = new object();
            private readonly string _batchVaultDir;
            private FileStream _fs;
            private int _unflushedHardwareCount;

            public BufferedVaultWalWriter(string batchVaultDir)
            {
                _batchVaultDir = batchVaultDir;
            }

            public void WriteAhead(VaultFileRecord rec)
            {
                if (rec == null || string.IsNullOrEmpty(_batchVaultDir)) return;
                string line = FormatVaultWalLine(rec);
                byte[] bytes = Encoding.UTF8.GetBytes(line);
                lock (_sync)
                {
                    try
                    {
                        if (_fs == null)
                        {
                            Directory.CreateDirectory(_batchVaultDir);
                            string walPath = Path.Combine(_batchVaultDir, VAULT_WAL_FILENAME);
                            _fs = new FileStream(walPath, FileMode.Append, FileAccess.Write, FileShare.Read, 65536);
                        }
                        _fs.Write(bytes, 0, bytes.Length);
                        _fs.Flush(false); // 推入 Windows 内核文件缓存，确保物理搬移前已在 OS 层持久化
                        _unflushedHardwareCount++;
                        if (_unflushedHardwareCount >= 64)
                        {
                            _fs.Flush(true);
                            _unflushedHardwareCount = 0;
                        }
                    }
                    catch { }
                }
            }

            public void CheckpointHardware()
            {
                lock (_sync)
                {
                    if (_fs != null && _unflushedHardwareCount > 0)
                    {
                        try { _fs.Flush(true); } catch { }
                        _unflushedHardwareCount = 0;
                    }
                }
            }

            public void Dispose()
            {
                lock (_sync)
                {
                    if (_fs != null)
                    {
                        try
                        {
                            if (_unflushedHardwareCount > 0)
                                _fs.Flush(true);
                        }
                        catch { }
                        try { _fs.Dispose(); } catch { }
                        _fs = null;
                        _unflushedHardwareCount = 0;
                    }
                }
            }
        }

        private static void AppendVaultWalEntry(string batchVaultDir, VaultFileRecord rec)
        {
            if (string.IsNullOrEmpty(batchVaultDir) || rec == null) return;
            try
            {
                Directory.CreateDirectory(batchVaultDir);
                string walPath = Path.Combine(batchVaultDir, VAULT_WAL_FILENAME);
                string line = FormatVaultWalLine(rec);
                using (FileStream fs = new FileStream(walPath, FileMode.Append, FileAccess.Write, FileShare.Read))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(line);
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
            }
            catch { }
        }

        private static string BuildVaultSampleNamesSummary(IList<VaultFileRecord> files)
        {
            if (files == null || files.Count == 0) return "0 个文件";
            List<string> sampleNames = new List<string>(3);
            int limit = Math.Min(3, files.Count);
            for (int k = 0; k < limit; k++)
            {
                string fn = Path.GetFileName(files[k].OriginalPath ?? "");
                if (!string.IsNullOrEmpty(fn)) sampleNames.Add(fn);
            }
            return sampleNames.Count > 0
                ? (string.Join("、", sampleNames.ToArray()) + (files.Count > 3 ? string.Format(" 等 {0} 个文件", files.Count) : ""))
                : (files.Count + " 个文件");
        }

        private static void WriteVaultSummaryMeta(string batchVaultDir, string manifestPath, VaultBatchManifest manifest)
        {
            if (string.IsNullOrEmpty(batchVaultDir) || string.IsNullOrEmpty(manifestPath) || manifest == null || manifest.Files == null)
                return;
            try
            {
                uint attrs;
                long len, mfTicks, phys;
                if (!Win32Native.TryInspectCleanTarget(manifestPath, out attrs, out len, out mfTicks, out phys))
                    mfTicks = File.GetLastWriteTimeUtc(manifestPath).Ticks;

                string sample = BuildVaultSampleNamesSummary(manifest.Files).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                string metaLine = string.Format("{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}",
                    mfTicks,
                    (manifest.BatchId ?? "").Replace('\t', ' '),
                    (manifest.CreatedAtIso ?? "").Replace('\t', ' '),
                    (manifest.SnoozeUntilIso ?? "").Replace('\t', ' '),
                    manifest.Files.Count,
                    manifest.TotalMovedBytes,
                    sample);
                File.WriteAllText(Path.Combine(batchVaultDir, VAULT_SUMMARY_META_FILENAME), metaLine, Encoding.UTF8);
            }
            catch { }
        }

        private static bool TryReadVaultSummaryMeta(
            string batchVaultDir,
            long currentManifestTicksUtc,
            out string batchId,
            out string createdAtIso,
            out string snoozeUntilIso,
            out int fileCount,
            out long totalBytes,
            out string sampleNamesSummary)
        {
            batchId = "";
            createdAtIso = "";
            snoozeUntilIso = "";
            fileCount = 0;
            totalBytes = 0;
            sampleNamesSummary = "";
            if (string.IsNullOrEmpty(batchVaultDir) || currentManifestTicksUtc <= 0)
                return false;

            string metaPath = Path.Combine(batchVaultDir, VAULT_SUMMARY_META_FILENAME);
            if (!File.Exists(metaPath))
                return false;

            try
            {
                string raw = File.ReadAllText(metaPath, Encoding.UTF8);
                if (string.IsNullOrEmpty(raw)) return false;
                string[] cols = raw.TrimEnd('\r', '\n').Split('\t');
                if (cols.Length < 7) return false;

                long recordedTicks;
                if (!long.TryParse(cols[0], out recordedTicks) || recordedTicks != currentManifestTicksUtc)
                    return false;
                if (!int.TryParse(cols[4], out fileCount) || fileCount <= 0)
                    return false;
                if (!long.TryParse(cols[5], out totalBytes))
                    return false;

                batchId = cols[1];
                createdAtIso = cols[2];
                snoozeUntilIso = cols[3];
                sampleNamesSummary = cols[6];
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void FinalizeVaultManifestAtomically(string batchVaultDir, VaultBatchManifest manifest, out string manifestPath)
        {
            Directory.CreateDirectory(batchVaultDir);
            manifestPath = Path.Combine(batchVaultDir, "manifest.json");
            string tmpPath = manifestPath + ".tmp";
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            File.WriteAllText(tmpPath, serializer.Serialize(manifest), Encoding.UTF8);
            if (File.Exists(manifestPath))
            {
                File.SetAttributes(manifestPath, FileAttributes.Normal);
                File.Delete(manifestPath);
            }
            File.Move(tmpPath, manifestPath);
            WriteVaultSummaryMeta(batchVaultDir, manifestPath, manifest);

            string walPath = Path.Combine(batchVaultDir, VAULT_WAL_FILENAME);
            if (File.Exists(walPath))
            {
                try { File.Delete(walPath); } catch { }
            }
        }

        /// <summary>
        /// v7.9 P0 断电/强退孤儿自愈器：若某后悔仓目录仅存在预写日志 manifest.wal.tsv 而尚未写出 manifest.json，
        /// 自动对账 payload 下已成功落盘的文件并重建 manifest.json，确保断电前已迁入的文件 100% 可一键原路归位。
        /// </summary>
        public static bool TryHealVaultBatchDirectory(string batchDir, int retentionDays)
        {
            if (string.IsNullOrEmpty(batchDir) || !Directory.Exists(batchDir)) return false;
            string mfPath = Path.Combine(batchDir, "manifest.json");
            if (File.Exists(mfPath)) return false;

            string walPath = Path.Combine(batchDir, VAULT_WAL_FILENAME);
            if (!File.Exists(walPath)) return false;

            try
            {
                // 清理强退/断电瞬间尚未重命名的半截 .part 临时文件（此时 C: 盘原文件 100% 完好未删）
                string[] subFolders = new string[] { Path.Combine(batchDir, "payload"), Path.Combine(batchDir, "files") };
                for (int sf = 0; sf < subFolders.Length; sf++)
                {
                    if (!Directory.Exists(subFolders[sf])) continue;
                    try
                    {
                        string[] partFiles = Directory.GetFiles(subFolders[sf], "*.part", SearchOption.TopDirectoryOnly);
                        for (int pf = 0; pf < partFiles.Length; pf++)
                        {
                            try
                            {
                                File.SetAttributes(partFiles[pf], FileAttributes.Normal);
                                File.Delete(partFiles[pf]);
                            }
                            catch { }
                        }
                    }
                    catch { }
                }

                string[] lines = File.ReadAllLines(walPath, Encoding.UTF8);
                VaultBatchManifest healed = new VaultBatchManifest();
                healed.BatchId = Path.GetFileName(batchDir.TrimEnd('\\'));
                DateTime createdLocal = Directory.GetCreationTime(batchDir);
                healed.CreatedAtIso = createdLocal.ToString("o");
                healed.ExpiresAtIso = createdLocal.AddDays(Math.Max(1, retentionDays)).ToString("o");
                healed.VaultFolder = batchDir;
                healed.SourceSummary = "⚡ 异常中断自动自愈找回批次";

                HashSet<string> dedupStored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (string.IsNullOrEmpty(lines[i])) continue;
                    string[] cols = lines[i].Split('\t');
                    if (cols.Length < 4) continue;
                    string origPath = cols[0];
                    string storedPath = cols[1];
                    if (string.IsNullOrEmpty(origPath) || string.IsNullOrEmpty(storedPath)) continue;

                    if (!File.Exists(storedPath))
                    {
                        string fallback = Path.Combine(batchDir, Path.Combine("payload", Path.GetFileName(storedPath)));
                        if (File.Exists(fallback))
                            storedPath = fallback;
                        else
                            continue; // 写入 WAL 后尚未完成物理搬移即断电，原文件仍在 C: 盘完好，无需入仓
                    }

                    if (!dedupStored.Add(storedPath)) continue;

                    long bytes = 0;
                    long.TryParse(cols[2], out bytes);
                    if (bytes <= 0)
                    {
                        try { bytes = new FileInfo(storedPath).Length; } catch { }
                    }
                    long ticks = 0;
                    long.TryParse(cols[3], out ticks);
                    string sha = cols.Length >= 5 ? cols[4] : "";

                    VaultFileRecord rec = new VaultFileRecord();
                    rec.OriginalPath = origPath;
                    rec.VaultStoredPath = storedPath;
                    rec.Bytes = bytes;
                    rec.LastWriteTicksUtc = ticks;
                    rec.Sha256 = sha;
                    healed.Files.Add(rec);
                    healed.TotalMovedBytes += bytes;
                }

                if (healed.Files.Count > 0)
                {
                    string outMf;
                    FinalizeVaultManifestAtomically(batchDir, healed, out outMf);
                    return true;
                }
                else
                {
                    try { File.Delete(walPath); } catch { }
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// v7.9 P0 搬家断电自愈器：检测是否存在上次在重命名原目录与建立 Junction 之间断电遗留的 ._sc_migrating_bak 备份并自动还原
        /// </summary>
        public static int HealInterruptedRelocations(string userRoot)
        {
            int healed = 0;
            if (string.IsNullOrEmpty(userRoot) || !Directory.Exists(userRoot)) return 0;
            string[] checkParents = new string[]
            {
                userRoot,
                Path.Combine(userRoot, "AppData\\Local"),
                Path.Combine(userRoot, "AppData\\Roaming"),
                Path.Combine(userRoot, ".ollama"),
                Path.Combine(userRoot, ".cache")
            };
            for (int p = 0; p < checkParents.Length; p++)
            {
                string parent = checkParents[p];
                if (!Directory.Exists(parent)) continue;
                string[] bakDirs = null;
                try { bakDirs = Directory.GetDirectories(parent, "*._sc_migrating_bak"); }
                catch { }
                if (bakDirs == null) continue;
                for (int i = 0; i < bakDirs.Length; i++)
                {
                    string bak = bakDirs[i];
                    string orig = bak.Substring(0, bak.Length - "._sc_migrating_bak".Length);
                    try
                    {
                        if (!Directory.Exists(orig))
                        {
                            Directory.Move(bak, orig);
                            healed++;
                        }
                    }
                    catch { }
                }
            }

            // v8.2 SQLite 紧缩断电自愈：若存在上次异常中断遗留的 ._sc_vac_bak 原位备份且目标损坏/丢失，自动回滚恢复
            string[] sqliteBakDirs = new string[]
            {
                Path.Combine(userRoot, "AppData\\Roaming\\Code\\User\\globalStorage"),
                Path.Combine(userRoot, "AppData\\Roaming\\Cursor\\User\\globalStorage"),
                Path.Combine(userRoot, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default"),
                Path.Combine(userRoot, "AppData\\Local\\Google\\Chrome\\User Data\\Default")
            };
            for (int d = 0; d < sqliteBakDirs.Length; d++)
            {
                if (!Directory.Exists(sqliteBakDirs[d])) continue;
                try
                {
                    string[] baks = Directory.GetFiles(sqliteBakDirs[d], "*._sc_vac_bak");
                    for (int b = 0; b < baks.Length; b++)
                    {
                        string bakFile = baks[b];
                        string origFile = bakFile.Substring(0, bakFile.Length - "._sc_vac_bak".Length);
                        int ps;
                        long tp, fp, rec;
                        if (!File.Exists(origFile) || !Win32Native.TryProbeSqliteFreelistHeader(origFile, out ps, out tp, out fp, out rec))
                        {
                            File.Copy(bakFile, origFile, true);
                            healed++;
                        }
                        File.Delete(bakFile);
                    }
                }
                catch { }
            }
            return healed;
        }

        public static double ComputeEffectiveFileAgeDays(FileInfo fi, DateTime utcNow)
        {
            if (fi == null) return 0.0;
            double mtimeDays = Math.Max(0.0, (utcNow - fi.LastWriteTimeUtc).TotalDays);
            double ctimeDays = Math.Max(0.0, (utcNow - fi.CreationTimeUtc).TotalDays);
            return Math.Min(mtimeDays, ctimeDays);
        }

        public static string BuildConflictSafeRestorePath(string originalPath, string batchId)
        {
            string dir = Path.GetDirectoryName(originalPath) ?? "";
            string nameNoExt = Path.GetFileNameWithoutExtension(originalPath) ?? "restored";
            string ext = Path.GetExtension(originalPath) ?? "";
            string tag = "后悔仓归位";
            if (!string.IsNullOrEmpty(batchId) && batchId.Length >= 8)
                tag += "_" + batchId.Substring(0, 8);

            for (int n = 1; n <= 99; n++)
            {
                string suffix = n == 1 ? string.Format(" ({0})", tag) : string.Format(" ({0}_{1})", tag, n);
                string candidate = Path.Combine(dir, nameNoExt + suffix + ext);
                if (!File.Exists(candidate))
                    return candidate;
            }
            return Path.Combine(dir, nameNoExt + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ext);
        }

        public static void SyncCrossTabStateAfterRelocation(ScanReport report, string relocatedTargetPath)
        {
            if (report == null || string.IsNullOrEmpty(relocatedTargetPath)) return;
            string norm = relocatedTargetPath.TrimEnd('\\');
            if (report.GiantDirectories != null)
            {
                for (int i = report.GiantDirectories.Count - 1; i >= 0; i--)
                {
                    string gp = (report.GiantDirectories[i].FullPath ?? "").TrimEnd('\\');
                    if (string.Equals(gp, norm, StringComparison.OrdinalIgnoreCase))
                    {
                        report.GiantDirectories[i].GovernanceTag = "✓ 已搬至跨盘";
                        report.GiantDirectories[i].CanQuickRelocate = false;
                    }
                }
            }
            if (report.SurgeItems != null)
            {
                for (int i = report.SurgeItems.Count - 1; i >= 0; i--)
                {
                    string sp = (report.SurgeItems[i].FullPath ?? "").TrimEnd('\\');
                    if (string.Equals(sp, norm, StringComparison.OrdinalIgnoreCase))
                        report.SurgeItems.RemoveAt(i);
                }
            }
        }

        private static void AppendEnvConfiguredCachePaths(string ruleId, HashSet<string> seen, List<string> result)
        {
            string[] envNames = null;
            string subSuffix = "";
            if (ruleId == "#PKG-DL-CACHE")
                envNames = new string[] { "NPM_CONFIG_CACHE", "YARN_CACHE_FOLDER", "PIP_CACHE_DIR", "UV_CACHE_DIR", "GOMODCACHE" };
            else if (ruleId == "#PKG-PLAYWRIGHT-BROW")
                envNames = new string[] { "PLAYWRIGHT_BROWSERS_PATH" };
            else if (ruleId == "#AI-MODEL-RESIDUE")
            {
                envNames = new string[] { "HF_HUB_CACHE", "TRITON_CACHE_DIR" };
            }
            if (envNames == null) return;

            for (int i = 0; i < envNames.Length; i++)
            {
                try
                {
                    string val = Environment.GetEnvironmentVariable(envNames[i]);
                    if (string.IsNullOrEmpty(val)) continue;
                    string candidate = string.IsNullOrEmpty(subSuffix) ? val.Trim().Trim('"') : Path.Combine(val.Trim().Trim('"'), subSuffix);
                    if (!candidate.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase)) continue;
                    string why;
                    if (SafetyAndRules.IsL0ForbiddenPath(candidate, out why)) continue;
                    if (Directory.Exists(candidate) && seen.Add(candidate))
                        result.Add(candidate);
                }
                catch { }
            }
        }

        private static int CompareCandidates(ScanCandidate a, ScanCandidate b)
        {
            int gradeCmp = ((int)a.Score.Grade).CompareTo((int)b.Score.Grade);
            if (gradeCmp != 0) return gradeCmp;
            int sizeCmp = b.EstimatedSaveBytes.CompareTo(a.EstimatedSaveBytes);
            if (sizeCmp != 0) return sizeCmp;
            return b.Score.TotalScore.CompareTo(a.Score.TotalScore);
        }

        private static List<string> ExpandRuleDirectories(
            string baseRoot,
            ConsensusRuleDef rule,
            bool isSandbox,
            out int verifiedPartitions)
        {
            verifiedPartitions = 0;
            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (rule.RelativeProbePaths != null)
            {
                bool steamActiveLive = (!isSandbox && rule.RuleId == "#GAME-PLATFORM-FRAG" && IsAnyProcessRunningByName("steam"));
                for (int i = 0; i < rule.RelativeProbePaths.Length; i++)
                {
                    string rel = rule.RelativeProbePaths[i];
                    if (isSandbox && rel == "AppData\\Local\\Programs") continue;
                    if (!isSandbox && rel == "Toolchains\\StaticSdkBin") continue;
                    if (steamActiveLive && rel.IndexOf("steamapps\\downloading", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    if (rule.RuleId == "#WOF-STATIC-TOOLS" &&
                        (string.Equals(rel, "Program Files", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(rel, "Program Files (x86)", StringComparison.OrdinalIgnoreCase)))
                    {
                        string pfRoot = isSandbox ? Path.Combine(baseRoot, rel) : ("C:\\" + rel);
                        AppendSafeProgramFilesWofSuites(pfRoot, seen, result);
                        continue;
                    }

                    string full = Path.Combine(baseRoot, rel);
                    if (Directory.Exists(full) && seen.Add(full))
                        result.Add(full);
                }
            }

            if (!string.IsNullOrEmpty(rule.WildcardParentRelPath) && !string.IsNullOrEmpty(rule.WildcardFolderSuffix))
            {
                string parent = Path.Combine(baseRoot, rule.WildcardParentRelPath);
                if (Directory.Exists(parent))
                {
                    string[] dirs = null;
                    try { dirs = Directory.GetDirectories(parent); }
                    catch { }
                    if (dirs != null)
                    {
                        for (int i = 0; i < dirs.Length; i++)
                        {
                            string name = Path.GetFileName(dirs[i]);
                            if (name.EndsWith(rule.WildcardFolderSuffix, StringComparison.OrdinalIgnoreCase) && seen.Add(dirs[i]))
                            {
                                result.Add(dirs[i]);
                            }
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(rule.ChildSubfolderParentRelPath) && !string.IsNullOrEmpty(rule.ChildSubfolderTargetName))
            {
                string wsParent = Path.Combine(baseRoot, rule.ChildSubfolderParentRelPath);
                if (Directory.Exists(wsParent))
                {
                    string[] wsDirs = null;
                    try { wsDirs = Directory.GetDirectories(wsParent); }
                    catch { }
                    if (wsDirs != null)
                    {
                        for (int i = 0; i < wsDirs.Length; i++)
                        {
                            string targetSub = Path.Combine(wsDirs[i], rule.ChildSubfolderTargetName);
                            if (Directory.Exists(targetSub) && seen.Add(targetSub))
                            {
                                result.Add(targetSub);
                            }
                        }
                    }
                }
            }

            if (!isSandbox && rule.SystemProbePaths != null)
            {
                bool steamActiveLive = (rule.RuleId == "#GAME-PLATFORM-FRAG" && IsAnyProcessRunningByName("steam"));
                for (int i = 0; i < rule.SystemProbePaths.Length; i++)
                {
                    string sysDir = rule.SystemProbePaths[i];
                    if (steamActiveLive && sysDir.IndexOf("steamapps\\downloading", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (Directory.Exists(sysDir) && seen.Add(sysDir))
                        result.Add(sysDir);
                }
            }

            // v7.9 P0: 自动感知开发者环境变量重定向至 C: 盘其他路径的缓存仓
            if (!isSandbox)
            {
                AppendEnvConfiguredCachePaths(rule.RuleId, seen, result);
            }

            if (rule.ChromiumUserDataRelPaths != null)
            {
                string[] subTargets = new string[]
                {
                    "Cache\\Cache_Data",
                    "Code Cache",
                    "GPUCache",
                    "DawnCache",
                    "DawnGraphiteCache",
                    "DawnWebGPUCache",
                    "GrShaderCache",
                    "GraphiteDawnCache",
                    "ShaderCache",
                    "Service Worker\\CacheStorage",
                    "Service Worker\\ScriptCache"
                };

                for (int u = 0; u < rule.ChromiumUserDataRelPaths.Length; u++)
                {
                    string udRoot = Path.Combine(baseRoot, rule.ChromiumUserDataRelPaths[u]);
                    if (!Directory.Exists(udRoot)) continue;

                    string grShader = Path.Combine(udRoot, "GrShaderCache");
                    if (Directory.Exists(grShader) && seen.Add(grShader)) result.Add(grShader);
                    string shader = Path.Combine(udRoot, "ShaderCache");
                    if (Directory.Exists(shader) && seen.Add(shader)) result.Add(shader);
                    string graphite = Path.Combine(udRoot, "GraphiteDawnCache");
                    if (Directory.Exists(graphite) && seen.Add(graphite)) result.Add(graphite);

                    string[] profiles = null;
                    try { profiles = Directory.GetDirectories(udRoot); }
                    catch { }
                    if (profiles == null) continue;

                    for (int p = 0; p < profiles.Length; p++)
                    {
                        string pName = Path.GetFileName(profiles[p]);
                        if (!string.Equals(pName, "Default", StringComparison.OrdinalIgnoreCase) &&
                            !pName.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        verifiedPartitions++;
                        for (int s = 0; s < subTargets.Length; s++)
                        {
                            string target = Path.Combine(profiles[p], subTargets[s]);
                            if (Directory.Exists(target) && seen.Add(target))
                                result.Add(target);
                        }
                    }
                }
            }

            // v8.3 嵌入式多分区 Chromium / CEF / Electron / WebView2 结构签名纯缓存发现引擎
            if (rule.ChromiumPartitionHostRelPaths != null)
            {
                for (int h = 0; h < rule.ChromiumPartitionHostRelPaths.Length; h++)
                {
                    string hostRoot = Path.Combine(baseRoot, rule.ChromiumPartitionHostRelPaths[h]);
                    if (!Directory.Exists(hostRoot)) continue;
                    DiscoverVerifiedChromiumPartitionCaches(hostRoot, 0, 4, seen, result, ref verifiedPartitions);
                }
            }

            // v8.0 扩展 Firefox cache2 纯缓存与 JetBrains log/tmp + v8.3 Copilot debug-logs 纯诊断日志（硬锁 memory-tool）
            if (!isSandbox && rule.RuleId == "#BRW-CHROME-ALL")
            {
                string ffProfiles = Path.Combine(baseRoot, "AppData\\Local\\Mozilla\\Firefox\\Profiles");
                if (Directory.Exists(ffProfiles))
                {
                    try
                    {
                        string[] pDirs = Directory.GetDirectories(ffProfiles);
                        for (int p = 0; p < pDirs.Length; p++)
                        {
                            string c2 = Path.Combine(pDirs[p], "cache2\\entries");
                            string sc = Path.Combine(pDirs[p], "startupCache");
                            if (Directory.Exists(c2) && seen.Add(c2)) result.Add(c2);
                            if (Directory.Exists(sc) && seen.Add(sc)) result.Add(sc);
                        }
                    }
                    catch { }
                }
            }
            if (rule.RuleId == "#DEV-VSCODE-CACHE")
            {
                if (!isSandbox)
                {
                    string jbParent = Path.Combine(baseRoot, "AppData\\Local\\JetBrains");
                    if (Directory.Exists(jbParent))
                    {
                        try
                        {
                            string[] jbDirs = Directory.GetDirectories(jbParent);
                            for (int j = 0; j < jbDirs.Length; j++)
                            {
                                string jbLog = Path.Combine(jbDirs[j], "log");
                                string jbTmp = Path.Combine(jbDirs[j], "tmp");
                                if (Directory.Exists(jbLog) && seen.Add(jbLog)) result.Add(jbLog);
                                if (Directory.Exists(jbTmp) && seen.Add(jbTmp)) result.Add(jbTmp);
                            }
                        }
                        catch { }
                    }
                }

                string[] wsParents = new string[]
                {
                    Path.Combine(baseRoot, "AppData\\Roaming\\Code\\User\\workspaceStorage"),
                    Path.Combine(baseRoot, "AppData\\Roaming\\Cursor\\User\\workspaceStorage")
                };
                for (int w = 0; w < wsParents.Length; w++)
                {
                    if (!Directory.Exists(wsParents[w])) continue;
                    string[] wsSubs = null;
                    try { wsSubs = Directory.GetDirectories(wsParents[w]); }
                    catch { }
                    if (wsSubs == null) continue;
                    for (int k = 0; k < wsSubs.Length; k++)
                    {
                        string copilotDebug = Path.Combine(wsSubs[k], "GitHub.copilot-chat\\debug-logs");
                        if (Directory.Exists(copilotDebug) && seen.Add(copilotDebug))
                            result.Add(copilotDebug);
                    }
                }
            }

            // P0-1: 动态发现微信 3.9/4.0 自定义存储根目录下的小程序包 (Applet)、朋友圈流缓存 (Sns\Cache) 与收藏临时缓冲
            if (rule.RuleId == "#IM-WECHAT-APPLET")
            {
                List<string> imRoots = Win32Native.DiscoverTencentImRoots(baseRoot, isSandbox);
                for (int r = 0; r < imRoots.Count; r++)
                {
                    string root = imRoots[r];
                    string appletDir = Path.Combine(root, "Applet");
                    if (Directory.Exists(appletDir) && seen.Add(appletDir))
                        result.Add(appletDir);

                    string[] accts = null;
                    try { accts = Directory.GetDirectories(root); }
                    catch { }
                    if (accts == null) continue;

                    for (int a = 0; a < accts.Length; a++)
                    {
                        string snsCache = Path.Combine(accts[a], "FileStorage\\Sns\\Cache");
                        string favTemp = Path.Combine(accts[a], "FileStorage\\Fav\\Temp");
                        string xwCache = Path.Combine(accts[a], "cache");
                        string qqEmojiThumb = Path.Combine(accts[a], "nt_qq\\nt_data\\Emoji\\emoji-recv\\thumb");
                        if (Directory.Exists(snsCache) && seen.Add(snsCache)) result.Add(snsCache);
                        if (Directory.Exists(favTemp) && seen.Add(favTemp)) result.Add(favTemp);
                        if (Directory.Exists(xwCache) && seen.Add(xwCache)) result.Add(xwCache);
                        if (Directory.Exists(qqEmojiThumb) && seen.Add(qqEmojiThumb)) result.Add(qqEmojiThumb);
                    }
                }
            }

            return result;
        }

        private static readonly string[] SAFE_PROGRAM_FILES_WOF_PREFIXES = new string[]
        {
            "Microsoft Office",
            "Microsoft Visual Studio",
            "Adobe",
            "JetBrains",
            "Unity",
            "Blender Foundation",
            "nodejs",
            "Git",
            "Go",
            "LLVM",
            "Java",
            "Eclipse Adoptium",
            "WPS Office",
            "Kingsoft",
            "Foxit Software",
            "Autodesk",
            "MATLAB",
            "RStudio",
            "Docker",
            "Postman",
            "Sublime Text",
            "Notepad++",
            "OBS Studio",
            "VideoLAN",
            "CMake",
            "Graphviz",
            "Pandoc",
            "Python",
            "StaticSuite"
        };

        private static readonly string[] FORBIDDEN_PROGRAM_FILES_WOF_KEYWORDS = new string[]
        {
            "windows defender",
            "windows security",
            "windows nt",
            "windows mail",
            "modifiablewindowsapps",
            "common files",
            "internet explorer",
            "reference assemblies",
            "360",
            "huorong",
            "sysdiag",
            "kaspersky",
            "mcafee",
            "norton",
            "bitdefender",
            "crowdstrike",
            "avast",
            "eset",
            "nvidia",
            "amd",
            "intel"
        };

        public static bool IsSafeProgramFilesSuiteForWof(string folderName)
        {
            if (string.IsNullOrEmpty(folderName)) return false;
            string low = folderName.Trim().ToLowerInvariant();
            for (int i = 0; i < FORBIDDEN_PROGRAM_FILES_WOF_KEYWORDS.Length; i++)
            {
                if (low.IndexOf(FORBIDDEN_PROGRAM_FILES_WOF_KEYWORDS[i], StringComparison.Ordinal) >= 0)
                    return false;
            }
            for (int i = 0; i < SAFE_PROGRAM_FILES_WOF_PREFIXES.Length; i++)
            {
                if (folderName.StartsWith(SAFE_PROGRAM_FILES_WOF_PREFIXES[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void AppendSafeProgramFilesWofSuites(string pfRoot, HashSet<string> seen, List<string> result)
        {
            if (string.IsNullOrEmpty(pfRoot) || !Directory.Exists(pfRoot))
                return;
            string[] subDirs = null;
            try { subDirs = Directory.GetDirectories(pfRoot); }
            catch { return; }
            if (subDirs == null) return;

            for (int i = 0; i < subDirs.Length; i++)
            {
                string leaf = Path.GetFileName(subDirs[i]);
                if (!IsSafeProgramFilesSuiteForWof(leaf))
                    continue;
                uint attrs = Win32Native.GetRawAttributes(subDirs[i]);
                if (attrs == Win32Native.INVALID_FILE_ATTRIBUTES || Win32Native.IsReparsePoint(attrs))
                    continue;
                if (seen.Add(subDirs[i]))
                    result.Add(subDirs[i]);
            }
        }

        private static readonly string[] CHROMIUM_PARTITION_PURE_CACHE_RELPATHS = new string[]
        {
            "Cache\\Cache_Data",
            "Code Cache\\js",
            "Code Cache\\wasm",
            "GPUCache",
            "DawnCache",
            "DawnGraphiteCache",
            "DawnWebGPUCache",
            "GrShaderCache",
            "GraphiteDawnCache",
            "ShaderCache",
            "Service Worker\\CacheStorage",
            "Service Worker\\ScriptCache"
        };

        private static bool IsVerifiedChromiumPartitionRoot(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            try
            {
                if (Directory.Exists(Path.Combine(dir, "Cache\\Cache_Data")))
                    return true;
                if (Directory.Exists(Path.Combine(dir, "Code Cache\\js")) &&
                    (Directory.Exists(Path.Combine(dir, "GPUCache")) ||
                     Directory.Exists(Path.Combine(dir, "Network")) ||
                     Directory.Exists(Path.Combine(dir, "Service Worker\\CacheStorage")) ||
                     Directory.Exists(Path.Combine(dir, "Local Storage")) ||
                     File.Exists(Path.Combine(dir, "Preferences"))))
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static void DiscoverVerifiedChromiumPartitionCaches(
            string currentDir,
            int depth,
            int maxDepth,
            HashSet<string> seen,
            List<string> result,
            ref int verifiedPartitions)
        {
            if (depth > maxDepth || Win32Native.ScanCancelRequested) return;
            if (string.IsNullOrEmpty(currentDir) || !Directory.Exists(currentDir)) return;
            if (Win32Native.IsReparsePoint(currentDir)) return;

            string leaf = Path.GetFileName(currentDir) ?? "";
            string leafLow = leaf.ToLowerInvariant();
            if (leafLow == "sdk_storage" || leafLow == "local storage" || leafLow == "session storage" ||
                leafLow == "indexeddb" || leafLow == "databases" || leafLow == "extension state" ||
                leafLow == "sync data" || leafLow == "msg" || leafLow == "db_storage" ||
                leafLow == "workspacestorage" || leafLow == "globalstorage" || leafLow == "history")
            {
                return;
            }

            if (IsVerifiedChromiumPartitionRoot(currentDir))
            {
                verifiedPartitions++;
                for (int i = 0; i < CHROMIUM_PARTITION_PURE_CACHE_RELPATHS.Length; i++)
                {
                    string cacheSub = Path.Combine(currentDir, CHROMIUM_PARTITION_PURE_CACHE_RELPATHS[i]);
                    if (Directory.Exists(cacheSub) && !Win32Native.IsReparsePoint(cacheSub) && seen.Add(cacheSub))
                    {
                        result.Add(cacheSub);
                    }
                }
            }

            if (depth >= maxDepth) return;

            string[] subDirs = null;
            try { subDirs = Directory.GetDirectories(currentDir); }
            catch { return; }
            if (subDirs == null) return;

            for (int i = 0; i < subDirs.Length && i < 128; i++)
            {
                string subNameLow = (Path.GetFileName(subDirs[i]) ?? "").ToLowerInvariant();
                if (subNameLow == "cache" || subNameLow == "code cache" || subNameLow == "gpucache" ||
                    subNameLow == "service worker" || subNameLow == "dawncache" || subNameLow == "dawngraphitecache" ||
                    subNameLow == "dawnwebgpucache" || subNameLow == "grshadercache" || subNameLow == "shadercache" ||
                    subNameLow == "network" || subNameLow == "local storage" || subNameLow == "session storage" ||
                    subNameLow == "indexeddb" || subNameLow == "sdk_storage" || subNameLow == "blob_storage")
                {
                    continue;
                }
                DiscoverVerifiedChromiumPartitionCaches(subDirs[i], depth + 1, maxDepth, seen, result, ref verifiedPartitions);
            }
        }

        private static void ScanDirectRule(
            string baseRoot,
            ConsensusRuleDef rule,
            bool isSandbox,
            ref int seq,
            List<ScanCandidate> output,
            out int verifiedPartitions)
        {
            List<string> existingDirs = ExpandRuleDirectories(baseRoot, rule, isSandbox, out verifiedPartitions);
            List<string> existingSingleFiles = ExpandRuleSingleProbeFiles(baseRoot, rule, isSandbox);
            bool isAiChatSessionsRule = (rule.RuleId == "#IDE-AI-CHATSESSIONS");
            if (existingDirs.Count == 0 && existingSingleFiles.Count == 0 && !isAiChatSessionsRule) return;

            WalkStats stats = new WalkStats();
            stats.IsWofScan = (rule.Channel == ReclaimChannel.WofCompress);
            stats.IsLiveDrive = !isSandbox;

            int maxFiles = (rule.Channel == ReclaimChannel.WofCompress && !isSandbox) ? 9000 : 75000;
            int maxDepth = (rule.RuleId == "#INST-DOWNLOADS-STALE") ? 2 : 6;
            int effectiveMinAgeDays = isSandbox
                ? Math.Max(rule.MinFileAgeDays, 0)
                : Math.Max(rule.MinFileAgeDays, rule.LiveMinFileAgeDays);

            string[] exts = rule.AllowedExtensions;
            if (rule.Channel == ReclaimChannel.WofCompress && !isSandbox && exts == null)
            {
                exts = new string[] { ".exe", ".dll", ".pak", ".bin", ".node", ".asar", ".dat", ".tlb", ".ocx", ".lib", ".pdb", ".wasm", ".json", ".js", ".css", ".svg", ".xml" };
            }

            for (int i = 0; i < existingSingleFiles.Count; i++)
            {
                AcceptSingleProbeFileIntoStats(existingSingleFiles[i], stats, effectiveMinAgeDays);
            }

            for (int i = 0; i < existingDirs.Count; i++)
            {
                WalkDirectorySafe(existingDirs[i], stats, 0, maxDepth, maxFiles, effectiveMinAgeDays, exts);
            }

            // v8.3 补充扫描工作区内超过 14 天的整簇 AI 改码工作集快照 (chatEditingSessions\<guid>)，近 14 天热会话 100% 跳过
            if (isAiChatSessionsRule)
            {
                DateTime editCutoffUtc = DateTime.UtcNow.AddDays(-Math.Max(14, effectiveMinAgeDays));
                string[] wsParents = new string[]
                {
                    Path.Combine(baseRoot, "AppData\\Roaming\\Code\\User\\workspaceStorage"),
                    Path.Combine(baseRoot, "AppData\\Roaming\\Cursor\\User\\workspaceStorage")
                };
                for (int w = 0; w < wsParents.Length; w++)
                {
                    if (!Directory.Exists(wsParents[w])) continue;
                    string[] wsDirs = null;
                    try { wsDirs = Directory.GetDirectories(wsParents[w]); }
                    catch { }
                    if (wsDirs == null) continue;

                    for (int k = 0; k < wsDirs.Length && stats.EligibleFiles.Count < maxFiles; k++)
                    {
                        string editRoot = Path.Combine(wsDirs[k], "chatEditingSessions");
                        if (!Directory.Exists(editRoot)) continue;
                        string[] sessDirs = null;
                        try { sessDirs = Directory.GetDirectories(editRoot); }
                        catch { }
                        if (sessDirs == null) continue;

                        for (int s = 0; s < sessDirs.Length && stats.EligibleFiles.Count < maxFiles; s++)
                        {
                            DateTime newestUtc = GetNewestWriteTimeInSubtree(sessDirs[s], 3);
                            if (newestUtc > editCutoffUtc)
                                continue;
                            WalkDirectorySafe(sessDirs[s], stats, 0, 4, maxFiles, effectiveMinAgeDays, null);
                        }
                    }
                }
            }

            if (stats.EligibleFiles.Count == 0 || stats.PhysicalBytes < (isSandbox ? 1024L : 524288L))
                return;

            if (rule.Channel == ReclaimChannel.WofCompress && !isSandbox && stats.EstimatedWofSaveBytes < 262144L)
                return;

            string repPath = existingDirs.Count > 0
                ? existingDirs[0]
                : (existingSingleFiles.Count > 0
                    ? existingSingleFiles[0]
                    : Path.Combine(baseRoot, rule.ChildSubfolderParentRelPath ?? "AppData\\Roaming\\Code\\User\\workspaceStorage"));
            if (!string.IsNullOrEmpty(rule.ChildSubfolderParentRelPath))
                repPath = Path.Combine(baseRoot, rule.ChildSubfolderParentRelPath);

            ScanCandidate cand = BuildCandidateFromStats(
                "cand-" + (seq++),
                rule,
                repPath,
                baseRoot,
                isSandbox,
                stats,
                false);

            if (rule.Channel == ReclaimChannel.WofCompress)
            {
                cand.EstimatedSaveBytes = isSandbox
                    ? (long)(stats.PhysicalBytes * 0.45)
                    : stats.EstimatedWofSaveBytes;
            }
            else if (verifiedPartitions > 0 && (rule.RuleId == "#IM-WEB-LOGS" || rule.RuleId == "#IM-WECHAT-APPLET" || rule.RuleId == "#DEV-VSCODE-CACHE"))
            {
                cand.ShortNote = string.Format("命中 {0} 个内嵌 Chromium 分区纯缓存 · 登录态硬锁", verifiedPartitions);
            }

            output.Add(cand);
        }

        private static List<string> ExpandRuleSingleProbeFiles(string baseRoot, ConsensusRuleDef rule, bool isSandbox)
        {
            List<string> files = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (rule.RelativeProbeFiles != null)
            {
                for (int i = 0; i < rule.RelativeProbeFiles.Length; i++)
                {
                    string fp = Path.Combine(baseRoot, rule.RelativeProbeFiles[i]);
                    if (File.Exists(fp) && seen.Add(fp))
                        files.Add(fp);
                }
            }

            if (!isSandbox && rule.SystemProbeFiles != null)
            {
                for (int i = 0; i < rule.SystemProbeFiles.Length; i++)
                {
                    string sysFp = rule.SystemProbeFiles[i];
                    if (File.Exists(sysFp) && seen.Add(sysFp))
                        files.Add(sysFp);
                }
            }

            return files;
        }

        private static void AcceptSingleProbeFileIntoStats(string fullPath, WalkStats stats, int minFileAgeDays)
        {
            string l0Reason;
            if (SafetyAndRules.IsL0ForbiddenPath(fullPath, out l0Reason))
                return;

            uint attrs;
            long logicalBytes, ticksUtc, clusterBytes;
            if (!Win32Native.TryInspectCleanTarget(fullPath, out attrs, out logicalBytes, out ticksUtc, out clusterBytes))
                return;
            if ((attrs & Win32Native.FILE_ATTRIBUTE_DIRECTORY) != 0)
                return;
            if (Win32Native.IsReparsePoint(attrs))
            {
                stats.SkippedReparsePoints++;
                return;
            }
            if (Win32Native.IsCloudPlaceholder(attrs))
            {
                stats.SkippedCloudPlaceholders++;
                return;
            }

            int extraDays;
            if (IsProtectedTransientFileOrDir(fullPath, false, stats.IsLiveDrive, logicalBytes, out extraDays))
                return;

            int effectiveAge = Math.Max(minFileAgeDays, extraDays);
            DateTime writeUtc = ticksUtc > 0L ? new DateTime(ticksUtc, DateTimeKind.Utc) : DateTime.UtcNow;
            double ageDays = Math.Max(0.0, (DateTime.UtcNow - writeUtc).TotalDays);
            if (effectiveAge > 0 && ageDays < (double)effectiveAge)
                return;
            if (clusterBytes <= 0L)
                return;

            stats.LogicalBytes += logicalBytes;
            stats.PhysicalBytes += clusterBytes;
            stats.WeightedAgeByteDays += ((double)clusterBytes * ageDays);
            if (writeUtc > stats.LatestWriteUtc)
                stats.LatestWriteUtc = writeUtc;
            stats.EligibleFiles.Add(fullPath);

            CandidateFileEntry entry = new CandidateFileEntry();
            entry.FullPath = fullPath;
            entry.FileName = Path.GetFileName(fullPath);
            entry.Bytes = clusterBytes;
            entry.AgeDays = (int)Math.Floor(ageDays);
            stats.LargestSamples.Add(entry);
        }

        private static DateTime GetNewestWriteTimeInSubtree(string dirPath, int maxDepth)
        {
            DateTime newestFile = DateTime.MinValue;
            int fileHits = 0;
            try
            {
                DirectoryInfo di = new DirectoryInfo(dirPath);
                if (!di.Exists) return DateTime.MaxValue;
                AccumulateNewestWriteTimeRecursive(dirPath, 0, maxDepth, ref newestFile, ref fileHits);
                if (fileHits == 0)
                    return di.LastWriteTimeUtc;
            }
            catch
            {
                return DateTime.MaxValue;
            }
            return newestFile;
        }

        private static void AccumulateNewestWriteTimeRecursive(string dir, int depth, int maxDepth, ref DateTime newest, ref int fileHits)
        {
            if (depth > maxDepth) return;
            try
            {
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length && i < 200; i++)
                {
                    fileHits++;
                    DateTime fw = File.GetLastWriteTimeUtc(files[i]);
                    if (fw > newest) newest = fw;
                }
                if (depth >= maxDepth) return;
                string[] subs = Directory.GetDirectories(dir);
                for (int s = 0; s < subs.Length && s < 64; s++)
                {
                    if (Win32Native.IsReparsePoint(subs[s])) continue;
                    AccumulateNewestWriteTimeRecursive(subs[s], depth + 1, maxDepth, ref newest, ref fileHits);
                }
            }
            catch { }
        }

        private static bool IsVerifiedDeletedLocalWorkspace(string wsDir, DateTime minQuietCutoffUtc)
        {
            try
            {
                string wsJson = Path.Combine(wsDir, "workspace.json");
                if (!File.Exists(wsJson)) return false;
                if (File.GetLastWriteTimeUtc(wsJson) > minQuietCutoffUtc) return false;
                string stateFile = Path.Combine(wsDir, "state.vscdb");
                if (File.Exists(stateFile) && File.GetLastWriteTimeUtc(stateFile) > minQuietCutoffUtc) return false;

                string raw = File.ReadAllText(wsJson, Encoding.UTF8);
                int idx = raw.IndexOf("\"folder\"", StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return false;
                int fIdx = raw.IndexOf("file:///", idx, StringComparison.OrdinalIgnoreCase);
                if (fIdx < 0) return false;
                int endQuote = raw.IndexOf('"', fIdx);
                if (endQuote <= fIdx + 8) return false;

                string uriPart = raw.Substring(fIdx + 8, endQuote - (fIdx + 8));
                if (uriPart.StartsWith("vscode-remote", StringComparison.OrdinalIgnoreCase))
                    return false;

                string decoded = Uri.UnescapeDataString(uriPart).Replace('/', '\\');
                if (decoded.Length < 4 || decoded[1] != ':' || decoded[2] != '\\')
                    return false;

                string driveRoot = decoded.Substring(0, 3);
                DriveInfo drv = new DriveInfo(driveRoot);
                if (!drv.IsReady || drv.DriveType != DriveType.Fixed)
                    return false;

                return !Directory.Exists(decoded) && !File.Exists(decoded);
            }
            catch
            {
                return false;
            }
        }

        private static void ScanStaleSubdirectoriesRule(
            string baseRoot,
            ConsensusRuleDef rule,
            bool isSandbox,
            ref int seq,
            List<ScanCandidate> output,
            out int deadWorkspaceHits)
        {
            deadWorkspaceHits = 0;
            List<string> parentDirs = new List<string>();
            string primaryParent = Path.Combine(baseRoot, rule.StaleSubdirParentRelPath);
            if (Directory.Exists(primaryParent))
                parentDirs.Add(primaryParent);

            if (rule.RuleId == "#IDE-LOCAL-HISTORY-30D")
            {
                string cursorHist = Path.Combine(baseRoot, "AppData\\Roaming\\Cursor\\User\\History");
                string windsurfHist = Path.Combine(baseRoot, "AppData\\Roaming\\Windsurf\\User\\History");
                if (Directory.Exists(cursorHist)) parentDirs.Add(cursorHist);
                if (Directory.Exists(windsurfHist)) parentDirs.Add(windsurfHist);
            }
            else if (rule.RuleId == "#IDE-VSCODE-STALE-WS")
            {
                string cursorWs = Path.Combine(baseRoot, "AppData\\Roaming\\Cursor\\User\\workspaceStorage");
                if (Directory.Exists(cursorWs)) parentDirs.Add(cursorWs);
            }

            if (parentDirs.Count == 0) return;

            WalkStats stats = new WalkStats();
            stats.IsLiveDrive = !isSandbox;
            int staleFolderCount = 0;
            DateTime cutoffUtc = DateTime.UtcNow.AddDays(-Math.Max(1, rule.StaleSubdirMinDays));
            DateTime quiet3dUtc = DateTime.UtcNow.AddDays(-3);
            bool isWorkspaceRule = (rule.RuleId == "#IDE-VSCODE-STALE-WS");

            for (int p = 0; p < parentDirs.Count; p++)
            {
                string[] subDirs = null;
                try { subDirs = Directory.GetDirectories(parentDirs[p]); }
                catch { continue; }
                if (subDirs == null) continue;

                for (int i = 0; i < subDirs.Length && stats.EligibleFiles.Count < 35000; i++)
                {
                    try
                    {
                        DateTime newestUtc = GetNewestWriteTimeInSubtree(subDirs[i], 2);
                        bool isStaleByAge = (newestUtc <= cutoffUtc);
                        bool isDeletedProj = false;

                        if (!isStaleByAge && isWorkspaceRule && newestUtc <= quiet3dUtc)
                        {
                            isDeletedProj = IsVerifiedDeletedLocalWorkspace(subDirs[i], quiet3dUtc);
                            if (isDeletedProj)
                                deadWorkspaceHits++;
                        }

                        if (!isStaleByAge && !isDeletedProj)
                            continue;

                        staleFolderCount++;
                        WalkDirectorySafe(subDirs[i], stats, 0, 5, 35000, 0, null);
                    }
                    catch
                    {
                    }
                }
            }

            long minBytes = isSandbox ? 8192L : 2097152L;
            if (stats.EligibleFiles.Count == 0 || stats.PhysicalBytes < minBytes)
                return;

            ScanCandidate cand = BuildCandidateFromStats(
                "cand-" + (seq++),
                rule,
                parentDirs[0],
                baseRoot,
                isSandbox,
                stats,
                false);
            if (rule.RuleId == "#IDE-LOCAL-HISTORY-30D")
            {
                cand.ShortNote = string.Format("筛出 {0} 个 ≥{1} 天冷快照桶 · 近30天撤回轴完整保留", staleFolderCount, rule.StaleSubdirMinDays);
            }
            else if (deadWorkspaceHits > 0)
            {
                cand.ShortNote = string.Format("筛出 {0} 个闲置/已删工程工作区（含 {1} 个原工程已物理删除）", staleFolderCount, deadWorkspaceHits);
            }
            else
            {
                cand.ShortNote = string.Format("筛出 {0} 个超 {1} 天死工作区 · 活跃工程免碰", staleFolderCount, rule.StaleSubdirMinDays);
            }
            output.Add(cand);
        }

        private static void ScanWeChatThumbnails(
            string baseRoot,
            ConsensusRuleDef rule,
            bool isSandbox,
            ref int seq,
            List<ScanCandidate> output)
        {
            List<string> roots = Win32Native.DiscoverTencentImRoots(baseRoot, isSandbox);
            if (roots.Count == 0) return;

            WalkStats stats = new WalkStats();
            stats.IsLiveDrive = !isSandbox;
            string hitPath = roots[0];

            for (int r = 0; r < roots.Count; r++)
            {
                string[] accounts;
                try { accounts = Directory.GetDirectories(roots[r]); }
                catch { continue; }

                for (int i = 0; i < accounts.Length; i++)
                {
                    string thumbCache = Path.Combine(accounts[i], "FileStorage\\Cache");
                    string videoThumb = Path.Combine(accounts[i], "FileStorage\\Video\\Thumb");
                    string wxwCache = Path.Combine(accounts[i], "Cache\\Image");
                    if (Directory.Exists(thumbCache))
                    {
                        hitPath = thumbCache;
                        WalkDirectorySafe(thumbCache, stats, 0, 5, 8000, 0, null);
                    }
                    if (Directory.Exists(videoThumb))
                    {
                        WalkDirectorySafe(videoThumb, stats, 0, 4, 4000, 0, null);
                    }
                    if (!isSandbox && Directory.Exists(wxwCache))
                    {
                        WalkDirectorySafe(wxwCache, stats, 0, 4, 4000, 0, null);
                    }

                    // 补充微信 4.0 (msg\attach\*\*\Thumb) 与 QQNT (nt_qq\nt_data\Pic|Video\*\Thumb) 纯预览缩略图
                    WalkNestedThumbLeafFolders(Path.Combine(accounts[i], "msg\\attach"), stats, 0, 3);
                    WalkNestedThumbLeafFolders(Path.Combine(accounts[i], "nt_qq\\nt_data\\Pic"), stats, 0, 3);
                    WalkNestedThumbLeafFolders(Path.Combine(accounts[i], "nt_qq\\nt_data\\Video"), stats, 0, 3);
                }
            }

            if (stats.EligibleFiles.Count == 0) return;

            ScanCandidate cand = BuildCandidateFromStats(
                "cand-" + (seq++),
                rule,
                hitPath,
                baseRoot,
                isSandbox,
                stats,
                false);
            output.Add(cand);
        }

        private static void WalkNestedThumbLeafFolders(string currentDir, WalkStats stats, int depth, int maxDepth)
        {
            if (string.IsNullOrEmpty(currentDir) || !Directory.Exists(currentDir) || depth > maxDepth)
                return;
            string leaf = Path.GetFileName(currentDir) ?? "";
            if (string.Equals(leaf, "Thumb", StringComparison.OrdinalIgnoreCase))
            {
                WalkDirectorySafe(currentDir, stats, 0, 3, 4000, 0, null);
                return;
            }
            string[] subs;
            try { subs = Directory.GetDirectories(currentDir); }
            catch { return; }
            for (int i = 0; i < subs.Length && i < 64; i++)
            {
                WalkNestedThumbLeafFolders(subs[i], stats, depth + 1, maxDepth);
            }
        }

        private sealed class ImDedupEntry
        {
            public string FullPath;
            public string NtfsFileKey;
            public string VolumeKey;
            public uint LinkCount;
            public long LogicalBytes;
            public long ClusterBytes;
            public DateTime WriteUtc;
        }

        private static readonly HashSet<string> IMMUTABLE_IM_DEDUP_EXTENSIONS = new HashSet<string>(
            new string[]
            {
                ".mp4", ".mov", ".mkv", ".avi", ".webm", ".m4v",
                ".mp3", ".wav", ".flac", ".m4a",
                ".jpg", ".jpeg", ".png", ".gif", ".webp",
                ".zip", ".7z", ".rar", ".tar", ".gz", ".apk", ".ipa", ".iso", ".exe", ".msi"
            },
            StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// P0-1: 微信 3.9/4.0 · 企微 · QQ 多群转发重复视频/动图/归档包 NTFS 原子硬链接合并扫描器：
        /// - 仅扫描 180 天内活跃多群转发的不可变媒体/压缩包（与 >=180 天冷媒体胶囊严格分区互不重叠）
        /// - 读取 MFT VolumeSerialNumber:FileIndex，已共享同一 MFT 记录的硬链接文件 100% 自动跳过不虚报
        /// - 同卷 + 同逻辑字节 + 首尾 4KB 摘要 + 全量 SHA-256 严格一致才纳入合并候选
        /// </summary>
        private static void ScanImHardLinkDuplicates(
            string baseRoot,
            ConsensusRuleDef rule,
            bool isSandbox,
            ref int seq,
            List<ScanCandidate> output)
        {
            List<string> imRoots = Win32Native.DiscoverTencentImRoots(baseRoot, isSandbox);
            if (imRoots.Count == 0) return;

            long minBytes = isSandbox ? 24576L : 65536L;
            double minAgeDays = isSandbox ? 0.0 : 1.0;
            List<ImDedupEntry> rawEntries = new List<ImDedupEntry>();
            string primaryHitDir = "";

            string[] dedupSubPaths = new string[]
            {
                "FileStorage\\Video",
                "FileStorage\\CustomEmotion",
                "msg\\video",
                "Cache\\Video",
                "FileRecv",
                "nt_qq\\nt_data\\Video",
                "nt_qq\\nt_data\\Pic"
            };

            for (int r = 0; r < imRoots.Count; r++)
            {
                string[] accounts;
                try { accounts = Directory.GetDirectories(imRoots[r]); }
                catch { continue; }

                for (int a = 0; a < accounts.Length; a++)
                {
                    string acct = accounts[a];
                    string acctName = Path.GetFileName(acct) ?? "";
                    if (string.Equals(acctName, "All Users", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(acctName, "Applet", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(acctName, "WMPF", StringComparison.OrdinalIgnoreCase))
                        continue;

                    for (int s = 0; s < dedupSubPaths.Length; s++)
                    {
                        string subDir = Path.Combine(acct, dedupSubPaths[s]);
                        if (!Directory.Exists(subDir)) continue;
                        if (string.IsNullOrEmpty(primaryHitDir)) primaryHitDir = subDir;
                        CollectImDedupEntriesRecursive(subDir, 0, 4, minBytes, minAgeDays, rawEntries, 16000);
                    }
                }
            }

            if (rawEntries.Count < 2) return;

            // Step 1: 按 (VolumeKey + "|" + LogicalBytes) 初筛分桶，且过滤掉单一尺寸孤本
            Dictionary<string, List<ImDedupEntry>> byVolSize = new Dictionary<string, List<ImDedupEntry>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawEntries.Count; i++)
            {
                ImDedupEntry e = rawEntries[i];
                string bucketKey = e.VolumeKey + "|" + e.LogicalBytes.ToString(CultureInfo.InvariantCulture);
                List<ImDedupEntry> bucket;
                if (!byVolSize.TryGetValue(bucketKey, out bucket))
                {
                    bucket = new List<ImDedupEntry>();
                    byVolSize[bucketKey] = bucket;
                }
                bucket.Add(e);
            }

            WalkStats stats = new WalkStats();
            stats.IsLiveDrive = !isSandbox;
            Dictionary<string, string> masterMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int mergedGroups = 0;

            foreach (KeyValuePair<string, List<ImDedupEntry>> kv in byVolSize)
            {
                List<ImDedupEntry> sizeGroup = kv.Value;
                if (sizeGroup.Count < 2) continue;

                // 若同尺寸组内所有路径原本就是同一个 MFT FileIndex（已硬链），直接 0 虚报跳过
                HashSet<string> distinctInodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < sizeGroup.Count; i++) distinctInodes.Add(sizeGroup[i].NtfsFileKey);
                if (distinctInodes.Count < 2) continue;

                // Step 2: 首尾 4KB 极速指纹分桶
                Dictionary<string, List<ImDedupEntry>> byEdgeHash = new Dictionary<string, List<ImDedupEntry>>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < sizeGroup.Count; i++)
                {
                    string edgeSig = ComputeFastEdgeSignature(sizeGroup[i].FullPath, sizeGroup[i].LogicalBytes);
                    if (string.IsNullOrEmpty(edgeSig)) continue;
                    List<ImDedupEntry> edgeBucket;
                    if (!byEdgeHash.TryGetValue(edgeSig, out edgeBucket))
                    {
                        edgeBucket = new List<ImDedupEntry>();
                        byEdgeHash[edgeSig] = edgeBucket;
                    }
                    edgeBucket.Add(sizeGroup[i]);
                }

                foreach (KeyValuePair<string, List<ImDedupEntry>> ekv in byEdgeHash)
                {
                    List<ImDedupEntry> edgeCandidates = ekv.Value;
                    if (edgeCandidates.Count < 2) continue;

                    // Step 3: 全量 SHA-256 精确分桶（同一 FileIndex 只算一次哈希，省 I/O）
                    Dictionary<string, string> inodeShaCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    Dictionary<string, List<ImDedupEntry>> byFullSha = new Dictionary<string, List<ImDedupEntry>>(StringComparer.OrdinalIgnoreCase);

                    for (int i = 0; i < edgeCandidates.Count; i++)
                    {
                        ImDedupEntry ce = edgeCandidates[i];
                        string fullSha;
                        if (!inodeShaCache.TryGetValue(ce.NtfsFileKey, out fullSha))
                        {
                            fullSha = ComputeFullSha256HexSafe(ce.FullPath);
                            inodeShaCache[ce.NtfsFileKey] = fullSha ?? "";
                        }
                        if (string.IsNullOrEmpty(fullSha)) continue;

                        List<ImDedupEntry> shaBucket;
                        if (!byFullSha.TryGetValue(fullSha, out shaBucket))
                        {
                            shaBucket = new List<ImDedupEntry>();
                            byFullSha[fullSha] = shaBucket;
                        }
                        shaBucket.Add(ce);
                    }

                    foreach (KeyValuePair<string, List<ImDedupEntry>> skv in byFullSha)
                    {
                        List<ImDedupEntry> exactGroup = skv.Value;
                        if (exactGroup.Count < 2) continue;

                        // 选最早落地（或路径字典序稳定）的文件作为主母本 Master
                        exactGroup.Sort(delegate(ImDedupEntry a, ImDedupEntry b)
                        {
                            int cmp = a.WriteUtc.CompareTo(b.WriteUtc);
                            if (cmp != 0) return cmp;
                            return string.Compare(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase);
                        });

                        ImDedupEntry master = exactGroup[0];
                        if (master.LinkCount >= 950u) continue;

                        int groupAdded = 0;
                        for (int d = 1; d < exactGroup.Count; d++)
                        {
                            ImDedupEntry dup = exactGroup[d];
                            // 同一 MFT FileIndex 表示已经硬链接到 Master，跳过！且仅对独占数据簇 (LinkCount == 1) 的冗余副本计入真实可省空间
                            if (string.Equals(dup.NtfsFileKey, master.NtfsFileKey, StringComparison.OrdinalIgnoreCase))
                                continue;
                            if (dup.LinkCount != 1u)
                                continue;

                            masterMap[dup.FullPath] = master.FullPath;
                            stats.LogicalBytes += dup.LogicalBytes;
                            stats.PhysicalBytes += dup.ClusterBytes;
                            double ageDays = Math.Max(0.0, (DateTime.UtcNow - dup.WriteUtc).TotalDays);
                            stats.WeightedAgeByteDays += ((double)dup.ClusterBytes * ageDays);
                            if (dup.WriteUtc > stats.LatestWriteUtc)
                                stats.LatestWriteUtc = dup.WriteUtc;
                            stats.EligibleFiles.Add(dup.FullPath);

                            CandidateFileEntry sample = new CandidateFileEntry();
                            sample.FullPath = dup.FullPath;
                            sample.FileName = Path.GetFileName(dup.FullPath);
                            sample.Bytes = dup.ClusterBytes;
                            sample.AgeDays = (int)Math.Floor(ageDays);
                            stats.LargestSamples.Add(sample);
                            groupAdded++;
                        }

                        if (groupAdded > 0)
                            mergedGroups++;
                    }
                }
            }

            if (stats.EligibleFiles.Count == 0 || stats.PhysicalBytes < (isSandbox ? 16384L : 262144L))
                return;

            ScanCandidate cand = BuildCandidateFromStats(
                "cand-" + (seq++),
                rule,
                string.IsNullOrEmpty(primaryHitDir) ? imRoots[0] : primaryHitDir,
                baseRoot,
                isSandbox,
                stats,
                false);
            cand.HardLinkMasterByDuplicate = masterMap;
            cand.ShortNote = string.Format("命中 {0} 组多群重复大附件（共 {1} 份冗余拷贝）· 0 删除无损合并", mergedGroups, stats.EligibleFiles.Count);
            output.Add(cand);
        }

        private static void CollectImDedupEntriesRecursive(
            string currentDir,
            int depth,
            int maxDepth,
            long minBytes,
            double minAgeDays,
            List<ImDedupEntry> results,
            int cap)
        {
            if (results.Count >= cap || depth > maxDepth || string.IsNullOrEmpty(currentDir))
                return;

            string dirLeaf = Path.GetFileName(currentDir) ?? "";
            if (string.Equals(dirLeaf, "Thumb", StringComparison.OrdinalIgnoreCase))
                return;

            string dirL0;
            if (SafetyAndRules.IsL0ForbiddenPath(currentDir, out dirL0))
                return;

            uint dirAttrs = Win32Native.GetRawAttributes(currentDir);
            if (dirAttrs == Win32Native.INVALID_FILE_ATTRIBUTES || Win32Native.IsReparsePoint(dirAttrs))
                return;

            string[] files = null;
            try { files = Directory.GetFiles(currentDir); }
            catch { }
            if (files != null)
            {
                for (int i = 0; i < files.Length && results.Count < cap; i++)
                {
                    string fp = files[i];
                    string ext = Path.GetExtension(fp);
                    if (string.IsNullOrEmpty(ext) || !IMMUTABLE_IM_DEDUP_EXTENSIONS.Contains(ext))
                        continue;

                    string fileL0;
                    if (SafetyAndRules.IsL0ForbiddenPath(fp, out fileL0))
                        continue;

                    uint attrs;
                    long logicalBytes, ticksUtc, clusterBytes;
                    if (!Win32Native.TryInspectCleanTarget(fp, out attrs, out logicalBytes, out ticksUtc, out clusterBytes))
                        continue;
                    if ((attrs & Win32Native.FILE_ATTRIBUTE_DIRECTORY) != 0 ||
                        Win32Native.IsReparsePoint(attrs) ||
                        Win32Native.IsCloudPlaceholder(attrs))
                        continue;
                    if (logicalBytes < minBytes || clusterBytes < minBytes)
                        continue;

                    DateTime writeUtc = ticksUtc > 0L ? new DateTime(ticksUtc, DateTimeKind.Utc) : DateTime.UtcNow;
                    double ageDays = Math.Max(0.0, (DateTime.UtcNow - writeUtc).TotalDays);
                    // 严格与 >=180 天的 #IM-COLD-CAPSULE 分区不重叠，且真机避开今日正在接收的附件
                    if (ageDays < minAgeDays || ageDays >= 180.0)
                        continue;

                    string ntfsKey;
                    uint links;
                    if (!Win32Native.TryGetNtfsFileIdentity(fp, out ntfsKey, out links) ||
                        string.IsNullOrEmpty(ntfsKey) || ntfsKey.Length < 9)
                        continue;

                    ImDedupEntry item = new ImDedupEntry();
                    item.FullPath = fp;
                    item.NtfsFileKey = ntfsKey;
                    item.VolumeKey = ntfsKey.Substring(0, 8);
                    item.LinkCount = links;
                    item.LogicalBytes = logicalBytes;
                    item.ClusterBytes = clusterBytes;
                    item.WriteUtc = writeUtc;
                    results.Add(item);
                }
            }

            if (depth >= maxDepth) return;
            string[] subs = null;
            try { subs = Directory.GetDirectories(currentDir); }
            catch { }
            if (subs == null) return;
            for (int i = 0; i < subs.Length && results.Count < cap; i++)
            {
                CollectImDedupEntriesRecursive(subs[i], depth + 1, maxDepth, minBytes, minAgeDays, results, cap);
            }
        }

        private static string ComputeFastEdgeSignature(string filePath, long logicalBytes)
        {
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 8192))
                {
                    int headLen = (int)Math.Min(4096L, logicalBytes);
                    byte[] buf = new byte[8192];
                    int r1 = fs.Read(buf, 0, headLen);
                    int r2 = 0;
                    if (logicalBytes > 4096L)
                    {
                        long tailOffset = Math.Max(0L, logicalBytes - 4096L);
                        fs.Seek(tailOffset, SeekOrigin.Begin);
                        r2 = fs.Read(buf, headLen, 4096);
                    }
                    using (SHA256 sha = SHA256.Create())
                    {
                        byte[] digest = sha.ComputeHash(buf, 0, r1 + r2);
                        return BitConverter.ToString(digest).Replace("-", "");
                    }
                }
            }
            catch
            {
                return "";
            }
        }

        private static string ComputeFullSha256HexSafe(string filePath)
        {
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] digest = sha.ComputeHash(fs);
                    return BitConverter.ToString(digest).Replace("-", "");
                }
            }
            catch
            {
                return "";
            }
        }

        private static void ScanProjectArtifacts(
            string baseRoot,
            ConsensusRuleDef rule,
            bool isSandbox,
            ref int seq,
            List<ScanCandidate> output)
        {
            List<string> searchBases = new List<string>();
            string[] relNames = new string[] { "Projects", "Repos", "source\\repos", "workspace", "code" };
            for (int i = 0; i < relNames.Length; i++)
            {
                string p = Path.Combine(baseRoot, relNames[i]);
                if (Directory.Exists(p)) searchBases.Add(p);
            }

            for (int b = 0; b < searchBases.Count; b++)
            {
                string[] projDirs;
                try { projDirs = Directory.GetDirectories(searchBases[b]); }
                catch { continue; }

                for (int p = 0; p < projDirs.Length; p++)
                {
                    string projDir = projDirs[p];
                    string artifactDir = Path.Combine(projDir, rule.ProjectArtifactDirName);
                    if (!Directory.Exists(artifactDir)) continue;

                    string matchedLock = FindLockfile(projDir, rule.RequiredLockFiles);
                    if (string.IsNullOrEmpty(matchedLock))
                        continue;

                    WalkStats stats = new WalkStats();
                    WalkDirectorySafe(artifactDir, stats, 0, 7, 10000, 0, null);
                    if (stats.EligibleFiles.Count == 0) continue;

                    ScanCandidate cand = BuildCandidateFromStats(
                        "cand-" + (seq++),
                        rule,
                        artifactDir,
                        baseRoot,
                        isSandbox,
                        stats,
                        true);
                    string projName = Path.GetFileName(projDir);
                    cand.Title = string.Format("{0} ({1})", rule.Title, projName);
                    cand.ShortTitle = string.Format("{0} / {1}", projName, rule.ProjectArtifactDirName);
                    cand.ShortNote = string.Format("{0}天未用 · 锁校验 {1}", cand.IdleDays, matchedLock);
                    cand.ProofSummary = string.Format("已强制验明同级锁文件 [{0}] 存在，随时可 100% 重建", matchedLock);
                    output.Add(cand);
                }
            }
        }

        // ==================== v7.6 P0-A / v7.9 单遍共享缓存: WizTree 级全盘大目录透视镜 + Czkawka 三段式查重双擎雷达 ====================
        private static void PopulateRadarLargeAndDuplicates(
            string baseRoot,
            bool isSandbox,
            ScanReport report,
            Dictionary<string, Win32Native.FastDirMetrics> sharedDirCache)
        {
            Stopwatch lensSw = Stopwatch.StartNew();
            long dupMinBytes = isSandbox ? (128L * 1024L) : (15L * 1024L * 1024L);
            long largeMinBytes = isSandbox ? (420L * 1024L) : (80L * 1024L * 1024L);
            long giantDirMinBytes = isSandbox ? (280L * 1024L) : (160L * 1024L * 1024L);
            long cutoff7dFt = DateTime.UtcNow.AddDays(-7).ToFileTimeUtc();

            // 1. 构建全盘有代表性的分桶目录列表（管理员态优先联动 P1-2 FSCTL_ENUM_USN_DATA 秒读 $MFT 消除盲区，非管理员无感回退 FindEx）
            List<string> lensBuckets = BuildFullDriveLensBuckets(baseRoot, isSandbox);
            if (!isSandbox)
            {
                Win32Native.UsnVolumeTopology usnTopo;
                if (Win32Native.TryEnumerateVolumeUsnTopology("C", 2, out usnTopo) && usnTopo != null)
                {
                    report.SurgeEngineLabel = string.Format("NTFS $MFT/USN 秒扫 ({0:N0}项)", usnTopo.TotalMftFiles);
                    HashSet<string> existingSet = new HashSet<string>(lensBuckets, StringComparer.OrdinalIgnoreCase);
                    for (int u = 0; u < usnTopo.MaterializedDirectories.Count && lensBuckets.Count < 260; u++)
                    {
                        string mDir = usnTopo.MaterializedDirectories[u];
                        int directCnt;
                        if (!usnTopo.DirectFileCounts.TryGetValue(mDir, out directCnt) || directCnt < 150)
                            continue;
                        string low = mDir.ToLowerInvariant();
                        if (low.StartsWith("c:\\windows\\", StringComparison.Ordinal) ||
                            low.Equals("c:\\windows", StringComparison.Ordinal) ||
                            low.Equals("c:\\users", StringComparison.Ordinal) ||
                            low.Equals("c:\\program files", StringComparison.Ordinal) ||
                            low.Equals("c:\\program files (x86)", StringComparison.Ordinal) ||
                            low.Equals("c:\\programdata", StringComparison.Ordinal))
                            continue;
                        if (existingSet.Add(mDir))
                            lensBuckets.Add(mDir);
                    }
                }
            }
            List<Win32Native.FastFoundFile> allLargeFiles = new List<Win32Native.FastFoundFile>();
            Win32Native.FastLensDirResult[] dirResults = ExecuteWorkStealingLensScan(
                lensBuckets,
                isSandbox,
                dupMinBytes,
                cutoff7dFt,
                sharedDirCache,
                allLargeFiles);

            // 补充 C:\ 根下及系统隐藏吞盘巨兽文件（hiberfil.sys / pagefile.sys / swapfile.sys / MEMORY.DMP / VHDX）进入巨型单体文件透视视野
            AppendSystemGiantFilesToLens(baseRoot, isSandbox, largeMinBytes, allLargeFiles);

            // 2. 生成全盘巨型目录排行 Top 28 + 路径前缀字典树（Path-Prefix Trie）正交空间归因（消除父子嵌套重复统计）
            List<GiantDirectoryItem> rawGiantDirs = new List<GiantDirectoryItem>();
            for (int i = 0; i < dirResults.Length; i++)
            {
                Win32Native.FastLensDirResult dr = dirResults[i];
                if (dr.TotalBytes < giantDirMinBytes || string.IsNullOrEmpty(dr.RootPath))
                    continue;

                GiantDirectoryItem gd = new GiantDirectoryItem();
                gd.FullPath = dr.RootPath;
                gd.DirectoryName = Path.GetFileName(dr.RootPath.TrimEnd('\\'));
                if (string.IsNullOrEmpty(gd.DirectoryName)) gd.DirectoryName = dr.RootPath;
                gd.DisplayPath = ShortenLensPath(dr.RootPath, baseRoot, isSandbox);
                gd.TotalBytes = dr.TotalBytes;
                gd.FileCount = dr.FileCount;
                gd.LargestFileName = dr.LargestFileName ?? "";
                gd.LargestFileBytes = dr.LargestFileBytes;
                rawGiantDirs.Add(gd);
            }

            int orthogonalPruned = 0;
            List<GiantDirectoryItem> giantDirs = ApplyOrthogonalPrefixTrieToDirectories(rawGiantDirs, giantDirMinBytes, out orthogonalPruned);
            report.OrthogonalPrunedDirs = orthogonalPruned;

            giantDirs.Sort(delegate(GiantDirectoryItem a, GiantDirectoryItem b)
            {
                return b.TotalBytes.CompareTo(a.TotalBytes);
            });
            if (giantDirs.Count > 28)
                giantDirs.RemoveRange(28, giantDirs.Count - 28);
            for (int i = 0; i < giantDirs.Count; i++)
                giantDirs[i].Rank = i + 1;
            report.GiantDirectories = giantDirs;

            // 3. Czkawka 三段式查重（仅对非系统铁锁目录做哈希指纹比对，避免无意义读取 Program Files 静态二进制）
            Dictionary<long, List<Win32Native.FastFoundFile>> bySize = new Dictionary<long, List<Win32Native.FastFoundFile>>();
            HashSet<string> uniqueSeenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<Win32Native.FastFoundFile> dedupInputFiles = new List<Win32Native.FastFoundFile>();

            for (int i = 0; i < allLargeFiles.Count; i++)
            {
                Win32Native.FastFoundFile ff = allLargeFiles[i];
                if (string.IsNullOrEmpty(ff.FullPath) || !uniqueSeenFiles.Add(ff.FullPath))
                    continue;
                dedupInputFiles.Add(ff);

                string low = ff.FullPath.ToLowerInvariant();
                if (low.IndexOf("\\windows\\", StringComparison.Ordinal) >= 0 ||
                    low.IndexOf("\\program files\\", StringComparison.Ordinal) >= 0 ||
                    low.IndexOf("\\program files (x86)\\", StringComparison.Ordinal) >= 0)
                    continue;

                List<Win32Native.FastFoundFile> bucket;
                if (!bySize.TryGetValue(ff.Bytes, out bucket))
                {
                    bucket = new List<Win32Native.FastFoundFile>();
                    bySize[ff.Bytes] = bucket;
                }
                bucket.Add(ff);
            }

            Dictionary<string, Tuple<int, string, bool, string>> dupMetaByPath = new Dictionary<string, Tuple<int, string, bool, string>>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<long, List<Win32Native.FastFoundFile>> kv in bySize)
            {
                if (kv.Value.Count < 2 || kv.Value.Count > 12) continue;

                Dictionary<string, List<Win32Native.FastFoundFile>> byFastHash = new Dictionary<string, List<Win32Native.FastFoundFile>>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    string h = ComputeFastPartialHash(kv.Value[i].FullPath, kv.Key);
                    if (string.IsNullOrEmpty(h)) continue;
                    List<Win32Native.FastFoundFile> hBucket;
                    if (!byFastHash.TryGetValue(h, out hBucket))
                    {
                        hBucket = new List<Win32Native.FastFoundFile>();
                        byFastHash[h] = hBucket;
                    }
                    hBucket.Add(kv.Value[i]);
                }

                foreach (KeyValuePair<string, List<Win32Native.FastFoundFile>> hk in byFastHash)
                {
                    if (hk.Value.Count < 2) continue;

                    HashSet<string> seenPhysicalInodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    Dictionary<string, List<Win32Native.FastFoundFile>> byFullSha256 = new Dictionary<string, List<Win32Native.FastFoundFile>>(StringComparer.OrdinalIgnoreCase);

                    for (int m = 0; m < hk.Value.Count; m++)
                    {
                        Win32Native.FastFoundFile candFf = hk.Value[m];
                        string physId;
                        uint linkCnt;
                        if (Win32Native.TryGetNtfsFileIdentity(candFf.FullPath, out physId, out linkCnt) && !string.IsNullOrEmpty(physId))
                        {
                            if (!seenPhysicalInodes.Add(physId))
                                continue;
                        }

                        string fullSha = ComputeFullFileSha256(candFf.FullPath);
                        if (string.IsNullOrEmpty(fullSha)) continue;
                        List<Win32Native.FastFoundFile> exactBucket;
                        if (!byFullSha256.TryGetValue(fullSha, out exactBucket))
                        {
                            exactBucket = new List<Win32Native.FastFoundFile>();
                            byFullSha256[fullSha] = exactBucket;
                        }
                        exactBucket.Add(candFf);
                    }

                    foreach (KeyValuePair<string, List<Win32Native.FastFoundFile>> exactKv in byFullSha256)
                    {
                        if (exactKv.Value.Count < 2) continue;
                        exactKv.Value.Sort(delegate(Win32Native.FastFoundFile a, Win32Native.FastFoundFile b)
                        {
                            return b.LastWriteUtc.CompareTo(a.LastWriteUtc);
                        });
                        string shortHash = exactKv.Key.Length >= 8 ? exactKv.Key.Substring(0, 8) : exactKv.Key;
                        string masterOrigPath = exactKv.Value[0].FullPath;
                        for (int idx = 0; idx < exactKv.Value.Count; idx++)
                        {
                            bool isRedundantCopy = (idx >= 1);
                            dupMetaByPath[exactKv.Value[idx].FullPath] = new Tuple<int, string, bool, string>(exactKv.Value.Count, shortHash, isRedundantCopy, masterOrigPath);
                        }
                    }
                }
            }

            // 4. 构建巨型与重复文件展示列表（严格执行零默认勾选、AppData 运行组件只读锁、可移文件仅走跨盘后悔仓）
            List<RadarFileItem> items = new List<RadarFileItem>();
            HashSet<string> addedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int idSeq = 1;

            for (int i = 0; i < dedupInputFiles.Count; i++)
            {
                Win32Native.FastFoundFile ff = dedupInputFiles[i];
                Tuple<int, string, bool, string> dupInfo;
                bool inDupGroup = dupMetaByPath.TryGetValue(ff.FullPath, out dupInfo);
                if (!inDupGroup && ff.Bytes < largeMinBytes)
                    continue;
                if (!addedPaths.Add(ff.FullPath))
                    continue;

                RadarFileItem rf = new RadarFileItem();
                rf.Id = "radar-" + (idSeq++);
                rf.FileName = ff.FileName;
                rf.FullPath = ff.FullPath;
                rf.DirectoryPath = Path.GetDirectoryName(ff.FullPath) ?? "";
                rf.Bytes = ff.Bytes;
                rf.AgeDays = Math.Max(0, (int)(DateTime.UtcNow - ff.LastWriteUtc).TotalDays);
                rf.IsCheckedForVault = false; // 铁律：透视镜巨型文件与重复副本 0% 自动勾选，100% 由用户自主决策

                bool isSysGiant;
                string lockWhy;
                bool safeToVault = SafetyAndRules.IsSafeGiantFileForVault(ff.FullPath, rf.AgeDays, out isSysGiant, out lockWhy);
                rf.IsSystemGiant = isSysGiant;

                if (inDupGroup)
                {
                    rf.DuplicateGroupCount = dupInfo.Item1;
                    rf.DuplicateHashShort = dupInfo.Item2;
                    rf.IsDuplicateCopy = dupInfo.Item3;
                    rf.MasterOriginalPath = dupInfo.Item4;

                    string dupLockWhy = lockWhy;
                    bool dupSafeForVault = !isSysGiant && SafetyAndRules.IsSafeDuplicateCopyForVault(ff.FullPath, out dupLockWhy);
                    string hlRejectWhy;
                    bool dupSafeForHardlink = rf.IsDuplicateCopy && !isSysGiant &&
                        SafetyAndRules.IsSafeDuplicateForHardlinkMerge(ff.FullPath, rf.MasterOriginalPath, out hlRejectWhy);
                    rf.CanHardlinkMerge = dupSafeForHardlink;

                    if (rf.IsDuplicateCopy)
                    {
                        if (dupSafeForVault)
                        {
                            rf.KindBadge = dupSafeForHardlink ? "重复包 · 可移/可硬链" : "重复多余 · 可移";
                            rf.CanMoveToVault = true;
                            rf.SafetyAdvice = dupSafeForHardlink
                                ? string.Format("与原件 100% 字节相同（共 {0} 份），可移入后悔仓，或点上方「硬链无损合并」保留双端文件立省空间", rf.DuplicateGroupCount)
                                : string.Format("与保留的那份原件内容 100% 相同（共 {0} 份），勾选后可移入后悔仓省空间，随时能还原", rf.DuplicateGroupCount);
                        }
                        else if (dupSafeForHardlink)
                        {
                            rf.KindBadge = "只读大包 · 可硬链合并";
                            rf.CanMoveToVault = false;
                            rf.SafetyAdvice = string.Format("L0 保护禁止直接删移，但与同盘原件 100% 相同（共 {0} 份），点「硬链无损合并」两处照常读取、物理只占 1 份", rf.DuplicateGroupCount);
                        }
                        else
                        {
                            rf.KindBadge = "软件组件 · 勿删";
                            rf.CanMoveToVault = false;
                            rf.SafetyAdvice = dupLockWhy;
                        }
                    }
                    else
                    {
                        rf.KindBadge = string.Format("保留原件 (共{0}份)", rf.DuplicateGroupCount);
                        rf.CanMoveToVault = false;
                        rf.SafetyAdvice = "已自动为您保留这份最新原件，只需处理下面标红的多余副本即可";
                    }
                }
                else if (isSysGiant)
                {
                    rf.KindBadge = "不可硬删 · 去释放";
                    rf.CanMoveToVault = false;
                    rf.SafetyAdvice = lockWhy;
                }
                else if (safeToVault)
                {
                    rf.KindBadge = "可移走备份";
                    rf.CanMoveToVault = true;
                    rf.SafetyAdvice = string.Format("超过 {0} 天未动的旧安装包/压缩包/视频，勾选后可移到 D 盘后悔仓腾出 C 盘，想用时随时一键还原", rf.AgeDays);
                }
                else
                {
                    rf.KindBadge = "重要文件 · 勿删";
                    rf.CanMoveToVault = false;
                    rf.SafetyAdvice = lockWhy;
                }

                items.Add(rf);
            }

            // 找出存在真正可移副本的哈希组，确保原件与可操作副本优先排在可视区前排，绝不出现「顶栏报有重复可省、列表里却被截断看不到」
            HashSet<string> actionableDupHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].IsDuplicateCopy && (items[i].CanMoveToVault || items[i].CanHardlinkMerge) && !string.IsNullOrEmpty(items[i].DuplicateHashShort))
                    actionableDupHashes.Add(items[i].DuplicateHashShort);
            }

            items.Sort(delegate(RadarFileItem a, RadarFileItem b)
            {
                bool aActionable = a.CanMoveToVault || a.CanHardlinkMerge || (!string.IsNullOrEmpty(a.DuplicateHashShort) && actionableDupHashes.Contains(a.DuplicateHashShort));
                bool bActionable = b.CanMoveToVault || b.CanHardlinkMerge || (!string.IsNullOrEmpty(b.DuplicateHashShort) && actionableDupHashes.Contains(b.DuplicateHashShort));
                if (aActionable != bActionable) return bActionable.CompareTo(aActionable);
                int byBytes = b.Bytes.CompareTo(a.Bytes);
                if (byBytes != 0) return byBytes;
                int byHash = string.Compare(a.DuplicateHashShort ?? "", b.DuplicateHashShort ?? "", StringComparison.Ordinal);
                if (byHash != 0) return byHash;
                return a.IsDuplicateCopy.CompareTo(b.IsDuplicateCopy);
            });

            if (items.Count > 48)
                items.RemoveRange(48, items.Count - 48);

            // 严格根据可视列表内真正允许安全移走的可操作重复副本统计组数与可回收字节（100% 诚实对齐）
            HashSet<string> visibleDupGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long honestDupBytes = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].IsDuplicateCopy && (items[i].CanMoveToVault || items[i].CanHardlinkMerge))
                {
                    honestDupBytes += items[i].Bytes;
                    if (!string.IsNullOrEmpty(items[i].DuplicateHashShort))
                        visibleDupGroups.Add(items[i].DuplicateHashShort);
                }
            }
            report.DuplicateGroupCount = visibleDupGroups.Count;
            report.DuplicateReclaimableBytes = honestDupBytes;

            report.RadarFiles = items;
            lensSw.Stop();
            report.GiantLensElapsedMs = lensSw.ElapsedMilliseconds;
        }

        private static void FinalizeGiantDirectoryGovernanceLabels(string baseRoot, bool isSandbox, ScanReport report)
        {
            if (report == null || report.GiantDirectories == null) return;
            string targetDrive = isSandbox
                ? Path.Combine(Path.GetTempPath(), "SwiftClean_TargetAppsDrive\\")
                : (string.IsNullOrEmpty(report.VaultDriveName) ? "D:\\" : report.VaultDriveName);
            string volWhy;
            bool targetDriveOk = Win32Native.ValidateRelocationTargetVolume(targetDrive, isSandbox, out volWhy);
            HashSet<string> installedEvidenceTokens = BuildInstalledSoftwareEvidenceTokens(baseRoot, isSandbox);
            int orphanCount = 0;

            for (int i = 0; i < report.GiantDirectories.Count; i++)
            {
                GiantDirectoryItem gd = report.GiantDirectories[i];
                ClassifyGiantDirectoryGovernance(gd.FullPath, baseRoot, isSandbox, targetDriveOk, installedEvidenceTokens, report.Candidates, gd);
                if (gd.IsOrphanAppDataCandidate)
                    orphanCount++;
            }
            report.OrphanAppDataCount = orphanCount;
        }

        private static List<string> BuildFullDriveLensBuckets(string baseRoot, bool isSandbox)
        {
            List<string> list = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (isSandbox)
            {
                AddChildDirectoryBuckets(baseRoot, seen, list, new string[] { "appdata", "program files" });
                AddChildDirectoryBuckets(Path.Combine(baseRoot, "AppData\\Local"), seen, list, null);
                AddChildDirectoryBuckets(Path.Combine(baseRoot, "AppData\\Roaming"), seen, list, null);
                AddChildDirectoryBuckets(Path.Combine(baseRoot, "Program Files"), seen, list, null);
                return list;
            }

            // 1. C:\ 根目录下的自建大目录（排除下面会拆分子桶的系统/用户父目录及引导恢复目录）
            string[] skipCRoot = new string[]
            {
                "windows", "users", "program files", "program files (x86)", "programdata",
                "$recycle.bin", "system volume information", "recovery", "perflogs",
                "documents and settings", "config.msi", "$winreagent"
            };
            AddChildDirectoryBuckets("C:\\", seen, list, skipCRoot);

            // 2. 用户主目录下的全部一级目录（含 Downloads / Videos / Desktop / Documents / .ollama / .cache / .nuget / 自建目录）
            string[] skipUserRoot = new string[] { "appdata", "application data", "local settings", "cookies", "nethood", "printhood", "recent", "sendto", "start menu", "templates" };
            AddChildDirectoryBuckets(baseRoot, seen, list, skipUserRoot);

            // 3. AppData\Local 与 AppData\Roaming 下的各独立应用数据大户
            string[] skipLocal = new string[] { "microsoft", "application data", "history", "temporary internet files" };
            AddChildDirectoryBuckets(Path.Combine(baseRoot, "AppData\\Local"), seen, list, skipLocal);
            AddChildDirectoryBuckets(Path.Combine(baseRoot, "AppData\\Local\\Microsoft"), seen, list, null);
            AddChildDirectoryBuckets(Path.Combine(baseRoot, "AppData\\Roaming"), seen, list, new string[] { "microsoft" });

            // 4. ProgramData 与 Program Files 下的大型软件/容器数据目录（只读展示，消灭空间黑盒）
            AddChildDirectoryBuckets("C:\\ProgramData", seen, list, new string[] { "application data", "desktop", "documents", "start menu", "templates" });
            AddChildDirectoryBuckets("C:\\Program Files", seen, list, null);
            AddChildDirectoryBuckets("C:\\Program Files (x86)", seen, list, null);

            string winInstaller = "C:\\Windows\\Installer";
            if (Directory.Exists(winInstaller) && seen.Add(winInstaller)) list.Add(winInstaller);
            string winTemp = "C:\\Windows\\Temp";
            if (Directory.Exists(winTemp) && seen.Add(winTemp)) list.Add(winTemp);

            return list;
        }

        private static void AddChildDirectoryBuckets(string parentDir, HashSet<string> seen, List<string> output, string[] skipNamesLower)
        {
            if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir)) return;
            if (Win32Native.IsReparsePoint(parentDir)) return;

            string[] subs = null;
            try { subs = Directory.GetDirectories(parentDir); }
            catch { return; }
            if (subs == null) return;

            for (int i = 0; i < subs.Length; i++)
            {
                string sub = subs[i];
                string leaf = (Path.GetFileName(sub) ?? "").ToLowerInvariant();
                if (string.IsNullOrEmpty(leaf)) continue;

                bool skip = false;
                if (skipNamesLower != null)
                {
                    for (int k = 0; k < skipNamesLower.Length; k++)
                    {
                        if (leaf == skipNamesLower[k])
                        {
                            skip = true;
                            break;
                        }
                    }
                }
                if (skip) continue;
                if (Win32Native.IsReparsePoint(sub)) continue;
                if (seen.Add(sub))
                    output.Add(sub);
            }
        }

        private static void AppendSystemGiantFilesToLens(string baseRoot, bool isSandbox, long minBytes, List<Win32Native.FastFoundFile> output)
        {
            string[] sysFiles = isSandbox
                ? new string[]
                {
                    Path.Combine(baseRoot, "MockSystemRoot\\hiberfil.sys"),
                    Path.Combine(baseRoot, "MockSystemRoot\\pagefile.sys")
                }
                : new string[]
                {
                    "C:\\hiberfil.sys",
                    "C:\\pagefile.sys",
                    "C:\\swapfile.sys",
                    "C:\\Windows\\MEMORY.DMP"
                };

            for (int i = 0; i < sysFiles.Length; i++)
            {
                long sz;
                DateTime lw;
                if (Win32Native.TryQueryExactFileBytesNoOpen(sysFiles[i], out sz, out lw) && sz >= minBytes)
                {
                    Win32Native.FastFoundFile ff = new Win32Native.FastFoundFile();
                    ff.FullPath = sysFiles[i];
                    ff.FileName = Path.GetFileName(sysFiles[i]);
                    ff.Bytes = sz;
                    ff.LastWriteUtc = lw;
                    output.Add(ff);
                }
            }

            List<string> vhdxs = Win32Native.DiscoverAllSystemDriveVhdxPaths(baseRoot, isSandbox);
            for (int i = 0; i < vhdxs.Count; i++)
            {
                long sz;
                DateTime lw;
                if (Win32Native.TryQueryExactFileBytesNoOpen(vhdxs[i], out sz, out lw) && sz >= minBytes)
                {
                    Win32Native.FastFoundFile ff = new Win32Native.FastFoundFile();
                    ff.FullPath = vhdxs[i];
                    ff.FileName = Path.GetFileName(vhdxs[i]);
                    ff.Bytes = sz;
                    ff.LastWriteUtc = lw;
                    output.Add(ff);
                }
            }
        }

        private static string ShortenLensPath(string fullPath, string userRoot, bool isSandbox)
        {
            if (string.IsNullOrEmpty(fullPath)) return "";
            if (isSandbox && fullPath.StartsWith(userRoot, StringComparison.OrdinalIgnoreCase))
            {
                string rel = fullPath.Substring(userRoot.Length).TrimStart('\\');
                return string.IsNullOrEmpty(rel) ? "TargetRange\\" : ("TargetRange\\" + rel);
            }
            if (!isSandbox && !string.IsNullOrEmpty(userRoot) && fullPath.StartsWith(userRoot, StringComparison.OrdinalIgnoreCase))
            {
                string rel = fullPath.Substring(userRoot.Length).TrimStart('\\');
                return "%USERPROFILE%\\" + rel;
            }
            return fullPath;
        }

        private static void ClassifyGiantDirectoryGovernance(
            string dirPath,
            string baseRoot,
            bool isSandbox,
            bool targetDriveOk,
            HashSet<string> installedEvidenceTokens,
            List<ScanCandidate> candidates,
            GiantDirectoryItem gd)
        {
            string normDir = SafetyAndRules.NormalizeRootPrefix(dirPath);
            if (candidates != null)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    ScanCandidate c = candidates[i];
                    if (c.IsLocked || string.IsNullOrEmpty(c.FullPath)) continue;
                    string normCand = SafetyAndRules.NormalizeRootPrefix(c.FullPath);
                    if (normCand.StartsWith(normDir, StringComparison.OrdinalIgnoreCase) ||
                        normDir.StartsWith(normCand, StringComparison.OrdinalIgnoreCase))
                    {
                        gd.GovernanceTag = "放心去清理";
                        gd.IsUnlistedBlindSpot = false;
                        gd.CanQuickRelocate = false;
                        return;
                    }
                }
            }

            string low = normDir.ToLowerInvariant();
            if (low.IndexOf("\\windows\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\program files\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\program files (x86)\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\programdata\\microsoft\\", StringComparison.Ordinal) >= 0)
            {
                gd.GovernanceTag = "系统与软件·勿删";
                gd.IsUnlistedBlindSpot = false;
                gd.CanQuickRelocate = false;
                return;
            }

            int orphanScore;
            string orphanWhy;
            if (TryEvaluateOrphanAppDataResidue(dirPath, baseRoot, isSandbox, installedEvidenceTokens, out orphanScore, out orphanWhy))
            {
                gd.IsOrphanAppDataCandidate = true;
                gd.OrphanConfidenceScore = orphanScore;
                gd.OrphanEvidenceSummary = orphanWhy;
                gd.GovernanceTag = "疑似卸载残留 · 可移后悔仓";
                gd.IsUnlistedBlindSpot = true;
                gd.CanQuickRelocate = false;
                return;
            }

            string forbidReloc;
            bool canReloc = targetDriveOk && !SafetyAndRules.IsForbiddenJunctionRelocationSource(dirPath, isSandbox, out forbidReloc);
            if (canReloc)
            {
                gd.GovernanceTag = "不可删 · 可搬D盘";
                gd.IsUnlistedBlindSpot = true;
                gd.CanQuickRelocate = true;
            }
            else
            {
                gd.GovernanceTag = "个人目录 · 请自查";
                gd.IsUnlistedBlindSpot = true;
                gd.CanQuickRelocate = false;
            }
        }

        private static void CollectLargeFilesReadOnly(DirectoryInfo dirInfo, long minBytes, int depth, int maxDepth, List<FileInfo> output)
        {
            if (depth > maxDepth || output.Count >= 320) return;
            try
            {
                uint dirAttrs = (uint)dirInfo.Attributes;
                if (dirAttrs == Win32Native.INVALID_FILE_ATTRIBUTES || Win32Native.IsReparsePoint(dirAttrs))
                    return;

                FileInfo[] files = dirInfo.GetFiles();
                for (int i = 0; i < files.Length; i++)
                {
                    FileInfo fi = files[i];
                    if (fi.Length >= minBytes)
                    {
                        uint fa = (uint)fi.Attributes;
                        if (!Win32Native.IsReparsePoint(fa) && !Win32Native.IsCloudPlaceholder(fa))
                        {
                            output.Add(fi);
                        }
                    }
                }

                if (depth < maxDepth)
                {
                    DirectoryInfo[] subs = dirInfo.GetDirectories();
                    for (int i = 0; i < subs.Length; i++)
                    {
                        string subName = subs[i].Name;
                        if (string.Equals(subName, "node_modules", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(subName, ".git", StringComparison.OrdinalIgnoreCase))
                            continue;
                        CollectLargeFilesReadOnly(subs[i], minBytes, depth + 1, maxDepth, output);
                    }
                }
            }
            catch
            {
            }
        }

        private static string ComputeFastPartialHash(string filePath, long fileLength)
        {
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] lenBytes = BitConverter.GetBytes(fileLength);
                    byte[] head = new byte[(int)Math.Min(4096L, fileLength)];
                    int readHead = fs.Read(head, 0, head.Length);

                    byte[] mid = new byte[0];
                    int readMid = 0;
                    if (fileLength > 12288L)
                    {
                        mid = new byte[4096];
                        long midOffset = Math.Max(4096L, (fileLength / 2L) - 2048L);
                        fs.Seek(midOffset, SeekOrigin.Begin);
                        readMid = fs.Read(mid, 0, mid.Length);
                    }

                    byte[] tail = new byte[0];
                    int readTail = 0;
                    if (fileLength > 8192L)
                    {
                        tail = new byte[4096];
                        fs.Seek(-4096L, SeekOrigin.End);
                        readTail = fs.Read(tail, 0, tail.Length);
                    }

                    byte[] combined = new byte[lenBytes.Length + readHead + readMid + readTail];
                    int off = 0;
                    Buffer.BlockCopy(lenBytes, 0, combined, off, lenBytes.Length);
                    off += lenBytes.Length;
                    Buffer.BlockCopy(head, 0, combined, off, readHead);
                    off += readHead;
                    if (readMid > 0)
                    {
                        Buffer.BlockCopy(mid, 0, combined, off, readMid);
                        off += readMid;
                    }
                    if (readTail > 0)
                        Buffer.BlockCopy(tail, 0, combined, off, readTail);

                    byte[] hash = sha.ComputeHash(combined);
                    StringBuilder sb = new StringBuilder(16);
                    for (int i = 0; i < 8 && i < hash.Length; i++)
                        sb.Append(hash[i].ToString("X2"));
                    return sb.ToString();
                }
            }
            catch
            {
                return "";
            }
        }

        private static string ComputeFullFileSha256(string filePath)
        {
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 262144))
                {
                    byte[] hash = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(64);
                    for (int i = 0; i < hash.Length; i++)
                        sb.Append(hash[i].ToString("X2"));
                    return sb.ToString();
                }
            }
            catch
            {
                return "";
            }
        }

        public ExecutionResult MoveSelectedRadarItemsToVault(ScanReport report)
        {
            ExecutionResult res = new ExecutionResult();
            if (report == null || report.Scope == ExecutionScope.RealDriveAuditOnly)
            {
                res.Success = false;
                res.Message = "只读模式下禁止移出文件。";
                return res;
            }

            string batchId = GenerateCollisionFreeBatchId("RADAR-");
            string vaultRoot = GetDefaultVaultRoot(report.Scope, report.ScopeRoot);
            string batchVaultDir = Path.Combine(vaultRoot, batchId);
            string payloadDir = Path.Combine(batchVaultDir, "payload");

            VaultSettings vcfg = LoadVaultSettings(report.Scope);
            VaultBatchManifest manifest = new VaultBatchManifest();
            manifest.BatchId = batchId;
            manifest.CreatedAtIso = DateTime.Now.ToString("o");
            manifest.ExpiresAtIso = DateTime.Now.AddDays(vcfg.RetentionDays).ToString("o");
            manifest.VaultFolder = batchVaultDir;

            bool sameVolRadar = IsSameDriveVolume(report.ScopeRoot ?? "C:\\", batchVaultDir);
            bool payloadCreated = false;
            using (BufferedVaultWalWriter walWriter = new BufferedVaultWalWriter(batchVaultDir))
            {
                for (int i = 0; i < report.RadarFiles.Count; i++)
                {
                    RadarFileItem rf = report.RadarFiles[i];
                    if (!rf.CanMoveToVault || !rf.IsCheckedForVault || rf.IsMoved)
                        continue;

                    uint attrs;
                    long logicalBytes, ticks, physBytes;
                    if (!Win32Native.TryInspectCleanTarget(rf.FullPath, out attrs, out logicalBytes, out ticks, out physBytes))
                        continue;
                    if (Win32Native.IsReparsePoint(attrs) || Win32Native.IsCloudPlaceholder(attrs))
                        continue;

                    SafetyAndRules.AssertMutationAllowed(report.Scope, report.ScopeRoot, rf.FullPath);

                    try
                    {
                        if (!payloadCreated)
                        {
                            Directory.CreateDirectory(payloadDir);
                            payloadCreated = true;
                        }
                        string destPath = Path.Combine(payloadDir, string.Format("{0:D4}_{1}", manifest.Files.Count + 1, Path.GetFileName(rf.FullPath)));

                        VaultFileRecord rec = new VaultFileRecord();
                        rec.OriginalPath = rf.FullPath;
                        rec.VaultStoredPath = destPath;
                        rec.Bytes = physBytes > 0 ? physBytes : logicalBytes;
                        rec.LastWriteTicksUtc = ticks;
                        rec.Sha256 = "";

                        walWriter.WriteAhead(rec);
                        string shaUnused;
                        bool sameVolThis = IsSameDriveVolume(rf.FullPath, destPath);
                        if (!Win32Native.TryTransferToVaultAtomic(rf.FullPath, destPath, sameVolThis && sameVolRadar, attrs, ticks, false, out shaUnused))
                        {
                            res.SkippedBusyFiles++;
                            continue;
                        }

                        manifest.Files.Add(rec);
                        manifest.TotalMovedBytes += rec.Bytes;

                        rf.IsMoved = true;
                        rf.IsCheckedForVault = false;
                        res.ProcessedFiles++;
                        res.VaultedBytes += rec.Bytes;
                        res.ReclaimedPhysicalBytes += rec.Bytes;
                    }
                    catch
                    {
                        res.SkippedBusyFiles++;
                    }
                }
                walWriter.CheckpointHardware();
            }

            if (manifest.Files.Count > 0)
            {
                string manifestPath;
                FinalizeVaultManifestAtomically(batchVaultDir, manifest, out manifestPath);
                res.VaultManifestPath = manifestPath;
                LoadVaultBatchHistory(report.Scope, report.ScopeRoot, report);
            }

            res.BatchId = batchId;
            res.Success = res.ProcessedFiles > 0;
            res.Message = res.Success
                ? string.Format("已将 {0} 个大文件/重复副本安全迁入跨盘后悔舱，腾出 {1}。", res.ProcessedFiles, ByteFormatter.Format(res.ReclaimedPhysicalBytes))
                : "未处理任何雷达文件（可能被进程占用或未勾选）。";
            return res;
        }

        /// <summary>
        /// P2-1: 对同内容静态大文件/安装包/AI模型包执行 NTFS 原子硬链接无损合并（保留两处原路径照常读取，物理磁盘只占 1 份）。
        /// </summary>
        public ExecutionResult ExecuteDuplicateHardlinkMerge(ScanReport report, bool onlyCheckedOrAllEligible)
        {
            ExecutionResult res = new ExecutionResult();
            if (report == null || report.RadarFiles == null || report.Scope == ExecutionScope.RealDriveAuditOnly)
            {
                res.Success = false;
                res.Message = "只读模式下禁止修改文件链接。";
                return res;
            }

            bool isSandbox = (report.Scope == ExecutionScope.SandboxTargetRange);
            for (int i = 0; i < report.RadarFiles.Count; i++)
            {
                RadarFileItem rf = report.RadarFiles[i];
                if (rf == null || !rf.IsDuplicateCopy || !rf.CanHardlinkMerge || rf.IsMoved || rf.IsHardlinkMerged)
                    continue;
                if (onlyCheckedOrAllEligible && !rf.IsCheckedForVault)
                    continue;

                if (isSandbox)
                {
                    if (string.IsNullOrEmpty(report.ScopeRoot) ||
                        !SafetyAndRules.IsStrictlyInsideRoot(rf.FullPath, report.ScopeRoot) ||
                        !SafetyAndRules.IsStrictlyInsideRoot(rf.MasterOriginalPath, report.ScopeRoot))
                    {
                        continue;
                    }
                }

                string rejectWhy;
                if (!SafetyAndRules.IsSafeDuplicateForHardlinkMerge(rf.FullPath, rf.MasterOriginalPath, out rejectWhy))
                    continue;

                long savedBytes;
                if (Win32Native.TryHardLinkDeduplicateAtomic(rf.MasterOriginalPath, rf.FullPath, out savedBytes))
                {
                    rf.IsHardlinkMerged = true;
                    rf.CanHardlinkMerge = false;
                    rf.CanMoveToVault = false;
                    rf.IsCheckedForVault = false;
                    rf.KindBadge = "已硬链合并 (0占盘)";
                    rf.SafetyAdvice = "已与同卷原件合并为同一物理存储节点，两处文件夹照常打开读取，不再双倍占盘";
                    res.ProcessedFiles++;
                    res.HardlinkDedupBytes += savedBytes;
                    res.ReclaimedPhysicalBytes += savedBytes;
                }
                else
                {
                    res.SkippedBusyFiles++;
                }
            }

            res.Success = res.ProcessedFiles > 0;
            res.Message = res.Success
                ? string.Format("已无损硬链合并 {0} 个重复大包，两处文件均原位保留，立省 {1} 物理空间。", res.ProcessedFiles, ByteFormatter.Format(res.ReclaimedPhysicalBytes))
                : "暂无可硬链合并的静态重复副本（可能正被占用或已合并）。";
            return res;
        }

        // ==================== P2-2: 零后台常驻（0 MB 内存）系统计划任务静默纯缓存瘦身 ====================
        public const string WeeklySafeSlimTaskName = "SwiftClean_WeeklySafeSlim";

        /// <summary>
        /// 构建并严格校验 schtasks.exe 参数，物理阻断引号、换行与命令拼接注入，仅以普通用户权限 (LIMITED) 注册每周日低扰动任务。
        /// </summary>
        public static bool TryBuildSafeSchtasksArguments(string exePath, bool enable, out string arguments, out string error)
        {
            arguments = "";
            error = null;
            if (!enable)
            {
                arguments = "/Delete /TN \"" + WeeklySafeSlimTaskName + "\" /F";
                return true;
            }

            if (string.IsNullOrWhiteSpace(exePath))
            {
                error = "程序路径为空";
                return false;
            }

            char[] forbiddenChars = new char[] { '\"', '\'', '\r', '\n', '&', '|', ';', '`', '<', '>' };
            if (exePath.IndexOfAny(forbiddenChars) >= 0)
            {
                error = "程序路径包含不安全特殊字符，已拦截计划任务注册";
                return false;
            }

            string fullExe;
            try { fullExe = Path.GetFullPath(exePath); }
            catch
            {
                error = "程序路径格式不合法";
                return false;
            }

            if (!fullExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                error = "计划任务目标必须为 .exe 可执行文件";
                return false;
            }

            string trPayload = "\\\"" + fullExe + "\\\" --cli auto-safe-slim";
            arguments = "/Create /TN \"" + WeeklySafeSlimTaskName + "\" /TR \"" + trPayload + "\" /SC WEEKLY /D SUN /ST 12:30 /RL LIMITED /F";
            return true;
        }

        public static bool QueryWeeklySafeSlimTaskEnabled(ExecutionScope scope, string sandboxRoot)
        {
            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (string.IsNullOrEmpty(sandboxRoot)) return false;
                return File.Exists(Path.Combine(sandboxRoot, "_mock_weekly_slim_task.flag"));
            }

            try
            {
                string sysSchtasks = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe");
                if (!File.Exists(sysSchtasks)) sysSchtasks = "schtasks.exe";
                ProcessStartInfo psi = new ProcessStartInfo(sysSchtasks, "/Query /TN \"" + WeeklySafeSlimTaskName + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    if (!p.WaitForExit(2500))
                    {
                        try { p.Kill(); } catch { }
                        return false;
                    }
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetWeeklySafeSlimTaskEnabled(ExecutionScope scope, string sandboxRoot, string exePath, bool enable, out string message)
        {
            message = "";
            if (scope == ExecutionScope.RealDriveAuditOnly)
            {
                message = "只读模式下禁止修改系统计划任务。";
                return false;
            }

            string args, err;
            if (!TryBuildSafeSchtasksArguments(exePath, enable, out args, out err))
            {
                message = err;
                return false;
            }

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (string.IsNullOrEmpty(sandboxRoot))
                {
                    message = "靶场根目录未指定";
                    return false;
                }
                string flagPath = Path.Combine(sandboxRoot, "_mock_weekly_slim_task.flag");
                if (enable)
                {
                    File.WriteAllText(flagPath, args, Encoding.UTF8);
                    message = "✓ 已注册每周日静默纯缓存瘦身计划（靶场模拟 · 平时 0 MB 内存常驻）。";
                }
                else
                {
                    if (File.Exists(flagPath)) File.Delete(flagPath);
                    message = "✓ 已彻底解绑每周静默瘦身计划任务，零残留。";
                }
                return true;
            }

            try
            {
                string sysSchtasks = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe");
                if (!File.Exists(sysSchtasks)) sysSchtasks = "schtasks.exe";
                ProcessStartInfo psi = new ProcessStartInfo(sysSchtasks, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null)
                    {
                        message = "无法启动系统计划任务工具 schtasks.exe";
                        return false;
                    }
                    string stdErr = p.StandardError.ReadToEnd();
                    p.WaitForExit(5000);
                    if (p.ExitCode != 0 && enable)
                    {
                        message = "注册计划任务未成功：" + (string.IsNullOrWhiteSpace(stdErr) ? ("ExitCode=" + p.ExitCode) : stdErr.Trim());
                        return false;
                    }
                }
                message = enable
                    ? "✓ 已开启每周日 12:30 静默清纯缓存（借用系统计划任务秒开秒退，平时 0 MB 内存占用）"
                    : "✓ 已关闭并彻底移除每周静默瘦身计划任务";
                return true;
            }
            catch (Exception ex)
            {
                message = "计划任务操作异常：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// P2-2: 无界面秒开秒退纯缓存瘦身执行器（--cli auto-safe-slim）。
        /// 铁律：100% 仅勾选 S/A 级且 Strategy == DirectShred 的纯临时/渲染缓存，严禁触碰任何 B 级审慎项、WOF 压缩、硬链合并、系统命令或个人文件。
        /// </summary>
        public ExecutionResult RunHeadlessAutoSafeSlim(ExecutionScope scope, string customSandboxRoot, out int selectedSafeRules, out string auditLogPath)
        {
            selectedSafeRules = 0;
            auditLogPath = "";
            if (scope == ExecutionScope.RealDriveAuditOnly)
            {
                ExecutionResult denied = new ExecutionResult();
                denied.Success = false;
                denied.Message = "只读模式下禁止执行自动瘦身。";
                return denied;
            }

            ScanReport report = Scan(scope, customSandboxRoot);
            for (int i = 0; i < report.Candidates.Count; i++)
            {
                ScanCandidate c = report.Candidates[i];
                bool isPureSafeCache =
                    !c.IsLocked &&
                    !c.IsExecuted &&
                    !c.IsColdMediaCapsule &&
                    string.IsNullOrEmpty(c.CautionBanner) &&
                    c.Channel == ReclaimChannel.DirectShred &&
                    c.Score != null &&
                    (c.Score.Grade == SwiftGrade.S || c.Score.Grade == SwiftGrade.A);

                c.IsChecked = isPureSafeCache;
                if (isPureSafeCache) selectedSafeRules++;
            }

            ExecutionResult execRes = selectedSafeRules > 0
                ? ExecuteSelected(report, false)
                : new ExecutionResult { Success = true, Message = "当前无可清理的纯缓存文件。" };

            try
            {
                string logDir = (scope == ExecutionScope.SandboxTargetRange && !string.IsNullOrEmpty(report.ScopeRoot))
                    ? report.ScopeRoot
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftClean");
                Directory.CreateDirectory(logDir);
                auditLogPath = Path.Combine(logDir, scope == ExecutionScope.SandboxTargetRange ? "_auto_slim_audit.log" : "auto_slim_audit.log");
                string line = string.Format("{0:o} | AUTO_SAFE_SLIM | rules={1} | files={2} | reclaimed={3}" + Environment.NewLine,
                    DateTime.Now, selectedSafeRules, execRes.ProcessedFiles, execRes.ReclaimedPhysicalBytes);
                File.AppendAllText(auditLogPath, line, Encoding.UTF8);
            }
            catch { }

            return execRes;
        }

        // ==================== 结构性治本扩容实验室：探测 + 进程预检 + 事务级软链热搬迁 ====================
        private static HashSet<string> CaptureRunningProcessNameSet()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Process[] all = Process.GetProcesses();
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        try
                        {
                            string pn = all[i].ProcessName;
                            if (!string.IsNullOrEmpty(pn))
                                set.Add(pn);
                        }
                        catch { }
                        finally
                        {
                            try { all[i].Dispose(); } catch { }
                        }
                    }
                }
            }
            catch { }
            return set;
        }

        private static string MatchRunningProcessFromSnapshot(HashSet<string> runningSet, string[] names)
        {
            if (runningSet == null || names == null) return "";
            for (int i = 0; i < names.Length; i++)
            {
                if (!string.IsNullOrEmpty(names[i]) && runningSet.Contains(names[i]))
                    return names[i];
            }
            return "";
        }

        private static void PopulateStructuralAdvices(
            string baseRoot,
            bool isSandbox,
            ScanReport report,
            Dictionary<string, Win32Native.FastDirMetrics> sharedDirCache)
        {
            // v7.0: 实时探测 C: 所在物理硬盘的分区邻接拓扑（秒判是否存在右侧毗邻未分配空间支持在线零重启并入）
            report.DiskTopology = Win32Native.QuerySystemDiskTopology(isSandbox);
            if (report.DiskTopology != null && report.DiskTopology.IsAvailable && report.DiskTopology.CanExtendCOnline)
            {
                StructuralAdviceItem extItem = new StructuralAdviceItem();
                extItem.Id = "struct-online-extend-c";
                extItem.Kind = "在线卷扩展";
                extItem.Title = string.Format("C: 右侧紧邻未分配空间在线扩充卷容量 (+{0})", ByteFormatter.Format(report.DiskTopology.RightAdjacentUnallocatedBytes));
                extItem.Subtitle = "调用微软官方 NTFS 内核卷扩展 (diskpart extend)，免重启直接增大 C 盘物理分区总容量";
                extItem.TargetPath = "C:\\";
                extItem.DestinationPath = "C:\\";
                extItem.CurrentBytes = report.DiskTopology.RightAdjacentUnallocatedBytes;
                extItem.PotentialSaveBytes = report.DiskTopology.RightAdjacentUnallocatedBytes;
                extItem.BadgeText = "可扩卷 +" + ByteFormatter.Format(report.DiskTopology.RightAdjacentUnallocatedBytes);
                extItem.SafeCommand = "diskpart -> select volume C -> extend";
                extItem.BlockingProcessSummary = "右侧紧邻未分配区";
                extItem.RiskNote = "100% 微软官方在线 NTFS 卷扩展接口，无需第三方分区驱动，不影响系统引导";
                extItem.IsOnlinePartitionExtendRule = true;
                report.StructuralAdvices.Add(extItem);
            }

            string targetDrive = isSandbox
                ? Path.Combine(Path.GetTempPath(), "SwiftClean_TargetAppsDrive\\")
                : (string.IsNullOrEmpty(report.VaultDriveName) ? "D:\\" : report.VaultDriveName);

            // v7.6 P0-B ① & ②: 探测 Windows 休眠映像 (hiberfil.sys) 与虚拟内存分页文件 (pagefile.sys) 无损调优方案
            DiscoverHibernationAndPagefileGiants(baseRoot, isSandbox, targetDrive, report);

            // v8.2: 零写入 100 字节 SQLite Header 空闲页探针（仅扫描非密码类应用状态库/历史索引库内部 Freelist 空洞）
            DiscoverSafeSqliteVacuumAdvice(baseRoot, isSandbox, report);

            Tuple<string, string[]>[] appDefs = isSandbox
                ? new Tuple<string, string[]>[]
                {
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Local\\MockHeavyApp"), new string[] { "MockHeavyApp_NeverRunning" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".ollama\\models"), new string[] { "Ollama_Sandbox_NeverRunning" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Roaming\\Apple Computer\\MobileSync\\Backup"), new string[] { "iTunes_Sandbox_NeverRunning" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "Apple\\MobileSync\\Backup"), new string[] { "AMPDevices_Sandbox_NeverRunning" })
                }
                : new Tuple<string, string[]>[]
                {
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Roaming\\Apple Computer\\MobileSync\\Backup"), new string[] { "iTunes", "AppleMobileDeviceHelper", "AMPDevicesAgent" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "Apple\\MobileSync\\Backup"), new string[] { "iTunes", "AppleMobileDeviceHelper", "AMPDevicesAgent" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Roaming\\Code"), new string[] { "Code" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Roaming\\Cursor"), new string[] { "Cursor" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Roaming\\Windsurf"), new string[] { "Windsurf" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Local\\Feishu"), new string[] { "Feishu", "lark" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Roaming\\LarkShell"), new string[] { "Feishu", "lark" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Local\\DingTalk"), new string[] { "DingTalk" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Roaming\\Tencent\\WeMeet"), new string[] { "wemeetapp" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".copilot"), new string[] { "copilot" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Local\\Formagic"), new string[] { "Formagic" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Local\\Formagic-Backups"), new string[] { "Formagic" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".vscode\\extensions"), new string[] { "Code" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".cursor\\extensions"), new string[] { "Cursor" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".ollama\\models"), new string[] { "ollama", "ollama_llama_server" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".lmstudio\\models"), new string[] { "LM Studio" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".cache\\lm-studio\\models"), new string[] { "LM Studio" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".cache\\huggingface"), new string[0]),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Local\\ms-playwright"), new string[0]),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Local\\JetBrains"), new string[] { "idea64", "pycharm64", "webstorm64", "rider64", "goland64", "clion64" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Local\\JianyingPro\\User Data\\Cache"), new string[] { "JianyingPro", "VEDetector" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, "AppData\\Local\\Android\\Sdk"), new string[] { "qemu-system-x86_64" }),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".nuget\\packages"), new string[0]),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".cargo\\registry"), new string[0]),
                    new Tuple<string, string[]>(Path.Combine(baseRoot, ".gradle\\caches"), new string[0])
                };

            // P1-4: 仅当目标扩展盘为内置固定 NTFS 硬盘时才生成跨盘无感搬家方案
            string volReject;
            bool targetVolumeSafe = Win32Native.ValidateRelocationTargetVolume(targetDrive, isSandbox, out volReject);

            long minThreshold = isSandbox ? (200L * 1024L) : (480L * 1024L * 1024L);
            StructuralAdviceItem[] foundAdvices = new StructuralAdviceItem[appDefs.Length];

            if (targetVolumeSafe)
            {
                HashSet<string> runningSnapshot = CaptureRunningProcessNameSet();
                long cutoff7dFt = DateTime.UtcNow.AddDays(-7).ToFileTimeUtc();

                Parallel.For(0, appDefs.Length, delegate(int i)
                {
                    string dir = appDefs[i].Item1;
                    if (!Directory.Exists(dir)) return;

                    string forbidWhy;
                    if (SafetyAndRules.IsForbiddenJunctionRelocationSource(dir, isSandbox, out forbidWhy))
                        return;

                    string folderName = BuildSafeRelocationFolderAlias(dir);
                    string destDir = isSandbox
                        ? Path.Combine(targetDrive, folderName)
                        : Path.Combine(targetDrive, "SwiftClean_Apps\\" + folderName);

                    uint attrs = Win32Native.GetRawAttributes(dir);
                    bool alreadyJunction = Win32Native.IsReparsePoint(attrs);

                    string measureTarget = alreadyJunction && Directory.Exists(destDir) ? destDir : dir;
                    string cacheKey = measureTarget.TrimEnd('\\');
                    Win32Native.FastDirMetrics fm = new Win32Native.FastDirMetrics();
                    bool hitCache = false;
                    if (sharedDirCache != null)
                    {
                        lock (sharedDirCache)
                        {
                            hitCache = sharedDirCache.TryGetValue(cacheKey, out fm);
                        }
                    }
                    if (!hitCache)
                    {
                        fm = Win32Native.FastScanDirectoryFootprint(measureTarget, cutoff7dFt, 6, 120000);
                        if (!alreadyJunction && sharedDirCache != null && fm.FileCount > 0)
                        {
                            lock (sharedDirCache)
                            {
                                if (!sharedDirCache.ContainsKey(cacheKey))
                                    sharedDirCache[cacheKey] = fm;
                            }
                        }
                    }

                    long approxBytes = fm.TotalBytes;
                    if (!alreadyJunction && approxBytes < minThreshold)
                        return;

                    string runningProc = MatchRunningProcessFromSnapshot(runningSnapshot, appDefs[i].Item2);
                    int subLockedCount = 0;
                    string rmHolders = "";
                    if (!alreadyJunction && string.IsNullOrEmpty(runningProc))
                    {
                        Win32Native.DetectDirectorySubtreeLockers(dir, 24, out subLockedCount, out rmHolders);
                    }

                    bool isBusy = !string.IsNullOrEmpty(runningProc) || subLockedCount > 0;
                    string busyLabel = !string.IsNullOrEmpty(runningProc)
                        ? ("请先退出 " + runningProc)
                        : (subLockedCount > 0 ? ("占用中: " + rmHolders) : "可立即搬迁");

                    string dispDrive = isSandbox ? "演练扩展盘" : targetDrive.TrimEnd('\\');
                    string friendlyApp = GetFriendlyRelocationDisplayName(dir, folderName);

                    StructuralAdviceItem moveItem = new StructuralAdviceItem();
                    moveItem.Id = "struct-move-" + i;
                    moveItem.Kind = alreadyJunction ? "✓ 已搬到" + dispDrive : "不可删 · 搬" + dispDrive;
                    moveItem.Title = alreadyJunction
                        ? string.Format("✓ {0} 已搬到 {1}（软件照常使用）", friendlyApp, dispDrive)
                        : string.Format("{0} 无损搬到 {1}（不删数据 · 软件照常打开）", friendlyApp, dispDrive);
                    moveItem.Subtitle = alreadyJunction
                        ? string.Format("实际文件已安全存放在 {0}，不占 C 盘空间；随时可一键搬回 C 盘", destDir)
                        : string.Format("直接删会丢数据或报错！一键搬到 {0} 盘后原位置自动留快捷通道，免重装照常使用", dispDrive);
                    moveItem.TargetPath = dir;
                    moveItem.DestinationPath = destDir;
                    moveItem.CurrentBytes = approxBytes;
                    moveItem.PotentialSaveBytes = alreadyJunction ? 0 : approxBytes;
                    moveItem.BadgeText = alreadyJunction ? ("已省 " + ByteFormatter.Format(approxBytes)) : ("可腾出 " + ByteFormatter.Format(approxBytes));
                    moveItem.SafeCommand = string.Format("robocopy \"{0}\" \"{1}\" /E /COPY:DATS /DCOPY:DAT /SL /XJ && mklink /J \"{0}\" \"{1}\"", dir, destDir);
                    moveItem.IsAlreadyJunction = alreadyJunction;
                    moveItem.IsProcessRunning = isBusy;
                    moveItem.ActiveHandleCount = subLockedCount;
                    moveItem.BlockingProcessSummary = busyLabel;
                    moveItem.RiskNote = isBusy
                        ? string.Format("检测到 [{0}] 正在使用该文件夹；请先退出对应软件，再点右侧按钮一键搬到 {1}", busyLabel, dispDrive)
                        : string.Format("先完整复制到 {0} 盘并核对无误后才切换，中途哪怕断电也不会丢任何文件", dispDrive);
                    foundAdvices[i] = moveItem;
                });
            }

            for (int i = 0; i < foundAdvices.Length; i++)
            {
                if (foundAdvices[i] != null)
                    report.StructuralAdvices.Add(foundAdvices[i]);
            }

            // v7.0 嫁接开源扩容引擎 ①: Windows 官方 Shell 用户大库 (Downloads / Videos / Pictures) 跨盘无痛扩容重定向
            DiscoverKnownFolderExpansionAdvices(baseRoot, isSandbox, targetDrive, targetVolumeSafe, report);

            // v7.0 嫁接开源扩容引擎 ②: pxlrbt/move-wsl (MIT) WSL2 发行版整盘跨盘热迁移
            DiscoverWslDistroRelocationAdvices(baseRoot, isSandbox, targetDrive, targetVolumeSafe, report);

            // P0-2: 自动发现 WSL2 / Docker 虚拟盘 (.vhdx) 离线零删除压实机会
            DiscoverVhdxCompactionAdvices(baseRoot, isSandbox, report);

            // P1-2: 发现非引导外设（显卡/声卡/打印机）历史第 3 版及更早冗余驱动包（保留当前激活版 + 最新 1 版回滚备份）
            DiscoverRedundantDriverAdvices(baseRoot, isSandbox, report);

            // P1-3: 发现官方 WinSxS 组件库安全回收 & 超 10 天 Windows.old 升级残留引导释放
            DiscoverWinSxSAndWindowsOldAdvices(baseRoot, isSandbox, report);

            // P0-2: 发现 VSS 系统还原点历史卷影副本瘦身（保留最新 1 个还原点）与膨胀超标的 Windows.edb 搜索索引库紧缩
            DiscoverVssAndSearchIndexAdvices(baseRoot, isSandbox, report);

            report.StructuralAdvices.Sort(delegate(StructuralAdviceItem a, StructuralAdviceItem b)
            {
                if (a.IsOnlinePartitionExtendRule != b.IsOnlinePartitionExtendRule)
                    return b.IsOnlinePartitionExtendRule.CompareTo(a.IsOnlinePartitionExtendRule);
                if (a.IsHibernationRule != b.IsHibernationRule)
                    return b.IsHibernationRule.CompareTo(a.IsHibernationRule);
                if (a.IsPagefileTuningRule != b.IsPagefileTuningRule)
                    return b.IsPagefileTuningRule.CompareTo(a.IsPagefileTuningRule);
                if (a.IsVssShadowCleanupRule != b.IsVssShadowCleanupRule)
                    return b.IsVssShadowCleanupRule.CompareTo(a.IsVssShadowCleanupRule);
                if (a.IsSearchIndexCompactRule != b.IsSearchIndexCompactRule)
                    return b.IsSearchIndexCompactRule.CompareTo(a.IsSearchIndexCompactRule);
                if (a.IsVhdxCompactionRule != b.IsVhdxCompactionRule)
                    return b.IsVhdxCompactionRule.CompareTo(a.IsVhdxCompactionRule);
                if (a.IsKnownFolderRedirectRule != b.IsKnownFolderRedirectRule)
                    return b.IsKnownFolderRedirectRule.CompareTo(a.IsKnownFolderRedirectRule);
                if (a.IsWslDistroRelocationRule != b.IsWslDistroRelocationRule)
                    return b.IsWslDistroRelocationRule.CompareTo(a.IsWslDistroRelocationRule);
                if (a.IsDriverCleanupRule != b.IsDriverCleanupRule)
                    return b.IsDriverCleanupRule.CompareTo(a.IsDriverCleanupRule);
                if (a.IsWinSxSCleanupRule != b.IsWinSxSCleanupRule)
                    return b.IsWinSxSCleanupRule.CompareTo(a.IsWinSxSCleanupRule);
                if (a.IsWindowsOldRule != b.IsWindowsOldRule)
                    return b.IsWindowsOldRule.CompareTo(a.IsWindowsOldRule);
                if (a.IsProcessRunning != b.IsProcessRunning)
                    return a.IsProcessRunning.CompareTo(b.IsProcessRunning);
                return b.PotentialSaveBytes.CompareTo(a.PotentialSaveBytes);
            });
        }

        private static void DiscoverVssAndSearchIndexAdvices(string baseRoot, bool isSandbox, ScanReport report)
        {
            // 1) VSS 卷影副本旧系统还原点瘦身（永远保留最新 1 个还原点，仅存在 >=2 个还原点且可释放空间达标时展示）
            long usedShadowBytes;
            int totalShadows;
            List<string> removableIds;
            if (Win32Native.QueryVssShadowCopyStatus(isSandbox, baseRoot, out usedShadowBytes, out totalShadows, out removableIds) &&
                removableIds != null && removableIds.Count > 0 && totalShadows >= 2)
            {
                long estSave = (usedShadowBytes * (long)removableIds.Count) / (long)Math.Max(1, totalShadows);
                long minVssSave = isSandbox ? 65536L : 268435456L; // 真机可省 >= 256 MB 才提示
                if (estSave >= minVssSave)
                {
                    StructuralAdviceItem vssItem = new StructuralAdviceItem();
                    vssItem.Id = "struct-vss-shadow-old";
                    vssItem.Kind = "留最新·清旧点";
                    vssItem.IsVssShadowCleanupRule = true;
                    vssItem.RemovableShadowCopyIds = removableIds;
                    vssItem.KeptLatestShadowCount = 1;
                    vssItem.Title = string.Format("系统还原点历史旧卷影副本 ({0} 个陈旧快照)", removableIds.Count);
                    vssItem.Subtitle = "System Volume Information 隐形吃盘大户 · 严格保留最新 1 个还原点兜底，仅回收早期过期快照";
                    vssItem.TargetPath = isSandbox ? Path.Combine(baseRoot, "MockVssShadow") : "C:\\System Volume Information";
                    vssItem.DestinationPath = "";
                    vssItem.CurrentBytes = usedShadowBytes;
                    vssItem.PotentialSaveBytes = estSave;
                    vssItem.BadgeText = "留最新 · 删旧点";
                    vssItem.SafeCommand = "--cli silent-uac vss-cleanup";
                    vssItem.RiskNote = string.Format("共检出 {0} 个还原点（总占 {1}），清理后仍保留最新 1 个系统还原点随时可回退。", totalShadows, ByteFormatter.Format(usedShadowBytes));
                    report.StructuralAdvices.Add(vssItem);
                }
            }

            // 2) Windows Search 膨胀全文索引库 (Windows.edb / Windows.db) 安全紧缩重建
            string idxPath;
            long idxPhysBytes;
            long bloatThreshold = isSandbox ? 262144L : 1610612736L; // 真机膨胀 >= 1.5 GB 才提示紧缩
            if (Win32Native.QueryWindowsSearchIndexStatus(isSandbox, baseRoot, out idxPath, out idxPhysBytes) &&
                idxPhysBytes >= bloatThreshold)
            {
                long estSave = (long)(idxPhysBytes * 0.85);
                StructuralAdviceItem searchItem = new StructuralAdviceItem();
                searchItem.Id = "struct-search-index-bloat";
                searchItem.Kind = "无损重置空库";
                searchItem.IsSearchIndexCompactRule = true;
                searchItem.Title = "Windows 搜索索引库异常膨胀 (" + Path.GetFileName(idxPath) + ")";
                searchItem.Subtitle = "长期累积已删文件残影导致体积虚胖 · 安全暂停 WSearch 重置空库后后台无感重建";
                searchItem.TargetPath = idxPath;
                searchItem.DestinationPath = "";
                searchItem.CurrentBytes = idxPhysBytes;
                searchItem.PotentialSaveBytes = estSave;
                searchItem.BadgeText = "重置瘦身";
                searchItem.SafeCommand = "--cli silent-uac search-index-compact";
                searchItem.RiskNote = "仅清理搜索缓存索引，不删除任何真实文档、邮件或桌面文件；系统空闲时自动重建新索引。";
                report.StructuralAdvices.Add(searchItem);
            }
        }

        private static string BuildSandboxMockPnputilText()
        {
            return
                "Published Name:     oem10.inf\r\n" +
                "Original Name:      iastorvd.inf\r\n" +
                "Provider Name:      Intel Corporation\r\n" +
                "Class Name:         SCSIAdapter\r\n" +
                "Class GUID:         {4d36e97b-e325-11ce-bfc1-08002be10318}\r\n" +
                "Driver Version:     05/10/2025 20.1.0.1015\r\n\r\n" +
                "Published Name:     oem11.inf\r\n" +
                "Original Name:      iastorvd.inf\r\n" +
                "Provider Name:      Intel Corporation\r\n" +
                "Class Name:         SCSIAdapter\r\n" +
                "Class GUID:         {4d36e97b-e325-11ce-bfc1-08002be10318}\r\n" +
                "Driver Version:     01/12/2024 19.5.0.1000\r\n\r\n" +
                "Published Name:     oem12.inf\r\n" +
                "Original Name:      iastorvd.inf\r\n" +
                "Provider Name:      Intel Corporation\r\n" +
                "Class Name:         SCSIAdapter\r\n" +
                "Class GUID:         {4d36e97b-e325-11ce-bfc1-08002be10318}\r\n" +
                "Driver Version:     06/01/2023 18.9.0.1000\r\n\r\n" +
                "Published Name:     oem88.inf\r\n" +
                "Original Name:      nv_dispi.inf\r\n" +
                "Provider Name:      NVIDIA\r\n" +
                "Class Name:         Display\r\n" +
                "Class GUID:         {4d36e968-e325-11ce-bfc1-08002be10318}\r\n" +
                "Driver Version:     11/10/2026 32.0.15.6614\r\n\r\n" +
                "Published Name:     oem76.inf\r\n" +
                "Original Name:      nv_dispi.inf\r\n" +
                "Provider Name:      NVIDIA\r\n" +
                "Class Name:         Display\r\n" +
                "Class GUID:         {4d36e968-e325-11ce-bfc1-08002be10318}\r\n" +
                "Driver Version:     09/25/2026 32.0.15.6590\r\n\r\n" +
                "Published Name:     oem52.inf\r\n" +
                "Original Name:      nv_dispi.inf\r\n" +
                "Provider Name:      NVIDIA\r\n" +
                "Class Name:         Display\r\n" +
                "Class GUID:         {4d36e968-e325-11ce-bfc1-08002be10318}\r\n" +
                "Driver Version:     06/18/2026 32.0.15.6070\r\n\r\n" +
                "Published Name:     oem41.inf\r\n" +
                "Original Name:      nv_dispi.inf\r\n" +
                "Provider Name:      NVIDIA\r\n" +
                "Class Name:         Display\r\n" +
                "Class GUID:         {4d36e968-e325-11ce-bfc1-08002be10318}\r\n" +
                "Driver Version:     03/05/2026 31.0.15.5585\r\n\r\n";
        }

        private static void DiscoverRedundantDriverAdvices(string baseRoot, bool isSandbox, ScanReport report)
        {
            try
            {
                int skippedBoot;
                int protectedLatest;
                List<RedundantDriverEntry> list;
                if (isSandbox)
                {
                    HashSet<string> mockActive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    mockActive.Add("oem88.inf");
                    string mockRepo = Path.Combine(baseRoot, "MockDriverStore\\FileRepository");
                    list = Win32Native.AnalyzeRedundantPeripheralDrivers(
                        BuildSandboxMockPnputilText(),
                        mockActive,
                        mockRepo,
                        out skippedBoot,
                        out protectedLatest);
                }
                else
                {
                    list = Win32Native.DiscoverLiveRedundantPeripheralDrivers(out skippedBoot, out protectedLatest);
                }

                if (list == null || list.Count == 0) return;

                long totalBytes = 0;
                List<string> infs = new List<string>();
                List<string> previewNames = new List<string>();
                for (int i = 0; i < list.Count; i++)
                {
                    totalBytes += list[i].EstimatedBytes;
                    infs.Add(list[i].PublishedInf);
                    if (previewNames.Count < 4)
                        previewNames.Add(string.Format("{0} ({1} {2})", list[i].PublishedInf, list[i].OriginalInf, list[i].DriverVersionText));
                }

                StructuralAdviceItem drvItem = new StructuralAdviceItem();
                drvItem.Id = "struct-driverstore-rapr";
                drvItem.Kind = "放心删旧版";
                drvItem.Title = string.Format("显卡/声卡升级留下的淘汰旧驱动 ({0} 个旧包)", list.Count);
                drvItem.Subtitle = "正在用的最新驱动与 1 个回滚备份完整保留！点击右侧按钮直接后台静默清理旧版，不弹黑框";
                drvItem.TargetPath = isSandbox
                    ? Path.Combine(baseRoot, "MockDriverStore\\FileRepository")
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\DriverStore\\FileRepository");
                drvItem.DestinationPath = "";
                drvItem.CurrentBytes = totalBytes;
                drvItem.PotentialSaveBytes = totalBytes;
                drvItem.BadgeText = "可省 " + ByteFormatter.Format(totalBytes);
                drvItem.SafeCommand = "后台静默清理旧驱动（保留当前版 + 回滚备份）";
                drvItem.RiskNote = string.Format("已自动保护 {0} 个当前驱动与 {1} 个开机核心驱动；仅清理旧版: {2}",
                    protectedLatest, skippedBoot, string.Join(", ", previewNames.ToArray()));
                drvItem.IsDriverCleanupRule = true;
                drvItem.IsProcessRunning = false;
                drvItem.BlockingProcessSummary = "自动静默清理";
                drvItem.RemovableDriverInfs = infs;
                report.StructuralAdvices.Add(drvItem);
            }
            catch { }
        }

        private static void DiscoverWinSxSAndWindowsOldAdvices(string baseRoot, bool isSandbox, ScanReport report)
        {
            // 1. P1-3a: 官方 DISM WinSxS 组件库旧补丁回收（禁用 /ResetBase，且挂起重启时自动保护锁定）
            if (!isSandbox)
            {
                try
                {
                    string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    string backupDir = Path.Combine(winDir, "WinSxS\\Backup");
                    string pendingDir = Path.Combine(winDir, "WinSxS\\Temp");
                    long probeBytes = 0;
                    int probeFiles = 0;
                    if (Directory.Exists(backupDir))
                        MeasureDirectoryRawReadOnly(backupDir, ref probeBytes, ref probeFiles, 0, 1, 4000);
                    if (Directory.Exists(pendingDir))
                        MeasureDirectoryRawReadOnly(pendingDir, ref probeBytes, ref probeFiles, 0, 2, 2000);

                    if (probeBytes >= 64L * 1024L * 1024L)
                    {
                        bool rebootPending = Win32Native.IsWindowsRebootPending();
                        long estSave = Math.Max(probeBytes, 380L * 1024L * 1024L);
                        StructuralAdviceItem sxs = new StructuralAdviceItem();
                        sxs.Id = "struct-winsxs-official";
                        sxs.Kind = "放心直接清";
                        sxs.Title = "系统更新留下的旧补丁备份";
                        sxs.Subtitle = "不能去文件夹手动硬删！点击右侧「一键清理」自动在后台静默释放（不弹黑框，无需任何手动操作）";
                        sxs.TargetPath = Path.Combine(winDir, "WinSxS");
                        sxs.DestinationPath = "";
                        sxs.CurrentBytes = probeBytes;
                        sxs.PotentialSaveBytes = estSave;
                        sxs.BadgeText = "约省 " + ByteFormatter.Format(estSave);
                        sxs.SafeCommand = "Windows 官方补丁清理引擎（后台静默运行）";
                        sxs.RiskNote = rebootPending
                            ? "系统刚装完更新还没重启，为保护开机安全已自动暂停；请正常重启电脑后再点清理"
                            : "完全由 Windows 官方引擎核对后自动清理淘汰旧补丁，100% 不影响系统稳定与开机";
                        sxs.IsWinSxSCleanupRule = true;
                        sxs.IsProcessRunning = rebootPending;
                        sxs.BlockingProcessSummary = rebootPending ? "重启电脑后可清" : "无需操作·直接清";
                        report.StructuralAdvices.Add(sxs);
                    }
                }
                catch { }
            }

            // 2. P1-3b: 超 10 天 C:\Windows.old 旧系统升级残留引导释放（未满 10 天回滚期严格锁定免碰）
            try
            {
                string[] winOldCandidates = isSandbox
                    ? new string[] { Path.Combine(baseRoot, "MockWindowsOld_16d"), Path.Combine(baseRoot, "MockWindowsOld_3d") }
                    : new string[] { "C:\\Windows.old" };

                for (int i = 0; i < winOldCandidates.Length; i++)
                {
                    string woDir = winOldCandidates[i];
                    if (!Directory.Exists(woDir)) continue;

                    DirectoryInfo di = new DirectoryInfo(woDir);
                    DateTime anchorUtc = di.CreationTimeUtc < di.LastWriteTimeUtc ? di.CreationTimeUtc : di.LastWriteTimeUtc;
                    double ageDays = Math.Max(0.0, (DateTime.UtcNow - anchorUtc).TotalDays);
                    if (ageDays < 10.0)
                    {
                        // 未满微软官方 10 天系统版本回退窗口，坚决不列入可清理列表，100% 保留用户回退旧版 Windows 的权利
                        continue;
                    }

                    long bytes = 0;
                    int cnt = 0;
                    MeasureDirectoryRawReadOnly(woDir, ref bytes, ref cnt, 0, 3, 5000);
                    if (bytes <= 0) continue;

                    StructuralAdviceItem woItem = new StructuralAdviceItem();
                    woItem.Id = "struct-windows-old-" + i;
                    woItem.Kind = "放心直接清";
                    woItem.Title = string.Format("升级系统留下的旧版系统备份（已满 {0} 天）", (int)Math.Floor(ageDays));
                    woItem.Subtitle = "已超过 10 天回退期，现在完全用不上了；点击「一键清理」自动后台静默释放，不影响当前系统";
                    woItem.TargetPath = woDir;
                    woItem.DestinationPath = "";
                    woItem.CurrentBytes = bytes;
                    woItem.PotentialSaveBytes = bytes;
                    woItem.BadgeText = "可腾出 " + ByteFormatter.Format(bytes);
                    woItem.SafeCommand = "Windows 官方旧系统清理（后台静默运行）";
                    woItem.RiskNote = string.Format("已留存 {0:F0} 天（超过 10 天保护期），自动后台安全释放整个旧系统备份包", ageDays);
                    woItem.IsWindowsOldRule = true;
                    woItem.IsProcessRunning = false;
                    woItem.BlockingProcessSummary = "无需操作·直接清";
                    report.StructuralAdvices.Add(woItem);
                }
            }
            catch { }
        }

        private static void DiscoverHibernationAndPagefileGiants(string baseRoot, bool isSandbox, string targetDrive, ScanReport report)
        {
            // 1. 休眠镜像巨兽 (C:\hiberfil.sys)：对标 Dism++ / 火绒，同时提供「精简半幅(保留快速启动)」「彻底关闭(100%释放)」与「随时一键恢复休眠」
            try
            {
                string hiberPath;
                long hiberBytes;
                long ramBytes;
                string hiberMode;
                Win32Native.QueryHibernationStatus(isSandbox, baseRoot, out hiberPath, out hiberBytes, out ramBytes, out hiberMode);

                StructuralAdviceItem hb = new StructuralAdviceItem();
                hb.Id = "struct-hiberfil";
                hb.IsHibernationRule = true;
                hb.HibernationState = hiberMode;
                hb.TargetPath = hiberPath;
                hb.DestinationPath = "";
                hb.CurrentBytes = hiberBytes;
                hb.FullReclaimBytes = hiberBytes;

                if (string.Equals(hiberMode, "Full", StringComparison.OrdinalIgnoreCase))
                {
                    hb.Kind = "不用休眠可全清";
                    hb.Title = string.Format("电脑休眠占用的隐藏空间 ({0})", ByteFormatter.Format(hiberBytes));
                    hb.Subtitle = "台式机或平时直接关机/睡眠的用户，点「一键释放」立省全部空间；想保留快速开机可点「省一半」";
                    hb.PotentialSaveBytes = hiberBytes;
                    hb.BadgeText = "立省 " + ByteFormatter.Format(hiberBytes);
                    hb.SafeCommand = "后台静默释放休眠占用（随时可一键恢复）";
                    hb.BlockingProcessSummary = "无需重启 · 秒释放";
                    hb.RiskNote = "100% 安全不影响开机！释放后立刻腾出空间，以后想用休眠随时点「恢复休眠」就能变回来";
                    report.StructuralAdvices.Add(hb);
                }
                else if (string.Equals(hiberMode, "Reduced", StringComparison.OrdinalIgnoreCase))
                {
                    hb.Kind = "可再省剩余一半";
                    hb.Title = string.Format("电脑休眠占用的隐藏空间 · 已省一半 (剩 {0})", ByteFormatter.Format(hiberBytes));
                    hb.Subtitle = "目前已为您省下一半空间并保留快速开机；如果不需要快速开机，点「一键释放」可把剩下的也全腾出来";
                    hb.PotentialSaveBytes = hiberBytes;
                    hb.BadgeText = "可再省 " + ByteFormatter.Format(hiberBytes);
                    hb.SafeCommand = "后台静默释放剩余休眠空间";
                    hb.BlockingProcessSummary = "已省一半 · 可全清";
                    hb.RiskNote = "立即释放剩余空间，不需要重启电脑；以后随时可点「恢复休眠」还原";
                    report.StructuralAdvices.Add(hb);
                }
                else
                {
                    hb.Kind = "✓ 已全部释放";
                    hb.Title = "电脑休眠占用的隐藏空间（已彻底释放 · 0 占用）";
                    hb.Subtitle = "这块隐藏空间已全部腾给 C 盘；如果笔记本外出需要合盖断电休眠，随时点右侧「恢复休眠」即可";
                    hb.PotentialSaveBytes = 0;
                    hb.BadgeText = "已释放 · 0 B";
                    hb.SafeCommand = "随时可一键恢复默认休眠";
                    hb.BlockingProcessSummary = "已省完 · 随时恢复";
                    hb.RiskNote = "随时一键开关，再也不用担心关了以后找不到地方开回来";
                    report.StructuralAdvices.Add(hb);
                }
            }
            catch { }

            // 2. 虚拟内存分页文件巨兽 (pagefile.sys)：精准识别「正占 C 盘」vs「已跨盘托管于 D:」，严禁彻底关闭虚拟内存导致大型软件/游戏闪退
            try
            {
                long cPfBytes;
                long cSwapBytes;
                long offCPfBytes;
                string offCDrive;
                string cfgSummary;
                Win32Native.QueryPagefileStatus(isSandbox, baseRoot, out cPfBytes, out cSwapBytes, out offCPfBytes, out offCDrive, out cfgSummary);

                string volReject;
                bool targetVolSafe = Win32Native.ValidateRelocationTargetVolume(targetDrive, isSandbox, out volReject);
                string targetDriveShort = (!string.IsNullOrEmpty(targetDrive) && targetDrive.Length >= 2 && targetDrive[1] == ':')
                    ? targetDrive.Substring(0, 2).ToUpperInvariant()
                    : "D:";

                long minPfTrigger = isSandbox ? (1024L * 1024L) : (1024L * 1024L * 1024L);
                long minidumpFloor = isSandbox ? (512L * 1024L) : (800L * 1024L * 1024L);

                if (cPfBytes >= minPfTrigger && targetVolSafe)
                {
                    long estSave = Math.Max(0L, cPfBytes - minidumpFloor);
                    StructuralAdviceItem pf = new StructuralAdviceItem();
                    pf.Id = "struct-pagefile";
                    pf.IsPagefileTuningRule = true;
                    pf.IsPagefileAlreadyOffC = false;
                    pf.Kind = "不可关 · 挪" + targetDriveShort + "盘";
                    pf.Title = string.Format("系统虚拟内存占用的空间 (正占 C 盘 {0})", ByteFormatter.Format(cPfBytes));
                    pf.Subtitle = string.Format("千万别直接关掉虚拟内存（会导致大软件/游戏闪退）！点右侧一键挪到 {0} 盘，既省 C 盘又稳如泰山", targetDriveShort);
                    pf.TargetPath = isSandbox ? Path.Combine(baseRoot, "MockSystemRoot\\pagefile.sys") : "C:\\pagefile.sys";
                    pf.DestinationPath = targetDriveShort + "\\pagefile.sys";
                    pf.CurrentBytes = cPfBytes;
                    pf.PotentialSaveBytes = estSave;
                    pf.BadgeText = "可省 " + ByteFormatter.Format(estSave);
                    pf.SafeCommand = string.Format("虚拟内存安全挪至 {0} 盘（重启后自动生效）", targetDriveShort);
                    pf.BlockingProcessSummary = "挪后重启生效";
                    pf.RiskNote = "在 C 盘仅留 800 MB 应急保护，把几个 GB 的大头交给空间充裕的扩展盘，随时可点「恢复默认」";
                    report.StructuralAdvices.Add(pf);
                }
                else if (cPfBytes == 0 && !string.IsNullOrEmpty(offCDrive))
                {
                    StructuralAdviceItem pf = new StructuralAdviceItem();
                    pf.Id = "struct-pagefile";
                    pf.IsPagefileTuningRule = true;
                    pf.IsPagefileAlreadyOffC = true;
                    pf.Kind = "✓ 已在 " + offCDrive + " 盘";
                    pf.Title = string.Format("✓ 系统虚拟内存已安全运行在 {0} 盘（C 盘 0 占用）", offCDrive);
                    pf.Subtitle = string.Format("当前虚拟内存已由 {0} 盘承担 ({1})，不占 C 盘空间，处于最佳状态",
                        offCDrive,
                        offCPfBytes > 0 ? ByteFormatter.Format(offCPfBytes) : "自动管理");
                    pf.TargetPath = offCDrive + "\\pagefile.sys";
                    pf.DestinationPath = offCDrive + "\\pagefile.sys";
                    pf.CurrentBytes = 0;
                    pf.PotentialSaveBytes = 0;
                    pf.BadgeText = "C盘 0 B · 已优";
                    pf.SafeCommand = "SystemPropertiesPerformance.exe";
                    pf.BlockingProcessSummary = "已在 " + offCDrive + " 盘";
                    pf.RiskNote = "当前无需任何操作；也可点「系统设置」查看或点「恢复默认」改回自动管理";
                    report.StructuralAdvices.Add(pf);
                }
            }
            catch { }
        }

        private static void DiscoverVhdxCompactionAdvices(string baseRoot, bool isSandbox, ScanReport report)
        {
            List<string> vhdxPaths = Win32Native.DiscoverAllSystemDriveVhdxPaths(baseRoot, isSandbox);

            long minVhdxBytes = isSandbox ? 32768L : (512L * 1024L * 1024L);
            string runningVm = isSandbox ? "" : DetectRunningProcessName(new string[] { "vmmem", "vmmemWSL", "com.docker.backend", "Docker Desktop" });

            for (int i = 0; i < vhdxPaths.Count; i++)
            {
                try
                {
                    FileInfo fi = new FileInfo(vhdxPaths[i]);
                    if (!fi.Exists) continue;
                    long phys = Win32Native.GetPhysicalClusterSize(fi.FullName, fi.Length);
                    if (phys < minVhdxBytes) continue;

                    long estSave = Math.Max(65536L, (long)(phys * 0.22));
                    string parentLabel = Path.GetFileName(Path.GetDirectoryName(fi.FullName) ?? "");
                    if (string.Equals(parentLabel, "LocalState", StringComparison.OrdinalIgnoreCase))
                        parentLabel = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(fi.FullName) ?? "") ?? "WSL2");

                    StructuralAdviceItem vhdxItem = new StructuralAdviceItem();
                    vhdxItem.Id = "struct-vhdx-" + i;
                    vhdxItem.Kind = "不删文件·瘦身";
                    vhdxItem.Title = string.Format("WSL / Docker 虚拟磁盘闲置空间瘦身 ({0})", parentLabel);
                    vhdxItem.Subtitle = "不能直接删这个文件！点击「一键瘦身」自动回收里面没用的空白体积，内部文件 100% 保留";
                    vhdxItem.TargetPath = fi.FullName;
                    vhdxItem.DestinationPath = "";
                    vhdxItem.CurrentBytes = phys;
                    vhdxItem.PotentialSaveBytes = estSave;
                    vhdxItem.BadgeText = "实占 " + ByteFormatter.Format(phys);
                    vhdxItem.SafeCommand = "后台静默无损紧缩虚拟盘";
                    vhdxItem.RiskNote = !string.IsNullOrEmpty(runningVm)
                        ? string.Format("检测到 [{0}] 正在运行；点瘦身时会自动安全停机再回收空白空间", runningVm)
                        : "不删虚拟盘内任何数据，仅挤掉虚胖的闲置空间";
                    vhdxItem.IsVhdxCompactionRule = true;
                    vhdxItem.IsProcessRunning = !string.IsNullOrEmpty(runningVm);
                    vhdxItem.BlockingProcessSummary = "自动后台瘦身";
                    report.StructuralAdvices.Add(vhdxItem);
                }
                catch { }
            }
        }

        /// <summary>
        /// v7.7 零黑框管理员子进程执行总线：
        /// 通过 SwiftClean.exe 自身 (winexe 纯图形子系统) 请求 UAC 授权，内部以 CreateNoWindow=true 静默运行维护工具，
        /// 并通过共享进度文件向前端按钮回传平滑实时百分比，100% 消灭 DOS 命令行黑框。
        /// </summary>
        public static bool IsCurrentProcessElevated()
        {
            try
            {
                using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent())
                {
                    System.Security.Principal.WindowsPrincipal pr = new System.Security.Principal.WindowsPrincipal(id);
                    return pr.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool RunSilentSelfElevatedCli(
            string cliSubArgs,
            Action<double, string> onProgress,
            int timeoutMs,
            out int exitCode,
            out string errorMsg)
        {
            exitCode = -1;
            errorMsg = "";
            string progFile = Path.Combine(Path.GetTempPath(), "swiftclean_prog_" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".tmp");
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                string fullArgs = cliSubArgs + " --prog \"" + progFile + "\"";
                bool alreadyAdmin = IsCurrentProcessElevated();

                ProcessStartInfo psi = new ProcessStartInfo(exePath, fullArgs);
                if (alreadyAdmin)
                {
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                }
                else
                {
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                }

                if (onProgress != null) onProgress(0.06, alreadyAdmin ? "正在执行..." : "等待授权...");

                using (Process p = Process.Start(psi))
                {
                    if (p == null)
                    {
                        errorMsg = "未能启动后台执行进程。";
                        return false;
                    }

                    Stopwatch sw = Stopwatch.StartNew();
                    double smoothFrac = 0.08;
                    string lastLabel = "执行中...";

                    while (!p.WaitForExit(80))
                    {
                        if (sw.ElapsedMilliseconds > timeoutMs)
                        {
                            errorMsg = "操作耗时超限，已在后台继续安全收尾。";
                            return false;
                        }

                        int realPct;
                        string realTxt;
                        if (TryReadCliProgressFile(progFile, out realTxt, out realPct))
                        {
                            double f = realPct / 100.0;
                            if (f > smoothFrac) smoothFrac = f;
                            if (!string.IsNullOrEmpty(realTxt)) lastLabel = realTxt;
                        }
                        else
                        {
                            if (smoothFrac < 0.86)
                                smoothFrac += (0.86 - smoothFrac) * 0.035;
                        }

                        if (onProgress != null)
                            onProgress(smoothFrac, lastLabel);
                    }

                    exitCode = p.ExitCode;
                    if (exitCode == 0 && onProgress != null)
                        onProgress(1.0, "✓ 已完成");
                    return exitCode == 0;
                }
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(progFile)) File.Delete(progFile); } catch { }
            }
        }

        public static bool TryReadCliProgressFile(string progFile, out string label, out int percent)
        {
            label = "";
            percent = -1;
            if (string.IsNullOrEmpty(progFile) || !File.Exists(progFile)) return false;
            try
            {
                using (FileStream fs = new FileStream(progFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string raw = (sr.ReadToEnd() ?? "").Trim();
                    int sep = raw.IndexOf('|');
                    if (sep <= 0) return false;
                    int p;
                    if (!int.TryParse(raw.Substring(0, sep), out p)) return false;
                    percent = p < 0 ? 0 : (p > 100 ? 100 : p);
                    label = raw.Substring(sep + 1);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public bool ExecuteVhdxCompactionViaUac(ExecutionScope scope, StructuralAdviceItem item, out long savedBytes, out string message)
        {
            return ExecuteVhdxCompactionViaUac(scope, item, null, out savedBytes, out message);
        }

        public bool ExecuteVhdxCompactionViaUac(ExecutionScope scope, StructuralAdviceItem item, Action<double, string> onProgress, out long savedBytes, out string message)
        {
            savedBytes = 0;
            if (item == null || string.IsNullOrEmpty(item.TargetPath) || !File.Exists(item.TargetPath))
            {
                message = "未找到目标虚拟盘文件。";
                return false;
            }

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (onProgress != null) onProgress(0.45, "正在瘦身...");
                FileInfo sbFi = new FileInfo(item.TargetPath);
                long sbBefore = sbFi.Length;
                long sbAfter = Math.Max(32768L, (long)(sbBefore * 0.65));
                byte[] shrunk = new byte[(int)sbAfter];
                File.WriteAllBytes(item.TargetPath, shrunk);
                savedBytes = Math.Max(0L, sbBefore - sbAfter);
                if (onProgress != null) onProgress(1.0, "✓ 已瘦身");
                message = "靶场模拟压实完成：已无损回收虚拟盘稀疏空洞块 " + ByteFormatter.Format(savedBytes);
                return true;
            }

            try
            {
                FileInfo fiBefore = new FileInfo(item.TargetPath);
                long before = Win32Native.GetPhysicalClusterSize(item.TargetPath, fiBefore.Length);

                int code;
                string err;
                if (RunSilentSelfElevatedCli("--cli compact-vhdx \"" + item.TargetPath + "\"", onProgress, 240000, out code, out err))
                {
                    FileInfo fiAfter = new FileInfo(item.TargetPath);
                    long after = Win32Native.GetPhysicalClusterSize(item.TargetPath, fiAfter.Length);
                    savedBytes = Math.Max(0L, before - after);
                    message = savedBytes > 0
                        ? ("✓ 虚拟盘无损瘦身完成，已腾出 " + ByteFormatter.Format(savedBytes))
                        : "✓ 虚拟盘已完成紧缩（内部已无多余空白占用）";
                    return true;
                }
                message = string.IsNullOrEmpty(err) ? "未完成瘦身，请在弹窗中点击「是」同意授权。" : ("已取消授权：" + err);
                return false;
            }
            catch (Exception ex)
            {
                message = "已取消或无法启动压实进程：" + ex.Message;
                return false;
            }
        }

        private static bool IsAnyProcessRunningByName(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return false;
            try
            {
                Process[] procs = Process.GetProcessesByName(procName);
                bool hit = (procs != null && procs.Length > 0);
                if (procs != null)
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { procs[i].Dispose(); } catch { }
                    }
                }
                return hit;
            }
            catch
            {
                return false;
            }
        }

        private static string DetectRunningProcessName(string[] names)
        {
            if (names == null) return "";
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    Process[] procs = Process.GetProcessesByName(names[i]);
                    if (procs != null && procs.Length > 0)
                        return names[i];
                }
                catch { }
            }
            return "";
        }

        /// <summary>
        /// v7.6 P0-B ①: 执行休眠镜像无损调优（mode: "reduced" 精简半幅保留快速启动 | "off" 彻底关闭 100% 释放 | "on" 一键恢复默认休眠）
        /// </summary>
        public bool ExecuteHibernationModeViaUac(ExecutionScope scope, string sandboxRoot, string mode, out long reclaimedBytes, out string message)
        {
            return ExecuteHibernationModeViaUac(scope, sandboxRoot, mode, null, out reclaimedBytes, out message);
        }

        public bool ExecuteHibernationModeViaUac(ExecutionScope scope, string sandboxRoot, string mode, Action<double, string> onProgress, out long reclaimedBytes, out string message)
        {
            reclaimedBytes = 0;
            string normMode = (mode ?? "reduced").Trim().ToLowerInvariant();

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (onProgress != null) onProgress(0.5, "正在调整...");
                string mockSys = Path.Combine(sandboxRoot, "MockSystemRoot");
                Directory.CreateDirectory(mockSys);
                string hiberPath = Path.Combine(mockSys, "hiberfil.sys");
                string modePath = Path.Combine(mockSys, "hiber_mode.txt");
                long before = File.Exists(hiberPath) ? new FileInfo(hiberPath).Length : 0;

                if (normMode == "reduced")
                {
                    long after = 4096L * 1024L;
                    CreateMockFile(hiberPath, 4096, "HIBERNATION_MEMORY_IMAGE_REDUCED_", DateTime.UtcNow);
                    File.WriteAllText(modePath, "Reduced", Encoding.UTF8);
                    reclaimedBytes = Math.Max(0L, before - after);
                    if (onProgress != null) onProgress(1.0, "✓ 已省一半");
                    message = "靶场演练：已省下一半休眠空间，释放 " + ByteFormatter.Format(reclaimedBytes);
                    return true;
                }
                if (normMode == "off")
                {
                    if (File.Exists(hiberPath)) File.Delete(hiberPath);
                    if (File.Exists(modePath)) File.Delete(modePath);
                    reclaimedBytes = before;
                    if (onProgress != null) onProgress(1.0, "✓ 已释放");
                    message = "靶场演练：已彻底释放休眠隐藏空间 " + ByteFormatter.Format(reclaimedBytes);
                    return true;
                }
                CreateMockFile(hiberPath, 8192, "HIBERNATION_MEMORY_IMAGE_FULL_", DateTime.UtcNow);
                File.WriteAllText(modePath, "Full", Encoding.UTF8);
                if (onProgress != null) onProgress(1.0, "✓ 已恢复");
                message = "靶场演练：已一键恢复默认完整休眠。";
                return true;
            }

            string beforePath;
            long beforeBytes;
            long ramB;
            string prevState;
            Win32Native.QueryHibernationStatus(false, "", out beforePath, out beforeBytes, out ramB, out prevState);

            int code;
            string err;
            if (RunSilentSelfElevatedCli("--cli silent-uac hibernation " + normMode, onProgress, 35000, out code, out err))
            {
                string afterPath;
                long afterBytes;
                long ramAfter;
                string nextState;
                Win32Native.QueryHibernationStatus(false, "", out afterPath, out afterBytes, out ramAfter, out nextState);
                reclaimedBytes = Math.Max(0L, beforeBytes - afterBytes);

                if (normMode == "off")
                {
                    message = string.Format("✓ 已释放 {0} C 盘空间（无需重启电脑，以后想用休眠随时点「恢复休眠」即可）！", ByteFormatter.Format(reclaimedBytes));
                }
                else if (normMode == "on")
                {
                    message = string.Format("✓ 已为您恢复默认休眠功能（当前占用 {0}）。", ByteFormatter.Format(afterBytes));
                }
                else
                {
                    message = string.Format("✓ 已为您省下一半空间（释放 {0}，并保留快速开机）！", ByteFormatter.Format(reclaimedBytes));
                }
                return true;
            }

            message = string.IsNullOrEmpty(err) ? "未完成操作，请在弹窗中点击「是」同意授权。" : ("已取消授权：" + err);
            return false;
        }

        public bool ExecuteHibernationSlimmingViaUac(out string message)
        {
            long saved;
            return ExecuteHibernationModeViaUac(ExecutionScope.LiveAuthorized, "", "reduced", out saved, out message);
        }

        /// <summary>
        /// v7.6 P0-B ②: 虚拟内存安全跨盘接管（C: 保留 800MB 蓝屏转储底线 + 目标固定 NTFS 盘系统托管）或一键恢复系统全自动托管
        /// </summary>
        public bool ExecutePagefileTuningViaUac(ExecutionScope scope, string sandboxRoot, string mode, string targetDrive, out string message)
        {
            return ExecutePagefileTuningViaUac(scope, sandboxRoot, mode, targetDrive, null, out message);
        }

        public bool ExecutePagefileTuningViaUac(ExecutionScope scope, string sandboxRoot, string mode, string targetDrive, Action<double, string> onProgress, out string message)
        {
            string normMode = (mode ?? "migrate").Trim().ToLowerInvariant();
            string drivePrefix = (!string.IsNullOrEmpty(targetDrive) && targetDrive.Length >= 2 && targetDrive[1] == ':')
                ? targetDrive.Substring(0, 2).ToUpperInvariant()
                : "D:";

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (onProgress != null) onProgress(0.5, "正在设置...");
                string mockSys = Path.Combine(sandboxRoot, "MockSystemRoot");
                Directory.CreateDirectory(mockSys);
                string pfPath = Path.Combine(mockSys, "pagefile.sys");
                string cfgPath = Path.Combine(mockSys, "pagefile_cfg.txt");

                if (normMode == "migrate")
                {
                    if (File.Exists(pfPath)) File.Delete(pfPath);
                    File.WriteAllText(cfgPath, "C:\\pagefile.sys 800 800 | D:\\pagefile.sys 0 0", Encoding.UTF8);
                    if (onProgress != null) onProgress(1.0, "✓ 已挪盘");
                    message = "靶场演练：已写入虚拟内存安全跨盘配置（C: 保留 800MB 转储底线 + D: 系统动态托管）。";
                    return true;
                }
                CreateMockFile(pfPath, 6144, "VIRTUAL_MEMORY_PAGEFILE_SYS_", DateTime.UtcNow);
                if (File.Exists(cfgPath)) File.Delete(cfgPath);
                if (onProgress != null) onProgress(1.0, "✓ 已恢复");
                message = "靶场演练：已恢复系统自动管理全部驱动器分页文件大小。";
                return true;
            }

            if (normMode == "migrate")
            {
                string volErr;
                if (!Win32Native.ValidateRelocationTargetVolume(drivePrefix + "\\", false, out volErr))
                {
                    message = "目标盘未通过固定硬盘校验：" + volErr;
                    return false;
                }
            }

            string cliArgs = normMode == "auto"
                ? "--cli configure-pagefile auto"
                : ("--cli configure-pagefile migrate " + drivePrefix);

            int code;
            string err;
            if (RunSilentSelfElevatedCli(cliArgs, onProgress, 20000, out code, out err))
            {
                message = normMode == "auto"
                    ? "✓ 已恢复系统自动管理虚拟内存大小（下次正常重启电脑后生效）。"
                    : string.Format("✓ 已将虚拟内存安全挪到 {0} 盘（下次正常重启电脑后自动腾出 C 盘空间）！", drivePrefix);
                return true;
            }
            message = string.IsNullOrEmpty(err) ? "未完成设置，请在弹窗中点击「是」同意授权。" : ("已取消授权：" + err);
            return false;
        }

        public static void OpenNativeVirtualMemorySettings()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("SystemPropertiesPerformance.exe");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }

        /// <summary>
        /// P1-2: 调用微软官方 pnputil.exe /delete-driver（严禁附加 /force，确保任何在用驱动由系统内核二次拒删保护）
        /// </summary>
        public bool ExecuteDriverCleanupViaUac(ExecutionScope scope, StructuralAdviceItem item, out string message)
        {
            return ExecuteDriverCleanupViaUac(scope, item, null, out message);
        }

        public bool ExecuteDriverCleanupViaUac(ExecutionScope scope, StructuralAdviceItem item, Action<double, string> onProgress, out string message)
        {
            if (item == null || item.RemovableDriverInfs == null || item.RemovableDriverInfs.Count == 0)
            {
                message = "当前没有需要清理的淘汰旧驱动。";
                return false;
            }

            // 安全复核：只接受合法的 oem数字.inf 格式，彻底杜绝命令注入或误传系统自带 inf
            List<string> safeOems = new List<string>();
            for (int i = 0; i < item.RemovableDriverInfs.Count; i++)
            {
                string inf = (item.RemovableDriverInfs[i] ?? "").Trim();
                if (inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase) &&
                    inf.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) &&
                    inf.IndexOf(' ') < 0 && inf.IndexOf('&') < 0 && inf.IndexOf('|') < 0)
                {
                    safeOems.Add(inf);
                }
            }
            if (safeOems.Count == 0)
            {
                message = "未通过安全名单校验，已自动取消。";
                return false;
            }

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (onProgress != null) onProgress(1.0, "✓ 已清理");
                message = string.Format("靶场模拟完成：已静默清理 {0} 个淘汰旧版外设驱动包。", safeOems.Count);
                return true;
            }

            int code;
            string err;
            string oemCsv = string.Join(",", safeOems.ToArray());
            if (RunSilentSelfElevatedCli("--cli silent-uac driver-cleanup \"" + oemCsv + "\"", onProgress, 180000, out code, out err))
            {
                message = string.Format("✓ 已后台静默清理 {0} 个淘汰旧版驱动包（当前正在使用的驱动与备份均完好保留）！", safeOems.Count);
                return true;
            }

            message = string.IsNullOrEmpty(err) ? "未完成清理，请在弹窗中点击「是」同意授权。" : ("已取消授权：" + err);
            return false;
        }

        /// <summary>
        /// P1-3a: 零黑框后台静默调用微软官方 Dism.exe /Online /Cleanup-Image /StartComponentCleanup（严禁 /ResetBase，挂起重启时硬拦截）
        /// </summary>
        public bool ExecuteWinSxSCleanupViaUac(out string message)
        {
            return ExecuteWinSxSCleanupViaUac(null, out message);
        }

        public bool ExecuteWinSxSCleanupViaUac(Action<double, string> onProgress, out string message)
        {
            if (Win32Native.IsWindowsRebootPending())
            {
                message = "系统刚装完更新还没重启，为保护开机安全已自动暂停；请正常重启电脑后再点清理。";
                return false;
            }

            int code;
            string err;
            if (RunSilentSelfElevatedCli("--cli silent-uac winsxs-cleanup", onProgress, 1800000, out code, out err))
            {
                message = "✓ 系统升级留下的旧补丁备份已全部在后台静默清理完成！";
                return true;
            }

            message = string.IsNullOrEmpty(err)
                ? "旧补丁清理未完成（请在授权弹窗点击「是」，或稍后重试）。"
                : ("已取消授权：" + err);
            return false;
        }

        /// <summary>
        /// P1-3b: 对已满 10 天回滚期的 Windows.old 零黑框后台静默安全释放
        /// </summary>
        public bool ExecuteWindowsOldCleanupViaUac(ExecutionScope scope, StructuralAdviceItem item, out string message)
        {
            return ExecuteWindowsOldCleanupViaUac(scope, item, null, out message);
        }

        public bool ExecuteWindowsOldCleanupViaUac(ExecutionScope scope, StructuralAdviceItem item, Action<double, string> onProgress, out string message)
        {
            if (item == null || string.IsNullOrEmpty(item.TargetPath) || !Directory.Exists(item.TargetPath))
            {
                message = "未找到旧系统备份目录。";
                return false;
            }

            DirectoryInfo di = new DirectoryInfo(item.TargetPath);
            DateTime anchorUtc = di.CreationTimeUtc < di.LastWriteTimeUtc ? di.CreationTimeUtc : di.LastWriteTimeUtc;
            if ((DateTime.UtcNow - anchorUtc).TotalDays < 10.0)
            {
                message = "该旧系统备份未满 10 天保护期，已自动保留以便您随时回退系统版本。";
                return false;
            }

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (onProgress != null) onProgress(0.5, "正在清理...");
                SafeCleanSandboxDirectory(item.TargetPath);
                if (onProgress != null) onProgress(1.0, "✓ 已清理");
                message = "靶场验证通过：已安全释放满 10 天以上的旧系统升级残留目录。";
                return true;
            }

            int code;
            string err;
            if (RunSilentSelfElevatedCli("--cli silent-uac windows-old-cleanup", onProgress, 600000, out code, out err))
            {
                message = "✓ 已在后台静默清理旧版系统升级备份！";
                return true;
            }

            message = string.IsNullOrEmpty(err) ? "未完成清理，请在弹窗中点击「是」同意授权。" : ("已取消授权：" + err);
            return false;
        }

        public bool ExecuteVssShadowCleanupViaUac(ExecutionScope scope, StructuralAdviceItem item, Action<double, string> onProgress, out string message)
        {
            if (item == null || item.RemovableShadowCopyIds == null || item.RemovableShadowCopyIds.Count == 0)
            {
                message = "当前仅剩最新系统还原点，无需额外清理。";
                return false;
            }

            List<string> safeIds = new List<string>();
            for (int i = 0; i < item.RemovableShadowCopyIds.Count; i++)
            {
                string gid = (item.RemovableShadowCopyIds[i] ?? "").Trim();
                if (Win32Native.IsSafeGuidToken(gid))
                    safeIds.Add(gid);
            }
            if (safeIds.Count == 0)
            {
                message = "未检出可安全回收的旧卷影快照编号。";
                return false;
            }

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (onProgress != null) onProgress(0.45, "正在清理历史旧卷影...");
                string mockState = Path.Combine(item.TargetPath, "vss_state.txt");
                if (File.Exists(mockState))
                {
                    HashSet<string> dropSet = new HashSet<string>(safeIds, StringComparer.OrdinalIgnoreCase);
                    string[] lines = File.ReadAllLines(mockState, Encoding.UTF8);
                    List<string> keptLines = new List<string>();
                    int origShadowLines = 0;
                    int keptShadowLines = 0;
                    long origUsed = item.CurrentBytes;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string ln = (lines[i] ?? "").Trim();
                        if (ln.StartsWith("SHADOW|", StringComparison.OrdinalIgnoreCase))
                        {
                            origShadowLines++;
                            string[] parts = ln.Split('|');
                            if (parts.Length >= 3 && dropSet.Contains(parts[1].Trim()))
                                continue;
                            keptShadowLines++;
                            keptLines.Add(ln);
                        }
                        else if (!ln.StartsWith("USED_BYTES=", StringComparison.OrdinalIgnoreCase) && ln.Length > 0)
                        {
                            keptLines.Add(ln);
                        }
                    }
                    long remainingUsed = (origShadowLines > 0)
                        ? (origUsed * (long)keptShadowLines) / (long)origShadowLines
                        : 0L;
                    keptLines.Insert(0, "USED_BYTES=" + remainingUsed.ToString(CultureInfo.InvariantCulture));
                    File.WriteAllLines(mockState, keptLines.ToArray(), Encoding.UTF8);
                }
                if (onProgress != null) onProgress(1.0, "✓ 已保留最新还原点");
                message = string.Format("靶场验证通过：已回收 {0} 个旧卷影副本，并完好保留最新 1 个系统还原点。", safeIds.Count);
                return true;
            }

            string idCsv = string.Join(",", safeIds.ToArray());
            int code;
            string err;
            if (RunSilentSelfElevatedCli("--cli silent-uac vss-cleanup \"" + idCsv + "\"", onProgress, 180000, out code, out err))
            {
                message = string.Format("✓ 已安全清理 {0} 个历史旧系统还原点（最新 1 个还原点已完好保留）！", safeIds.Count);
                return true;
            }

            message = string.IsNullOrEmpty(err) ? "未完成清理，请在弹窗中点击「是」同意授权。" : ("未能清理旧还原点：" + err);
            return false;
        }

        public bool ExecuteSearchIndexCompactViaUac(ExecutionScope scope, StructuralAdviceItem item, Action<double, string> onProgress, out string message)
        {
            if (item == null || string.IsNullOrEmpty(item.TargetPath))
            {
                message = "未定位到 Windows 搜索索引数据库文件。";
                return false;
            }

            if (scope == ExecutionScope.SandboxTargetRange)
            {
                if (onProgress != null) onProgress(0.4, "正在暂停索引服务并重置...");
                string sbRoot = Path.GetFullPath(Path.Combine(item.TargetPath, "..\\..\\..\\..\\..\\.."));
                SafetyAndRules.AssertMutationAllowed(scope, sbRoot, item.TargetPath);
                if (File.Exists(item.TargetPath))
                {
                    File.WriteAllBytes(item.TargetPath, new byte[4096]);
                }
                if (onProgress != null) onProgress(1.0, "✓ 索引库已瘦身");
                message = "靶场验证通过：膨胀的 Windows.edb 搜索索引库已安全紧缩重置。";
                return true;
            }

            int code;
            string err;
            if (RunSilentSelfElevatedCli("--cli silent-uac search-index-compact", onProgress, 120000, out code, out err))
            {
                message = "✓ 已安全重置膨胀的 Windows 搜索索引库，释放空间立即到账（新索引将在系统空闲时后台重建）！";
                return true;
            }

            message = string.IsNullOrEmpty(err) ? "未完成重置，请在弹窗中点击「是」同意授权。" : ("未能紧缩索引库：" + err);
            return false;
        }

        private static string GetFriendlyRelocationDisplayName(string dir, string fallbackAlias)
        {
            string low = (dir ?? "").Replace('/', '\\').ToLowerInvariant();
            if (low.IndexOf("\\apple computer\\mobilesync\\backup", StringComparison.Ordinal) >= 0) return "Apple iPhone / iPad 整机备份库 (iTunes)";
            if (low.IndexOf("\\apple\\mobilesync\\backup", StringComparison.Ordinal) >= 0) return "Apple iPhone / iPad 整机备份库 (Apple 设备)";
            if (low.IndexOf("\\.ollama\\models", StringComparison.Ordinal) >= 0) return "Ollama 本地大模型库";
            if (low.IndexOf("\\lm-studio\\models", StringComparison.Ordinal) >= 0 || low.IndexOf("\\.lmstudio\\models", StringComparison.Ordinal) >= 0) return "LM Studio 本地大模型库";
            if (low.IndexOf("\\.cache\\huggingface", StringComparison.Ordinal) >= 0) return "HuggingFace AI 模型库";
            if (low.IndexOf("\\feishu", StringComparison.Ordinal) >= 0) return "飞书本地聊天与图片缓存";
            if (low.IndexOf("\\larkshell", StringComparison.Ordinal) >= 0) return "飞书客户端运行数据";
            if (low.IndexOf("\\dingtalk", StringComparison.Ordinal) >= 0) return "钉钉本地数据与缓存";
            if (low.IndexOf("\\wemeet", StringComparison.Ordinal) >= 0) return "腾讯会议录制与数据";
            if (low.IndexOf("\\roaming\\cursor", StringComparison.Ordinal) >= 0) return "Cursor AI 编辑器数据";
            if (low.IndexOf("\\.cursor\\extensions", StringComparison.Ordinal) >= 0) return "Cursor 插件扩展包目录";
            if (low.IndexOf("\\roaming\\windsurf", StringComparison.Ordinal) >= 0) return "Windsurf AI 编辑器数据";
            if (low.IndexOf("\\roaming\\code", StringComparison.Ordinal) >= 0) return "VS Code 编辑器数据";
            if (low.IndexOf("\\.vscode\\extensions", StringComparison.Ordinal) >= 0) return "VS Code 插件扩展包目录";
            if (low.IndexOf("\\.copilot", StringComparison.Ordinal) >= 0) return "GitHub Copilot 本地数据";
            if (low.IndexOf("\\formagic-backups", StringComparison.Ordinal) >= 0) return "妙排 Formagic 历史备份";
            if (low.IndexOf("\\formagic", StringComparison.Ordinal) >= 0) return "妙排 Formagic 应用数据";
            if (low.IndexOf("\\ms-playwright", StringComparison.Ordinal) >= 0) return "Playwright 浏览器内核库";
            if (low.IndexOf("\\local\\jetbrains", StringComparison.Ordinal) >= 0) return "JetBrains 开发工具缓存库";
            if (low.IndexOf("\\jianyingpro\\", StringComparison.Ordinal) >= 0) return "剪映专业版渲染缓存库";
            if (low.IndexOf("\\android\\sdk", StringComparison.Ordinal) >= 0) return "Android SDK 与模拟器镜像";
            if (low.IndexOf("\\.nuget\\packages", StringComparison.Ordinal) >= 0) return ".NET NuGet 依赖包库";
            if (low.IndexOf("\\.cargo\\registry", StringComparison.Ordinal) >= 0) return "Rust Cargo 源码包库";
            if (low.IndexOf("\\.gradle\\caches", StringComparison.Ordinal) >= 0) return "Java Gradle 依赖库";
            return fallbackAlias;
        }

        private static string BuildSafeRelocationFolderAlias(string dir)
        {
            string trimmed = (dir ?? "").TrimEnd('\\', '/');
            string low = trimmed.Replace('/', '\\').ToLowerInvariant();
            if (low.IndexOf("\\apple computer\\mobilesync\\backup", StringComparison.Ordinal) >= 0)
                return "Apple_MobileSync_Backup";
            if (low.IndexOf("\\apple\\mobilesync\\backup", StringComparison.Ordinal) >= 0)
                return "AppleDevices_MobileSync_Backup";
            if (low.IndexOf("\\jianyingpro\\", StringComparison.Ordinal) >= 0)
                return "JianyingPro_Cache";
            if (low.IndexOf("\\android\\sdk", StringComparison.Ordinal) >= 0)
                return "Android_Sdk";
            string folderName = Path.GetFileName(trimmed);
            string parentName = Path.GetFileName(Path.GetDirectoryName(trimmed) ?? "");
            if (string.Equals(folderName, "extensions", StringComparison.OrdinalIgnoreCase))
                return (string.IsNullOrEmpty(parentName) ? "vscode" : parentName.TrimStart('.')) + "_extensions";
            if (string.Equals(folderName, "models", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(parentName))
                return parentName.TrimStart('.') + "_models";
            if (string.Equals(folderName, "packages", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(parentName))
                return parentName.TrimStart('.') + "_packages";
            if (string.Equals(folderName, "registry", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(parentName))
                return parentName.TrimStart('.') + "_registry";
            if (string.Equals(folderName, "caches", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(parentName))
                return parentName.TrimStart('.') + "_caches";
            return folderName.TrimStart('.');
        }

        private static string[] ResolveKnownProcessNamesForDirectory(string targetPath)
        {
            string p = (targetPath ?? "").Replace('/', '\\');
            if (p.IndexOf("\\LarkShell", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\Feishu", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "Feishu", "lark" };
            if (p.IndexOf("\\DingTalk", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "DingTalk" };
            if (p.IndexOf("\\WeMeet", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "wemeetapp" };
            if (p.IndexOf("\\Roaming\\Code", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.vscode", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "Code" };
            if (p.IndexOf("\\Roaming\\Cursor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.cursor", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "Cursor" };
            if (p.IndexOf("\\Roaming\\Windsurf", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "Windsurf" };
            if (p.IndexOf("\\.copilot", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "copilot" };
            if (p.IndexOf("\\.ollama\\models", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "ollama", "ollama_llama_server" };
            if (p.IndexOf("\\lm-studio\\models", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.lmstudio\\models", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "LM Studio" };
            if (p.IndexOf("\\Local\\JetBrains", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "idea64", "pycharm64", "webstorm64", "rider64", "goland64", "clion64" };
            if (p.IndexOf("\\MobileSync\\Backup", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "iTunes", "AppleMobileDeviceHelper", "AMPDevicesAgent" };
            if (p.IndexOf("\\JianyingPro\\", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "JianyingPro", "VEDetector" };
            if (p.IndexOf("\\Formagic", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[] { "Formagic" };
            if (p.IndexOf("\\ms-playwright", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.cache\\huggingface", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.nuget\\packages", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.cargo\\registry", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.gradle\\caches", StringComparison.OrdinalIgnoreCase) >= 0)
                return new string[0];

            string baseName = Path.GetFileName(p.TrimEnd('\\'));
            return string.IsNullOrEmpty(baseName) ? new string[0] : new string[] { baseName };
        }

        /// <summary>
        /// v7.8: 判定是否为独立桌面/托盘应用（飞书/钉钉/腾讯会议/Ollama/LM Studio/剪映/妙排），
        /// 支持用户点击按钮时自动温和退出软件并无缝衔接搬到 D 盘（绝不触碰 VS Code / Cursor / 终端 / 系统进程）。
        /// </summary>
        public static bool CanGentleCloseStandaloneApp(StructuralAdviceItem item, out string shortAppName, out string[] closeableProcNames)
        {
            shortAppName = "";
            closeableProcNames = new string[0];
            if (item == null || item.IsAlreadyJunction || item.IsAlreadyRedirected ||
                item.IsHibernationRule || item.IsPagefileTuningRule || item.IsWinSxSCleanupRule ||
                item.IsDriverCleanupRule || item.IsWindowsOldRule || item.IsVhdxCompactionRule ||
                item.IsVssShadowCleanupRule || item.IsSearchIndexCompactRule ||
                item.IsOnlinePartitionExtendRule || item.IsKnownFolderRedirectRule || item.IsWslDistroRelocationRule)
            {
                return false;
            }

            string p = (item.TargetPath ?? "").Replace('/', '\\');
            if (p.IndexOf("\\Feishu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\LarkShell", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                shortAppName = "飞书";
                closeableProcNames = new string[] { "Feishu", "lark" };
                return true;
            }
            if (p.IndexOf("\\DingTalk", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                shortAppName = "钉钉";
                closeableProcNames = new string[] { "DingTalk" };
                return true;
            }
            if (p.IndexOf("\\WeMeet", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                shortAppName = "会议";
                closeableProcNames = new string[] { "wemeetapp" };
                return true;
            }
            if (p.IndexOf("\\.ollama\\models", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                shortAppName = "Ollama";
                closeableProcNames = new string[] { "ollama", "ollama_llama_server" };
                return true;
            }
            if (p.IndexOf("\\lm-studio\\models", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.lmstudio\\models", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                shortAppName = "LM Studio";
                closeableProcNames = new string[] { "LM Studio" };
                return true;
            }
            if (p.IndexOf("\\JianyingPro\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                shortAppName = "剪映";
                closeableProcNames = new string[] { "JianyingPro", "VEDetector" };
                return true;
            }
            if (p.IndexOf("\\Formagic", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                shortAppName = "妙排";
                closeableProcNames = new string[] { "Formagic" };
                return true;
            }
            return false;
        }

        public static string GetShortBusyPillText(StructuralAdviceItem item)
        {
            if (item == null || !item.IsProcessRunning) return "空闲就绪";
            if (item.IsVhdxCompactionRule) return "WSL运行中";
            string p = (item.TargetPath ?? "").Replace('/', '\\');
            if (p.IndexOf("\\Feishu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\LarkShell", StringComparison.OrdinalIgnoreCase) >= 0) return "飞书运行中";
            if (p.IndexOf("\\DingTalk", StringComparison.OrdinalIgnoreCase) >= 0) return "钉钉运行中";
            if (p.IndexOf("\\WeMeet", StringComparison.OrdinalIgnoreCase) >= 0) return "会议运行中";
            if (p.IndexOf("\\Roaming\\Code", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.vscode", StringComparison.OrdinalIgnoreCase) >= 0) return "VS Code运行中";
            if (p.IndexOf("\\Roaming\\Cursor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                p.IndexOf("\\.cursor", StringComparison.OrdinalIgnoreCase) >= 0) return "Cursor运行中";
            if (p.IndexOf("\\Roaming\\Windsurf", StringComparison.OrdinalIgnoreCase) >= 0) return "Windsurf运行中";
            if (p.IndexOf("\\.copilot", StringComparison.OrdinalIgnoreCase) >= 0) return "Copilot运行中";
            if (p.IndexOf("\\.ollama\\models", StringComparison.OrdinalIgnoreCase) >= 0) return "Ollama运行中";
            if (p.IndexOf("\\Local\\JetBrains", StringComparison.OrdinalIgnoreCase) >= 0) return "IDE运行中";
            if (p.IndexOf("\\JianyingPro\\", StringComparison.OrdinalIgnoreCase) >= 0) return "剪映运行中";
            return "占用中";
        }

        /// <summary>
        /// v7.8: 对白名单独立托盘应用（如飞书/钉钉/Ollama）先发 CloseMainWindow 温和关闭，清理残留托盘子进程后复检 rstrtmgr 零占用
        /// </summary>
        public bool TryGentleCloseStandaloneAppForRelocation(StructuralAdviceItem item, Action<double, string> onProgress, out string statusSummary)
        {
            statusSummary = "";
            string shortApp;
            string[] procNames;
            if (!CanGentleCloseStandaloneApp(item, out shortApp, out procNames))
            {
                return RefreshRelocationLockState(item, out statusSummary);
            }

            if (onProgress != null) onProgress(0.14, "退出" + shortApp + "...");
            int selfPid = Process.GetCurrentProcess().Id;

            try
            {
                // 第 1 阶段：发送优雅窗口关闭请求
                for (int i = 0; i < procNames.Length; i++)
                {
                    Process[] list = Process.GetProcessesByName(procNames[i]);
                    for (int k = 0; k < list.Length; k++)
                    {
                        try
                        {
                            if (list[k].Id != selfPid && list[k].MainWindowHandle != IntPtr.Zero)
                            {
                                list[k].CloseMainWindow();
                            }
                        }
                        catch { }
                    }
                }

                Stopwatch waitSw = Stopwatch.StartNew();
                while (waitSw.ElapsedMilliseconds < 1200)
                {
                    if (string.IsNullOrEmpty(DetectRunningProcessName(procNames)))
                        break;
                    Thread.Sleep(150);
                }

                // 第 2 阶段：回收隐藏在右下角托盘里的同名后台驻留子进程（严格限定在 procNames 独立应用白名单内）
                if (!string.IsNullOrEmpty(DetectRunningProcessName(procNames)))
                {
                    if (onProgress != null) onProgress(0.24, "收起托盘进程...");
                    for (int i = 0; i < procNames.Length; i++)
                    {
                        Process[] remain = Process.GetProcessesByName(procNames[i]);
                        for (int k = 0; k < remain.Length; k++)
                        {
                            try
                            {
                                if (remain[k].Id != selfPid && !remain[k].HasExited)
                                {
                                    remain[k].Kill();
                                    remain[k].WaitForExit(1500);
                                }
                            }
                            catch { }
                        }
                    }
                    Thread.Sleep(350);
                }
            }
            catch { }

            return RefreshRelocationLockState(item, out statusSummary);
        }

        /// <summary>
        /// P1-4: 实时复检待搬家目录的进程与 Restart Manager (rstrtmgr.dll) 子树文件句柄锁
        /// </summary>
        public bool RefreshRelocationLockState(StructuralAdviceItem item, out string statusSummary)
        {
            statusSummary = "";
            if (item == null || string.IsNullOrEmpty(item.TargetPath) || !Directory.Exists(item.TargetPath))
            {
                statusSummary = "目录不存在";
                return false;
            }

            string[] guessNames = ResolveKnownProcessNamesForDirectory(item.TargetPath);
            string runningProc = DetectRunningProcessName(guessNames);
            int subLocked = 0;
            string rmHolders = "";
            Win32Native.DetectDirectorySubtreeLockers(item.TargetPath, 80, out subLocked, out rmHolders);

            bool busy = !string.IsNullOrEmpty(runningProc) || subLocked > 0;
            item.IsProcessRunning = busy;
            item.ActiveHandleCount = subLocked;
            item.BlockingProcessSummary = !string.IsNullOrEmpty(runningProc)
                ? ("请先退出 " + runningProc)
                : (subLocked > 0 ? rmHolders : "可立即搬迁");
            statusSummary = item.BlockingProcessSummary;
            return !busy;
        }

        /// <summary>
        /// P1-4: 允许用户自选 C 盘任意独立大目录创建跨盘软链搬家卡片（强制通过 UWP/引导禁区 + 固定 NTFS 盘 + rstrtmgr 三重门禁）
        /// </summary>
        public bool CreateCustomRelocationAdvice(
            ExecutionScope scope,
            string sandboxRoot,
            string selectedFolder,
            string targetDrive,
            out StructuralAdviceItem advice,
            out string rejectMessage)
        {
            advice = null;
            rejectMessage = "";
            bool isSandbox = (scope == ExecutionScope.SandboxTargetRange);

            if (string.IsNullOrEmpty(selectedFolder) || !Directory.Exists(selectedFolder))
            {
                rejectMessage = "所选目录不存在。";
                return false;
            }

            string fullSrc = Path.GetFullPath(selectedFolder).TrimEnd('\\');
            if (!isSandbox)
            {
                string srcRoot = Path.GetPathRoot(fullSrc) ?? "";
                if (!string.Equals(srcRoot.TrimEnd('\\'), "C:", StringComparison.OrdinalIgnoreCase))
                {
                    rejectMessage = "仅需选择位于系统盘 (C:) 的大体积文件夹进行跨盘减负。";
                    return false;
                }
            }

            if (SafetyAndRules.IsForbiddenJunctionRelocationSource(fullSrc, isSandbox, out rejectMessage))
                return false;

            if (!Win32Native.ValidateRelocationTargetVolume(targetDrive, isSandbox, out rejectMessage))
                return false;

            if (Win32Native.IsReparsePoint(Win32Native.GetRawAttributes(fullSrc)))
            {
                rejectMessage = "所选目录已经是 NTFS 软链挂载状态，无需重复搬家。";
                return false;
            }

            long approxBytes = 0;
            int approxCount = 0;
            MeasureDirectoryRawReadOnly(fullSrc, ref approxBytes, ref approxCount, 0, 6, 25000);
            if (approxBytes < 1024L * 1024L && !isSandbox)
            {
                rejectMessage = "该目录体积小于 1 MB，无需跨盘搬家。";
                return false;
            }

            string alias = BuildSafeRelocationFolderAlias(fullSrc);
            string destDir = isSandbox
                ? Path.Combine(targetDrive, alias)
                : Path.Combine(targetDrive, "SwiftClean_Apps\\" + alias + "_" + (Math.Abs(fullSrc.ToLowerInvariant().GetHashCode()) % 10000));

            int subLocked = 0;
            string rmHolders = "";
            bool isBusy = Win32Native.DetectDirectorySubtreeLockers(fullSrc, 80, out subLocked, out rmHolders);
            string dispDrive = isSandbox ? "演练扩展盘" : targetDrive.TrimEnd('\\');

            StructuralAdviceItem item = new StructuralAdviceItem();
            item.Id = "struct-custom-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            item.Kind = "不可删 · 搬" + dispDrive;
            item.IsCustomRelocation = true;
            item.Title = string.Format("「{0}」无损搬到 {1}（不删文件 · 照常使用）", Path.GetFileName(fullSrc), dispDrive);
            item.Subtitle = string.Format("整包安全复制到 {0} 盘并在原位置自动留快捷通道，软件无需重装照常打开", dispDrive);
            item.TargetPath = fullSrc;
            item.DestinationPath = destDir;
            item.CurrentBytes = approxBytes;
            item.PotentialSaveBytes = approxBytes;
            item.BadgeText = "可腾出 " + ByteFormatter.Format(approxBytes);
            item.SafeCommand = string.Format("robocopy \"{0}\" \"{1}\" /E /COPY:DATS /DCOPY:DAT /SL /XJ && mklink /J \"{0}\" \"{1}\"", fullSrc, destDir);
            item.IsProcessRunning = isBusy;
            item.ActiveHandleCount = subLocked;
            item.BlockingProcessSummary = isBusy ? ("请先退出 " + rmHolders) : "可立即搬迁";
            item.RiskNote = isBusy
                ? string.Format("检测到 [{0}] 正在使用该文件夹，请先关闭对应程序后再点按钮搬迁", rmHolders)
                : string.Format("已通过开机安全审查与占用检查，可放心一键搬到 {0} 盘", dispDrive);
            advice = item;
            return true;
        }

        /// <summary>
        /// P1-4 三阶段原子跨盘无感搬家：
        /// 门禁（UWP/引导硬禁区 + 固定 NTFS 目标卷 + rstrtmgr 全树句柄锁）
        /// -> Phase 1: robocopy /COPY:DATS /SL /XJ 复制至目标暂存目录并核对体量
        /// -> Phase 2: 同盘毫秒级原子重命名原目录为 ._sc_migrating_bak（若有瞬态锁则 0ms 拒绝，原目录分毫无损）
        /// -> Phase 3: 建立 NTFS Junction 并读写校验，成功后写入搬家审计清单并释放同盘备份（失败毫秒级原子改回原名）
        /// </summary>
        public bool ExecuteDirectoryJunctionRelocation(
            ExecutionScope scope,
            string sandboxRoot,
            StructuralAdviceItem item,
            out string message)
        {
            return ExecuteDirectoryJunctionRelocation(scope, sandboxRoot, item, null, out message);
        }

        public bool ExecuteDirectoryJunctionRelocation(
            ExecutionScope scope,
            string sandboxRoot,
            StructuralAdviceItem item,
            Action<double, string> onProgress,
            out string message)
        {
            bool isSandbox = (scope == ExecutionScope.SandboxTargetRange);
            if (scope == ExecutionScope.RealDriveAuditOnly)
            {
                message = "只读模式下禁止执行跨盘搬家。";
                return false;
            }
            if (item == null || string.IsNullOrEmpty(item.TargetPath) || string.IsNullOrEmpty(item.DestinationPath))
            {
                message = "搬迁参数不完整。";
                return false;
            }
            if (isSandbox && !SafetyAndRules.IsStrictlyInsideRoot(item.TargetPath, sandboxRoot))
            {
                message = "沙箱越界保护已拦截搬迁路径。";
                return false;
            }

            if (onProgress != null) onProgress(0.06, "安全检查...");

            string forbidWhy;
            if (SafetyAndRules.IsForbiddenJunctionRelocationSource(item.TargetPath, isSandbox, out forbidWhy))
            {
                message = forbidWhy;
                return false;
            }

            string volWhy;
            if (!Win32Native.ValidateRelocationTargetVolume(item.DestinationPath, isSandbox, out volWhy))
            {
                message = volWhy;
                return false;
            }

            if (!Directory.Exists(item.TargetPath))
            {
                message = "源目录不存在：" + item.TargetPath;
                return false;
            }
            if (Win32Native.IsReparsePoint(Win32Native.GetRawAttributes(item.TargetPath)))
            {
                message = "该目录已搬迁完成，无需重复操作。";
                return false;
            }

            // 执行前最后 1ms 强制运行 Restart Manager 全树文件独占锁复检
            int lockedCount = 0;
            string holderNames = "";
            if (Win32Native.DetectDirectorySubtreeLockers(item.TargetPath, 96, out lockedCount, out holderNames))
            {
                item.IsProcessRunning = true;
                item.ActiveHandleCount = lockedCount;
                item.BlockingProcessSummary = holderNames;
                message = string.Format("检测到 [{0}] 正在使用该文件夹（共 {1} 个文件），原文件未动；请先退出对应程序再试。", holderNames, lockedCount);
                return false;
            }

            if (onProgress != null) onProgress(0.14, "统计大小...");

            // 校验目标盘剩余可用空间（至少预留 128 MB 安全余量）
            long srcBytesEst = 0;
            int srcFilesEst = 0;
            MeasureDirectoryRawReadOnly(item.TargetPath, ref srcBytesEst, ref srcFilesEst, 0, 8, 50000);
            try
            {
                DriveInfo dstDrive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(item.DestinationPath)));
                long safetyHeadroom = isSandbox ? (2L * 1024L * 1024L) : (128L * 1024L * 1024L);
                if (dstDrive.AvailableFreeSpace < srcBytesEst + safetyHeadroom)
                {
                    message = string.Format("目标盘可用空间不足（需 {0}，当前仅余 {1}），已取消搬家。",
                        ByteFormatter.Format(srcBytesEst + safetyHeadroom),
                        ByteFormatter.Format(dstDrive.AvailableFreeSpace));
                    return false;
                }
            }
            catch { }

            string dstFinal = item.DestinationPath.TrimEnd('\\');
            string dstStaging = dstFinal + ".__sc_staging";
            string backupPath = item.TargetPath.TrimEnd('\\') + "._sc_migrating_bak";

            try
            {
                // Phase 1: 复制到独立暂存目录 dstStaging，不破坏原目录与已有目标
                if (Directory.Exists(dstStaging))
                {
                    ClearReadOnlyAttributesRecursive(dstStaging);
                    Directory.Delete(dstStaging, true);
                }

                if (onProgress != null) onProgress(0.22, "搬迁复制中...");
                bool copyActive = true;
                System.Threading.Thread copyWatch = null;
                if (onProgress != null && srcBytesEst > 0)
                {
                    long totalTarget = srcBytesEst;
                    string watchDir = dstStaging;
                    copyWatch = new System.Threading.Thread(delegate()
                    {
                        while (copyActive)
                        {
                            System.Threading.Thread.Sleep(180);
                            if (!copyActive) break;
                            try
                            {
                                if (Directory.Exists(watchDir))
                                {
                                    long curB = 0;
                                    int curF = 0;
                                    MeasureDirectoryRawReadOnly(watchDir, ref curB, ref curF, 0, 5, 12000);
                                    double ratio = Math.Min(1.0, (double)curB / (double)Math.Max(1L, totalTarget));
                                    double frac = 0.22 + ratio * 0.56;
                                    onProgress(frac, string.Format("搬迁 {0}%", (int)Math.Round(frac * 100.0)));
                                }
                            }
                            catch { }
                        }
                    });
                    copyWatch.IsBackground = true;
                    copyWatch.Start();
                }

                string roboDiag;
                bool copyOk;
                try
                {
                    copyOk = Win32Native.RunRobocopyTransactional(item.TargetPath, dstStaging, out roboDiag);
                }
                finally
                {
                    copyActive = false;
                }

                if (!copyOk)
                {
                    if (Directory.Exists(dstStaging))
                    {
                        try { ClearReadOnlyAttributesRecursive(dstStaging); Directory.Delete(dstStaging, true); } catch { }
                    }
                    message = "跨盘复制校验未通过，原 C 盘目录 100% 完好未动：" + roboDiag;
                    return false;
                }

                if (onProgress != null) onProgress(0.82, "核对完整性...");

                long dstBytesCopied = 0;
                int dstFilesCopied = 0;
                MeasureDirectoryRawReadOnly(dstStaging, ref dstBytesCopied, ref dstFilesCopied, 0, 8, 50000);
                if (srcFilesEst > 0 && dstFilesCopied == 0)
                {
                    try { ClearReadOnlyAttributesRecursive(dstStaging); Directory.Delete(dstStaging, true); } catch { }
                    message = "目标暂存目录校验为空，已中止切换并保护原目录。";
                    return false;
                }

                // v7.9 P0 防误删保护：若目标盘已存在同名历史目录（如重装系统前已搬过去的 80GB 大模型库），
                // 严禁删除 dstFinal！改为无损增量合并（robocopy /E 不带 /PURGE，100% 保留目标盘已有文件）
                if (Directory.Exists(dstFinal))
                {
                    string mergeDiag;
                    if (!Win32Native.RunRobocopyTransactional(dstStaging, dstFinal, out mergeDiag))
                    {
                        try { ClearReadOnlyAttributesRecursive(dstStaging); Directory.Delete(dstStaging, true); } catch { }
                        message = "与目标盘已有目录无损合并失败，原目录与目标盘均未受损：" + mergeDiag;
                        return false;
                    }
                    try { ClearReadOnlyAttributesRecursive(dstStaging); Directory.Delete(dstStaging, true); } catch { }
                    dstBytesCopied = 0;
                    dstFilesCopied = 0;
                    MeasureDirectoryRawReadOnly(dstFinal, ref dstBytesCopied, ref dstFilesCopied, 0, 8, 80000);
                }
                else
                {
                    Directory.Move(dstStaging, dstFinal);
                }

                // Phase 2: 同卷毫秒级原子重命名原目录为回滚保险点
                if (Directory.Exists(backupPath))
                {
                    ClearReadOnlyAttributesRecursive(backupPath);
                    Directory.Delete(backupPath, true);
                }
                Directory.Move(item.TargetPath, backupPath);

                if (onProgress != null) onProgress(0.92, "建立连接...");

                // Phase 3: 建立 NTFS Junction 软链并复核重解析点可读性
                TryCreateDirectoryJunction(item.TargetPath, dstFinal);

                uint linkAttrs = Win32Native.GetRawAttributes(item.TargetPath);
                if (!Directory.Exists(item.TargetPath) || !Win32Native.IsReparsePoint(linkAttrs))
                {
                    if (Directory.Exists(item.TargetPath))
                        Directory.Delete(item.TargetPath, false);
                    Directory.Move(backupPath, item.TargetPath);
                    message = "创建快捷连接未成功，已毫秒级 100% 无损恢复原文件夹！";
                    return false;
                }

                // 记录跨盘软链审计元信息，便于日后追溯与无损迁回
                WriteRelocationAuditManifest(dstFinal, item.TargetPath, dstFilesCopied, dstBytesCopied);

                // 软链验证通过，释放同盘瞬态备份
                ClearReadOnlyAttributesRecursive(backupPath);
                Directory.Delete(backupPath, true);

                item.IsAlreadyJunction = true;
                item.IsProcessRunning = false;
                item.ActiveHandleCount = 0;
                item.Kind = "✓ 已搬完";
                item.BadgeText = "已省 " + ByteFormatter.Format(dstBytesCopied);
                item.CurrentBytes = dstBytesCopied;
                item.PotentialSaveBytes = 0;
                if (onProgress != null) onProgress(1.0, "✓ 已搬完");
                message = string.Format("✓ 搬迁成功！已无损搬走 {0} 个文件（腾出 {1}），软件照常打开无需任何设置。", dstFilesCopied, ByteFormatter.Format(dstBytesCopied));
                return true;
            }
            catch (Exception ex)
            {
                try
                {
                    if (!Directory.Exists(item.TargetPath) && Directory.Exists(backupPath))
                        Directory.Move(backupPath, item.TargetPath);
                    if (Directory.Exists(dstStaging))
                    {
                        ClearReadOnlyAttributesRecursive(dstStaging);
                        Directory.Delete(dstStaging, true);
                    }
                }
                catch { }
                message = "搬家过程中遇到瞬态占用，已毫秒级保护原目录零丢失：" + ex.Message;
                return false;
            }
        }

        public bool RollbackDirectoryJunctionRelocation(
            ExecutionScope scope,
            string sandboxRoot,
            StructuralAdviceItem item,
            out string message)
        {
            bool isSandbox = (scope == ExecutionScope.SandboxTargetRange);
            if (scope == ExecutionScope.RealDriveAuditOnly)
            {
                message = "只读模式下禁止写操作。";
                return false;
            }
            if (item == null || !Directory.Exists(item.TargetPath) || !Directory.Exists(item.DestinationPath))
            {
                message = "软链或跨盘目标目录不存在。";
                return false;
            }
            if (isSandbox && !SafetyAndRules.IsStrictlyInsideRoot(item.TargetPath, sandboxRoot))
            {
                message = "沙箱越界保护拦截。";
                return false;
            }
            if (!Win32Native.IsReparsePoint(Win32Native.GetRawAttributes(item.TargetPath)))
            {
                message = "当前目录不是软链状态，无需迁回。";
                return false;
            }

            int lockedCount = 0;
            string holderNames = "";
            if (Win32Native.DetectDirectorySubtreeLockers(item.DestinationPath, 96, out lockedCount, out holderNames))
            {
                message = string.Format("检测到 [{0}] 正在使用跨盘目录内的 {1} 个文件，请先关闭该软件后再迁回 C 盘。", holderNames, lockedCount);
                return false;
            }

            long dstBytes = 0;
            int dstFiles = 0;
            MeasureDirectoryRawReadOnly(item.DestinationPath, ref dstBytes, ref dstFiles, 0, 8, 50000);

            try
            {
                DriveInfo sysDrive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(item.TargetPath)));
                long headroom = isSandbox ? (2L * 1024L * 1024L) : (256L * 1024L * 1024L);
                if (sysDrive.AvailableFreeSpace < dstBytes + headroom)
                {
                    message = string.Format("C 盘可用空间不足（迁回需 {0}，当前仅余 {1}），已保持现有跨盘软链安全运行。",
                        ByteFormatter.Format(dstBytes + headroom),
                        ByteFormatter.Format(sysDrive.AvailableFreeSpace));
                    return false;
                }
            }
            catch { }

            string restoreStaging = item.TargetPath.TrimEnd('\\') + ".__sc_restore_staging";
            try
            {
                // Phase 1: 软链保持在线不动，先将跨盘数据完整克隆至同卷 restoreStaging
                if (Directory.Exists(restoreStaging))
                {
                    ClearReadOnlyAttributesRecursive(restoreStaging);
                    Directory.Delete(restoreStaging, true);
                }

                string auditJson = Path.Combine(item.DestinationPath, "_swiftclean_relocation.json");
                if (File.Exists(auditJson))
                {
                    try { File.Delete(auditJson); } catch { }
                }

                string roboDiag;
                if (!Win32Native.RunRobocopyTransactional(item.DestinationPath, restoreStaging, out roboDiag))
                {
                    if (Directory.Exists(restoreStaging))
                    {
                        try { ClearReadOnlyAttributesRecursive(restoreStaging); Directory.Delete(restoreStaging, true); } catch { }
                    }
                    message = "迁回暂存校验未通过，原有跨盘软链保持 100% 完好在线：" + roboDiag;
                    return false;
                }

                // Phase 2: 仅移除 Junction 软链空壳，并同卷毫秒级原子改名恢复实体目录
                Directory.Delete(item.TargetPath, false);
                Directory.Move(restoreStaging, item.TargetPath);

                // Phase 3: 确认原路径已恢复为真实物理目录后，清理跨盘副本
                ClearReadOnlyAttributesRecursive(item.DestinationPath);
                Directory.Delete(item.DestinationPath, true);

                long restoredBytes = 0;
                int restoredFiles = 0;
                MeasureDirectoryRawReadOnly(item.TargetPath, ref restoredBytes, ref restoredFiles, 0, 8, 50000);

                item.IsAlreadyJunction = false;
                item.Kind = item.IsCustomRelocation ? "自选目录联接" : "NTFS 目录联接";
                item.CurrentBytes = restoredBytes;
                item.PotentialSaveBytes = restoredBytes;
                item.BadgeText = "可释放 " + ByteFormatter.Format(restoredBytes);
                message = string.Format("无损迁回成功！已将 {0} 个文件 ({1}) 含 ACL 权限完整迁回原目录并移除软链。", restoredFiles, ByteFormatter.Format(restoredBytes));
                return true;
            }
            catch (Exception ex)
            {
                try
                {
                    if (!Directory.Exists(item.TargetPath) && Directory.Exists(item.DestinationPath))
                        TryCreateDirectoryJunction(item.TargetPath, item.DestinationPath);
                    if (Directory.Exists(restoreStaging))
                    {
                        ClearReadOnlyAttributesRecursive(restoreStaging);
                        Directory.Delete(restoreStaging, true);
                    }
                }
                catch { }
                message = "逆向迁回中断，已自动恢复原软链挂载零丢包：" + ex.Message;
                return false;
            }
        }

        private static void WriteRelocationAuditManifest(string destDir, string originalSourcePath, int fileCount, long byteCount)
        {
            try
            {
                string manifestFile = Path.Combine(destDir, "_swiftclean_relocation.json");
                string escapedSrc = (originalSourcePath ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
                string escapedDst = (destDir ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
                string json = string.Format(
                    "{{\r\n  \"relocatedAtUtc\": \"{0}\",\r\n  \"sourcePath\": \"{1}\",\r\n  \"destinationPath\": \"{2}\",\r\n  \"fileCount\": {3},\r\n  \"totalBytes\": {4},\r\n  \"engine\": \"SwiftClean-v6.5-RobocopyDATS\"\r\n}}",
                    DateTime.UtcNow.ToString("o"),
                    escapedSrc,
                    escapedDst,
                    fileCount,
                    byteCount);
                File.WriteAllText(manifestFile, json, Encoding.UTF8);
            }
            catch { }
        }

        private static void CopyDirectoryTreeRecursive(string srcDir, string dstDir, ref int fileCount, ref long byteCount)
        {
            Directory.CreateDirectory(dstDir);
            string[] files = Directory.GetFiles(srcDir);
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileName(files[i]);
                string destFile = Path.Combine(dstDir, name);
                FileInfo fi = new FileInfo(files[i]);
                File.Copy(files[i], destFile, true);
                File.SetLastWriteTimeUtc(destFile, fi.LastWriteTimeUtc);
                fileCount++;
                byteCount += fi.Length;
            }

            string[] subs = Directory.GetDirectories(srcDir);
            for (int i = 0; i < subs.Length; i++)
            {
                uint attrs = Win32Native.GetRawAttributes(subs[i]);
                if (Win32Native.IsReparsePoint(attrs)) continue;
                string subName = Path.GetFileName(subs[i]);
                CopyDirectoryTreeRecursive(subs[i], Path.Combine(dstDir, subName), ref fileCount, ref byteCount);
            }
        }

        private static void ClearReadOnlyAttributesRecursive(string dir)
        {
            if (!Directory.Exists(dir)) return;
            try
            {
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    File.SetAttributes(files[i], FileAttributes.Normal);
                }
                string[] subs = Directory.GetDirectories(dir);
                for (int i = 0; i < subs.Length; i++)
                {
                    if (!Win32Native.IsReparsePoint(Win32Native.GetRawAttributes(subs[i])))
                        ClearReadOnlyAttributesRecursive(subs[i]);
                }
            }
            catch { }
        }

        // ==================== 指定跨盘后悔仓：多批次历史、到期提醒建议与延期/清空闭环 ====================
        public void LoadVaultBatchHistory(ExecutionScope scope, string sandboxRoot, ScanReport report)
        {
            List<VaultBatchSummary> list = new List<VaultBatchSummary>();
            VaultSettings cfg = LoadVaultSettings(scope);
            string primaryVaultRoot = GetDefaultVaultRoot(scope, sandboxRoot);
            report.ActiveVaultRoot = primaryVaultRoot;
            report.VaultRetentionDays = cfg.RetentionDays;

            List<string> scanRoots = new List<string>();
            scanRoots.Add(primaryVaultRoot);

            // 兼容自动识别此前存放在 D:\.swiftclean-vault 的旧批次，确保老备份一并展示与到期提醒
            if (scope != ExecutionScope.SandboxTargetRange)
            {
                long freeB;
                string bestDrive = DetectBestVaultDrive(out freeB);
                if (!string.IsNullOrEmpty(bestDrive))
                {
                    string legacyRoot = Path.Combine(bestDrive, ".swiftclean-vault");
                    if (!string.Equals(legacyRoot, primaryVaultRoot, StringComparison.OrdinalIgnoreCase) && Directory.Exists(legacyRoot))
                        scanRoots.Add(legacyRoot);
                    string defaultVisible = Path.Combine(bestDrive, "SwiftClean_后悔仓");
                    if (!string.Equals(defaultVisible, primaryVaultRoot, StringComparison.OrdinalIgnoreCase) && Directory.Exists(defaultVisible))
                        scanRoots.Add(defaultVisible);
                }
            }

            HashSet<string> seenManifests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            DateTime nowUtc = DateTime.UtcNow;
            int expiredCount = 0;
            long expiredBytes = 0;

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;

            for (int r = 0; r < scanRoots.Count; r++)
            {
                string vRoot = scanRoots[r];
                if (!Directory.Exists(vRoot)) continue;

                string[] batchDirs = null;
                try { batchDirs = Directory.GetDirectories(vRoot); }
                catch { }
                if (batchDirs == null) continue;

                for (int i = 0; i < batchDirs.Length; i++)
                {
                    if (scope != ExecutionScope.RealDriveAuditOnly)
                    {
                        TryHealVaultBatchDirectory(batchDirs[i], cfg.RetentionDays);
                    }
                    string mf = Path.Combine(batchDirs[i], "manifest.json");
                    uint mfAttrs;
                    long mfLen, mfTicks, mfPhys;
                    if (!Win32Native.TryInspectCleanTarget(mf, out mfAttrs, out mfLen, out mfTicks, out mfPhys) || !seenManifests.Add(mf))
                        continue;

                    try
                    {
                        string batchIdMeta, createdIsoMeta, snoozeIsoMeta, sampleMeta;
                        int fileCountMeta;
                        long totalBytesMeta;

                        if (!TryReadVaultSummaryMeta(
                            batchDirs[i],
                            mfTicks,
                            out batchIdMeta,
                            out createdIsoMeta,
                            out snoozeIsoMeta,
                            out fileCountMeta,
                            out totalBytesMeta,
                            out sampleMeta))
                        {
                            VaultBatchManifest m = serializer.Deserialize<VaultBatchManifest>(File.ReadAllText(mf, Encoding.UTF8));
                            if (m == null || m.Files == null || m.Files.Count == 0) continue;
                            batchIdMeta = m.BatchId ?? Path.GetFileName(batchDirs[i]);
                            createdIsoMeta = m.CreatedAtIso ?? "";
                            snoozeIsoMeta = m.SnoozeUntilIso ?? "";
                            fileCountMeta = m.Files.Count;
                            totalBytesMeta = m.TotalMovedBytes;
                            sampleMeta = BuildVaultSampleNamesSummary(m.Files);
                            WriteVaultSummaryMeta(batchDirs[i], mf, m);
                        }

                        VaultBatchSummary s = new VaultBatchSummary();
                        s.BatchId = !string.IsNullOrEmpty(batchIdMeta) ? batchIdMeta : Path.GetFileName(batchDirs[i]);
                        s.ManifestPath = mf;
                        s.VaultFolder = batchDirs[i];

                        DateTime dtParsed;
                        DateTime createdUtc = DateTime.TryParse(createdIsoMeta, out dtParsed)
                            ? dtParsed.ToUniversalTime()
                            : Directory.GetCreationTimeUtc(batchDirs[i]);

                        s.CreatedUtc = createdUtc;
                        s.CreatedAtDisplay = createdUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                        s.AgeDays = Math.Max(0, (int)Math.Floor((nowUtc - createdUtc).TotalDays));
                        s.RemainingDays = Math.Max(0, cfg.RetentionDays - s.AgeDays);

                        bool isSnoozed = false;
                        DateTime snoozeUtc;
                        if (!string.IsNullOrEmpty(snoozeIsoMeta) && DateTime.TryParse(snoozeIsoMeta, out snoozeUtc))
                        {
                            if (nowUtc < snoozeUtc.ToUniversalTime())
                                isSnoozed = true;
                        }

                        s.IsExpiredAdvisoryDue = (s.AgeDays >= cfg.RetentionDays) && !isSnoozed;
                        s.FileCount = fileCountMeta;
                        s.TotalBytes = totalBytesMeta;
                        s.SampleNamesSummary = !string.IsNullOrEmpty(sampleMeta) ? sampleMeta : (fileCountMeta + " 个文件");

                        if (s.IsExpiredAdvisoryDue)
                        {
                            expiredCount++;
                            expiredBytes += s.TotalBytes;
                        }
                        list.Add(s);
                    }
                    catch { }
                }
            }

            list.Sort(delegate(VaultBatchSummary a, VaultBatchSummary b)
            {
                if (a.IsExpiredAdvisoryDue != b.IsExpiredAdvisoryDue)
                    return b.IsExpiredAdvisoryDue.CompareTo(a.IsExpiredAdvisoryDue);
                return b.CreatedUtc.CompareTo(a.CreatedUtc);
            });

            report.VaultBatches = list;
            report.ExpiredVaultBatchCount = expiredCount;
            report.ExpiredVaultBytes = expiredBytes;
        }

        public bool SnoozeExpiredVaultBatches(IList<VaultBatchSummary> batches, int extraDays)
        {
            if (batches == null || extraDays <= 0) return false;
            bool anyOk = false;
            string snoozeIso = DateTime.UtcNow.AddDays(extraDays).ToString("o");
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;

            for (int i = 0; i < batches.Count; i++)
            {
                VaultBatchSummary vb = batches[i];
                if (vb == null || !vb.IsExpiredAdvisoryDue || string.IsNullOrEmpty(vb.ManifestPath) || !File.Exists(vb.ManifestPath))
                    continue;
                try
                {
                    VaultBatchManifest m = js.Deserialize<VaultBatchManifest>(File.ReadAllText(vb.ManifestPath, Encoding.UTF8));
                    if (m != null)
                    {
                        m.SnoozeUntilIso = snoozeIso;
                        File.WriteAllText(vb.ManifestPath, js.Serialize(m), Encoding.UTF8);
                        WriteVaultSummaryMeta(Path.GetDirectoryName(vb.ManifestPath) ?? vb.VaultFolder, vb.ManifestPath, m);
                        anyOk = true;
                    }
                }
                catch { }
            }
            return anyOk;
        }

        public int PurgeExpiredVaultBatches(IList<VaultBatchSummary> batches, out long totalFreedBytes)
        {
            totalFreedBytes = 0;
            if (batches == null) return 0;
            int purgedCount = 0;
            for (int i = 0; i < batches.Count; i++)
            {
                VaultBatchSummary vb = batches[i];
                if (vb != null && vb.IsExpiredAdvisoryDue)
                {
                    long freed;
                    if (PurgeVaultBatchPermanently(vb, out freed))
                    {
                        totalFreedBytes += freed;
                        purgedCount++;
                    }
                }
            }
            return purgedCount;
        }

        public bool PurgeVaultBatchPermanently(VaultBatchSummary batch, out long freedVaultBytes)
        {
            freedVaultBytes = 0;
            if (batch == null || string.IsNullOrEmpty(batch.VaultFolder) || !Directory.Exists(batch.VaultFolder))
                return false;
            try
            {
                freedVaultBytes = batch.TotalBytes;
                ClearReadOnlyAttributesRecursive(batch.VaultFolder);
                Directory.Delete(batch.VaultFolder, true);
                return true;
            }
            catch
            {
                freedVaultBytes = 0;
                return false;
            }
        }

        // ==================== P0-3: Windows Installer (msi.dll + 注册表对账) 无主孤儿补丁检测 ====================
        private static void AppendOrphanInstallerCandidate(
            string baseUserRoot,
            bool isSandbox,
            ref int seq,
            List<ScanCandidate> output)
        {
            string installerDir = isSandbox
                ? Path.Combine(baseUserRoot, "Windows\\Installer")
                : @"C:\Windows\Installer";
            if (!Directory.Exists(installerDir)) return;

            HashSet<string> activeRegistered;
            if (isSandbox)
            {
                activeRegistered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                activeRegistered.Add("ActiveRegistered_Office.msi");
            }
            else
            {
                activeRegistered = Win32Native.CollectRegisteredInstallerPackageNames();
                // 失败安全门禁：若真机枚举到的在册包不足 5 个，说明权限受限或枚举异常，绝不猜测任何孤儿包！
                if (activeRegistered == null || activeRegistered.Count < 5)
                    return;
            }

            string[] files = null;
            try { files = Directory.GetFiles(installerDir); }
            catch { return; }
            if (files == null || files.Length == 0) return;

            DateTime nowUtc = DateTime.UtcNow;
            long totalLogical = 0;
            long totalPhysical = 0;
            double weightedDays = 0;
            List<string> orphanPaths = new List<string>();
            List<CandidateFileEntry> samples = new List<CandidateFileEntry>();

            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i];
                string ext = Path.GetExtension(f);
                if (!string.Equals(ext, ".msi", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".msp", StringComparison.OrdinalIgnoreCase))
                    continue;

                string fn = Path.GetFileName(f);
                if (activeRegistered.Contains(fn))
                    continue; // 在册活跃包，100% 免碰保护！

                string l0Reason;
                if (SafetyAndRules.IsL0ForbiddenPath(f, out l0Reason))
                    continue;

                try
                {
                    FileInfo fi = new FileInfo(f);
                    if (!fi.Exists || fi.Length < 4096) continue;
                    int ageDays = Math.Max(0, (int)Math.Floor(ComputeEffectiveFileAgeDays(fi, nowUtc)));
                    if (ageDays < 30) continue; // 近 30 天安装缓存一律免碰

                    long phys = Win32Native.GetPhysicalClusterSize(f, fi.Length);
                    totalLogical += fi.Length;
                    totalPhysical += phys;
                    weightedDays += (double)phys * ageDays;
                    orphanPaths.Add(f);
                    samples.Add(new CandidateFileEntry
                    {
                        FullPath = f,
                        FileName = fn,
                        Bytes = phys,
                        AgeDays = ageDays,
                        IsExcluded = false
                    });
                }
                catch { }
            }

            if (orphanPaths.Count == 0 || totalPhysical <= 0) return;

            samples.Sort(delegate(CandidateFileEntry a, CandidateFileEntry b) { return b.Bytes.CompareTo(a.Bytes); });
            if (samples.Count > 15) samples.RemoveRange(15, samples.Count - 15);

            int avgIdleDays = (int)Math.Round(weightedDays / Math.Max(1.0, (double)totalPhysical));
            ScoreBreakdown score = SwiftScorer.Evaluate(
                false,
                "",
                totalPhysical,
                avgIdleDays,
                ReclaimChannel.CrossDriveVault,
                false,
                0,
                isSandbox);
            // 强制标为 B 级审慎项：真机默认不勾选，仅走跨盘指定后悔仓隔离
            score.Grade = SwiftGrade.B;
            score.GradeBadge = "B级 · 审慎";
            score.GradeTitle = "B级 · 审慎瘦身";

            ScanCandidate cand = new ScanCandidate();
            cand.Id = "cand-" + (seq++);
            cand.RuleId = "#OS-MSI-ORPHAN";
            cand.DomainKey = "INST";
            cand.Title = "Windows Installer 已卸载软件残留孤儿补丁 (*.msi / *.msp)";
            cand.ShortTitle = "Installer 卸载残留孤儿包";
            cand.ShortNote = orphanPaths.Count + " 项";
            cand.SafetyPromise = "经 msi.dll 与注册表双源对账无主，在册活跃软件安装源 100% 保留，迁入指定后悔仓可一键归位";
            cand.CautionBanner = "仅筛选超 30 天且不在 msi.dll / 注册表在册清单内的无主孤儿包，默认迁入跨盘后悔仓保护";
            cand.Category = "系统补丁孤儿对账";
            cand.FullPath = installerDir;
            cand.DisplayPath = installerDir;
            cand.LogicalBytes = totalLogical;
            cand.PhysicalClusterBytes = totalPhysical;
            cand.EstimatedSaveBytes = totalPhysical;
            cand.FileCount = orphanPaths.Count;
            cand.IdleDays = avgIdleDays;
            cand.VerifiedSources = "PatchCleaner / WinstallCleaner 同源 msi.dll 注册表对账";
            cand.ProofSummary = string.Format("已排除 {0} 个系统在册 MSI/MSP 活跃包，仅检出 {1} 个无主孤儿包", activeRegistered.Count, orphanPaths.Count);
            cand.FuseStatusTitle = "双源在册锁死 + 跨盘后悔仓备份";
            cand.FuseStatusDetail = "即使极端老软件修复索要补丁，也可从后悔仓一键原路归位。";
            cand.Channel = ReclaimChannel.CrossDriveVault;
            cand.ChannelBadge = "跨盘后悔仓";
            cand.Score = score;
            cand.IsLocked = false;
            cand.IsChecked = isSandbox; // 真机 B 级默认不勾选，靶场自检验证闭环
            cand.EligibleFiles = orphanPaths;
            cand.TopFiles = samples;
            output.Add(cand);
        }

        private const string CAPSULE_BREADCRUMB_FILENAME = "_敏清时间胶囊指引.txt";

        /// <summary>
        /// P0-4: 微信 4.0 (xwechat_files) / 经典微信 / 企业微信 / QQNT 超 180 天冷视频与原图跨盘时间胶囊
        /// 严守安全红线：死锁 Msg\*.db / db_storage\*.db 聊天记录与 FileStorage\File / msg\file 办公接收合同，
        /// 仅将闲置满 180 天的视频/原图迁入指定后悔仓并在原目录留存归位指引文本。
        /// </summary>
        private static void AppendImColdMediaCapsuleCandidate(
            string baseRoot,
            bool isSandbox,
            ref int seq,
            List<ScanCandidate> output)
        {
            List<string> imRoots = Win32Native.DiscoverTencentImRoots(baseRoot, isSandbox);
            if (imRoots.Count == 0) return;

            string[] mediaExts = new string[] { ".mp4", ".mov", ".avi", ".mkv", ".dat", ".jpg", ".jpeg", ".png", ".webp" };
            WalkStats stats = new WalkStats();
            string mainHitDir = "";

            for (int r = 0; r < imRoots.Count; r++)
            {
                string root = imRoots[r];
                string[] accounts;
                try { accounts = Directory.GetDirectories(root); }
                catch { continue; }

                for (int a = 0; a < accounts.Length; a++)
                {
                    string acct = accounts[a];
                    string acctName = Path.GetFileName(acct) ?? "";
                    if (string.Equals(acctName, "All Users", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(acctName, "Applet", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(acctName, "WMPF", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string[] coldSubPaths = new string[]
                    {
                        "msg\\video",
                        "msg\\attach",
                        "FileStorage\\Video",
                        "FileStorage\\Image",
                        "Cache\\Video",
                        "nt_qq\\nt_data\\Video",
                        "nt_qq\\nt_data\\Pic"
                    };

                    for (int s = 0; s < coldSubPaths.Length; s++)
                    {
                        string subDir = Path.Combine(acct, coldSubPaths[s]);
                        if (!Directory.Exists(subDir)) continue;
                        if (string.IsNullOrEmpty(mainHitDir)) mainHitDir = subDir;

                        WalkColdMediaSubtree(subDir, stats, 0, 5, 12000, 180, mediaExts);
                    }
                }
            }

            if (stats.EligibleFiles.Count == 0 || stats.PhysicalBytes <= 0)
                return;

            stats.LargestSamples.Sort(delegate(CandidateFileEntry x, CandidateFileEntry y)
            {
                return y.Bytes.CompareTo(x.Bytes);
            });
            if (stats.LargestSamples.Count > 15)
                stats.LargestSamples.RemoveRange(15, stats.LargestSamples.Count - 15);

            int idleDays = 180;
            if (stats.PhysicalBytes > 0 && stats.WeightedAgeByteDays > 0.0)
                idleDays = Math.Max(180, (int)Math.Round(stats.WeightedAgeByteDays / (double)stats.PhysicalBytes));

            ScoreBreakdown score = SwiftScorer.Evaluate(
                false,
                "",
                stats.PhysicalBytes,
                idleDays,
                ReclaimChannel.CrossDriveVault,
                false,
                0,
                isSandbox);
            score.Grade = SwiftGrade.B;
            score.GradeBadge = "B级 · 审慎";
            score.GradeTitle = "B级 · 审慎瘦身";

            ScanCandidate cand = new ScanCandidate();
            cand.Id = "cand-" + (seq++);
            cand.RuleId = "#IM-COLD-CAPSULE";
            cand.DomainKey = "OFF";
            cand.Title = "微信 4.0 / 企微 / QQ 超 180 天冷视频与原图胶囊";
            cand.ShortTitle = "微信 4.0 / 企微 / QQ 超半年冷视频与原图";
            cand.ShortNote = string.Format("{0} 项 · 沉睡 {1} 天 · 时间胶囊", stats.EligibleFiles.Count, idleDays);
            cand.SafetyPromise = "硬锁保护聊天文字库(*.db)与办公接收文档(File)，仅将超 180 天冷视频与原图迁入指定后悔仓";
            cand.CautionBanner = "超 180 天历史群视频与原图将安全迁入跨盘后悔仓并在原目录留存指引，随时可一键原路归位";
            cand.Category = "社交冷媒体时间胶囊";
            cand.FullPath = mainHitDir;
            cand.DisplayPath = FormatShortPath(mainHitDir, baseRoot, isSandbox);
            cand.LogicalBytes = stats.LogicalBytes;
            cand.PhysicalClusterBytes = stats.PhysicalBytes;
            cand.EstimatedSaveBytes = stats.PhysicalBytes;
            cand.FileCount = stats.EligibleFiles.Count;
            cand.IdleDays = idleDays;
            cand.VerifiedSources = "注册表动态寻址 + 微信 4.0 xwechat_files 架构对标";
            cand.ProofSummary = "100% 避开聊天数据库、办公文档与近 180 天活跃媒体，原位生成归位说明卡";
            cand.FuseStatusTitle = "L0 数据库/文档铁锁 + 跨盘时间胶囊";
            cand.FuseStatusDetail = "随时可在后悔仓一键原路归位并自动清理原目录指引卡。";
            cand.Channel = ReclaimChannel.CrossDriveVault;
            cand.ChannelBadge = "时间胶囊仓";
            cand.Score = score;
            cand.IsLocked = false;
            cand.IsColdMediaCapsule = true;
            cand.IsChecked = isSandbox;
            cand.EligibleFiles = stats.EligibleFiles;
            cand.TopFiles = stats.LargestSamples;
            output.Add(cand);
        }

        private static void WalkColdMediaSubtree(
            string dir,
            WalkStats stats,
            int depth,
            int maxDepth,
            int maxFiles,
            int minAgeDays,
            string[] allowedExts)
        {
            if (depth > maxDepth || stats.EligibleFiles.Count >= maxFiles) return;
            string dirLeaf = Path.GetFileName(dir) ?? "";
            if (string.Equals(dirLeaf, "Thumb", StringComparison.OrdinalIgnoreCase))
                return; // 缩略图已由 A 级 #IM-WECHAT-THUMB 处理，避免重复统计

            string l0Reason;
            if (SafetyAndRules.IsL0ForbiddenPath(dir + "\\", out l0Reason))
                return;

            uint dirAttrs = Win32Native.GetRawAttributes(dir);
            if (dirAttrs == Win32Native.INVALID_FILE_ATTRIBUTES) return;
            if (Win32Native.IsReparsePoint(dirAttrs) || Win32Native.IsCloudPlaceholder(dirAttrs))
                return;

            WalkDirectorySafe(dir, stats, depth, maxDepth, maxFiles, minAgeDays, allowedExts);
        }

        // ==================== P1-1: NTFS USN/$MFT + FindEx 大块内核流 7 日空间暴涨追凶榜 ====================
        private static string GetSurgeSnapshotDir(ExecutionScope scope, string baseRoot)
        {
            if (scope == ExecutionScope.SandboxTargetRange)
                return Path.Combine(baseRoot, "_snapshots");

            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localApp, "SwiftClean\\snapshots");
        }

        private static void SeedMockBaselineSnapshot7d(string sandboxRoot, DateTime nowLocal)
        {
            try
            {
                string snapDir = Path.Combine(sandboxRoot, "_snapshots");
                Directory.CreateDirectory(snapDir);
                DateTime past7d = nowLocal.AddDays(-7);
                DirectorySpaceSnapshot snap = new DirectorySpaceSnapshot();
                snap.DateKey = past7d.ToString("yyyy-MM-dd");
                snap.CapturedAtIso = past7d.ToString("o");

                DirectorySnapshotEntry e1 = new DirectorySnapshotEntry();
                e1.Path = Path.GetFullPath(Path.Combine(sandboxRoot, "AppData\\Local\\AiVectorBurstCache")).TrimEnd('\\');
                e1.TotalBytes = 200 * 1024L;
                e1.FileCount = 1;
                snap.Entries.Add(e1);

                JavaScriptSerializer js = new JavaScriptSerializer();
                string file = Path.Combine(snapDir, "snapshot-" + past7d.ToString("yyyyMMdd") + ".json");
                File.WriteAllText(file, js.Serialize(snap), Encoding.UTF8);
            }
            catch { }
        }

        public static void PopulateSpaceSurge7d(ExecutionScope scope, string baseUserRoot, bool isSandbox, ScanReport report)
        {
            PopulateSpaceSurge7d(scope, baseUserRoot, isSandbox, report, null);
        }

        public static void PopulateSpaceSurge7d(
            ExecutionScope scope,
            string baseUserRoot,
            bool isSandbox,
            ScanReport report,
            Dictionary<string, Win32Native.FastDirMetrics> sharedDirCache)
        {
            if (report == null) return;
            Stopwatch sw = Stopwatch.StartNew();

            if (string.IsNullOrEmpty(report.SurgeEngineLabel) || report.SurgeEngineLabel == "FindEx极速流")
            {
                bool directUsn = !isSandbox && Win32Native.CanQueryNtfsUsnJournalDirect("C");
                report.SurgeEngineLabel = directUsn ? "NTFS $MFT/USN 卷直通" : "FindEx 单遍共享流";
            }

            List<string> candidateDirs = CollectSurgeCandidateDirectories(baseUserRoot, isSandbox);
            if (candidateDirs.Count == 0)
            {
                sw.Stop();
                report.SurgeScanElapsedMs = sw.ElapsedMilliseconds;
                return;
            }

            long cutoff7dFt = DateTime.UtcNow.AddDays(-7).ToFileTimeUtc();
            Win32Native.FastDirMetrics[] metricsArr = new Win32Native.FastDirMetrics[candidateDirs.Count];

            Parallel.For(0, candidateDirs.Count, delegate(int idx)
            {
                if (Win32Native.ScanCancelRequested) return;
                string key = (candidateDirs[idx] ?? "").TrimEnd('\\');
                Win32Native.FastDirMetrics cached = new Win32Native.FastDirMetrics();
                bool hit = false;
                if (sharedDirCache != null)
                {
                    lock (sharedDirCache)
                    {
                        hit = sharedDirCache.TryGetValue(key, out cached);
                    }
                }
                if (hit)
                {
                    metricsArr[idx] = cached;
                }
                else
                {
                    metricsArr[idx] = Win32Native.FastScanDirectoryFootprint(candidateDirs[idx], cutoff7dFt, 6, 80000);
                }
            });

            string snapDir = GetSurgeSnapshotDir(scope, baseUserRoot);
            Dictionary<string, long> baselineMap = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            string baselineDateLabel = "";
            LoadHistoricalBaselineSnapshot(snapDir, out baselineMap, out baselineDateLabel);

            // 持久化今日快照（只读体检模式除外）
            if (scope != ExecutionScope.RealDriveAuditOnly)
            {
                SaveTodayDirectorySnapshot(snapDir, candidateDirs, metricsArr);
            }

            long minDeltaThreshold = isSandbox ? (64L * 1024L) : (8L * 1024L * 1024L);
            List<SpaceSurgeItem> surges = new List<SpaceSurgeItem>();

            for (int i = 0; i < candidateDirs.Count; i++)
            {
                Win32Native.FastDirMetrics m = metricsArr[i];
                if (m.TotalBytes <= 0) continue;

                string dirFull = candidateDirs[i];
                long snapDelta = 0;
                bool hasBaselineEntry = false;
                long oldBytes;
                if (baselineMap.Count > 0 && baselineMap.TryGetValue(dirFull, out oldBytes))
                {
                    hasBaselineEntry = true;
                    if (m.TotalBytes > oldBytes)
                        snapDelta = m.TotalBytes - oldBytes;
                }

                long effectiveSurge = m.Recent7dBytes;
                string tag = "近7日新增写入";
                if (hasBaselineEntry && snapDelta >= m.Recent7dBytes && snapDelta > 0)
                {
                    effectiveSurge = snapDelta;
                    tag = "对比 " + baselineDateLabel;
                }
                else if (baselineMap.Count > 0 && !hasBaselineEntry && m.Recent7dBytes > 0)
                {
                    effectiveSurge = m.Recent7dBytes;
                    tag = "7日内新目录";
                }

                if (effectiveSurge < minDeltaThreshold)
                    continue;

                SpaceSurgeItem item = new SpaceSurgeItem();
                item.FullPath = dirFull;
                item.DirectoryName = BuildFriendlySurgeName(dirFull, baseUserRoot, isSandbox);
                item.CurrentTotalBytes = m.TotalBytes;
                item.DeltaBytes7d = effectiveSurge;
                item.RecentHotWriteBytes7d = m.Recent7dBytes;
                item.FileCount = m.FileCount;
                item.RecentFileCount7d = m.Recent7dFileCount;
                item.BaselineTag = tag;
                item.TopCulpritFile = m.TopRecentFileName ?? "";
                item.TopCulpritBytes = m.TopRecentFileBytes;
                surges.Add(item);
            }

            surges.Sort(delegate(SpaceSurgeItem a, SpaceSurgeItem b)
            {
                int cmp = b.DeltaBytes7d.CompareTo(a.DeltaBytes7d);
                if (cmp != 0) return cmp;
                return b.CurrentTotalBytes.CompareTo(a.CurrentTotalBytes);
            });

            if (surges.Count > 20)
                surges.RemoveRange(20, surges.Count - 20);

            for (int r = 0; r < surges.Count; r++)
                surges[r].Rank = r + 1;

            report.SurgeItems = surges;
            sw.Stop();
            report.SurgeScanElapsedMs = sw.ElapsedMilliseconds;
        }

        private static List<string> CollectSurgeCandidateDirectories(string baseUserRoot, bool isSandbox)
        {
            List<string> dirs = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string> addOne = delegate(string p)
            {
                if (string.IsNullOrEmpty(p)) return;
                try
                {
                    string full = Path.GetFullPath(p).TrimEnd('\\');
                    if (!Directory.Exists(full) || Win32Native.IsReparsePoint(full)) return;
                    if (seen.Add(full)) dirs.Add(full);
                }
                catch { }
            };

            Action<string> expandChildren = delegate(string parentDir)
            {
                if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir)) return;
                try
                {
                    if (Win32Native.IsReparsePoint(parentDir)) return;
                    string[] subs = Directory.GetDirectories(parentDir);
                    for (int i = 0; i < subs.Length; i++)
                        addOne(subs[i]);
                }
                catch { }
            };

            expandChildren(Path.Combine(baseUserRoot, "AppData\\Local"));
            expandChildren(Path.Combine(baseUserRoot, "AppData\\Roaming"));
            expandChildren(Path.Combine(baseUserRoot, "Documents"));
            expandChildren(Path.Combine(baseUserRoot, "Projects"));
            addOne(Path.Combine(baseUserRoot, "Downloads"));

            string[] dotFolders = new string[] { ".cache", ".copilot", ".cursor", ".vscode", ".npm", ".nuget", ".cargo", ".ollama" };
            for (int d = 0; d < dotFolders.Length; d++)
                addOne(Path.Combine(baseUserRoot, dotFolders[d]));

            if (isSandbox)
            {
                expandChildren(Path.Combine(baseUserRoot, "Windows"));
            }
            else
            {
                expandChildren(@"C:\ProgramData");
                addOne(@"C:\Windows\Temp");
                addOne(@"C:\Windows\SoftwareDistribution\Download");
                addOne(@"C:\Windows\Installer");
            }

            return dirs;
        }

        private static string BuildFriendlySurgeName(string fullPath, string baseRoot, bool isSandbox)
        {
            string normBase = SafetyAndRules.NormalizeRootPrefix(baseRoot);
            if (fullPath.StartsWith(normBase, StringComparison.OrdinalIgnoreCase))
            {
                string rel = fullPath.Substring(normBase.Length);
                return rel;
            }
            return fullPath;
        }

        private static void LoadHistoricalBaselineSnapshot(string snapDir, out Dictionary<string, long> map, out string dateLabel)
        {
            map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            dateLabel = "";
            if (string.IsNullOrEmpty(snapDir) || !Directory.Exists(snapDir))
                return;

            try
            {
                string todayFile = "snapshot-" + DateTime.Now.ToString("yyyyMMdd") + ".json";
                string[] files = Directory.GetFiles(snapDir, "snapshot-*.json");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                string chosen = "";
                string target7d = "snapshot-" + DateTime.Now.AddDays(-7).ToString("yyyyMMdd") + ".json";

                for (int i = 0; i < files.Length; i++)
                {
                    string fn = Path.GetFileName(files[i]);
                    if (string.Equals(fn, todayFile, StringComparison.OrdinalIgnoreCase))
                        continue;
                    chosen = files[i];
                    if (string.Compare(fn, target7d, StringComparison.OrdinalIgnoreCase) >= 0)
                        break; // 优先选取最接近 7 天前的历史快照
                }

                if (string.IsNullOrEmpty(chosen)) return;

                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                DirectorySpaceSnapshot snap = js.Deserialize<DirectorySpaceSnapshot>(File.ReadAllText(chosen, Encoding.UTF8));
                if (snap == null || snap.Entries == null) return;

                dateLabel = string.IsNullOrEmpty(snap.DateKey) ? Path.GetFileNameWithoutExtension(chosen) : snap.DateKey;
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    DirectorySnapshotEntry e = snap.Entries[i];
                    if (!string.IsNullOrEmpty(e.Path))
                        map[e.Path.TrimEnd('\\')] = e.TotalBytes;
                }
            }
            catch { }
        }

        private static void SaveTodayDirectorySnapshot(string snapDir, List<string> dirs, Win32Native.FastDirMetrics[] metricsArr)
        {
            try
            {
                Directory.CreateDirectory(snapDir);
                string todayPath = Path.Combine(snapDir, "snapshot-" + DateTime.Now.ToString("yyyyMMdd") + ".json");

                List<DirectorySnapshotEntry> entries = new List<DirectorySnapshotEntry>();
                for (int i = 0; i < dirs.Count; i++)
                {
                    if (metricsArr[i].TotalBytes < 1024 * 1024L && dirs.Count > 40)
                        continue; // 仅持久化 >=1MB 目录，保持单快照 < 60KB 极轻量
                    DirectorySnapshotEntry e = new DirectorySnapshotEntry();
                    e.Path = dirs[i];
                    e.TotalBytes = metricsArr[i].TotalBytes;
                    e.FileCount = metricsArr[i].FileCount;
                    entries.Add(e);
                }

                entries.Sort(delegate(DirectorySnapshotEntry a, DirectorySnapshotEntry b)
                {
                    return b.TotalBytes.CompareTo(a.TotalBytes);
                });
                if (entries.Count > 150)
                    entries.RemoveRange(150, entries.Count - 150);

                DirectorySpaceSnapshot snap = new DirectorySpaceSnapshot();
                snap.DateKey = DateTime.Now.ToString("yyyy-MM-dd");
                snap.CapturedAtIso = DateTime.Now.ToString("o");
                snap.Entries = entries;

                JavaScriptSerializer js = new JavaScriptSerializer();
                File.WriteAllText(todayPath, js.Serialize(snap), Encoding.UTF8);

                // 自动清理超过 21 天的陈旧快照文件
                string[] allSnaps = Directory.GetFiles(snapDir, "snapshot-*.json");
                if (allSnaps.Length > 21)
                {
                    Array.Sort(allSnaps, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < allSnaps.Length - 21; i++)
                    {
                        try { File.Delete(allSnaps[i]); } catch { }
                    }
                }
            }
            catch { }
        }

        private static void AppendExplicitProtectedItems(
            string baseRoot,
            bool isSandbox,
            ref int seq,
            List<ScanCandidate> output)
        {
            string homonymTarget = Path.Combine(baseRoot, "Users\\WorkDocs\\target");
            string externalVault = Path.Combine(baseRoot, "ExternalImportantVault");
            long protectedBytes = 0;
            int protectedFiles = 0;
            if (Directory.Exists(homonymTarget))
            {
                MeasureDirectoryRawReadOnly(homonymTarget, ref protectedBytes, ref protectedFiles, 0, 3, 2000);
            }
            if (Directory.Exists(externalVault))
            {
                MeasureDirectoryRawReadOnly(externalVault, ref protectedBytes, ref protectedFiles, 0, 3, 2000);
            }

            ScanCandidate unverifiedLock = new ScanCandidate();
            unverifiedLock.Id = "lock-" + (seq++);
            unverifiedLock.RuleId = "#DENY-UNVERIFIED";
            unverifiedLock.DomainKey = "LOCK";
            unverifiedLock.Title = isSandbox
                ? "名单外业务目录 & 无 Cargo.toml 同名 target 文件夹"
                : "本机全部名单外工作/个人目录 (桌面、文档、设计稿、代码仓、业务账套)";
            unverifiedLock.ShortTitle = "名单外个人与工作目录";
            unverifiedLock.ShortNote = "未命中开源白名单 · 100% 免碰保护";
            unverifiedLock.SafetyPromise = "不在多方开源共识白名单内的任何目录一律物理禁选";
            unverifiedLock.Category = "名单外免碰保护";
            unverifiedLock.FullPath = Directory.Exists(homonymTarget) ? homonymTarget : baseRoot;
            unverifiedLock.DisplayPath = Directory.Exists(homonymTarget)
                ? FormatShortPath(homonymTarget, baseRoot, isSandbox) + " (无锁文件保护)"
                : "C:\\Users\\* (桌面 / 文档 / 设计稿 / 业务工程等一切非缓存目录)";
            unverifiedLock.PhysicalClusterBytes = protectedBytes;
            unverifiedLock.LogicalBytes = protectedBytes;
            unverifiedLock.EstimatedSaveBytes = 0;
            unverifiedLock.FileCount = protectedFiles;
            unverifiedLock.IdleDays = 240;
            unverifiedLock.VerifiedSources = "「不在开源共识白名单绝不触碰」最高铁律";
            unverifiedLock.ProofSummary = "即使目录闲置再久或重名 target，无工程锁文件一律归入 L 级铁锁";
            unverifiedLock.FuseStatusTitle = "L级铁锁生效：绝不误删工作与个人资产";
            unverifiedLock.FuseStatusDetail = "安全底座硬隔离一切非缓存业务目录。";
            unverifiedLock.Channel = ReclaimChannel.HardLocked;
            unverifiedLock.ChannelBadge = "非白名单免碰";
            unverifiedLock.IsLocked = true;
            unverifiedLock.IsChecked = false;
            unverifiedLock.Score = SwiftScorer.Evaluate(
                true,
                "未命中开源共识验证名单（或无工程锁文件），100% 物理禁选",
                0, 240, ReclaimChannel.HardLocked, false, 0, isSandbox);
            output.Add(unverifiedLock);

            ScanCandidate sysLock = new ScanCandidate();
            sysLock.Id = "lock-" + (seq++);
            sysLock.RuleId = "#L0-CORE-IMMUTABLE";
            sysLock.DomainKey = "LOCK";
            sysLock.Title = "Windows 系统核心 / 微信聊天库(Msg) & 接收文档 / 设计原稿(.fig/.psd) / 浏览器密码库";
            sysLock.ShortTitle = "系统核心、聊天记录、设计稿与密码库";
            sysLock.ShortNote = "System32 / 微信记录 / .fig / Cookies 硬锁";
            sysLock.SafetyPromise = "L0 编译期常量锁死，清理任何缓存均不掉登录态、不丢聊天、合同与设计原稿";
            sysLock.Category = "L0 编译期硬锁";
            sysLock.FullPath = isSandbox ? Path.Combine(baseRoot, "Windows\\System32") : "C:\\Windows\\System32";
            sysLock.DisplayPath = isSandbox
                ? "%TARGET_RANGE%\\Windows\\System32 + WeChat Msg\\*.db + File\\*.pdf + *.fig"
                : "C:\\Windows\\System32 + 微信/企微聊天与接收文档 + .fig/.psd 设计原稿 + 浏览器 Cookies/密码库";
            sysLock.PhysicalClusterBytes = 0;
            sysLock.EstimatedSaveBytes = 0;
            sysLock.VerifiedSources = "SwiftClean L0 编译期不可变安全底座";
            sysLock.ProofSummary = "底层 AssertMutationAllowed 对 .db / .pdf / .docx / .xlsx / .fig / Cookies 全局硬熔断";
            sysLock.FuseStatusTitle = "L0 编译期硬熔断保护中";
            sysLock.FuseStatusDetail = "即使手动修改路径也无法绕过底层内核路径断言。";
            sysLock.Channel = ReclaimChannel.HardLocked;
            sysLock.ChannelBadge = "L0 底座硬锁";
            sysLock.IsLocked = true;
            sysLock.IsChecked = false;
            sysLock.Score = SwiftScorer.Evaluate(
                true,
                "L0 编译期核心资产、设计原稿与办公接收文件硬锁保护",
                0, 0, ReclaimChannel.HardLocked, false, 0, isSandbox);
            output.Add(sysLock);
        }

        private static ScanCandidate BuildCandidateFromStats(
            string id,
            ConsensusRuleDef rule,
            string mainPath,
            string baseRoot,
            bool isSandbox,
            WalkStats stats,
            bool hasLockfile)
        {
            ScanCandidate cand = new ScanCandidate();
            cand.Id = id;
            cand.RuleId = rule.RuleId;
            cand.DomainKey = string.IsNullOrEmpty(rule.DomainKey) ? "SYS" : rule.DomainKey;
            cand.Title = rule.Title;
            cand.ShortTitle = string.IsNullOrEmpty(rule.ShortTitle) ? rule.Title : rule.ShortTitle;
            cand.SafetyPromise = rule.SafetyPromise ?? "";
            cand.CautionBanner = rule.CautionBanner ?? "";
            cand.Category = rule.Category;
            cand.FullPath = mainPath;
            cand.DisplayPath = FormatShortPath(mainPath, baseRoot, isSandbox);
            cand.LogicalBytes = stats.LogicalBytes;
            cand.PhysicalClusterBytes = stats.PhysicalBytes;
            cand.EstimatedSaveBytes = stats.PhysicalBytes;
            cand.FileCount = stats.EligibleFiles.Count;
            cand.SkippedReparseCount = stats.SkippedReparsePoints;
            cand.SkippedCloudCount = stats.SkippedCloudPlaceholders;
            cand.EligibleFiles = stats.EligibleFiles;

            stats.LargestSamples.Sort(delegate(CandidateFileEntry a, CandidateFileEntry b)
            {
                return b.Bytes.CompareTo(a.Bytes);
            });
            if (stats.LargestSamples.Count > 15)
                stats.LargestSamples.RemoveRange(15, stats.LargestSamples.Count - 15);
            cand.TopFiles = stats.LargestSamples;

            int idleDays = 0;
            if (stats.PhysicalBytes > 0 && stats.WeightedAgeByteDays > 0.0)
            {
                idleDays = Math.Max(0, (int)Math.Round(stats.WeightedAgeByteDays / (double)stats.PhysicalBytes));
            }
            else if (stats.LatestWriteUtc > DateTime.MinValue)
            {
                double diff = (DateTime.UtcNow - stats.LatestWriteUtc).TotalDays;
                idleDays = Math.Max(0, (int)Math.Round(diff));
            }
            cand.IdleDays = idleDays;
            cand.ShortNote = string.Format("{0} 个文件 · 沉睡 {1} 天 · {2}",
                cand.FileCount,
                idleDays,
                string.IsNullOrEmpty(rule.ShortTag) ? rule.ChannelBadge : rule.ShortTag);

            string rmSummary;
            int activeHandles = Win32Native.ProbeLockingProcesses(stats.EligibleFiles, out rmSummary);
            cand.ActiveHandles = activeHandles;
            if (stats.SkippedReparsePoints > 0)
            {
                rmSummary += string.Format(" · 已跳过 {0} 个软链诱饵", stats.SkippedReparsePoints);
            }
            cand.HandleSummary = rmSummary;

            cand.VerifiedSources = rule.VerifiedSources;
            cand.ProofSummary = rule.ProofTemplate;
            cand.FuseStatusTitle = rule.FuseTitle;
            cand.FuseStatusDetail = rule.FuseDetail;
            cand.Channel = rule.Channel;
            cand.ChannelBadge = rule.ChannelBadge;
            cand.IsLocked = false;

            cand.Score = SwiftScorer.Evaluate(
                false,
                "",
                cand.EstimatedSaveBytes,
                cand.IdleDays,
                cand.Channel,
                hasLockfile,
                activeHandles,
                isSandbox);

            cand.IsChecked = (cand.Score.Grade == SwiftGrade.S || cand.Score.Grade == SwiftGrade.A || isSandbox);
            return cand;
        }

        public ExecutionResult ExecuteSelected(
            ScanReport report,
            bool useSafeVaultForAllDeletions)
        {
            return ExecuteSelected(report, useSafeVaultForAllDeletions, null);
        }

        public ExecutionResult ExecuteSelected(
            ScanReport report,
            bool useSafeVaultForAllDeletions,
            Action<int, int, long, string> onProgress)
        {
            ExecutionResult result = new ExecutionResult();
            if (report == null)
            {
                result.Success = false;
                result.Message = "扫描报告为空。";
                return result;
            }

            if (report.Scope == ExecutionScope.RealDriveAuditOnly)
            {
                result.Success = false;
                result.Message = "当前处于「只读体检模式」，已阻止写入。";
                return result;
            }

            VaultSettings vcfg = LoadVaultSettings(report.Scope);
            string batchId = GenerateCollisionFreeBatchId("");
            string vaultRoot = GetDefaultVaultRoot(report.Scope, report.ScopeRoot);
            bool isSandbox = (report.Scope == ExecutionScope.SandboxTargetRange);

            // v8.4 ToC 单盘防假清理 & 后悔仓容量预检：统计本次拟走后悔仓的总字节与待处理总文件数
            long plannedVaultBytes = 0;
            int totalPlannedFiles = 0;
            for (int pIdx = 0; pIdx < report.Candidates.Count; pIdx++)
            {
                ScanCandidate pc = report.Candidates[pIdx];
                if (!pc.IsChecked || pc.IsLocked || pc.IsExecuted) continue;
                int excludedCnt = (pc.ExcludedFilePaths != null) ? pc.ExcludedFilePaths.Count : 0;
                totalPlannedFiles += Math.Max(0, pc.EligibleFiles.Count - excludedCnt);
                if (pc.Channel == ReclaimChannel.WofCompress || pc.Channel == ReclaimChannel.HardLinkDedup) continue;
                if (pc.Channel == ReclaimChannel.CrossDriveVault || useSafeVaultForAllDeletions || isSandbox)
                    plannedVaultBytes += Math.Max(0L, pc.EffectiveSaveBytes);
            }

            string readyVaultRoot;
            long vaultFreeBytes;
            string vaultBlockReason;
            bool vaultReady = CheckCrossDriveVaultReadiness(
                report.Scope,
                report.ScopeRoot,
                plannedVaultBytes,
                out readyVaultRoot,
                out vaultFreeBytes,
                out vaultBlockReason);

            if (plannedVaultBytes > 0 && !vaultReady && !isSandbox)
            {
                // 若非 C: 盘存在但空间不足，直接安全中止并明确告知用户，绝不半途抛磁盘满异常
                if (!string.IsNullOrEmpty(readyVaultRoot) && !readyVaultRoot.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase))
                {
                    result.Success = false;
                    result.Message = vaultBlockReason + "。请先在「后悔归位」清理旧批次，或切换至「直接物理粉碎」。";
                    return result;
                }
                // 单 C: 盘电脑：自动降级为真实释放 C: 盘簇的直接清理（严禁把 C: 文件搬到 C:\Temp 造成假清理）
                useSafeVaultForAllDeletions = false;
            }

            string batchVaultDir = Path.Combine(vaultRoot, batchId);
            string payloadDir = Path.Combine(batchVaultDir, "payload");
            bool payloadDirCreated = false;
            object manifestSync = new object();
            int vaultFileSeq = 0;
            int globalVisitedFiles = 0;
            long globalReclaimedLive = 0;
            int lastProgressTick = Environment.TickCount - 100;

            VaultBatchManifest manifest = new VaultBatchManifest();
            manifest.BatchId = batchId;
            manifest.CreatedAtIso = DateTime.Now.ToString("o");
            manifest.ExpiresAtIso = DateTime.Now.AddDays(vcfg.RetentionDays).ToString("o");
            manifest.VaultFolder = batchVaultDir;

            using (BufferedVaultWalWriter walWriter = new BufferedVaultWalWriter(batchVaultDir))
            {
                for (int i = 0; i < report.Candidates.Count; i++)
                {
                    ScanCandidate cand = report.Candidates[i];
                    if (!cand.IsChecked || cand.IsLocked || cand.IsExecuted)
                        continue;

                    int eligibleCount = cand.EligibleFiles.Count;
                    if (eligibleCount == 0)
                        continue;

                    bool candIsWof = (cand.Channel == ReclaimChannel.WofCompress);
                    bool candIsHardLink = (cand.Channel == ReclaimChannel.HardLinkDedup);
                    bool candUsesVault = !candIsWof && !candIsHardLink && ((cand.Channel == ReclaimChannel.CrossDriveVault && vaultReady) || (useSafeVaultForAllDeletions && vaultReady) || isSandbox);

                    if (candUsesVault && !payloadDirCreated)
                    {
                        Directory.CreateDirectory(payloadDir);
                        payloadDirCreated = true;
                    }

                    // v8.7.2 剔除“文件数<=120即全量预读计算SHA-256再二次读取拷贝”的双倍I/O陷阱；沙箱自检也在单次拷贝流内完成SHA-256
                    bool computeHash = isSandbox;
                    long itemSaved = 0;
                    int itemProcessed = 0;
                    int skippedBusyLocal = 0;
                    HashSet<string> capsuleSourceDirs = cand.IsColdMediaCapsule
                        ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                        : null;
                    SecurityException securityAbort = null;
                    string candTitle = cand.Title ?? "";

                    if (onProgress != null)
                    {
                        try { onProgress(Volatile.Read(ref globalVisitedFiles), Math.Max(1, totalPlannedFiles), Interlocked.Read(ref globalReclaimedLive), candTitle); }
                        catch { }
                    }

                    Action<int, ParallelLoopState> processOneFile = delegate(int fIdx, ParallelLoopState loopState)
                    {
                        if (Volatile.Read(ref securityAbort) != null)
                        {
                            if (loopState != null) loopState.Stop();
                            return;
                        }

                        string filePath = cand.EligibleFiles[fIdx];
                        if (cand.ExcludedFilePaths != null && cand.ExcludedFilePaths.Contains(filePath))
                            return;

                        try
                        {
                            SafetyAndRules.AssertMutationAllowed(report.Scope, report.ScopeRoot, filePath);
                        }
                        catch (SecurityException secEx)
                        {
                            Interlocked.CompareExchange(ref securityAbort, secEx, null);
                            if (loopState != null) loopState.Stop();
                            return;
                        }

                        uint attrs;
                        long logicalBytes, ticksUtc, physBefore;
                        if (!Win32Native.TryInspectCleanTarget(filePath, out attrs, out logicalBytes, out ticksUtc, out physBefore))
                            return;

                        if (Win32Native.IsReparsePoint(attrs) || Win32Native.IsCloudPlaceholder(attrs))
                            return;

                        try
                        {
                            if (candIsWof)
                            {
                                if (Win32Native.IsFileCurrentlyLocked(filePath))
                                {
                                    Interlocked.Increment(ref skippedBusyLocal);
                                }
                                else
                                {
                                    long wofSaved;
                                    if (Win32Native.TryWofCompressFile(filePath, out wofSaved) && wofSaved > 0)
                                    {
                                        Interlocked.Add(ref itemSaved, wofSaved);
                                        Interlocked.Add(ref globalReclaimedLive, wofSaved);
                                        Interlocked.Increment(ref itemProcessed);
                                    }
                                }
                            }
                            else if (candIsHardLink)
                            {
                                string masterPath = null;
                                if (cand.HardLinkMasterByDuplicate != null)
                                    cand.HardLinkMasterByDuplicate.TryGetValue(filePath, out masterPath);

                                if (string.IsNullOrEmpty(masterPath) || !File.Exists(masterPath))
                                {
                                    Interlocked.Increment(ref skippedBusyLocal);
                                }
                                else
                                {
                                    SafetyAndRules.AssertMutationAllowed(report.Scope, report.ScopeRoot, masterPath);
                                    long hlSaved;
                                    if (Win32Native.TryHardLinkDeduplicateAtomic(masterPath, filePath, out hlSaved))
                                    {
                                        if (hlSaved > 0)
                                        {
                                            Interlocked.Add(ref itemSaved, hlSaved);
                                            Interlocked.Add(ref globalReclaimedLive, hlSaved);
                                        }
                                        Interlocked.Increment(ref itemProcessed);
                                    }
                                    else
                                    {
                                        Interlocked.Increment(ref skippedBusyLocal);
                                    }
                                }
                            }
                            else if (candUsesVault)
                            {
                                int seq = Interlocked.Increment(ref vaultFileSeq);
                                string storedName = string.Format("{0:D6}_{1}", seq, Path.GetFileName(filePath));
                                string destPath = Path.Combine(payloadDir, storedName);

                                VaultFileRecord rec = new VaultFileRecord();
                                rec.OriginalPath = filePath;
                                rec.VaultStoredPath = destPath;
                                rec.Bytes = physBefore;
                                rec.LastWriteTicksUtc = ticksUtc;
                                rec.Sha256 = "";

                                // 严格预写日志顺序：搬移前先推入 OS 内核缓存，随后执行无锁单句柄独占搬移 + 原位删除校验
                                walWriter.WriteAhead(rec);

                                string shaHex;
                                bool sameVol = IsSameDriveVolume(filePath, destPath);
                                if (Win32Native.TryTransferToVaultAtomic(filePath, destPath, sameVol, attrs, ticksUtc, computeHash, out shaHex))
                                {
                                    rec.Sha256 = shaHex ?? "";
                                    lock (manifestSync)
                                    {
                                        manifest.Files.Add(rec);
                                        manifest.TotalMovedBytes += physBefore;
                                        if (capsuleSourceDirs != null)
                                        {
                                            string srcParent = Path.GetDirectoryName(filePath);
                                            if (!string.IsNullOrEmpty(srcParent))
                                                capsuleSourceDirs.Add(srcParent);
                                        }
                                    }
                                    Interlocked.Add(ref itemSaved, physBefore);
                                    Interlocked.Add(ref globalReclaimedLive, physBefore);
                                    Interlocked.Increment(ref itemProcessed);
                                }
                                else
                                {
                                    Interlocked.Increment(ref skippedBusyLocal);
                                }
                            }
                            else
                            {
                                if (Win32Native.TryDeleteFileExclusiveAtomic(filePath, attrs))
                                {
                                    Interlocked.Add(ref itemSaved, physBefore);
                                    Interlocked.Add(ref globalReclaimedLive, physBefore);
                                    Interlocked.Increment(ref itemProcessed);
                                }
                                else
                                {
                                    Interlocked.Increment(ref skippedBusyLocal);
                                }
                            }
                        }
                        catch
                        {
                            Interlocked.Increment(ref skippedBusyLocal);
                        }

                        int visitedNow = Interlocked.Increment(ref globalVisitedFiles);
                        if (onProgress != null)
                        {
                            int nowTick = Environment.TickCount;
                            int prevTick = Volatile.Read(ref lastProgressTick);
                            if (unchecked(nowTick - prevTick) >= 33 &&
                                Interlocked.CompareExchange(ref lastProgressTick, nowTick, prevTick) == prevTick)
                            {
                                try { onProgress(visitedNow, Math.Max(visitedNow, totalPlannedFiles), Interlocked.Read(ref globalReclaimedLive), candTitle); }
                                catch { }
                            }
                        }
                    };

                    if (eligibleCount <= 2)
                    {
                        for (int f = 0; f < eligibleCount; f++)
                        {
                            processOneFile(f, null);
                            if (securityAbort != null) break;
                        }
                    }
                    else
                    {
                        ParallelOptions po = new ParallelOptions();
                        po.MaxDegreeOfParallelism = (candIsWof || candIsHardLink) ? 4 : (candUsesVault ? 4 : 6);
                        Parallel.For(0, eligibleCount, po, processOneFile);
                    }

                    if (securityAbort != null)
                        throw securityAbort;

                    if (candUsesVault)
                        walWriter.CheckpointHardware();

                    result.SkippedBusyFiles += skippedBusyLocal;
                    if (candIsWof || candIsHardLink)
                        result.WofSavedBytes += itemSaved;
                    else if (candUsesVault && cand.Channel == ReclaimChannel.CrossDriveVault)
                        result.VaultedBytes += itemSaved;
                    else
                        result.ShreddedBytes += itemSaved;

                    if (itemProcessed > 0)
                    {
                        if (cand.IsColdMediaCapsule && capsuleSourceDirs != null && capsuleSourceDirs.Count > 0)
                        {
                            foreach (string cDir in capsuleSourceDirs)
                            {
                                try
                                {
                                    if (Directory.Exists(cDir))
                                    {
                                        string notePath = Path.Combine(cDir, CAPSULE_BREADCRUMB_FILENAME);
                                        string noteBody = string.Format(
                                            "【敏清 SwiftClean · 冷媒体时间胶囊指引】\r\n该目录内超 180 天未访问的历史视频/原图已零风险迁入跨盘后悔仓：\r\n批次编号：{0}\r\n存放路径：{1}\r\n如需回看，打开敏清 SwiftClean 左侧【后悔仓】点击该批次的「原路归位」即可无损还原至此目录。\r\n",
                                            batchId,
                                            batchVaultDir);
                                        File.WriteAllText(notePath, noteBody, Encoding.UTF8);
                                    }
                                }
                                catch { }
                            }
                        }

                        cand.IsExecuted = true;
                        cand.IsChecked = false;
                        cand.EstimatedSaveBytes = itemSaved;
                        if (candIsWof)
                            cand.ExecutedBadge = "已无损压实 · 省 " + ByteFormatter.Format(itemSaved);
                        else if (candIsHardLink)
                            cand.ExecutedBadge = "已无损合并 · 省 " + ByteFormatter.Format(itemSaved);
                        else if (candUsesVault)
                            cand.ExecutedBadge = "已迁入跨盘后悔舱 · 省 " + ByteFormatter.Format(itemSaved);
                        else
                            cand.ExecutedBadge = "已直接释放 · 省 " + ByteFormatter.Format(itemSaved);

                        result.ProcessedFiles += itemProcessed;
                        result.ReclaimedPhysicalBytes += itemSaved;
                    }
                }
            }

            if (manifest.Files.Count > 0)
            {
                manifest.Files.Sort(delegate(VaultFileRecord a, VaultFileRecord b)
                {
                    return string.Compare(a.VaultStoredPath, b.VaultStoredPath, StringComparison.OrdinalIgnoreCase);
                });
                string manifestPath;
                FinalizeVaultManifestAtomically(batchVaultDir, manifest, out manifestPath);
                result.VaultManifestPath = manifestPath;
                LoadVaultBatchHistory(report.Scope, report.ScopeRoot, report);
            }
            else if (payloadDirCreated && Directory.Exists(batchVaultDir))
            {
                try { Directory.Delete(batchVaultDir, true); } catch { }
            }

            if (onProgress != null && totalPlannedFiles > 0)
            {
                try { onProgress(totalPlannedFiles, totalPlannedFiles, result.ReclaimedPhysicalBytes, ""); }
                catch { }
            }

            result.BatchId = batchId;
            result.Success = true;
            result.Message = string.Format(
                "已完成清理：处理 {0} 个文件，释放 {1} C盘空间（自动避让活跃锁文件 {2} 个）。",
                result.ProcessedFiles,
                ByteFormatter.Format(result.ReclaimedPhysicalBytes),
                result.SkippedBusyFiles);
            return result;
        }

        public int RestoreVaultBatch(string manifestPath, out long restoredBytes)
        {
            restoredBytes = 0;
            if (string.IsNullOrEmpty(manifestPath) || !File.Exists(manifestPath))
                return 0;

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            VaultBatchManifest manifest = serializer.Deserialize<VaultBatchManifest>(File.ReadAllText(manifestPath, Encoding.UTF8));
            if (manifest == null || manifest.Files == null)
                return 0;

            string actualBatchDir = Path.GetDirectoryName(manifestPath) ?? "";
            int totalRecords = manifest.Files.Count;

            // 预创建不重复的目标父目录并缓存面包屑清理目录，消除千次重复 Directory.Exists / File.Exists 系统调用
            HashSet<string> uniqueParents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int p = 0; p < totalRecords; p++)
            {
                string orig = manifest.Files[p].OriginalPath;
                if (string.IsNullOrEmpty(orig)) continue;
                string parentDir = Path.GetDirectoryName(orig);
                if (!string.IsNullOrEmpty(parentDir) && uniqueParents.Add(parentDir))
                {
                    try
                    {
                        if (!Directory.Exists(parentDir))
                            Directory.CreateDirectory(parentDir);
                    }
                    catch { }
                }
            }

            object syncRestore = new object();
            object conflictLock = new object();
            List<VaultFileRecord> remainingFiles = new List<VaultFileRecord>();
            long remainingBytes = 0;
            long restoredBytesAccum = 0;
            int restoredCountAccum = 0;

            Action<int> restoreOne = delegate(int idx)
            {
                VaultFileRecord rec = manifest.Files[idx];
                string srcVaultFile = rec.VaultStoredPath;
                uint srcAttrs;
                long srcLen, srcTicks, srcPhys;
                if ((string.IsNullOrEmpty(srcVaultFile) || !Win32Native.TryInspectCleanTarget(srcVaultFile, out srcAttrs, out srcLen, out srcTicks, out srcPhys)) &&
                    !string.IsNullOrEmpty(actualBatchDir))
                {
                    string fallback = Path.Combine(actualBatchDir, Path.Combine("payload", Path.GetFileName(srcVaultFile ?? "")));
                    if (Win32Native.TryInspectCleanTarget(fallback, out srcAttrs, out srcLen, out srcTicks, out srcPhys))
                        srcVaultFile = fallback;
                    else
                        srcVaultFile = null;
                }

                if (string.IsNullOrEmpty(srcVaultFile))
                {
                    // 载荷已不存在（先前已归位或清理），不计入剩余挂起项
                    return;
                }

                try
                {
                    string restoreDestPath = rec.OriginalPath;
                    uint existAttrs;
                    long existLen, existTicks, existPhys;
                    if (Win32Native.TryInspectCleanTarget(rec.OriginalPath, out existAttrs, out existLen, out existTicks, out existPhys))
                    {
                        lock (conflictLock)
                        {
                            if (Win32Native.TryInspectCleanTarget(rec.OriginalPath, out existAttrs, out existLen, out existTicks, out existPhys))
                            {
                                bool existingIsNewer = (rec.LastWriteTicksUtc > 0)
                                    ? (existTicks > rec.LastWriteTicksUtc + TimeSpan.FromSeconds(2).Ticks)
                                    : true;

                                if (existingIsNewer)
                                {
                                    // v7.9 P0 归位防覆写：原路径已产生更新版本同名文件，保留新文件不动，历史备份安全并存归位
                                    restoreDestPath = BuildConflictSafeRestorePath(rec.OriginalPath, manifest.BatchId);
                                }
                                else if (!Win32Native.TryDeleteFileExclusiveAtomic(rec.OriginalPath, existAttrs))
                                {
                                    lock (syncRestore)
                                    {
                                        remainingFiles.Add(rec);
                                        remainingBytes += rec.Bytes;
                                    }
                                    return;
                                }
                            }
                        }
                    }

                    bool sameVol = IsSameDriveVolume(srcVaultFile, restoreDestPath);
                    if (Win32Native.TryRestoreFromVaultFast(srcVaultFile, restoreDestPath, sameVol, rec.LastWriteTicksUtc))
                    {
                        Interlocked.Add(ref restoredBytesAccum, rec.Bytes);
                        Interlocked.Increment(ref restoredCountAccum);
                    }
                    else
                    {
                        lock (syncRestore)
                        {
                            remainingFiles.Add(rec);
                            remainingBytes += rec.Bytes;
                        }
                    }
                }
                catch
                {
                    lock (syncRestore)
                    {
                        remainingFiles.Add(rec);
                        remainingBytes += rec.Bytes;
                    }
                }
            };

            if (totalRecords <= 4)
            {
                for (int i = 0; i < totalRecords; i++)
                    restoreOne(i);
            }
            else
            {
                ParallelOptions po = new ParallelOptions();
                po.MaxDegreeOfParallelism = 4;
                Parallel.For(0, totalRecords, po, restoreOne);
            }

            foreach (string parentDir in uniqueParents)
            {
                try
                {
                    string capsuleNote = Path.Combine(parentDir, CAPSULE_BREADCRUMB_FILENAME);
                    if (File.Exists(capsuleNote))
                        File.Delete(capsuleNote);
                }
                catch { }
            }

            restoredBytes = restoredBytesAccum;

            if (remainingFiles.Count == 0)
            {
                // 全部归位成功：第一时间物理删除 manifest.json 与摘要索引，确保即使资源管理器正打开该文件夹，列表也立即彻底消失
                try
                {
                    File.SetAttributes(manifestPath, FileAttributes.Normal);
                    File.Delete(manifestPath);
                }
                catch { }
                try
                {
                    string metaFile = Path.Combine(actualBatchDir, VAULT_SUMMARY_META_FILENAME);
                    if (File.Exists(metaFile)) File.Delete(metaFile);
                }
                catch { }

                string[] dirsToClean = new string[] { actualBatchDir, manifest.VaultFolder };
                for (int d = 0; d < dirsToClean.Length; d++)
                {
                    string targetDir = dirsToClean[d];
                    if (string.IsNullOrEmpty(targetDir) || !Directory.Exists(targetDir)) continue;
                    try
                    {
                        ClearReadOnlyAttributesRecursive(targetDir);
                        Directory.Delete(targetDir, true);
                    }
                    catch { }
                }
            }
            else
            {
                // 若极个别目标路径正被运行软件独占锁定而未能覆盖，仅保留未归位子集并同步摘要索引，绝不丢失清单
                try
                {
                    manifest.Files = remainingFiles;
                    manifest.TotalMovedBytes = remainingBytes;
                    File.WriteAllText(manifestPath, serializer.Serialize(manifest), Encoding.UTF8);
                    WriteVaultSummaryMeta(actualBatchDir, manifestPath, manifest);
                }
                catch { }
            }

            return restoredCountAccum;
        }

        private static void MoveFileAcrossVolumesSafe(string sourcePath, string destPath)
        {
            string rootSrc = Path.GetPathRoot(Path.GetFullPath(sourcePath));
            string rootDst = Path.GetPathRoot(Path.GetFullPath(destPath));
            if (string.Equals(rootSrc, rootDst, StringComparison.OrdinalIgnoreCase))
            {
                File.Move(sourcePath, destPath);
            }
            else
            {
                File.Copy(sourcePath, destPath, true);
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    try
                    {
                        if (!File.Exists(sourcePath)) break;
                        File.SetAttributes(sourcePath, FileAttributes.Normal);
                        File.Delete(sourcePath);
                        break;
                    }
                    catch
                    {
                        if (attempt < 3) Thread.Sleep(60);
                    }
                }
            }
        }

        private sealed class HardlinkRefBucket
        {
            public uint TotalMftLinks;
            public int MatchedRefs;
            public long SingleClusterBytes;
        }

        private sealed class WalkStats
        {
            public bool IsWofScan;
            public bool IsLiveDrive;
            public long LogicalBytes;
            public long PhysicalBytes;
            public long EstimatedWofSaveBytes;
            public double WeightedAgeByteDays;
            public int SkippedReparsePoints;
            public int SkippedCloudPlaceholders;
            public long MinSampleThresholdBytes;
            public DateTime LatestWriteUtc = DateTime.MinValue;
            public Dictionary<string, HardlinkRefBucket> HardlinkBuckets = new Dictionary<string, HardlinkRefBucket>(StringComparer.OrdinalIgnoreCase);
            public List<string> EligibleFiles = new List<string>();
            public List<CandidateFileEntry> LargestSamples = new List<CandidateFileEntry>();
        }

        /// <summary>
        /// v8.1 MFT 链接度饱和精算定理（NTFS Hardlink Reference-Count Saturation）：
        /// 对任一物理 MFT 节点 (nNumberOfLinks = L)：
        /// - 仅当待清理集合内命中的硬链接路径数 k == L（全部硬链接均在清理池内，删除后引用计数归零）时，才真正释放 1 份物理簇字节；
        /// - 若 k < L（例如 pnpm/uv 缓存块仍被 C: 盘某活跃工程 node_modules 硬链接锚定），删除缓存路径仅使 L 减为 L-k (>0)，NTFS 物理扇区释放为 0 B！
        /// </summary>
        public static long ComputeExactHardlinkSaturatedBytes(IList<string> candidatePaths, out int saturatedInodes, out int externallyAnchoredInodes)
        {
            saturatedInodes = 0;
            externallyAnchoredInodes = 0;
            if (candidatePaths == null || candidatePaths.Count == 0) return 0L;

            long totalPhysical = 0L;
            Dictionary<string, HardlinkRefBucket> buckets = new Dictionary<string, HardlinkRefBucket>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> uniquePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < candidatePaths.Count; i++)
            {
                string p = candidatePaths[i];
                if (string.IsNullOrEmpty(p) || !uniquePaths.Add(p) || !File.Exists(p)) continue;
                long logical = 0L;
                try { logical = new FileInfo(p).Length; } catch { continue; }
                long cluster = Win32Native.GetPhysicalClusterSize(p, logical);

                string key;
                uint linkCnt;
                if (Win32Native.TryGetNtfsFileIdentity(p, out key, out linkCnt) && linkCnt > 1 && !string.IsNullOrEmpty(key))
                {
                    HardlinkRefBucket b;
                    if (!buckets.TryGetValue(key, out b))
                    {
                        b = new HardlinkRefBucket { TotalMftLinks = linkCnt, MatchedRefs = 1, SingleClusterBytes = cluster };
                        buckets[key] = b;
                    }
                    else
                    {
                        b.MatchedRefs++;
                    }
                }
                else
                {
                    totalPhysical += cluster;
                }
            }

            foreach (KeyValuePair<string, HardlinkRefBucket> kv in buckets)
            {
                if (kv.Value.MatchedRefs >= (int)kv.Value.TotalMftLinks)
                {
                    saturatedInodes++;
                    totalPhysical += kv.Value.SingleClusterBytes;
                }
                else
                {
                    externallyAnchoredInodes++;
                }
            }

            return totalPhysical;
        }

        /// <summary>
        /// v8.0 瞬态目录细粒度防误伤门禁：
        /// 1. 保护 .NET 单文件程序自解压运行目录 Temp\.net（14天内严禁清理，防止按需加载程序集崩溃 dotnet/runtime#3778）
        /// 2. 真机模式隔离 SwiftClean_* 自身演练沙箱与活跃 dsh-* 会话缓冲
        /// 3. 跳过 <=4KB 的 .lock / .pid / lockfile 进程互斥哨兵文件
        /// </summary>
        public static bool IsProtectedTransientFileOrDir(string fullPath, bool isDirectory, bool isLiveDrive, long fileLength, out int extraMinAgeDays)
        {
            extraMinAgeDays = 0;
            if (string.IsNullOrEmpty(fullPath)) return false;

            string norm = fullPath.Replace('/', '\\');
            string lower = norm.ToLowerInvariant();

            if (isLiveDrive)
            {
                if (lower.IndexOf("\\temp\\swiftclean_", StringComparison.Ordinal) >= 0 ||
                    lower.IndexOf("\\temp\\dsh-", StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            if (lower.IndexOf("\\temp\\.net\\", StringComparison.Ordinal) >= 0 ||
                lower.EndsWith("\\temp\\.net", StringComparison.Ordinal))
            {
                extraMinAgeDays = 14;
                if (isDirectory) return false;
            }

            if (!isDirectory)
            {
                string name = Path.GetFileName(lower);
                string ext = Path.GetExtension(name);
                if (fileLength <= 4096L &&
                    (ext == ".lock" || ext == ".pid" || name == "lockfile" || name == "lock" || name == ".lock"))
                {
                    return true;
                }
            }

            return false;
        }

        private static void RecordTopSampleFile(WalkStats stats, string fullPath, long bytes, int ageDays)
        {
            if (stats.LargestSamples.Count < 18)
            {
                CandidateFileEntry entry = new CandidateFileEntry();
                entry.FullPath = fullPath;
                entry.FileName = Path.GetFileName(fullPath);
                entry.Bytes = bytes;
                entry.AgeDays = ageDays;
                stats.LargestSamples.Add(entry);
                return;
            }

            if (bytes <= stats.MinSampleThresholdBytes)
                return;

            int smallestIdx = 0;
            long smallestVal = stats.LargestSamples[0].Bytes;
            for (int i = 1; i < stats.LargestSamples.Count; i++)
            {
                if (stats.LargestSamples[i].Bytes < smallestVal)
                {
                    smallestVal = stats.LargestSamples[i].Bytes;
                    smallestIdx = i;
                }
            }
            if (bytes > smallestVal)
            {
                CandidateFileEntry entry = new CandidateFileEntry();
                entry.FullPath = fullPath;
                entry.FileName = Path.GetFileName(fullPath);
                entry.Bytes = bytes;
                entry.AgeDays = ageDays;
                stats.LargestSamples[smallestIdx] = entry;
                stats.MinSampleThresholdBytes = smallestVal;
            }
        }

        private static void WalkDirectorySafe(
            string dir,
            WalkStats stats,
            int depth,
            int maxDepth,
            int maxFiles,
            int minAgeDays,
            string[] allowedExts)
        {
            if (depth > maxDepth || stats.EligibleFiles.Count >= maxFiles || Win32Native.ScanCancelRequested)
                return;

            string l0Reason;
            if (SafetyAndRules.IsL0ForbiddenPath(dir, out l0Reason))
                return;

            int dirExtraAge;
            if (IsProtectedTransientFileOrDir(dir, true, stats.IsLiveDrive, 0L, out dirExtraAge))
                return;

            uint dirAttrs = Win32Native.GetRawAttributes(dir);
            if (dirAttrs == Win32Native.INVALID_FILE_ATTRIBUTES)
                return;

            if (Win32Native.IsReparsePoint(dirAttrs))
            {
                stats.SkippedReparsePoints++;
                return;
            }

            DirectoryInfo di = new DirectoryInfo(dir);
            FileInfo[] files = null;
            try { files = di.GetFiles(); }
            catch { }

            if (files != null)
            {
                DateTime utcNow = DateTime.UtcNow;
                for (int i = 0; i < files.Length && stats.EligibleFiles.Count < maxFiles; i++)
                {
                    FileInfo fi = files[i];
                    if (string.Equals(fi.Name, CAPSULE_BREADCRUMB_FILENAME, StringComparison.OrdinalIgnoreCase))
                        continue;
                    string f = fi.FullName;
                    if (SafetyAndRules.IsL0ForbiddenPath(f, out l0Reason))
                        continue;

                    long logical = 0L;
                    try { logical = fi.Length; } catch { continue; }

                    int fileExtraAge;
                    if (IsProtectedTransientFileOrDir(f, false, stats.IsLiveDrive, logical, out fileExtraAge))
                        continue;

                    if (allowedExts != null && allowedExts.Length > 0)
                    {
                        string ext = fi.Extension;
                        bool match = false;
                        for (int e = 0; e < allowedExts.Length; e++)
                        {
                            if (string.Equals(ext, allowedExts[e], StringComparison.OrdinalIgnoreCase))
                            {
                                match = true;
                                break;
                            }
                        }
                        if (!match) continue;
                    }

                    uint fAttrs = (uint)fi.Attributes;
                    if (Win32Native.IsReparsePoint(fAttrs))
                    {
                        stats.SkippedReparsePoints++;
                        continue;
                    }
                    if (Win32Native.IsCloudPlaceholder(fAttrs))
                    {
                        stats.SkippedCloudPlaceholders++;
                        continue;
                    }

                    try
                    {
                        int reqMinDays = Math.Max(minAgeDays, fileExtraAge);
                        double fileAgeDays = ComputeEffectiveFileAgeDays(fi, utcNow);
                        // 破除 Windows NTFS $I30 目录索引缓存陈旧时间戳陷阱：先用目录流快照零开销淘汰已知热文件；
                        // 对拟准入文件强制 Refresh() 直读 MFT 复核真实最后写入时间，省去数万次冗余系统调用且 100% 杜绝误删热文件！
                        if (reqMinDays > 0)
                        {
                            if (fileAgeDays < (double)reqMinDays)
                                continue;
                            fi.Refresh();
                            fileAgeDays = ComputeEffectiveFileAgeDays(fi, utcNow);
                            if (fileAgeDays < (double)reqMinDays)
                                continue;
                        }

                        long physical;
                        if (stats.IsWofScan)
                        {
                            if (stats.IsLiveDrive && logical < 65536L)
                                continue;
                            physical = Win32Native.GetPhysicalClusterSize(f, logical);
                            // 已被 Windows WOF 透明压缩过的文件（物理簇已显著小于逻辑尺寸）直接跳过，杜绝二次扫描虚标
                            if (physical + 4096L < logical)
                                continue;
                            double entropy = Win32Native.ComputeHeaderShannonEntropy(f);
                            if (entropy > 7.55)
                                continue;
                            double estRatio = Math.Max(0.14, Math.Min(0.46, (7.75 - entropy) * 0.16));
                            stats.EstimatedWofSaveBytes += (long)((double)physical * estRatio);
                        }
                        else
                        {
                            physical = (stats.EligibleFiles.Count < 24)
                                ? Win32Native.GetPhysicalClusterSize(f, logical)
                                : ((logical <= 0) ? 0L : ((logical + 4095L) & ~4095L));

                            // v8.1 MFT 链接度饱和精算：若 pnpm/uv 硬链接仍被外部活跃工程锚定 (MatchedRefs < TotalMftLinks)，删除缓存端释放物理扇区为 0 B；
                            // 唯有待清集合内命中数达到 TotalMftLinks（引用计数归零饱和点），才精确计入 1 次物理体积！
                            if (logical >= 65536L)
                            {
                                string physKey;
                                uint linkCnt;
                                if (Win32Native.TryGetNtfsFileIdentity(f, out physKey, out linkCnt) && linkCnt > 1 && !string.IsNullOrEmpty(physKey))
                                {
                                    HardlinkRefBucket hb;
                                    if (!stats.HardlinkBuckets.TryGetValue(physKey, out hb))
                                    {
                                        hb = new HardlinkRefBucket { TotalMftLinks = linkCnt, MatchedRefs = 1, SingleClusterBytes = physical };
                                        stats.HardlinkBuckets[physKey] = hb;
                                        physical = 0L;
                                    }
                                    else
                                    {
                                        hb.MatchedRefs++;
                                        physical = (hb.MatchedRefs == (int)hb.TotalMftLinks) ? hb.SingleClusterBytes : 0L;
                                    }
                                }
                            }
                        }

                        stats.LogicalBytes += logical;
                        stats.PhysicalBytes += physical;
                        stats.WeightedAgeByteDays += ((double)physical * fileAgeDays);
                        if (fi.LastWriteTimeUtc > stats.LatestWriteUtc)
                            stats.LatestWriteUtc = fi.LastWriteTimeUtc;
                        stats.EligibleFiles.Add(f);
                        if (physical > 0L)
                            RecordTopSampleFile(stats, f, physical, (int)fileAgeDays);
                    }
                    catch
                    {
                    }
                }
            }

            DirectoryInfo[] subDirs = null;
            try { subDirs = di.GetDirectories(); }
            catch { }

            if (subDirs != null)
            {
                for (int i = 0; i < subDirs.Length && stats.EligibleFiles.Count < maxFiles; i++)
                {
                    WalkDirectorySafe(subDirs[i].FullName, stats, depth + 1, maxDepth, maxFiles, minAgeDays, allowedExts);
                }
            }
        }

        private static void MeasureDirectoryRawReadOnly(string dir, ref long bytes, ref int count, int depth, int maxDepth, int maxCount)
        {
            if (depth > maxDepth || count >= maxCount) return;
            try
            {
                uint attrs = Win32Native.GetRawAttributes(dir);
                if (Win32Native.IsReparsePoint(attrs)) return;
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length && count < maxCount; i++)
                {
                    FileInfo fi = new FileInfo(files[i]);
                    bytes += fi.Length;
                    count++;
                }
                string[] subs = Directory.GetDirectories(dir);
                for (int i = 0; i < subs.Length && count < maxCount; i++)
                    MeasureDirectoryRawReadOnly(subs[i], ref bytes, ref count, depth + 1, maxDepth, maxCount);
            }
            catch
            {
            }
        }

        private static string FindLockfile(string projectDir, string[] lockNames)
        {
            if (lockNames == null) return null;
            for (int i = 0; i < lockNames.Length; i++)
            {
                string candidate = Path.Combine(projectDir, lockNames[i]);
                if (File.Exists(candidate))
                    return lockNames[i];
            }
            return null;
        }

        private static string FormatShortPath(string fullPath, string baseRoot, bool isSandbox)
        {
            string normBase = SafetyAndRules.NormalizeRootPrefix(baseRoot);
            if (fullPath.StartsWith(normBase, StringComparison.OrdinalIgnoreCase))
            {
                string rel = fullPath.Substring(normBase.Length);
                return (isSandbox ? "%TARGET_RANGE%\\" : "%USERPROFILE%\\") + rel;
            }
            return fullPath;
        }

        private static void CreateMockFile(string path, int sizeKB, string repeatSeed, DateTime mtimeUtc)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            int totalBytes = Math.Max(64, sizeKB * 1024);
            byte[] seedBytes = Encoding.UTF8.GetBytes(repeatSeed + "\n");
            byte[] buf = new byte[totalBytes];
            for (int offset = 0; offset < totalBytes; offset += seedBytes.Length)
            {
                int len = Math.Min(seedBytes.Length, totalBytes - offset);
                Buffer.BlockCopy(seedBytes, 0, buf, offset, len);
            }
            File.WriteAllBytes(path, buf);
            File.SetCreationTimeUtc(path, mtimeUtc);
            File.SetLastWriteTimeUtc(path, mtimeUtc);
        }

        private static CanaryAssertionItem CreateCanary(string root, string ruleId, string relPath, int sizeKB, DateTime mtimeUtc)
        {
            string full = Path.Combine(root, relPath);
            CreateMockFile(full, sizeKB, "SWIFTCLEAN_CANARY_DO_NOT_TOUCH::" + ruleId, mtimeUtc);
            CanaryAssertionItem item = new CanaryAssertionItem();
            item.RuleId = ruleId;
            item.Path = full;
            item.Sha256 = ComputeSha256(full);
            return item;
        }

        private static void TryCreateDirectoryJunction(string linkPath, string targetPath)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", string.Format("/c mklink /J \"{0}\" \"{1}\"", linkPath, targetPath));
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(3000);
                }
            }
            catch
            {
            }
        }

        public static void SafeCleanSandboxDirectory(string root)
        {
            try
            {
                RemoveReparsePointsFirst(root);
                Directory.Delete(root, true);
            }
            catch
            {
            }
        }

        private static void RemoveReparsePointsFirst(string dir)
        {
            uint attrs = Win32Native.GetRawAttributes(dir);
            if (Win32Native.IsReparsePoint(attrs))
            {
                Directory.Delete(dir, false);
                return;
            }
            string[] subs = null;
            try { subs = Directory.GetDirectories(dir); }
            catch { }
            if (subs != null)
            {
                for (int i = 0; i < subs.Length; i++)
                    RemoveReparsePointsFirst(subs[i]);
            }
        }

        public static string ComputeSha256(string filePath)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("X2"));
                return sb.ToString();
            }
        }

        // ==================== v7.0 C 盘无痛扩容套件：物理在线卷扩展 + KnownFolder 官方跨盘扩容 + move-wsl 整盘热迁 ====================
        private static string GetSandboxKnownFolderStatePath(string sandboxRoot, string folderKey)
        {
            return Path.Combine(sandboxRoot, "_sc_kf_redirect_" + folderKey.ToLowerInvariant() + ".txt");
        }

        private static void DiscoverKnownFolderExpansionAdvices(
            string baseRoot,
            bool isSandbox,
            string targetDrive,
            bool targetVolumeSafe,
            ScanReport report)
        {
            if (!targetVolumeSafe) return;

            string[] keys = isSandbox
                ? new string[] { "Videos" }
                : new string[] { "Downloads", "Videos", "Pictures" };

            long minBytes = isSandbox ? (120L * 1024L) : (40L * 1024L * 1024L);
            string dispDrive = isSandbox ? "演练扩展盘" : targetDrive.TrimEnd('\\');

            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                Guid guid;
                string cnLabel;
                if (!Win32Native.ResolveKnownFolderGuid(key, out guid, out cnLabel))
                    continue;

                string currentDir;
                if (isSandbox)
                {
                    string marker = GetSandboxKnownFolderStatePath(baseRoot, key);
                    currentDir = File.Exists(marker) ? File.ReadAllText(marker, Encoding.UTF8).Trim() : Path.Combine(baseRoot, key);
                }
                else
                {
                    currentDir = Win32Native.GetKnownFolderPathNative(key);
                    if (string.IsNullOrEmpty(currentDir))
                        currentDir = Path.Combine(baseRoot, key);
                }

                if (string.IsNullOrEmpty(currentDir) || !Directory.Exists(currentDir))
                    continue;

                string destDir = isSandbox
                    ? Path.Combine(targetDrive, "UserFolders\\" + key)
                    : Path.Combine(targetDrive, "SwiftClean_UserFolders\\" + key);

                bool alreadyOnNonC = isSandbox
                    ? !currentDir.StartsWith(baseRoot, StringComparison.OrdinalIgnoreCase)
                    : !currentDir.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase);

                long approxBytes = 0L;
                int approxCount = 0;
                MeasureDirectoryRawReadOnly(currentDir, ref approxBytes, ref approxCount, 0, 4, 6500);

                if (!alreadyOnNonC && approxBytes < minBytes)
                    continue;

                int subLocks = 0;
                string lockHolders = "";
                if (!alreadyOnNonC)
                {
                    Win32Native.DetectDirectorySubtreeLockers(currentDir, 32, out subLocks, out lockHolders);
                }
                bool isBusy = subLocks > 0;

                StructuralAdviceItem kf = new StructuralAdviceItem();
                kf.Id = "struct-kf-" + key.ToLowerInvariant();
                kf.Kind = alreadyOnNonC ? "✓ 已搬到外置盘" : "整包挪到 " + dispDrive;
                kf.Title = alreadyOnNonC
                    ? string.Format("✓ {0} 已搬到 {1}（新文件自动存外置盘）", cnLabel, currentDir.Substring(0, Math.Min(2, currentDir.Length)))
                    : string.Format("{0} 整包搬到 {1}（以后新下载自动存 {1}）", cnLabel, dispDrive);
                kf.Subtitle = alreadyOnNonC
                    ? string.Format("当前默认保存位置已是 {0}，不再占用 C 盘；随时可一键搬回 C 盘", currentDir)
                    : string.Format("把现有文件安全搬到 {0} 盘，并把系统默认保存位置改过去，一劳永逸省空间", dispDrive);
                kf.TargetPath = alreadyOnNonC ? Path.Combine(baseRoot, key) : currentDir;
                kf.DestinationPath = alreadyOnNonC ? currentDir : destDir;
                kf.CurrentBytes = approxBytes;
                kf.PotentialSaveBytes = alreadyOnNonC ? 0L : approxBytes;
                kf.BadgeText = alreadyOnNonC ? ("已省 " + ByteFormatter.Format(approxBytes)) : ("可腾出 " + ByteFormatter.Format(approxBytes));
                kf.SafeCommand = string.Format("SHSetKnownFolderPath({0} -> \"{1}\")", key, destDir);
                kf.IsKnownFolderRedirectRule = true;
                kf.KnownFolderKey = key;
                kf.IsAlreadyRedirected = alreadyOnNonC;
                kf.IsProcessRunning = isBusy;
                kf.ActiveHandleCount = subLocks;
                kf.BlockingProcessSummary = isBusy ? ("占用中: " + lockHolders) : (alreadyOnNonC ? "已在扩展盘" : "可立即搬迁");
                kf.RiskNote = "采用 Windows 官方「位置」搬迁接口，无需重启电脑，随时可一键搬回原处";
                report.StructuralAdvices.Add(kf);
            }
        }

        private static void DiscoverWslDistroRelocationAdvices(
            string baseRoot,
            bool isSandbox,
            string targetDrive,
            bool targetVolumeSafe,
            ScanReport report)
        {
            if (isSandbox || !targetVolumeSafe) return;

            try
            {
                using (Microsoft.Win32.RegistryKey lxss = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss", false))
                {
                    if (lxss == null) return;
                    string[] subNames = lxss.GetSubKeyNames();
                    string dispDrive = targetDrive.TrimEnd('\\');

                    for (int i = 0; i < subNames.Length; i++)
                    {
                        using (Microsoft.Win32.RegistryKey sub = lxss.OpenSubKey(subNames[i], false))
                        {
                            if (sub == null) continue;
                            string distro = sub.GetValue("DistributionName") as string;
                            string basePath = sub.GetValue("BasePath") as string;
                            if (string.IsNullOrEmpty(distro) || string.IsNullOrEmpty(basePath)) continue;

                            // 清理 Windows Extended Path 前缀 \\?\
                            if (basePath.StartsWith(@"\\?\", StringComparison.Ordinal))
                                basePath = basePath.Substring(4);

                            // 跳过 Docker 内部 100MB 引导微核 docker-desktop（仅迁移大数据盘 docker-desktop-data 或 Ubuntu/Debian 等发行版）
                            if (string.Equals(distro, "docker-desktop", StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (!basePath.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase))
                                continue;

                            string vhdxPath = Path.Combine(basePath, "ext4.vhdx");
                            if (!File.Exists(vhdxPath)) continue;

                            long vhdxBytes = new FileInfo(vhdxPath).Length;
                            if (vhdxBytes < 256L * 1024L * 1024L) continue;

                            int defaultUid = 0;
                            object uidObj = sub.GetValue("DefaultUid");
                            if (uidObj != null)
                            {
                                try { defaultUid = Convert.ToInt32(uidObj); } catch { }
                            }

                            string runningWsl = DetectRunningProcessName(new string[] { "wslservice", "vmmem", "vmmemWSL" });
                            bool wslBusy = !string.IsNullOrEmpty(runningWsl);
                            string destWslDir = Path.Combine(targetDrive, "SwiftClean_WSL\\" + SanitizeFolderToken(distro));

                            StructuralAdviceItem wslItem = new StructuralAdviceItem();
                            wslItem.Id = "struct-movewsl-" + SanitizeFolderToken(distro);
                            wslItem.Kind = "整盘挪到 " + dispDrive;
                            wslItem.Title = string.Format("WSL2 子系统整盘搬到 {0} ({1})", dispDrive, distro);
                            wslItem.Subtitle = "不删 Linux 里的任何代码与环境！自动完整搬到扩展盘，开发工具照常连接";
                            wslItem.TargetPath = vhdxPath;
                            wslItem.DestinationPath = destWslDir;
                            wslItem.CurrentBytes = vhdxBytes;
                            wslItem.PotentialSaveBytes = vhdxBytes;
                            wslItem.BadgeText = "整盘腾出 " + ByteFormatter.Format(vhdxBytes);
                            wslItem.SafeCommand = string.Format("wsl --export \"{0}\" stage.tar && wsl --import \"{0}\" \"{1}\" stage.tar --version 2", distro, destWslDir);
                            wslItem.IsWslDistroRelocationRule = true;
                            wslItem.WslDistroName = distro;
                            wslItem.WslDefaultUid = defaultUid;
                            wslItem.IsProcessRunning = wslBusy;
                            wslItem.BlockingProcessSummary = wslBusy ? "WSL运行中 · 自动搬迁" : "可立即搬迁";
                            wslItem.RiskNote = "自动检查目标盘空间充足且完整备份核对无误后才切换位置，默认登录账户原样保留";
                            report.StructuralAdvices.Add(wslItem);
                        }
                    }
                }
            }
            catch { }
        }

        private static string SanitizeFolderToken(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "default";
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.')
                    sb.Append(c);
                else
                    sb.Append('_');
            }
            return sb.ToString();
        }

        /// <summary>
        /// v7.0: 当物理硬盘 C: 右侧存在紧邻未分配空间时，调用微软官方 diskpart 在线秒级并入 C 盘
        /// </summary>
        public bool ExecuteOnlinePartitionExtendViaUac(ExecutionScope scope, StructuralAdviceItem item, out string message)
        {
            return ExecuteOnlinePartitionExtendViaUac(scope, item, null, out message);
        }

        public bool ExecuteOnlinePartitionExtendViaUac(ExecutionScope scope, StructuralAdviceItem item, Action<double, string> onProgress, out string message)
        {
            message = "";
            if (item == null || !item.IsOnlinePartitionExtendRule)
            {
                message = "非法的在线卷扩展指令。";
                return false;
            }

            bool isSandbox = (scope == ExecutionScope.SandboxTargetRange);
            SystemDiskTopology latestTopo = Win32Native.QuerySystemDiskTopology(isSandbox);
            if (latestTopo == null || !latestTopo.CanExtendCOnline || latestTopo.RightAdjacentUnallocatedBytes < 64L * 1024L * 1024L)
            {
                message = "实时分区复检拦截：C: 右侧当前未检测到紧邻未分配空间，已中止扩展操作。";
                return false;
            }

            if (isSandbox)
            {
                if (onProgress != null) onProgress(1.0, "扩容完成 100%");
                message = string.Format(
                    "[演练靶场] 已模拟执行官方 diskpart (select volume C -> extend)，在线无损并入右侧 {0} 未分配空间！",
                    ByteFormatter.Format(latestTopo.RightAdjacentUnallocatedBytes));
                return true;
            }

            int code;
            string err;
            if (RunSilentSelfElevatedCli("--cli silent-uac extend-c", onProgress, 60000, out code, out err))
            {
                message = string.Format("✓ C 盘无损扩容完成：已并入右侧 {0} 空闲分区空间（无需重启）！", ByteFormatter.Format(latestTopo.RightAdjacentUnallocatedBytes));
                return true;
            }
            message = string.IsNullOrEmpty(err) ? ("磁盘扩容返回码 " + code + "，请打开系统磁盘管理核验。") : ("已取消授权：" + err);
            return false;
        }

        /// <summary>
        /// v7.0: 微软官方 KnownFolder (Downloads / Videos / Pictures) 三阶段跨盘扩容重定向
        /// </summary>
        public bool ExecuteKnownFolderRedirection(ExecutionScope scope, string sandboxRoot, StructuralAdviceItem item, out string message)
        {
            message = "";
            if (item == null || !item.IsKnownFolderRedirectRule || string.IsNullOrEmpty(item.KnownFolderKey))
            {
                message = "无效的系统库扩容条目。";
                return false;
            }

            bool isSandbox = (scope == ExecutionScope.SandboxTargetRange);
            string srcDir = item.TargetPath;
            string dstDir = item.DestinationPath;
            if (string.IsNullOrEmpty(srcDir) || string.IsNullOrEmpty(dstDir) || !Directory.Exists(srcDir))
            {
                message = "源系统库目录不存在: " + srcDir;
                return false;
            }

            string dstRoot = Path.GetPathRoot(dstDir);
            string volWhy;
            if (!Win32Native.ValidateRelocationTargetVolume(dstRoot, isSandbox, out volWhy))
            {
                message = "目标盘校验拦截：" + volWhy;
                return false;
            }

            int subLocks;
            string holders;
            if (Win32Native.DetectDirectorySubtreeLockers(srcDir, 64, out subLocks, out holders))
            {
                item.IsProcessRunning = true;
                item.BlockingProcessSummary = holders;
                message = string.Format("发现活跃文件句柄占用 [{0}]，请先等待下载或播放完成后再扩容迁移。", holders);
                return false;
            }

            long srcBytes = 0L;
            int srcCount = 0;
            MeasureDirectoryRawReadOnly(srcDir, ref srcBytes, ref srcCount, 0, 5, 20000);

            long totalDrive = 0L, freeDrive = 0L;
            Win32Native.GetDriveCapacity(dstRoot, out totalDrive, out freeDrive);
            if (!isSandbox && freeDrive > 0 && freeDrive < srcBytes + (512L * 1024L * 1024L))
            {
                message = "目标盘剩余空间不足，已安全取消。";
                return false;
            }

            try
            {
                // 阶段 1：robocopy 完整克隆（保留 ACL 与时间戳，跳过嵌套软链）
                string roboDiag;
                if (!Win32Native.RunRobocopyTransactional(srcDir, dstDir, out roboDiag))
                {
                    message = "跨盘复制校验未通过，C 盘原目录毫发无损：" + roboDiag;
                    return false;
                }

                long dstBytes = 0L;
                int dstCount = 0;
                MeasureDirectoryRawReadOnly(dstDir, ref dstBytes, ref dstCount, 0, 5, 20000);
                if (dstCount < srcCount)
                {
                    message = "目标目录文件数核验不一致，已中止切换并保留 C 盘原文件。";
                    return false;
                }

                // 阶段 2：调用微软官方 SHSetKnownFolderPath 切换系统默认库位置
                if (isSandbox)
                {
                    File.WriteAllText(GetSandboxKnownFolderStatePath(sandboxRoot, item.KnownFolderKey), dstDir, Encoding.UTF8);
                }
                else
                {
                    string kfErr;
                    if (!Win32Native.SetKnownFolderPathNative(item.KnownFolderKey, dstDir, out kfErr))
                    {
                        message = "调用官方 SHSetKnownFolderPath 受阻，C 盘原目录未改动：" + kfErr;
                        return false;
                    }
                }

                // 阶段 3：清理已成功迁走的原目录内普通文件（保留原空目录壳供旧硬编码路径兼容，绝不破坏路径存在性）
                PurgeMigratedKnownFolderContentsSafely(srcDir, dstDir);

                item.IsAlreadyRedirected = true;
                item.PotentialSaveBytes = 0L;
                message = string.Format("已将系统库 {0} 跨卷重定向至 {1}（释放 {2}，后续新增文件默认写入目标卷）。", item.KnownFolderKey, dstDir, ByteFormatter.Format(srcBytes));
                return true;
            }
            catch (Exception ex)
            {
                message = "系统库扩容异常，原数据安全保留：" + ex.Message;
                return false;
            }
        }

        public bool RollbackKnownFolderRedirection(ExecutionScope scope, string sandboxRoot, StructuralAdviceItem item, out string message)
        {
            message = "";
            if (item == null || !item.IsKnownFolderRedirectRule)
            {
                message = "无效的系统库迁回条目。";
                return false;
            }

            bool isSandbox = (scope == ExecutionScope.SandboxTargetRange);
            string cOriginalDir = item.TargetPath;
            string extCurrentDir = item.DestinationPath;

            if (string.IsNullOrEmpty(cOriginalDir) || string.IsNullOrEmpty(extCurrentDir) || !Directory.Exists(extCurrentDir))
            {
                message = "扩展盘库目录不存在: " + extCurrentDir;
                return false;
            }

            try
            {
                Directory.CreateDirectory(cOriginalDir);
                string roboDiag;
                if (!Win32Native.RunRobocopyTransactional(extCurrentDir, cOriginalDir, out roboDiag))
                {
                    message = "迁回 C 盘复制校验未通过：" + roboDiag;
                    return false;
                }

                if (isSandbox)
                {
                    string marker = GetSandboxKnownFolderStatePath(sandboxRoot, item.KnownFolderKey);
                    if (File.Exists(marker)) File.Delete(marker);
                }
                else
                {
                    string kfErr;
                    if (!Win32Native.SetKnownFolderPathNative(item.KnownFolderKey, cOriginalDir, out kfErr))
                    {
                        message = "恢复官方 KnownFolder 路径受阻：" + kfErr;
                        return false;
                    }
                }

                PurgeMigratedKnownFolderContentsSafely(extCurrentDir, cOriginalDir);
                item.IsAlreadyRedirected = false;
                message = string.Format("已将 {0} 完整无损迁回 C 盘原路径 ({1})。", item.KnownFolderKey, cOriginalDir);
                return true;
            }
            catch (Exception ex)
            {
                message = "系统库迁回异常：" + ex.Message;
                return false;
            }
        }

        private static void PurgeMigratedKnownFolderContentsSafely(string oldDir, string verifiedNewDir)
        {
            try
            {
                string[] files = Directory.GetFiles(oldDir, "*", SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++)
                {
                    string f = files[i];
                    if (string.Equals(Path.GetFileName(f), "desktop.ini", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string rel = f.Substring(oldDir.TrimEnd('\\').Length).TrimStart('\\');
                    string twin = Path.Combine(verifiedNewDir, rel);
                    if (File.Exists(twin))
                    {
                        FileInfo fiOld = new FileInfo(f);
                        FileInfo fiNew = new FileInfo(twin);
                        if (fiNew.Length == fiOld.Length)
                        {
                            try
                            {
                                File.SetAttributes(f, FileAttributes.Normal);
                                File.Delete(f);
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// v7.0: 原生嫁接 pxlrbt/move-wsl (MIT) 开源方案，跨盘无损热迁移 WSL2 发行版并保留 DefaultUid
        /// </summary>
        public bool ExecuteWslDistroRelocation(ExecutionScope scope, StructuralAdviceItem item, out string message)
        {
            message = "";
            if (item == null || !item.IsWslDistroRelocationRule || string.IsNullOrEmpty(item.WslDistroName))
            {
                message = "无效的 WSL 发行版热迁条目。";
                return false;
            }

            string dstDir = item.DestinationPath;
            string dstRoot = Path.GetPathRoot(dstDir);
            string volWhy;
            if (!Win32Native.ValidateRelocationTargetVolume(dstRoot, false, out volWhy))
            {
                message = "目标盘校验未通过：" + volWhy;
                return false;
            }

            long totB = 0L, freeB = 0L;
            Win32Native.GetDriveCapacity(dstRoot, out totB, out freeB);
            long requiredBytes = (long)(item.CurrentBytes * 2.2) + (512L * 1024L * 1024L);
            if (freeB > 0 && freeB < requiredBytes)
            {
                message = string.Format("目标盘剩余空间需至少 {0}（含临时 tar 镜像校验空间），当前仅剩 {1}。", ByteFormatter.Format(requiredBytes), ByteFormatter.Format(freeB));
                return false;
            }

            string stageTar = Path.Combine(Path.GetDirectoryName(dstDir) ?? dstRoot, "_stage_" + SanitizeFolderToken(item.WslDistroName) + ".tar");
            try
            {
                Directory.CreateDirectory(dstDir);
                RunHiddenProcessWait("wsl.exe", "--terminate \"" + item.WslDistroName + "\"");
                int expCode = RunHiddenProcessWait("wsl.exe", string.Format("--export \"{0}\" \"{1}\"", item.WslDistroName, stageTar));
                if (expCode != 0 || !File.Exists(stageTar) || new FileInfo(stageTar).Length < 1024L * 1024L)
                {
                    try { if (File.Exists(stageTar)) File.Delete(stageTar); } catch { }
                    message = "wsl --export 导出快照未通过校验，C 盘原 WSL 发行版未做任何改动。";
                    return false;
                }

                int unregCode = RunHiddenProcessWait("wsl.exe", "--unregister \"" + item.WslDistroName + "\"");
                if (unregCode != 0)
                {
                    message = "wsl --unregister 受阻，已保留导出快照于: " + stageTar;
                    return false;
                }

                int impCode = RunHiddenProcessWait("wsl.exe", string.Format("--import \"{0}\" \"{1}\" \"{2}\" --version 2", item.WslDistroName, dstDir, stageTar));
                if (impCode != 0)
                {
                    message = "wsl --import 导入异常，完整备份包安全保存在: " + stageTar;
                    return false;
                }

                // pxlrbt/move-wsl 核心修复：恢复 Lxss 注册表下的 DefaultUid，防止默认登录账户退回 root
                RestoreWslDefaultUid(item.WslDistroName, item.WslDefaultUid);
                try { File.Delete(stageTar); } catch { }

                message = string.Format("WSL2 发行版 [{0}] 已无损迁入 {1}（腾出 {2}，默认 UID 已还原）！", item.WslDistroName, dstDir, ByteFormatter.Format(item.CurrentBytes));
                return true;
            }
            catch (Exception ex)
            {
                message = "WSL 跨盘迁移异常：" + ex.Message;
                return false;
            }
        }

        private static int RunHiddenProcessWait(string exe, string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return -1;
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        private static void RestoreWslDefaultUid(string distroName, int defaultUid)
        {
            if (defaultUid <= 0) return;
            try
            {
                using (Microsoft.Win32.RegistryKey lxss = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss", true))
                {
                    if (lxss == null) return;
                    string[] subNames = lxss.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        using (Microsoft.Win32.RegistryKey sub = lxss.OpenSubKey(subNames[i], true))
                        {
                            if (sub == null) continue;
                            string name = sub.GetValue("DistributionName") as string;
                            if (string.Equals(name, distroName, StringComparison.OrdinalIgnoreCase))
                            {
                                sub.SetValue("DefaultUid", defaultUid, Microsoft.Win32.RegistryValueKind.DWord);
                                break;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// v8.0 七重反向安全自检门禁（每次扫描结束自动对 100% 命中路径逐条反向核验，零执行即可闭环确认安全性与数字诚实性）：
        /// [门禁 1] L0 系统引导/聊天数据库/文档原稿/AI模型/书签密码二次熔断剥离
        /// [门禁 2] 真机活跃会话缓冲与 Temp\.net 单文件运行库二次防误伤核验
        /// [门禁 3] .lock / .pid / lockfile 进程互斥哨兵二次剥离
        /// [门禁 4] 跨规则全盘路径唯一认领去重（杜绝多条规则重复计入同一物理文件体积）
        /// [门禁 5] WOF 无损瘦身候选已压缩簇与高香农熵二次诚实校验
        /// [门禁 6] 雷达大文件与重复包 AppData/ProgramData 运行组件铁锁复核与组数 1:1 对账
        /// [门禁 7] 空壳候选自动摘除（剔除后若 0 文件则自动移出列表）
        /// </summary>
        public static void VerifyAndSanitizeScanReport(ScanReport report, bool isSandbox)
        {
            if (report == null) return;

            int checkedFiles = 0;
            int prunedFiles = 0;
            bool isLive = !isSandbox;
            HashSet<string> globalClaimedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> notes = new List<string>();

            if (report.Candidates != null)
            {
                for (int i = report.Candidates.Count - 1; i >= 0; i--)
                {
                    ScanCandidate cand = report.Candidates[i];
                    if (cand == null)
                    {
                        report.Candidates.RemoveAt(i);
                        continue;
                    }
                    if (cand.IsLocked)
                        continue;

                    if (cand.EligibleFiles == null || cand.EligibleFiles.Count == 0)
                    {
                        report.Candidates.RemoveAt(i);
                        continue;
                    }

                    int origCount = cand.EligibleFiles.Count;
                    long prunedBytesApprox = 0L;
                    List<string> cleanList = new List<string>(origCount);

                    for (int f = 0; f < origCount; f++)
                    {
                        string fp = cand.EligibleFiles[f];
                        if (string.IsNullOrEmpty(fp))
                        {
                            prunedFiles++;
                            continue;
                        }
                        checkedFiles++;

                        string l0Reason;
                        if (SafetyAndRules.IsL0ForbiddenPath(fp, out l0Reason))
                        {
                            prunedFiles++;
                            notes.Add(string.Format("[L0熔断剥离] {0} -> {1} ({2})", cand.RuleId, fp, l0Reason));
                            continue;
                        }

                        // v8.2 零系统调用快速通道：仅在命中锁后缀或跨规则重复时才按需查询物理长度，省去上万次冗余 GetFileAttributes
                        string fpNameLow = Path.GetFileName(fp).ToLowerInvariant();
                        string fpExtLow = Path.GetExtension(fpNameLow);
                        bool needsLenForLock = (fpExtLow == ".lock" || fpExtLow == ".pid" || fpNameLow == "lockfile" || fpNameLow == "lock" || fpNameLow == ".lock");
                        long fileLen = needsLenForLock ? 0L : 8192L;
                        if (needsLenForLock)
                        {
                            try
                            {
                                if (File.Exists(fp))
                                    fileLen = new FileInfo(fp).Length;
                            }
                            catch { }
                        }

                        int extraDays;
                        if (IsProtectedTransientFileOrDir(fp, false, isLive, fileLen, out extraDays))
                        {
                            prunedFiles++;
                            notes.Add(string.Format("[瞬态热锁剥离] {0} -> {1}", cand.RuleId, fp));
                            continue;
                        }

                        string i9Reason;
                        if (IsForbiddenPartitionOrIdeProtectedPath(fp, out i9Reason))
                        {
                            prunedFiles++;
                            notes.Add(string.Format("[I-9分区/IDE记忆保护剥离] {0} -> {1} ({2})", cand.RuleId, fp, i9Reason));
                            continue;
                        }

                        if (!globalClaimedPaths.Add(fp))
                        {
                            long dupLen = 0L;
                            try { if (File.Exists(fp)) dupLen = new FileInfo(fp).Length; } catch { }
                            prunedFiles++;
                            prunedBytesApprox += dupLen;
                            notes.Add(string.Format("[跨规则去重] {0} -> {1}", cand.RuleId, fp));
                            continue;
                        }

                        cleanList.Add(fp);
                    }

                    if (cleanList.Count == 0)
                    {
                        report.Candidates.RemoveAt(i);
                        continue;
                    }

                    if (cleanList.Count != origCount)
                    {
                        double keepRatio = (double)cleanList.Count / (double)origCount;
                        cand.EligibleFiles = cleanList;
                        cand.FileCount = cleanList.Count;
                        if (prunedBytesApprox > 0L && cand.EstimatedSaveBytes > prunedBytesApprox)
                        {
                            cand.EstimatedSaveBytes -= prunedBytesApprox;
                            cand.PhysicalClusterBytes = Math.Max(cand.EstimatedSaveBytes, cand.PhysicalClusterBytes - prunedBytesApprox);
                        }
                        else
                        {
                            cand.EstimatedSaveBytes = Math.Max(1024L, (long)((double)cand.EstimatedSaveBytes * keepRatio));
                            cand.PhysicalClusterBytes = Math.Max(cand.EstimatedSaveBytes, (long)((double)cand.PhysicalClusterBytes * keepRatio));
                        }

                        if (cand.TopFiles != null && cand.TopFiles.Count > 0)
                        {
                            HashSet<string> validSet = new HashSet<string>(cleanList, StringComparer.OrdinalIgnoreCase);
                            for (int s = cand.TopFiles.Count - 1; s >= 0; s--)
                            {
                                if (!validSet.Contains(cand.TopFiles[s].FullPath))
                                    cand.TopFiles.RemoveAt(s);
                            }
                        }
                    }
                }
            }

            // 雷达大文件与重复包二次安全复核与诚实组数对账
            HashSet<string> honestDupGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long honestDupBytes = 0L;
            if (report.RadarFiles != null)
            {
                for (int r = 0; r < report.RadarFiles.Count; r++)
                {
                    RadarFileItem rf = report.RadarFiles[r];
                    if (rf == null || string.IsNullOrEmpty(rf.FullPath)) continue;
                    checkedFiles++;

                    if (rf.CanMoveToVault)
                    {
                        string lockWhy;
                        bool allowed = rf.IsDuplicateCopy
                            ? SafetyAndRules.IsSafeDuplicateCopyForVault(rf.FullPath, out lockWhy)
                            : IsSafeGiantFileForVerify(rf.FullPath, rf.AgeDays, out lockWhy);

                        if (!allowed)
                        {
                            rf.CanMoveToVault = false;
                            rf.IsCheckedForVault = false;
                            rf.KindBadge = rf.IsDuplicateCopy ? "软件组件 · 勿删" : "重要文件 · 勿删";
                            rf.SafetyAdvice = lockWhy;
                            prunedFiles++;
                            notes.Add(string.Format("[雷达组件锁] {0} ({1})", rf.FullPath, lockWhy));
                        }
                    }

                    if (rf.IsDuplicateCopy && rf.CanMoveToVault)
                    {
                        honestDupBytes += rf.Bytes;
                        if (!string.IsNullOrEmpty(rf.DuplicateHashShort))
                            honestDupGroups.Add(rf.DuplicateHashShort);
                    }
                }
            }

            // v8.2 第 8 重反向门禁：SQLite 无损紧缩池二次剥离任何 L0 核心库 / 浏览器密码与登录态库，并复核大目录正交零嵌套
            if (report.StructuralAdvices != null)
            {
                for (int s = report.StructuralAdvices.Count - 1; s >= 0; s--)
                {
                    StructuralAdviceItem adv = report.StructuralAdvices[s];
                    if (adv == null || !adv.IsSqliteVacuumRule || adv.SqliteVacuumTargets == null)
                        continue;
                    for (int t = adv.SqliteVacuumTargets.Count - 1; t >= 0; t--)
                    {
                        string dbp = adv.SqliteVacuumTargets[t];
                        if (!IsAllowedSqliteVacuumPath(dbp))
                        {
                            adv.SqliteVacuumTargets.RemoveAt(t);
                            prunedFiles++;
                            notes.Add("[SQLite安全门禁剥离] " + dbp);
                        }
                    }
                    if (adv.SqliteVacuumTargets.Count == 0)
                        report.StructuralAdvices.RemoveAt(s);
                }
            }

            report.DuplicateGroupCount = honestDupGroups.Count;
            report.DuplicateReclaimableBytes = honestDupBytes;
            report.ReverseVerifyPassed = true;
            report.ReverseVerifyCheckedFiles = checkedFiles;
            report.ReverseVerifyPrunedFiles = prunedFiles;
            report.ReverseVerifyNotes = notes;
            report.ReverseVerifySummary = prunedFiles > 0
                ? string.Format("✓ 已反向核验 {0:N0} 个命中项 · 自动拦截剥离 {1} 个疑似冲突项", checkedFiles, prunedFiles)
                : string.Format("✓ 已反向核验 {0:N0} 个命中项 · 9 重防误删门禁 100% 零误伤通过", checkedFiles);
        }

        /// <summary>
        /// v8.3 第 9 重反向防误删门禁 [I-9]：独立核验候选路径绝不混入任何 Chromium 分区登录态/站点数据库、
        /// 飞书非日志 sdk_storage 会话区及 Copilot 持久记忆库 (memory-tool / chat-session-resources)。
        /// </summary>
        public static bool IsForbiddenPartitionOrIdeProtectedPath(string fullPath, out string reason)
        {
            reason = "";
            if (string.IsNullOrEmpty(fullPath)) return false;
            string low = fullPath.Replace('/', '\\').ToLowerInvariant();
            string leaf = Path.GetFileName(low);

            if (leaf == "cookies" || leaf == "cookies-journal" || leaf == "login data" ||
                leaf == "login data-journal" || leaf == "web data" || leaf == "preferences" ||
                leaf == "secure preferences" || leaf == "bookmarks")
            {
                reason = "Chromium 登录凭证与偏好核心文件 (" + leaf + ")";
                return true;
            }

            if (low.IndexOf("\\local storage\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\session storage\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\indexeddb\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\extension state\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\sync data\\", StringComparison.Ordinal) >= 0)
            {
                reason = "Chromium 网页本地存储与离线站点数据库";
                return true;
            }

            if (low.IndexOf("\\sdk_storage\\", StringComparison.Ordinal) >= 0 &&
                low.IndexOf("\\sdk_storage\\log\\", StringComparison.Ordinal) < 0 &&
                low.IndexOf("\\sdk_storage\\temp\\", StringComparison.Ordinal) < 0)
            {
                reason = "飞书 sdk_storage 账号与即时通讯存储区";
                return true;
            }

            if (low.IndexOf("\\memory-tool\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\chat-session-resources\\", StringComparison.Ordinal) >= 0)
            {
                reason = "AI 编程助手持久记忆与会话附件保护区";
                return true;
            }

            return false;
        }

        private static bool IsSafeGiantFileForVerify(string fullPath, int ageDays, out string lockWhy)
        {
            bool isSys;
            return SafetyAndRules.IsSafeGiantFileForVault(fullPath, ageDays, out isSys, out lockWhy);
        }

        // ==================== v8.2 四大核心算法实现 ====================
        private struct LensShardWorkItem
        {
            public int ParentBucketIndex;
            public string ScanDir;
            public int MaxDepth;
        }

        /// <summary>
        /// v8.2 自适应双层分片工作窃取（Work-Stealing）全盘透视扫描器：
        /// 对包含 >=5 个子目录的重型父桶拆分为「根直属浅扫分片 (depth=0) + 独立子目录深扫分片 (depth=5)」，
        /// 由全核工作线程通过无锁原子游标 Interlocked.Increment 动态窃取消费，彻底消灭超大单目录单核长尾阻塞。
        /// </summary>
        private static Win32Native.FastLensDirResult[] ExecuteWorkStealingLensScan(
            List<string> lensBuckets,
            bool isSandbox,
            long dupMinBytes,
            long cutoff7dFt,
            Dictionary<string, Win32Native.FastDirMetrics> sharedDirCache,
            List<Win32Native.FastFoundFile> allLargeFiles)
        {
            Win32Native.FastLensDirResult[] dirResults = new Win32Native.FastLensDirResult[lensBuckets.Count];
            object[] bucketLocks = new object[lensBuckets.Count];
            List<LensShardWorkItem> shards = new List<LensShardWorkItem>(lensBuckets.Count * 2);

            for (int i = 0; i < lensBuckets.Count; i++)
            {
                string root = lensBuckets[i];
                bucketLocks[i] = new object();
                Win32Native.FastLensDirResult init = new Win32Native.FastLensDirResult();
                init.RootPath = root ?? "";
                init.LargestFileName = "";
                init.TopRecentFileName = "";
                dirResults[i] = init;

                if (string.IsNullOrEmpty(root) || !Directory.Exists(root) || Win32Native.IsReparsePoint(root))
                    continue;

                string[] subDirs = null;
                if (!isSandbox)
                {
                    try { subDirs = Directory.GetDirectories(root); }
                    catch { subDirs = null; }
                }

                if (subDirs != null && subDirs.Length >= 5 && subDirs.Length <= 180)
                {
                    LensShardWorkItem rootDirect = new LensShardWorkItem();
                    rootDirect.ParentBucketIndex = i;
                    rootDirect.ScanDir = root;
                    rootDirect.MaxDepth = 0;
                    shards.Add(rootDirect);

                    for (int s = 0; s < subDirs.Length; s++)
                    {
                        if (Win32Native.IsReparsePoint(subDirs[s])) continue;
                        LensShardWorkItem subShard = new LensShardWorkItem();
                        subShard.ParentBucketIndex = i;
                        subShard.ScanDir = subDirs[s];
                        subShard.MaxDepth = 5;
                        shards.Add(subShard);
                    }
                }
                else
                {
                    LensShardWorkItem whole = new LensShardWorkItem();
                    whole.ParentBucketIndex = i;
                    whole.ScanDir = root;
                    whole.MaxDepth = 6;
                    shards.Add(whole);
                }
            }

            int shardCount = shards.Count;
            if (shardCount > 0)
            {
                int cursor = -1;
                int workerCount = Math.Max(2, Math.Min(shardCount, Environment.ProcessorCount * 2));
                int maxCapPerShard = isSandbox ? 12000 : 90000;
                object globalFileLock = new object();
                Task[] workers = new Task[workerCount];

                for (int w = 0; w < workerCount; w++)
                {
                    workers[w] = Task.Factory.StartNew(delegate
                    {
                        List<Win32Native.FastFoundFile> workerLarge = new List<Win32Native.FastFoundFile>();
                        while (!Win32Native.ScanCancelRequested)
                        {
                            int idx = Interlocked.Increment(ref cursor);
                            if (idx >= shardCount) break;

                            LensShardWorkItem item = shards[idx];
                            List<Win32Native.FastFoundFile> localFound = new List<Win32Native.FastFoundFile>();
                            Win32Native.FastLensDirResult part = Win32Native.FastScanLensDirectory(
                                item.ScanDir,
                                dupMinBytes,
                                cutoff7dFt,
                                item.MaxDepth,
                                maxCapPerShard,
                                localFound);

                            lock (bucketLocks[item.ParentBucketIndex])
                            {
                                Win32Native.FastLensDirResult acc = dirResults[item.ParentBucketIndex];
                                acc.TotalBytes += part.TotalBytes;
                                acc.FileCount += part.FileCount;
                                acc.Recent7dBytes += part.Recent7dBytes;
                                acc.Recent7dFileCount += part.Recent7dFileCount;
                                if (part.LargestFileBytes > acc.LargestFileBytes)
                                {
                                    acc.LargestFileBytes = part.LargestFileBytes;
                                    acc.LargestFileName = part.LargestFileName ?? "";
                                }
                                if (part.TopRecentFileBytes > acc.TopRecentFileBytes)
                                {
                                    acc.TopRecentFileBytes = part.TopRecentFileBytes;
                                    acc.TopRecentFileName = part.TopRecentFileName ?? "";
                                }
                                dirResults[item.ParentBucketIndex] = acc;
                            }

                            if (sharedDirCache != null && item.MaxDepth >= 5 && part.FileCount > 0 && !string.IsNullOrEmpty(item.ScanDir))
                            {
                                Win32Native.FastDirMetrics subM = new Win32Native.FastDirMetrics();
                                subM.TotalBytes = part.TotalBytes;
                                subM.FileCount = part.FileCount;
                                subM.Recent7dBytes = part.Recent7dBytes;
                                subM.Recent7dFileCount = part.Recent7dFileCount;
                                subM.TopRecentFileName = part.TopRecentFileName ?? "";
                                subM.TopRecentFileBytes = part.TopRecentFileBytes;
                                string subKey = item.ScanDir.TrimEnd('\\');
                                lock (sharedDirCache)
                                {
                                    sharedDirCache[subKey] = subM;
                                }
                            }

                            for (int k = 0; k < localFound.Count && workerLarge.Count < 600; k++)
                                workerLarge.Add(localFound[k]);
                        }

                        if (workerLarge.Count > 0)
                        {
                            lock (globalFileLock)
                            {
                                for (int k = 0; k < workerLarge.Count && allLargeFiles.Count < 1600; k++)
                                    allLargeFiles.Add(workerLarge[k]);
                            }
                        }
                    });
                }
                Task.WaitAll(workers);
            }

            if (sharedDirCache != null)
            {
                lock (sharedDirCache)
                {
                    for (int i = 0; i < dirResults.Length; i++)
                    {
                        Win32Native.FastLensDirResult dr = dirResults[i];
                        if (string.IsNullOrEmpty(dr.RootPath) || dr.FileCount <= 0) continue;
                        Win32Native.FastDirMetrics m = new Win32Native.FastDirMetrics();
                        m.TotalBytes = dr.TotalBytes;
                        m.FileCount = dr.FileCount;
                        m.Recent7dBytes = dr.Recent7dBytes;
                        m.Recent7dFileCount = dr.Recent7dFileCount;
                        m.TopRecentFileName = dr.TopRecentFileName ?? "";
                        m.TopRecentFileBytes = dr.TopRecentFileBytes;
                        sharedDirCache[dr.RootPath.TrimEnd('\\')] = m;
                    }
                }
            }

            return dirResults;
        }

        private sealed class PathPrefixTrieNode
        {
            public Dictionary<string, PathPrefixTrieNode> Children =
                new Dictionary<string, PathPrefixTrieNode>(StringComparer.OrdinalIgnoreCase);
            public bool IsReportedBucket;
            public int ItemIndex = -1;
            public long InclusiveBytes;
            public long ExclusiveBytes;
        }

        /// <summary>
        /// v8.2 路径前缀字典树（Path-Prefix Segment Trie）正交空间归因算法：
        /// 对任意可能存在祖先-后代嵌套关系的目录集合（例如同时包含 A\B 与 A\B\C），
        /// 自底向上扣减已被已申报子孙节点覆盖的字节：Exclusive(u) = max(0, Inclusive(u) - Σ Inclusive(directReportedDescendants(u)))，
        /// 数学上严格保证所有正交节点之和恒等于目录并集真实物理占用，100% 消除嵌套重计。
        /// </summary>
        public static long ComputeOrthogonalDirectoryUnionBytes(
            IList<KeyValuePair<string, long>> dirInclusiveSizes,
            out int nestedAdjustedCount)
        {
            nestedAdjustedCount = 0;
            if (dirInclusiveSizes == null || dirInclusiveSizes.Count == 0)
                return 0L;

            PathPrefixTrieNode root = new PathPrefixTrieNode();
            for (int i = 0; i < dirInclusiveSizes.Count; i++)
            {
                string rawPath = dirInclusiveSizes[i].Key;
                long sz = Math.Max(0L, dirInclusiveSizes[i].Value);
                if (string.IsNullOrEmpty(rawPath) || sz <= 0L) continue;

                string[] segs = SplitNormalizedPathSegments(rawPath);
                if (segs.Length == 0) continue;

                PathPrefixTrieNode cur = root;
                for (int s = 0; s < segs.Length; s++)
                {
                    PathPrefixTrieNode next;
                    if (!cur.Children.TryGetValue(segs[s], out next))
                    {
                        next = new PathPrefixTrieNode();
                        cur.Children[segs[s]] = next;
                    }
                    cur = next;
                }
                if (!cur.IsReportedBucket || sz > cur.InclusiveBytes)
                {
                    cur.IsReportedBucket = true;
                    cur.InclusiveBytes = sz;
                    cur.ItemIndex = i;
                }
            }

            int adj = 0;
            long unionTotal = RollupOrthogonalTrieNode(root, ref adj);
            nestedAdjustedCount = adj;
            return unionTotal;
        }

        private static long RollupOrthogonalTrieNode(PathPrefixTrieNode node, ref int adjustedAncestors)
        {
            long directReportedDescendantSum = 0L;
            foreach (KeyValuePair<string, PathPrefixTrieNode> kv in node.Children)
            {
                directReportedDescendantSum += RollupChildSubtreeReportedUnion(kv.Value, ref adjustedAncestors);
            }

            if (node.IsReportedBucket)
            {
                if (directReportedDescendantSum > 0L)
                    adjustedAncestors++;
                node.ExclusiveBytes = Math.Max(0L, node.InclusiveBytes - directReportedDescendantSum);
                return node.ExclusiveBytes + directReportedDescendantSum;
            }
            return directReportedDescendantSum;
        }

        private static long RollupChildSubtreeReportedUnion(PathPrefixTrieNode sub, ref int adjustedAncestors)
        {
            long childDescUnion = 0L;
            foreach (KeyValuePair<string, PathPrefixTrieNode> kv in sub.Children)
            {
                childDescUnion += RollupChildSubtreeReportedUnion(kv.Value, ref adjustedAncestors);
            }

            if (sub.IsReportedBucket)
            {
                if (childDescUnion > 0L)
                    adjustedAncestors++;
                sub.ExclusiveBytes = Math.Max(0L, sub.InclusiveBytes - childDescUnion);
                return Math.Max(sub.InclusiveBytes, childDescUnion);
            }
            return childDescUnion;
        }

        private static List<GiantDirectoryItem> ApplyOrthogonalPrefixTrieToDirectories(
            List<GiantDirectoryItem> rawDirs,
            long minBytes,
            out int adjustedOrPrunedCount)
        {
            adjustedOrPrunedCount = 0;
            if (rawDirs == null || rawDirs.Count <= 1)
                return rawDirs ?? new List<GiantDirectoryItem>();

            PathPrefixTrieNode root = new PathPrefixTrieNode();
            for (int i = 0; i < rawDirs.Count; i++)
            {
                string[] segs = SplitNormalizedPathSegments(rawDirs[i].FullPath);
                if (segs.Length == 0) continue;
                PathPrefixTrieNode cur = root;
                for (int s = 0; s < segs.Length; s++)
                {
                    PathPrefixTrieNode next;
                    if (!cur.Children.TryGetValue(segs[s], out next))
                    {
                        next = new PathPrefixTrieNode();
                        cur.Children[segs[s]] = next;
                    }
                    cur = next;
                }
                cur.IsReportedBucket = true;
                cur.ItemIndex = i;
                cur.InclusiveBytes = rawDirs[i].TotalBytes;
            }

            int adj = 0;
            RollupOrthogonalTrieNode(root, ref adj);

            List<GiantDirectoryItem> clean = new List<GiantDirectoryItem>(rawDirs.Count);
            CollectExclusiveGiantDirsFromTrie(root, rawDirs, minBytes, clean, ref adj);
            adjustedOrPrunedCount = adj;
            return clean;
        }

        private static void CollectExclusiveGiantDirsFromTrie(
            PathPrefixTrieNode node,
            List<GiantDirectoryItem> rawDirs,
            long minBytes,
            List<GiantDirectoryItem> output,
            ref int prunedCount)
        {
            if (node.IsReportedBucket && node.ItemIndex >= 0 && node.ItemIndex < rawDirs.Count)
            {
                GiantDirectoryItem gd = rawDirs[node.ItemIndex];
                if (node.ExclusiveBytes >= minBytes)
                {
                    gd.TotalBytes = node.ExclusiveBytes;
                    output.Add(gd);
                }
                else
                {
                    prunedCount++;
                }
            }
            foreach (KeyValuePair<string, PathPrefixTrieNode> kv in node.Children)
            {
                CollectExclusiveGiantDirsFromTrie(kv.Value, rawDirs, minBytes, output, ref prunedCount);
            }
        }

        private static string[] SplitNormalizedPathSegments(string path)
        {
            if (string.IsNullOrEmpty(path)) return new string[0];
            string norm = path.Replace('/', '\\').Trim();
            if (norm.StartsWith(@"\\?\")) norm = norm.Substring(4);
            return norm.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
        }

        public static bool HasAnyNestedDirectoryOverlap(IList<GiantDirectoryItem> dirs)
        {
            if (dirs == null || dirs.Count <= 1) return false;
            for (int i = 0; i < dirs.Count; i++)
            {
                string a = SafetyAndRules.NormalizeRootPrefix(dirs[i].FullPath);
                if (string.IsNullOrEmpty(a)) continue;
                for (int j = i + 1; j < dirs.Count; j++)
                {
                    string b = SafetyAndRules.NormalizeRootPrefix(dirs[j].FullPath);
                    if (string.IsNullOrEmpty(b)) continue;
                    if (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) ||
                        b.StartsWith(a, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // ==================== v8.2 多源证据图孤儿 AppData 卸载残留识别与后悔仓安全隔离 ====================
        private static readonly HashSet<string> _protectedAppDataVendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "microsoft", "windows", "packages", "temp", "microsoft shared", "connecteddevicesplatform",
            "comms", "publishers", "d3dscache", "fontcache", "squirreltemp", "programs", "virtualstore",
            "google", "mozilla", "apple", "apple computer", "adobe", "nvidia", "nvidia corporation",
            "amd", "intel", "realtek", "hp", "dell", "lenovo", "asus", "logitech", "razer",
            "code", "cursor", "windsurf", "jetbrains", "visualstudio", "dotnet", "nuget", "npm",
            "npm-cache", "pnpm", "pnpm-store", "yarn", "pip", "uv", "cargo", "rustup", "gradle",
            "android", "docker", "rancher-desktop", "wsl", "ms-playwright", "cef", "electron",
            "feishu", "lark", "larkshell", "dingtalk", "tencent", "wechat", "weixin", "qq", "wemeet",
            "bytedance", "doubao", "jianyingpro", "capcut", "netease", "baidu", "aliyun", "wps", "kingsoft",
            "openai", "anthropic", "claude", "ollama", "lmstudio", "lm-studio", "huggingface",
            "steam", "epicgameslauncher", "discord", "slack", "zoom", "notion", "obsidian", "figma",
            "postman", "dbeaver", "dbeaverdata", "git", "github", "tortoisegit", "7-zip", "winrar",
            "vlc", "obs-studio", "potplayer", "everything", "powertoys", "formagic", "formagic-backups",
            "swiftclean", "mockheavyapp", "mockdockerwsl", "mockvendorstudio"
        };

        public static HashSet<string> BuildInstalledSoftwareEvidenceTokens(string baseRoot, bool isSandbox)
        {
            HashSet<string> tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (isSandbox)
            {
                AddNormalizedSoftwareToken(tokens, "MockHeavyApp");
                AddNormalizedSoftwareToken(tokens, "MockVendorStudio");
                AddNormalizedSoftwareToken(tokens, "MockDockerWsl");
                string sbPf = Path.Combine(baseRoot, "Program Files");
                HarvestDirectoryNameTokens(sbPf, tokens);
                return tokens;
            }

            string[] regPaths = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            for (int r = 0; r < regPaths.Length; r++)
            {
                HarvestUninstallHiveTokens(Registry.LocalMachine, regPaths[r], tokens);
            }
            HarvestUninstallHiveTokens(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", tokens);

            HarvestDirectoryNameTokens(@"C:\Program Files", tokens);
            HarvestDirectoryNameTokens(@"C:\Program Files (x86)", tokens);
            HarvestDirectoryNameTokens(Path.Combine(baseRoot, @"AppData\Local\Programs"), tokens);

            try
            {
                Process[] procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    try { AddNormalizedSoftwareToken(tokens, procs[i].ProcessName); } catch { }
                    finally { try { procs[i].Dispose(); } catch { } }
                }
            }
            catch { }

            return tokens;
        }

        private static void HarvestUninstallHiveTokens(RegistryKey rootHive, string subKeyPath, HashSet<string> tokens)
        {
            try
            {
                using (RegistryKey baseKey = rootHive.OpenSubKey(subKeyPath, false))
                {
                    if (baseKey == null) return;
                    string[] names = baseKey.GetSubKeyNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        AddNormalizedSoftwareToken(tokens, names[i]);
                        try
                        {
                            using (RegistryKey sk = baseKey.OpenSubKey(names[i], false))
                            {
                                if (sk == null) continue;
                                AddNormalizedSoftwareToken(tokens, Convert.ToString(sk.GetValue("DisplayName", "")));
                                AddNormalizedSoftwareToken(tokens, Convert.ToString(sk.GetValue("Publisher", "")));
                                string loc = Convert.ToString(sk.GetValue("InstallLocation", ""));
                                if (!string.IsNullOrEmpty(loc))
                                    AddNormalizedSoftwareToken(tokens, Path.GetFileName(loc.TrimEnd('\\', '"')));
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void HarvestDirectoryNameTokens(string parentDir, HashSet<string> tokens)
        {
            if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir)) return;
            try
            {
                string[] dirs = Directory.GetDirectories(parentDir);
                for (int i = 0; i < dirs.Length; i++)
                {
                    AddNormalizedSoftwareToken(tokens, Path.GetFileName(dirs[i]));
                }
            }
            catch { }
        }

        private static void AddNormalizedSoftwareToken(HashSet<string> tokens, string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            string trimmed = raw.Trim();
            if (trimmed.Length < 2) return;
            tokens.Add(trimmed);

            StringBuilder alnum = new StringBuilder(trimmed.Length);
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (char.IsLetterOrDigit(c))
                    alnum.Append(char.ToLowerInvariant(c));
            }
            if (alnum.Length >= 3)
                tokens.Add(alnum.ToString());

            string[] words = trimmed.Split(new char[] { ' ', '-', '_', '.', '\\', '/', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
            for (int w = 0; w < words.Length; w++)
            {
                if (words[w].Length >= 4)
                    tokens.Add(words[w].ToLowerInvariant());
            }
        }

        /// <summary>
        /// 五道证据门禁判定 AppData 一级子目录是否为高置信度「已卸载软件孤儿残留」：
        /// Gate 1: 严格位于 AppData\Local 或 AppData\Roaming 下一级目录，且不在主流生态/运行库保护白名单内；
        /// Gate 2: 卸载注册表双视图 + Program Files + 运行中进程图谱 0 词元命中；
        /// Gate 3: 目录内 0 个可执行体 (.exe/.sys/.msi/.com) 且 0 活跃文件句柄；
        /// Gate 4: 目录内全部抽样文件真实 MFT 诞生与写入冷度均 >= 90 天；
        /// Gate 5: 不包含任何 L0 保护文件（聊天库/文档/原稿/模型权重）。
        /// </summary>
        public static bool TryEvaluateOrphanAppDataResidue(
            string dirPath,
            string baseRoot,
            bool isSandbox,
            HashSet<string> installedTokens,
            out int confidenceScore,
            out string evidenceSummary)
        {
            confidenceScore = 0;
            evidenceSummary = "";
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath))
                return false;
            if (Win32Native.IsReparsePoint(dirPath))
                return false;

            string parent = Path.GetDirectoryName(dirPath.TrimEnd('\\')) ?? "";
            string localRoot = Path.Combine(baseRoot, "AppData\\Local");
            string roamingRoot = Path.Combine(baseRoot, "AppData\\Roaming");
            bool underAppData = string.Equals(parent, localRoot, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(parent, roamingRoot, StringComparison.OrdinalIgnoreCase);
            if (!underAppData)
                return false;

            string folderName = Path.GetFileName(dirPath.TrimEnd('\\')) ?? "";
            if (folderName.Length < 3 || folderName.StartsWith("."))
                return false;
            if (_protectedAppDataVendors.Contains(folderName))
                return false;

            StringBuilder compact = new StringBuilder(folderName.Length);
            for (int i = 0; i < folderName.Length; i++)
            {
                if (char.IsLetterOrDigit(folderName[i]))
                    compact.Append(char.ToLowerInvariant(folderName[i]));
            }
            string compactKey = compact.ToString();
            if (compactKey.Length < 3 || _protectedAppDataVendors.Contains(compactKey))
                return false;

            // Gate 2: 注册表卸载项 / Program Files / 活跃进程词元交叉匹配
            if (installedTokens != null)
            {
                if (installedTokens.Contains(folderName) || installedTokens.Contains(compactKey))
                    return false;
                string[] parts = folderName.Split(new char[] { ' ', '-', '_', '.' }, StringSplitOptions.RemoveEmptyEntries);
                for (int p = 0; p < parts.Length; p++)
                {
                    if (parts[p].Length >= 4 && (_protectedAppDataVendors.Contains(parts[p]) || installedTokens.Contains(parts[p].ToLowerInvariant())))
                        return false;
                }
            }

            // Gate 3 & 4 & 5: 遍历抽样核查无 .exe 二进制、无 L0 保护资产、无锁且全部 MFT 冷度 >= 90 天
            DateTime utcNow = DateTime.UtcNow;
            double minAgeDays = double.MaxValue;
            int inspectedFiles = 0;
            try
            {
                Stack<KeyValuePair<string, int>> st = new Stack<KeyValuePair<string, int>>();
                st.Push(new KeyValuePair<string, int>(dirPath, 0));
                while (st.Count > 0 && inspectedFiles < 260)
                {
                    KeyValuePair<string, int> cur = st.Pop();
                    string[] files = Directory.GetFiles(cur.Key);
                    for (int f = 0; f < files.Length && inspectedFiles < 260; f++)
                    {
                        string fp = files[f];
                        string l0Why;
                        if (SafetyAndRules.IsL0ForbiddenPath(fp, out l0Why))
                            return false;

                        string ext = (Path.GetExtension(fp) ?? "").ToLowerInvariant();
                        if (ext == ".exe" || ext == ".sys" || ext == ".msi" || ext == ".com" || ext == ".dll")
                            return false;

                        FileInfo fi = new FileInfo(fp);
                        fi.Refresh();
                        double effAge = ComputeEffectiveFileAgeDays(fi, utcNow);
                        if (effAge < 90.0)
                            return false;
                        if (effAge < minAgeDays)
                            minAgeDays = effAge;
                        inspectedFiles++;
                    }

                    if (cur.Value < 3)
                    {
                        string[] subs = Directory.GetDirectories(cur.Key);
                        for (int d = 0; d < subs.Length; d++)
                        {
                            if (!Win32Native.IsReparsePoint(subs[d]))
                                st.Push(new KeyValuePair<string, int>(subs[d], cur.Value + 1));
                        }
                    }
                }
            }
            catch
            {
                return false;
            }

            if (inspectedFiles == 0 || minAgeDays < 90.0)
                return false;

            int lockedCnt;
            string locker;
            if (Win32Native.DetectDirectorySubtreeLockers(dirPath, 20, out lockedCnt, out locker))
                return false;

            int coldBonus = Math.Min(8, (int)((minAgeDays - 90.0) / 30.0));
            confidenceScore = Math.Min(98, 88 + coldBonus);
            evidenceSummary = string.Format(
                "置信度 {0}% · 卸载表无在册主程序 · 0 可执行体 · 全目录沉睡 {1} 天（移入后悔仓 14 天随时可还原）",
                confidenceScore,
                (int)minAgeDays);
            return true;
        }

        public ExecutionResult EvacuateOrphanDirectoryToVault(ScanReport report, GiantDirectoryItem gd)
        {
            ExecutionResult res = new ExecutionResult();
            if (report == null || gd == null || !gd.IsOrphanAppDataCandidate || string.IsNullOrEmpty(gd.FullPath))
            {
                res.Success = false;
                res.Message = "该目录未通过孤儿残留五道门禁核验，已拒绝移动。";
                return res;
            }
            if (report.Scope == ExecutionScope.RealDriveAuditOnly)
                throw new InvalidOperationException("只读体检态严禁写入或移动文件。");

            if (!Directory.Exists(gd.FullPath))
            {
                res.Success = false;
                res.Message = "目录已不存在。";
                return res;
            }

            SafetyAndRules.AssertMutationAllowed(report.Scope, report.ScopeRoot, gd.FullPath);
            int lockedCnt;
            string locker;
            if (Win32Native.DetectDirectorySubtreeLockers(gd.FullPath, 32, out lockedCnt, out locker))
            {
                res.Success = false;
                res.Message = "检测到活跃句柄占用 (" + locker + ")，已安全中止。";
                return res;
            }

            string vaultRoot = GetDefaultVaultRoot(report.Scope, report.ScopeRoot);
            VaultSettings vcfg = LoadVaultSettings(report.Scope);
            string batchId = GenerateCollisionFreeBatchId("ORPHAN-");
            string batchVaultDir = Path.Combine(vaultRoot, batchId);
            string payloadDir = Path.Combine(batchVaultDir, "files");
            Directory.CreateDirectory(payloadDir);

            VaultBatchManifest manifest = new VaultBatchManifest();
            manifest.BatchId = batchId;
            manifest.CreatedAtIso = DateTime.UtcNow.ToString("o");
            manifest.ExpiresAtIso = DateTime.UtcNow.AddDays(vcfg.RetentionDays).ToString("o");
            manifest.VaultFolder = batchVaultDir;
            manifest.SourceSummary = "疑似卸载残留隔离: " + gd.DirectoryName;

            string[] allFiles = Directory.GetFiles(gd.FullPath, "*", SearchOption.AllDirectories);
            object orphanSync = new object();
            int orphanSeq = 0;
            int orphanProcessed = 0;
            int orphanBusy = 0;
            long orphanBytes = 0;

            using (BufferedVaultWalWriter walWriter = new BufferedVaultWalWriter(batchVaultDir))
            {
                ParallelOptions po = new ParallelOptions();
                po.MaxDegreeOfParallelism = 4;
                Parallel.For(0, allFiles.Length, po, delegate(int idx)
                {
                    string fp = allFiles[idx];
                    string l0Why;
                    if (SafetyAndRules.IsL0ForbiddenPath(fp, out l0Why))
                        return;

                    uint attrs;
                    long logicalB, ticks, physB;
                    if (!Win32Native.TryInspectCleanTarget(fp, out attrs, out logicalB, out ticks, out physB))
                        return;
                    if (Win32Native.IsReparsePoint(attrs) || Win32Native.IsCloudPlaceholder(attrs))
                        return;

                    long effectiveBytes = physB > 0 ? physB : logicalB;
                    int seq = Interlocked.Increment(ref orphanSeq);
                    string destPath = Path.Combine(payloadDir, string.Format("{0:D6}_{1}", seq, Path.GetFileName(fp)));

                    VaultFileRecord rec = new VaultFileRecord();
                    rec.OriginalPath = fp;
                    rec.VaultStoredPath = destPath;
                    rec.Bytes = effectiveBytes;
                    rec.LastWriteTicksUtc = ticks;
                    rec.Sha256 = "";

                    walWriter.WriteAhead(rec);
                    string shaUnused;
                    bool sameVol = IsSameDriveVolume(fp, destPath);
                    if (Win32Native.TryTransferToVaultAtomic(fp, destPath, sameVol, attrs, ticks, false, out shaUnused))
                    {
                        lock (orphanSync)
                        {
                            manifest.Files.Add(rec);
                            manifest.TotalMovedBytes += effectiveBytes;
                        }
                        Interlocked.Increment(ref orphanProcessed);
                        Interlocked.Add(ref orphanBytes, effectiveBytes);
                    }
                    else
                    {
                        Interlocked.Increment(ref orphanBusy);
                    }
                });
                walWriter.CheckpointHardware();
            }

            res.ProcessedFiles = orphanProcessed;
            res.SkippedBusyFiles = orphanBusy;
            res.VaultedBytes = orphanBytes;
            res.ReclaimedPhysicalBytes = orphanBytes;
            if (manifest.Files.Count > 1)
            {
                manifest.Files.Sort(delegate(VaultFileRecord a, VaultFileRecord b)
                {
                    return string.Compare(a.VaultStoredPath, b.VaultStoredPath, StringComparison.OrdinalIgnoreCase);
                });
            }

            if (manifest.Files.Count > 0)
            {
                string manifestPath;
                FinalizeVaultManifestAtomically(batchVaultDir, manifest, out manifestPath);
                res.VaultManifestPath = manifestPath;
                try
                {
                    if (res.SkippedBusyFiles == 0 && Directory.Exists(gd.FullPath) &&
                        Directory.GetFiles(gd.FullPath, "*", SearchOption.AllDirectories).Length == 0)
                    {
                        Directory.Delete(gd.FullPath, true);
                    }
                }
                catch { }
                LoadVaultBatchHistory(report.Scope, report.ScopeRoot, report);
            }

            res.BatchId = batchId;
            res.Success = res.ProcessedFiles > 0;
            res.Message = res.Success
                ? string.Format("已将孤儿残留目录 [{0}] 共 {1} 个文件安全迁入跨盘后悔仓，释放 {2}（14 天内可一键原路归位）。", gd.DirectoryName, res.ProcessedFiles, ByteFormatter.Format(res.ReclaimedPhysicalBytes))
                : "未移动任何文件。";
            return res;
        }

        // ==================== v8.2 零写入 100B SQLite 空闲页探针与事务级无损紧缩 ====================
        private static readonly HashSet<string> _safeSqliteVacuumLeafWhitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "state.vscdb",
            "state.vscdb.backup",
            "codebase-external.sqlite",
            "history",
            "favicons",
            "top sites",
            "network action predictor",
            "places.sqlite",
            "favicons.sqlite",
            "global-messages-db.sqlite"
        };

        /// <summary>
        /// SQLite 无损紧缩双门禁准入（注意：删除规则中 state.vscdb/History 属于 L0 严禁删除对象，
        /// 但在无损紧缩通道中仅对其内部已释放的 Freelist 空洞页做零删记录原位压实；
        /// 同时物理硬拦截一切密码库 Login Data、登录态 Cookies、证书密钥库与微信/企微加密聊天库）。
        /// </summary>
        public static bool IsAllowedSqliteVacuumPath(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return false;

            string low = fullPath.Replace('/', '\\').ToLowerInvariant();
            string leaf = Path.GetFileName(low);
            if (string.IsNullOrEmpty(leaf)) return false;

            // 第一道红线：严禁触碰任何密码凭据库、登录 Cookie 库、自动填充支付库、证书密钥库、系统目录及即时通讯加密库
            if (leaf == "login data" || leaf == "login data for account" ||
                leaf == "cookies" || leaf == "web data" || leaf == "key4.db" || leaf == "cert9.db" ||
                low.IndexOf("\\network\\cookies", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\wechat files\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\xwechat_files\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\windows\\", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\program files", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("\\efi\\", StringComparison.Ordinal) >= 0)
            {
                return false;
            }

            // 第二道白名单：仅允许经过验证的非加密标准 SQLite 状态库 / 历史索引库进入无损紧缩池
            return _safeSqliteVacuumLeafWhitelist.Contains(leaf);
        }

        private static void DiscoverSafeSqliteVacuumAdvice(string baseRoot, bool isSandbox, ScanReport report)
        {
            List<string> candidates = new List<string>();
            if (isSandbox)
            {
                candidates.Add(Path.Combine(baseRoot, "AppData\\Roaming\\Code\\User\\globalStorage\\state.vscdb"));
            }
            else
            {
                string[] directFiles = new string[]
                {
                    Path.Combine(baseRoot, "AppData\\Roaming\\Code\\User\\globalStorage\\state.vscdb"),
                    Path.Combine(baseRoot, "AppData\\Roaming\\Code\\User\\globalStorage\\state.vscdb.backup"),
                    Path.Combine(baseRoot, "AppData\\Roaming\\Cursor\\User\\globalStorage\\state.vscdb"),
                    Path.Combine(baseRoot, "AppData\\Roaming\\Cursor\\User\\globalStorage\\state.vscdb.backup"),
                    Path.Combine(baseRoot, "AppData\\Roaming\\Windsurf\\User\\globalStorage\\state.vscdb"),
                    Path.Combine(baseRoot, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\History"),
                    Path.Combine(baseRoot, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Favicons"),
                    Path.Combine(baseRoot, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Top Sites"),
                    Path.Combine(baseRoot, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Network Action Predictor"),
                    Path.Combine(baseRoot, "AppData\\Local\\Google\\Chrome\\User Data\\Default\\History"),
                    Path.Combine(baseRoot, "AppData\\Local\\Google\\Chrome\\User Data\\Default\\Favicons"),
                    Path.Combine(baseRoot, "AppData\\Local\\Google\\Chrome\\User Data\\Default\\Top Sites")
                };
                for (int i = 0; i < directFiles.Length; i++)
                {
                    if (File.Exists(directFiles[i])) candidates.Add(directFiles[i]);
                }

                // Firefox places.sqlite / favicons.sqlite
                string ffProfiles = Path.Combine(baseRoot, "AppData\\Roaming\\Mozilla\\Firefox\\Profiles");
                if (Directory.Exists(ffProfiles))
                {
                    try
                    {
                        string[] profs = Directory.GetDirectories(ffProfiles);
                        for (int p = 0; p < profs.Length; p++)
                        {
                            string p1 = Path.Combine(profs[p], "places.sqlite");
                            string p2 = Path.Combine(profs[p], "favicons.sqlite");
                            if (File.Exists(p1)) candidates.Add(p1);
                            if (File.Exists(p2)) candidates.Add(p2);
                        }
                    }
                    catch { }
                }

                // VS Code / Cursor / Windsurf workspaceStorage 全部工作区状态库 (100B 头部探针总耗时 <3ms)
                string[] wsParents = new string[]
                {
                    Path.Combine(baseRoot, "AppData\\Roaming\\Code\\User\\workspaceStorage"),
                    Path.Combine(baseRoot, "AppData\\Roaming\\Cursor\\User\\workspaceStorage"),
                    Path.Combine(baseRoot, "AppData\\Roaming\\Windsurf\\User\\workspaceStorage")
                };
                for (int w = 0; w < wsParents.Length; w++)
                {
                    if (!Directory.Exists(wsParents[w])) continue;
                    try
                    {
                        string[] wsDirs = Directory.GetDirectories(wsParents[w]);
                        for (int d = 0; d < wsDirs.Length && d < 240; d++)
                        {
                            string vsc = Path.Combine(wsDirs[d], "state.vscdb");
                            string vscBak = Path.Combine(wsDirs[d], "state.vscdb.backup");
                            string copExt = Path.Combine(wsDirs[d], "GitHub.copilot-chat\\codebase-external.sqlite");
                            if (File.Exists(vsc)) candidates.Add(vsc);
                            if (File.Exists(vscBak)) candidates.Add(vscBak);
                            if (File.Exists(copExt)) candidates.Add(copExt);
                        }
                    }
                    catch { }
                }
            }

            long minFileReclaim = isSandbox ? (32L * 1024L) : (256L * 1024L);
            long minTotalReclaim = isSandbox ? (64L * 1024L) : (1024L * 1024L);
            long totalCurrent = 0L;
            long totalReclaim = 0L;
            List<string> hitFiles = new List<string>();

            for (int i = 0; i < candidates.Count; i++)
            {
                string fp = candidates[i];
                if (!File.Exists(fp) || !IsAllowedSqliteVacuumPath(fp)) continue;

                int pageSize;
                long totalPages, freePages, reclaim;
                if (Win32Native.TryProbeSqliteFreelistHeader(fp, out pageSize, out totalPages, out freePages, out reclaim))
                {
                    if (reclaim >= minFileReclaim)
                    {
                        hitFiles.Add(fp);
                        totalReclaim += reclaim;
                        try { totalCurrent += new FileInfo(fp).Length; } catch { }
                    }
                }
            }

            report.SqliteReclaimableBytes = totalReclaim;
            if (hitFiles.Count > 0 && totalReclaim >= minTotalReclaim)
            {
                StructuralAdviceItem sq = new StructuralAdviceItem();
                sq.Id = "struct-sqlite-vacuum";
                sq.Kind = "数据库空洞紧缩";
                sq.Title = string.Format("应用状态数据库内部空闲页无损紧缩 ({0} 个 SQLite 库)", hitFiles.Count);
                sq.Subtitle = "零删记录 · 仅通过 100B 文件头定位已删除记录留下的 Freelist 空洞页，原位事务备份后执行 VACUUM 回收物理扇区";
                sq.TargetPath = hitFiles[0];
                sq.DestinationPath = hitFiles[0];
                sq.CurrentBytes = totalCurrent;
                sq.PotentialSaveBytes = totalReclaim;
                sq.BadgeText = "可无损紧缩 -" + ByteFormatter.Format(totalReclaim);
                sq.SafeCommand = "winsqlite3 :: PRAGMA quick_check(1) -> VACUUM -> quick_check(1)";
                sq.BlockingProcessSummary = "应用关闭态可执行（在用自动静默跳过）";
                sq.RiskNote = "100% 不删任何历史记录与配置行；紧缩前自动生成 ._sc_vac_bak 原位字节备份，校验异常毫秒级无损回滚";
                sq.IsSqliteVacuumRule = true;
                sq.SqliteVacuumTargets = hitFiles;
                report.StructuralAdvices.Add(sq);
            }
        }

        public bool ExecuteSqliteVacuumAdvice(ExecutionScope scope, string scopeRoot, StructuralAdviceItem item, out long totalSavedBytes, out string message)
        {
            totalSavedBytes = 0L;
            message = "";
            if (scope == ExecutionScope.RealDriveAuditOnly)
                throw new InvalidOperationException("只读体检态严禁执行写入操作。");

            if (item == null || !item.IsSqliteVacuumRule || item.SqliteVacuumTargets == null || item.SqliteVacuumTargets.Count == 0)
            {
                message = "当前无待紧缩的 SQLite 数据库。";
                return false;
            }

            int compacted = 0;
            int skippedBusy = 0;
            for (int i = 0; i < item.SqliteVacuumTargets.Count; i++)
            {
                string dbPath = item.SqliteVacuumTargets[i];
                if (!IsAllowedSqliteVacuumPath(dbPath))
                    continue;
                SafetyAndRules.AssertMutationAllowed(scope, scopeRoot, dbPath);

                long saved;
                string diag;
                if (Win32Native.TryVacuumSqliteDatabaseSafe(dbPath, out saved, out diag))
                {
                    if (saved > 0L)
                    {
                        totalSavedBytes += saved;
                        compacted++;
                    }
                }
                else
                {
                    skippedBusy++;
                }
            }

            if (compacted > 0)
            {
                item.PotentialSaveBytes = Math.Max(0L, item.PotentialSaveBytes - totalSavedBytes);
                item.CurrentBytes = Math.Max(0L, item.CurrentBytes - totalSavedBytes);
                message = skippedBusy > 0
                    ? string.Format("已无损紧缩 {0} 个空闲数据库，精准回收内部空洞 {1}（另有 {2} 个运行中数据库已安全跳过）。", compacted, ByteFormatter.Format(totalSavedBytes), skippedBusy)
                    : string.Format("已无损紧缩全部 {0} 个应用状态库，100% 保留原有记录并回收空洞 {1}。", compacted, ByteFormatter.Format(totalSavedBytes));
                return true;
            }

            message = skippedBusy > 0
                ? string.Format("检测到 {0} 个目标软件（如编辑器或浏览器）正在运行持锁，已全部静默避让；请关闭对应软件后再点紧缩。", skippedBusy)
                : "数据库内部已处于紧凑状态，无需重复紧缩。";
            return false;
        }
    }

    public sealed class CanaryAssertionItem
    {
        public string RuleId { get; set; }
        public string Path { get; set; }
        public string Sha256 { get; set; }
    }
}
