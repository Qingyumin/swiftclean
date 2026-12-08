<div align="center">

<img src="assets/logo-color-128.png" width="92" height="92" alt="SwiftClean Logo" />

# 敏清 SwiftClean

**极快 · 极准 · 极全 · 极轻 · 零残留**

面向 Windows 10 / 11 的单文件原生系统盘（C: 盘）与数据盘（D: / E: 盘）全栈空间治理工具  
融合 **开源验证白名单秒清 · 非系统盘只读空间分析与白名单 · 全盘盲区雷达 · 系统巨兽瘦身 · 无感跨盘搬家 · 跨盘后悔仓可撤回** 于一体

[![Version](https://img.shields.io/badge/version-v9.0.0-e11d48?style=flat-square)](#)
[![Binary Size](https://img.shields.io/badge/single_exe-~865_KB_(<1MB)-10b981?style=flat-square)](#)
[![Platform](https://img.shields.io/badge/platform-Windows_10_%2F_11_(x64)-0ea5e9?style=flat-square)](#)
[![Zero Dependency](https://img.shields.io/badge/runtime-Native_.NET_4.8_%2B_Win32_(Zero_Install)-6366f1?style=flat-square)](#)
[![Safety Gate](https://img.shields.io/badge/safety_audit-79%2F79_Sandbox_%2B_9--Gate_Reverse_Verify-059669?style=flat-square)](#)
[![Background](https://img.shields.io/badge/background_daemon-0_Resident_%2F_0_Telemetry-18181b?style=flat-square)](#)

[**📖 在线高清图文 + GIF 手册**](https://qingyumin.github.io/releases/swiftclean/manual.html) · [**📘 Markdown 使用指南**](docs/USER_MANUAL.md) · [**⚡ 一键原生编译**](#-零依赖一键从源码编译) · [**🛡️ 安全与核心算法**](#-核心架构与算法创新)

<br/>

<img src="docs/images/gif_03_workspaces_tour.gif" width="920" alt="SwiftClean 四大工作台与内置手册动态巡礼" />

<sub>▲ 单文件 <code>SwiftClean.exe</code>（865 KB）实机运行动图：双盘顶栏切换、无边界风车龙卷风粒子球与四大工作区</sub>

</div>

---

## 为什么做 SwiftClean？

Windows 用户在清理 C 盘时长期面临两难困境：
- **传统商业卫士/大师**：动辄数百 MB 安装包、常驻后台服务与驱动、弹窗诱导付费，甚至因激进清理注册表或运行库导致软件损坏；
- **极客单点开源工具**（如 `BleachBit`、`Dism++`、`WizTree`、`Czkawka`）：各自擅长一隅，但缺乏**防误删可撤回后悔仓**，遇到微信/飞书/AI 大模型动辄几十 GB 的活跃目录时既不能硬删、也没有一键跨盘无感搬迁闭环。

**敏清 SwiftClean** 将设计哲学收敛为十一个字——**「极快 · 极准 · 极全 · 极轻 · 零残留」**：

| 维度 | 工程指标与承诺 |
| :--- | :--- |
| ⚡ **极快** | `FSCTL_ENUM_USN_DATA`（`$MFT` 主文件表秒级拓扑）+ `FindExInfoBasic + LARGE_FETCH` 双轨自适应引擎 + **双层工作窃取分片共享缓存闭环**，全盘大目录秒级透视、7日追踪 **`~122 ms`**，普通权限无感回退不弹窗。 |
| 🎯 **极准** | **零虚标真实物理收益**：基于 `GetCompressedFileSizeW` 实测物理簇，首创 **MFT 硬链接饱和度精算**、**同卷多群视频/静态大包 NTFS 原子硬链无损合并**、**路径前缀字典树正交归因**与 **100B SQLite 头部空闲页探针**；内置 **79 项隔离靶场门禁与 9 重反向防误删核验**。 |
| 🌐 **极全** | 一站式打通 **开源白名单与国民软件缓存清理（微信小程序/网盘/云音乐/剪映代理/Steam残片）** + **非系统盘空间比例矩阵图（Treemap）下钻透视** + **系统四大隐形黑洞（MEMORY.DMP/VSS旧还原点/膨胀Windows.edb）直清** + **Program Files 大型桌面软件 WOF 透明瘦身** + **飞书/微信/AI模型/iPhone备份跨盘无感搬家** + **零后台常驻系统计划任务每周静默清纯缓存**。 |
| 🪶 **极轻** | 单文件 **`865.0 KB`**（严格 `< 1 MB`，极速分享包仅 **`443 KB`**），调用 Windows 10/11 原生内置 `.NET Framework 4.8 + DirectX WPF + winsqlite3.dll`，无需安装 `.NET Runtime`、`WebView2` 或任何第三方 DLL。 |
| 🍃 **零残留** | 免安装绿色即启，**零后台服务、零开机自启、零注册表垃圾、零联网遥测**；点右上角 `✕` 关窗即 100% 彻底退出进程，自检沙箱运行后自动清空临时痕迹。 |

---

## 核心功能与实机画廊

### 1. 共识清理工作台（7 重反向核验 + 明细单文件排除 + WOF 无损压实）

默认仅勾选经过 `BleachBit / Winapp2 / Dism++ / Mole` 交叉验证的 **S + A 级纯缓存**，支持展开 **「明细」** 单独取消任意想保留的文件，并默认开启 **跨盘后悔仓保护（14 天内一键原路归位）**。

<div align="center">
<img src="docs/images/gif_01_clean_and_burst.gif" width="880" alt="扫描、明细排除与释放动图" />
</div>

### 2. 全界面 9 大交互控件导览 & 三层纸感抽拉交互

右侧纯白工作台支持点击 **`◀ 铺开纸面`**（或直接拖拽纸脊边缘）向左丝滑铺满全窗，检视超长路径毫无局促感：

| 主界面 9 大功能区编号标注 | 「铺开纸面」三层纸感抽拉动图 |
| :---: | :---: |
| <img src="docs/images/00_ui_anatomy_annotated.png" width="440" alt="9大控件编号标注" /> | <img src="docs/images/gif_02_paper_sheet_spread.gif" width="440" alt="铺开纸面抽拉动图" /> |

### 3. 四大深度治理能力矩阵

| 全盘大目录透视（揪出白名单外盲区） | 巨型与查重雷达（锁死运行组件，仅移备份） |
| :---: | :---: |
| <img src="docs/images/04_radar_giant_dirs.png" width="440" alt="全盘大目录透视" /> | <img src="docs/images/05_radar_duplicates.png" width="440" alt="巨型与查重雷达" /> |
| **存储扩展实验室（系统巨兽瘦身 + 跨盘无感搬家）** | **跨盘后悔归位时间轴（WAL 断电自愈 + 防覆盖）** |
| <img src="docs/images/07_storage_lab.png" width="440" alt="存储扩展实验室" /> | <img src="docs/images/08_vault_timeline.png" width="440" alt="后悔归位时间轴" /> |

---

## 与主流同类产品横向对比

| 能力维度 | 传统商业安全卫士 | BleachBit | Dism++ | WizTree | Mole (macOS) | **敏清 SwiftClean v8.3** |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **包体大小与依赖** | 150~400 MB 安装包 | ~45 MB (GTK) | ~5 MB | ~7 MB | CLI 脚本 | **649 KB 单文件免装** |
| **后台驻留与弹窗** | 常驻服务 + 广告 | 无 | 无 | 无 | 无 | **零驻留 · 零联网 · 永久免费** |
| **防误删跨盘后悔仓** | ❌ 直接抹除 | ❌ 直接抹除 | ❌ 直接抹除 | ❌ 手动删除 | ❌ 直接抹除 | **✅ 跨盘 WAL 后悔仓 14 天一键归位** |
| **内嵌 Chromium 多分区纯缓存** | ❌ 漏扫动态子分区 | ❌ 仅固定路径 | ❌ | ❌ | 部分 | **✅ 结构签名探测 · 硬锁 Cookies/sdk_storage** |
| **AI 助手冷会话 & 编辑时间轴** | ❌ 盲区 | ❌ | ❌ | ❌ | ❌ | **✅ debug-logs 直清 + ≥14d/30d 冷簇可逆归档** |
| **SQLite 空闲页无损紧缩** | ❌ | ⚠️ 无原位备份 | ❌ | ❌ | ❌ | **✅ 100B 探针 + 原位备份无损 VACUUM** |
| **已卸载软件孤儿残留识别** | ⚠️ 激进易误删 | ❌ | ❌ | ❌ | 部分 | **✅ 五道证据门禁 + 仅移后悔仓隔离** |
| **MFT 硬链接 & 正交去重** | ❌ 重复虚算体积 | ❌ | 部分 (WinSxS) | ✅ | — | **✅ 链接度饱和精算 + 前缀字典树正交归因** |
| **扫描后自动反向复核** | ❌ | ❌ | ❌ | ❌ | ❌ | **✅ 内置 9 重防误删自检门禁** |
| **WOF 内核无损软件瘦身** | ❌ | ❌ | ✅ | ❌ | ❌ | **✅ 香农熵预筛 + 4 线程并行压实** |
| **休眠 / 分页 / VHDX 瘦身** | 部分 | ❌ | 部分 | ❌ | ❌ | **✅ 三大系统巨兽一键可逆调优** |
| **飞书/微信/AI模型搬 D 盘** | 需装驻留全家桶 | ❌ | ❌ | ❌ | ❌ | **✅ 温和退应用 + ACL 克隆 + Junction** |

---

## 核心架构与算法创新

SwiftClean 并非简单的“删除脚本套壳”，而是在 Windows 文件系统底层针对**安全性**与**真实收益精算**构建了五项核心算法：

1. **NTFS MFT 硬链接引用度饱和精算定理（`v8.1` `ComputeExactHardlinkSaturatedBytes`）**  
   现代包管理器（`pnpm store`、`uv`、`Cargo`）与 `WinSxS` 大量使用 NTFS 硬链接共享同一物理簇。敏清通过零权限句柄 `CreateFileW(dwDesiredAccess: 0) + GetFileInformationByHandle` 读取 `64-bit FileIndex` 与 `nNumberOfLinks = L`：当某物理节点仅有 `k < L` 条路径落入待清池（说明外部活跃工程仍持有硬链接锚点），删除缓存目录链接仅使引用计数降为 `L - k > 0`，磁盘实际可释放物理空间被**严格精算为 `0 B`**；仅当 `k == L` 全引用饱和时精确计入 `1` 份物理簇体积。
2. **NTFS `$I30` 目录索引陈旧时间戳穿透校验（`fi.Refresh()` 热句柄防误删）**  
   Windows 内核在长连接写入日志/锁文件期间不会实时刷写父目录 `$I30` B-Tree 中的时间戳快照，传统枚举极易把正在运行的热临时文件误判为“数天前的旧文件”。敏清对命中候选调用 `GetFileAttributesExW` 强制读取真实 MFT 属性，结合 `CreationTimeUtc` 与 `LastWriteTimeUtc` 取近值，并对 `Temp\.net` 单文件宿主运行库施加 14 天保护、对 `.lock/.pid` 互斥哨兵 100% 豁免。
3. **每次扫描内置 7 重反向安全自检门禁（`VerifyAndSanitizeScanReport`）**  
   不等用户点击清理，每次扫描收尾即对 100% 命中文件执行二次反向审计：① L0 核心资产铁锁二次熔断（`System32 / EFI / .sys / 聊天库 / 设计原稿 / 完整模型权重`）→ ② 24h 热 Temp 复核 → ③ `.NET` 宿主解包库保护 → ④ 互斥哨兵锁剔除 → ⑤ 跨规则 `HashSet` 唯一路径去重 → ⑥ WOF 已压缩（`Physical + 4KB < Logical`）剔除 → ⑦ `AppData/ProgramData` 软件内部同名组件查重锁死。
4. **首尾双窗香农熵（Shannon Entropy）预筛 + 并行 WOF `XPRESS8K` 压实**  
   采样文件首尾 `8 KB` 计算字节分布熵 $H = -\sum p_i \log_2 p_i$，在毫秒级自动跳过高熵已压缩资源（$H > 7.55$），仅对真正可压缩的未压实 PE/静态库估算保守真实收益并执行 4 线程并行 `FSCTL_SET_EXTERNAL_BACKING`。
5. **零写入 100B SQLite 空闲页探针 + 系统内置 `winsqlite3.dll` 原位备份无损紧缩（`v8.2`）**  
   VS Code / Cursor（`state.vscdb`）与浏览器（`History` / `Favicons`）在删除旧状态后，释放的数据页长期滞留于文件内部 Freelist 空闲链表。敏清扫描阶段仅读取前 `100` 字节文件头（大端解析 `Offset 16` 页大小与 `Offset 36` 空闲页计数），`0` 写入精确算出空洞体积；执行时先落盘 `._sc_vac_bak` 原子备份并校验 `PRAGMA quick_check(1)`，通过系统原生 `winsqlite3.dll` 执行事务级 `VACUUM` 紧缩（不删一条用户记录），同时物理硬拦截一切 `Login Data`、`Cookies` 与聊天数据库。
6. **路径前缀字典树（Path-Prefix Trie）正交空间归因与五道门禁孤儿残留雷达（`v8.2`）**  
   通过分段路径前缀字典树自底向上扣减已入选后代子树的字节体积，数学级保证任意两条结果目录零祖先包含重叠；同时结合 `Uninstall` 三视图注册表、`Program Files`、活跃进程表、`0` 可执行文件铁律与 `≥ 90` 天冷度五道门禁，精准识别已卸载软件遗留的孤儿 `AppData` 目录，仅提供一键迁入跨盘后悔仓隔离（0% 自动硬删）。
7. **内嵌 Chromium 多分区结构签名引擎与 AI IDE 冷会话/编辑时间轴分层治理（`v8.3`）**  
   针对飞书（`LarkShell\aha\users\*\PartitionsV2\*` / `profile_*`）、钉钉、Slack、Discord、Notion、Teams、VS Code/Cursor 等动态深层多实例分区，先做 Chromium Profile 结构指纹验真，仅提取 `Cache_Data / Code Cache / GPUCache / Service Worker\CacheStorage` 纯瞬态缓存，并将 `Cookies / Local Storage / IndexedDB / sdk_storage` 纳入第 9 重反向安全门禁 `[I-9]` 硬锁；同时对 AI 编程助手 `debug-logs`、`≥14d` 冷 `chatEditingSessions` 改码工作集簇、`≥30d` `User\History` 冷编辑快照桶（保留近 30 天撤回轴）及原工程已删孤儿工作区实施 A/B 分级治理。
8. **WAL 预写事务后悔仓与跨盘无损合并搬迁引擎**  
   跨盘迁入后悔仓前先落盘 `manifest.wal.tsv` 预写日志，断电重启自动对账自愈（含 `._sc_vac_bak` 断电回滚）；归位时若原路径存在更新版本同名文件，自动改名并存绝不覆盖。跨盘搬家支持 `Restart Manager (rstrtmgr.dll)` 精准子路径句柄侦测、`robocopy /COPY:DAT /XJ` 增量无损合并与 `._sc_migrating_bak` 事务回滚保护。

---

## 快速上手与使用手册

### 方式 A：直接运行绿色便携包（推荐普通用户）
1. 解压 [`release/敏清SwiftClean_v8.3_绿色免安装便携版.zip`](release/敏清SwiftClean_v8.3_绿色免安装便携版.zip)；
2. 双击运行 `SwiftClean.exe`，等待数秒看见绿色 **`✓ 已反向核验 · 9 重防误删门禁 100% 零误伤通过`** 提示后点击 **`⚡ 一键放心清理`**；
3. 遇到不理解的界面或按钮，随时点击**软件最左下角「📖 书本图标」**打开内置目录手册，或双击同目录下的 [`使用手册_敏清SwiftClean图文指南.html`](docs/使用手册_敏清SwiftClean图文指南.html) 查看完整截图 + GIF 动图指南。

### 方式 B：零依赖一键从源码编译（无需安装 Visual Studio / .NET SDK）
只要是原生 Windows 10 / 11 系统，打开 PowerShell 执行一行命令即可自动生成图标、编译单文件 `dist\SwiftClean.exe`、跑完 **49 项隔离靶场安全自检**并打包便携 ZIP：

```powershell
powershell -ExecutionPolicy Bypass -File .\build\Build-SwiftClean.ps1
```

### 命令行自动化验证接口（供开发者与安全审计）
```powershell
# 1. 运行隔离沙箱 49 项安全熔断 + 23 枚高危金丝雀 SHA-256 零误伤自检
.\dist\SwiftClean.exe --cli selftest

# 2. 对本机真实 C: 盘执行 100% 只读扫描与 9 大核心安全不变量反向审计（零写操作）
.\dist\SwiftClean.exe --cli verify-live
```

---

## 目录结构

```text
swiftclean/
├── assets/                     # 官方品牌双态徽标与自动生成多分辨率 .ico
├── build/
│   ├── Build-SwiftClean.ps1    # 零外部依赖一键编译、45项自检与便携包构建脚本
│   └── QuickGuide.txt          # 随包附带纯文本快速上手说明
├── dist/
│   └── SwiftClean.exe          # 单文件原生可执行程序 (629.5 KB)
├── docs/
│   ├── 使用手册_敏清SwiftClean图文指南.html  # 带目录搜索、截图与 GIF 动图的离线交互手册
│   ├── USER_MANUAL.md          # Markdown 版图文使用手册
│   └── images/                 # 全界面静态高清标注截图与 GIF 动态演示图
├── release/                    # 最新绿色免安装便携版 ZIP 发行包
└── src/
    ├── Models.cs               # 数据契约与 SwiftScore 三维评分模型
    ├── Win32Native.cs          # Win32 / NTFS MFT / WOF / RestartManager P/Invoke
    ├── SafetyAndRules.cs       # L0~L4 五道防误删铁锁与开源验证共识白名单库
    ├── CleanEngine.cs          # 全并发扫描、MFT 硬链接饱和精算、7重反向核验与 WAL 引擎
    ├── DesktopApp.cs           # 三层纸感动力学 WPF 原生客户端与内置手册视图
    └── Program.cs              # 入口、UAC 提权子任务与 41 项靶场自动化测试套件
```

---

## 作者与致谢

- **作者**：达芬奇Vincent（微信号：`seveniear_7`）
- **致谢**：白名单交叉验证与设计灵感致敬 `BleachBit`、`Winapp2`、`Dism++`、`Czkawka`、`WizTree` 与 `Tw93/Mole`。
- **许可承诺**：永久免费，无广告、无捆绑、无后台常驻。
