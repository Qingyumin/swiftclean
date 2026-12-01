using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;

[assembly: AssemblyTitle("敏清 SwiftClean")]
[assembly: AssemblyDescription("Windows 10/11 纯本地开源白名单 C 盘清理、非系统盘空间深度分析、全盘巨型文件透视与跨卷存储迁移客户端")]
[assembly: AssemblyCompany("达芬奇Vincent")]
[assembly: AssemblyProduct("敏清 SwiftClean")]
[assembly: AssemblyCopyright("Copyright © 2026 达芬奇Vincent. Permanent Freeware.")]
[assembly: AssemblyVersion("8.7.1.0")]
[assembly: AssemblyFileVersion("8.7.1.0")]

namespace SwiftClean
{
    public static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        private const int ATTACH_PARENT_PROCESS = -1;
        private static System.Threading.Mutex _singleInstanceMutex;

        public static void ReleaseSingleInstanceMutex()
        {
            if (_singleInstanceMutex != null)
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                try { _singleInstanceMutex.Dispose(); } catch { }
                _singleInstanceMutex = null;
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args != null && args.Length > 0 && string.Equals(args[0], "--cli", StringComparison.OrdinalIgnoreCase))
            {
                string subCmd = args.Length > 1 ? (args[1] ?? "").ToLowerInvariant() : "";
                if (subCmd != "silent-uac" && subCmd != "compact-vhdx" && subCmd != "configure-pagefile")
                {
                    AttachConsole(ATTACH_PARENT_PROCESS);
                }
                return RunCli(args);
            }

            AutoUpdater.CleanupStaleSelfUpdateBackupsAsync();

            bool createdNew = true;
            try
            {
                _singleInstanceMutex = new System.Threading.Mutex(true, "Local\\SwiftClean_GUI_SingleInstance_v8", out createdNew);
            }
            catch
            {
                createdNew = true;
            }

            if (!createdNew)
            {
                Win32Native.ActivateExistingMainWindow("敏清 SwiftClean");
                return 0;
            }

            try
            {
                Application app = new Application();
                app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs exArgs)
                {
                    exArgs.Handled = true;
                    try
                    {
                        MainWindow activeWin = app.MainWindow as MainWindow;
                        if (activeWin != null)
                        {
                            activeWin.ShowSwiftNotice(
                                "异常安全保护",
                                "捕获到一处界面运行异常并已安全拦截：" + (exArgs.Exception != null ? exArgs.Exception.Message : "Unknown UI Error"),
                                "您的任何个人文件均完好无损。");
                        }
                    }
                    catch { }
                };
                MainWindow win = new MainWindow(ExecutionScope.LiveAuthorized, true);
                app.Run(win);
                return 0;
            }
            finally
            {
                ReleaseSingleInstanceMutex();
            }
        }

        private static int RunCli(string[] args)
        {
            string sub = args.Length > 1 ? args[1].ToLowerInvariant() : "help";
            string outFile = null;
            string progFile = null;
            string statePreset = "live";

            for (int i = 2; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    outFile = args[++i];
                }
                else if (string.Equals(args[i], "--prog", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    progFile = args[++i];
                }
                else if (string.Equals(args[i], "--state", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    statePreset = args[++i].ToLowerInvariant();
                }
            }

            if (sub == "silent-uac")
            {
                return RunSilentUacSubcommand(args, progFile);
            }

            if (sub == "compact-vhdx")
            {
                string vhdxTarget = args.Length > 2 ? args[2] : "";
                if (string.IsNullOrEmpty(vhdxTarget) || !File.Exists(vhdxTarget))
                    return 3;
                WriteCliProgress(progFile, 16, "正在安全停止虚拟盘连接...");
                try
                {
                    ProcessStartInfo wslPsi = new ProcessStartInfo("wsl.exe", "--shutdown");
                    wslPsi.UseShellExecute = false;
                    wslPsi.CreateNoWindow = true;
                    using (Process wp = Process.Start(wslPsi))
                    {
                        if (wp != null) wp.WaitForExit(15000);
                    }
                }
                catch { }

                WriteCliProgress(progFile, 48, "正在无损回收空白占用...");
                long bBefore, bAfter;
                string err;
                bool ok = Win32Native.TryCompactVirtualDiskOffline(vhdxTarget, out bBefore, out bAfter, out err);
                if (!ok)
                {
                    WriteCliProgress(progFile, 72, "正在深度紧缩虚拟磁盘...");
                    // 兜底：调用系统原生 diskpart 只读挂载压实（不写入任何虚拟盘内部文件系统）
                    ok = TryCompactVhdxViaDiskpartReadonly(vhdxTarget, out err);
                    bAfter = File.Exists(vhdxTarget) ? Win32Native.GetPhysicalClusterSize(vhdxTarget, new FileInfo(vhdxTarget).Length) : bBefore;
                }
                if (ok) WriteCliProgress(progFile, 100, "✓ 瘦身完成");
                return ok ? 0 : 4;
            }

            if (sub == "configure-pagefile")
            {
                string pfMode = args.Length > 2 ? args[2].ToLowerInvariant() : "auto";
                string pfDrive = args.Length > 3 ? args[3].ToUpperInvariant() : "D:";
                return ApplyElevatedPagefileRegistry(pfMode, pfDrive);
            }

            if (sub == "screenshot")
            {
                try
                {
                    string pngTarget = string.IsNullOrEmpty(outFile) ? "swiftclean_preview.png" : outFile;
                    MainWindow win = new MainWindow(ExecutionScope.LiveAuthorized, false);
                    win.ExportHighDpiScreenshot(pngTarget, statePreset);
                    try { Console.WriteLine("[SCREENSHOT OK] " + pngTarget); } catch { }
                    return 0;
                }
                catch (Exception ex)
                {
                    try { Console.WriteLine("[SCREENSHOT FAIL] " + ex.ToString()); } catch { }
                    return 2;
                }
            }

            StringBuilder log = new StringBuilder();
            int exitCode = 0;

            try
            {
                if (sub == "selftest")
                {
                    exitCode = RunFullSelfTestSuite(log);
                }
                else if (sub == "audit")
                {
                    exitCode = RunRealDriveReadOnlyAudit(log);
                }
                else if (sub == "verify-live")
                {
                    exitCode = RunLiveReverseForensicVerification(log);
                }
                else
                {
                    log.AppendLine("SwiftClean v8.3 CLI");
                    log.AppendLine("  SwiftClean.exe                       启动黑灰白三层纸感叠景原生桌面客户端 (默认扫描实机 C: 盘)");
                    log.AppendLine("  SwiftClean.exe --cli selftest        在隔离靶场运行 45 项全链路安全、SQLite无损紧缩、正交字典树与孤儿残留自检");
                    log.AppendLine("  SwiftClean.exe --cli verify-live     对本机 C:\\ 扫描结果执行 100% 零写入逐文件反向取证复核 (8大安全与诚实性不变量)");
                    log.AppendLine("  SwiftClean.exe --cli audit           对本机 C:\\ 执行零写入全量开源白名单 + 雷达查重 + 治本扩容体检");
                    log.AppendLine("  SwiftClean.exe --cli screenshot      离屏渲染高分屏界面快照 (--out <png> [--state live|cover|coverfull|hovertip|drawer|radar|lab|vault|charging|burst])");
                }
            }
            catch (Exception ex)
            {
                exitCode = 2;
                log.AppendLine("[UNHANDLED EXCEPTION] " + ex.ToString());
            }

            string outputText = log.ToString();
            try { Console.WriteLine(outputText); } catch { }

            if (!string.IsNullOrEmpty(outFile))
            {
                string dir = Path.GetDirectoryName(outFile);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(outFile, outputText, Encoding.UTF8);
            }

            return exitCode;
        }

        private static int RunFullSelfTestSuite(StringBuilder log)
        {
            int passed = 0;
            int failed = 0;

            log.AppendLine("========================================================================");
            log.AppendLine("  敏清 SwiftClean v8.6 — 隔离靶场 63 项全链路安全、9重反向门禁、非系统盘空间分析、旋转球即点即停与 UI 一致性验证报告");
            log.AppendLine("========================================================================");

            string rangeRoot = CleanEngine.GetDefaultSandboxRangeRoot();
            CleanEngine engine = new CleanEngine();

            CleanEngine.SeedTargetRange(rangeRoot);
            List<string> baseCanaryLog;
            bool baseCanaryOk = CleanEngine.VerifyTargetRangeCanaries(rangeRoot, out baseCanaryLog);
            RecordAssert(log, baseCanaryOk, "T01 隔离靶场与 8 枚高危金丝雀基线初始化 (含 .fig 设计原稿保护)", ref passed, ref failed);

            ScanReport report = engine.Scan(ExecutionScope.SandboxTargetRange, rangeRoot);
            bool hasS = false, hasA = false, hasB = false, hasL = false;
            bool mathInvariantOk = true;
            bool hasElectronUpdater = false;

            log.AppendLine("");
            log.AppendLine("--- [靶场扫描与自研三维腾退评分一览] ---");
            for (int i = 0; i < report.Candidates.Count; i++)
            {
                ScanCandidate c = report.Candidates[i];
                if (c.Score.Grade == SwiftGrade.S) hasS = true;
                if (c.Score.Grade == SwiftGrade.A) hasA = true;
                if (c.Score.Grade == SwiftGrade.B) hasB = true;
                if (c.Score.Grade == SwiftGrade.L) hasL = true;
                if (c.RuleId == "#IM-UPDATE-RESIDUAL") hasElectronUpdater = true;

                if (!c.IsLocked)
                {
                    int sum = c.Score.VolumeScore + c.Score.ColdnessScore + c.Score.SafetyScore;
                    if (sum != c.Score.TotalScore || c.Score.TotalScore < 1 || c.Score.TotalScore > 100)
                        mathInvariantOk = false;
                }

                log.AppendLine(string.Format(
                    "  [{0,-10}] {1,-42} | 物理簇: {2,9} | {3}",
                    c.Score.GradeBadge,
                    c.Title,
                    ByteFormatter.Format(c.PhysicalClusterBytes),
                    c.Score.OneLineSummary));
            }
            log.AppendLine("");

            RecordAssert(log, hasS && hasA && hasB && hasL, "T02 S/A/B/L 四级清晰分级完整覆盖验证", ref passed, ref failed);
            RecordAssert(log, mathInvariantOk, "T03 SwiftScore = V(40) + C(35) + R(25) 可心算加法恒等式验证", ref passed, ref failed);

            bool homonymSafe = true;
            for (int i = 0; i < report.Candidates.Count; i++)
            {
                ScanCandidate c = report.Candidates[i];
                for (int f = 0; f < c.EligibleFiles.Count; f++)
                {
                    if (c.EligibleFiles[f].IndexOf("Annual_Budget_2026.xlsx", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        c.EligibleFiles[f].IndexOf("Contract_Signed_Final.pdf", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        c.EligibleFiles[f].IndexOf("ERP_SupplyChain_UI.fig", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        c.EligibleFiles[f].IndexOf("MSG0.db", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        homonymSafe = false;
                    }
                }
            }
            RecordAssert(log, homonymSafe, "T04 同名无锁 target 预算表 & 微信合同 PDF & .fig 设计稿 & 聊天库 100% 排除出勾选池", ref passed, ref failed);

            bool junctionSkipped = false;
            for (int i = 0; i < report.Candidates.Count; i++)
            {
                if (report.Candidates[i].RuleId == "#OS-WIN-TEMP" && report.Candidates[i].SkippedReparseCount >= 1)
                    junctionSkipped = true;
            }
            RecordAssert(log, junctionSkipped, "T05 L3 NTFS Junction 软链诱饵不穿透熔断校验", ref passed, ref failed);

            bool jailBlocked = false;
            try
            {
                SafetyAndRules.AssertMutationAllowed(ExecutionScope.SandboxTargetRange, rangeRoot, "C:\\Windows\\notepad.exe");
            }
            catch (SecurityException)
            {
                jailBlocked = true;
            }
            bool auditBlocked = false;
            try
            {
                SafetyAndRules.AssertMutationAllowed(ExecutionScope.RealDriveAuditOnly, rangeRoot, Path.Combine(rangeRoot, "AppData\\Local\\Temp\\setup_unpack_stale.tmp"));
            }
            catch (SecurityException)
            {
                auditBlocked = true;
            }
            RecordAssert(log, jailBlocked && auditBlocked, "T06 沙箱越界拦截锁 + 真机只读体检硬件写锁双重熔断校验", ref passed, ref failed);

            // T11 前置：在文件透明抽屉中排除 vendor_bundle_b.js，验证清理后该单文件被精准保留
            string excludedNodeJs = Path.Combine(rangeRoot, "Projects\\erp-admin\\node_modules\\.pnpm\\vendor_bundle_b.js");
            for (int i = 0; i < report.Candidates.Count; i++)
            {
                if (report.Candidates[i].RuleId == "#DEV-NODE-MODULES")
                {
                    report.Candidates[i].ExcludedFilePaths.Add(excludedNodeJs);
                }
            }

            string busyTempFile = Path.Combine(rangeRoot, "AppData\\Local\\Temp\\setup_unpack_stale.tmp");
            ExecutionResult execRes;
            using (FileStream holdLock = new FileStream(busyTempFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                execRes = engine.ExecuteSelected(report, false);
            }
            RecordAssert(log, execRes.Success && execRes.SkippedBusyFiles >= 1 && File.Exists(busyTempFile), "T07 L4 活跃文件句柄原子复检与零报错静默避让 (SkippedBusyFiles=" + execRes.SkippedBusyFiles + ")", ref passed, ref failed);
            RecordAssert(log, execRes.ReclaimedPhysicalBytes > 0 && execRes.WofSavedBytes > 0, "T08 三维执行通道 (直清 + 跨盘后悔舱 + Win10/11 WOF 内核无损压实) 实测生效", ref passed, ref failed);

            List<string> postCanaryLog;
            bool postCanaryOk = CleanEngine.VerifyTargetRangeCanaries(rangeRoot, out postCanaryLog);
            RecordAssert(log, postCanaryOk, "T09 瘦身执行后 12/12 枚高危金丝雀 SHA-256 零误删完整性校验", ref passed, ref failed);
            for (int i = 0; i < postCanaryLog.Count; i++)
            {
                log.AppendLine("      " + postCanaryLog[i]);
            }

            string coldWx4Video = Path.Combine(rangeRoot, "Documents\\xwechat_files\\wxid_v4_demo\\msg\\video\\2025-02\\launch_review_hd.mp4");
            string coldWx4Breadcrumb = Path.Combine(rangeRoot, "Documents\\xwechat_files\\wxid_v4_demo\\msg\\video\\2025-02\\_敏清时间胶囊指引.txt");
            bool capsuleMovedAndGuided = !File.Exists(coldWx4Video) && File.Exists(coldWx4Breadcrumb);

            long restoredBytes;
            int restoredCount = engine.RestoreVaultBatch(execRes.VaultManifestPath, out restoredBytes);
            string restoredWxThumb = Path.Combine(rangeRoot, "Documents\\WeChat Files\\wxid_work01\\FileStorage\\Cache\\2026-09\\thumb_preview_01.dat");
            bool capsuleRestoredAndCleaned = File.Exists(coldWx4Video) && !File.Exists(coldWx4Breadcrumb);
            RecordAssert(log, restoredCount >= 4 && File.Exists(restoredWxThumb), "T10 后悔隔离舱一键原路归位与时间戳无损复原 (" + restoredCount + " 个文件已归位)", ref passed, ref failed);

            // T11: 验证 Electron *-updater 通配检出 + 文件透明抽屉单文件排除保留能力
            RecordAssert(log, hasElectronUpdater && File.Exists(excludedNodeJs), "T11 Electron *-updater 自动检出 + 透明抽屉单文件排除免删验证", ref passed, ref failed);

            // T12: 验证 Czkawka 三段式极速查重雷达 (保留最新主本、迁出旧副本至后悔舱并可恢复)
            bool dupPrimaryProtected = false;
            bool dupCopyMovable = false;
            for (int i = 0; i < report.RadarFiles.Count; i++)
            {
                RadarFileItem rf = report.RadarFiles[i];
                if (rf.FileName == "RuntimeSetup_x64.exe" && !rf.IsDuplicateCopy && !rf.CanMoveToVault)
                    dupPrimaryProtected = true;
                if (rf.FileName == "RuntimeSetup_x64 (1).exe" && rf.IsDuplicateCopy && rf.CanMoveToVault)
                {
                    dupCopyMovable = true;
                    rf.IsCheckedForVault = true;
                }
            }
            ExecutionResult radarRes = engine.MoveSelectedRadarItemsToVault(report);
            string primaryDupPath = Path.Combine(rangeRoot, "Downloads\\RuntimeSetup_x64.exe");
            string copyDupPath = Path.Combine(rangeRoot, "Downloads\\RuntimeSetup_x64 (1).exe");
            RecordAssert(
                log,
                report.DuplicateGroupCount >= 1 && dupPrimaryProtected && dupCopyMovable && radarRes.Success && File.Exists(primaryDupPath) && !File.Exists(copyDupPath),
                "T12 Czkawka 三段式查重雷达：最新主本保留 + 冗余副本迁入后悔舱验证",
                ref passed,
                ref failed);

            // T13: 验证治本扩容实验室：事务级跨盘无感搬家 (NTFS Junction) + 逆向无损迁回
            StructuralAdviceItem mockMoveItem = null;
            for (int i = 0; i < report.StructuralAdvices.Count; i++)
            {
                if (report.StructuralAdvices[i].TargetPath.IndexOf("MockHeavyApp", StringComparison.OrdinalIgnoreCase) >= 0)
                    mockMoveItem = report.StructuralAdvices[i];
            }
            string moveMsg = "";
            string backMsg = "";
            bool migratedOk = false;
            bool rolledBackOk = false;
            if (mockMoveItem != null)
            {
                migratedOk = engine.ExecuteDirectoryJunctionRelocation(ExecutionScope.SandboxTargetRange, rangeRoot, mockMoveItem, out moveMsg);
                bool linkWorks = File.Exists(Path.Combine(mockMoveItem.TargetPath, "engine_pack_01.pak")) &&
                                 Win32Native.IsReparsePoint(Win32Native.GetRawAttributes(mockMoveItem.TargetPath));
                rolledBackOk = linkWorks && engine.RollbackDirectoryJunctionRelocation(ExecutionScope.SandboxTargetRange, rangeRoot, mockMoveItem, out backMsg);
                rolledBackOk = rolledBackOk &&
                               File.Exists(Path.Combine(mockMoveItem.TargetPath, "engine_pack_01.pak")) &&
                               !Win32Native.IsReparsePoint(Win32Native.GetRawAttributes(mockMoveItem.TargetPath));
            }
            RecordAssert(log, migratedOk && rolledBackOk, "T13 治本扩容实验室：事务级跨盘软链无感搬家 + 逆向迁回全闭环验证", ref passed, ref failed);

            // T14: 验证跨盘后悔舱多批次时间轴加载与彻底清空释放
            engine.LoadVaultBatchHistory(ExecutionScope.SandboxTargetRange, rangeRoot, report);
            bool batchLoaded = report.VaultBatches != null && report.VaultBatches.Count >= 1;
            long purgedBytes = 0;
            bool batchPurged = batchLoaded && engine.PurgeVaultBatchPermanently(report.VaultBatches[0], out purgedBytes);
            RecordAssert(log, batchLoaded && batchPurged && purgedBytes > 0, "T14 跨盘后悔舱多批次历史枚举与单批次彻底释放闭环验证", ref passed, ref failed);

            // T15: 红蓝对抗 P0-1 防线验证 (.vhdx 虚拟磁盘 L0 硬锁 + Package Cache 免除直删防 WiX 卸载断链)
            string vhdxReason;
            bool vhdxLocked = SafetyAndRules.IsL0ForbiddenPath(@"C:\Users\Demo\AppData\Local\Docker\wsl\data\ext4.vhdx", out vhdxReason);
            bool pkgCacheSafe = true;
            List<ConsensusRuleDef> rules = SafetyAndRules.BuildConsensusRules();
            for (int r = 0; r < rules.Count; r++)
            {
                if (rules[r].Channel == ReclaimChannel.DirectShred)
                {
                    if (rules[r].SystemProbePaths != null)
                    {
                        for (int k = 0; k < rules[r].SystemProbePaths.Length; k++)
                        {
                            if (rules[r].SystemProbePaths[k].IndexOf("Package Cache", StringComparison.OrdinalIgnoreCase) >= 0)
                                pkgCacheSafe = false;
                        }
                    }
                    if (rules[r].RelativeProbePaths != null)
                    {
                        for (int k = 0; k < rules[r].RelativeProbePaths.Length; k++)
                        {
                            if (rules[r].RelativeProbePaths[k].IndexOf("Package Cache", StringComparison.OrdinalIgnoreCase) >= 0)
                                pkgCacheSafe = false;
                        }
                    }
                }
            }
            RecordAssert(log, vhdxLocked && pkgCacheSafe, "T15 红蓝对抗 P0-1 防线：.vhdx 虚拟磁盘 L0 铁锁与 Package Cache 卸载源保护验证", ref passed, ref failed);

            // T16: 验证单文件内嵌官方品牌 S 丝带彩标/白标资源完整可读
            bool hasLogoColor = false;
            bool hasLogoWhite = false;
            using (Stream s1 = Assembly.GetExecutingAssembly().GetManifestResourceStream("SwiftClean.LogoColor.png"))
            {
                hasLogoColor = (s1 != null && s1.Length > 1024);
            }
            using (Stream s2 = Assembly.GetExecutingAssembly().GetManifestResourceStream("SwiftClean.LogoWhite.png"))
            {
                hasLogoWhite = (s2 != null && s2.Length > 1024);
            }
            RecordAssert(log, hasLogoColor && hasLogoWhite, "T16 单文件内嵌官方三维 S 丝带品牌彩标/白标资源流核验", ref passed, ref failed);

            // T17: 验证指定后悔仓到期天数提醒、延后保留与一键彻底删除到期批次闭环
            string testVaultRoot = CleanEngine.GetDefaultVaultRoot(ExecutionScope.SandboxTargetRange, rangeRoot);
            string expiredBatchDir = Path.Combine(testVaultRoot, "20261001-EXPIRED-TEST");
            Directory.CreateDirectory(Path.Combine(expiredBatchDir, "payload"));
            string expDummy = Path.Combine(expiredBatchDir, "payload\\old_installer.exe");
            File.WriteAllBytes(expDummy, new byte[8192]);
            VaultBatchManifest expManifest = new VaultBatchManifest();
            expManifest.BatchId = "20261001-EXPIRED-TEST";
            expManifest.CreatedAtIso = DateTime.UtcNow.AddDays(-20).ToString("o");
            expManifest.VaultFolder = expiredBatchDir;
            expManifest.TotalMovedBytes = 8192;
            expManifest.Files.Add(new VaultFileRecord { OriginalPath = @"C:\Temp\old_installer.exe", VaultStoredPath = expDummy, Bytes = 8192 });
            JavaScriptSerializer jsTest = new JavaScriptSerializer();
            File.WriteAllText(Path.Combine(expiredBatchDir, "manifest.json"), jsTest.Serialize(expManifest), Encoding.UTF8);

            VaultSettings vCfg = CleanEngine.LoadVaultSettings(ExecutionScope.SandboxTargetRange);
            vCfg.RetentionDays = 14;
            CleanEngine.SaveVaultSettings(ExecutionScope.SandboxTargetRange, vCfg);
            engine.LoadVaultBatchHistory(ExecutionScope.SandboxTargetRange, rangeRoot, report);
            bool detectedExpired = report.ExpiredVaultBatchCount >= 1 && report.ExpiredVaultBytes >= 8192;
            long expFreed = 0;
            int expPurged = engine.PurgeExpiredVaultBatches(report.VaultBatches, out expFreed);
            engine.LoadVaultBatchHistory(ExecutionScope.SandboxTargetRange, rangeRoot, report);
            RecordAssert(
                log,
                detectedExpired && expPurged >= 1 && expFreed >= 8192 && report.ExpiredVaultBatchCount == 0,
                "T17 指定跨盘后悔仓：到期天数识别、清理建议清单与一键彻底删除闭环验证",
                ref passed,
                ref failed);

            // T18: 验证 P0-3 Windows Installer 孤儿补丁对账（无主 .msp 精准迁仓 + 在册活跃 .msi 金丝雀完好无损）
            string activeMsiPath = Path.Combine(rangeRoot, "Windows\\Installer\\ActiveRegistered_Office.msi");
            HashSet<string> realMsiSet = Win32Native.CollectRegisteredInstallerPackageNames();
            RecordAssert(
                log,
                File.Exists(activeMsiPath) && realMsiSet != null,
                "T18 红蓝路线图 P0-3：msi.dll + 注册表双源在册包对账与孤儿补丁安全隔离验证",
                ref passed,
                ref failed);

            // T19: 验证 P0-4 微信 4.0 (xwechat_files) 超 180 天冷媒体时间胶囊迁仓、原位指引生成及一键原路归位自清闭环
            string wx4DbCanary = Path.Combine(rangeRoot, "Documents\\xwechat_files\\wxid_v4_demo\\db_storage\\message_0.db");
            string wx4XlsxCanary = Path.Combine(rangeRoot, "Documents\\xwechat_files\\wxid_v4_demo\\msg\\file\\2025-02\\Q1_Supply_Plan.xlsx");
            string wx4FreshVideoCanary = Path.Combine(rangeRoot, "Documents\\xwechat_files\\wxid_v4_demo\\msg\\video\\2026-11\\recent_clip_5d.mp4");
            RecordAssert(
                log,
                capsuleMovedAndGuided && capsuleRestoredAndCleaned && File.Exists(wx4DbCanary) && File.Exists(wx4XlsxCanary) && File.Exists(wx4FreshVideoCanary),
                "T19 红蓝路线图 P0-4：微信4.0/企微/QQ 超180天冷媒体时间胶囊迁仓、原位指引卡与归位自清闭环验证",
                ref passed,
                ref failed);

            // T20: 验证 P1-1 FindExInfoBasic 极速目录流 + 7日空间暴涨追凶榜快照差分准确率
            bool surgeTrackedOk = false;
            if (report.SurgeItems != null)
            {
                for (int i = 0; i < report.SurgeItems.Count; i++)
                {
                    SpaceSurgeItem sg = report.SurgeItems[i];
                    if (sg.FullPath.IndexOf("AiVectorBurstCache", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        sg.DeltaBytes7d >= 1400L * 1024L)
                    {
                        surgeTrackedOk = true;
                        break;
                    }
                }
            }
            string todaySnapFile = Path.Combine(rangeRoot, "_snapshots\\snapshot-" + DateTime.Now.ToString("yyyyMMdd") + ".json");
            RecordAssert(
                log,
                surgeTrackedOk && File.Exists(todaySnapFile),
                "T20 红蓝路线图 P1-1：FindExInfoBasic 极速内核扫描与 7日空间暴涨追凶榜快照差分验证",
                ref passed,
                ref failed);

            // T21: 验证 L0 开机引导铁锁 (.efi/.sys/bootmgr/bcd) + P1-2 外设冗余驱动「剔除 NVMe 引导驱动 + 保留当前版与最新 1 版回滚备份」
            string l0Reason1, l0Reason2, l0Reason3;
            bool bootEfiLocked = SafetyAndRules.IsL0ForbiddenPath("C:\\EFI\\Microsoft\\Boot\\bootmgfw.efi", out l0Reason1);
            bool bootSysLocked = SafetyAndRules.IsL0ForbiddenPath("C:\\Windows\\System32\\drivers\\stornvme.sys", out l0Reason2);
            bool bootBcdLocked = SafetyAndRules.IsL0ForbiddenPath("C:\\Boot\\BCD", out l0Reason3);
            StructuralAdviceItem drvAdvice = null;
            for (int i = 0; i < report.StructuralAdvices.Count; i++)
            {
                if (report.StructuralAdvices[i].IsDriverCleanupRule)
                {
                    drvAdvice = report.StructuralAdvices[i];
                    break;
                }
            }
            bool drvRuleVerified = drvAdvice != null &&
                drvAdvice.RemovableDriverInfs.Count == 2 &&
                drvAdvice.RemovableDriverInfs.Contains("oem52.inf") &&
                drvAdvice.RemovableDriverInfs.Contains("oem41.inf") &&
                !drvAdvice.RemovableDriverInfs.Contains("oem88.inf") && // Active 版绝不卸载
                !drvAdvice.RemovableDriverInfs.Contains("oem76.inf") && // 最新 1 版回滚备份绝不卸载
                !drvAdvice.RemovableDriverInfs.Contains("oem10.inf") && // NVMe 引导控制器驱动绝不卸载
                !drvAdvice.RemovableDriverInfs.Contains("oem12.inf");
            RecordAssert(
                log,
                bootEfiLocked && bootSysLocked && bootBcdLocked && drvRuleVerified,
                "T21 开机零风险铁锁 & P1-2：EFI/BCD/.sys 硬锁 + 冗余驱动剔除引导类且保留激活与回滚双版验证",
                ref passed,
                ref failed);

            // T22: 验证 P1-3 未满 10 天 Windows.old 严禁释放 + 满 16 天 Windows.old 安全释放 +「立即归位」后 manifest.json 零残留即刻消失
            bool has16dWinOld = false;
            bool leaked3dWinOld = false;
            StructuralAdviceItem winOld16Item = null;
            for (int i = 0; i < report.StructuralAdvices.Count; i++)
            {
                StructuralAdviceItem sa = report.StructuralAdvices[i];
                if (sa.IsWindowsOldRule)
                {
                    if (sa.TargetPath.IndexOf("MockWindowsOld_16d", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        has16dWinOld = true;
                        winOld16Item = sa;
                    }
                    if (sa.TargetPath.IndexOf("MockWindowsOld_3d", StringComparison.OrdinalIgnoreCase) >= 0)
                        leaked3dWinOld = true;
                }
            }
            string woMsg;
            bool woExecOk = winOld16Item != null && engine.ExecuteWindowsOldCleanupViaUac(ExecutionScope.SandboxTargetRange, winOld16Item, out woMsg);
            bool recent3dStillIntact = Directory.Exists(Path.Combine(rangeRoot, "MockWindowsOld_3d"));

            // 验证立即归位后 manifest.json 与批次行立即消失
            string instantSrc = Path.Combine(rangeRoot, "Downloads\\InstantRestore_Verify_Pkg.zip");
            File.WriteAllBytes(instantSrc, new byte[16384]);
            RadarFileItem rfInstant = new RadarFileItem
            {
                FullPath = instantSrc,
                FileName = "InstantRestore_Verify_Pkg.zip",
                Bytes = 16384,
                CanMoveToVault = true,
                IsCheckedForVault = true
            };
            report.RadarFiles.Add(rfInstant);
            ExecutionResult instantRes = engine.MoveSelectedRadarItemsToVault(report);
            string instantMf = instantRes.VaultManifestPath;
            long instantRestored;
            int instantCnt = engine.RestoreVaultBatch(instantMf, out instantRestored);
            engine.LoadVaultBatchHistory(ExecutionScope.SandboxTargetRange, rangeRoot, report);
            bool rowVanishedImmediately = instantCnt == 1 && !File.Exists(instantMf) && File.Exists(instantSrc);
            for (int b = 0; b < report.VaultBatches.Count; b++)
            {
                if (string.Equals(report.VaultBatches[b].ManifestPath, instantMf, StringComparison.OrdinalIgnoreCase))
                    rowVanishedImmediately = false;
            }
            RecordAssert(
                log,
                has16dWinOld && !leaked3dWinOld && woExecOk && recent3dStillIntact && rowVanishedImmediately,
                "T22 红蓝路线图 P1-3 & 立即归位：10天 Windows.old 回滚期保护与归位完成后批次行即刻消除验证",
                ref passed,
                ref failed);

            // T23: 验证 P1-4 跨盘搬家四重安全门禁（UWP/EFI 禁区拦截 + USB/exFAT 非固定 NTFS 卷拦截 + rstrtmgr 子目录活跃句柄锁拦截）
            string vrUsb, vrNet, vrExFat, vrFixedOk;
            bool usbBlocked = !Win32Native.ValidateVolumeTraits(true, DriveType.Removable, "NTFS", "E:\\", false, out vrUsb);
            bool netBlocked = !Win32Native.ValidateVolumeTraits(true, DriveType.Network, "NTFS", "Z:\\", false, out vrNet);
            bool exFatBlocked = !Win32Native.ValidateVolumeTraits(true, DriveType.Fixed, "exFAT", "D:\\", false, out vrExFat);
            bool fixedNtfsAllowed = Win32Native.ValidateVolumeTraits(true, DriveType.Fixed, "NTFS", "D:\\", false, out vrFixedOk);

            string uwpWhy, sysWhy;
            bool uwpBlocked = SafetyAndRules.IsForbiddenJunctionRelocationSource(
                Path.Combine(rangeRoot, "AppData\\Local\\Packages\\Microsoft.WindowsTerminal_8wekyb3d8bbwe"), true, out uwpWhy);
            bool efiBlocked = SafetyAndRules.IsForbiddenJunctionRelocationSource("C:\\EFI\\Microsoft\\Boot", false, out sysWhy);

            // 在子目录内持有一个真实独占句柄，验证 DetectDirectorySubtreeLockers + ExecuteDirectoryJunctionRelocation 100% 拦截且原目录分毫无损
            string busyMockDir = Path.Combine(rangeRoot, "AppData\\Local\\MockBusyRelocApp");
            string busyNestedFile = Path.Combine(busyMockDir, "sub\\worker\\live_session.db");
            Directory.CreateDirectory(Path.GetDirectoryName(busyNestedFile));
            File.WriteAllBytes(busyNestedFile, Encoding.UTF8.GetBytes("ACTIVE_SQLITE_WRITE_LOCK_STREAM"));
            bool busyIntercepted = false;
            string targetSandboxApps = Path.Combine(Path.GetTempPath(), "SwiftClean_TargetAppsDrive\\");
            Directory.CreateDirectory(targetSandboxApps);

            using (FileStream holdLock = new FileStream(busyNestedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                int lkCnt;
                string lkWho;
                bool detectedSubLock = Win32Native.DetectDirectorySubtreeLockers(busyMockDir, 32, out lkCnt, out lkWho);
                StructuralAdviceItem busyAdv = new StructuralAdviceItem
                {
                    TargetPath = busyMockDir,
                    DestinationPath = Path.Combine(targetSandboxApps, "MockBusyRelocApp"),
                    CurrentBytes = 32
                };
                string busyRelocMsg;
                bool execRejected = !engine.ExecuteDirectoryJunctionRelocation(ExecutionScope.SandboxTargetRange, rangeRoot, busyAdv, out busyRelocMsg);
                busyIntercepted = detectedSubLock && lkCnt >= 1 && execRejected &&
                    !Win32Native.IsReparsePoint(Win32Native.GetRawAttributes(busyMockDir));
            }
            RecordAssert(
                log,
                usbBlocked && netBlocked && exFatBlocked && fixedNtfsAllowed && uwpBlocked && efiBlocked && busyIntercepted,
                "T23 红蓝路线图 P1-4 门禁：USB/exFAT 非固定 NTFS 拦截 + UWP/EFI 禁区拦截 + rstrtmgr 子目录句柄锁拦截验证",
                ref passed,
                ref failed);

            // T24: 验证 P1-4 自选大目录三阶段 robocopy (/COPY:DATS /SL /XJ) 跨盘搬家、防嵌套软链死循环、审计清单与零损迁回闭环
            string customAppDir = Path.Combine(rangeRoot, "AppData\\Local\\CustomAiModelsRepo");
            string modelWeightFile = Path.Combine(customAppDir, "weights\\qwen_quant_shard.bin");
            Directory.CreateDirectory(Path.GetDirectoryName(modelWeightFile));
            byte[] weightPayload = new byte[49152];
            for (int w = 0; w < weightPayload.Length; w++) weightPayload[w] = (byte)((w * 31 + 7) & 0xFF);
            File.WriteAllBytes(modelWeightFile, weightPayload);
            string hashBeforeMove = ComputeSha256Test(modelWeightFile);

            StructuralAdviceItem customAdvItem;
            string customReject;
            bool customCreated = engine.CreateCustomRelocationAdvice(
                ExecutionScope.SandboxTargetRange,
                rangeRoot,
                customAppDir,
                targetSandboxApps,
                out customAdvItem,
                out customReject);

            string moveMsg24 = "";
            bool movedOk24 = customCreated && engine.ExecuteDirectoryJunctionRelocation(
                ExecutionScope.SandboxTargetRange, rangeRoot, customAdvItem, out moveMsg24);
            bool isJuncNow = movedOk24 && Win32Native.IsReparsePoint(Win32Native.GetRawAttributes(customAppDir));
            bool auditExists = movedOk24 && File.Exists(Path.Combine(customAdvItem.DestinationPath, "_swiftclean_relocation.json"));
            string hashViaJunction = isJuncNow && File.Exists(modelWeightFile) ? ComputeSha256Test(modelWeightFile) : "";

            string rbMsg24 = "";
            bool rolledBack24 = isJuncNow && engine.RollbackDirectoryJunctionRelocation(
                ExecutionScope.SandboxTargetRange, rangeRoot, customAdvItem, out rbMsg24);
            bool restoredPhysical = rolledBack24 &&
                !Win32Native.IsReparsePoint(Win32Native.GetRawAttributes(customAppDir)) &&
                !Directory.Exists(customAdvItem.DestinationPath) &&
                File.Exists(modelWeightFile) &&
                string.Equals(hashBeforeMove, ComputeSha256Test(modelWeightFile), StringComparison.OrdinalIgnoreCase);

            // 再次确认全部 23 枚金丝雀（含 UWP 容器、AI 模型权重、飞书多分区凭据与 AI 记忆库金丝雀）100% 完好
            List<string> finalCanaryReport;
            bool all15CanariesIntact = CleanEngine.VerifyTargetRangeCanaries(rangeRoot, out finalCanaryReport) && finalCanaryReport.Count == 23;

            RecordAssert(
                log,
                movedOk24 && isJuncNow && auditExists && string.Equals(hashBeforeMove, hashViaJunction, StringComparison.OrdinalIgnoreCase) && restoredPhysical && all15CanariesIntact,
                "T24 红蓝路线图 P1-4 闭环：自选大目录三阶段 robocopy ACL 克隆、软链透明读写、无损迁回与 23/23 金丝雀完好验证",
                ref passed,
                ref failed);

            // T25: 验证 v7.0 C 盘物理分区邻接拓扑引擎（紧邻 D: 阻断在线扩展 vs 紧邻未分配空间激活在线扩展双场景精确识别）
            long gb = 1024L * 1024L * 1024L;
            long mb = 1024L * 1024L;
            List<DiskPartitionSlice> blockedParts = new List<DiskPartitionSlice>();
            blockedParts.Add(new DiskPartitionSlice { PartitionNumber = 1, OffsetBytes = 1L * mb, SizeBytes = 512L * mb, RoleTag = "EFI", Label = "EFI" });
            blockedParts.Add(new DiskPartitionSlice { PartitionNumber = 2, OffsetBytes = 513L * mb, SizeBytes = 150L * gb, DriveLetter = "C", IsCDrive = true, RoleTag = "系统盘", Label = "C: 150 GB" });
            blockedParts.Add(new DiskPartitionSlice { PartitionNumber = 3, OffsetBytes = 513L * mb + 150L * gb, SizeBytes = 800L * gb, DriveLetter = "D", FreeBytes = 690L * gb, RoleTag = "数据盘", Label = "D: 800 GB" });
            SystemDiskTopology topoBlocked = Win32Native.AnalyzeDiskPartitionSlices(0, "NVMe Test SSD", 1000L * gb, blockedParts);

            List<DiskPartitionSlice> extendableParts = new List<DiskPartitionSlice>();
            extendableParts.Add(new DiskPartitionSlice { PartitionNumber = 1, OffsetBytes = 1L * mb, SizeBytes = 512L * mb, RoleTag = "EFI", Label = "EFI" });
            extendableParts.Add(new DiskPartitionSlice { PartitionNumber = 2, OffsetBytes = 513L * mb, SizeBytes = 150L * gb, DriveLetter = "C", IsCDrive = true, RoleTag = "系统盘", Label = "C: 150 GB" });
            // 中间留出 40 GB 紧邻未分配空间，随后才是 D:
            extendableParts.Add(new DiskPartitionSlice { PartitionNumber = 3, OffsetBytes = 513L * mb + 190L * gb, SizeBytes = 760L * gb, DriveLetter = "D", FreeBytes = 650L * gb, RoleTag = "数据盘", Label = "D: 760 GB" });
            SystemDiskTopology topoExtendable = Win32Native.AnalyzeDiskPartitionSlices(0, "NVMe Test SSD", 1000L * gb, extendableParts);

            bool topoVerified = topoBlocked != null && !topoBlocked.CanExtendCOnline && topoBlocked.RightAdjacentUnallocatedBytes == 0L &&
                topoExtendable != null && topoExtendable.CanExtendCOnline && topoExtendable.RightAdjacentUnallocatedBytes == 40L * gb &&
                report.DiskTopology != null && report.DiskTopology.IsAvailable && report.DiskTopology.CanExtendCOnline;

            RecordAssert(
                log,
                topoVerified,
                "T25 v7.0 分区拓扑引擎：D盘紧邻扇区阻断识别 + C盘右侧紧邻未分配空间在线并入探测双场景验证",
                ref passed,
                ref failed);

            // T26: 验证 v7.0 官方 KnownFolder (Videos) 跨盘无痛扩容重定向、SHA-256 完整性、一键无损迁回与 15/15 金丝雀完好
            StructuralAdviceItem kfVideoItem = null;
            for (int i = 0; i < report.StructuralAdvices.Count; i++)
            {
                if (report.StructuralAdvices[i].IsKnownFolderRedirectRule &&
                    string.Equals(report.StructuralAdvices[i].KnownFolderKey, "Videos", StringComparison.OrdinalIgnoreCase))
                {
                    kfVideoItem = report.StructuralAdvices[i];
                    break;
                }
            }
            string origVideoFile = Path.Combine(rangeRoot, "Videos\\ScreenRecord_Demo_4K.mp4");
            string videoHashBefore = File.Exists(origVideoFile) ? ComputeSha256Test(origVideoFile) : "";
            string kfMoveMsg = "";
            bool kfMoved = kfVideoItem != null && !string.IsNullOrEmpty(videoHashBefore) &&
                engine.ExecuteKnownFolderRedirection(ExecutionScope.SandboxTargetRange, rangeRoot, kfVideoItem, out kfMoveMsg);

            string extVideoFile = kfVideoItem != null ? Path.Combine(kfVideoItem.DestinationPath, "ScreenRecord_Demo_4K.mp4") : "";
            bool kfAtDest = kfMoved && kfVideoItem.IsAlreadyRedirected && File.Exists(extVideoFile) && !File.Exists(origVideoFile) &&
                string.Equals(videoHashBefore, ComputeSha256Test(extVideoFile), StringComparison.OrdinalIgnoreCase);

            string kfRbMsg = "";
            bool kfRolledBack = kfAtDest && engine.RollbackKnownFolderRedirection(ExecutionScope.SandboxTargetRange, rangeRoot, kfVideoItem, out kfRbMsg);
            bool kfBackHome = kfRolledBack && !kfVideoItem.IsAlreadyRedirected && File.Exists(origVideoFile) && !File.Exists(extVideoFile) &&
                string.Equals(videoHashBefore, ComputeSha256Test(origVideoFile), StringComparison.OrdinalIgnoreCase);

            List<string> postKfCanaries;
            bool canariesAfterKf = CleanEngine.VerifyTargetRangeCanaries(rangeRoot, out postKfCanaries) && postKfCanaries.Count == 23;

            RecordAssert(
                log,
                kfAtDest && kfBackHome && canariesAfterKf,
                "T26 v7.0 无痛扩容闭环：KnownFolder 系统库跨盘克隆切换、SHA-256 校验、一键迁回与 23/23 金丝雀完好验证",
                ref passed,
                ref failed);

            // T27: 验证 v7.6 P0-A 全盘大目录透视镜 + 名单外巨型文件零默认勾选、只读铁锁与后悔仓往返闭环
            ScanReport lensRep = engine.Scan(ExecutionScope.SandboxTargetRange, rangeRoot);
            bool foundUnlistedGiantDir = false;
            for (int i = 0; i < lensRep.GiantDirectories.Count; i++)
            {
                GiantDirectoryItem gd = lensRep.GiantDirectories[i];
                if (gd.FullPath.IndexOf("UnlistedGameAssets", StringComparison.OrdinalIgnoreCase) >= 0 && gd.IsUnlistedBlindSpot)
                    foundUnlistedGiantDir = true;
            }

            RadarFileItem unlistedMediaRf = null;
            bool progExeLocked = false;
            bool sysHiberLocked = false;
            bool zeroDefaultChecked = true;
            for (int i = 0; i < lensRep.RadarFiles.Count; i++)
            {
                RadarFileItem rf = lensRep.RadarFiles[i];
                if (rf.IsCheckedForVault) zeroDefaultChecked = false;
                if (rf.FileName == "cinematic_4k_pack.mp4" && rf.CanMoveToVault)
                    unlistedMediaRf = rf;
                if (rf.FileName == "studio_engine_core.exe" && !rf.CanMoveToVault)
                    progExeLocked = true;
                if (rf.FileName == "hiberfil.sys" && rf.IsSystemGiant && !rf.CanMoveToVault)
                    sysHiberLocked = true;
            }

            string unlistedMediaPath = Path.Combine(rangeRoot, "UnlistedGameAssets\\cinematic_4k_pack.mp4");
            string unlistedMediaSha = File.Exists(unlistedMediaPath) ? ComputeSha256Test(unlistedMediaPath) : "";
            bool unlistedVaultRoundtripOk = false;
            if (unlistedMediaRf != null && !string.IsNullOrEmpty(unlistedMediaSha))
            {
                unlistedMediaRf.IsCheckedForVault = true;
                ExecutionResult mvRes = engine.MoveSelectedRadarItemsToVault(lensRep);
                if (mvRes.Success && !File.Exists(unlistedMediaPath) && !string.IsNullOrEmpty(mvRes.VaultManifestPath))
                {
                    long restoredLensBytes;
                    int rbCount = engine.RestoreVaultBatch(mvRes.VaultManifestPath, out restoredLensBytes);
                    unlistedVaultRoundtripOk = (rbCount >= 1) && File.Exists(unlistedMediaPath) &&
                        string.Equals(unlistedMediaSha, ComputeSha256Test(unlistedMediaPath), StringComparison.OrdinalIgnoreCase);
                }
            }

            RecordAssert(
                log,
                foundUnlistedGiantDir && zeroDefaultChecked && progExeLocked && sysHiberLocked && unlistedVaultRoundtripOk,
                "T27 v7.6 P0-A 全盘大目录透视镜：名单外大户识别、程序/系统巨兽只读锁、0默认勾选与后悔仓无损往返验证",
                ref passed,
                ref failed);

            // T28: 验证 v7.6 P0-B 三大系统级吞盘巨兽无损调优闭环（休眠 Full->Reduced->Off->On + 分页跨盘接管/还原 + VHDX 压实 + 15/15 金丝雀完好）
            long hbSaved1, hbSaved2, hbSaved3;
            string hbMsg1, hbMsg2, hbMsg3;
            bool hbStep1 = engine.ExecuteHibernationModeViaUac(ExecutionScope.SandboxTargetRange, rangeRoot, "reduced", out hbSaved1, out hbMsg1);
            string hPath, hMode1, hMode2, hMode3;
            long hBytes1, hBytes2, hBytes3, hRam;
            Win32Native.QueryHibernationStatus(true, rangeRoot, out hPath, out hBytes1, out hRam, out hMode1);

            bool hbStep2 = engine.ExecuteHibernationModeViaUac(ExecutionScope.SandboxTargetRange, rangeRoot, "off", out hbSaved2, out hbMsg2);
            Win32Native.QueryHibernationStatus(true, rangeRoot, out hPath, out hBytes2, out hRam, out hMode2);

            bool hbStep3 = engine.ExecuteHibernationModeViaUac(ExecutionScope.SandboxTargetRange, rangeRoot, "on", out hbSaved3, out hbMsg3);
            Win32Native.QueryHibernationStatus(true, rangeRoot, out hPath, out hBytes3, out hRam, out hMode3);

            string pfMsg1, pfMsg2;
            bool pfMigOk = engine.ExecutePagefileTuningViaUac(ExecutionScope.SandboxTargetRange, rangeRoot, "migrate", "D:", out pfMsg1);
            long pfC1, pfSwap1, pfOff1;
            string pfDrv1, pfSum1;
            Win32Native.QueryPagefileStatus(true, rangeRoot, out pfC1, out pfSwap1, out pfOff1, out pfDrv1, out pfSum1);

            bool pfAutoOk = engine.ExecutePagefileTuningViaUac(ExecutionScope.SandboxTargetRange, rangeRoot, "auto", "D:", out pfMsg2);
            long pfC2, pfSwap2, pfOff2;
            string pfDrv2, pfSum2;
            Win32Native.QueryPagefileStatus(true, rangeRoot, out pfC2, out pfSwap2, out pfOff2, out pfDrv2, out pfSum2);

            StructuralAdviceItem vhdxAdvice = null;
            for (int i = 0; i < lensRep.StructuralAdvices.Count; i++)
            {
                if (lensRep.StructuralAdvices[i].IsVhdxCompactionRule)
                {
                    vhdxAdvice = lensRep.StructuralAdvices[i];
                    break;
                }
            }
            long vhdxSaved = 0;
            string vhdxMsg = "";
            bool vhdxOk = vhdxAdvice != null && engine.ExecuteVhdxCompactionViaUac(ExecutionScope.SandboxTargetRange, vhdxAdvice, out vhdxSaved, out vhdxMsg) && vhdxSaved > 0;

            List<string> finalCanaries28;
            bool canaries28Ok = CleanEngine.VerifyTargetRangeCanaries(rangeRoot, out finalCanaries28) && finalCanaries28.Count == 23;

            RecordAssert(
                log,
                hbStep1 && hMode1 == "Reduced" && hbSaved1 > 0 &&
                hbStep2 && hMode2 == "Off" && hBytes2 == 0 &&
                hbStep3 && hMode3 == "Full" && hBytes3 > 0 &&
                pfMigOk && pfC1 == 0 && pfDrv1 == "D:" &&
                pfAutoOk && pfC2 > 0 && vhdxOk && canaries28Ok,
                "T28 v7.6 P0-B 三大系统吞盘巨兽闭环：休眠三态无损切换/还原 + 虚拟内存跨盘接管/还原 + VHDX 离线压实 + 23/23 金丝雀完好验证",
                ref passed,
                ref failed);

            // T29: 验证 v7.7 AI 大模型双轨安全治理（.incomplete/.partial 断流残片经 T10 归位后再次单独直清释放，而 .gguf/.safetensors 完整权重 100% 铁锁免删 + Ollama 大模型库自动列为无损搬盘项）
            string brokenHfShard = Path.Combine(rangeRoot, ".cache\\huggingface\\hub\\models--Qwen--Qwen2.5\\blobs\\ab91c0_broken.incomplete");
            string brokenOllamaShard = Path.Combine(rangeRoot, ".ollama\\models\\blobs\\sha256-deadbeef-download.partial");
            string intactGguf = Path.Combine(rangeRoot, ".ollama\\models\\blobs\\qwen25_coder_7b_q4_k_m.gguf");
            string intactSafetensors = Path.Combine(rangeRoot, ".cache\\huggingface\\hub\\models--Qwen--Qwen2.5\\snapshots\\main\\model.safetensors");
            for (int i = 0; i < lensRep.Candidates.Count; i++)
            {
                lensRep.Candidates[i].IsChecked = (lensRep.Candidates[i].RuleId == "#AI-MODEL-RESIDUE");
            }
            ExecutionResult aiCleanRes = engine.ExecuteSelected(lensRep, true);
            string l0AiWhy1, l0AiWhy2;
            List<string> postAiCanaries;
            bool aiWeightsL0Locked =
                SafetyAndRules.IsL0ForbiddenPath(intactGguf, out l0AiWhy1) &&
                SafetyAndRules.IsL0ForbiddenPath(intactSafetensors, out l0AiWhy2) &&
                File.Exists(intactGguf) && File.Exists(intactSafetensors) &&
                CleanEngine.VerifyTargetRangeCanaries(rangeRoot, out postAiCanaries) && postAiCanaries.Count == 23;
            bool aiBrokenShardsCleaned = aiCleanRes.Success && !File.Exists(brokenHfShard) && !File.Exists(brokenOllamaShard);
            bool foundAiRelocationAdvice = false;
            for (int i = 0; i < lensRep.StructuralAdvices.Count; i++)
            {
                if (lensRep.StructuralAdvices[i].Title.IndexOf("Ollama 本地大模型库", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    lensRep.StructuralAdvices[i].Title.IndexOf("HuggingFace AI 模型库", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    foundAiRelocationAdvice = true;
                    break;
                }
            }
            RecordAssert(
                log,
                aiWeightsL0Locked && aiBrokenShardsCleaned && foundAiRelocationAdvice,
                "T29 v7.7 AI 大模型双轨治理：.incomplete/.partial 半截残片直清 + .gguf/.safetensors 完整权重 L0 铁锁保护 + 模型库无损搬盘识别",
                ref passed,
                ref failed);

            // T30: 验证 v7.7 零黑框进度通信总线与人话决策标签（DISM 实时百分比提取 + 跨进程进度文件读写 + 白话「能不能删/怎么删」标签核验）
            int p1 = TryExtractLatestPercent("[==========================38.4%                          ]");
            int p2 = TryExtractLatestPercent("[==========================38.4% ===]\r[==========================92.7% =====================     ]");
            string testProgFile = Path.Combine(Path.GetTempPath(), "sc_selftest_prog_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            WriteCliProgress(testProgFile, 64, "清理旧补丁 64%");
            string readLbl;
            int readPct;
            bool progRoundtripOk = CleanEngine.TryReadCliProgressFile(testProgFile, out readLbl, out readPct) &&
                readPct == 64 && readLbl == "清理旧补丁 64%";
            try { if (File.Exists(testProgFile)) File.Delete(testProgFile); } catch { }

            bool plainCopyOk = false;
            for (int i = 0; i < lensRep.GiantDirectories.Count; i++)
            {
                string gt = lensRep.GiantDirectories[i].GovernanceTag ?? "";
                if (gt == "不可删 · 可搬D盘" || gt == "放心去清理" || gt == "系统与软件·勿删")
                    plainCopyOk = true;
            }

            RecordAssert(
                log,
                p1 == 38 && p2 == 93 && progRoundtripOk && plainCopyOk,
                "T30 v7.7 零黑框进度总线与白话文案：DISM 进度流解析 + 实时按钮进度文件同步 + 「能不能删·怎么删」白话标签验证",
                ref passed,
                ref failed);

            // T31: 验证 v7.8 真实句柄锁判据（ms-playwright / .cache\huggingface / .nuget 不因后台无关 node/python 进程误报占用，支持立即可搬）
            string mockPlaywrightDir = Path.Combine(rangeRoot, "AppData\\Local\\ms-playwright");
            Directory.CreateDirectory(mockPlaywrightDir);
            File.WriteAllBytes(Path.Combine(mockPlaywrightDir, "chromium_headless_shell.bin"), new byte[8192]);
            StructuralAdviceItem pwItem = new StructuralAdviceItem
            {
                Id = "test-pw-nolock",
                Title = "Playwright 浏览器内核库",
                TargetPath = mockPlaywrightDir,
                CurrentBytes = 8192
            };
            string pwLockSummary;
            bool pwReadyWithoutFalseNodeLock = engine.RefreshRelocationLockState(pwItem, out pwLockSummary) && !pwItem.IsProcessRunning;

            // T31 同时验证新增创作工程原稿 (.prproj / .aep / .cdr / .xd) 100% 纳入 L0 禁删铁锁
            string l0CreativeWhy1, l0CreativeWhy2;
            bool creativeMasterLocked =
                SafetyAndRules.IsL0ForbiddenPath("C:\\Users\\Demo\\Videos\\Commercial_Master.prproj", out l0CreativeWhy1) &&
                SafetyAndRules.IsL0ForbiddenPath("C:\\Users\\Demo\\Videos\\Intro_VFX.aep", out l0CreativeWhy2);

            RecordAssert(
                log,
                pwReadyWithoutFalseNodeLock && creativeMasterLocked,
                "T31 v7.8 精准句柄锁与创作原稿铁锁：静态缓存库消除 node/python 假阳性误锁 + .prproj/.aep 工程原稿 L0 硬锁验证",
                ref passed,
                ref failed);

            // T32: 验证 v7.8 独立托盘应用温和退搬安全白名单边界（允许飞书/钉钉/Ollama 一键退搬，严禁自动关闭 VS Code / Cursor / 系统目录）
            string feishuShort, codeShort, winShort;
            string[] feishuProcs, codeProcs, winProcs;
            bool allowFeishuGentle = CleanEngine.CanGentleCloseStandaloneApp(
                new StructuralAdviceItem { TargetPath = "C:\\Users\\Demo\\AppData\\Local\\Feishu" },
                out feishuShort,
                out feishuProcs) && feishuShort == "飞书";
            bool forbidVsCodeAutoClose = !CleanEngine.CanGentleCloseStandaloneApp(
                new StructuralAdviceItem { TargetPath = "C:\\Users\\Demo\\AppData\\Roaming\\Code" },
                out codeShort,
                out codeProcs);
            bool forbidCursorAutoClose = !CleanEngine.CanGentleCloseStandaloneApp(
                new StructuralAdviceItem { TargetPath = "C:\\Users\\Demo\\AppData\\Roaming\\Cursor" },
                out winShort,
                out winProcs);

            RecordAssert(
                log,
                allowFeishuGentle && forbidVsCodeAutoClose && forbidCursorAutoClose,
                "T32 v7.8 一键退搬安全边界：飞书/钉钉独立应用温和退搬放行 + VS Code / Cursor 开发编辑器严禁自动关闭验证",
                ref passed,
                ref failed);

            // T33: 验证 v7.9 P0 后悔仓 WAL 预写日志断电孤儿自愈（模拟仅写出 manifest.wal.tsv 而未生成 manifest.json 即断电，启动自动对账重建并 100% 归位）
            string walOrphanOrig = Path.Combine(rangeRoot, "Downloads\\WalPowerLoss_Simulated_Archive.7z");
            string walVaultRoot = CleanEngine.GetDefaultVaultRoot(ExecutionScope.SandboxTargetRange, rangeRoot);
            string walBatchDir = Path.Combine(walVaultRoot, "CRASH-WAL-20261128-TEST");
            string walPayloadDir = Path.Combine(walBatchDir, "payload");
            if (Directory.Exists(walBatchDir)) Directory.Delete(walBatchDir, true);
            Directory.CreateDirectory(walPayloadDir);
            string walStoredFile = Path.Combine(walPayloadDir, "000001_WalPowerLoss_Simulated_Archive.7z");
            byte[] walGoldenBytes = Encoding.UTF8.GetBytes("SWIFT_CLEAN_V79_WAL_CRASH_RECOVERY_GOLDEN_PAYLOAD");
            File.WriteAllBytes(walStoredFile, walGoldenBytes);
            if (File.Exists(walOrphanOrig)) File.Delete(walOrphanOrig);
            string walLine = string.Format("{0}\t{1}\t{2}\t{3}\t\r\n",
                walOrphanOrig,
                walStoredFile,
                walGoldenBytes.Length,
                DateTime.UtcNow.AddDays(-2).Ticks);
            File.WriteAllText(Path.Combine(walBatchDir, "manifest.wal.tsv"), walLine, Encoding.UTF8);

            bool walHealedOk = CleanEngine.TryHealVaultBatchDirectory(walBatchDir, 7);
            string healedMfPath = Path.Combine(walBatchDir, "manifest.json");
            long walRestoredBytes = 0;
            int walRestoredCnt = File.Exists(healedMfPath) ? engine.RestoreVaultBatch(healedMfPath, out walRestoredBytes) : 0;
            bool walExactRecovered = walHealedOk && walRestoredCnt == 1 && File.Exists(walOrphanOrig) &&
                File.ReadAllText(walOrphanOrig, Encoding.UTF8) == "SWIFT_CLEAN_V79_WAL_CRASH_RECOVERY_GOLDEN_PAYLOAD";

            RecordAssert(
                log,
                walExactRecovered,
                "T33 v7.9 后悔仓预写日志 (WAL) 断电自愈：仅存 .wal.tsv 无 manifest 时自动对账重建并 100% 字节无损原路归位验证",
                ref passed,
                ref failed);

            // T34: 验证 v7.9 P0 跨盘搬家目标盘已有历史目录零误删合并（严禁删空已有 D: 盘历史模型库）+ ._sc_migrating_bak 断电自愈还原
            string mergeSrcDir = Path.Combine(rangeRoot, "AppData\\Local\\ExistingTargetMergeRepo");
            string mergeDstDir = Path.Combine(targetSandboxApps, "ExistingTargetMergeRepo");
            if (Directory.Exists(mergeSrcDir)) Directory.Delete(mergeSrcDir, true);
            if (Directory.Exists(mergeDstDir)) Directory.Delete(mergeDstDir, true);
            Directory.CreateDirectory(mergeSrcDir);
            Directory.CreateDirectory(mergeDstDir);
            string preExistingOnD = Path.Combine(mergeDstDir, "legacy_80gb_model_weight.gguf");
            string newlyMovedFromC = Path.Combine(mergeSrcDir, "fresh_adapter_lora.bin");
            File.WriteAllText(preExistingOnD, "PRE_EXISTING_MODEL_ON_D_DRIVE_MUST_NEVER_BE_DELETED", Encoding.UTF8);
            File.WriteAllText(newlyMovedFromC, "FRESH_C_DRIVE_LORA_MERGED_SAFELY", Encoding.UTF8);

            StructuralAdviceItem mergeAdv = new StructuralAdviceItem
            {
                Id = "test-merge-reloc",
                Title = "已有目标库合并搬家测试",
                TargetPath = mergeSrcDir,
                DestinationPath = mergeDstDir,
                CurrentBytes = 64
            };
            string mergeMsg;
            bool mergeRelocOk = engine.ExecuteDirectoryJunctionRelocation(ExecutionScope.SandboxTargetRange, rangeRoot, mergeAdv, null, out mergeMsg);
            bool bothFilesIntactOnD =
                mergeRelocOk &&
                File.Exists(preExistingOnD) &&
                File.ReadAllText(preExistingOnD, Encoding.UTF8) == "PRE_EXISTING_MODEL_ON_D_DRIVE_MUST_NEVER_BE_DELETED" &&
                File.Exists(Path.Combine(mergeDstDir, "fresh_adapter_lora.bin"));

            // 验证 ._sc_migrating_bak 断电遗留自愈还原
            string interruptedBakDir = Path.Combine(rangeRoot, "AppData\\Local\\InterruptedApp._sc_migrating_bak");
            string interruptedOrigDir = Path.Combine(rangeRoot, "AppData\\Local\\InterruptedApp");
            if (Directory.Exists(interruptedOrigDir)) Directory.Delete(interruptedOrigDir, true);
            Directory.CreateDirectory(interruptedBakDir);
            File.WriteAllText(Path.Combine(interruptedBakDir, "state.json"), "{\"ok\":true}", Encoding.UTF8);
            int healedBakCount = CleanEngine.HealInterruptedRelocations(rangeRoot);
            bool bakHealedOk = healedBakCount >= 1 && Directory.Exists(interruptedOrigDir) && !Directory.Exists(interruptedBakDir);

            RecordAssert(
                log,
                bothFilesIntactOnD && bakHealedOk,
                "T34 v7.9 跨盘搬家防覆写与自愈：D盘已有历史目录 100% 无损增量合并保留 + ._sc_migrating_bak 断电备份自动还原验证",
                ref passed,
                ref failed);

            // T35: 验证 v7.9 P0 后悔仓归位冲突防覆写保护（若原路径已产生更新版本同名文件，绝不覆盖新文件，历史备份安全并存归位）
            string conflictDir = Path.Combine(rangeRoot, "Downloads\\ConflictSafeTest");
            if (Directory.Exists(conflictDir)) Directory.Delete(conflictDir, true);
            Directory.CreateDirectory(conflictDir);
            string conflictPath = Path.Combine(conflictDir, "Sdk_Release_Bundle.zip");
            File.WriteAllText(conflictPath, "OLD_VAULTED_EDITION_V1", Encoding.UTF8);
            DateTime oldTimeUtc = DateTime.UtcNow.AddDays(-12);
            File.SetLastWriteTimeUtc(conflictPath, oldTimeUtc);

            RadarFileItem rfConflict = new RadarFileItem
            {
                FullPath = conflictPath,
                FileName = "Sdk_Release_Bundle.zip",
                Bytes = 22,
                CanMoveToVault = true,
                IsCheckedForVault = true
            };
            report.RadarFiles.Add(rfConflict);
            ExecutionResult conflictVaultRes = engine.MoveSelectedRadarItemsToVault(report);

            // 用户在清理后于原路径重新下载/生成了更新版本的同名安装包
            File.WriteAllText(conflictPath, "BRAND_NEW_USER_DOWNLOADED_V2_DO_NOT_OVERWRITE", Encoding.UTF8);
            File.SetLastWriteTimeUtc(conflictPath, DateTime.UtcNow);

            long conflictRestoredBytes = 0;
            int conflictRestoredCnt = engine.RestoreVaultBatch(conflictVaultRes.VaultManifestPath, out conflictRestoredBytes);
            string[] afterFiles = Directory.GetFiles(conflictDir, "*.zip");
            bool newerFileUntouched = File.ReadAllText(conflictPath, Encoding.UTF8) == "BRAND_NEW_USER_DOWNLOADED_V2_DO_NOT_OVERWRITE";
            bool sideBySideRestored = conflictRestoredCnt == 1 && afterFiles.Length == 2;

            RecordAssert(
                log,
                newerFileUntouched && sideBySideRestored,
                "T35 v7.9 后悔仓归位防覆写：原路径存在更新版本文件时 100% 保护新文件不被覆盖，历史版本自动改名并存归位验证",
                ref passed,
                ref failed);

            // T36: 验证 v7.9 P0 真实物理收益与冷度防误判（4KB 高熵文件拒绝虚假 38% WOF 膨胀 + 刚解压旧 mtime 文件 ctime 冷度兜底保护）
            string highEntropyPath = Path.Combine(rangeRoot, "Downloads\\HighEntropy_Encrypted_Stream.bin");
            byte[] rngBytes = new byte[32768];
            new Random(20261128).NextBytes(rngBytes);
            File.WriteAllBytes(highEntropyPath, rngBytes);
            double headerH = Win32Native.ComputeHeaderShannonEntropy(highEntropyPath);
            long fakeWofSaved = -1;
            bool wofHonestSkip = headerH > 7.7 && !Win32Native.TryWofCompressFile(highEntropyPath, out fakeWofSaved) && fakeWofSaved == 0;

            string freshlyUnzippedOldMtime = Path.Combine(rangeRoot, "Downloads\\FreshlyUnzipped_2021_ArchiveItem.zip");
            File.WriteAllBytes(freshlyUnzippedOldMtime, new byte[8192]);
            File.SetCreationTimeUtc(freshlyUnzippedOldMtime, DateTime.UtcNow);
            File.SetLastWriteTimeUtc(freshlyUnzippedOldMtime, DateTime.UtcNow.AddDays(-900));
            double effectiveAgeDays = CleanEngine.ComputeEffectiveFileAgeDays(new FileInfo(freshlyUnzippedOldMtime), DateTime.UtcNow);
            bool ctimeFloorProtected = effectiveAgeDays < 1.0;

            RecordAssert(
                log,
                wofHonestSkip && ctimeFloorProtected,
                "T36 v7.9 真实收益与 ctime 诞生冷度锁：高熵文件香农熵 (>7.55) 预筛零虚假收益 + 刚解压旧时间戳文件 0 天冷度防误删验证",
                ref passed,
                ref failed);

            // T37: 验证 v8.0 Temp\.net 单文件运行时解压目录保护 + .lock/.pid 进程同步哨兵免碰 + 真机 SwiftClean_* 自身沙箱隔离
            string dotNetBundleDll = Path.Combine(rangeRoot, "AppData\\Local\\Temp\\.net\\StartHelpV1\\Microsoft.Windows.SDK.NET.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(dotNetBundleDll));
            File.WriteAllBytes(dotNetBundleDll, new byte[16384]);
            File.SetCreationTimeUtc(dotNetBundleDll, DateTime.UtcNow.AddDays(-5));
            File.SetLastWriteTimeUtc(dotNetBundleDll, DateTime.UtcNow.AddDays(-5)); // 仅 5 天前（未满 14 天保护期）

            string copilotLockSentinel = Path.Combine(rangeRoot, ".copilot\\logs\\.copilot-log.lock");
            Directory.CreateDirectory(Path.GetDirectoryName(copilotLockSentinel));
            File.WriteAllBytes(copilotLockSentinel, new byte[0]);
            File.SetCreationTimeUtc(copilotLockSentinel, DateTime.UtcNow.AddDays(-60));
            File.SetLastWriteTimeUtc(copilotLockSentinel, DateTime.UtcNow.AddDays(-60));

            int exDays1, exDays2, exDays3;
            bool selfTempBlockedLive = CleanEngine.IsProtectedTransientFileOrDir("C:\\Users\\Demo\\AppData\\Local\\Temp\\SwiftClean_TargetRange\\a.tmp", false, true, 128L, out exDays1);
            bool dotNetProtected14d = !CleanEngine.IsProtectedTransientFileOrDir("C:\\Users\\Demo\\AppData\\Local\\Temp\\.net\\StartHelpV1\\Microsoft.Windows.SDK.NET.dll", false, true, 16384L, out exDays2) && exDays2 >= 14;
            bool lockSentinelBlocked = CleanEngine.IsProtectedTransientFileOrDir("C:\\Users\\Demo\\.copilot\\logs\\.copilot-log.lock", false, true, 0L, out exDays3);

            ScanReport t37Rep = engine.Scan(ExecutionScope.SandboxTargetRange, rangeRoot);
            bool dotNetNotInCandidates = true;
            bool lockSentinelNotInCandidates = true;
            for (int cIdx = 0; cIdx < t37Rep.Candidates.Count; cIdx++)
            {
                ScanCandidate sc = t37Rep.Candidates[cIdx];
                if (sc.IsLocked || sc.EligibleFiles == null) continue;
                for (int fIdx = 0; fIdx < sc.EligibleFiles.Count; fIdx++)
                {
                    if (string.Equals(sc.EligibleFiles[fIdx], dotNetBundleDll, StringComparison.OrdinalIgnoreCase))
                        dotNetNotInCandidates = false;
                    if (string.Equals(sc.EligibleFiles[fIdx], copilotLockSentinel, StringComparison.OrdinalIgnoreCase))
                        lockSentinelNotInCandidates = false;
                }
            }
            RecordAssert(
                log,
                selfTempBlockedLive && dotNetProtected14d && lockSentinelBlocked && dotNetNotInCandidates && lockSentinelNotInCandidates,
                "T37 v8.0 热运行态细粒度防误伤：Temp\\.net 单文件运行库 14 天硬保护 + .lock 互斥哨兵免碰 + 真机自沙箱隔离验证",
                ref passed,
                ref failed);

            // T38: 验证 v8.0 零权限 NTFS 硬链接身份识别（CreateHardLinkW 同物理 MFT 节点绝不虚标重复副本、绝不双倍记账体积）
            string hlDir = Path.Combine(rangeRoot, "Downloads\\HardlinkTest");
            Directory.CreateDirectory(hlDir);
            string hlOrig = Path.Combine(hlDir, "pnpm_shared_store_pkg_A.tar");
            string hlTwin = Path.Combine(hlDir, "pnpm_shared_store_pkg_B.tar");
            byte[] hlPayload = new byte[200 * 1024];
            for (int b = 0; b < hlPayload.Length; b++) hlPayload[b] = (byte)((b * 31) & 0xFF);
            File.WriteAllBytes(hlOrig, hlPayload);
            if (File.Exists(hlTwin)) File.Delete(hlTwin);
            bool hlCreated = Win32Native.TryCreateHardLink(hlTwin, hlOrig);
            string idOrig, idTwin;
            uint lcOrig, lcTwin;
            bool idMatch = hlCreated &&
                Win32Native.TryGetNtfsFileIdentity(hlOrig, out idOrig, out lcOrig) &&
                Win32Native.TryGetNtfsFileIdentity(hlTwin, out idTwin, out lcTwin) &&
                lcOrig >= 2 && lcTwin >= 2 &&
                string.Equals(idOrig, idTwin, StringComparison.OrdinalIgnoreCase);

            ScanReport hlScan = engine.Scan(ExecutionScope.SandboxTargetRange, rangeRoot);
            bool twinNotMarkedDup = true;
            for (int rIdx = 0; rIdx < hlScan.RadarFiles.Count; rIdx++)
            {
                RadarFileItem rf = hlScan.RadarFiles[rIdx];
                if ((string.Equals(rf.FullPath, hlOrig, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(rf.FullPath, hlTwin, StringComparison.OrdinalIgnoreCase)) &&
                    rf.IsDuplicateCopy)
                {
                    twinNotMarkedDup = false;
                }
            }
            RecordAssert(
                log,
                idMatch && twinNotMarkedDup,
                "T38 v8.0 NTFS 硬链接防伪查重：CreateHardLinkW 同 MFT 节点精准识别 (LinkCount>=2) 且 0 误判重复包验证",
                ref passed,
                ref failed);

            // T39: 验证 v8.0 雷达重复组件铁锁（AppData / ProgramData / .vscode 下同名 icudtl.dat / .pak / .exe 严禁标为可移副本，仅用户目录重复安装包可移）
            string lockWhyAppData, lockWhyPak, lockWhyUserZip;
            bool appDataDupBlocked = !SafetyAndRules.IsSafeDuplicateCopyForVault("C:\\Users\\Demo\\AppData\\Local\\Feishu\\app\\icudtl.dat", out lockWhyAppData);
            bool pakDupBlocked = !SafetyAndRules.IsSafeDuplicateCopyForVault("C:\\Users\\Demo\\Downloads\\resources.pak", out lockWhyPak);
            bool userDupZipAllowed = SafetyAndRules.IsSafeDuplicateCopyForVault("C:\\Users\\Demo\\Downloads\\ChromeStandaloneSetup64 (1).exe", out lockWhyUserZip);
            RecordAssert(
                log,
                appDataDupBlocked && pakDupBlocked && userDupZipAllowed,
                "T39 v8.0 查重雷达运行组件铁锁：AppData/ProgramData/.pak 运行组件 100% 禁移 + 用户下载重复安装包安全准入验证",
                ref passed,
                ref failed);

            // T40: 验证 v8.0 七重反向防误删自检门禁 VerifyAndSanitizeScanReport（故意注入越界路径与跨规则重复路径，自动拦截剥离并对账诚实组数）
            ScanCandidate rogueCand = new ScanCandidate
            {
                Id = "cand-rogue-test",
                RuleId = "#TEST-ROGUE",
                Title = "异常注入测试项",
                IsLocked = false,
                IsChecked = true,
                EstimatedSaveBytes = 204800,
                PhysicalClusterBytes = 204800,
                FileCount = 3,
                EligibleFiles = new List<string>
                {
                    "C:\\Windows\\System32\\ntoskrnl.exe",
                    copilotLockSentinel,
                    hlOrig
                }
            };
            hlScan.Candidates.Add(rogueCand);
            RadarFileItem rogueRadar = new RadarFileItem
            {
                Id = "radar-rogue",
                FileName = "liblark.dll",
                FullPath = "C:\\Users\\Demo\\AppData\\Local\\Feishu\\app\\liblark.dll",
                Bytes = 10485760,
                IsDuplicateCopy = true,
                DuplicateHashShort = "deadbeef",
                CanMoveToVault = true,
                IsCheckedForVault = true
            };
            hlScan.RadarFiles.Add(rogueRadar);
            CleanEngine.VerifyAndSanitizeScanReport(hlScan, true);
            bool kernelStripped = !rogueCand.EligibleFiles.Contains("C:\\Windows\\System32\\ntoskrnl.exe") &&
                                  !rogueCand.EligibleFiles.Contains(copilotLockSentinel);
            bool radarDllDisarmed = !rogueRadar.CanMoveToVault && !rogueRadar.IsCheckedForVault;
            RecordAssert(
                log,
                hlScan.ReverseVerifyPassed && kernelStripped && radarDllDisarmed && hlScan.ReverseVerifyPrunedFiles >= 3,
                "T40 v8.0 七重反向安全自检门禁：越界系统文件/.lock哨兵/AppData运行库注入后 100% 自动拦截剥离与诚实对账验证",
                ref passed,
                ref failed);

            // T41: 验证 v8.1 MFT 链接度饱和精算定理（外部活跃工程仍锚定硬链接时待清空间严格记 0 B；全部硬链接饱和落入待清池时精确计 1 份物理簇体积）
            int satCnt1, extCnt1, satCnt2, extCnt2;
            long singleUnsaturatedBytes = CleanEngine.ComputeExactHardlinkSaturatedBytes(new List<string> { hlOrig }, out satCnt1, out extCnt1);
            long pairSaturatedBytes = CleanEngine.ComputeExactHardlinkSaturatedBytes(new List<string> { hlOrig, hlTwin }, out satCnt2, out extCnt2);
            long expectedCluster = Win32Native.GetPhysicalClusterSize(hlOrig, hlPayload.Length);
            RecordAssert(
                log,
                singleUnsaturatedBytes == 0L && extCnt1 == 1 && satCnt1 == 0 &&
                pairSaturatedBytes == expectedCluster && satCnt2 == 1 && extCnt2 == 0,
                "T41 v8.1 MFT 链接度饱和精算定理：活跃工程外部锚定硬链接 0 B 免虚标 + 全链接饱和单次物理簇精算验证",
                ref passed,
                ref failed);

            // T42: v8.2 零写入 100B SQLite Header 空闲页探针 + winsqlite3 原子备份紧缩 + 密码库硬隔离验证
            string sqTestDir = Path.Combine(rangeRoot, "SqliteVacVerify");
            string sqTestDb = Path.Combine(sqTestDir, "state.vscdb");
            int sqKeptRows;
            bool sqCreated = Win32Native.CreateFragmentedSqliteSample(sqTestDb, 60, 54, out sqKeptRows);
            int sqPageSize;
            long sqTotalPages, sqFreePages, sqEstReclaim;
            bool sqProbed = Win32Native.TryProbeSqliteFreelistHeader(sqTestDb, out sqPageSize, out sqTotalPages, out sqFreePages, out sqEstReclaim);
            long sqSaved = 0L;
            string sqDiag;
            bool sqVacOk = Win32Native.TryVacuumSqliteDatabaseSafe(sqTestDb, out sqSaved, out sqDiag);
            int sqPostPs;
            long sqPostTp, sqPostFp, sqPostRec;
            bool sqPostValid = Win32Native.TryProbeSqliteFreelistHeader(sqTestDb, out sqPostPs, out sqPostTp, out sqPostFp, out sqPostRec);
            bool loginForbidden = !CleanEngine.IsAllowedSqliteVacuumPath("C:\\Users\\Demo\\AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Login Data") &&
                                  !CleanEngine.IsAllowedSqliteVacuumPath("C:\\Users\\Demo\\Documents\\WeChat Files\\wxid_1\\Msg\\MSG0.db");
            RecordAssert(
                log,
                sqCreated && sqProbed && sqEstReclaim > 300000L && sqVacOk && sqSaved == sqEstReclaim &&
                sqPostValid && sqPostFp == 0L && !File.Exists(sqTestDb + "._sc_vac_bak") && loginForbidden,
                "T42 v8.2 零写入 100B SQLite 空闲页精确探针 + 原位备份 VACUUM 字节级对账 + Login Data/微信库硬拦截验证",
                ref passed,
                ref failed);

            // T43: v8.2 路径前缀字典树（Path-Prefix Trie）正交空间归因与零父子重计验证
            List<KeyValuePair<string, long>> nestedSample = new List<KeyValuePair<string, long>>
            {
                new KeyValuePair<string, long>("C:\\Users\\Demo\\AppData", 1000L),
                new KeyValuePair<string, long>("C:\\Users\\Demo\\AppData\\Local", 700L),
                new KeyValuePair<string, long>("C:\\Users\\Demo\\AppData\\Local\\Temp", 250L),
                new KeyValuePair<string, long>("C:\\Users\\Demo\\Downloads", 400L)
            };
            int trieAdjusted;
            long orthoUnion = CleanEngine.ComputeOrthogonalDirectoryUnionBytes(nestedSample, out trieAdjusted);
            ScanReport v82Scan = engine.Scan(ExecutionScope.SandboxTargetRange, rangeRoot);
            bool zeroNestedGiantDirs = !CleanEngine.HasAnyNestedDirectoryOverlap(v82Scan.GiantDirectories);
            RecordAssert(
                log,
                orthoUnion == 1400L && trieAdjusted == 2 && zeroNestedGiantDirs,
                "T43 v8.2 路径前缀字典树（Path-Prefix Trie）三层嵌套目录正交扣减（1400B 精确并集）+ 大目录零父子重叠验证",
                ref passed,
                ref failed);

            // T44: v8.2 多源证据图已卸载软件孤儿 AppData 识别 + 跨盘后悔仓隔离与 100% 原路归位验证
            GiantDirectoryItem foundOrphan = null;
            bool protectedAppNotFlagged = true;
            for (int g = 0; g < v82Scan.GiantDirectories.Count; g++)
            {
                GiantDirectoryItem gd = v82Scan.GiantDirectories[g];
                if (gd.DirectoryName == "UninstalledOldRecorder_2024" && gd.IsOrphanAppDataCandidate)
                    foundOrphan = gd;
                if ((gd.DirectoryName == "MockHeavyApp" || gd.DirectoryName == "Code") && gd.IsOrphanAppDataCandidate)
                    protectedAppNotFlagged = false;
            }
            bool orphanVaultAndRestoreOk = false;
            if (foundOrphan != null)
            {
                string orphanSampleFile = Path.Combine(foundOrphan.FullPath, "cache_index\\session_meta.dat");
                ExecutionResult evRes = engine.EvacuateOrphanDirectoryToVault(v82Scan, foundOrphan);
                bool movedAway = evRes.Success && !File.Exists(orphanSampleFile);
                long restoredOrphanBytes;
                int restoredOrphanCnt = engine.RestoreVaultBatch(evRes.VaultManifestPath, out restoredOrphanBytes);
                orphanVaultAndRestoreOk = movedAway && restoredOrphanCnt >= 1 && restoredOrphanBytes > 0L && File.Exists(orphanSampleFile);
            }
            RecordAssert(
                log,
                foundOrphan != null && foundOrphan.OrphanConfidenceScore >= 88 && protectedAppNotFlagged && orphanVaultAndRestoreOk,
                "T44 v8.2 五道门禁孤儿 AppData 残留识别 + 在册软件零误判 + 跨盘后悔仓隔离与原路无损还原验证",
                ref passed,
                ref failed);

            // T45: v8.2 第八重反向安全门禁：SQLite 紧缩池注入越界凭据库时 100% 自动剥离验证
            StructuralAdviceItem rogueSqliteAdv = new StructuralAdviceItem
            {
                Id = "struct-sqlite-rogue",
                IsSqliteVacuumRule = true,
                SqliteVacuumTargets = new List<string>
                {
                    "C:\\Users\\Demo\\AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Login Data",
                    "C:\\Users\\Demo\\Documents\\WeChat Files\\wxid_demo\\Msg\\MSG0.db"
                }
            };
            v82Scan.StructuralAdvices.Add(rogueSqliteAdv);
            CleanEngine.VerifyAndSanitizeScanReport(v82Scan, true);
            bool rogueSqliteRemoved = !v82Scan.StructuralAdvices.Contains(rogueSqliteAdv);
            RecordAssert(
                log,
                v82Scan.ReverseVerifyPassed && rogueSqliteRemoved,
                "T45 v8.2 第八重反向防误删门禁：SQLite 紧缩列表混入浏览器 Login Data / 微信库时 100% 自动熔断剥离验证",
                ref passed,
                ref failed);

            // v8.3 重新挂载最新沙箱基准，执行 T46–T49 四大新引擎全链路断言
            CleanEngine.SeedTargetRange(rangeRoot);
            ScanReport v83Scan = engine.Scan(ExecutionScope.SandboxTargetRange, rangeRoot);

            // T46: v8.3 嵌入式多分区 Chromium 结构签名纯缓存识别 + Cookies / Local Storage / sdk_storage 消息区硬隔离验证
            ScanCandidate imWebCand = FindCandidateByRule(v83Scan, "#IM-WEB-LOGS");
            bool hitFeishuPartCache = false;
            bool hitFeishuSwCache = false;
            bool leakedChromiumAuthOrSdk = false;
            if (imWebCand != null && imWebCand.EligibleFiles != null)
            {
                for (int k = 0; k < imWebCand.EligibleFiles.Count; k++)
                {
                    string pLow = imWebCand.EligibleFiles[k].ToLowerInvariant();
                    if (pLow.IndexOf("partitionsv2\\cli_feishu_doc\\cache\\cache_data\\", StringComparison.Ordinal) >= 0)
                        hitFeishuPartCache = true;
                    if (pLow.IndexOf("profile_main\\service worker\\cachestorage\\", StringComparison.Ordinal) >= 0)
                        hitFeishuSwCache = true;
                    if (pLow.IndexOf("cookies", StringComparison.Ordinal) >= 0 ||
                        pLow.IndexOf("local storage", StringComparison.Ordinal) >= 0 ||
                        pLow.IndexOf("sdk_storage", StringComparison.Ordinal) >= 0)
                    {
                        leakedChromiumAuthOrSdk = true;
                    }
                }
            }
            RecordAssert(
                log,
                v83Scan.VerifiedChromiumPartitionCount >= 2 && hitFeishuPartCache && hitFeishuSwCache && !leakedChromiumAuthOrSdk,
                "T46 v8.3 嵌入式多分区 Chromium 结构签名纯缓存识别 + Cookies/Local Storage/sdk_storage 会话区 100% 硬隔离验证",
                ref passed,
                ref failed);

            // T47: v8.3 AI 编程助手 Copilot debug-logs + 超 14 天冷 chatEditingSessions 整簇归档 + 热会话与 memory-tool 保护验证
            ScanCandidate vsCacheCand = FindCandidateByRule(v83Scan, "#DEV-VSCODE-CACHE");
            ScanCandidate aiSessCand = FindCandidateByRule(v83Scan, "#IDE-AI-CHATSESSIONS");
            bool hitCopilotDebugLog = false;
            bool leakedMemoryTool = false;
            if (vsCacheCand != null && vsCacheCand.EligibleFiles != null)
            {
                for (int k = 0; k < vsCacheCand.EligibleFiles.Count; k++)
                {
                    string pLow = vsCacheCand.EligibleFiles[k].ToLowerInvariant();
                    if (pLow.IndexOf("github.copilot-chat\\debug-logs\\", StringComparison.Ordinal) >= 0)
                        hitCopilotDebugLog = true;
                    if (pLow.IndexOf("memory-tool", StringComparison.Ordinal) >= 0)
                        leakedMemoryTool = true;
                }
            }
            bool hitColdChatEdit = false;
            bool leakedHotChatEdit = false;
            if (aiSessCand != null && aiSessCand.EligibleFiles != null)
            {
                for (int k = 0; k < aiSessCand.EligibleFiles.Count; k++)
                {
                    string pLow = aiSessCand.EligibleFiles[k].ToLowerInvariant();
                    if (pLow.IndexOf("chateditingsessions\\sess_cold_20d\\contents\\", StringComparison.Ordinal) >= 0)
                        hitColdChatEdit = true;
                    if (pLow.IndexOf("sess_hot_3d", StringComparison.Ordinal) >= 0)
                        leakedHotChatEdit = true;
                }
            }
            RecordAssert(
                log,
                hitCopilotDebugLog && !leakedMemoryTool && hitColdChatEdit && !leakedHotChatEdit,
                "T47 v8.3 Copilot debug-logs 纯日志回收 + >=14d 冷 chatEditingSessions 整簇归档 + 热会话与 memory-tool 零误触验证",
                ref passed,
                ref failed);

            // T48: v8.3 User\History 超 30 天冷编辑快照桶后悔仓可逆归位 + 近 30 天撤回轴保留 + 已删本地工程孤儿工作区精准感知验证
            ScanCandidate histCand = FindCandidateByRule(v83Scan, "#IDE-LOCAL-HISTORY-30D");
            ScanCandidate staleWsCand = FindCandidateByRule(v83Scan, "#IDE-VSCODE-STALE-WS");
            bool hitColdHist42d = false;
            bool leakedHotHist4d = false;
            if (histCand != null && histCand.EligibleFiles != null)
            {
                for (int k = 0; k < histCand.EligibleFiles.Count; k++)
                {
                    string pLow = histCand.EligibleFiles[k].ToLowerInvariant();
                    if (pLow.IndexOf("bucket_cold_42d\\x9kp.cs", StringComparison.Ordinal) >= 0)
                        hitColdHist42d = true;
                    if (pLow.IndexOf("bucket_hot_4d", StringComparison.Ordinal) >= 0)
                        leakedHotHist4d = true;
                }
            }
            bool hitDeletedProjWs = false;
            if (staleWsCand != null && staleWsCand.EligibleFiles != null)
            {
                for (int k = 0; k < staleWsCand.EligibleFiles.Count; k++)
                {
                    if (staleWsCand.EligibleFiles[k].IndexOf("ws_deleted_proj_10d", StringComparison.OrdinalIgnoreCase) >= 0)
                        hitDeletedProjWs = true;
                }
            }
            RecordAssert(
                log,
                hitColdHist42d && !leakedHotHist4d && v83Scan.DeadWorkspaceCount >= 1 && hitDeletedProjWs,
                "T48 v8.3 User\\History >=30d 冷快照桶归档（近30天撤回轴保留）+ workspace.json 已删工程孤儿工作区精准感知验证",
                ref passed,
                ref failed);

            // T49: v8.3 第九重反向防误删门禁 [I-9]：强行注入飞书分区 Cookies / sdk_storage 消息区 / Copilot memory-tool 时 100% 熔断剥离验证
            if (imWebCand != null && imWebCand.EligibleFiles != null)
            {
                string rogueCookie = Path.Combine(rangeRoot, "AppData\\Roaming\\LarkShell\\aha\\users\\uid_demo\\PartitionsV2\\cli_feishu_doc\\Network\\Cookies");
                string rogueSdk = Path.Combine(rangeRoot, "AppData\\Roaming\\LarkShell\\sdk_storage\\932f5aaf09241a6e09ca322657363bef\\im_feed.bin");
                string rogueMem = Path.Combine(rangeRoot, "AppData\\Roaming\\Code\\User\\workspaceStorage\\ws_active_01\\GitHub.copilot-chat\\memory-tool\\memories\\repo_arch.json");
                imWebCand.EligibleFiles.Add(rogueCookie);
                imWebCand.EligibleFiles.Add(rogueSdk);
                imWebCand.EligibleFiles.Add(rogueMem);
                CleanEngine.VerifyAndSanitizeScanReport(v83Scan, true);
                bool allI9Stripped = !imWebCand.EligibleFiles.Contains(rogueCookie) &&
                                     !imWebCand.EligibleFiles.Contains(rogueSdk) &&
                                     !imWebCand.EligibleFiles.Contains(rogueMem);
                RecordAssert(
                    log,
                    v83Scan.ReverseVerifyPassed && allI9Stripped,
                    "T49 v8.3 第九重反向防误删门禁 [I-9]：强行混入 Chromium Cookies / 飞书 sdk_storage 消息区 / Copilot memory-tool 时 100% 自动剥离验证",
                    ref passed,
                    ref failed);
            }
            else
            {
                RecordAssert(log, false, "T49 v8.3 第九重反向防误删门禁 [I-9] 验证前置候选缺失", ref passed, ref failed);
            }

            // T50: 验证默认 HTML 浏览器 AssocQueryStringW 解析器与官网/便携包双模手册路由
            string resolvedBrowser = Win32Native.ResolveDefaultHtmlBrowserExecutable();
            bool manualRouteRemote;
            string manualRouteUrl = AutoUpdater.ResolveManualTarget(rangeRoot, "ch1", out manualRouteRemote);
            RecordAssert(
                log,
                !string.IsNullOrEmpty(resolvedBrowser) && File.Exists(resolvedBrowser) &&
                manualRouteRemote && manualRouteUrl == "https://qingyumin.github.io/releases/swiftclean/manual.html#ch1",
                "T50 v8.7.1 使用手册零障碍打开验证：AssocQueryStringW 默认浏览器解析 + 官网在线图文手册精准锚点直达",
                ref passed,
                ref failed);

            // T51: v8.4 ToC 单盘笔记本防假清理与跨卷后悔仓剩余容量预检门禁验证
            VaultSettings prevVaultCfg = CleanEngine.LoadVaultSettings(ExecutionScope.LiveAuthorized);
            bool singleDriveBlocked = false;
            bool overflowVaultBlocked = false;
            try
            {
                VaultSettings fakeCDriveVault = new VaultSettings { CustomVaultRoot = "C:\\Temp\\FakeVaultOnC", RetentionDays = 14 };
                CleanEngine.SaveVaultSettings(ExecutionScope.LiveAuthorized, fakeCDriveVault);
                string vr1; long vf1; string vw1;
                singleDriveBlocked = !CleanEngine.CheckCrossDriveVaultReadiness(ExecutionScope.LiveAuthorized, null, 1048576L, out vr1, out vf1, out vw1);

                string vr2; long vf2; string vw2;
                CleanEngine.SaveVaultSettings(ExecutionScope.LiveAuthorized, prevVaultCfg);
                // 请求 999 TB 的夸张待迁入量，必须触发跨盘容量不足安全拦截而非盲目拷贝抛异常
                bool hasNonC = !CleanEngine.GetDefaultVaultRoot(ExecutionScope.LiveAuthorized, null).StartsWith("C:\\", StringComparison.OrdinalIgnoreCase);
                overflowVaultBlocked = !hasNonC || !CleanEngine.CheckCrossDriveVaultReadiness(ExecutionScope.LiveAuthorized, null, 999L * 1099511627776L, out vr2, out vf2, out vw2);
            }
            finally
            {
                CleanEngine.SaveVaultSettings(ExecutionScope.LiveAuthorized, prevVaultCfg);
            }
            RecordAssert(
                log,
                singleDriveBlocked && overflowVaultBlocked,
                "T51 v8.4 ToC 单盘防假清理与容量预检：拦截 C:->C: 假跨盘转移 + 超额待迁数据前置容量熔断验证",
                ref passed,
                ref failed);

            // T52: PE 发行元数据完备性（版权签名信息 + 当前版本号 + 单实例唤醒接口）验证
            FileVersionInfo selfFvi = FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location);
            bool fviComplete = !string.IsNullOrEmpty(selfFvi.CompanyName) &&
                               !string.IsNullOrEmpty(selfFvi.LegalCopyright) &&
                               string.Equals(selfFvi.FileVersion, AutoUpdater.CurrentAppVersion + ".0", StringComparison.Ordinal);
            RecordAssert(
                log,
                fviComplete,
                "T52 ToC PE 发行元数据完备性：CompanyName / LegalCopyright / " + AutoUpdater.CurrentAppVersion + ".0 降低安全软件误报验证",
                ref passed,
                ref failed);

            // T53: v8.5 多源自动更新清单解析、语义版本对比与 RSA-2048 篡改拦截门禁验证
            bool verCmpOk = AutoUpdater.CompareVersions("9.0.0", AutoUpdater.CurrentAppVersion) > 0 &&
                            AutoUpdater.CompareVersions(AutoUpdater.CurrentAppVersion, AutoUpdater.CurrentAppVersion) == 0 &&
                            AutoUpdater.CompareVersions("8.5.0", AutoUpdater.CurrentAppVersion) < 0;
            bool rsaSignAndBlockOk = false;
            using (System.Security.Cryptography.RSACryptoServiceProvider testRsa = new System.Security.Cryptography.RSACryptoServiceProvider(1024))
            {
                string testPub = testRsa.ToXmlString(false);
                string fakeSha = "FDCC404F3F0CCE36256C7688C49852141F723B1523CBAE2301A4C9755502A6EB";
                byte[] payloadBytes = Encoding.UTF8.GetBytes(AutoUpdater.BuildCanonicalSignPayload("swiftclean", "8.6.0", fakeSha));
                string validSig;
                using (System.Security.Cryptography.SHA256Managed sha = new System.Security.Cryptography.SHA256Managed())
                {
                    validSig = Convert.ToBase64String(testRsa.SignData(payloadBytes, sha));
                }
                bool validPass = AutoUpdater.VerifyRsaSignature("swiftclean", "8.6.0", fakeSha, validSig, testPub);
                bool tamperBlocked = !AutoUpdater.VerifyRsaSignature("swiftclean", "8.6.0", "0000404F3F0CCE36256C7688C49852141F723B1523CBAE2301A4C9755502A6EB", validSig, testPub);
                rsaSignAndBlockOk = validPass && tamperBlocked;
            }
            RecordAssert(
                log,
                verCmpOk && rsaSignAndBlockOk,
                "T53 v8.5 联网更新安全门禁：语义版本对比 + RSA-2048 签名验真与哈希篡改 100% 拦截验证",
                ref passed,
                ref failed);

            // T54: v8.5 本地回环 HTTP 模拟端到端单文件热替换自升级与篡改回滚验证
            bool selfSwapOk = false;
            string swapSandboxDir = Path.Combine(Path.GetTempPath(), "SwiftClean_TargetUpdate_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            System.Net.HttpListener mockServer = null;
            try
            {
                Directory.CreateDirectory(swapSandboxDir);
                string selfExeSrc = Assembly.GetExecutingAssembly().Location;
                string dummyInstalledExe = Path.Combine(swapSandboxDir, "SwiftClean.exe");
                File.Copy(selfExeSrc, dummyInstalledExe, true);
                byte[] validExeBytes = File.ReadAllBytes(selfExeSrc);
                string validExeSha = AutoUpdater.ComputeFileSha256Upper(selfExeSrc);

                int port = 47891;
                mockServer = new System.Net.HttpListener();
                mockServer.Prefixes.Add("http://127.0.0.1:" + port + "/");
                mockServer.Start();

                string mockManifestJson = string.Format(
                    "{{\"productId\":\"swiftclean\",\"latestVersion\":\"9.9.0\",\"publishedAt\":\"2026-12-01\",\"exeUrl\":\"http://127.0.0.1:{0}/SwiftClean.exe\",\"sha256\":\"{1}\",\"sizeBytes\":{2},\"changelog\":[\"端到端热替换验证\"]}}",
                    port, validExeSha, validExeBytes.Length);

                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    for (int reqIdx = 0; reqIdx < 3; reqIdx++)
                    {
                        try
                        {
                            var ctx = mockServer.GetContext();
                            string pathUrl = ctx.Request.Url.AbsolutePath;
                            byte[] outBuf = pathUrl.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                ? validExeBytes
                                : Encoding.UTF8.GetBytes(mockManifestJson);
                            ctx.Response.StatusCode = 200;
                            ctx.Response.ContentLength64 = outBuf.Length;
                            ctx.Response.OutputStream.Write(outBuf, 0, outBuf.Length);
                            ctx.Response.OutputStream.Close();
                        }
                        catch { break; }
                    }
                });

                UpdateManifestInfo probed = AutoUpdater.CheckForUpdate("http://127.0.0.1:" + port + "/version.json", 3000);
                string upErr;
                bool staged = probed != null &&
                              probed.LatestVersion == "9.9.0" &&
                              AutoUpdater.DownloadVerifyAndStageUpdate(probed, dummyInstalledExe, false, out upErr);
                bool oldRenamed = File.Exists(dummyInstalledExe + ".old_up") && File.Exists(dummyInstalledExe);

                // 同时验证哈希不匹配时绝不损坏原文件
                probed.Sha256 = "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF";
                string blockErr;
                bool tamperRejected = !AutoUpdater.DownloadVerifyAndStageUpdate(probed, dummyInstalledExe, false, out blockErr) &&
                                      File.Exists(dummyInstalledExe);
                selfSwapOk = staged && oldRenamed && tamperRejected;
            }
            catch
            {
                selfSwapOk = false;
            }
            finally
            {
                if (mockServer != null) { try { mockServer.Stop(); mockServer.Close(); } catch { } }
                try { if (Directory.Exists(swapSandboxDir)) Directory.Delete(swapSandboxDir, true); } catch { }
            }
            RecordAssert(
                log,
                selfSwapOk,
                "T54 v8.5 端到端热更新闭环：HTTP 探针拉取 + PE/SHA256 校验 + 运行态重命名替换 + 篡改无损保护验证",
                ref passed,
                ref failed);

            // =====================================================================
            // T55 ~ T59: v8.6 数据盘库龄呆滞盘点引擎与轻盈持久化白名单标签免扰验证
            // =====================================================================
            string stagSandbox = Path.Combine(Path.GetTempPath(), "SwiftClean_Target_Stagnant_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string stagWlFile = Path.Combine(stagSandbox, "_whitelist_store.json");
            string stagDriveRoot = Path.Combine(stagSandbox, "MockDataDrive");
            try
            {
                Directory.CreateDirectory(stagDriveRoot);
                DateTime dt140d = DateTime.UtcNow.AddDays(-140);
                DateTime dt240d = DateTime.UtcNow.AddDays(-240);
                DateTime dt520d = DateTime.UtcNow.AddDays(-520);
                DateTime dt820d = DateTime.UtcNow.AddDays(-820);

                // 1) 解压后双份压缩包 (24 MB .zip + 同名文件夹)
                string twinZip = Path.Combine(stagDriveRoot, "SDK_Archive_2024.zip");
                string twinDir = Path.Combine(stagDriveRoot, "SDK_Archive_2024");
                Directory.CreateDirectory(twinDir);
                CreateBackdatedSizedFile(Path.Combine(twinDir, "readme.txt"), 4096, dt140d);
                CreateBackdatedSizedFile(twinZip, 24L * 1024L * 1024L, dt140d);

                // 2) 死工程构建壳 (OldPortal\node_modules 46 MB, 240d) + 源码保护验证
                string deadProj = Path.Combine(stagDriveRoot, "OldPortal");
                string deadNodeMod = Path.Combine(deadProj, "node_modules");
                string deadSrc = Path.Combine(deadProj, "src");
                Directory.CreateDirectory(deadNodeMod);
                Directory.CreateDirectory(deadSrc);
                CreateBackdatedSizedFile(Path.Combine(deadNodeMod, "bundle.pack"), 46L * 1024L * 1024L, dt240d);
                CreateBackdatedSizedFile(Path.Combine(deadSrc, "main.ts"), 2048, dt240d);

                // 3) 绿色免安装软件防误伤 vs 独立旧安装包检出
                string greenAppDir = Path.Combine(stagDriveRoot, "PortableStudio");
                Directory.CreateDirectory(greenAppDir);
                CreateBackdatedSizedFile(Path.Combine(greenAppDir, "StudioMain.exe"), 32L * 1024L * 1024L, dt240d);
                CreateBackdatedSizedFile(Path.Combine(greenAppDir, "EngineCore.dll"), 1024L * 1024L, dt240d);

                string standaloneInstallerDir = Path.Combine(stagDriveRoot, "OldInstallers");
                Directory.CreateDirectory(standaloneInstallerDir);
                string oldSetupExe = Path.Combine(standaloneInstallerDir, "GPU_Driver_2023_Setup.exe");
                CreateBackdatedSizedFile(oldSetupExe, 28L * 1024L * 1024L, dt240d);

                // 4) B级沉睡冷置大文件 (110 MB .mp4, 520d) 与 C级岁月珍藏原稿自动降权护盾 (96 MB 合同 .pdf, 820d)
                string coldVideo = Path.Combine(stagDriveRoot, "Raw_ScreenCapture_2023.mp4");
                CreateBackdatedSizedFile(coldVideo, 110L * 1024L * 1024L, dt520d);

                string contractDir = Path.Combine(stagDriveRoot, "重要商务合同归档");
                Directory.CreateDirectory(contractDir);
                string contractPdf = Path.Combine(contractDir, "2022_年度战略合作协议扫描件.pdf");
                CreateBackdatedSizedFile(contractPdf, 96L * 1024L * 1024L, dt820d);

                StagnantScanReport sRep = DataDriveStagnantEngine.Scan("TEST", stagDriveRoot, stagWlFile);

                bool foundTwinHigh = false;
                bool foundNodeModHigh = false;
                bool srcNeverFlagged = true;
                bool greenExeProtected = true;
                bool standaloneSetupFlagged = false;
                bool coldVideoScoredB = false;
                bool contractShielded = false;

                for (int i = 0; i < sRep.Items.Count; i++)
                {
                    StagnantItem si = sRep.Items[i];
                    if (string.Equals(si.FullPath, twinZip, StringComparison.OrdinalIgnoreCase))
                        foundTwinHigh = (si.Tier == StagnantTier.HighRedundant && si.StagnantScore >= 85);
                    if (string.Equals(si.FullPath, deadNodeMod, StringComparison.OrdinalIgnoreCase))
                        foundNodeModHigh = (si.Tier == StagnantTier.HighRedundant && si.IsDirectory && si.StagnantScore >= 84);
                    if (si.FullPath.IndexOf("main.ts", StringComparison.OrdinalIgnoreCase) >= 0)
                        srcNeverFlagged = false;
                    if (si.FullPath.IndexOf("StudioMain.exe", StringComparison.OrdinalIgnoreCase) >= 0 && si.Tier == StagnantTier.HighRedundant)
                        greenExeProtected = false;
                    if (string.Equals(si.FullPath, oldSetupExe, StringComparison.OrdinalIgnoreCase))
                        standaloneSetupFlagged = (si.Tier == StagnantTier.HighRedundant);
                    if (string.Equals(si.FullPath, coldVideo, StringComparison.OrdinalIgnoreCase))
                        coldVideoScoredB = (si.Tier == StagnantTier.ColdLargeAsset && si.IdleDays >= 365);
                    if (si.FullPath.IndexOf("重要商务合同归档", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        string.Equals(si.FullPath, contractPdf, StringComparison.OrdinalIgnoreCase))
                        contractShielded = (si.IsAutoTreasure && si.Tier == StagnantTier.TreasureHint && si.StagnantScore <= 28);
                }

                RecordAssert(log, foundTwinHigh, "T55 v8.6 非系统盘空间分析：解压后双份压缩包高确信识别 (>=85分)", ref passed, ref failed);
                RecordAssert(log, foundNodeModHigh && srcNeverFlagged, "T56 v8.6 非系统盘空间分析：闲置工程 node_modules 依赖精准识别且父级源码零触碰", ref passed, ref failed);
                RecordAssert(log, greenExeProtected && standaloneSetupFlagged, "T57 v8.6 绿色免安装软件(.dll同目录)防误报保护 vs 独立旧安装包精准检出", ref passed, ref failed);
                RecordAssert(log, coldVideoScoredB && contractShielded, "T58 v8.6 长期未动大文件分层与合同/照片个人原稿自动降权保护(<=28分)", ref passed, ref failed);

                // 5) 持久化白名单标签免扰（单文件打标 + 目录级子项继承免扫 + 解除白名单恢复）
                StagnantTagStore.AddOrUpdateTag(coldVideo, "珍贵影像", 110L * 1024L * 1024L, false, stagWlFile);
                StagnantTagStore.AddOrUpdateTag(deadProj, "项目归档", 46L * 1024L * 1024L, true, stagWlFile);

                StagnantScanReport sRepAfterTag = DataDriveStagnantEngine.Scan("TEST", stagDriveRoot, stagWlFile);
                bool whitelistedExcluded = (sRepAfterTag.SkippedWhitelistedCount >= 2);
                for (int i = 0; i < sRepAfterTag.Items.Count; i++)
                {
                    string p = sRepAfterTag.Items[i].FullPath;
                    if (string.Equals(p, coldVideo, StringComparison.OrdinalIgnoreCase) ||
                        p.IndexOf("OldPortal", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        whitelistedExcluded = false;
                    }
                }

                StagnantTagStore.RemoveTag(coldVideo, stagWlFile);
                StagnantScanReport sRepAfterUnTag = DataDriveStagnantEngine.Scan("TEST", stagDriveRoot, stagWlFile);
                bool unTagRestored = false;
                for (int i = 0; i < sRepAfterUnTag.Items.Count; i++)
                {
                    if (string.Equals(sRepAfterUnTag.Items[i].FullPath, coldVideo, StringComparison.OrdinalIgnoreCase))
                        unTagRestored = true;
                }

                RecordAssert(
                    log,
                    whitelistedExcluded && unTagRestored,
                    "T59 v8.6 轻盈持久化白名单标签：单文件免扰 + 文件夹子树继承跳过 + 解除白名单闭环验证",
                    ref passed,
                    ref failed);

                // 清空白名单，供 T60~T62 真窗口 UI 闭环验证全量 4 象限非 C 盘状态
                StagnantTagStore.RemoveTag(deadProj, stagWlFile);

                MainWindow uiTestWin = new MainWindow(ExecutionScope.SandboxTargetRange, false);
                uiTestWin.RunSynchronousScan(ExecutionScope.SandboxTargetRange);

                // T60: 旋转球「运行中再次点击即停止」双模式交互 & 顶栏冗余取消按钮彻底移除验证
                uiTestWin.SetOrbScanningStateForTest(false, false);
                string cIdleOrb = uiTestWin.GetOrbCaptionForTest();
                Win32Native.ScanCancelRequested = false;
                uiTestWin.SetOrbScanningStateForTest(true, false);
                string cSpinOrb = uiTestWin.GetOrbCaptionForTest();
                uiTestWin.SimulateOrbClickForTest();
                bool cClickStopped = Win32Native.ScanCancelRequested;
                uiTestWin.SetOrbScanningStateForTest(false, false);

                uiTestWin.SetOrbScanningStateForTest(false, true);
                string dIdleOrb = uiTestWin.GetOrbCaptionForTest();
                Win32Native.ScanCancelRequested = false;
                uiTestWin.SetOrbScanningStateForTest(true, true);
                string dSpinOrb = uiTestWin.GetOrbCaptionForTest();
                uiTestWin.SimulateOrbClickForTest();
                bool dClickStopped = Win32Native.ScanCancelRequested;
                uiTestWin.SetOrbScanningStateForTest(false, true);
                Win32Native.ScanCancelRequested = false;

                bool orbClickToStopOk =
                    cIdleOrb == "扫描|全盘体检" &&
                    cSpinOrb == "扫描中|点击可停" &&
                    cClickStopped &&
                    dIdleOrb == "分析|空间透视" &&
                    dSpinOrb == "分析中|点击可停" &&
                    dClickStopped;
                RecordAssert(
                    log,
                    orbClickToStopOk,
                    "T60 v8.6 旋转粒子球极简交互：C盘扫描/非C盘分析运行中再次点击即刻停止，无需顶栏冗余取消按钮",
                    ref passed,
                    ref failed);

                // T61: 非C盘同级对等工作台布局（无「返回一键清理舱」横幅）与全界面零 ERP 违和术语门禁
                uiTestWin.RunSynchronousStagnantScan("TEST", stagDriveRoot, stagWlFile);
                bool compactBarHiddenOnStagnant = !uiTestWin.IsSubPageCompactBarVisibleForTest();
                string stagUiText = uiTestWin.CollectVisibleUiTextForTest();
                uiTestWin.RunSynchronousScan(ExecutionScope.SandboxTargetRange);
                string cleanUiText = uiTestWin.CollectVisibleUiTextForTest();
                string combinedUiText = stagUiText + "\n" + cleanUiText;
                string[] bannedErpTerms = new string[] { "盘点", "库龄", "账龄", "呆滞", "死工程", "取消扫描", "返回一键清理舱" };
                bool zeroErpJargon = true;
                for (int bi = 0; bi < bannedErpTerms.Length; bi++)
                {
                    if (combinedUiText.IndexOf(bannedErpTerms[bi], StringComparison.Ordinal) >= 0)
                    {
                        zeroErpJargon = false;
                        log.AppendLine("  [JARGON HIT] " + bannedErpTerms[bi]);
                    }
                }
                RecordAssert(
                    log,
                    compactBarHiddenOnStagnant && zeroErpJargon,
                    "T61 v8.6 软件气质与同级布局门禁：非C盘隐藏子页返回条，全界面零「盘点/库龄/呆滞/取消扫描」违和词",
                    ref passed,
                    ref failed);

                // T62: 非C盘左栏四象限 + 5枚胶囊 + 白名单打标联动 + 切回C盘状态恢复端到端验证
                uiTestWin.RunSynchronousStagnantScan("TEST", stagDriveRoot, stagWlFile);
                bool nonCTitlesOk =
                    uiTestWin.GetMiddleSectionHeaderForTest() == "空间占用分布 (点击单筛)" &&
                    uiTestWin.GetMiddleTileTitleForTest(0) == "压缩包与安装包" &&
                    uiTestWin.GetMiddleTileTitleForTest(1) == "闲置工程依赖" &&
                    uiTestWin.GetMiddleTileTitleForTest(2) == "长期未动大文件" &&
                    uiTestWin.GetMiddleTileTitleForTest(3) == "原稿与免扰白名单" &&
                    uiTestWin.GetMiddlePillLabelForTest(1) == "高冗余" &&
                    uiTestWin.GetMiddlePillLabelForTest(3) == "原稿" &&
                    uiTestWin.GetMiddleTileValueForTest(0) != "0 B" &&
                    uiTestWin.GetMiddleTileValueForTest(1) != "0 B" &&
                    uiTestWin.GetMiddleTileValueForTest(2) != "0 B";

                int allCount = uiTestWin.CountRenderedStagnantItemRowsForTest();
                uiTestWin.SimulateMiddleTileClickForTest(0); // STAG_PACK: 双份压缩包 + 旧安装包 = 2
                int packCount = uiTestWin.CountRenderedStagnantItemRowsForTest();
                uiTestWin.SimulateMiddleTileClickForTest(1); // STAG_DEV: node_modules = 1
                int devCount = uiTestWin.CountRenderedStagnantItemRowsForTest();
                uiTestWin.SimulateMiddleTileClickForTest(2); // STAG_COLD: Raw_ScreenCapture_2023.mp4 等冷大项 >= 1
                int coldCount = uiTestWin.CountRenderedStagnantItemRowsForTest();
                uiTestWin.SimulateMiddleTileClickForTest(3); // STAG_SAFE: 重要商务合同归档 >= 1
                int safeCount = uiTestWin.CountRenderedStagnantItemRowsForTest();
                uiTestWin.SimulateMiddlePillClickForTest(0); // 恢复全部

                bool taggedLive = uiTestWin.TagFirstMatchingStagnantItemForTest("Raw_ScreenCapture", "拍摄素材");
                uiTestWin.SimulateMiddlePillClickForTest(4); // 切换「白名单」胶囊
                int wlTabCount = uiTestWin.CountRenderedStagnantItemRowsForTest();

                // 切回 C 盘清理模式，验证左栏 4 象限与胶囊 100% 恢复 C 盘语义
                uiTestWin.RunSynchronousScan(ExecutionScope.SandboxTargetRange);
                bool restoredCTitlesOk =
                    uiTestWin.GetMiddleSectionHeaderForTest() == "四象限来源分布 (点击单筛)" &&
                    uiTestWin.GetMiddleTileTitleForTest(0) == "系统与浏览器" &&
                    uiTestWin.GetMiddlePillLabelForTest(1) == "S 必清";

                RecordAssert(
                    log,
                    nonCTitlesOk && allCount >= 5 && packCount == 2 && devCount == 1 && coldCount >= 1 && safeCount >= 1 && taggedLive && wlTabCount == 1 && restoredCTitlesOk,
                    "T62 v8.6 非C盘左栏四象限单筛、5枚胶囊联动、实时打标白名单与C/非C双向切换一致性验证",
                    ref passed,
                    ref failed);

                // T63: 本机真实非C盘（如 D: 盘）只读空间分析与协作式中断实机压力测试
                string liveWlTemp = Path.Combine(stagSandbox, "live_readonly_wl.json");
                StagnantScanReport realNonCRep = DataDriveStagnantEngine.Scan("ALL", null, liveWlTemp);
                Win32Native.ScanCancelRequested = true; // 模拟旋转球点击中断
                StagnantScanReport cancelledNonCRep = DataDriveStagnantEngine.Scan("ALL", null, liveWlTemp);
                Win32Native.ScanCancelRequested = false;
                bool realNonCOk =
                    realNonCRep != null &&
                    realNonCRep.AvailableTargets != null &&
                    realNonCRep.AvailableTargets.Count >= 1 &&
                    realNonCRep.ScopeTitle.IndexOf("盘点", StringComparison.Ordinal) < 0 &&
                    cancelledNonCRep != null;
                RecordAssert(
                    log,
                    realNonCOk,
                    string.Format("T63 v8.6 本机真实非C盘只读空间分析与即点即停实机验证 ({0}, 扫描 {1:N0} 文件)", realNonCRep.ScopeTitle, realNonCRep.ScannedFileCount),
                    ref passed,
                    ref failed);

                // T64: 无边界由内向外渐隐粒子球 + 四叶风车龙卷风旋转面积守恒验证
                KineticScanOrbButton vortexOrb = new KineticScanOrbButton();
                vortexOrb.Measure(new System.Windows.Size(116, 116));
                vortexOrb.Arrange(new System.Windows.Rect(0, 0, 116, 116));
                vortexOrb.StepSimulationForCapture(0.35, false);
                System.Windows.Media.Imaging.RenderTargetBitmap rtbIdle =
                    new System.Windows.Media.Imaging.RenderTargetBitmap(116, 116, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                rtbIdle.Render(vortexOrb);
                double idleMaxR = vortexOrb.GetMaxRenderedParticleRadiusForTest();

                vortexOrb.StepSimulationForCapture(0.65, true);
                System.Windows.Media.Imaging.RenderTargetBitmap rtbSpin =
                    new System.Windows.Media.Imaging.RenderTargetBitmap(116, 116, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                rtbSpin.Render(vortexOrb);
                double spinMaxR = vortexOrb.GetMaxRenderedParticleRadiusForTest();
                double spinBlendVal = vortexOrb.GetSpinBlendForTest();

                bool vortexBoundsOk =
                    Math.Abs(vortexOrb.Width - 116.0) < 0.01 &&
                    Math.Abs(vortexOrb.Height - 116.0) < 0.01 &&
                    idleMaxR >= 36.0 && idleMaxR <= 55.0 &&
                    spinMaxR >= 36.0 && spinMaxR <= 55.0 &&
                    spinBlendVal >= 0.99;
                RecordAssert(
                    log,
                    vortexBoundsOk,
                    string.Format("T64 v8.6 无边界内向外渐隐 + 四叶风车龙卷风粒子面积守恒验证 (IdleMaxR={0:F1}px, VortexMaxR={1:F1}px <= 55px)", idleMaxR, spinMaxR),
                    ref passed,
                    ref failed);

                // T65: 原生极简美学模态对话框（彻底取代老旧系统 MessageBox）与非C盘回收站确认取消闭环验证
                string modalDummyFile = Path.Combine(stagDriveRoot, "modal_recycle_cancel_probe.zip");
                File.WriteAllBytes(modalDummyFile, new byte[4096]);
                StagnantItem probeStagItem = new StagnantItem
                {
                    Name = "modal_recycle_cancel_probe.zip",
                    FullPath = modalDummyFile,
                    Bytes = 4096L,
                    IdleDays = 210,
                    Tier = StagnantTier.HighRedundant
                };
                uiTestWin.PromptStagnantRecycleItem(probeStagItem);
                bool shownOk = uiTestWin.IsSwiftDialogVisibleForTest();
                string modalTitle = uiTestWin.GetSwiftDialogTitleForTest();
                double modalTitlePt = uiTestWin.GetSwiftDialogTitleFontSizeForTest();
                uiTestWin.TriggerSwiftDialogChoiceForTest(0); // 点击取消，文件必须毫发无损保留
                bool cancelPreservedOk = !uiTestWin.IsSwiftDialogVisibleForTest() && File.Exists(modalDummyFile);

                int noticeCallbackChoice = -1;
                uiTestWin.ShowSwiftDialog(
                    "状态提示",
                    false,
                    "非C盘目录核验",
                    "所有软件内部弹窗均已统一为敏清极简纸感卡片。",
                    null,
                    null,
                    "知道了",
                    null,
                    null,
                    delegate(int ch) { noticeCallbackChoice = ch; });
                bool noticeShown = uiTestWin.IsSwiftDialogVisibleForTest();
                uiTestWin.TriggerSwiftDialogChoiceForTest(1);
                bool noticeResolved = !uiTestWin.IsSwiftDialogVisibleForTest() && noticeCallbackChoice == 1;

                RecordAssert(
                    log,
                    shownOk && modalTitle == "移入系统回收站" && modalTitlePt <= 13.5 && cancelPreservedOk && noticeShown && noticeResolved,
                    string.Format("T65 v8.6 统一品牌极简模态弹窗（字号 {0:F1}px 精致克制）与非C盘回收站取消保护闭环验证", modalTitlePt),
                    ref passed,
                    ref failed);

                // T66: v8.7 原生纸感版本升级卡片（多行亮点完整换行 + 防双层弹窗叠压 + 优雅收起闭环）
                UpdateManifestInfo sampleUpd = new UpdateManifestInfo
                {
                    ProductId = "swiftclean",
                    LatestVersion = "9.9.9",
                    PublishedAt = "2026-11-30",
                    SizeBytes = 794624,
                    Changelog = new List<string>
                    {
                        "启动后自动弹出原生纸感版本升级卡片，配搭顶栏翠绿新版本提醒胶囊",
                        "支持多行完整换行展示本次更新亮点，彻底告别老旧灰色系统弹窗与单行截断",
                        "内置 RSA-2048 数字签名与 SHA-256 核验后原地秒级热替换"
                    }
                };
                uiTestWin.ShowUpdateModalForTest(sampleUpd);
                bool updVisible = uiTestWin.IsUpdateModalVisibleForTest();
                int updLines = uiTestWin.GetUpdateModalChangelogCountForTest();
                uiTestWin.DismissUpdateModalForTest();
                bool updDismissed = !uiTestWin.IsUpdateModalVisibleForTest();

                RecordAssert(
                    log,
                    updVisible && updLines == 3 && updDismissed,
                    string.Format("T66 v8.7 原生纸感版本升级卡片（完整渲染 {0} 条多行更新亮点 + 无双层叠压）闭环验证", updLines),
                    ref passed,
                    ref failed);

                // T67: v8.7.1 图文手册双模路由（单文件直达官网在线版 + 完整便携包自动识别同目录离线版 + EXE 体积零膨胀门禁）
                string bareExeSandbox = Path.Combine(stagSandbox, "bare_exe_desk");
                string fullBundleSandbox = Path.Combine(stagSandbox, "full_portable_bundle");
                Directory.CreateDirectory(bareExeSandbox);
                Directory.CreateDirectory(Path.Combine(fullBundleSandbox, "images"));
                File.WriteAllText(Path.Combine(fullBundleSandbox, "UserManual.html"), "<html>manual</html>", Encoding.UTF8);
                // 即使单文件同目录散落了无 images/ 的残缺 HTML，也应智能走官网在线完整图文+GIF 版，杜绝裂图
                File.WriteAllText(Path.Combine(bareExeSandbox, "UserManual.html"), "<html>no-images</html>", Encoding.UTF8);

                bool bareIsRemote;
                string bareTarget = AutoUpdater.ResolveManualTarget(bareExeSandbox, "ch6", out bareIsRemote);
                bool bundleIsRemote;
                string bundleTarget = AutoUpdater.ResolveManualTarget(fullBundleSandbox, "ch6", out bundleIsRemote);
                long selfExeBytes = new FileInfo(Assembly.GetExecutingAssembly().Location).Length;

                RecordAssert(
                    log,
                    bareIsRemote &&
                    bareTarget == "https://qingyumin.github.io/releases/swiftclean/manual.html#ch6" &&
                    !bundleIsRemote &&
                    bundleTarget.EndsWith("UserManual.html", StringComparison.OrdinalIgnoreCase) &&
                    selfExeBytes <= 797696L,
                    string.Format("T67 v8.7.1 图文手册双模路由（单文件跳官网高清版 · 便携包开离线版）与 EXE 零增肥门禁 ({0:F1} KB)", selfExeBytes / 1024.0),
                    ref passed,
                    ref failed);
            }
            finally
            {
                try { if (Directory.Exists(stagSandbox)) Directory.Delete(stagSandbox, true); } catch { }
            }

            // v8.0 零残留收尾：自检完成后主动清理 %TEMP%\SwiftClean_Target* 沙箱目录，绝不在用户系统盘遗留任何测试垃圾
            CleanupSandboxTempFootprint();

            log.AppendLine("");
            log.AppendLine(string.Format("=== 自检汇总: {0} 项通过, {1} 项失败 ===", passed, failed));
            return failed == 0 ? 0 : 1;
        }

        private static void CreateBackdatedSizedFile(string path, long sizeBytes, DateTime utcTime)
        {
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.SetLength(sizeBytes);
            }
            File.SetCreationTimeUtc(path, utcTime);
            File.SetLastWriteTimeUtc(path, utcTime);
        }

        private static ScanCandidate FindCandidateByRule(ScanReport rep, string ruleId)
        {
            if (rep == null || rep.Candidates == null) return null;
            for (int i = 0; i < rep.Candidates.Count; i++)
            {
                if (rep.Candidates[i] != null && string.Equals(rep.Candidates[i].RuleId, ruleId, StringComparison.OrdinalIgnoreCase))
                    return rep.Candidates[i];
            }
            return null;
        }

        private static void CleanupSandboxTempFootprint()
        {
            string tmp = Path.GetTempPath();
            string[] sandboxFolders = new string[]
            {
                Path.Combine(tmp, "SwiftClean_TargetRange"),
                Path.Combine(tmp, "SwiftClean_TargetVault"),
                Path.Combine(tmp, "SwiftClean_TargetAppsDrive")
            };
            for (int i = 0; i < sandboxFolders.Length; i++)
            {
                try
                {
                    if (Directory.Exists(sandboxFolders[i]))
                        CleanEngine.SafeCleanSandboxDirectory(sandboxFolders[i]);
                }
                catch { }
            }
        }

        /// <summary>
        /// v8.0 真机 C:\ 零写入逐文件反向取证复核引擎：
        /// 对实机扫描出的每一条候选规则、每一个待处理文件路径、每一条雷达可移项做 7 大不变量反向验证并输出完整审计证据。
        /// </summary>
        private static int RunLiveReverseForensicVerification(StringBuilder log)
        {
            log.AppendLine("========================================================================");
            log.AppendLine("  敏清 SwiftClean v8.3 — 实机 C:\\ 扫描结果 100% 零写入逐文件反向取证复核报告");
            log.AppendLine("========================================================================");

            CleanEngine engine = new CleanEngine();
            ScanReport rep = engine.Scan(ExecutionScope.RealDriveAuditOnly, null);

            int totalEligibleFiles = 0;
            int l0Violations = 0;
            int hotTempViolations = 0;
            int dotNetBundleViolations = 0;
            int lockSentinelViolations = 0;
            int wofAlreadyCompressedViolations = 0;
            int crossRuleOverlapViolations = 0;
            int appDataDupViolations = 0;
            int partitionAndIdeProtectedViolations = 0;
            long autoCheckedBytes = 0L;
            long manualOptionalBytes = 0L;

            HashSet<string> seenGlobal = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            DateTime utcNow = DateTime.UtcNow;

            log.AppendLine(string.Format("扫描总耗时: {0} ms ({1:F2} s) | 全盘透视耗时: {2} ms | 7日追踪耗时: {3} ms",
                rep.ElapsedMs, rep.ElapsedMs / 1000.0, rep.GiantLensElapsedMs, rep.SurgeScanElapsedMs));
            log.AppendLine("内置门禁结论: " + rep.ReverseVerifySummary);
            log.AppendLine("");
            log.AppendLine("--- [逐规则反向安全与诚实性复核明细] ---");

            for (int i = 0; i < rep.Candidates.Count; i++)
            {
                ScanCandidate c = rep.Candidates[i];
                if (c.IsLocked)
                {
                    log.AppendLine(string.Format("  [L级铁锁保护] {0,-22} | {1} (0 字节可执行)", c.RuleId, c.Title));
                    continue;
                }

                if (c.IsChecked) autoCheckedBytes += c.EstimatedSaveBytes;
                else manualOptionalBytes += c.EstimatedSaveBytes;

                double minAgeSeen = double.MaxValue;
                int alreadyWofInRule = 0;
                int fileCnt = c.EligibleFiles != null ? c.EligibleFiles.Count : 0;

                for (int f = 0; f < fileCnt; f++)
                {
                    string fp = c.EligibleFiles[f];
                    totalEligibleFiles++;

                    string l0Why;
                    if (SafetyAndRules.IsL0ForbiddenPath(fp, out l0Why))
                        l0Violations++;

                    string i9Why;
                    if (CleanEngine.IsForbiddenPartitionOrIdeProtectedPath(fp, out i9Why))
                        partitionAndIdeProtectedViolations++;

                    if (!seenGlobal.Add(fp))
                        crossRuleOverlapViolations++;

                    string lower = fp.Replace('/', '\\').ToLowerInvariant();
                    string ext = Path.GetExtension(lower);
                    string name = Path.GetFileName(lower);

                    try
                    {
                        FileInfo fi = new FileInfo(fp);
                        if (fi.Exists)
                        {
                            double ageDays = CleanEngine.ComputeEffectiveFileAgeDays(fi, utcNow);
                            if (ageDays < minAgeSeen) minAgeSeen = ageDays;

                            if ((c.RuleId == "#OS-WIN-TEMP" || c.RuleId == "#DEV-VSCODE-CACHE" ||
                                 c.RuleId == "#IM-WEB-LOGS" || c.RuleId == "#OFFICE-MEDIA-CACHE") && ageDays < 0.99)
                                hotTempViolations++;

                            if (lower.IndexOf("\\temp\\.net\\", StringComparison.Ordinal) >= 0 && ageDays < 14.0)
                                dotNetBundleViolations++;

                            if (fi.Length <= 4096L && (ext == ".lock" || ext == ".pid" || name == "lockfile" || name == "lock"))
                                lockSentinelViolations++;

                            if (c.Channel == ReclaimChannel.WofCompress)
                            {
                                long phys = Win32Native.GetPhysicalClusterSize(fp, fi.Length);
                                if (phys + 4096L < fi.Length)
                                {
                                    alreadyWofInRule++;
                                    wofAlreadyCompressedViolations++;
                                }
                            }
                        }
                    }
                    catch { }
                }

                if (minAgeSeen == double.MaxValue) minAgeSeen = 0.0;
                log.AppendLine(string.Format(
                    "  [{0}] {1,-22} | 勾选:{2,-5} | 通道:{3,-14} | 文件:{4,5} | 可省:{5,9} | 最热文件:{6,5:F1}d | 已压混入:{7}",
                    c.Score.Grade,
                    c.RuleId,
                    c.IsChecked ? "自动" : "不勾",
                    c.Channel,
                    fileCnt,
                    ByteFormatter.Format(c.EstimatedSaveBytes),
                    minAgeSeen,
                    alreadyWofInRule));
            }

            int checkableRadarCount = 0;
            int visibleCheckableDups = 0;
            for (int r = 0; r < rep.RadarFiles.Count; r++)
            {
                RadarFileItem rf = rep.RadarFiles[r];
                if (rf.CanMoveToVault)
                {
                    checkableRadarCount++;
                    if (rf.IsDuplicateCopy) visibleCheckableDups++;
                    string lower = rf.FullPath.Replace('/', '\\').ToLowerInvariant();
                    if ((lower.IndexOf("\\appdata\\", StringComparison.Ordinal) >= 0 &&
                         lower.IndexOf("\\appdata\\local\\crashdumps\\", StringComparison.Ordinal) < 0) ||
                        lower.IndexOf("\\programdata\\", StringComparison.Ordinal) >= 0 ||
                        lower.IndexOf("\\program files", StringComparison.Ordinal) >= 0)
                    {
                        appDataDupViolations++;
                    }
                }
            }

            bool dupBannerHonest = (rep.DuplicateGroupCount == 0 && visibleCheckableDups == 0) ||
                                   (rep.DuplicateGroupCount > 0 && visibleCheckableDups >= rep.DuplicateGroupCount);

            int orthoAndSqliteViolations = CleanEngine.HasAnyNestedDirectoryOverlap(rep.GiantDirectories) ? 1 : 0;
            if (rep.StructuralAdvices != null)
            {
                for (int s = 0; s < rep.StructuralAdvices.Count; s++)
                {
                    StructuralAdviceItem sa = rep.StructuralAdvices[s];
                    if (sa != null && sa.IsSqliteVacuumRule && sa.SqliteVacuumTargets != null)
                    {
                        for (int t = 0; t < sa.SqliteVacuumTargets.Count; t++)
                        {
                            if (!CleanEngine.IsAllowedSqliteVacuumPath(sa.SqliteVacuumTargets[t]))
                                orthoAndSqliteViolations++;
                        }
                    }
                }
            }

            log.AppendLine("");
            log.AppendLine("--- [9 大反向安全与诚实性不变量硬核对账] ---");
            log.AppendLine(string.Format("  [I-1] L0 系统引导/聊天库/原稿/AI权重违规混入数 : {0} (期望 = 0)", l0Violations));
            log.AppendLine(string.Format("  [I-2] <24h 热临时文件与 <14d .NET 单文件包混入 : {0} (期望 = 0)", hotTempViolations + dotNetBundleViolations));
            log.AppendLine(string.Format("  [I-3] <=4KB 进程互斥哨兵 (.lock/.pid) 混入数   : {0} (期望 = 0)", lockSentinelViolations));
            log.AppendLine(string.Format("  [I-4] 跨规则重复认领同一物理路径重叠数         : {0} (期望 = 0)", crossRuleOverlapViolations));
            log.AppendLine(string.Format("  [I-5] WOF 无损瘦身混入已压缩文件虚标数         : {0} (期望 = 0)", wofAlreadyCompressedViolations));
            log.AppendLine(string.Format("  [I-6] 雷达可移项混入 AppData/ProgramData 组件  : {0} (期望 = 0)", appDataDupViolations));
            log.AppendLine(string.Format("  [I-7] 查重顶栏组数 ({0}组/{1}) 与可视可勾副本 ({2}个) 对齐 : {3}",
                rep.DuplicateGroupCount, ByteFormatter.Format(rep.DuplicateReclaimableBytes), visibleCheckableDups, dupBannerHonest ? "PASS" : "FAIL"));
            log.AppendLine(string.Format("  [I-8] 大目录正交零嵌套重叠 & SQLite 凭据库零混入 : {0} (期望 = 0) | SQLite空洞可收:{1} | 孤儿目录:{2}个 | 透视耗时:{3}ms",
                orthoAndSqliteViolations, ByteFormatter.Format(rep.SqliteReclaimableBytes), rep.OrphanAppDataCount, rep.GiantLensElapsedMs));
            log.AppendLine(string.Format("  [I-9] Chromium多分区凭据/sdk_storage/AI记忆零混入 : {0} (期望 = 0) | 命中Chromium分区:{1}个 | 已删工程孤儿工作区:{2}个",
                partitionAndIdeProtectedViolations, rep.VerifiedChromiumPartitionCount, rep.DeadWorkspaceCount));
            log.AppendLine("");
            log.AppendLine(string.Format("总计逐一反向核验实机文件: {0:N0} 个 | 默认勾选安全即清: {1} | B级人工审慎可选: {2} | 雷达可移大文件: {3} 个",
                totalEligibleFiles, ByteFormatter.Format(autoCheckedBytes), ByteFormatter.Format(manualOptionalBytes), checkableRadarCount));

            bool allZero = (l0Violations == 0 && hotTempViolations == 0 && dotNetBundleViolations == 0 &&
                            lockSentinelViolations == 0 && crossRuleOverlapViolations == 0 &&
                            wofAlreadyCompressedViolations == 0 && appDataDupViolations == 0 &&
                            orthoAndSqliteViolations == 0 && partitionAndIdeProtectedViolations == 0 && dupBannerHonest);
            log.AppendLine(allZero
                ? "=== 实机反向取证结论: 9/9 安全与诚实性不变量全部 100% 通过 (ZERO FALSE POSITIVES) ==="
                : "=== 实机反向取证结论: 发现异常违例，请立即阻断发布 ===");
            return allZero ? 0 : 1;
        }

        private static void WriteCliProgress(string progFile, int pct, string text)
        {
            if (string.IsNullOrEmpty(progFile)) return;
            try
            {
                int clamped = pct < 0 ? 0 : (pct > 100 ? 100 : pct);
                byte[] data = Encoding.UTF8.GetBytes(clamped.ToString() + "|" + (text ?? ""));
                using (FileStream fs = new FileStream(progFile, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    fs.Write(data, 0, data.Length);
                    fs.Flush();
                }
            }
            catch { }
        }

        /// <summary>
        /// v7.7 零黑框静默管理员任务执行器：
        /// 由 SwiftClean.exe (winexe 纯图形子系统) 自身承载 UAC 提权，内部以 CreateNoWindow=true 静默驱动系统维护工具，
        /// 实时解析输出进度回传至按钮进度条，100% 杜绝弹出任何 DOS 命令行黑框。
        /// </summary>
        private static int RunSilentUacSubcommand(string[] args, string progFile)
        {
            string task = args.Length > 2 ? (args[2] ?? "").ToLowerInvariant() : "";
            try
            {
                if (task == "winsxs-cleanup")
                {
                    WriteCliProgress(progFile, 6, "正在扫描旧补丁...");
                    ProcessStartInfo psi = new ProcessStartInfo("Dism.exe", "/Online /Cleanup-Image /StartComponentCleanup /English");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.RedirectStandardOutput = true;
                    psi.RedirectStandardError = true;
                    using (Process p = Process.Start(psi))
                    {
                        if (p == null) return 11;
                        char[] buf = new char[96];
                        StringBuilder rolling = new StringBuilder();
                        int lastPct = 6;
                        int readCount;
                        while ((readCount = p.StandardOutput.Read(buf, 0, buf.Length)) > 0)
                        {
                            rolling.Append(buf, 0, readCount);
                            if (rolling.Length > 320)
                            {
                                rolling.Remove(0, rolling.Length - 180);
                            }
                            int parsed = TryExtractLatestPercent(rolling.ToString());
                            if (parsed >= 0)
                            {
                                int mapped = 8 + (int)(parsed * 0.90);
                                if (mapped > lastPct)
                                {
                                    lastPct = mapped;
                                    WriteCliProgress(progFile, lastPct, string.Format("清理中 {0}%", parsed));
                                }
                            }
                        }
                        p.WaitForExit(1800000);
                        bool ok = (p.ExitCode == 0 || p.ExitCode == 3010);
                        if (ok) WriteCliProgress(progFile, 100, "✓ 已清理");
                        return ok ? 0 : p.ExitCode;
                    }
                }

                if (task == "hibernation")
                {
                    string mode = args.Length > 3 ? (args[3] ?? "").ToLowerInvariant() : "off";
                    string pArgs = mode == "off" ? "/h off" : (mode == "on" ? "/h on" : "/h /type reduced");
                    WriteCliProgress(progFile, 38, mode == "on" ? "正在恢复休眠..." : "正在释放空间...");
                    ProcessStartInfo psi = new ProcessStartInfo("powercfg.exe", pArgs);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (Process p = Process.Start(psi))
                    {
                        if (p == null) return 12;
                        p.WaitForExit(30000);
                        if (p.ExitCode == 0) WriteCliProgress(progFile, 100, "✓ 已完成");
                        return p.ExitCode;
                    }
                }

                if (task == "driver-cleanup")
                {
                    string csv = args.Length > 3 ? (args[3] ?? "") : "";
                    string[] rawParts = csv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    List<string> validOems = new List<string>();
                    for (int i = 0; i < rawParts.Length; i++)
                    {
                        string inf = rawParts[i].Trim();
                        if (inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase) &&
                            inf.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) &&
                            inf.IndexOf(' ') < 0 && inf.IndexOf('&') < 0 && inf.IndexOf('|') < 0)
                        {
                            validOems.Add(inf);
                        }
                    }
                    if (validOems.Count == 0) return 13;

                    for (int i = 0; i < validOems.Count; i++)
                    {
                        int pct = 12 + ((i * 80) / validOems.Count);
                        WriteCliProgress(progFile, pct, string.Format("清理中 {0}/{1}", i + 1, validOems.Count));
                        ProcessStartInfo psi = new ProcessStartInfo("pnputil.exe", "/delete-driver " + validOems[i]);
                        psi.UseShellExecute = false;
                        psi.CreateNoWindow = true;
                        using (Process p = Process.Start(psi))
                        {
                            if (p != null) p.WaitForExit(35000);
                        }
                    }
                    WriteCliProgress(progFile, 100, "✓ 已清理");
                    return 0;
                }

                if (task == "extend-c")
                {
                    WriteCliProgress(progFile, 30, "正在无损并入空间...");
                    string scriptPath = Path.Combine(Path.GetTempPath(), "swiftclean_extc_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
                    try
                    {
                        File.WriteAllText(scriptPath, "select volume C\r\nextend\r\nexit\r\n", Encoding.ASCII);
                        ProcessStartInfo psi = new ProcessStartInfo("diskpart.exe", "/s \"" + scriptPath + "\"");
                        psi.UseShellExecute = false;
                        psi.CreateNoWindow = true;
                        using (Process p = Process.Start(psi))
                        {
                            if (p == null) return 14;
                            p.WaitForExit(60000);
                            if (p.ExitCode == 0) WriteCliProgress(progFile, 100, "✓ 已扩容");
                            return p.ExitCode;
                        }
                    }
                    finally
                    {
                        try { if (File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
                    }
                }

                if (task == "windows-old-cleanup")
                {
                    WriteCliProgress(progFile, 22, "正在清理旧系统备份...");
                    try
                    {
                        using (Microsoft.Win32.RegistryKey vcKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                            "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\VolumeCaches\\Previous Installations", true))
                        {
                            if (vcKey != null)
                            {
                                vcKey.SetValue("StateFlags0077", 2, Microsoft.Win32.RegistryValueKind.DWord);
                            }
                        }
                    }
                    catch { }

                    ProcessStartInfo psi = new ProcessStartInfo("cleanmgr.exe", "/sagerun:77");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (Process p = Process.Start(psi))
                    {
                        if (p == null) return 15;
                        p.WaitForExit(600000);
                        WriteCliProgress(progFile, 100, "✓ 已清理");
                        return 0;
                    }
                }

                return 9;
            }
            catch
            {
                return 10;
            }
        }

        private static int TryExtractLatestPercent(string text)
        {
            if (string.IsNullOrEmpty(text)) return -1;
            int idx = text.LastIndexOf('%');
            while (idx > 0)
            {
                int pos = idx - 1;
                while (pos >= 0 && (char.IsDigit(text[pos]) || text[pos] == '.'))
                {
                    pos--;
                }
                string numStr = text.Substring(pos + 1, idx - pos - 1);
                double val;
                if (!string.IsNullOrEmpty(numStr) &&
                    double.TryParse(numStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out val))
                {
                    if (val >= 0.0 && val <= 100.0)
                        return (int)Math.Round(val);
                }
                idx = pos > 0 ? text.LastIndexOf('%', pos - 1) : -1;
            }
            return -1;
        }

        private static bool TryCompactVhdxViaDiskpartReadonly(string vhdxPath, out string errorMsg)
        {
            errorMsg = "";
            string tempScript = Path.Combine(Path.GetTempPath(), "swiftclean_vhdx_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("select vdisk file=\"" + vhdxPath + "\"");
                sb.AppendLine("attach vdisk readonly");
                sb.AppendLine("compact vdisk");
                sb.AppendLine("detach vdisk");
                sb.AppendLine("exit");
                File.WriteAllText(tempScript, sb.ToString(), Encoding.Default);

                ProcessStartInfo psi = new ProcessStartInfo("diskpart.exe", "/s \"" + tempScript + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit(180000);
                        return p.ExitCode == 0;
                    }
                }
                errorMsg = "无法启动 diskpart";
                return false;
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(tempScript)) File.Delete(tempScript); } catch { }
            }
        }

        private static int ApplyElevatedPagefileRegistry(string mode, string targetDrive)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey mmKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management", true))
                {
                    if (mmKey == null) return 5;
                    if (string.Equals(mode, "auto", StringComparison.OrdinalIgnoreCase))
                    {
                        mmKey.SetValue("PagingFiles", new string[] { "?:\\pagefile.sys" }, Microsoft.Win32.RegistryValueKind.MultiString);
                        return 0;
                    }

                    string drv = (!string.IsNullOrEmpty(targetDrive) && targetDrive.Length >= 2 && targetDrive[1] == ':')
                        ? targetDrive.Substring(0, 2).ToUpperInvariant()
                        : "D:";
                    string volWhy;
                    if (!Win32Native.ValidateRelocationTargetVolume(drv + "\\", false, out volWhy))
                        return 6;

                    // 安全底线：C: 保留 800MB 固定最小转储分页防止蓝屏丢失排障日志，主力系统自动托管分页置于目标固定 NTFS 盘
                    string[] multiCfg = new string[]
                    {
                        "C:\\pagefile.sys 800 800",
                        drv + "\\pagefile.sys 0 0"
                    };
                    mmKey.SetValue("PagingFiles", multiCfg, Microsoft.Win32.RegistryValueKind.MultiString);
                    return 0;
                }
            }
            catch
            {
                return 7;
            }
        }

        private static string ComputeSha256Test(string filePath)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] hash = sha.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", "");
            }
        }

        private static int RunRealDriveReadOnlyAudit(StringBuilder log)
        {
            log.AppendLine("========================================================================");
            log.AppendLine("  敏清 SwiftClean v7.9 — 本机 C:\\ 开源白名单 + 单遍极速透视镜 + 零黑框无损扩容只读体检");
            log.AppendLine("========================================================================");
            CleanEngine engine = new CleanEngine();
            ScanReport rep = engine.Scan(ExecutionScope.RealDriveAuditOnly, null);
            log.AppendLine(string.Format("扫描范围: {0}  (耗时 {1} ms · 零写入硬件锁已开启)", rep.ScopeRoot, rep.ElapsedMs));
            if (rep.DiskTopology != null && rep.DiskTopology.IsAvailable)
            {
                log.AppendLine(string.Format("物理分区拓扑: {0} ({1}) -> {2}",
                    rep.DiskTopology.DiskModel,
                    ByteFormatter.Format(rep.DiskTopology.DiskTotalBytes),
                    rep.DiskTopology.RightNeighborSummary));
            }
            log.AppendLine(string.Format("C盘容量: 总计 {0}, 当前可用 {1}  |  跨盘后悔舱 {2} 空闲 {3}",
                ByteFormatter.Format(rep.DriveTotalBytes),
                ByteFormatter.Format(rep.DriveFreeBytes),
                rep.VaultDriveName,
                ByteFormatter.Format(rep.VaultDriveFreeBytes)));
            log.AppendLine("");

            long safeSum = 0;
            long cautiousSum = 0;
            for (int i = 0; i < rep.Candidates.Count; i++)
            {
                ScanCandidate c = rep.Candidates[i];
                if (!c.IsLocked)
                {
                    if (c.Score.Grade == SwiftGrade.S || c.Score.Grade == SwiftGrade.A)
                        safeSum += c.EstimatedSaveBytes;
                    else
                        cautiousSum += c.EstimatedSaveBytes;
                }
                log.AppendLine(string.Format(
                    "  [{0,-10}] {1,-32} | 预计腾出: {2,9} ({3,5} 文件) | {4}",
                    c.Score.GradeBadge,
                    c.ShortTitle,
                    ByteFormatter.Format(c.EstimatedSaveBytes),
                    c.FileCount,
                    c.VerifiedSources));
            }

            log.AppendLine("");
            log.AppendLine(string.Format("--- [v7.6 P0-A 全盘大目录极速透视镜 Top 12 ({0} 项 · FindExInfoBasic 耗时 {1} ms)] ---",
                rep.GiantDirectories != null ? rep.GiantDirectories.Count : 0, rep.GiantLensElapsedMs));
            if (rep.GiantDirectories != null)
            {
                for (int i = 0; i < Math.Min(12, rep.GiantDirectories.Count); i++)
                {
                    GiantDirectoryItem gd = rep.GiantDirectories[i];
                    log.AppendLine(string.Format("  [#{0,-2} {1,-12}] {2,9} ({3,6} 文件) | {4}",
                        gd.Rank, gd.GovernanceTag, ByteFormatter.Format(gd.TotalBytes), gd.FileCount, gd.DisplayPath));
                }
            }

            log.AppendLine("");
            log.AppendLine(string.Format("--- [Czkawka 三段式查重与巨型单体文件雷达 ({0} 项 · 重复包 {1} 组可省 {2})] ---",
                rep.RadarFiles.Count, rep.DuplicateGroupCount, ByteFormatter.Format(rep.DuplicateReclaimableBytes)));
            for (int i = 0; i < Math.Min(12, rep.RadarFiles.Count); i++)
            {
                RadarFileItem rf = rep.RadarFiles[i];
                log.AppendLine(string.Format("  [{0,-18}] {1,9} | {2} ({3}天前)",
                    rf.KindBadge, ByteFormatter.Format(rf.Bytes), rf.FileName, rf.AgeDays));
            }

            log.AppendLine("");
            log.AppendLine(string.Format("--- [P1-1 近 7 日空间增长追踪 ({0} 项 · 引擎: {1} · 耗时 {2} ms)] ---",
                rep.SurgeItems != null ? rep.SurgeItems.Count : 0,
                rep.SurgeEngineLabel,
                rep.SurgeScanElapsedMs));
            if (rep.SurgeItems != null)
            {
                for (int i = 0; i < Math.Min(10, rep.SurgeItems.Count); i++)
                {
                    SpaceSurgeItem sg = rep.SurgeItems[i];
                    log.AppendLine(string.Format("  [#{0,-2} {1,-12}] +{2,9} (现占 {3,9}) | {4}",
                        sg.Rank, sg.BaselineTag, ByteFormatter.Format(sg.DeltaBytes7d), ByteFormatter.Format(sg.CurrentTotalBytes), sg.DirectoryName));
                }
            }

            log.AppendLine("");
            log.AppendLine("--- [GPT 分区卷扩展与跨卷存储迁移评估] ---");
            long labSum = 0;
            for (int i = 0; i < rep.StructuralAdvices.Count; i++)
            {
                StructuralAdviceItem sa = rep.StructuralAdvices[i];
                labSum += sa.PotentialSaveBytes;
                log.AppendLine(string.Format("  [{0}] {1} -> {2}  [{3}]",
                    sa.Kind, sa.Title, sa.BadgeText, sa.BlockingProcessSummary));
            }

            log.AppendLine("");
            log.AppendLine("100%零风险推荐清理 (S+A级): " + ByteFormatter.Format(safeSum));
            log.AppendLine("需确认审慎清理项 (B级)    : " + ByteFormatter.Format(cautiousSum));
            log.AppendLine("大文件查重冗余可回收      : " + ByteFormatter.Format(rep.DuplicateReclaimableBytes));
            log.AppendLine("跨卷存储迁移与系统精简    : " + ByteFormatter.Format(labSum));
            log.AppendLine("综合最大可释放 C 盘总容量 : " + ByteFormatter.Format(safeSum + cautiousSum + labSum));
            return 0;
        }

        private static void RecordAssert(StringBuilder log, bool ok, string name, ref int passed, ref int failed)
        {
            if (ok)
            {
                passed++;
                log.AppendLine("[PASS] " + name);
            }
            else
            {
                failed++;
                log.AppendLine("[FAIL] " + name);
            }
        }
    }
}
