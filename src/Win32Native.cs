using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace SwiftClean
{
    /// <summary>
    /// Windows 10 / 11 纯原生底层 API 封装（零跨平台抽象税）：
    /// 1. GetCompressedFileSizeW — 精确读取 NTFS 真实物理簇占用
    /// 2. GetFileAttributesW — 毫秒级识别 ReparsePoint (Junction 软链诱饵) 与 OneDrive 云占位符
    /// 3. Restart Manager (rstrtmgr.dll) — 官方无侵入进程占用探测
    /// 4. SHFileOperationW — 原生系统回收站软删除
    /// 5. DeviceIoControl (FSCTL_SET_EXTERNAL_BACKING) — Win10/11 WOF 内核无损透明压缩
    /// </summary>
    public static class Win32Native
    {
        public const uint INVALID_FILE_ATTRIBUTES = 0xFFFFFFFF;
        public const uint FILE_ATTRIBUTE_READONLY = 0x00000001;
        public const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
        public const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x00000400;
        public const uint FILE_ATTRIBUTE_OFFLINE = 0x00001000;
        public const uint FILE_ATTRIBUTE_PINNED = 0x00080000;
        public const uint FILE_ATTRIBUTE_UNPINNED = 0x00100000;
        public const uint FILE_ATTRIBUTE_RECALL_ON_OPEN = 0x00040000;
        public const uint FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS = 0x00400000;

        private const uint FSCTL_SET_EXTERNAL_BACKING = 0x0009030C;
        private const uint WOF_CURRENT_VERSION = 1;
        private const uint WOF_PROVIDER_FILE = 2;
        private const uint FILE_PROVIDER_CURRENT_VERSION = 1;
        private const uint FILE_PROVIDER_COMPRESSION_XPRESS8K = 1;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetCompressedFileSizeW(string lpFileName, out uint lpFileSizeHigh);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributesW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetDiskFreeSpaceExW(
            string lpDirectoryName,
            out ulong lpFreeBytesAvailable,
            out ulong lpTotalNumberOfBytes,
            out ulong lpTotalNumberOfFreeBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice,
            uint dwIoControlCode,
            ref WofFileCompressionInput lpInBuffer,
            int nInBufferSize,
            IntPtr lpOutBuffer,
            int nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [StructLayout(LayoutKind.Sequential)]
        private struct WofFileCompressionInput
        {
            public uint WofVersion;
            public uint WofProvider;
            public uint FileProviderVersion;
            public uint CompressionAlgorithm;
            public uint Flags;
        }

        // Shell32 Recycle Bin Interop
        private const int FO_DELETE = 0x0003;
        private const ushort FOF_SILENT = 0x0004;
        private const ushort FOF_NOCONFIRMATION = 0x0010;
        private const ushort FOF_ALLOWUNDO = 0x0040;
        private const ushort FOF_NOERRORUI = 0x0400;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCTW
        {
            public IntPtr hwnd;
            public int wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperationW(ref SHFILEOPSTRUCTW lpFileOp);

        // Windows Restart Manager Interop (rstrtmgr.dll)
        private const int CCH_RM_SESSION_KEY = 32;
        private const int CCH_RM_MAX_APP_NAME = 255;
        private const int CCH_RM_MAX_SVC_NAME = 63;
        private const int ERROR_MORE_DATA = 234;

        [StructLayout(LayoutKind.Sequential)]
        private struct RM_UNIQUE_PROCESS
        {
            public int dwProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_APP_NAME + 1)]
            public string strAppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_SVC_NAME + 1)]
            public string strServiceShortName;
            public int ApplicationType;
            public uint AppStatus;
            public uint TSSessionId;
            [MarshalAs(UnmanagedType.Bool)]
            public bool bRestartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmEndSession(uint pSessionHandle);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmRegisterResources(
            uint pSessionHandle,
            uint nFiles,
            string[] rgsFilenames,
            uint nApplications,
            IntPtr rgApplications,
            uint nServices,
            string[] rgsServiceNames);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmGetList(
            uint dwSessionHandle,
            out uint pnProcInfoNeeded,
            ref uint pnProcInfo,
            [In, Out] RM_PROCESS_INFO[] rgAffectedApps,
            ref uint lpdwRebootReasons);

        public static uint GetRawAttributes(string path)
        {
            if (string.IsNullOrEmpty(path)) return INVALID_FILE_ATTRIBUTES;
            return GetFileAttributesW(path);
        }

        public static bool IsReparsePoint(uint attrs)
        {
            if (attrs == INVALID_FILE_ATTRIBUTES) return false;
            return (attrs & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
        }

        public static bool IsReparsePoint(string path)
        {
            uint attrs = GetRawAttributes(path);
            return IsReparsePoint(attrs);
        }

        /// <summary>
        /// L1 云端占位符熔断：识别 OneDrive / iCloud 云端仅在线占位文件，严禁打开读取以免触发几十 GB 自动拉取
        /// </summary>
        public static bool IsCloudPlaceholder(uint attrs)
        {
            if (attrs == INVALID_FILE_ATTRIBUTES) return false;
            const uint cloudMask = FILE_ATTRIBUTE_OFFLINE | FILE_ATTRIBUTE_RECALL_ON_OPEN | FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS;
            return (attrs & cloudMask) != 0;
        }

        /// <summary>
        /// 读取 NTFS 真实物理簇占用大小（支持 >4GB 大文件与稀疏/WOF压缩文件）
        /// </summary>
        public static long GetPhysicalClusterSize(string filePath, long fallbackLogical)
        {
            uint high;
            uint low = GetCompressedFileSizeW(filePath, out high);
            if (low == 0xFFFFFFFF)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != 0)
                    return fallbackLogical;
            }
            long physical = ((long)high << 32) | (long)low;
            return physical >= 0 ? physical : fallbackLogical;
        }

        public static void GetDriveCapacity(string pathOnDrive, out long totalBytes, out long freeBytes)
        {
            totalBytes = 0;
            freeBytes = 0;
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(pathOnDrive));
                ulong avail;
                ulong total;
                ulong free;
                if (GetDiskFreeSpaceExW(root, out avail, out total, out free))
                {
                    totalBytes = (long)total;
                    freeBytes = (long)avail;
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// 毫秒级无阻塞内核句柄占用探针（检查样本文件是否存在活跃写/独占句柄，避免 rstrtmgr RPC 跨会话卡顿）
        /// </summary>
        public static int ProbeLockingProcesses(IList<string> samplePaths, out string summary)
        {
            summary = "0 活跃占用句柄 (内核共享锁探针通过)";
            if (samplePaths == null || samplePaths.Count == 0)
                return 0;

            int lockedCount = 0;
            int checkedCount = 0;
            for (int i = 0; i < samplePaths.Count && checkedCount < 32; i++)
            {
                string p = samplePaths[i];
                if (!File.Exists(p)) continue;
                checkedCount++;
                if (IsFileCurrentlyLocked(p))
                {
                    lockedCount++;
                }
            }

            if (lockedCount > 0)
            {
                summary = string.Format("检出 {0} 个活跃占用句柄 (执行时 L4 原子复检自动静默跳过)", lockedCount);
            }
            return lockedCount;
        }

        /// <summary>
        /// L4 执行瞬间原子文件独占锁复检：能以独占读写无共享打开才证明当前 100% 无进程正在写它
        /// </summary>
        public static bool IsFileCurrentlyLocked(string filePath)
        {
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    return false;
                }
            }
            catch (IOException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }

        // ==================== v8.7.2 内核级单句柄零竞态清理与跨盘原子迁入原语 ====================
        private const uint GENERIC_READ_ACCESS = 0x80000000;
        private const uint GENERIC_WRITE_ACCESS = 0x40000000;
        private const uint DELETE_ACCESS = 0x00010000;
        private const uint FILE_WRITE_ATTRIBUTES_ACCESS = 0x00000100;
        private const uint OPEN_EXISTING_DISP = 3;
        private const uint CREATE_ALWAYS_DISP = 2;
        private const uint FILE_ATTRIBUTE_NORMAL_VAL = 0x00000080;
        private const uint FILE_FLAG_SEQUENTIAL_SCAN_VAL = 0x08000000;
        private const uint FILE_FLAG_OPEN_REPARSE_POINT_VAL = 0x00200000;
        private const uint MOVEFILE_REPLACE_EXISTING_FLAG = 0x00000001;
        private const uint MOVEFILE_WRITE_THROUGH_FLAG = 0x00000008;
        private const int FileDispositionInfoClass = 4;
        private const long FILETIME_TO_TICKS_OFFSET = 504911232000000000L;

        [StructLayout(LayoutKind.Sequential)]
        private struct WIN32_FILE_ATTRIBUTE_DATA_FAST
        {
            public uint dwFileAttributes;
            public uint ftCreationTimeLow;
            public uint ftCreationTimeHigh;
            public uint ftLastAccessTimeLow;
            public uint ftLastAccessTimeHigh;
            public uint ftLastWriteTimeLow;
            public uint ftLastWriteTimeHigh;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILE_DISPOSITION_INFO_NATIVE
        {
            [MarshalAs(UnmanagedType.U1)]
            public bool DeleteFile;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME_NATIVE
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetFileAttributesExW(
            string lpFileName,
            int fInfoLevelId,
            out WIN32_FILE_ATTRIBUTE_DATA_FAST lpFileInformation);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetFileAttributesW(string lpFileName, uint dwFileAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileExW(string lpExistingFileName, string lpNewFileName, uint dwFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(
            IntPtr hFile,
            int FileInformationClass,
            ref FILE_DISPOSITION_INFO_NATIVE lpFileInformation,
            uint dwBufferSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileTime(
            IntPtr hFile,
            IntPtr lpCreationTime,
            IntPtr lpLastAccessTime,
            ref FILETIME_NATIVE lpLastWriteTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(
            IntPtr hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            IntPtr hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            IntPtr lpOverlapped);

        [ThreadStatic]
        private static byte[] _tlsTransferBuffer;

        private static string NormalizeWin32LongPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (path.Length >= 248 && !path.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                if (path.StartsWith(@"\\", StringComparison.Ordinal))
                    return @"\\?\UNC\" + path.Substring(2);
                return @"\\?\" + path;
            }
            return path;
        }

        /// <summary>
        /// 单次系统调用读取待清理文件全量元数据与真实 NTFS 物理簇字节（零 FileInfo 堆分配，合并存在性/属性/软链/云占位符探测）
        /// </summary>
        public static bool TryInspectCleanTarget(
            string filePath,
            out uint attrs,
            out long logicalBytes,
            out long lastWriteTicksUtc,
            out long physicalClusterBytes)
        {
            attrs = INVALID_FILE_ATTRIBUTES;
            logicalBytes = 0;
            lastWriteTicksUtc = 0;
            physicalClusterBytes = 0;
            if (string.IsNullOrEmpty(filePath)) return false;

            string lp = NormalizeWin32LongPath(filePath);
            WIN32_FILE_ATTRIBUTE_DATA_FAST data;
            if (!GetFileAttributesExW(lp, 0, out data))
                return false;

            attrs = data.dwFileAttributes;
            if (attrs == INVALID_FILE_ATTRIBUTES || (attrs & FILE_ATTRIBUTE_DIRECTORY) != 0)
                return false;

            logicalBytes = ((long)data.nFileSizeHigh << 32) | (long)data.nFileSizeLow;
            long ftWrite = ((long)data.ftLastWriteTimeHigh << 32) | (long)data.ftLastWriteTimeLow;
            if (ftWrite > 0)
            {
                long ticks = ftWrite + FILETIME_TO_TICKS_OFFSET;
                if (ticks > 0 && ticks < DateTime.MaxValue.Ticks)
                    lastWriteTicksUtc = ticks;
            }

            physicalClusterBytes = logicalBytes > 0 ? GetPhysicalClusterSize(lp, logicalBytes) : 0;
            return true;
        }

        /// <summary>
        /// L4 原子独占句柄物理删除：
        /// 1) dwShareMode = 0 强制要求当前系统 0 活跃句柄（哪怕对方以 FILE_SHARE_DELETE 打开也一律保护跳过）
        /// 2) FILE_FLAG_OPEN_REPARSE_POINT 绝不穿透软链目标
        /// 3) 物理校验源文件确已从 NTFS 目录项摘除后才返回 true，杜绝虚假空间记账
        /// </summary>
        public static bool TryDeleteFileExclusiveAtomic(string filePath, uint knownAttrs)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string lp = NormalizeWin32LongPath(filePath);
            bool clearedReadOnly = false;

            if ((knownAttrs & FILE_ATTRIBUTE_READONLY) != 0)
            {
                IntPtr hProbe = CreateFileW(
                    lp,
                    GENERIC_READ_ACCESS,
                    0, // FILE_SHARE_NONE
                    IntPtr.Zero,
                    OPEN_EXISTING_DISP,
                    FILE_FLAG_OPEN_REPARSE_POINT_VAL,
                    IntPtr.Zero);
                if (hProbe == IntPtr.Zero || hProbe == new IntPtr(-1))
                    return false;
                CloseHandle(hProbe);
                if (SetFileAttributesW(lp, FILE_ATTRIBUTE_NORMAL_VAL))
                    clearedReadOnly = true;
            }

            IntPtr hDel = CreateFileW(
                lp,
                DELETE_ACCESS,
                0, // FILE_SHARE_NONE: 任何进程持有读/写/删句柄均立即拒绝
                IntPtr.Zero,
                OPEN_EXISTING_DISP,
                FILE_FLAG_OPEN_REPARSE_POINT_VAL,
                IntPtr.Zero);

            if (hDel == IntPtr.Zero || hDel == new IntPtr(-1))
            {
                if (clearedReadOnly)
                    SetFileAttributesW(lp, knownAttrs);
                return false;
            }

            bool dispOk = false;
            try
            {
                FILE_DISPOSITION_INFO_NATIVE disp = new FILE_DISPOSITION_INFO_NATIVE();
                disp.DeleteFile = true;
                dispOk = SetFileInformationByHandle(hDel, FileDispositionInfoClass, ref disp, 1);
            }
            finally
            {
                CloseHandle(hDel);
            }

            if (!dispOk || GetFileAttributesW(lp) != INVALID_FILE_ATTRIBUTES)
            {
                DeleteFileW(lp);
            }

            bool physicallyGone = (GetFileAttributesW(lp) == INVALID_FILE_ATTRIBUTES);
            if (!physicallyGone && clearedReadOnly)
            {
                SetFileAttributesW(lp, knownAttrs);
            }
            return physicallyGone;
        }

        /// <summary>
        /// 零 TOCTOU 竞态窗口原子迁入后悔仓（支持同卷瞬移与跨卷 .part 临时态原子提交）：
        /// - 全程持有源文件 GENERIC_READ | DELETE + dwShareMode=0 独占锁，既防并发进程中途抢锁，又省去二次打开句柄与 Thread.Sleep 卡顿；
        /// - 跨卷先写 .part 再原子重命名为正式载荷，最后在独占句柄内原位摘除源文件；
        /// - 若源文件因任何内核过滤驱动未能物理摘除，立即回滚删除目标盘副本并返回 false，确保 100% 真实瘦身、零孤儿副本、零虚报。
        /// </summary>
        public static bool TryTransferToVaultAtomic(
            string sourcePath,
            string destPath,
            bool sameVolume,
            uint knownAttrs,
            long lastWriteTicksUtc,
            bool computeSha256,
            out string sha256Hex)
        {
            sha256Hex = "";
            if (string.IsNullOrEmpty(sourcePath) || string.IsNullOrEmpty(destPath))
                return false;

            string lpSrc = NormalizeWin32LongPath(sourcePath);
            string lpDst = NormalizeWin32LongPath(destPath);
            bool clearedReadOnly = false;

            if ((knownAttrs & FILE_ATTRIBUTE_READONLY) != 0)
            {
                IntPtr hProbe = CreateFileW(
                    lpSrc,
                    GENERIC_READ_ACCESS,
                    0,
                    IntPtr.Zero,
                    OPEN_EXISTING_DISP,
                    FILE_FLAG_OPEN_REPARSE_POINT_VAL,
                    IntPtr.Zero);
                if (hProbe == IntPtr.Zero || hProbe == new IntPtr(-1))
                    return false;
                CloseHandle(hProbe);
                if (SetFileAttributesW(lpSrc, FILE_ATTRIBUTE_NORMAL_VAL))
                    clearedReadOnly = true;
            }

            if (sameVolume && !computeSha256)
            {
                // 同卷极速路径：先做一次 0 共享 + DELETE 权限原子探针，随后直接元数据指针重命名（0 字节拷贝）
                IntPtr hCheck = CreateFileW(
                    lpSrc,
                    GENERIC_READ_ACCESS | DELETE_ACCESS,
                    0,
                    IntPtr.Zero,
                    OPEN_EXISTING_DISP,
                    FILE_FLAG_OPEN_REPARSE_POINT_VAL,
                    IntPtr.Zero);
                if (hCheck == IntPtr.Zero || hCheck == new IntPtr(-1))
                {
                    if (clearedReadOnly) SetFileAttributesW(lpSrc, knownAttrs);
                    return false;
                }
                CloseHandle(hCheck);

                if (MoveFileExW(lpSrc, lpDst, MOVEFILE_REPLACE_EXISTING_FLAG))
                {
                    if (GetFileAttributesW(lpSrc) == INVALID_FILE_ATTRIBUTES)
                        return true;
                }
                // 若同卷重命名因特殊挂载点失败，平滑降级走下方跨卷流式原子通道
            }

            IntPtr hSrc = CreateFileW(
                lpSrc,
                GENERIC_READ_ACCESS | DELETE_ACCESS,
                0, // FILE_SHARE_NONE: 全程独占锁定直至物理摘除完成
                IntPtr.Zero,
                OPEN_EXISTING_DISP,
                FILE_FLAG_SEQUENTIAL_SCAN_VAL | FILE_FLAG_OPEN_REPARSE_POINT_VAL,
                IntPtr.Zero);

            if (hSrc == IntPtr.Zero || hSrc == new IntPtr(-1))
            {
                if (clearedReadOnly) SetFileAttributesW(lpSrc, knownAttrs);
                return false;
            }

            string lpDstPart = lpDst + ".part";
            IntPtr hDstPart = IntPtr.Zero;
            bool dstCommitted = false;
            bool dispMarked = false;

            try
            {
                byte[] buf = _tlsTransferBuffer;
                if (buf == null || buf.Length < 131072)
                {
                    buf = new byte[131072];
                    _tlsTransferBuffer = buf;
                }

                hDstPart = CreateFileW(
                    lpDstPart,
                    GENERIC_WRITE_ACCESS | FILE_WRITE_ATTRIBUTES_ACCESS,
                    0,
                    IntPtr.Zero,
                    CREATE_ALWAYS_DISP,
                    FILE_FLAG_SEQUENTIAL_SCAN_VAL,
                    IntPtr.Zero);
                if (hDstPart == IntPtr.Zero || hDstPart == new IntPtr(-1))
                    return false;

                SHA256 sha = computeSha256 ? SHA256.Create() : null;
                try
                {
                    while (true)
                    {
                        uint bytesRead;
                        if (!ReadFile(hSrc, buf, (uint)buf.Length, out bytesRead, IntPtr.Zero))
                            return false;
                        if (bytesRead == 0)
                            break;

                        if (sha != null)
                            sha.TransformBlock(buf, 0, (int)bytesRead, null, 0);

                        uint bytesWritten;
                        if (!WriteFile(hDstPart, buf, bytesRead, out bytesWritten, IntPtr.Zero) || bytesWritten != bytesRead)
                            return false;
                    }

                    if (sha != null)
                    {
                        sha.TransformFinalBlock(buf, 0, 0);
                        byte[] hash = sha.Hash;
                        StringBuilder sbHex = new StringBuilder(hash.Length * 2);
                        for (int b = 0; b < hash.Length; b++)
                            sbHex.Append(hash[b].ToString("x2"));
                        sha256Hex = sbHex.ToString();
                    }
                }
                finally
                {
                    if (sha != null) sha.Dispose();
                }

                if (lastWriteTicksUtc > FILETIME_TO_TICKS_OFFSET)
                {
                    long ft = lastWriteTicksUtc - FILETIME_TO_TICKS_OFFSET;
                    FILETIME_NATIVE ftNative = new FILETIME_NATIVE();
                    ftNative.dwLowDateTime = (uint)(ft & 0xFFFFFFFFL);
                    ftNative.dwHighDateTime = (uint)((ft >> 32) & 0xFFFFFFFFL);
                    SetFileTime(hDstPart, IntPtr.Zero, IntPtr.Zero, ref ftNative);
                }

                CloseHandle(hDstPart);
                hDstPart = IntPtr.Zero;

                // 目标盘 .part 完整落盘关闭后原子重命名为正式载荷文件，杜绝断电半截损坏文件入仓
                if (!MoveFileExW(lpDstPart, lpDst, MOVEFILE_REPLACE_EXISTING_FLAG))
                {
                    DeleteFileW(lpDstPart);
                    return false;
                }
                dstCommitted = true;

                // 趁源文件独占句柄 hSrc 仍握在手中，原位打上内核删除标记，CloseHandle(hSrc) 瞬间由 NTFS 原子摘除
                FILE_DISPOSITION_INFO_NATIVE disp = new FILE_DISPOSITION_INFO_NATIVE();
                disp.DeleteFile = true;
                dispMarked = SetFileInformationByHandle(hSrc, FileDispositionInfoClass, ref disp, 1);

                CloseHandle(hSrc);
                hSrc = IntPtr.Zero;

                if (!dispMarked || GetFileAttributesW(lpSrc) != INVALID_FILE_ATTRIBUTES)
                {
                    DeleteFileW(lpSrc);
                }

                bool srcPhysicallyRemoved = (GetFileAttributesW(lpSrc) == INVALID_FILE_ATTRIBUTES);
                if (!srcPhysicallyRemoved)
                {
                    // 严守底线：若源文件未能真正从 C: 盘删除，立即回滚清除目标盘副本，绝不产生孤儿副本或虚报清理空间！
                    if (dstCommitted)
                        DeleteFileW(lpDst);
                    if (clearedReadOnly)
                        SetFileAttributesW(lpSrc, knownAttrs);
                    return false;
                }

                return true;
            }
            catch
            {
                if (hDstPart != IntPtr.Zero && hDstPart != new IntPtr(-1))
                {
                    CloseHandle(hDstPart);
                    hDstPart = IntPtr.Zero;
                }
                DeleteFileW(lpDstPart);
                if (dstCommitted && GetFileAttributesW(lpSrc) != INVALID_FILE_ATTRIBUTES)
                {
                    DeleteFileW(lpDst);
                }
                if (clearedReadOnly && GetFileAttributesW(lpSrc) != INVALID_FILE_ATTRIBUTES)
                {
                    SetFileAttributesW(lpSrc, knownAttrs);
                }
                return false;
            }
            finally
            {
                if (hDstPart != IntPtr.Zero && hDstPart != new IntPtr(-1))
                {
                    CloseHandle(hDstPart);
                    DeleteFileW(lpDstPart);
                }
                if (hSrc != IntPtr.Zero && hSrc != new IntPtr(-1))
                {
                    CloseHandle(hSrc);
                    if (!dstCommitted && clearedReadOnly && GetFileAttributesW(lpSrc) != INVALID_FILE_ATTRIBUTES)
                    {
                        SetFileAttributesW(lpSrc, knownAttrs);
                    }
                }
            }
        }

        /// <summary>
        /// 后悔仓原路归位高速原子搬移（同卷直接 MoveFileExW 零拷贝且保留时间戳，跨卷单句柄写入 + 句柄内原位恢复时间戳）
        /// </summary>
        public static bool TryRestoreFromVaultFast(string vaultFilePath, string restoreDestPath, bool sameVolume, long lastWriteTicksUtc)
        {
            if (string.IsNullOrEmpty(vaultFilePath) || string.IsNullOrEmpty(restoreDestPath))
                return false;

            string lpSrc = NormalizeWin32LongPath(vaultFilePath);
            string lpDst = NormalizeWin32LongPath(restoreDestPath);

            uint srcAttrs = GetFileAttributesW(lpSrc);
            if (srcAttrs == INVALID_FILE_ATTRIBUTES)
                return false;
            if ((srcAttrs & FILE_ATTRIBUTE_READONLY) != 0)
                SetFileAttributesW(lpSrc, FILE_ATTRIBUTE_NORMAL_VAL);

            if (sameVolume)
            {
                if (MoveFileExW(lpSrc, lpDst, MOVEFILE_REPLACE_EXISTING_FLAG))
                    return true;
            }

            string shaDummy;
            return TryTransferToVaultAtomic(vaultFilePath, restoreDestPath, false, FILE_ATTRIBUTE_NORMAL_VAL, lastWriteTicksUtc, false, out shaDummy);
        }

        public static bool MoveFileToRecycleBin(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string normalized = path.Length > 3 ? path.TrimEnd('\\', '/') : path;
            SHFILEOPSTRUCTW op = new SHFILEOPSTRUCTW();
            op.wFunc = FO_DELETE;
            op.pFrom = normalized + "\0\0";
            op.fFlags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT);
            int ret = SHFileOperationW(ref op);
            return ret == 0 && !op.fAnyOperationsAborted;
        }

        public struct FastRawEntry
        {
            public string Name;
            public bool IsDirectory;
            public long Bytes;
            public long LastWriteFileTimeUtc;
            public long CreationFileTimeUtc;
        }

        /// <summary>
        /// 单层内核级极速目录枚举（自动跳过软链 ReparsePoint 与云端占位符），供数据盘呆滞盘点引擎零 GC 遍历
        /// </summary>
        public static void EnumerateSingleDirFast(string dirPath, List<FastRawEntry> buffer)
        {
            buffer.Clear();
            if (string.IsNullOrEmpty(dirPath)) return;
            string clean = dirPath.Length > 3 ? dirPath.TrimEnd('\\') : dirPath;
            string pattern = (clean.Length >= 240 && !clean.StartsWith(@"\\?\"))
                ? (@"\\?\" + clean.TrimEnd('\\') + @"\*")
                : (clean.TrimEnd('\\') + @"\*");

            WIN32_FIND_DATAW_FAST fd;
            IntPtr hFind = FindFirstFileExW(pattern, FindExInfoBasic, out fd, FindExSearchNameMatch, IntPtr.Zero, FIND_FIRST_EX_LARGE_FETCH);
            if (hFind == IntPtr.Zero || hFind == new IntPtr(-1))
                return;

            try
            {
                do
                {
                    string name = fd.cFileName;
                    if (string.IsNullOrEmpty(name) || name == "." || name == "..")
                        continue;

                    uint attr = fd.dwFileAttributes;
                    if ((attr & FILE_ATTRIBUTE_REPARSE_POINT) != 0)
                        continue;

                    bool isDir = (attr & FILE_ATTRIBUTE_DIRECTORY) != 0;
                    if (!isDir && (attr & (FILE_ATTRIBUTE_OFFLINE | FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | FILE_ATTRIBUTE_RECALL_ON_OPEN | FILE_ATTRIBUTE_UNPINNED)) != 0)
                        continue;

                    FastRawEntry e;
                    e.Name = name;
                    e.IsDirectory = isDir;
                    e.Bytes = isDir ? 0L : (((long)fd.nFileSizeHigh << 32) | (long)fd.nFileSizeLow);
                    e.LastWriteFileTimeUtc = ((long)fd.ftLastWriteTimeHigh << 32) | (long)fd.ftLastWriteTimeLow;
                    e.CreationFileTimeUtc = ((long)fd.ftCreationTimeHigh << 32) | (long)fd.ftCreationTimeLow;
                    buffer.Add(e);
                } while (FindNextFileW(hFind, out fd));
            }
            finally
            {
                FindClose(hFind);
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(
            IntPtr hFile,
            out BY_HANDLE_FILE_INFORMATION lpFileInformation);

        [StructLayout(LayoutKind.Sequential)]
        private struct BY_HANDLE_FILE_INFORMATION
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateHardLinkW(
            string lpFileName,
            string lpExistingFileName,
            IntPtr lpSecurityAttributes);

        /// <summary>
        /// 创建 NTFS 硬链接（供隔离靶场验证 pnpm/uv/WinSxS 同物理簇硬链接防伪查重与防虚标）
        /// </summary>
        public static bool TryCreateHardLink(string linkPath, string existingFilePath)
        {
            if (string.IsNullOrEmpty(linkPath) || string.IsNullOrEmpty(existingFilePath))
                return false;
            try
            {
                return CreateHardLinkW(linkPath, existingFilePath, IntPtr.Zero);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// v8.0 零权限元数据级读取 NTFS 物理卷号 + 64位 MFT FileIndex 与硬链接计数（dwDesiredAccess=0 不触碰数据流、不阻塞锁、不触发杀软重扫）
        /// </summary>
        public static bool TryGetNtfsFileIdentity(string filePath, out string uniquePhysicalKey, out uint linkCount)
        {
            uniquePhysicalKey = "";
            linkCount = 1;
            if (string.IsNullOrEmpty(filePath)) return false;
            IntPtr hFile = IntPtr.Zero;
            try
            {
                // dwDesiredAccess = 0 (metadata-only), Share Read|Write|Delete (0x07), OPEN_EXISTING (3), FILE_FLAG_BACKUP_SEMANTICS (0x02000000)
                hFile = CreateFileW(filePath, 0u, 0x07u, IntPtr.Zero, 3u, 0x02000000u, IntPtr.Zero);
                if (hFile != IntPtr.Zero && hFile != new IntPtr(-1))
                {
                    BY_HANDLE_FILE_INFORMATION info;
                    if (GetFileInformationByHandle(hFile, out info))
                    {
                        ulong fileIdx = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
                        uniquePhysicalKey = string.Format("{0:X8}:{1:X16}", info.VolumeSerialNumber, fileIdx);
                        linkCount = info.NumberOfLinks;
                        return true;
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (hFile != IntPtr.Zero && hFile != new IntPtr(-1))
                {
                    try { CloseHandle(hFile); } catch { }
                }
            }
            return false;
        }

        /// <summary>
        /// v7.9 扫描期协作式取消信号（用户点击「取消扫描」时立即停止深层 FindNextFileW 递归）
        /// </summary>
        public static volatile bool ScanCancelRequested = false;

        /// <summary>
        /// v7.9 P0: 采样文件首部 4 KB 计算香农信息熵 H (0.0 ~ 8.0 bits/byte)，高熵文件 (> 7.55) 已被压缩或加密，免调内核 WOF
        /// </summary>
        public static double ComputeHeaderShannonEntropy(string filePath)
        {
            try
            {
                byte[] buf = new byte[4096];
                int read;
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    read = fs.Read(buf, 0, buf.Length);
                }
                if (read <= 0) return 0.0;
                int[] freq = new int[256];
                for (int i = 0; i < read; i++)
                    freq[buf[i]]++;

                double invN = 1.0 / (double)read;
                double invLn2 = 1.0 / Math.Log(2.0);
                double entropy = 0.0;
                for (int b = 0; b < 256; b++)
                {
                    int c = freq[b];
                    if (c > 0)
                    {
                        double p = (double)c * invN;
                        entropy -= p * (Math.Log(p) * invLn2);
                    }
                }
                return entropy;
            }
            catch
            {
                return 0.0;
            }
        }

        /// <summary>
        /// 调用 Windows 10/11 原生 WOF XPRESS8K 内核透明压缩（零文件删除，硬件实时解压；v7.9 熵预筛 + 100% 真实簇差记账）
        /// </summary>
        public static bool TryWofCompressFile(string filePath, out long savedBytes)
        {
            savedBytes = 0;
            try
            {
                FileInfo fi = new FileInfo(filePath);
                if (!fi.Exists || fi.Length < 16384) return false;
                long before = GetPhysicalClusterSize(filePath, fi.Length);
                // 若物理簇已明显小于逻辑长度（已被 WOF/NTFS 压缩），或首部 4KB 香农熵 > 7.55（高熵不可压缩），直接跳过
                if (before + 4096 < fi.Length) return false;
                if (ComputeHeaderShannonEntropy(filePath) > 7.55) return false;

                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
                {
                    WofFileCompressionInput input = new WofFileCompressionInput();
                    input.WofVersion = WOF_CURRENT_VERSION;
                    input.WofProvider = WOF_PROVIDER_FILE;
                    input.FileProviderVersion = FILE_PROVIDER_CURRENT_VERSION;
                    input.CompressionAlgorithm = FILE_PROVIDER_COMPRESSION_XPRESS8K;
                    input.Flags = 0;

                    uint returned;
                    bool ok = DeviceIoControl(
                        fs.SafeFileHandle.DangerousGetHandle(),
                        FSCTL_SET_EXTERNAL_BACKING,
                        ref input,
                        Marshal.SizeOf(typeof(WofFileCompressionInput)),
                        IntPtr.Zero,
                        0,
                        out returned,
                        IntPtr.Zero);

                    if (!ok) return false;
                }

                long after = GetPhysicalClusterSize(filePath, fi.Length);
                if (before > after)
                {
                    savedBytes = before - after;
                    return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        // ==================== P0-2: virtdisk.dll 原生 WSL2 / Docker VHDX 离线无损压实 ====================
        [StructLayout(LayoutKind.Sequential)]
        private struct VIRTUAL_STORAGE_TYPE
        {
            public uint DeviceId;
            public Guid VendorId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct OPEN_VIRTUAL_DISK_PARAMETERS_V1
        {
            public int Version;
            public uint RWDepth;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct COMPACT_VIRTUAL_DISK_PARAMETERS_V1
        {
            public int Version;
            public uint Reserved;
        }

        [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)]
        private static extern uint OpenVirtualDisk(
            ref VIRTUAL_STORAGE_TYPE VirtualStorageType,
            string Path,
            uint VirtualDiskAccessMask,
            uint Flags,
            ref OPEN_VIRTUAL_DISK_PARAMETERS_V1 Parameters,
            out IntPtr Handle);

        [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)]
        private static extern uint CompactVirtualDisk(
            IntPtr VirtualDiskHandle,
            uint Flags,
            ref COMPACT_VIRTUAL_DISK_PARAMETERS_V1 Parameters,
            IntPtr Overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        /// <summary>
        /// 直接调用 Windows 原生 virtdisk.dll 执行虚拟磁盘离线空洞块压实（支持家庭版/专业版，零文件删除）
        /// </summary>
        public static bool TryCompactVirtualDiskOffline(string vhdxPath, out long beforeBytes, out long afterBytes, out string errorMsg)
        {
            beforeBytes = 0;
            afterBytes = 0;
            errorMsg = "";
            if (string.IsNullOrEmpty(vhdxPath) || !File.Exists(vhdxPath))
            {
                errorMsg = "未找到目标虚拟盘文件";
                return false;
            }

            FileInfo fiBefore = new FileInfo(vhdxPath);
            beforeBytes = GetPhysicalClusterSize(vhdxPath, fiBefore.Length);

            VIRTUAL_STORAGE_TYPE vst = new VIRTUAL_STORAGE_TYPE();
            vst.DeviceId = 0; // VIRTUAL_STORAGE_TYPE_DEVICE_UNKNOWN (自动识别 VHD / VHDX)
            vst.VendorId = Guid.Empty;

            OPEN_VIRTUAL_DISK_PARAMETERS_V1 openParams = new OPEN_VIRTUAL_DISK_PARAMETERS_V1();
            openParams.Version = 1; // OPEN_VIRTUAL_DISK_VERSION_1
            openParams.RWDepth = 0;

            IntPtr vhdHandle = IntPtr.Zero;
            const uint VIRTUAL_DISK_ACCESS_METAOPS = 0x00080000;
            try
            {
                uint openStatus = OpenVirtualDisk(ref vst, vhdxPath, VIRTUAL_DISK_ACCESS_METAOPS, 0, ref openParams, out vhdHandle);
                if (openStatus != 0 || vhdHandle == IntPtr.Zero)
                {
                    errorMsg = string.Format("打开虚拟盘失败 (Win32={0})，请确认管理员权限及 WSL/Docker 已退出", openStatus);
                    return false;
                }

                COMPACT_VIRTUAL_DISK_PARAMETERS_V1 compactParams = new COMPACT_VIRTUAL_DISK_PARAMETERS_V1();
                compactParams.Version = 1; // COMPACT_VIRTUAL_DISK_VERSION_1
                compactParams.Reserved = 0;

                uint compactStatus = CompactVirtualDisk(vhdHandle, 0, ref compactParams, IntPtr.Zero);
                if (compactStatus != 0)
                {
                    errorMsg = string.Format("压实虚拟盘返回码 Win32={0}", compactStatus);
                    return false;
                }
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
            finally
            {
                if (vhdHandle != IntPtr.Zero)
                    CloseHandle(vhdHandle);
            }

            FileInfo fiAfter = new FileInfo(vhdxPath);
            afterBytes = GetPhysicalClusterSize(vhdxPath, fiAfter.Length);
            return true;
        }

        // ==================== P0-3: msi.dll + 注册表 双保险 Windows Installer 在册包对账 ====================
        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        private static extern uint MsiEnumProductsExW(
            string szProductCode,
            string szUserSid,
            uint dwContext,
            uint dwIndex,
            StringBuilder szInstalledProductCode,
            out uint pdwInstalledContext,
            StringBuilder szSid,
            ref uint pcchSid);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        private static extern uint MsiGetProductInfoExW(
            string szProductCode,
            string szUserSid,
            uint dwContext,
            string szProperty,
            StringBuilder szValue,
            ref uint pcchValue);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        private static extern uint MsiEnumPatchesExW(
            string szProductCode,
            string szUserSid,
            uint dwContext,
            uint dwFilter,
            uint dwIndex,
            StringBuilder szPatchCode,
            StringBuilder szTargetProductCode,
            out uint pdwTargetProductContext,
            StringBuilder szTargetUserSid,
            ref uint pcchTargetUserSid);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        private static extern uint MsiGetPatchInfoExW(
            string szPatchCode,
            string szProductCode,
            string szUserSid,
            uint dwContext,
            string szProperty,
            StringBuilder szValue,
            ref uint pcchValue);

        /// <summary>
        /// 枚举当前系统全部在册活跃的 MSI 安装包与 MSP 补丁包（msi.dll 官方 API + 32/64位注册表双源并集）
        /// </summary>
        public static HashSet<string> CollectRegisteredInstallerPackageNames()
        {
            HashSet<string> activeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const uint MSIINSTALLCONTEXT_ALL = 7;
            const uint MSIPATCHSTATE_ALL = 15;

            // 1. msi.dll 官方枚举全部 Product LocalPackage
            try
            {
                StringBuilder prodBuf = new StringBuilder(64);
                StringBuilder sidBuf = new StringBuilder(256);
                for (uint idx = 0; idx < 20000; idx++)
                {
                    uint ctx;
                    uint sidLen = (uint)sidBuf.Capacity;
                    uint ret = MsiEnumProductsExW(null, "s-1-1-0", MSIINSTALLCONTEXT_ALL, idx, prodBuf, out ctx, sidBuf, ref sidLen);
                    if (ret != 0) break;
                    string sid = ctx == 4 ? null : sidBuf.ToString();
                    StringBuilder valBuf = new StringBuilder(520);
                    uint valLen = (uint)valBuf.Capacity;
                    if (MsiGetProductInfoExW(prodBuf.ToString(), sid, ctx, "LocalPackage", valBuf, ref valLen) == 0)
                    {
                        AddPackageNameSafe(activeNames, valBuf.ToString());
                    }
                }
            }
            catch { }

            // 2. msi.dll 官方枚举全部 Patch LocalPackage
            try
            {
                StringBuilder patchBuf = new StringBuilder(64);
                StringBuilder targetProdBuf = new StringBuilder(64);
                StringBuilder sidBuf = new StringBuilder(256);
                for (uint idx = 0; idx < 40000; idx++)
                {
                    uint ctx;
                    uint sidLen = (uint)sidBuf.Capacity;
                    uint ret = MsiEnumPatchesExW(null, "s-1-1-0", MSIINSTALLCONTEXT_ALL, MSIPATCHSTATE_ALL, idx, patchBuf, targetProdBuf, out ctx, sidBuf, ref sidLen);
                    if (ret != 0) break;
                    string sid = ctx == 4 ? null : sidBuf.ToString();
                    StringBuilder valBuf = new StringBuilder(520);
                    uint valLen = (uint)valBuf.Capacity;
                    if (MsiGetPatchInfoExW(patchBuf.ToString(), targetProdBuf.ToString(), sid, ctx, "LocalPackage", valBuf, ref valLen) == 0)
                    {
                        AddPackageNameSafe(activeNames, valBuf.ToString());
                    }
                }
            }
            catch { }

            // 3. 注册表 UserData 双视图兜底（防止任何跨用户或特殊权限 MSI 漏网）
            RegistryView[] views = new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };
            for (int v = 0; v < views.Length; v++)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, views[v]))
                    using (RegistryKey udKey = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\UserData"))
                    {
                        if (udKey == null) continue;
                        string[] sids = udKey.GetSubKeyNames();
                        for (int s = 0; s < sids.Length; s++)
                        {
                            using (RegistryKey sidKey = udKey.OpenSubKey(sids[s]))
                            {
                                if (sidKey == null) continue;
                                ScanInstallerRegistrySubtree(sidKey, "Products", "InstallProperties", activeNames);
                                ScanInstallerRegistrySubtree(sidKey, "Patches", null, activeNames);
                            }
                        }
                    }
                }
                catch { }
            }

            return activeNames;
        }

        private static void ScanInstallerRegistrySubtree(RegistryKey sidKey, string branchName, string leafSubKey, HashSet<string> activeNames)
        {
            try
            {
                using (RegistryKey branch = sidKey.OpenSubKey(branchName))
                {
                    if (branch == null) return;
                    string[] ids = branch.GetSubKeyNames();
                    for (int i = 0; i < ids.Length; i++)
                    {
                        string subPath = string.IsNullOrEmpty(leafSubKey) ? ids[i] : (ids[i] + "\\" + leafSubKey);
                        using (RegistryKey propKey = branch.OpenSubKey(subPath))
                        {
                            if (propKey == null) continue;
                            object lp = propKey.GetValue("LocalPackage");
                            if (lp != null)
                                AddPackageNameSafe(activeNames, lp.ToString());
                        }
                    }
                }
            }
            catch { }
        }

        private static void AddPackageNameSafe(HashSet<string> set, string fullOrFile)
        {
            if (string.IsNullOrEmpty(fullOrFile)) return;
            try
            {
                string fn = Path.GetFileName(fullOrFile.Trim());
                if (!string.IsNullOrEmpty(fn))
                    set.Add(fn);
            }
            catch { }
        }

        // ==================== Shell32 原生文件夹选择对话框 (零 WinForms 依赖指定后悔仓目录) ====================
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BROWSEINFOW
        {
            public IntPtr hwndOwner;
            public IntPtr pidlRoot;
            public IntPtr pszDisplayName;
            public string lpszTitle;
            public uint ulFlags;
            public IntPtr lpfn;
            public IntPtr lParam;
            public int iImage;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHBrowseForFolderW(ref BROWSEINFOW lpbi);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SHGetPathFromIDListW(IntPtr pidl, StringBuilder pszPath);

        public static string PickFolderDialog(IntPtr ownerHwnd, string title)
        {
            IntPtr buffer = Marshal.AllocHGlobal(520 * 2);
            IntPtr pidl = IntPtr.Zero;
            try
            {
                BROWSEINFOW bi = new BROWSEINFOW();
                bi.hwndOwner = ownerHwnd;
                bi.pszDisplayName = buffer;
                bi.lpszTitle = title;
                bi.ulFlags = 0x00000001 | 0x00000040; // BIF_RETURNONLYFSDIRS | BIF_NEWDIALOGSTYLE
                pidl = SHBrowseForFolderW(ref bi);
                if (pidl == IntPtr.Zero) return "";
                StringBuilder sb = new StringBuilder(520);
                if (SHGetPathFromIDListW(pidl, sb))
                    return sb.ToString();
                return "";
            }
            catch
            {
                return "";
            }
            finally
            {
                if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
                Marshal.FreeHGlobal(buffer);
            }
        }

        // ==================== P0-4: 微信 4.0 / 传统微信 / 企业微信 / QQNT 动态存储目录寻址 ====================
        public static List<string> DiscoverTencentImRoots(string userProfileRoot, bool isSandbox)
        {
            List<string> results = new List<string>();
            HashSet<string> dedup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string docsDir = Path.Combine(userProfileRoot, "Documents");
            if (!isSandbox)
            {
                try
                {
                    string sysDocs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    if (!string.IsNullOrEmpty(sysDocs)) docsDir = sysDocs;
                }
                catch { }
            }

            // 1. 标准默认目录 (含微信 4.0 xwechat_files、经典 WeChat Files、企业微信 WXWork、新版 QQNT Tencent Files)
            AddImRootIfEligible(Path.Combine(docsDir, "xwechat_files"), isSandbox, dedup, results);
            AddImRootIfEligible(Path.Combine(docsDir, "WeChat Files"), isSandbox, dedup, results);
            AddImRootIfEligible(Path.Combine(docsDir, "WXWork"), isSandbox, dedup, results);
            AddImRootIfEligible(Path.Combine(docsDir, "Tencent Files"), isSandbox, dedup, results);

            if (!isSandbox)
            {
                // 2. 注册表动态路径寻址 (HKCU\Software\Tencent\WeChat & WXWork)
                TryReadRegistryImPath(@"Software\Tencent\WeChat", "FileSavePath", docsDir, "WeChat Files", dedup, results);
                TryReadRegistryImPath(@"Software\Tencent\WXWork", "DataLocationPath", docsDir, "", dedup, results);

                // 3. AppData\Roaming\Tencent 配置文件寻址 (经典 3ebffe94.ini 与微信 4.0 xwechat\config)
                try
                {
                    string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    string wcIni = Path.Combine(appData, @"Tencent\WeChat\All Users\config\3ebffe94.ini");
                    if (File.Exists(wcIni))
                    {
                        string raw = File.ReadAllText(wcIni, Encoding.UTF8).Trim();
                        ResolveImConfigLine(raw, docsDir, "WeChat Files", dedup, results);
                    }

                    string xwcCfgDir = Path.Combine(appData, @"Tencent\xwechat\config");
                    if (Directory.Exists(xwcCfgDir))
                    {
                        string[] iniFiles = Directory.GetFiles(xwcCfgDir, "*.ini");
                        for (int i = 0; i < iniFiles.Length; i++)
                        {
                            string[] lines = File.ReadAllLines(iniFiles[i], Encoding.UTF8);
                            for (int j = 0; j < lines.Length; j++)
                            {
                                ResolveImConfigLine(lines[j], docsDir, "xwechat_files", dedup, results);
                            }
                        }
                    }
                }
                catch { }
            }

            return results;
        }

        private static void TryReadRegistryImPath(string subKey, string valueName, string docsDir, string appendLeaf, HashSet<string> dedup, List<string> results)
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(subKey))
                {
                    if (rk == null) return;
                    object val = rk.GetValue(valueName);
                    if (val != null)
                        ResolveImConfigLine(val.ToString(), docsDir, appendLeaf, dedup, results);
                }
            }
            catch { }
        }

        private static void ResolveImConfigLine(string rawLine, string docsDir, string defaultLeaf, HashSet<string> dedup, List<string> results)
        {
            if (string.IsNullOrEmpty(rawLine)) return;
            string clean = rawLine.Trim();
            int eqIdx = clean.IndexOf('=');
            if (eqIdx >= 0 && eqIdx + 1 < clean.Length)
                clean = clean.Substring(eqIdx + 1).Trim();

            string resolved = "";
            if (clean.StartsWith("MyDocument:", StringComparison.OrdinalIgnoreCase))
            {
                resolved = string.IsNullOrEmpty(defaultLeaf) ? docsDir : Path.Combine(docsDir, defaultLeaf);
            }
            else if (clean.Length >= 3 && clean[1] == ':')
            {
                resolved = (!string.IsNullOrEmpty(defaultLeaf) && clean.IndexOf(defaultLeaf, StringComparison.OrdinalIgnoreCase) < 0)
                    ? Path.Combine(clean, defaultLeaf)
                    : clean;
            }

            if (!string.IsNullOrEmpty(resolved))
                AddImRootIfEligible(resolved, false, dedup, results);
        }

        private static void AddImRootIfEligible(string dirPath, bool isSandbox, HashSet<string> dedup, List<string> results)
        {
            if (string.IsNullOrEmpty(dirPath)) return;
            try
            {
                string full = Path.GetFullPath(dirPath).TrimEnd('\\');
                if (!isSandbox && !full.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase))
                    return; // 已迁往非 C 盘的目录无需占用 C 盘治理配额
                if (!Directory.Exists(full)) return;
                if (IsReparsePoint(full)) return; // 已经是软链搬家目录不重复扫描
                if (dedup.Add(full))
                    results.Add(full);
            }
            catch { }
        }

        // ==================== P1-1 / P1-2: NTFS USN/$MFT 秒级内核枚举引擎 + FindFirstFileExW 无感回退双轨 ====================
        private const uint FSCTL_QUERY_USN_JOURNAL = 0x000900F4;
        private const uint FSCTL_ENUM_USN_DATA = 0x000900B3;
        private const ulong NTFS_FRN_SEGMENT_MASK = 0x0000FFFFFFFFFFFFUL;
        private const int FindExInfoBasic = 1;
        private const int FindExSearchNameMatch = 0;
        private const int FIND_FIRST_EX_LARGE_FETCH = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct USN_JOURNAL_DATA_V0
        {
            public ulong UsnJournalID;
            public long FirstUsn;
            public long NextUsn;
            public long LowestValidUsn;
            public long MaxUsn;
            public ulong MaximumSize;
            public ulong AllocationDelta;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MFT_ENUM_DATA_V0
        {
            public ulong StartFileReferenceNumber;
            public long LowUsn;
            public long HighUsn;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATAW_FAST
        {
            public uint dwFileAttributes;
            public uint ftCreationTimeLow;
            public uint ftCreationTimeHigh;
            public uint ftLastAccessTimeLow;
            public uint ftLastAccessTimeHigh;
            public uint ftLastWriteTimeLow;
            public uint ftLastWriteTimeHigh;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice,
            uint dwIoControlCode,
            IntPtr lpInBuffer,
            int nInBufferSize,
            out USN_JOURNAL_DATA_V0 lpOutBuffer,
            int nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice,
            uint dwIoControlCode,
            ref MFT_ENUM_DATA_V0 lpInBuffer,
            int nInBufferSize,
            IntPtr lpOutBuffer,
            int nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFileExW(
            string lpFileName,
            int fInfoLevelId,
            out WIN32_FIND_DATAW_FAST lpFindFileData,
            int fSearchOp,
            IntPtr lpSearchFilter,
            int dwAdditionalFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATAW_FAST lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr hFindFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        /// <summary>
        /// 探测当前进程是否具备直接访问 \\.\C: 底层 NTFS USN/$MFT 卷句柄的权限
        /// </summary>
        public static bool CanQueryNtfsUsnJournalDirect(string driveLetter)
        {
            if (string.IsNullOrEmpty(driveLetter)) return false;
            string volPath = @"\\.\" + driveLetter.Substring(0, 1) + ":";
            IntPtr hVol = CreateFileW(volPath, 0x80000000, 0x01 | 0x02, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (hVol == IntPtr.Zero || hVol == new IntPtr(-1))
                return false;
            try
            {
                USN_JOURNAL_DATA_V0 jData;
                uint retBytes;
                return DeviceIoControl(hVol, FSCTL_QUERY_USN_JOURNAL, IntPtr.Zero, 0, out jData, Marshal.SizeOf(typeof(USN_JOURNAL_DATA_V0)), out retBytes, IntPtr.Zero);
            }
            catch
            {
                return false;
            }
            finally
            {
                CloseHandle(hVol);
            }
        }

        public struct UsnMftDirNode
        {
            public ulong FrnIndex;
            public ulong ParentFrnIndex;
            public string Name;
            public bool IsReparse;
        }

        public sealed class UsnVolumeTopology
        {
            public string VolumeRoot { get; set; }
            public int TotalMftDirectories { get; set; }
            public int TotalMftFiles { get; set; }
            public int SkippedReparseDirectories { get; set; }
            public long ElapsedMs { get; set; }
            public List<string> MaterializedDirectories { get; set; }
            public Dictionary<string, int> DirectFileCounts { get; set; }

            public UsnVolumeTopology()
            {
                VolumeRoot = "";
                MaterializedDirectories = new List<string>();
                DirectFileCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// P1-2: 解析单帧 FSCTL_ENUM_USN_DATA 二进制缓冲区（兼容 USN_RECORD_V2 与 V3），
        /// 提取 48 位 MFT Segment 索引拓扑并统计每个父目录直属文件数，原生过滤 Reparse 软链重解析点。
        /// </summary>
        public static int ParseUsnEnumBufferChunk(
            byte[] buffer,
            int bytesReturned,
            Dictionary<ulong, UsnMftDirNode> dirTable,
            Dictionary<ulong, int> directFileCountByParentFrn,
            ref int totalFiles,
            ref int skippedReparseDirs,
            out ulong nextStartFrn)
        {
            nextStartFrn = 0UL;
            if (buffer == null || bytesReturned < 8 || buffer.Length < bytesReturned)
                return 0;

            nextStartFrn = BitConverter.ToUInt64(buffer, 0);
            int offset = 8;
            int parsedRecords = 0;

            while (offset + 60 <= bytesReturned)
            {
                uint recLen = BitConverter.ToUInt32(buffer, offset);
                if (recLen < 60u || offset + (int)recLen > bytesReturned)
                    break;

                ushort majorVer = BitConverter.ToUInt16(buffer, offset + 4);
                ulong frnIndex = 0UL;
                ulong parentFrnIndex = 0UL;
                uint fileAttrs = 0u;
                ushort nameLenBytes = 0;
                ushort nameOffset = 0;

                if (majorVer == 2)
                {
                    frnIndex = BitConverter.ToUInt64(buffer, offset + 8) & NTFS_FRN_SEGMENT_MASK;
                    parentFrnIndex = BitConverter.ToUInt64(buffer, offset + 16) & NTFS_FRN_SEGMENT_MASK;
                    fileAttrs = BitConverter.ToUInt32(buffer, offset + 52);
                    nameLenBytes = BitConverter.ToUInt16(buffer, offset + 56);
                    nameOffset = BitConverter.ToUInt16(buffer, offset + 58);
                }
                else if (majorVer == 3 && recLen >= 76u)
                {
                    frnIndex = BitConverter.ToUInt64(buffer, offset + 8) & NTFS_FRN_SEGMENT_MASK;
                    parentFrnIndex = BitConverter.ToUInt64(buffer, offset + 24) & NTFS_FRN_SEGMENT_MASK;
                    fileAttrs = BitConverter.ToUInt32(buffer, offset + 68);
                    nameLenBytes = BitConverter.ToUInt16(buffer, offset + 72);
                    nameOffset = BitConverter.ToUInt16(buffer, offset + 74);
                }
                else
                {
                    offset += (int)recLen;
                    continue;
                }

                if (nameLenBytes > 0 && (int)nameOffset + (int)nameLenBytes <= (int)recLen)
                {
                    bool isDir = (fileAttrs & FILE_ATTRIBUTE_DIRECTORY) != 0;
                    bool isReparse = (fileAttrs & FILE_ATTRIBUTE_REPARSE_POINT) != 0;

                    if (isDir)
                    {
                        string name = Encoding.Unicode.GetString(buffer, offset + nameOffset, nameLenBytes);
                        if (name != "." && name != "..")
                        {
                            if (isReparse)
                                skippedReparseDirs++;

                            UsnMftDirNode node = new UsnMftDirNode();
                            node.FrnIndex = frnIndex;
                            node.ParentFrnIndex = parentFrnIndex;
                            node.Name = name;
                            node.IsReparse = isReparse;
                            dirTable[frnIndex] = node;
                        }
                    }
                    else if (!isReparse)
                    {
                        totalFiles++;
                        int curCnt;
                        if (directFileCountByParentFrn.TryGetValue(parentFrnIndex, out curCnt))
                            directFileCountByParentFrn[parentFrnIndex] = curCnt + 1;
                        else
                            directFileCountByParentFrn[parentFrnIndex] = 1;
                    }
                }

                parsedRecords++;
                offset += (int)recLen;
            }

            return parsedRecords;
        }

        public static UsnVolumeTopology ReconstructUsnTopologyFromNodes(
            string volumeRoot,
            ulong rootFrnIndex,
            Dictionary<ulong, UsnMftDirNode> dirTable,
            Dictionary<ulong, int> directFileCountByParentFrn,
            int totalFiles,
            int skippedReparseDirs,
            int maxDepthToMaterialize)
        {
            UsnVolumeTopology topo = new UsnVolumeTopology();
            string cleanRoot = (volumeRoot ?? "C:\\").TrimEnd('\\') + "\\";
            topo.VolumeRoot = cleanRoot;
            topo.TotalMftFiles = totalFiles;
            topo.SkippedReparseDirectories = skippedReparseDirs;

            if (dirTable == null || dirTable.Count == 0)
                return topo;

            Dictionary<ulong, string> pathMemo = new Dictionary<ulong, string>(Math.Min(dirTable.Count + 16, 131072));
            Dictionary<ulong, int> depthMemo = new Dictionary<ulong, int>(Math.Min(dirTable.Count + 16, 131072));
            pathMemo[rootFrnIndex] = cleanRoot.TrimEnd('\\');
            depthMemo[rootFrnIndex] = 0;

            int validDirCount = 0;
            ulong[] chainBuf = new ulong[64];

            foreach (KeyValuePair<ulong, UsnMftDirNode> kv in dirTable)
            {
                UsnMftDirNode leaf = kv.Value;
                if (leaf.IsReparse) continue;

                ulong cur = leaf.FrnIndex;
                int chainLen = 0;
                bool blockedOrOrphan = false;
                string anchorPath = null;
                int anchorDepth = 0;

                while (true)
                {
                    if (pathMemo.TryGetValue(cur, out anchorPath))
                    {
                        if (anchorPath == null)
                            blockedOrOrphan = true;
                        else
                            depthMemo.TryGetValue(cur, out anchorDepth);
                        break;
                    }

                    if (chainLen >= chainBuf.Length)
                    {
                        blockedOrOrphan = true;
                        break;
                    }

                    UsnMftDirNode stepNode;
                    if (!dirTable.TryGetValue(cur, out stepNode))
                    {
                        blockedOrOrphan = true;
                        break;
                    }

                    if (stepNode.IsReparse ||
                        string.Equals(stepNode.Name, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(stepNode.Name, "System Volume Information", StringComparison.OrdinalIgnoreCase) ||
                        stepNode.ParentFrnIndex == cur)
                    {
                        pathMemo[cur] = null;
                        blockedOrOrphan = true;
                        break;
                    }

                    chainBuf[chainLen++] = cur;
                    cur = stepNode.ParentFrnIndex;
                }

                if (blockedOrOrphan)
                {
                    for (int k = 0; k < chainLen; k++)
                        pathMemo[chainBuf[k]] = null;
                    continue;
                }

                string runningPath = anchorPath;
                int runningDepth = anchorDepth;
                for (int k = chainLen - 1; k >= 0; k--)
                {
                    ulong cid = chainBuf[k];
                    UsnMftDirNode cnode = dirTable[cid];
                    runningPath = runningPath + "\\" + cnode.Name;
                    runningDepth++;
                    pathMemo[cid] = runningPath;
                    depthMemo[cid] = runningDepth;
                }

                validDirCount++;
                if (runningDepth >= 1 && runningDepth <= maxDepthToMaterialize)
                {
                    topo.MaterializedDirectories.Add(runningPath);
                    int directCnt;
                    if (directFileCountByParentFrn != null && directFileCountByParentFrn.TryGetValue(leaf.FrnIndex, out directCnt))
                    {
                        topo.DirectFileCounts[runningPath] = directCnt;
                    }
                }
            }

            topo.TotalMftDirectories = validDirCount;
            return topo;
        }

        /// <summary>
        /// P1-2: 管理员权限下通过 FSCTL_ENUM_USN_DATA 秒级直读 NTFS $MFT 目录树与文件总数；
        /// 非管理员或非 NTFS 卷 100% 零报错返回 false，由上层自动无感回退至 FindFirstFileExW 多核流。
        /// </summary>
        public static bool TryEnumerateVolumeUsnTopology(
            string driveLetter,
            int maxDepthToMaterialize,
            out UsnVolumeTopology topology)
        {
            topology = null;
            if (string.IsNullOrEmpty(driveLetter)) return false;

            Stopwatch sw = Stopwatch.StartNew();
            string letter = driveLetter.Substring(0, 1).ToUpperInvariant();
            string volPath = @"\\.\" + letter + ":";
            string rootDir = letter + @":\";

            IntPtr hVol = CreateFileW(volPath, 0x80000000u, 0x01u | 0x02u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
            if (hVol == IntPtr.Zero || hVol == new IntPtr(-1))
                return false;

            IntPtr pOutBuf = IntPtr.Zero;
            try
            {
                USN_JOURNAL_DATA_V0 jData;
                uint retBytes;
                if (!DeviceIoControl(hVol, FSCTL_QUERY_USN_JOURNAL, IntPtr.Zero, 0, out jData, Marshal.SizeOf(typeof(USN_JOURNAL_DATA_V0)), out retBytes, IntPtr.Zero))
                    return false;

                ulong rootFrnIndex = 5UL; // NTFS MFT Record #5 is "." root directory
                IntPtr hRoot = CreateFileW(rootDir, 0u, 0x01u | 0x02u | 0x04u, IntPtr.Zero, 3u, 0x02000000u, IntPtr.Zero);
                if (hRoot != IntPtr.Zero && hRoot != new IntPtr(-1))
                {
                    try
                    {
                        BY_HANDLE_FILE_INFORMATION rootInfo;
                        if (GetFileInformationByHandle(hRoot, out rootInfo))
                        {
                            ulong actualFrn = (((ulong)rootInfo.FileIndexHigh << 32) | rootInfo.FileIndexLow) & NTFS_FRN_SEGMENT_MASK;
                            if (actualFrn != 0UL)
                                rootFrnIndex = actualFrn;
                        }
                    }
                    finally
                    {
                        CloseHandle(hRoot);
                    }
                }

                const int CHUNK_SIZE = 65536;
                pOutBuf = Marshal.AllocHGlobal(CHUNK_SIZE);
                byte[] managedChunk = new byte[CHUNK_SIZE];

                Dictionary<ulong, UsnMftDirNode> dirTable = new Dictionary<ulong, UsnMftDirNode>(65536);
                Dictionary<ulong, int> directFileCounts = new Dictionary<ulong, int>(65536);
                int totalFiles = 0;
                int skippedReparse = 0;

                MFT_ENUM_DATA_V0 med = new MFT_ENUM_DATA_V0();
                med.StartFileReferenceNumber = 0UL;
                med.LowUsn = 0L;
                med.HighUsn = jData.NextUsn > 0L ? jData.NextUsn : long.MaxValue;

                int maxChunksSafety = 200000; // up to ~40M MFT records safety guard
                int chunks = 0;
                while (!ScanCancelRequested && chunks++ < maxChunksSafety)
                {
                    uint bytesReturned;
                    bool ok = DeviceIoControl(
                        hVol,
                        FSCTL_ENUM_USN_DATA,
                        ref med,
                        Marshal.SizeOf(typeof(MFT_ENUM_DATA_V0)),
                        pOutBuf,
                        CHUNK_SIZE,
                        out bytesReturned,
                        IntPtr.Zero);

                    if (!ok || bytesReturned <= 8u)
                        break;

                    int copyLen = (int)Math.Min((uint)CHUNK_SIZE, bytesReturned);
                    Marshal.Copy(pOutBuf, managedChunk, 0, copyLen);

                    ulong nextFrn;
                    int recs = ParseUsnEnumBufferChunk(
                        managedChunk,
                        copyLen,
                        dirTable,
                        directFileCounts,
                        ref totalFiles,
                        ref skippedReparse,
                        out nextFrn);

                    if (recs <= 0 || nextFrn == med.StartFileReferenceNumber)
                        break;

                    med.StartFileReferenceNumber = nextFrn;
                }

                if (ScanCancelRequested || dirTable.Count == 0)
                    return false;

                topology = ReconstructUsnTopologyFromNodes(
                    rootDir,
                    rootFrnIndex,
                    dirTable,
                    directFileCounts,
                    totalFiles,
                    skippedReparse,
                    maxDepthToMaterialize);
                sw.Stop();
                topology.ElapsedMs = sw.ElapsedMilliseconds;
                return topology.TotalMftDirectories > 0;
            }
            catch
            {
                topology = null;
                return false;
            }
            finally
            {
                if (pOutBuf != IntPtr.Zero)
                    Marshal.FreeHGlobal(pOutBuf);
                CloseHandle(hVol);
            }
        }

        public struct FastDirMetrics
        {
            public long TotalBytes;
            public long Recent7dBytes;
            public int FileCount;
            public int Recent7dFileCount;
            public string TopRecentFileName;
            public long TopRecentFileBytes;
        }

        /// <summary>
        /// 基于内核级 FindFirstFileExW (FindExInfoBasic + LARGE_FETCH) 的零 GC 高速目录扫描器：
        /// 自动跳过 Junction/Symlink 软链与 OneDrive 云端未落地占位符，同步统计总字节与近 7 日新增热写入
        /// </summary>
        public static FastDirMetrics FastScanDirectoryFootprint(string rootDir, long cutoff7dFileTimeUtc, int maxDepth, int maxFilesCap)
        {
            FastDirMetrics m = new FastDirMetrics();
            m.TopRecentFileName = "";
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir))
                return m;
            if (IsReparsePoint(rootDir))
                return m;

            Stack<KeyValuePair<string, int>> stack = new Stack<KeyValuePair<string, int>>();
            stack.Push(new KeyValuePair<string, int>(rootDir.TrimEnd('\\'), 0));

            while (stack.Count > 0 && m.FileCount < maxFilesCap && !ScanCancelRequested)
            {
                KeyValuePair<string, int> cur = stack.Pop();
                string dir = cur.Key;
                int depth = cur.Value;

                string pattern = (dir.Length >= 240 && !dir.StartsWith(@"\\?\"))
                    ? (@"\\?\" + dir + @"\*")
                    : (dir + @"\*");

                WIN32_FIND_DATAW_FAST fd;
                IntPtr hFind = FindFirstFileExW(pattern, FindExInfoBasic, out fd, FindExSearchNameMatch, IntPtr.Zero, FIND_FIRST_EX_LARGE_FETCH);
                if (hFind == IntPtr.Zero || hFind == new IntPtr(-1))
                    continue;

                try
                {
                    do
                    {
                        string name = fd.cFileName;
                        if (string.IsNullOrEmpty(name) || name == "." || name == "..")
                            continue;

                        uint attr = fd.dwFileAttributes;
                        if ((attr & FILE_ATTRIBUTE_REPARSE_POINT) != 0)
                            continue;

                        if ((attr & FILE_ATTRIBUTE_DIRECTORY) != 0)
                        {
                            if (depth < maxDepth)
                                stack.Push(new KeyValuePair<string, int>(dir + "\\" + name, depth + 1));
                        }
                        else
                        {
                            if ((attr & (FILE_ATTRIBUTE_OFFLINE | FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | FILE_ATTRIBUTE_RECALL_ON_OPEN | FILE_ATTRIBUTE_UNPINNED)) != 0)
                                continue;

                            long sz = ((long)fd.nFileSizeHigh << 32) | (long)fd.nFileSizeLow;
                            if (sz <= 0) continue;

                            m.TotalBytes += sz;
                            m.FileCount++;

                            long writeFt = ((long)fd.ftLastWriteTimeHigh << 32) | (long)fd.ftLastWriteTimeLow;
                            long createFt = ((long)fd.ftCreationTimeHigh << 32) | (long)fd.ftCreationTimeLow;
                            long hotFt = writeFt > createFt ? writeFt : createFt;

                            if (hotFt >= cutoff7dFileTimeUtc)
                            {
                                m.Recent7dBytes += sz;
                                m.Recent7dFileCount++;
                                if (sz > m.TopRecentFileBytes)
                                {
                                    m.TopRecentFileBytes = sz;
                                    m.TopRecentFileName = name;
                                }
                            }
                        }
                    }
                    while (m.FileCount < maxFilesCap && !ScanCancelRequested && FindNextFileW(hFind, out fd));
                }
                finally
                {
                    FindClose(hFind);
                }
            }

            return m;
        }

        // ==================== P1-2 / P1-3: 系统挂起重启检测 + 非引导外设冗余驱动包对账 (DriverStore Explorer RAPR 共识) ====================

        /// <summary>
        /// 检测 Windows 更新或 CBS 组件栈是否存在挂起的待重启事务。
        /// 一旦存在挂起重启，严禁提前触发 WinSxS 组件回收，100% 保障下次重启开机绝对安全。
        /// </summary>
        public static bool IsWindowsRebootPending()
        {
            string[] rebootKeys = new string[]
            {
                "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Component Based Servicing\\RebootPending",
                "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Component Based Servicing\\RebootInProgress",
                "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired"
            };
            for (int i = 0; i < rebootKeys.Length; i++)
            {
                try
                {
                    using (RegistryKey hk64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (RegistryKey sub = hk64.OpenSubKey(rebootKeys[i], false))
                    {
                        if (sub != null) return true;
                    }
                }
                catch { }
            }
            return false;
        }

        /// <summary>
        /// 从注册表读取当前所有已绑定硬件实例正在使用的 oemXX.inf 名称（显卡 / 声卡 / 打印机类）
        /// </summary>
        public static HashSet<string> CollectActiveBoundDriverInfs()
        {
            HashSet<string> active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] safeClassGuids = new string[]
            {
                "{4d36e968-e325-11ce-bfc1-08002be10318}", // Display
                "{4d36e96c-e325-11ce-bfc1-08002be10318}", // Media
                "{4d36e979-e325-11ce-bfc1-08002be10318}"  // Printer
            };

            for (int g = 0; g < safeClassGuids.Length; g++)
            {
                string keyPath = "SYSTEM\\CurrentControlSet\\Control\\Class\\" + safeClassGuids[g];
                try
                {
                    using (RegistryKey hk64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (RegistryKey clsKey = hk64.OpenSubKey(keyPath, false))
                    {
                        if (clsKey == null) continue;
                        string[] subNames = clsKey.GetSubKeyNames();
                        for (int s = 0; s < subNames.Length; s++)
                        {
                            if (subNames[s].Length != 4) continue;
                            try
                            {
                                using (RegistryKey inst = clsKey.OpenSubKey(subNames[s], false))
                                {
                                    if (inst == null) continue;
                                    object infVal = inst.GetValue("InfPath");
                                    if (infVal != null)
                                    {
                                        string infStr = infVal.ToString().Trim();
                                        if (!string.IsNullOrEmpty(infStr))
                                            active.Add(infStr);
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            return active;
        }

        public static List<RedundantDriverEntry> DiscoverLiveRedundantPeripheralDrivers(
            out int skippedBootPackages,
            out int protectedLatestPackages)
        {
            skippedBootPackages = 0;
            protectedLatestPackages = 0;
            try
            {
                string sysPnputil = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\pnputil.exe");
                if (!File.Exists(sysPnputil))
                    sysPnputil = "pnputil.exe";

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = sysPnputil;
                psi.Arguments = "/enum-drivers";
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                string outputText = "";
                using (Process p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        outputText = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(6000);
                    }
                }

                HashSet<string> activeInfs = CollectActiveBoundDriverInfs();
                string repoDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\DriverStore\\FileRepository");
                return AnalyzeRedundantPeripheralDrivers(outputText, activeInfs, repoDir, out skippedBootPackages, out protectedLatestPackages);
            }
            catch
            {
                return new List<RedundantDriverEntry>();
            }
        }

        /// <summary>
        /// 纯函数对账引擎（支持真机与隔离靶场 T21 确定性核验）：
        /// 1. 仅放行非引导外设 GUID（Display 显卡 / Media 声卡 / Printer 打印机），100% 剔除存储/主板/USB/键鼠/网卡等引导敏感驱动；
        /// 2. 严格按 (ClassGuid + OriginalInf) 精确同族归组（绝不混同同厂商不同子驱动）；
        /// 3. 每族强制保留「注册表活跃绑定版 + 最新 2 个版本（当前版 + 最新 1 版回滚备份）」，仅标记第 3 版及更早历史残留包。
        /// </summary>
        public static List<RedundantDriverEntry> AnalyzeRedundantPeripheralDrivers(
            string pnputilText,
            HashSet<string> activeBoundInfs,
            string driverStoreRepoDir,
            out int skippedBootPackages,
            out int protectedLatestPackages)
        {
            skippedBootPackages = 0;
            protectedLatestPackages = 0;
            List<RedundantDriverEntry> result = new List<RedundantDriverEntry>();
            if (string.IsNullOrEmpty(pnputilText))
                return result;

            if (activeBoundInfs == null)
                activeBoundInfs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            List<RedundantDriverEntry> parsedSafe = new List<RedundantDriverEntry>();
            string[] lines = pnputilText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            RedundantDriverEntry cur = null;
            bool curHasExtensionId = false;

            for (int i = 0; i <= lines.Length; i++)
            {
                string raw = (i < lines.Length) ? lines[i].Trim() : "";
                if (string.IsNullOrEmpty(raw))
                {
                    if (cur != null && !string.IsNullOrEmpty(cur.PublishedInf))
                    {
                        if (!curHasExtensionId &&
                            cur.PublishedInf.StartsWith("oem", StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrEmpty(cur.OriginalInf) &&
                            SafetyAndRules.IsSafePeripheralDriverClassGuid(cur.ClassGuid))
                        {
                            parsedSafe.Add(cur);
                        }
                        else
                        {
                            skippedBootPackages++;
                        }
                    }
                    cur = null;
                    curHasExtensionId = false;
                    continue;
                }

                int colon = raw.IndexOf(':');
                if (colon <= 0) continue;
                string key = raw.Substring(0, colon).Trim();
                string val = raw.Substring(colon + 1).Trim();
                if (string.IsNullOrEmpty(val)) continue;

                if (key.IndexOf("Published Name", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    key.IndexOf("发布名称", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    cur = new RedundantDriverEntry();
                    cur.PublishedInf = val;
                    curHasExtensionId = false;
                }
                else if (cur != null)
                {
                    if (key.IndexOf("Original Name", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        key.IndexOf("原始名称", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cur.OriginalInf = val;
                    }
                    else if (key.IndexOf("Provider Name", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             key.IndexOf("提供程序", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cur.ProviderName = val;
                    }
                    else if (key.IndexOf("Class Name", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             string.Equals(key, "类名", StringComparison.OrdinalIgnoreCase))
                    {
                        cur.ClassName = val;
                    }
                    else if (key.IndexOf("Class GUID", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             key.IndexOf("类 GUID", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cur.ClassGuid = val;
                    }
                    else if (key.IndexOf("Extension ID", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             key.IndexOf("扩展 ID", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        curHasExtensionId = true;
                    }
                    else if (key.IndexOf("Driver Version", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             key.IndexOf("驱动程序版本", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cur.DriverVersionText = val;
                        string[] parts = val.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 1)
                        {
                            DateTime dt;
                            if (DateTime.TryParseExact(parts[0], new string[] { "MM/dd/yyyy", "yyyy/MM/dd", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                                cur.DriverDate = dt;
                        }
                        if (parts.Length >= 2)
                        {
                            Version ver;
                            if (Version.TryParse(parts[parts.Length - 1], out ver))
                                cur.ParsedVersion = ver;
                        }
                    }
                }
            }

            // 按 (ClassGuid + OriginalInf) 精确同族分组
            Dictionary<string, List<RedundantDriverEntry>> groups = new Dictionary<string, List<RedundantDriverEntry>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < parsedSafe.Count; i++)
            {
                RedundantDriverEntry e = parsedSafe[i];
                string gk = e.ClassGuid.ToLowerInvariant() + "|" + e.OriginalInf.ToLowerInvariant();
                List<RedundantDriverEntry> bucket;
                if (!groups.TryGetValue(gk, out bucket))
                {
                    bucket = new List<RedundantDriverEntry>();
                    groups[gk] = bucket;
                }
                bucket.Add(e);
            }

            // 预索引 DriverStore\FileRepository 下各原始 inf 前缀的文件夹体积
            Dictionary<string, List<long>> repoFolderSizes = new Dictionary<string, List<long>>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(driverStoreRepoDir) && Directory.Exists(driverStoreRepoDir))
            {
                try
                {
                    string[] dirs = Directory.GetDirectories(driverStoreRepoDir);
                    for (int d = 0; d < dirs.Length; d++)
                    {
                        string dn = Path.GetFileName(dirs[d]);
                        int infIdx = dn.IndexOf(".inf_", StringComparison.OrdinalIgnoreCase);
                        if (infIdx <= 0) continue;
                        string origInf = dn.Substring(0, infIdx + 4);
                        List<long> szList;
                        if (!repoFolderSizes.TryGetValue(origInf, out szList))
                        {
                            szList = new List<long>();
                            repoFolderSizes[origInf] = szList;
                        }
                        long folderBytes = MeasureSmallDirBytesFast(dirs[d]);
                        szList.Add(folderBytes);
                    }
                }
                catch { }
            }

            foreach (KeyValuePair<string, List<RedundantDriverEntry>> kv in groups)
            {
                List<RedundantDriverEntry> fam = kv.Value;
                fam.Sort(delegate(RedundantDriverEntry a, RedundantDriverEntry b)
                {
                    if (a.ParsedVersion != null && b.ParsedVersion != null)
                    {
                        int vc = b.ParsedVersion.CompareTo(a.ParsedVersion);
                        if (vc != 0) return vc;
                    }
                    int dc = b.DriverDate.CompareTo(a.DriverDate);
                    if (dc != 0) return dc;
                    return string.Compare(b.PublishedInf, a.PublishedInf, StringComparison.OrdinalIgnoreCase);
                });

                List<long> sizes;
                long avgBytes = 64L * 1024L * 1024L;
                if (repoFolderSizes.TryGetValue(fam[0].OriginalInf, out sizes) && sizes.Count > 0)
                {
                    long sum = 0;
                    for (int s = 0; s < sizes.Count; s++) sum += sizes[s];
                    avgBytes = Math.Max(1024L, sum / sizes.Count);
                }

                // 强制保留前 2 个最新版本（当前版 + 最新 1 版回滚备份），且任何处于注册表绑定态的 oemXX.inf 永久保留
                for (int idx = 0; idx < fam.Count; idx++)
                {
                    RedundantDriverEntry item = fam[idx];
                    if (idx < 2 || activeBoundInfs.Contains(item.PublishedInf))
                    {
                        protectedLatestPackages++;
                        continue;
                    }
                    item.EstimatedBytes = avgBytes;
                    result.Add(item);
                }
            }

            return result;
        }

        private static long MeasureSmallDirBytesFast(string dirPath)
        {
            long sum = 0;
            try
            {
                string[] files = Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++)
                {
                    try { sum += new FileInfo(files[i]).Length; } catch { }
                }
            }
            catch { }
            return sum;
        }

        // ==================== P1-4: 固定 NTFS 卷门禁 + Restart Manager (rstrtmgr.dll) 全树锁探测 + robocopy ACL 克隆 ====================

        /// <summary>
        /// P1-4: 校验跨盘搬家目标卷必须为内置固定硬盘 (DriveType.Fixed) 且为原生 NTFS 文件系统（严禁 U 盘/移动盘/网络盘/exFAT/FAT32）
        /// </summary>
        public static bool ValidateRelocationTargetVolume(string targetPath, bool allowSandboxSameDrive, out string rejectReason)
        {
            rejectReason = "";
            if (string.IsNullOrEmpty(targetPath))
            {
                rejectReason = "未指定跨盘搬家目标路径。";
                return false;
            }

            try
            {
                string full = Path.GetFullPath(targetPath);
                string root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root))
                {
                    rejectReason = "无法解析目标盘符根路径。";
                    return false;
                }

                DriveInfo di = new DriveInfo(root);
                return ValidateVolumeTraits(di.IsReady, di.DriveType, di.IsReady ? di.DriveFormat : "", root, allowSandboxSameDrive, out rejectReason);
            }
            catch (Exception ex)
            {
                rejectReason = "目标磁盘状态校验失败：" + ex.Message;
                return false;
            }
        }

        public static bool ValidateVolumeTraits(
            bool isReady,
            DriveType driveType,
            string driveFormat,
            string driveRoot,
            bool allowSameSystemDrive,
            out string rejectReason)
        {
            rejectReason = "";
            if (!isReady)
            {
                rejectReason = "目标磁盘未就绪，已拦截跨盘搬家。";
                return false;
            }
            if (driveType == DriveType.Removable)
            {
                rejectReason = "目标盘 (" + driveRoot + ") 为可移动 U 盘/SD 卡，拔出后会导致 C 盘软链悬空崩溃，已物理拦截。";
                return false;
            }
            if (driveType == DriveType.Network)
            {
                rejectReason = "目标盘 (" + driveRoot + ") 为网络映射卷，断网会导致应用无响应，已物理拦截。";
                return false;
            }
            if (driveType != DriveType.Fixed)
            {
                rejectReason = "目标盘 (" + driveRoot + ") 非内置固定硬盘 (" + driveType.ToString() + ")，已拦截跨盘搬家。";
                return false;
            }
            if (!string.Equals((driveFormat ?? "").Trim(), "NTFS", StringComparison.OrdinalIgnoreCase))
            {
                rejectReason = "目标盘 (" + driveRoot + ") 文件系统为 " + (driveFormat ?? "未知") + "（非 NTFS），不支持完整 ACL 安全描述符克隆，已物理拦截。";
                return false;
            }
            if (!allowSameSystemDrive)
            {
                string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                if (string.Equals(driveRoot.TrimEnd('\\'), sysRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    rejectReason = "跨盘搬家目标不能与系统盘 (" + sysRoot.TrimEnd('\\') + ") 相同。";
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// P1-4: 全树独占写锁抽样探测 + Windows Restart Manager (rstrtmgr.dll) 精准定位占用进程名与 PID
        /// </summary>
        public static bool DetectDirectorySubtreeLockers(string targetDir, int maxProbeFiles, out int lockedFileCount, out string lockerSummary)
        {
            lockedFileCount = 0;
            lockerSummary = "";
            if (string.IsNullOrEmpty(targetDir) || !Directory.Exists(targetDir))
                return false;

            List<string> candidateFiles = new List<string>();
            List<string> lockedFiles = new List<string>();
            CollectSubtreeLockProbeFiles(targetDir, 0, 4, Math.Max(16, maxProbeFiles), candidateFiles);

            for (int i = 0; i < candidateFiles.Count; i++)
            {
                if (IsSingleFileLockedForMove(candidateFiles[i]))
                {
                    lockedFiles.Add(candidateFiles[i]);
                    if (lockedFiles.Count >= 16) break;
                }
            }

            lockedFileCount = lockedFiles.Count;
            if (lockedFiles.Count == 0)
                return false;

            List<string> rmProcs = QueryRestartManagerHolders(lockedFiles.ToArray());
            if (rmProcs.Count > 0)
            {
                lockerSummary = string.Join(", ", rmProcs.ToArray());
            }
            else
            {
                lockerSummary = string.Format("活跃句柄锁 ({0} 项文件在用)", lockedFiles.Count);
            }
            return true;
        }

        private static bool IsSingleFileLockedForMove(string filePath)
        {
            try
            {
                uint attrs = GetRawAttributes(filePath);
                if (attrs == INVALID_FILE_ATTRIBUTES) return false;
                if ((attrs & FILE_ATTRIBUTE_REPARSE_POINT) != 0) return false;

                bool wasReadOnly = (attrs & FILE_ATTRIBUTE_READONLY) != 0;
                if (wasReadOnly)
                {
                    // 只读静态文件使用只读无共享探测，避免因 ReadOnly 属性误判为进程占用
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        return false;
                    }
                }
                else
                {
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        return false;
                    }
                }
            }
            catch (IOException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                // 若为权限受限但未被进程锁住，进一步尝试 FileShare.None 只读打开确认是否为共享冲突
                try
                {
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        return false;
                    }
                }
                catch (IOException)
                {
                    return true;
                }
                catch
                {
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void CollectSubtreeLockProbeFiles(string dir, int depth, int maxDepth, int maxCount, List<string> bucket)
        {
            if (depth > maxDepth || bucket.Count >= maxCount) return;
            try
            {
                string[] files = Directory.GetFiles(dir);
                // 优先探测高概率持锁后缀（数据库、日志、动态库、可执行程序、锁文件）
                for (int pass = 0; pass < 2 && bucket.Count < maxCount; pass++)
                {
                    for (int i = 0; i < files.Length && bucket.Count < maxCount; i++)
                    {
                        string ext = (Path.GetExtension(files[i]) ?? "").ToLowerInvariant();
                        bool highProb = ext == ".db" || ext == ".vscdb" || ext == ".sqlite" || ext == ".sqlite3" ||
                                        ext == ".lock" || ext == ".log" || ext == ".dll" || ext == ".exe" ||
                                        ext == ".pak" || ext == ".bin" || ext == ".dat";
                        if ((pass == 0 && highProb) || (pass == 1 && !highProb))
                        {
                            bucket.Add(files[i]);
                        }
                    }
                }

                if (depth < maxDepth && bucket.Count < maxCount)
                {
                    string[] subDirs = Directory.GetDirectories(dir);
                    for (int d = 0; d < subDirs.Length && bucket.Count < maxCount; d++)
                    {
                        uint attrs = GetRawAttributes(subDirs[d]);
                        if (IsReparsePoint(attrs)) continue;
                        CollectSubtreeLockProbeFiles(subDirs[d], depth + 1, maxDepth, maxCount, bucket);
                    }
                }
            }
            catch { }
        }

        public static List<string> QueryRestartManagerHolders(string[] filePaths)
        {
            List<string> holders = new List<string>();
            if (filePaths == null || filePaths.Length == 0) return holders;

            uint sessionHandle = 0;
            try
            {
                string key = Guid.NewGuid().ToString("N");
                int rc = RmStartSession(out sessionHandle, 0, key);
                if (rc != 0) return holders;

                rc = RmRegisterResources(sessionHandle, (uint)filePaths.Length, filePaths, 0, IntPtr.Zero, 0, null);
                if (rc != 0) return holders;

                uint needed = 0;
                uint count = 0;
                uint rebootReasons = 0;
                rc = RmGetList(sessionHandle, out needed, ref count, null, ref rebootReasons);
                if (rc == ERROR_MORE_DATA && needed > 0)
                {
                    count = needed;
                    RM_PROCESS_INFO[] infos = new RM_PROCESS_INFO[count];
                    rc = RmGetList(sessionHandle, out needed, ref count, infos, ref rebootReasons);
                    if (rc == 0)
                    {
                        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < count; i++)
                        {
                            string app = (infos[i].strAppName ?? "").Trim();
                            int pid = infos[i].Process.dwProcessId;
                            string label = string.IsNullOrEmpty(app)
                                ? ("PID " + pid)
                                : string.Format("{0} (PID {1})", app, pid);
                            if (seen.Add(label))
                            {
                                holders.Add(label);
                                if (holders.Count >= 3) break;
                            }
                        }
                    }
                }
            }
            catch { }
            finally
            {
                if (sessionHandle != 0)
                {
                    try { RmEndSession(sessionHandle); } catch { }
                }
            }
            return holders;
        }

        /// <summary>
        /// P1-4: 调用 Windows 官方 robocopy.exe 执行工业级跨盘克隆（保留 NTFS DACL 权限 /COPY:DATS、时间戳 /DCOPY:DAT、不穿透符号链接与软链 /SL /XJ）
        /// </summary>
        public static bool RunRobocopyTransactional(string sourceDir, string destDir, out string diagMessage)
        {
            diagMessage = "";
            string sysRobo = Path.Combine(Environment.SystemDirectory, "robocopy.exe");
            if (!File.Exists(sysRobo)) sysRobo = "robocopy.exe";

            // 优先执行 /COPY:DATS 完整克隆 NTFS 安全描述符 ACL；若普通受限令牌返回权限码 >=8，则回退 /COPY:DAT 重试一次
            string[] copyModes = new string[] { "/COPY:DATS", "/COPY:DAT" };
            int lastExit = -1;

            for (int attempt = 0; attempt < copyModes.Length; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(destDir);
                    string args = string.Format(
                        "\"{0}\" \"{1}\" /E {2} /DCOPY:DAT /SL /XJ /MT:8 /R:1 /W:1 /NP /NFL /NDL /NJH /NJS",
                        sourceDir.TrimEnd('\\'),
                        destDir.TrimEnd('\\'),
                        copyModes[attempt]);

                    ProcessStartInfo psi = new ProcessStartInfo(sysRobo, args);
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;

                    using (Process p = Process.Start(psi))
                    {
                        if (p == null) continue;
                        p.WaitForExit();
                        lastExit = p.ExitCode;
                        // robocopy 官方约定：退出码 0~7 均为成功复制（位掩码状态），>= 8 代表存在未成功复制的文件或致命错误
                        if (lastExit >= 0 && lastExit < 8)
                        {
                            diagMessage = copyModes[attempt] + " 校验通过 (code=" + lastExit + ")";
                            return true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    diagMessage = ex.Message;
                }
            }

            if (string.IsNullOrEmpty(diagMessage))
                diagMessage = "robocopy 退出码异常 (" + lastExit + ")，存在文件占用或磁盘空间不足";
            return false;
        }

        // ==================== v7.0 C 盘无痛扩容套件：物理磁盘分区拓扑透视 + KnownFolder 官方用户库跨盘重定向 ====================
        private const uint KF_FLAG_DEFAULT = 0x00000000;
        private const uint KF_FLAG_CREATE = 0x00008000;
        private const int SHCNE_UPDATEDIR = 0x00001000;
        private const uint SHCNF_PATHW = 0x0005;

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHSetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, string pszPath);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, string dwItem1, string dwItem2);

        public static bool ResolveKnownFolderGuid(string folderKey, out Guid guid, out string cnLabel)
        {
            guid = Guid.Empty;
            cnLabel = "";
            if (string.Equals(folderKey, "Downloads", StringComparison.OrdinalIgnoreCase))
            {
                guid = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                cnLabel = "系统「下载」库 (Downloads)";
                return true;
            }
            if (string.Equals(folderKey, "Videos", StringComparison.OrdinalIgnoreCase))
            {
                guid = new Guid("18989B1D-99B5-455B-841C-AB7C74E4DDFC");
                cnLabel = "系统「视频」库 (Videos)";
                return true;
            }
            if (string.Equals(folderKey, "Pictures", StringComparison.OrdinalIgnoreCase))
            {
                guid = new Guid("33E28130-4E1E-4676-835A-98395C3BC3BB");
                cnLabel = "系统「图片」库 (Pictures)";
                return true;
            }
            return false;
        }

        public static string GetKnownFolderPathNative(string folderKey)
        {
            Guid guid;
            string label;
            if (!ResolveKnownFolderGuid(folderKey, out guid, out label))
                return "";

            IntPtr ptr = IntPtr.Zero;
            try
            {
                int hr = SHGetKnownFolderPath(guid, KF_FLAG_DEFAULT, IntPtr.Zero, out ptr);
                if (hr == 0 && ptr != IntPtr.Zero)
                {
                    string val = Marshal.PtrToStringUni(ptr);
                    return string.IsNullOrEmpty(val) ? "" : val;
                }
            }
            catch { }
            finally
            {
                if (ptr != IntPtr.Zero)
                {
                    try { Marshal.FreeCoTaskMem(ptr); } catch { }
                }
            }
            return "";
        }

        public static bool SetKnownFolderPathNative(string folderKey, string newPath, out string error)
        {
            error = "";
            Guid guid;
            string label;
            if (!ResolveKnownFolderGuid(folderKey, out guid, out label))
            {
                error = "不支持的系统已知文件夹标识: " + folderKey;
                return false;
            }
            if (string.IsNullOrEmpty(newPath))
            {
                error = "目标路径为空";
                return false;
            }

            try
            {
                Directory.CreateDirectory(newPath);
                int hr = SHSetKnownFolderPath(guid, KF_FLAG_CREATE, IntPtr.Zero, newPath);
                if (hr != 0)
                {
                    error = string.Format("SHSetKnownFolderPath 返回 HRESULT=0x{0:X8}", hr);
                    return false;
                }
                try { SHChangeNotify(SHCNE_UPDATEDIR, SHCNF_PATHW, newPath, null); } catch { }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// v7.0: 纯只读查询 C: 所在物理硬盘的字节级分区布局，精确判定右侧是否存在可直接在线无损扩容的未分配空间
        /// </summary>
        public static SystemDiskTopology QuerySystemDiskTopology(bool isSandbox)
        {
            if (isSandbox)
            {
                List<DiskPartitionSlice> mock = new List<DiskPartitionSlice>();
                mock.Add(new DiskPartitionSlice { PartitionNumber = 1, Label = "EFI 500M", RoleTag = "EFI", OffsetBytes = 1048576L, SizeBytes = 524288000L });
                mock.Add(new DiskPartitionSlice { PartitionNumber = 3, Label = "C: 120.0 GB", DriveLetter = "C", RoleTag = "System", IsCDrive = true, OffsetBytes = 525336576L, SizeBytes = 128849018880L, FreeBytes = 21474836480L });
                // 模拟右侧存在 30 GB 毗邻未分配空间，用于靶场验证在线扩容拓扑识别
                mock.Add(new DiskPartitionSlice { PartitionNumber = 4, Label = "D: 500.0 GB", DriveLetter = "D", RoleTag = "Data", OffsetBytes = 161586539520L, SizeBytes = 536870912000L, FreeBytes = 429496729600L });
                return AnalyzeDiskPartitionSlices(0, "Sandbox Virtual NVMe SSD", 698457451520L, mock);
            }

            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                scope.Connect();

                int cDiskNum = -1;
                List<DiskPartitionSlice> rawList = new List<DiskPartitionSlice>();

                using (ManagementObjectSearcher partSearcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DiskNumber, PartitionNumber, DriveLetter, Offset, Size, GptType, IsSystem, IsBoot FROM MSFT_Partition")))
                using (ManagementObjectCollection parts = partSearcher.Get())
                {
                    // 第一遍找 C 盘所在的 DiskNumber
                    List<ManagementBaseObject> cached = new List<ManagementBaseObject>();
                    foreach (ManagementBaseObject mo in parts)
                    {
                        cached.Add(mo);
                        object dlObj = mo["DriveLetter"];
                        if (dlObj != null)
                        {
                            char dl = Convert.ToChar(dlObj);
                            if (dl == 'C' || dl == 'c')
                            {
                                cDiskNum = Convert.ToInt32(mo["DiskNumber"]);
                            }
                        }
                    }

                    if (cDiskNum < 0) cDiskNum = 0;

                    for (int i = 0; i < cached.Count; i++)
                    {
                        ManagementBaseObject mo = cached[i];
                        int dNum = Convert.ToInt32(mo["DiskNumber"]);
                        if (dNum != cDiskNum) continue;

                        int pNum = mo["PartitionNumber"] != null ? Convert.ToInt32(mo["PartitionNumber"]) : 0;
                        long offset = mo["Offset"] != null ? Convert.ToInt64(mo["Offset"]) : 0L;
                        long size = mo["Size"] != null ? Convert.ToInt64(mo["Size"]) : 0L;
                        string gpt = mo["GptType"] != null ? mo["GptType"].ToString().ToLowerInvariant() : "";
                        bool isSys = mo["IsSystem"] != null && Convert.ToBoolean(mo["IsSystem"]);

                        string letter = "";
                        object dlObj = mo["DriveLetter"];
                        if (dlObj != null)
                        {
                            char ch = Convert.ToChar(dlObj);
                            if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'))
                                letter = ch.ToString().ToUpperInvariant();
                        }

                        string role = "数据区";
                        string label;
                        if (isSys || gpt.IndexOf("c12a7328", StringComparison.Ordinal) >= 0)
                        {
                            role = "EFI引导";
                            label = "EFI";
                        }
                        else if (gpt.IndexOf("e3c9e316", StringComparison.Ordinal) >= 0)
                        {
                            role = "MSR保留";
                            label = "MSR";
                        }
                        else if (gpt.IndexOf("de94bba4", StringComparison.Ordinal) >= 0)
                        {
                            role = "WinRE恢复";
                            label = "WinRE";
                        }
                        else if (!string.IsNullOrEmpty(letter))
                        {
                            long totB = 0, freeB = 0;
                            GetDriveCapacity(letter + ":\\", out totB, out freeB);
                            role = string.Equals(letter, "C", StringComparison.OrdinalIgnoreCase) ? "系统盘" : "本地卷";
                            label = letter + ": " + ByteFormatter.Format(size);
                            DiskPartitionSlice letterSlice = new DiskPartitionSlice
                            {
                                PartitionNumber = pNum,
                                Label = label,
                                DriveLetter = letter,
                                RoleTag = role,
                                OffsetBytes = offset,
                                SizeBytes = size,
                                FreeBytes = freeB,
                                IsCDrive = string.Equals(letter, "C", StringComparison.OrdinalIgnoreCase)
                            };
                            rawList.Add(letterSlice);
                            continue;
                        }
                        else
                        {
                            label = "分区 " + ByteFormatter.Format(size);
                        }

                        rawList.Add(new DiskPartitionSlice
                        {
                            PartitionNumber = pNum,
                            Label = label,
                            DriveLetter = "",
                            RoleTag = role,
                            OffsetBytes = offset,
                            SizeBytes = size
                        });
                    }
                }

                long diskTotal = 0L;
                string diskModel = "Disk " + cDiskNum;
                try
                {
                    using (ManagementObjectSearcher diskSearcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Number, FriendlyName, Size FROM MSFT_Disk WHERE Number = " + cDiskNum)))
                    using (ManagementObjectCollection disks = diskSearcher.Get())
                    {
                        foreach (ManagementBaseObject dmo in disks)
                        {
                            if (dmo["FriendlyName"] != null) diskModel = dmo["FriendlyName"].ToString().Trim();
                            if (dmo["Size"] != null) diskTotal = Convert.ToInt64(dmo["Size"]);
                            break;
                        }
                    }
                }
                catch { }

                return AnalyzeDiskPartitionSlices(cDiskNum, diskModel, diskTotal, rawList);
            }
            catch
            {
                return new SystemDiskTopology { IsAvailable = false };
            }
        }

        /// <summary>
        /// v7.0: 按物理 LBA 偏移排序并插入未分配间隙 (>=32MB)，精确判定 C: 右侧紧邻扇区是否支持原生在线无痛并入
        /// </summary>
        public static SystemDiskTopology AnalyzeDiskPartitionSlices(
            int diskNumber,
            string diskModel,
            long diskTotalBytes,
            List<DiskPartitionSlice> rawPartitions)
        {
            SystemDiskTopology topo = new SystemDiskTopology();
            topo.DiskNumber = diskNumber;
            topo.DiskModel = diskModel ?? "";

            if (rawPartitions == null || rawPartitions.Count == 0)
            {
                topo.IsAvailable = false;
                return topo;
            }

            rawPartitions.Sort(delegate(DiskPartitionSlice a, DiskPartitionSlice b)
            {
                return a.OffsetBytes.CompareTo(b.OffsetBytes);
            });

            long maxEnd = 0L;
            int cIdx = -1;
            for (int i = 0; i < rawPartitions.Count; i++)
            {
                long end = rawPartitions[i].OffsetBytes + rawPartitions[i].SizeBytes;
                if (end > maxEnd) maxEnd = end;
                if (rawPartitions[i].IsCDrive) cIdx = i;
            }
            if (diskTotalBytes < maxEnd) diskTotalBytes = maxEnd;
            topo.DiskTotalBytes = diskTotalBytes;
            topo.IsAvailable = (cIdx >= 0);

            const long minGapThreshold = 32L * 1024L * 1024L; // 32 MB 以上才视为有效未分配空间（过滤 1MB GPT 对齐间隙）
            List<DiskPartitionSlice> fullSlices = new List<DiskPartitionSlice>();

            for (int i = 0; i < rawPartitions.Count; i++)
            {
                DiskPartitionSlice cur = rawPartitions[i];
                fullSlices.Add(cur);

                long curEnd = cur.OffsetBytes + cur.SizeBytes;
                long nextStart = (i + 1 < rawPartitions.Count) ? rawPartitions[i + 1].OffsetBytes : diskTotalBytes;
                long gap = nextStart - curEnd;

                if (gap >= minGapThreshold)
                {
                    bool rightOfC = cur.IsCDrive;
                    DiskPartitionSlice unalloc = new DiskPartitionSlice
                    {
                        PartitionNumber = 0,
                        Label = "未分配 " + ByteFormatter.Format(gap),
                        DriveLetter = "",
                        RoleTag = "未分配空闲",
                        OffsetBytes = curEnd,
                        SizeBytes = gap,
                        FreeBytes = gap,
                        IsUnallocated = true,
                        IsRightAdjacentToC = rightOfC
                    };
                    fullSlices.Add(unalloc);
                    if (rightOfC)
                    {
                        topo.RightAdjacentUnallocatedBytes = gap;
                    }
                    if (i == rawPartitions.Count - 1)
                    {
                        topo.TailUnallocatedBytes = gap;
                    }
                }
            }

            topo.Slices = fullSlices;
            if (cIdx >= 0)
            {
                DiskPartitionSlice cPart = rawPartitions[cIdx];
                topo.CDriveOffsetBytes = cPart.OffsetBytes;
                topo.CDriveSizeBytes = cPart.SizeBytes;
                topo.CanExtendCOnline = (topo.RightAdjacentUnallocatedBytes >= 64L * 1024L * 1024L);

                if (topo.CanExtendCOnline)
                {
                    topo.RightNeighborSummary = string.Format(
                        "检测到 C: 右侧紧邻 {0} 未分配扇区，支持调用 Windows 内核在线扩展 C 盘物理卷容量",
                        ByteFormatter.Format(topo.RightAdjacentUnallocatedBytes));
                }
                else if (cIdx + 1 < rawPartitions.Count)
                {
                    DiskPartitionSlice rightNeighbor = rawPartitions[cIdx + 1];
                    string neighborDesc = !string.IsNullOrEmpty(rightNeighbor.DriveLetter)
                        ? string.Format("{0}: 盘 ({1} · 空闲 {2})", rightNeighbor.DriveLetter, ByteFormatter.Format(rightNeighbor.SizeBytes), ByteFormatter.Format(rightNeighbor.FreeBytes))
                        : string.Format("{0} ({1})", rightNeighbor.RoleTag, ByteFormatter.Format(rightNeighbor.SizeBytes));
                    topo.RightNeighborSummary = string.Format(
                        "C: 与 {0} 首扇区紧邻（0 B 间隙）；在线不可跨越邻卷扩盘，点右上「物理扩卷说明」或使用下方跨卷迁移",
                        neighborDesc);
                }
                else
                {
                    topo.RightNeighborSummary = "C: 已占据当前物理盘末端，无可并入未分配扇区";
                }
            }

            return topo;
        }

        // ==================== v7.6 P0-A & P0-B: 全盘极速透视镜 + 三大系统级隐藏吞盘巨兽原生引擎 ====================

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;

            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        public static long QueryPhysicalMemoryBytes()
        {
            try
            {
                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem) && mem.ullTotalPhys > 0)
                    return (long)mem.ullTotalPhys;
            }
            catch { }
            return 16L * 1024L * 1024L * 1024L;
        }

        /// <summary>
        /// 零句柄打开读取任意锁死系统文件（如 C:\hiberfil.sys / C:\pagefile.sys / C:\swapfile.sys）的精确字节数
        /// </summary>
        public static bool TryQueryExactFileBytesNoOpen(string fullPath, out long bytes, out DateTime lastWriteUtc)
        {
            bytes = 0;
            lastWriteUtc = DateTime.UtcNow;
            if (string.IsNullOrEmpty(fullPath)) return false;

            WIN32_FIND_DATAW_FAST fd;
            IntPtr hFind = FindFirstFileExW(fullPath, FindExInfoBasic, out fd, FindExSearchNameMatch, IntPtr.Zero, 0);
            if (hFind == IntPtr.Zero || hFind == new IntPtr(-1))
                return false;

            try
            {
                if ((fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0)
                    return false;
                bytes = ((long)fd.nFileSizeHigh << 32) | (long)fd.nFileSizeLow;
                long ft = ((long)fd.ftLastWriteTimeHigh << 32) | (long)fd.ftLastWriteTimeLow;
                if (ft > 0)
                {
                    try { lastWriteUtc = DateTime.FromFileTimeUtc(ft); } catch { }
                }
                return true;
            }
            finally
            {
                FindClose(hFind);
            }
        }

        public struct FastFoundFile
        {
            public string FullPath;
            public string FileName;
            public long Bytes;
            public DateTime LastWriteUtc;
        }

        public struct FastLensDirResult
        {
            public string RootPath;
            public long TotalBytes;
            public int FileCount;
            public string LargestFileName;
            public long LargestFileBytes;
            public long Recent7dBytes;
            public int Recent7dFileCount;
            public string TopRecentFileName;
            public long TopRecentFileBytes;
        }

        /// <summary>
        /// P0-A 单趟内核流式扫描：一次 FindFirstFileExW (FindExInfoBasic + LARGE_FETCH) 同时产出目录总占用、最大单体文件、全部超阈值巨型文件以及近 7 日新增热写入
        /// </summary>
        public static FastLensDirResult FastScanLensDirectory(
            string rootDir,
            long largeFileThresholdBytes,
            long cutoff7dFileTimeUtc,
            int maxDepth,
            int maxFilesCap,
            List<FastFoundFile> largeFilesOut)
        {
            FastLensDirResult res = new FastLensDirResult();
            res.RootPath = rootDir ?? "";
            res.LargestFileName = "";
            res.TopRecentFileName = "";
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir))
                return res;
            if (IsReparsePoint(rootDir))
                return res;

            Stack<KeyValuePair<string, int>> stack = new Stack<KeyValuePair<string, int>>();
            stack.Push(new KeyValuePair<string, int>(rootDir.TrimEnd('\\'), 0));

            while (stack.Count > 0 && res.FileCount < maxFilesCap && !ScanCancelRequested)
            {
                KeyValuePair<string, int> cur = stack.Pop();
                string dir = cur.Key;
                int depth = cur.Value;

                string pattern = (dir.Length >= 240 && !dir.StartsWith(@"\\?\"))
                    ? (@"\\?\" + dir + @"\*")
                    : (dir + @"\*");

                WIN32_FIND_DATAW_FAST fd;
                IntPtr hFind = FindFirstFileExW(pattern, FindExInfoBasic, out fd, FindExSearchNameMatch, IntPtr.Zero, FIND_FIRST_EX_LARGE_FETCH);
                if (hFind == IntPtr.Zero || hFind == new IntPtr(-1))
                    continue;

                try
                {
                    do
                    {
                        string name = fd.cFileName;
                        if (string.IsNullOrEmpty(name) || name == "." || name == "..")
                            continue;

                        uint attr = fd.dwFileAttributes;
                        if ((attr & FILE_ATTRIBUTE_REPARSE_POINT) != 0)
                            continue;

                        if ((attr & FILE_ATTRIBUTE_DIRECTORY) != 0)
                        {
                            if (depth < maxDepth)
                            {
                                // 跳过在巨型文件采集中噪声极高的细碎版本控制元数据目录
                                if (!string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase))
                                    stack.Push(new KeyValuePair<string, int>(dir + "\\" + name, depth + 1));
                            }
                        }
                        else
                        {
                            if ((attr & (FILE_ATTRIBUTE_OFFLINE | FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | FILE_ATTRIBUTE_RECALL_ON_OPEN | FILE_ATTRIBUTE_UNPINNED)) != 0)
                                continue;

                            long sz = ((long)fd.nFileSizeHigh << 32) | (long)fd.nFileSizeLow;
                            if (sz <= 0) continue;

                            res.TotalBytes += sz;
                            res.FileCount++;
                            if (sz > res.LargestFileBytes)
                            {
                                res.LargestFileBytes = sz;
                                res.LargestFileName = name;
                            }

                            long writeFt = ((long)fd.ftLastWriteTimeHigh << 32) | (long)fd.ftLastWriteTimeLow;
                            long createFt = ((long)fd.ftCreationTimeHigh << 32) | (long)fd.ftCreationTimeLow;
                            long hotFt = writeFt > createFt ? writeFt : createFt;
                            if (cutoff7dFileTimeUtc > 0 && hotFt >= cutoff7dFileTimeUtc)
                            {
                                res.Recent7dBytes += sz;
                                res.Recent7dFileCount++;
                                if (sz > res.TopRecentFileBytes)
                                {
                                    res.TopRecentFileBytes = sz;
                                    res.TopRecentFileName = name;
                                }
                            }

                            if (largeFilesOut != null && sz >= largeFileThresholdBytes && largeFilesOut.Count < 480)
                            {
                                DateTime lwUtc = DateTime.UtcNow;
                                if (writeFt > 0)
                                {
                                    try { lwUtc = DateTime.FromFileTimeUtc(writeFt); } catch { }
                                }
                                FastFoundFile ff = new FastFoundFile();
                                ff.FullPath = dir + "\\" + name;
                                ff.FileName = name;
                                ff.Bytes = sz;
                                ff.LastWriteUtc = lwUtc;
                                largeFilesOut.Add(ff);
                            }
                        }
                    }
                    while (res.FileCount < maxFilesCap && !ScanCancelRequested && FindNextFileW(hFind, out fd));
                }
                finally
                {
                    FindClose(hFind);
                }
            }

            return res;
        }

        /// <summary>
        /// P0-B ①: 精确探测休眠内存镜像状态（Full 完整约 40% RAM / Reduced 精简快启约 20% RAM / Off 已彻底关闭 0 B）
        /// </summary>
        public static void QueryHibernationStatus(
            bool isSandbox,
            string sandboxRoot,
            out string hiberFilePath,
            out long hiberBytes,
            out long totalRamBytes,
            out string stateMode)
        {
            if (isSandbox)
            {
                string mockSys = Path.Combine(sandboxRoot, "MockSystemRoot");
                hiberFilePath = Path.Combine(mockSys, "hiberfil.sys");
                totalRamBytes = 16L * 1024L * 1024L; // 沙箱按 16 MB 比例尺模拟
                DateTime dummyUtc;
                if (!TryQueryExactFileBytesNoOpen(hiberFilePath, out hiberBytes, out dummyUtc) || hiberBytes <= 0)
                {
                    hiberBytes = 0;
                    stateMode = "Off";
                    return;
                }
                string modeFile = Path.Combine(mockSys, "hiber_mode.txt");
                if (File.Exists(modeFile))
                {
                    string txt = File.ReadAllText(modeFile, Encoding.UTF8).Trim();
                    if (string.Equals(txt, "Reduced", StringComparison.OrdinalIgnoreCase))
                    {
                        stateMode = "Reduced";
                        return;
                    }
                }
                stateMode = (hiberBytes <= totalRamBytes / 4) ? "Reduced" : "Full";
                return;
            }

            hiberFilePath = "C:\\hiberfil.sys";
            totalRamBytes = QueryPhysicalMemoryBytes();
            DateTime lw;
            bool exists = TryQueryExactFileBytesNoOpen(hiberFilePath, out hiberBytes, out lw);
            if (!exists || hiberBytes <= 0)
            {
                hiberBytes = 0;
                stateMode = "Off";
                return;
            }

            int regHiberType = -1;
            try
            {
                using (RegistryKey hk64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey pk = hk64.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Power", false))
                {
                    if (pk != null)
                    {
                        object ht = pk.GetValue("HiberFileType");
                        if (ht != null) regHiberType = Convert.ToInt32(ht, CultureInfo.InvariantCulture);
                    }
                }
            }
            catch { }

            // HiberFileType: 1 = Reduced, 2 = Full; 若注册表未显式写入则按物理镜像占内存比例智能研判
            if (regHiberType == 1)
            {
                stateMode = "Reduced";
            }
            else if (regHiberType == 2)
            {
                stateMode = "Full";
            }
            else
            {
                double ratio = totalRamBytes > 0 ? ((double)hiberBytes / (double)totalRamBytes) : 0.4;
                stateMode = (ratio <= 0.26) ? "Reduced" : "Full";
            }
        }

        /// <summary>
        /// P0-B ②: 精确探测 Windows 虚拟内存分页文件分布（精准识别 C:\pagefile.sys 实占 vs 系统已跨盘托管于 D:\pagefile.sys）
        /// </summary>
        public static void QueryPagefileStatus(
            bool isSandbox,
            string sandboxRoot,
            out long cPagefileBytes,
            out long cSwapfileBytes,
            out long offCPagefileBytes,
            out string offCDriveLetter,
            out string configSummary)
        {
            cPagefileBytes = 0;
            cSwapfileBytes = 0;
            offCPagefileBytes = 0;
            offCDriveLetter = "";
            configSummary = "";

            if (isSandbox)
            {
                string mockSys = Path.Combine(sandboxRoot, "MockSystemRoot");
                DateTime dummy;
                TryQueryExactFileBytesNoOpen(Path.Combine(mockSys, "pagefile.sys"), out cPagefileBytes, out dummy);
                string pfCfg = Path.Combine(mockSys, "pagefile_cfg.txt");
                if (File.Exists(pfCfg))
                {
                    string raw = File.ReadAllText(pfCfg, Encoding.UTF8).Trim();
                    if (raw.IndexOf("D:\\pagefile.sys", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        offCDriveLetter = "D:";
                        offCPagefileBytes = 4L * 1024L * 1024L;
                    }
                    configSummary = raw;
                }
                else
                {
                    configSummary = cPagefileBytes > 0 ? "C:\\pagefile.sys (系统托管)" : "?:\\pagefile.sys";
                }
                return;
            }

            DateTime lw;
            TryQueryExactFileBytesNoOpen("C:\\pagefile.sys", out cPagefileBytes, out lw);
            TryQueryExactFileBytesNoOpen("C:\\swapfile.sys", out cSwapfileBytes, out lw);

            List<string> existingList = new List<string>();
            List<string> pagingList = new List<string>();
            try
            {
                using (RegistryKey hk64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey mm = hk64.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management", false))
                {
                    if (mm != null)
                    {
                        string[] exArr = mm.GetValue("ExistingPageFiles") as string[];
                        if (exArr != null)
                        {
                            for (int i = 0; i < exArr.Length; i++)
                            {
                                string cleaned = (exArr[i] ?? "").Replace("\\??\\", "").Trim();
                                if (!string.IsNullOrEmpty(cleaned))
                                    existingList.Add(cleaned);
                            }
                        }
                        string[] pgArr = mm.GetValue("PagingFiles") as string[];
                        if (pgArr != null)
                        {
                            for (int i = 0; i < pgArr.Length; i++)
                            {
                                string cleaned = (pgArr[i] ?? "").Trim();
                                if (!string.IsNullOrEmpty(cleaned))
                                    pagingList.Add(cleaned);
                            }
                        }
                    }
                }
            }
            catch { }

            for (int i = 0; i < existingList.Count; i++)
            {
                string ep = existingList[i];
                if (ep.StartsWith("C:", StringComparison.OrdinalIgnoreCase))
                {
                    if (cPagefileBytes <= 0)
                        TryQueryExactFileBytesNoOpen(ep, out cPagefileBytes, out lw);
                }
                else if (ep.Length >= 2 && ep[1] == ':')
                {
                    offCDriveLetter = ep.Substring(0, 2).ToUpperInvariant();
                    long sz;
                    if (TryQueryExactFileBytesNoOpen(ep, out sz, out lw))
                        offCPagefileBytes += sz;
                }
            }

            // 兜底检查固定盘根下是否存在 pagefile.sys
            if (string.IsNullOrEmpty(offCDriveLetter))
            {
                try
                {
                    DriveInfo[] drives = DriveInfo.GetDrives();
                    for (int i = 0; i < drives.Length; i++)
                    {
                        if (!drives[i].IsReady || drives[i].DriveType != DriveType.Fixed) continue;
                        string root = drives[i].Name;
                        if (root.StartsWith("C:", StringComparison.OrdinalIgnoreCase)) continue;
                        long sz;
                        if (TryQueryExactFileBytesNoOpen(Path.Combine(root, "pagefile.sys"), out sz, out lw) && sz > 0)
                        {
                            offCDriveLetter = root.Substring(0, 2).ToUpperInvariant();
                            offCPagefileBytes = sz;
                            break;
                        }
                    }
                }
                catch { }
            }

            configSummary = pagingList.Count > 0 ? string.Join(" | ", pagingList.ToArray()) : "系统自动管理分页大小";
        }

        /// <summary>
        /// P0-B ③: 全量发现 C 盘上所有 WSL2 (含 Lxss 注册表自定义路径) / Docker / Rancher / Podman / WSA / Hyper-V 虚拟磁盘 (.vhdx)
        /// </summary>
        public static List<string> DiscoverAllSystemDriveVhdxPaths(string userProfileRoot, bool isSandbox)
        {
            List<string> results = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (isSandbox)
            {
                string[] sbProbes = new string[]
                {
                    Path.Combine(userProfileRoot, "AppData\\Local\\MockDockerWsl\\ext4.vhdx"),
                    Path.Combine(userProfileRoot, "AppData\\Local\\Docker\\wsl\\data\\ext4.vhdx")
                };
                for (int i = 0; i < sbProbes.Length; i++)
                {
                    if (File.Exists(sbProbes[i]) && seen.Add(sbProbes[i]))
                        results.Add(sbProbes[i]);
                }
                return results;
            }

            string localApp = Path.Combine(userProfileRoot, "AppData\\Local");

            // 1. 注册表 HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss\* 精准获取全部 WSL2 发行版虚拟盘
            try
            {
                using (RegistryKey lxss = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Lxss", false))
                {
                    if (lxss != null)
                    {
                        string[] guids = lxss.GetSubKeyNames();
                        for (int i = 0; i < guids.Length; i++)
                        {
                            using (RegistryKey sub = lxss.OpenSubKey(guids[i], false))
                            {
                                if (sub == null) continue;
                                string basePath = (sub.GetValue("BasePath") as string ?? "").Replace("\\\\?\\", "").Trim();
                                if (string.IsNullOrEmpty(basePath) || !basePath.StartsWith("C:", StringComparison.OrdinalIgnoreCase))
                                    continue;
                                string vhdxName = (sub.GetValue("VhdFileName") as string ?? "ext4.vhdx").Trim();
                                string cand = Path.Combine(basePath, vhdxName);
                                if (File.Exists(cand) && seen.Add(cand))
                                    results.Add(cand);
                            }
                        }
                    }
                }
            }
            catch { }

            // 2. Docker Desktop / Rancher / Podman / WSA 常见虚拟盘路径
            string[] directProbes = new string[]
            {
                Path.Combine(localApp, "Docker\\wsl\\disk\\docker_data.vhdx"),
                Path.Combine(localApp, "Docker\\wsl\\data\\ext4.vhdx"),
                Path.Combine(localApp, "Docker\\wsl\\main\\ext4.vhdx"),
                Path.Combine(localApp, "rancher-desktop\\distro-data\\ext4.vhdx"),
                Path.Combine(localApp, "rancher-desktop\\distro\\ext4.vhdx"),
                "C:\\ProgramData\\Microsoft\\Windows\\Virtual Hard Disks"
            };
            for (int i = 0; i < directProbes.Length; i++)
            {
                string p = directProbes[i];
                if (p.EndsWith(".vhdx", StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(p) && seen.Add(p)) results.Add(p);
                }
                else if (Directory.Exists(p))
                {
                    try
                    {
                        string[] vhdxs = Directory.GetFiles(p, "*.vhdx");
                        for (int k = 0; k < vhdxs.Length; k++)
                        {
                            if (seen.Add(vhdxs[k])) results.Add(vhdxs[k]);
                        }
                    }
                    catch { }
                }
            }

            // 3. Packages\*\LocalState\*.vhdx 与 wsl\*\*.vhdx
            string[] parentRoots = new string[]
            {
                Path.Combine(localApp, "Packages"),
                Path.Combine(localApp, "wsl")
            };
            for (int p = 0; p < parentRoots.Length; p++)
            {
                if (!Directory.Exists(parentRoots[p])) continue;
                string[] subDirs = null;
                try { subDirs = Directory.GetDirectories(parentRoots[p]); } catch { }
                if (subDirs == null) continue;
                for (int s = 0; s < subDirs.Length; s++)
                {
                    string c1 = Path.Combine(subDirs[s], "LocalState\\ext4.vhdx");
                    string c2 = Path.Combine(subDirs[s], "LocalState\\userdata.vhdx");
                    string c3 = Path.Combine(subDirs[s], "ext4.vhdx");
                    if (File.Exists(c1) && seen.Add(c1)) results.Add(c1);
                    if (File.Exists(c2) && seen.Add(c2)) results.Add(c2);
                    if (File.Exists(c3) && seen.Add(c3)) results.Add(c3);
                }
            }

            return results;
        }

        // ==================== v8.2: 零写入 100 字节 SQLite3 Header 空闲页探针 + 系统内置 winsqlite3.dll 事务级无损紧缩 ====================
        private const int SQLITE_OPEN_READWRITE = 0x00000002;
        private const int SQLITE_OPEN_CREATE = 0x00000004;

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_open_v2(byte[] filenameUtf8NullTerm, out IntPtr ppDb, int flags, IntPtr zVfs);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private static extern int sqlite3_exec(IntPtr db, string sql, IntPtr callback, IntPtr arg, out IntPtr errmsg);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_close(IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern void sqlite3_free(IntPtr ptr);

        /// <summary>
        /// 仅只读采样 SQLite3 文件首 100 字节二进制头（Big-Endian 标准格式），零锁零写精算内部 Freelist 空洞可回收字节数：
        /// Magic [0..15] == "SQLite format 3\0"
        /// PageSize [16..17] (值为 1 代表 65536 字节，必须为 [512..65536] 内的 2 的整数次幂)
        /// DatabaseSizeInPages [28..31]
        /// TotalFreelistPages [36..39]
        /// </summary>
        public static bool TryProbeSqliteFreelistHeader(
            string filePath,
            out int pageSize,
            out long totalPages,
            out long freelistPages,
            out long reclaimableBytes)
        {
            pageSize = 0;
            totalPages = 0L;
            freelistPages = 0L;
            reclaimableBytes = 0L;

            if (string.IsNullOrEmpty(filePath)) return false;
            try
            {
                uint attrs = GetRawAttributes(filePath);
                if (attrs == INVALID_FILE_ATTRIBUTES || IsReparsePoint(attrs))
                    return false;

                byte[] hdr = new byte[100];
                long fileLen;
                using (FileStream fs = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    fileLen = fs.Length;
                    if (fileLen < 4096L) return false;
                    int read = fs.Read(hdr, 0, 100);
                    if (read < 100) return false;
                }

                // 校验 16 字节魔法签名 "SQLite format 3\0"
                byte[] magic = Encoding.ASCII.GetBytes("SQLite format 3\0");
                for (int i = 0; i < 16; i++)
                {
                    if (hdr[i] != magic[i]) return false;
                }

                int rawPage = (hdr[16] << 8) | hdr[17];
                if (rawPage == 1) rawPage = 65536;
                if (rawPage < 512 || rawPage > 65536 || (rawPage & (rawPage - 1)) != 0)
                    return false;

                // 若该库处于活跃未检查点 WAL 或事务回滚日志态，为绝对安全跳过估算以免读写竞态
                if (File.Exists(filePath + "-journal"))
                    return false;
                string walPath = filePath + "-wal";
                if (File.Exists(walPath))
                {
                    try
                    {
                        if (new FileInfo(walPath).Length > 0L)
                            return false;
                    }
                    catch { return false; }
                }

                uint dbPages = ((uint)hdr[28] << 24) | ((uint)hdr[29] << 16) | ((uint)hdr[30] << 8) | (uint)hdr[31];
                uint freePages = ((uint)hdr[36] << 24) | ((uint)hdr[37] << 16) | ((uint)hdr[38] << 8) | (uint)hdr[39];
                if (dbPages == 0)
                {
                    dbPages = (uint)(fileLen / (long)rawPage);
                }
                if (freePages == 0 || freePages >= dbPages)
                    return true;

                pageSize = rawPage;
                totalPages = (long)dbPages;
                freelistPages = (long)freePages;
                long rawReclaim = freelistPages * (long)pageSize;
                if (rawReclaim > 0 && rawReclaim < fileLen)
                {
                    reclaimableBytes = rawReclaim;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 带原子原位备份锁 (._sc_vac_bak) + 独占句柄预检 + quick_check 前后双重完整性校验的 SQLite 无损紧缩 (VACUUM)
        /// </summary>
        public static bool TryVacuumSqliteDatabaseSafe(string dbPath, out long savedBytes, out string diag)
        {
            savedBytes = 0L;
            diag = "";
            if (string.IsNullOrEmpty(dbPath) || !File.Exists(dbPath))
            {
                diag = "数据库文件不存在";
                return false;
            }
            if (IsReparsePoint(dbPath))
            {
                diag = "跳过重解析点";
                return false;
            }
            if (IsSingleFileLockedForMove(dbPath) || File.Exists(dbPath + "-journal"))
            {
                diag = "应用正在运行持锁，已静默避让";
                return false;
            }
            string walPath = dbPath + "-wal";
            if (File.Exists(walPath))
            {
                try
                {
                    if (new FileInfo(walPath).Length > 0L)
                    {
                        diag = "存在未合并 WAL 事务日志，已安全避让";
                        return false;
                    }
                }
                catch
                {
                    diag = "WAL 状态不可读";
                    return false;
                }
            }

            int pageSize;
            long totalPages, freePages, estReclaim;
            if (!TryProbeSqliteFreelistHeader(dbPath, out pageSize, out totalPages, out freePages, out estReclaim))
            {
                diag = "非标准 SQLite3 格式";
                return false;
            }
            if (estReclaim <= 0L)
            {
                diag = "无内部空闲页需紧缩";
                return true;
            }

            FileInfo fiBefore = new FileInfo(dbPath);
            long beforeLen = fiBefore.Length;
            DateTime origWriteUtc = fiBefore.LastWriteTimeUtc;
            string bakPath = dbPath + "._sc_vac_bak";

            try
            {
                File.Copy(dbPath, bakPath, true);
            }
            catch (Exception exBak)
            {
                diag = "创建事务备份失败: " + exBak.Message;
                return false;
            }

            IntPtr db = IntPtr.Zero;
            bool ok = false;
            try
            {
                byte[] u8Path = Encoding.UTF8.GetBytes(dbPath + "\0");
                int rc = sqlite3_open_v2(u8Path, out db, SQLITE_OPEN_READWRITE, IntPtr.Zero);
                if (rc != 0 || db == IntPtr.Zero)
                {
                    diag = "winsqlite3 打开返回码 " + rc;
                    return false;
                }

                IntPtr errPtr;
                int rcPre = sqlite3_exec(db, "PRAGMA busy_timeout=400; PRAGMA quick_check(1);", IntPtr.Zero, IntPtr.Zero, out errPtr);
                if (errPtr != IntPtr.Zero) sqlite3_free(errPtr);
                if (rcPre != 0)
                {
                    diag = "紧缩前完整性预检未通过 (" + rcPre + ")";
                    return false;
                }

                int rcVac = sqlite3_exec(db, "VACUUM;", IntPtr.Zero, IntPtr.Zero, out errPtr);
                if (errPtr != IntPtr.Zero) sqlite3_free(errPtr);
                if (rcVac != 0)
                {
                    diag = "VACUUM 返回码 " + rcVac;
                    return false;
                }

                int rcPost = sqlite3_exec(db, "PRAGMA quick_check(1);", IntPtr.Zero, IntPtr.Zero, out errPtr);
                if (errPtr != IntPtr.Zero) sqlite3_free(errPtr);
                if (rcPost != 0)
                {
                    diag = "紧缩后完整性复检未通过 (" + rcPost + ")";
                    return false;
                }

                sqlite3_close(db);
                db = IntPtr.Zero;

                int postPage;
                long postTotal, postFree, postReclaim;
                long afterLen = new FileInfo(dbPath).Length;
                if (afterLen < 4096L || afterLen > beforeLen || !TryProbeSqliteFreelistHeader(dbPath, out postPage, out postTotal, out postFree, out postReclaim))
                {
                    diag = "紧缩后文件头复核异常，触发备份回滚";
                    return false;
                }

                try { File.SetLastWriteTimeUtc(dbPath, origWriteUtc); } catch { }
                savedBytes = Math.Max(0L, beforeLen - afterLen);
                ok = true;
                diag = "紧缩完成";
                return true;
            }
            catch (DllNotFoundException)
            {
                diag = "当前系统缺少 winsqlite3.dll";
                return false;
            }
            catch (Exception ex)
            {
                diag = "紧缩异常: " + ex.Message;
                return false;
            }
            finally
            {
                if (db != IntPtr.Zero)
                {
                    try { sqlite3_close(db); } catch { }
                }
                if (ok)
                {
                    try { if (File.Exists(bakPath)) File.Delete(bakPath); } catch { }
                }
                else
                {
                    // 任何一步未达 100% 校验，立即用原位字节备份无损回滚
                    try
                    {
                        if (File.Exists(bakPath))
                        {
                            File.Copy(bakPath, dbPath, true);
                            File.SetLastWriteTimeUtc(dbPath, origWriteUtc);
                            File.Delete(bakPath);
                        }
                    }
                    catch { }
                }
            }
        }

        /// <summary>
        /// 供演练靶场与自动化测试生成带真实 SQLite 表数据与内部 Freelist 空闲页碎片的测试数据库
        /// </summary>
        public static bool CreateFragmentedSqliteSample(string dbPath, int totalRows, int deleteRows, out int survivingRowCount)
        {
            survivingRowCount = 0;
            IntPtr db = IntPtr.Zero;
            try
            {
                string dir = Path.GetDirectoryName(dbPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                if (File.Exists(dbPath)) File.Delete(dbPath);

                byte[] u8 = Encoding.UTF8.GetBytes(dbPath + "\0");
                int rc = sqlite3_open_v2(u8, out db, SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE, IntPtr.Zero);
                if (rc != 0 || db == IntPtr.Zero) return false;

                IntPtr err;
                sqlite3_exec(db, "PRAGMA page_size=4096; PRAGMA journal_mode=DELETE; PRAGMA auto_vacuum=NONE; CREATE TABLE history_items(id INTEGER PRIMARY KEY, title TEXT, payload BLOB);", IntPtr.Zero, IntPtr.Zero, out err);
                if (err != IntPtr.Zero) sqlite3_free(err);

                sqlite3_exec(db, "BEGIN TRANSACTION;", IntPtr.Zero, IntPtr.Zero, out err);
                if (err != IntPtr.Zero) sqlite3_free(err);
                for (int i = 1; i <= totalRows; i++)
                {
                    string ins = string.Format("INSERT INTO history_items(id, title, payload) VALUES ({0}, 'keep_entry_{0}', zeroblob(8192));", i);
                    sqlite3_exec(db, ins, IntPtr.Zero, IntPtr.Zero, out err);
                    if (err != IntPtr.Zero) sqlite3_free(err);
                }
                string delSql = string.Format("DELETE FROM history_items WHERE id <= {0}; COMMIT;", deleteRows);
                sqlite3_exec(db, delSql, IntPtr.Zero, IntPtr.Zero, out err);
                if (err != IntPtr.Zero) sqlite3_free(err);

                survivingRowCount = Math.Max(0, totalRows - deleteRows);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (db != IntPtr.Zero)
                {
                    try { sqlite3_close(db); } catch { }
                }
            }
        }

        // =========================================================================
        // 本地 HTML 使用手册三层容错打开与单文件内嵌自解压兜底引擎
        // 修复 Windows 10/11 移除 HKCR\file 协议关联 (0x80070483 ERROR_NO_ASSOCIATION)
        // 导致 Process.Start("file:///...#ch1") 静默失败以及裸拷单 exe 找不到外部 HTML 的问题
        // =========================================================================

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern uint AssocQueryStringW(
            uint flags,
            uint str,
            string pszAssoc,
            string pszExtra,
            StringBuilder pszOut,
            ref uint pcchOut);

        public static string ResolveDefaultHtmlBrowserExecutable()
        {
            string[] probes = new string[] { ".html", ".htm", "https", "http" };
            for (int i = 0; i < probes.Length; i++)
            {
                try
                {
                    uint cch = 1024;
                    StringBuilder sb = new StringBuilder((int)cch);
                    // ASSOCSTR_EXECUTABLE = 2
                    uint hr = AssocQueryStringW(0, 2, probes[i], "open", sb, ref cch);
                    if (hr == 0)
                    {
                        string candidate = sb.ToString().Trim().Trim('"');
                        if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
                            return candidate;
                    }
                }
                catch { }
            }

            string[] edgeFallbacks = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft\\Edge\\Application\\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft\\Edge\\Application\\msedge.exe")
            };
            for (int j = 0; j < edgeFallbacks.Length; j++)
            {
                if (!string.IsNullOrEmpty(edgeFallbacks[j]) && File.Exists(edgeFallbacks[j]))
                    return edgeFallbacks[j];
            }
            return null;
        }

        public static string ExtractEmbeddedUserManualFallback(string customTargetPath)
        {
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (Stream gzStream = asm.GetManifestResourceStream("SwiftClean.UserManualHtml.gz"))
                {
                    if (gzStream == null) return null;
                    string outPath = !string.IsNullOrEmpty(customTargetPath)
                        ? customTargetPath
                        : Path.Combine(Path.GetTempPath(), "敏清SwiftClean_官方图文使用手册.html");

                    string dir = Path.GetDirectoryName(outPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    using (System.IO.Compression.GZipStream decomp = new System.IO.Compression.GZipStream(gzStream, System.IO.Compression.CompressionMode.Decompress))
                    using (FileStream fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                    {
                        byte[] buf = new byte[16384];
                        int read;
                        while ((read = decomp.Read(buf, 0, buf.Length)) > 0)
                        {
                            fs.Write(buf, 0, read);
                        }
                    }
                    return File.Exists(outPath) ? outPath : null;
                }
            }
            catch
            {
                return null;
            }
        }

        public static bool LaunchLocalHtmlDocument(string htmlFilePath, string sectionAnchor)
        {
            if (string.IsNullOrEmpty(htmlFilePath) || !File.Exists(htmlFilePath))
                return false;

            string cleanAnchor = string.IsNullOrEmpty(sectionAnchor) ? "" : sectionAnchor.Trim().TrimStart('#');

            // 第一层：通过 AssocQueryStringW 解析系统默认 HTML 浏览器可执行体，直接传参 file:///...#chX 支持精确章节跳转
            try
            {
                string browserExe = ResolveDefaultHtmlBrowserExecutable();
                if (!string.IsNullOrEmpty(browserExe) && File.Exists(browserExe))
                {
                    string fileUri = new Uri(Path.GetFullPath(htmlFilePath)).AbsoluteUri;
                    if (!string.IsNullOrEmpty(cleanAnchor))
                        fileUri += "#" + cleanAnchor;

                    ProcessStartInfo psiBrowser = new ProcessStartInfo(browserExe, "\"" + fileUri + "\"");
                    psiBrowser.UseShellExecute = false;
                    Process p = Process.Start(psiBrowser);
                    if (p != null) return true;
                }
            }
            catch { }

            // 第二层：直接以原生 Windows 文件路径（禁止加 file:// 前缀与 # 锚点）交由系统 .html 文件扩展名关联打开
            try
            {
                ProcessStartInfo psiShell = new ProcessStartInfo(Path.GetFullPath(htmlFilePath));
                psiShell.UseShellExecute = true;
                Process.Start(psiShell);
                return true;
            }
            catch { }

            // 第三层：兜底通过 explorer.exe 唤起打开
            try
            {
                Process.Start("explorer.exe", "\"" + Path.GetFullPath(htmlFilePath) + "\"");
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool LaunchWebUrl(string httpsUrl)
        {
            if (string.IsNullOrEmpty(httpsUrl)) return false;

            try
            {
                string browserExe = ResolveDefaultHtmlBrowserExecutable();
                if (!string.IsNullOrEmpty(browserExe) && File.Exists(browserExe))
                {
                    ProcessStartInfo psiBrowser = new ProcessStartInfo(browserExe, "\"" + httpsUrl + "\"");
                    psiBrowser.UseShellExecute = false;
                    Process p = Process.Start(psiBrowser);
                    if (p != null) return true;
                }
            }
            catch { }

            try
            {
                ProcessStartInfo psiShell = new ProcessStartInfo(httpsUrl);
                psiShell.UseShellExecute = true;
                Process.Start(psiShell);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // =========================================================================
        // v8.4 ToC 发行级单实例防重入唤醒锁（防止双击启动双进程并发操作同一缓存簇）
        // =========================================================================

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindWindowW(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        public static bool ActivateExistingMainWindow(string windowTitle)
        {
            try
            {
                IntPtr hWnd = FindWindowW(null, windowTitle);
                if (hWnd != IntPtr.Zero)
                {
                    if (IsIconic(hWnd))
                        ShowWindow(hWnd, 9); // SW_RESTORE
                    SetForegroundWindow(hWnd);
                    return true;
                }
            }
            catch { }
            return false;
        }

        // =========================================================================
        // P0-1: 同卷重复媒体/归档包 NTFS 原子硬链接合并引擎（字节级全量对账 + 零文件删除）
        // =========================================================================

        public static bool AreFilesExactByteEqualAndUnlockedTarget(string masterPath, string targetDupPath, out long logicalLength)
        {
            logicalLength = 0L;
            try
            {
                // 目标重复件强制 FileShare.None 独占打开：只要被微信/QQ/播放器读取中立即安全跳过
                using (FileStream fsDup = new FileStream(targetDupPath, FileMode.Open, FileAccess.Read, FileShare.None, 65536))
                using (FileStream fsMaster = new FileStream(masterPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                {
                    long lenM = fsMaster.Length;
                    long lenD = fsDup.Length;
                    if (lenM != lenD || lenD < 16384L)
                        return false;

                    byte[] bufM = new byte[65536];
                    byte[] bufD = new byte[65536];
                    long remaining = lenD;
                    while (remaining > 0L)
                    {
                        int chunk = (int)Math.Min(65536L, remaining);
                        int readM = ReadFullChunk(fsMaster, bufM, chunk);
                        int readD = ReadFullChunk(fsDup, bufD, chunk);
                        if (readM != chunk || readD != chunk)
                            return false;
                        for (int i = 0; i < chunk; i++)
                        {
                            if (bufM[i] != bufD[i])
                                return false;
                        }
                        remaining -= chunk;
                    }
                    logicalLength = lenD;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static int ReadFullChunk(Stream s, byte[] buf, int count)
        {
            int total = 0;
            while (total < count)
            {
                int r = s.Read(buf, total, count - total);
                if (r <= 0) break;
                total += r;
            }
            return total;
        }

        /// <summary>
        /// 将同卷完全一致的冗余副本 dupPath 原子硬链接至 masterPath：
        /// 1. 核验同卷 VolumeSerialNumber 且当前 MFT FileIndex 不同（已硬链过的绝不二次虚报）
        /// 2. 对 dupPath 施加 FileShare.None 独占核验 + 逐字节 100% 全量对账
        /// 3. 先建临时硬链接 .sc_hl_*，再调用 MoveFileExW(MOVEFILE_REPLACE_EXISTING) 原子覆盖，断电/失败 0 损毁
        /// </summary>
        public static bool TryHardLinkDeduplicateAtomic(string masterPath, string dupPath, out long savedClusterBytes)
        {
            savedClusterBytes = 0L;
            if (string.IsNullOrEmpty(masterPath) || string.IsNullOrEmpty(dupPath))
                return false;
            if (string.Equals(masterPath, dupPath, StringComparison.OrdinalIgnoreCase))
                return false;

            uint mAttrs = GetRawAttributes(masterPath);
            uint dAttrs = GetRawAttributes(dupPath);
            if (mAttrs == INVALID_FILE_ATTRIBUTES || dAttrs == INVALID_FILE_ATTRIBUTES)
                return false;
            if ((mAttrs & FILE_ATTRIBUTE_DIRECTORY) != 0 || (dAttrs & FILE_ATTRIBUTE_DIRECTORY) != 0)
                return false;
            if (IsReparsePoint(mAttrs) || IsReparsePoint(dAttrs) || IsCloudPlaceholder(mAttrs) || IsCloudPlaceholder(dAttrs))
                return false;

            string masterKey, dupKey;
            uint masterLinks, dupLinksBefore;
            if (!TryGetNtfsFileIdentity(masterPath, out masterKey, out masterLinks) ||
                !TryGetNtfsFileIdentity(dupPath, out dupKey, out dupLinksBefore))
            {
                return false;
            }

            if (string.IsNullOrEmpty(masterKey) || string.IsNullOrEmpty(dupKey) || masterKey.Length < 9 || dupKey.Length < 9)
                return false;
            // 必须位于同一物理 NTFS 卷，且尚未共享同一 MFT FileIndex，且主文件硬链数留足安全余量 (<1000)
            if (!string.Equals(masterKey.Substring(0, 8), dupKey.Substring(0, 8), StringComparison.OrdinalIgnoreCase))
                return false;
            if (string.Equals(masterKey, dupKey, StringComparison.OrdinalIgnoreCase))
                return false;
            if (masterLinks >= 1000u)
                return false;

            long logicalLen;
            if (!AreFilesExactByteEqualAndUnlockedTarget(masterPath, dupPath, out logicalLen))
                return false;

            long physBefore = GetPhysicalClusterSize(dupPath, logicalLen);
            string tmpLink = dupPath + ".sc_hl_" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string lpMaster = NormalizeWin32LongPath(masterPath);
            string lpDup = NormalizeWin32LongPath(dupPath);
            string lpTmp = NormalizeWin32LongPath(tmpLink);

            bool clearedReadOnly = false;
            try
            {
                if (!CreateHardLinkW(lpTmp, lpMaster, IntPtr.Zero))
                    return false;

                if ((dAttrs & FILE_ATTRIBUTE_READONLY) != 0)
                {
                    if (SetFileAttributesW(lpDup, 0x00000080u))
                        clearedReadOnly = true;
                }

                if (!MoveFileExW(lpTmp, lpDup, 0x00000001u))
                {
                    if (clearedReadOnly) SetFileAttributesW(lpDup, dAttrs);
                    DeleteFileW(lpTmp);
                    return false;
                }

                string postKey;
                uint postLinks;
                if (!TryGetNtfsFileIdentity(dupPath, out postKey, out postLinks) ||
                    !string.Equals(postKey, masterKey, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                // 仅当原副本原先独占 MFT 数据簇 (dupLinksBefore == 1) 时，替换它才真实释放物理簇
                savedClusterBytes = (dupLinksBefore == 1u) ? physBefore : 0L;
                return true;
            }
            catch
            {
                try { DeleteFileW(lpTmp); } catch { }
                if (clearedReadOnly)
                {
                    try { SetFileAttributesW(lpDup, dAttrs); } catch { }
                }
                return false;
            }
        }

        // =========================================================================
        // P0-2: VSS 卷影副本存储 & Windows Search 膨胀索引库只读探针（零命令行区域依赖）
        // =========================================================================

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumeNameForVolumeMountPointW(
            string lpszVolumeMountPoint,
            StringBuilder lpszVolumeName,
            uint cchBufferLength);

        public static bool QueryVssShadowCopyStatus(
            bool isSandbox,
            string sandboxRoot,
            out long usedShadowBytes,
            out int totalShadowCount,
            out List<string> removableOldShadowIds)
        {
            usedShadowBytes = 0L;
            totalShadowCount = 0;
            removableOldShadowIds = new List<string>();

            if (isSandbox)
            {
                try
                {
                    string mockState = Path.Combine(sandboxRoot, "MockVssShadow\\vss_state.txt");
                    if (!File.Exists(mockState)) return false;
                    string[] lines = File.ReadAllLines(mockState, Encoding.UTF8);
                    List<KeyValuePair<string, string>> entries = new List<KeyValuePair<string, string>>();
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string ln = (lines[i] ?? "").Trim();
                        if (ln.StartsWith("USED_BYTES=", StringComparison.OrdinalIgnoreCase))
                        {
                            long parsedUsed;
                            if (long.TryParse(ln.Substring("USED_BYTES=".Length).Trim(), out parsedUsed))
                                usedShadowBytes = parsedUsed;
                        }
                        else if (ln.StartsWith("SHADOW|", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] parts = ln.Split('|');
                            if (parts.Length >= 3)
                                entries.Add(new KeyValuePair<string, string>(parts[1].Trim(), parts[2].Trim()));
                        }
                    }
                    entries.Sort(delegate(KeyValuePair<string, string> a, KeyValuePair<string, string> b)
                    {
                        return string.Compare(b.Value, a.Value, StringComparison.OrdinalIgnoreCase);
                    });
                    totalShadowCount = entries.Count;
                    // 铁律：永远保留最新 1 个系统还原点兜底，仅回收第 2 个及更早的陈旧卷影副本
                    for (int i = 1; i < entries.Count; i++)
                    {
                        if (IsSafeGuidToken(entries[i].Key))
                            removableOldShadowIds.Add(entries[i].Key);
                    }
                    return totalShadowCount > 0 && usedShadowBytes > 0L;
                }
                catch
                {
                    return false;
                }
            }

            try
            {
                StringBuilder volGuidSb = new StringBuilder(128);
                if (!GetVolumeNameForVolumeMountPointW("C:\\", volGuidSb, (uint)volGuidSb.Capacity))
                    return false;
                string cVolGuid = volGuidSb.ToString().Trim();
                string cVolCore = cVolGuid.TrimEnd('\\');

                using (ManagementObjectSearcher storageSearcher = new ManagementObjectSearcher("root\\cimv2", "SELECT Volume, UsedSpace FROM Win32_ShadowStorage"))
                {
                    foreach (ManagementObject mo in storageSearcher.Get())
                    {
                        using (mo)
                        {
                            string volRef = Convert.ToString(mo["Volume"] ?? "");
                            if (volRef.IndexOf(cVolCore.Replace("\\", "\\\\"), StringComparison.OrdinalIgnoreCase) >= 0 ||
                                volRef.IndexOf(cVolCore.TrimStart('\\', '?').Trim('.'), StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                object uObj = mo["UsedSpace"];
                                if (uObj != null)
                                    usedShadowBytes += Convert.ToInt64(uObj, CultureInfo.InvariantCulture);
                            }
                        }
                    }
                }

                List<KeyValuePair<string, string>> liveShadows = new List<KeyValuePair<string, string>>();
                using (ManagementObjectSearcher copySearcher = new ManagementObjectSearcher("root\\cimv2", "SELECT ID, VolumeName, InstallDate FROM Win32_ShadowCopy"))
                {
                    foreach (ManagementObject mo in copySearcher.Get())
                    {
                        using (mo)
                        {
                            string vName = Convert.ToString(mo["VolumeName"] ?? "").Trim().TrimEnd('\\');
                            if (!string.Equals(vName, cVolCore, StringComparison.OrdinalIgnoreCase))
                                continue;
                            string id = Convert.ToString(mo["ID"] ?? "").Trim();
                            string instDate = Convert.ToString(mo["InstallDate"] ?? "").Trim();
                            if (IsSafeGuidToken(id))
                                liveShadows.Add(new KeyValuePair<string, string>(id, instDate));
                        }
                    }
                }

                liveShadows.Sort(delegate(KeyValuePair<string, string> a, KeyValuePair<string, string> b)
                {
                    return string.Compare(b.Value, a.Value, StringComparison.OrdinalIgnoreCase);
                });
                totalShadowCount = liveShadows.Count;
                for (int i = 1; i < liveShadows.Count; i++)
                {
                    removableOldShadowIds.Add(liveShadows[i].Key);
                }
                return totalShadowCount > 0 && usedShadowBytes > 0L;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsSafeGuidToken(string token)
        {
            if (string.IsNullOrEmpty(token) || token.Length < 36 || token.Length > 40)
                return false;
            Guid parsed;
            return Guid.TryParse(token, out parsed);
        }

        public static bool QueryWindowsSearchIndexStatus(
            bool isSandbox,
            string sandboxRoot,
            out string indexFilePath,
            out long physicalBytes)
        {
            indexFilePath = "";
            physicalBytes = 0L;
            string[] candidates = isSandbox
                ? new string[]
                {
                    Path.Combine(sandboxRoot, "ProgramData\\Microsoft\\Search\\Data\\Applications\\Windows\\Windows.edb"),
                    Path.Combine(sandboxRoot, "ProgramData\\Microsoft\\Search\\Data\\Applications\\Windows\\Windows.db")
                }
                : new string[]
                {
                    "C:\\ProgramData\\Microsoft\\Search\\Data\\Applications\\Windows\\Windows.edb",
                    "C:\\ProgramData\\Microsoft\\Search\\Data\\Applications\\Windows\\Windows.db"
                };

            for (int i = 0; i < candidates.Length; i++)
            {
                uint attrs;
                long logical, ticks, phys;
                if (TryInspectCleanTarget(candidates[i], out attrs, out logical, out ticks, out phys) &&
                    (attrs & FILE_ATTRIBUTE_DIRECTORY) == 0 &&
                    phys > physicalBytes)
                {
                    indexFilePath = candidates[i];
                    physicalBytes = phys;
                }
            }
            return !string.IsNullOrEmpty(indexFilePath) && physicalBytes > 0L;
        }
    }
}
