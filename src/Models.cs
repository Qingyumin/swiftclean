using System;
using System.Collections.Generic;

namespace SwiftClean
{
    /// <summary>
    /// 自研四级清晰分级体系：让用户 1 秒看懂每项该怎么处理
    /// S级 (必清大户): 体积大、开源多方共识纯垃圾，默认勾选
    /// A级 (纯净秒清): 开源共识纯缓存或内核无损压实，不影响运行与登录态，默认勾选
    /// B级 (审慎瘦身): 需用户知情确认的冷工作区/旧安装包/AI远期快照/缩略图，真机默认不勾，走跨盘后悔舱
    /// L级 (免碰铁锁): 系统核心、聊天记录、接收文档、设计原稿、密码库及全部名单外目录
    /// </summary>
    public enum SwiftGrade
    {
        S = 0,
        A = 1,
        B = 2,
        L = 3
    }

    public enum ReclaimChannel
    {
        DirectShred = 0,
        CrossDriveVault = 1,
        WofCompress = 2,
        HardLocked = 3,
        HardLinkDedup = 4
    }

    public enum ExecutionScope
    {
        /// <summary>隔离靶场演练态：严格限制在 %TEMP%\SwiftClean_TargetRange 内读写</summary>
        SandboxTargetRange = 0,
        /// <summary>本机 C:\ 只读体检态（供 CLI --cli audit 或只读锁使用）</summary>
        RealDriveAuditOnly = 1,
        /// <summary>本机 C:\ 真机安全清理态：仅限开源共识白名单，支持迁入 D:\ 跨盘后悔舱一键还原</summary>
        LiveAuthorized = 2
    }

    public sealed class ScoreBreakdown
    {
        public int TotalScore { get; set; }
        public int VolumeScore { get; set; }
        public int ColdnessScore { get; set; }
        public int SafetyScore { get; set; }
        public SwiftGrade Grade { get; set; }
        public string GradeBadge { get; set; }
        public string GradeTitle { get; set; }
        public string OneLineSummary { get; set; }
        public string ActionAdvice { get; set; }

        public ScoreBreakdown()
        {
            GradeBadge = "L";
            GradeTitle = "L级 · 免碰铁锁";
            OneLineSummary = "安全底座硬锁保护，不进入清理池";
            ActionAdvice = "物理禁用勾选";
        }
    }

    /// <summary>
    /// 规则内文件级透明预览条目（支持单文件取消勾选排除，消除黑盒焦虑）
    /// </summary>
    public sealed class CandidateFileEntry
    {
        public string FullPath { get; set; }
        public string FileName { get; set; }
        public long Bytes { get; set; }
        public int AgeDays { get; set; }
        public bool IsExcluded { get; set; }
    }

    /// <summary>
    /// 对标 WizTree + Czkawka 的大文件与三段式指纹重复包雷达条目
    /// </summary>
    public sealed class RadarFileItem
    {
        public string Id { get; set; }
        public string FileName { get; set; }
        public string FullPath { get; set; }
        public string DirectoryPath { get; set; }
        public long Bytes { get; set; }
        public int AgeDays { get; set; }
        public bool IsDuplicateCopy { get; set; }
        public int DuplicateGroupCount { get; set; }
        public string DuplicateHashShort { get; set; }
        public string KindBadge { get; set; }
        public string SafetyAdvice { get; set; }
        public bool CanMoveToVault { get; set; }
        public bool IsCheckedForVault { get; set; }
        public bool IsMoved { get; set; }
        public bool IsSystemGiant { get; set; }
        public string MasterOriginalPath { get; set; }
        public bool CanHardlinkMerge { get; set; }
        public bool IsHardlinkMerged { get; set; }
    }

    /// <summary>
    /// P0-A: 对标 WizTree / Everything 的全盘大目录极速透视条目（FindExInfoBasic 内核枚举，只读零误删）
    /// </summary>
    public sealed class GiantDirectoryItem
    {
        public int Rank { get; set; }
        public string DirectoryName { get; set; }
        public string FullPath { get; set; }
        public string DisplayPath { get; set; }
        public long TotalBytes { get; set; }
        public int FileCount { get; set; }
        public string LargestFileName { get; set; }
        public long LargestFileBytes { get; set; }
        public string GovernanceTag { get; set; }
        public bool IsUnlistedBlindSpot { get; set; }
        public bool CanQuickRelocate { get; set; }
        public bool IsOrphanAppDataCandidate { get; set; }
        public int OrphanConfidenceScore { get; set; }
        public string OrphanEvidenceSummary { get; set; }

        public GiantDirectoryItem()
        {
            DirectoryName = "";
            FullPath = "";
            DisplayPath = "";
            LargestFileName = "";
            GovernanceTag = "名单外大户";
            OrphanEvidenceSummary = "";
        }
    }

    /// <summary>
    /// C 盘结构性治本扩容实验室条目（支持进程占用预检、安全跨盘软链热搬家与一键逆向迁回）
    /// </summary>
    public sealed class RedundantDriverEntry
    {
        public string PublishedInf { get; set; }
        public string OriginalInf { get; set; }
        public string ProviderName { get; set; }
        public string ClassName { get; set; }
        public string ClassGuid { get; set; }
        public string DriverVersionText { get; set; }
        public DateTime DriverDate { get; set; }
        public Version ParsedVersion { get; set; }
        public long EstimatedBytes { get; set; }
    }

    public sealed class DiskPartitionSlice
    {
        public int PartitionNumber { get; set; }
        public string Label { get; set; }
        public string DriveLetter { get; set; }
        public string RoleTag { get; set; }
        public long OffsetBytes { get; set; }
        public long SizeBytes { get; set; }
        public long FreeBytes { get; set; }
        public bool IsUnallocated { get; set; }
        public bool IsCDrive { get; set; }
        public bool IsRightAdjacentToC { get; set; }
    }

    public sealed class SystemDiskTopology
    {
        public bool IsAvailable { get; set; }
        public int DiskNumber { get; set; }
        public string DiskModel { get; set; }
        public long DiskTotalBytes { get; set; }
        public long CDriveOffsetBytes { get; set; }
        public long CDriveSizeBytes { get; set; }
        public long RightAdjacentUnallocatedBytes { get; set; }
        public long TailUnallocatedBytes { get; set; }
        public bool CanExtendCOnline { get; set; }
        public string RightNeighborSummary { get; set; }
        public List<DiskPartitionSlice> Slices { get; set; }

        public SystemDiskTopology()
        {
            DiskModel = "";
            RightNeighborSummary = "";
            Slices = new List<DiskPartitionSlice>();
        }
    }

    public sealed class StructuralAdviceItem
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string TargetPath { get; set; }
        public string DestinationPath { get; set; }
        public long CurrentBytes { get; set; }
        public long PotentialSaveBytes { get; set; }
        public string BadgeText { get; set; }
        public string SafeCommand { get; set; }
        public string RiskNote { get; set; }
        public bool IsHibernationRule { get; set; }
        public string HibernationState { get; set; }
        public long FullReclaimBytes { get; set; }
        public bool IsPagefileTuningRule { get; set; }
        public bool IsPagefileAlreadyOffC { get; set; }
        public bool IsVhdxCompactionRule { get; set; }
        public bool IsSqliteVacuumRule { get; set; }
        public List<string> SqliteVacuumTargets { get; set; }
        public bool IsDriverCleanupRule { get; set; }
        public bool IsWinSxSCleanupRule { get; set; }
        public bool IsWindowsOldRule { get; set; }
        public bool IsVssShadowCleanupRule { get; set; }
        public List<string> RemovableShadowCopyIds { get; set; }
        public int KeptLatestShadowCount { get; set; }
        public bool IsSearchIndexCompactRule { get; set; }
        public bool IsKnownFolderRedirectRule { get; set; }
        public string KnownFolderKey { get; set; }
        public bool IsAlreadyRedirected { get; set; }
        public bool IsWslDistroRelocationRule { get; set; }
        public string WslDistroName { get; set; }
        public int WslDefaultUid { get; set; }
        public bool IsOnlinePartitionExtendRule { get; set; }
        public bool IsAlreadyJunction { get; set; }
        public bool IsProcessRunning { get; set; }
        public bool IsCustomRelocation { get; set; }
        public int ActiveHandleCount { get; set; }
        public string BlockingProcessSummary { get; set; }
        public List<string> RemovableDriverInfs { get; set; }

        public StructuralAdviceItem()
        {
            KnownFolderKey = "";
            WslDistroName = "";
            HibernationState = "";
            RemovableDriverInfs = new List<string>();
            RemovableShadowCopyIds = new List<string>();
            SqliteVacuumTargets = new List<string>();
        }
    }

    /// <summary>
    /// 指定跨盘后悔仓配置（持久化保存用户指定的跨盘目录与到期提醒天数）
    /// </summary>
    public sealed class VaultSettings
    {
        public string CustomVaultRoot { get; set; }
        public int RetentionDays { get; set; }

        public VaultSettings()
        {
            CustomVaultRoot = "";
            RetentionDays = 14;
        }
    }

    /// <summary>
    /// 跨盘后悔仓历史批次摘要（支持到期天数建议、延期保留、一键原路归位或彻底释放）
    /// </summary>
    public sealed class VaultBatchSummary
    {
        public string BatchId { get; set; }
        public string ManifestPath { get; set; }
        public string VaultFolder { get; set; }
        public string CreatedAtDisplay { get; set; }
        public DateTime CreatedUtc { get; set; }
        public int AgeDays { get; set; }
        public int RemainingDays { get; set; }
        public bool IsExpiredAdvisoryDue { get; set; }
        public string SampleNamesSummary { get; set; }
        public int FileCount { get; set; }
        public long TotalBytes { get; set; }
    }

    /// <summary>
    /// P1-1: 7 日空间暴涨追凶榜条目（融合历史目录树快照差分 ΔBytes 与近 7 日热写入追踪）
    /// </summary>
    public sealed class SpaceSurgeItem
    {
        public int Rank { get; set; }
        public string DirectoryName { get; set; }
        public string FullPath { get; set; }
        public long CurrentTotalBytes { get; set; }
        public long DeltaBytes7d { get; set; }
        public long RecentHotWriteBytes7d { get; set; }
        public int FileCount { get; set; }
        public int RecentFileCount7d { get; set; }
        public string BaselineTag { get; set; }
        public string TopCulpritFile { get; set; }
        public long TopCulpritBytes { get; set; }
    }

    public sealed class DirectorySnapshotEntry
    {
        public string Path { get; set; }
        public long TotalBytes { get; set; }
        public int FileCount { get; set; }
    }

    public sealed class DirectorySpaceSnapshot
    {
        public string DateKey { get; set; }
        public string CapturedAtIso { get; set; }
        public List<DirectorySnapshotEntry> Entries { get; set; }

        public DirectorySpaceSnapshot()
        {
            DateKey = "";
            CapturedAtIso = "";
            Entries = new List<DirectorySnapshotEntry>();
        }
    }

    public sealed class ScanCandidate
    {
        public string Id { get; set; }
        public string RuleId { get; set; }
        public string DomainKey { get; set; }
        public string Title { get; set; }
        public string ShortTitle { get; set; }
        public string ShortNote { get; set; }
        public string SafetyPromise { get; set; }
        public string CautionBanner { get; set; }
        public string Category { get; set; }
        public string FullPath { get; set; }
        public string DisplayPath { get; set; }

        public long LogicalBytes { get; set; }
        public long PhysicalClusterBytes { get; set; }
        public long EstimatedSaveBytes { get; set; }
        public int FileCount { get; set; }
        public int SkippedLockedCount { get; set; }
        public int SkippedReparseCount { get; set; }
        public int SkippedCloudCount { get; set; }

        public int IdleDays { get; set; }
        public int ActiveHandles { get; set; }
        public string HandleSummary { get; set; }

        public string VerifiedSources { get; set; }
        public string ProofSummary { get; set; }
        public string FuseStatusTitle { get; set; }
        public string FuseStatusDetail { get; set; }

        public ReclaimChannel Channel { get; set; }
        public string ChannelBadge { get; set; }
        public ScoreBreakdown Score { get; set; }

        public bool IsLocked { get; set; }
        public bool IsChecked { get; set; }
        public bool IsExecuted { get; set; }
        public bool IsExpandedPreview { get; set; }
        public bool IsColdMediaCapsule { get; set; }
        public string ExecutedBadge { get; set; }

        public List<string> EligibleFiles { get; set; }
        public List<CandidateFileEntry> TopFiles { get; set; }
        public HashSet<string> ExcludedFilePaths { get; set; }
        public Dictionary<string, string> HardLinkMasterByDuplicate { get; set; }

        public ScanCandidate()
        {
            DomainKey = "SYS";
            SafetyPromise = "";
            CautionBanner = "";
            EligibleFiles = new List<string>();
            TopFiles = new List<CandidateFileEntry>();
            ExcludedFilePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HardLinkMasterByDuplicate = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Score = new ScoreBreakdown();
            HandleSummary = "0 活跃句柄";
            ExecutedBadge = "";
        }

        public long EffectiveSaveBytes
        {
            get
            {
                if (IsLocked || IsExecuted) return IsLocked ? PhysicalClusterBytes : EstimatedSaveBytes;
                if (ExcludedFilePaths == null || ExcludedFilePaths.Count == 0)
                    return EstimatedSaveBytes;
                long deducted = 0;
                for (int i = 0; i < TopFiles.Count; i++)
                {
                    if (TopFiles[i].IsExcluded)
                        deducted += TopFiles[i].Bytes;
                }
                return Math.Max(0L, EstimatedSaveBytes - deducted);
            }
        }

        public string FormattedPhysicalSize
        {
            get { return ByteFormatter.Format(IsLocked ? PhysicalClusterBytes : EffectiveSaveBytes); }
        }
    }

    public sealed class ScanReport
    {
        public ExecutionScope Scope { get; set; }
        public string ScopeRoot { get; set; }
        public long DriveTotalBytes { get; set; }
        public long DriveFreeBytes { get; set; }
        public string VaultDriveName { get; set; }
        public long VaultDriveFreeBytes { get; set; }
        public DateTime ScannedAtLocal { get; set; }
        public long ElapsedMs { get; set; }
        public List<ScanCandidate> Candidates { get; set; }
        public List<StructuralAdviceItem> StructuralAdvices { get; set; }
        public List<GiantDirectoryItem> GiantDirectories { get; set; }
        public long GiantLensElapsedMs { get; set; }
        public List<RadarFileItem> RadarFiles { get; set; }
        public List<SpaceSurgeItem> SurgeItems { get; set; }
        public string SurgeEngineLabel { get; set; }
        public long SurgeScanElapsedMs { get; set; }
        public List<VaultBatchSummary> VaultBatches { get; set; }
        public string ActiveVaultRoot { get; set; }
        public int VaultRetentionDays { get; set; }
        public int ExpiredVaultBatchCount { get; set; }
        public long ExpiredVaultBytes { get; set; }
        public long DuplicateReclaimableBytes { get; set; }
        public int DuplicateGroupCount { get; set; }
        public SystemDiskTopology DiskTopology { get; set; }
        public bool ReverseVerifyPassed { get; set; }
        public int ReverseVerifyCheckedFiles { get; set; }
        public int ReverseVerifyPrunedFiles { get; set; }
        public int OrthogonalPrunedDirs { get; set; }
        public long SqliteReclaimableBytes { get; set; }
        public int OrphanAppDataCount { get; set; }
        public int VerifiedChromiumPartitionCount { get; set; }
        public int DeadWorkspaceCount { get; set; }
        public string ReverseVerifySummary { get; set; }
        public List<string> ReverseVerifyNotes { get; set; }

        public ScanReport()
        {
            VaultDriveName = "";
            ActiveVaultRoot = "";
            VaultRetentionDays = 14;
            SurgeEngineLabel = "FindEx极速流";
            ReverseVerifyPassed = true;
            ReverseVerifySummary = "";
            ReverseVerifyNotes = new List<string>();
            DiskTopology = new SystemDiskTopology();
            Candidates = new List<ScanCandidate>();
            StructuralAdvices = new List<StructuralAdviceItem>();
            GiantDirectories = new List<GiantDirectoryItem>();
            RadarFiles = new List<RadarFileItem>();
            SurgeItems = new List<SpaceSurgeItem>();
            VaultBatches = new List<VaultBatchSummary>();
            ScannedAtLocal = DateTime.Now;
        }
    }

    public sealed class VaultFileRecord
    {
        public string OriginalPath { get; set; }
        public string VaultStoredPath { get; set; }
        public long Bytes { get; set; }
        public long LastWriteTicksUtc { get; set; }
        public string Sha256 { get; set; }
    }

    public sealed class VaultBatchManifest
    {
        public string BatchId { get; set; }
        public string CreatedAtIso { get; set; }
        public string ExpiresAtIso { get; set; }
        public string SnoozeUntilIso { get; set; }
        public string SourceSummary { get; set; }
        public string VaultFolder { get; set; }
        public long TotalMovedBytes { get; set; }
        public List<VaultFileRecord> Files { get; set; }

        public VaultBatchManifest()
        {
            SnoozeUntilIso = "";
            SourceSummary = "";
            Files = new List<VaultFileRecord>();
        }
    }

    public sealed class ExecutionResult
    {
        public bool Success { get; set; }
        public string BatchId { get; set; }
        public long ReclaimedPhysicalBytes { get; set; }
        public long ShreddedBytes { get; set; }
        public long VaultedBytes { get; set; }
        public long WofSavedBytes { get; set; }
        public long HardlinkDedupBytes { get; set; }
        public int ProcessedFiles { get; set; }
        public int SkippedBusyFiles { get; set; }
        public string VaultManifestPath { get; set; }
        public string Message { get; set; }
    }

    public static class ByteFormatter
    {
        public static string Format(long bytes)
        {
            if (bytes < 0) bytes = 0;
            double b = (double)bytes;
            if (b >= 1073741824.0)
                return string.Format("{0:F2} GB", b / 1073741824.0);
            if (b >= 1048576.0)
                return string.Format("{0:F1} MB", b / 1048576.0);
            if (b >= 1024.0)
                return string.Format("{0:F0} KB", b / 1024.0);
            return string.Format("{0} B", bytes);
        }

        public static void SplitValueAndUnit(long bytes, out string numberPart, out string unitPart)
        {
            if (bytes < 0) bytes = 0;
            double b = (double)bytes;
            if (b >= 1073741824.0)
            {
                numberPart = string.Format("{0:F2}", b / 1073741824.0);
                unitPart = "GB";
                return;
            }
            if (b >= 1048576.0)
            {
                numberPart = string.Format("{0:F2}", b / 1048576.0);
                unitPart = "MB";
                return;
            }
            if (b >= 1024.0)
            {
                numberPart = string.Format("{0:F1}", b / 1024.0);
                unitPart = "KB";
                return;
            }
            numberPart = bytes.ToString();
            unitPart = "B";
        }
    }
}
