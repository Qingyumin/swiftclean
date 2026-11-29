# 敏清 SwiftClean v2.1 · 产品与「极简×动态粉碎」客户端架构设计说明书（Windows 专享版）

> **版本定位**：在 v2.0 架构基础上进一步收敛与加固三大关键约束：① **平台严格限定 Windows 10 / Windows 11（x64 / ARM64）**，砍掉一切跨平台抽象包袱，100% 调用 Win32 / NTFS 原生安全能力，并落地透明底 **S+C 双折带矢量品牌标识**；② **确立「开源共识白名单定生死、热度算法仅在池内排先后」的最高防误删宪法**，不在成熟开源软件验证名单内的文件一律物理免碰；③ **补齐工作电脑「零碰真实 C 盘」五道隔离开发测试体系**，保障开发者在主力办公机上放心编码调试。  
> **适用仓库路径**：可直接作为 GitHub 仓库 `docs/product-design-v2.md` 使用。

---

## 一、项目核心定义（Windows 专享与品牌视觉锚点）

| 维度 | 设计决策 |
| --- | --- |
| **中文名 / 英文名** | **敏清 · SwiftClean** |
| **品牌矢量标识（S+C Logo）** | 透明底 **S+C 三折流线飘带标**（上翼珊瑚橙至钴蓝构成 `C` 弧，中折深靛蓝阴影与下刃天青蓝构成 `S` 流线，象征 **Swift 迅捷切入 + Clean 纯净腾退**；已提取交付彩色版 `assets/swiftclean-logo.svg` 与单色版 `assets/swiftclean-logo-mono.svg`） |
| **唯一目标操作系统** | **仅限 Windows 10（1903+）/ Windows 11（x64 & ARM64）**——放弃 macOS/Linux 兼容层，换取对 NTFS 簇分配、WOF 透明压缩、`IFileOperation` 回收站、Restart Manager 占用探测与 Windows Sandbox 的极致原生支持 |
| **核心动词（Single-Verb Scope）** | **腾退（Reclaim）**——让用户在零系统风险、零办公文件与聊天记录丢失的前提下，把 C 盘被吞噬的物理簇安全拿回来 |
| **一句话定位** | 纯本地、开源免费、仅清理开源共识白名单、单文件即开即走的 Windows C 盘安全瘦身工具 |
| **主 Slogan** | 敏而迅捷，清而稳妥 |
| **客户端视觉锚点** | **95% 时间静态极简工作台 + 5% 执行时刻物理级动态粉碎回馈** |
| **明确不做（永久冻结边界）** | 不支持非 Windows 系统、**绝不凭启发式猜测清理白名单外的陌生目录**、不常驻后台、不装内核驱动、不改注册表清理、不做开机启动项/进程管理/内存清理/软件卸载、不打恐吓式“健康评分”、零联网遥测 |

---

## 二、GitHub 开源安全清理生态实查与借力矩阵（v2.0 纠偏升级）

### 2.1 对原 v1.0 草案参考清单的合规与事实纠偏

1. **`ferris-scan` 风险替换**：GitHub 实查 `Vnilabean/ferris-scan` 仅十余星且**未声明开源协议（`license: null`，法律上默认保留全部权利，不可混编分发）**，亦非 NTFS MFT 扫描器。v2.0 底层扫描改用成熟的 **`Byron/jwalk`**（MIT，并行目录遍历）配合 **`windows-sys`**（MIT/Apache-2.0）调用 Win32 原生 `FSCTL_ENUM_USN_DATA` / `FindFirstFileExW(FindExInfoBasic)`。
2. **`sifty` 语言定位修正**：`Vortrix5/sifty`（MIT）实为 Python CLI/TUI 项目而非 Rust，但其 **「默认 Dry-Run + 强制回收站 + 本地 Undo 账本」** 的安全闭环极佳，v2.0 吸收其交互契约并由 Rust 原生重写。

### 2.2 GitHub 顶级「保险派」开源项目能力拆解与协议隔离表

> **协议铁律**：主仓库拟采用 **MIT License**。对 MIT / Apache-2.0 项目可参考数据结构或引入独立 Crate；对 **GPL-3.0** 项目严格执行 **Clean-Room 隔离**——仅对标产品交互思路与公开目录常识，绝不复制、翻译或内嵌任何一行源码。

| GitHub 开源项目 | 规模与协议 | 核心「保险」机制拆解 | SwiftClean v2.0 吸收方式 |
| --- | --- | --- | --- |
| **tw93/Mole** | ★76k+ · GPL-3.0 | 极简克制的交互审美、多级白名单保护、开发者与常用软件缓存目录归纳 | **仅对标产品气质与场景分类**（严禁内嵌 GPL 脚本） |
| **qarmin/czkawka** | ★35k+ · MIT (core) | Rust 多线程可中断扫描、空目录/临时文件/损坏软链校验、用硬链接替代直接删除 | 借鉴多线程异步进度流与符号链接防穿透逻辑 |
| **voidcosmos/npkill** + **tbillington/kondo** | ★9.6k / ★2.6k · MIT | **项目级上下文校验（Project-aware）**：确认同级存在 `package.json` / `Cargo.toml` / `.sln` 后才认定构建目录可安全重建，并按源码最新修改时间计算闲置天数 | **核心引入**：「可重生证明（Reproducible Proof）」徽章，彻底消除误删源码焦虑 |
| **IridiumIO/CompactGUI** | ★9.4k · GPL-3.0 | 调用 Windows 10/11 内核原生 **WOF（Windows Overlay Filter）** 透明压缩 API，**不删任何文件即可缩减程序体积 30%～50%** | **核心引入**：用 Rust 直接调用 Win32 `DeviceIoControl(FSCTL_SET_EXTERNAL_BACKING)` 原生接口实现「零删除液压瘦身」 |
| **builtbybel/FluentCleaner** | ★7.7k · MIT | Windows 清理规则完全透明化，拒绝黑盒，每项均展开真实物理路径与判定依据 | 借鉴「规则白盒面板」，任意条目一键展开命中原因 |
| **darkmatter2048/WindowsCleaner** + **harry0703/MangoDisk** | ★5.2k / ★6.2k | 国产软件痛点验证（微信/QQ 缓存目录分层、大目录分析） | 针对微信 `Msg/*.db` 聊天库与 `FileStorage/Cache` 缩略图建立硬编码级正反双向断言 |
| **Byron/trash-rs** | MIT | 跨平台系统回收站调用封装（Windows `IFileOperation`） | 直接作为回收站动作依赖库引入 |

---

## 三、从「单一删除」升级为「三维保险瘦身引擎（删 · 压 · 迁）」

传统清理工具只有“删 / 不删”二元动作，这也是用户“不敢清”或“清完没效果”的根源。SwiftClean v2.0 按文件性质提供三种物理瘦身通道：

### 3.1 通道一：安全粉碎直清（Shred to Recycle / Direct Reclaim）
- **适用对象**：
  1. 🟢 **纯系统/浏览器瞬态垃圾**（`%TEMP%`、Edge/Chrome `Cache_Data`、崩溃转储 `CrashDumps`、Windows Delivery Optimization 缓存）；
  2. 🟢 **经锁文件验明的「100% 可重生构建物」**（同级含 `pnpm-lock.yaml` / `package-lock.json` 的陈旧 `node_modules`，同级含 `Cargo.toml` 的陈旧 `target/`，Gradle/Maven/uv/pip 缓存）。
- **为什么极度保险**：哪怕用户明天突然要重新跑半年前的老项目，只需一行 `pnpm i` 或 `cargo build` 即可完整复原，零数据资产损失。

### 3.2 通道二：跨盘 7 天后悔隔离舱（Cross-Drive Undo Vault）——解决「C 盘回收站不腾空间」死穴
- **关键工程洞察（v1.0 盲区修补）**：
  - 在 Windows 下，把 C 盘 20 GB 微信缓存移入 **C 盘自身的 `$Recycle.Bin`，C 盘可用空间 1 个字节都不会增加**！而且当 C 盘只剩 3 GB 爆红或回收站超过默认配额时，回收站 API 会直接报错跳过或被迫硬删。
- **SwiftClean v2.0 解法**：
  - 自动探测本机是否存在空闲容量充足的非系统分区（如 `D:\`、`E:\`）；
  - 若存在，默认对 🟡 **谨慎清理项**（如微信/QQ/飞书过期附件缓存、Downloads 陈旧安装包）启用 **「跨盘隔离舱（`D:\.swiftclean-vault\<batch-id>\`）」**：
    1. **C 盘物理空间立即 100% 释放**；
    2. 写入只读账本 `manifest.json`（记录原完整路径、文件大小、修改时间、SHA-256 抽样指纹）；
    3. 用户打开软件7天内，点击「存根一键归位」即可按原目录树毫秒级迁回；满 7 天下次启动工具时温和提示是否彻底销毁过期舱体。
  - 若单盘轻薄本无 `D:\` 盘，则回退系统回收站（`IFileOperation`），并在界面诚实披露：**「已移入回收站安全观察，确认软件运行无碍后清空回收站即可释放物理空间」**。

### 3.3 通道三：WOF 内核无损透明压实（Zero-Delete Hydraulic Slimming）
- **适用对象**：绝对不能删、也无法搬家的 C 盘体积巨兽（如 `C:\Program Files\Microsoft Visual Studio`、JetBrains IDE 本体、NVIDIA CUDA Toolkit、Adobe 主程序目录）。
- **底层机制**：直接调用 Windows 10/11 内置的 `WOF_PROVIDER_FILE`（`FILE_PROVIDER_COMPRESSION_XPRESS8K` / `XPRESS16K`）内核接口：
  - 系统内核在读取文件时硬件级透明解压（现代 NVMe SSD + 多核 CPU 顺序读延迟几乎零感知，随机读实测开销极低）；
  - **不删除任何文件、不改路径、不破坏数字签名与软件升级**，单次即可为开发环境/大型软件无损压出 **8～25 GB** 真实可用空间；
  - 严格避开频繁改写的数据库文件与系统引导文件，支持随时一键无损解压还原。

---

## 四、多源混合热度推断算法 v2.0（含云盘与物理簇修正）

保留 v1.0 **「绝不开启 NTFS 全局 `atime` 更新（不动 `NtfsDisableLastAccessUpdate`）」** 的核心工程决策，升级四项精确度保障：

### 4.1 物理占盘字节 vs 逻辑字节（防云盘自杀式拉取）
1. **云盘占位符硬熔断**：扫描器读取 `WIN32_FIND_DATAW.dwFileAttributes` 时，凡命中 `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS (0x00400000)`、`FILE_ATTRIBUTE_RECALL_ON_OPEN` 或 `FILE_ATTRIBUTE_OFFLINE`，**立即标记为「云端占位（0 本地占用）」并跳过一切内容读取**，严防把 OneDrive / iCloud 云端几十 GB 文件反向下载回 C 盘！
2. **真实物理簇统计**：一律通过 `GetCompressedFileSizeW` 计算真实分配簇大小（`AllocatedSize`），准确识别稀疏文件（Sparse Files）与已被 WOF 压缩过的文件，拒绝虚报清理收益。

### 4.2 原子级占用探测（零驱动替代全局内核句柄扫描）
- v1.0 计划扫描全局打开句柄，但内核句柄枚举易受权限限制与安全软件拦截。
- v2.0 改为两级零驱动探测：
  1. **扫描阶段快速探针**：尝试以 `CreateFileW(..., 0, 0 /* dwShareMode = 0 */, ..., FILE_FLAG_BACKUP_SEMANTICS)` 瞬时探测共享冲突——若返回 `ERROR_SHARING_VIOLATION`，说明正被某进程独占或打开，直接置为 `LOCKED_ACTIVE`；
  2. **详情与执行前复检**：仅对命中冲突或待执行的批次调用官方 **Windows Restart Manager API (`RmStartSession` → `RmRegisterResources` → `RmGetList`)**，精准拿回占用进程名（如 `WeChat.exe`、`Code.exe`）展示在界面上。

### 4.3 自研创新：敏清三维腾退指数 `SwiftScore (0–100)` 与 `S / A / B / L` 四级直观分级

为了兼顾 **「绝对零误删安全底线」** 与 **「用户一眼看懂、清晰明了的可心算透明度」**，敏清采用 **「安全底座准入 + 三维整数加法评分」双闸门架构**：

1. **安全底座准入（Gate 1）**：不在多方开源共识白名单内的任何目录，或命中 `L0` 保护规则（系统核心、微信 `Msg/File`、登录凭据、无工程锁文件的同名 `target` 目录），一律归入 **`L级 · 免碰铁锁`**，物理禁用勾选，**评分永不具备越权解锁能力**。
2. **三维透明腾退分（Gate 2）**：对准入安全池的候选条目，采用用户 1 秒即可心算核验的三维正交加法模型：

$$\text{SwiftScore}(d) = V_{\text{空间收益}\in[0,40]} + C_{\text{字节加权沉睡冷度}\in[0,35]} + R_{\text{可逆安全}\in[0,25]}$$

- **$V$ 空间收益分（`0–40 分`）**：基于 `GetCompressedFileSizeW` 真实物理簇占用 MB 数的对数映射 $\text{round}(10 \cdot \log_{10}(1 + \text{MB}/4))$。
- **$C$ 沉睡冷度分（`0–35 分`，独创「字节质量加权沉睡天数」）**：按目录内每个文件的 $\sum(\text{PhysicalBytes}_i \times \text{IdleDays}_i) / \sum\text{PhysicalBytes}_i$ 加权统计冷度，再按 $\text{round}(35 \cdot \ln(1+\text{IdleDays}) / \ln(181))$ 映射——彻底防止 `%TEMP%` 或浏览器目录里刚写入 1 个几 KB 的活跃索引文件就掩盖掉内部 95% 沉睡数月的 GB 级陈旧缓存。
- **$R$ 可逆安全分（`0–25 分`）**：含 `package-lock / pnpm-lock / Cargo.toml` 100% 可重生构建产物赋 `25` 分；开源共识纯瞬态缓存赋 `24` 分；Win10/11 `WOF (XPRESS8K)` 零删除无损压实赋 `23` 分；跨盘 7 天后悔隔离舱赋 `19` 分（存在少量活跃句柄时轻扣 `2` 分并提示 `L4` 自动跳过）。
- **四级一目了然分级勋章**：
  - **`S级 · 必清巨兽`（`80–100分`，翡翠绿）**：体量大 + 沉睡久 + 100% 安全可重建，默认勾选；
  - **`A级 · 纯净秒清`（`60–79分`，澄澈青）**：验证纯缓存与无损压实，默认勾选；
  - **`B级 · 审慎瘦身`（`1–59分` 或后悔舱通道，琥珀金）**：近期缓存或聊天缩略图，走跨盘 7 天后悔隔离舱兜底，随时一键原路归位；
  - **`L级 · 免碰铁锁`（安全底座锁定，珊瑚红）**：物理禁选，100% 零触碰。

---

## 五、「极简手术刀 × 动态粉碎（Kinetic Shred）」客户端交互与视觉规范

> **设计哲学**：市面清理工具把动态效果做成了“开机小火箭、全屏金币礼花、红色感叹号焦虑营销”，既重又俗。SwiftClean 的「动态粉碎」借鉴 **博朗（Braun）精密仪器 + Teenage Engineering 物理秩序感**：**界面平时安静得像一张等宽排版的实验室检验单；唯有你长按确认执行的那 1 秒，数据块才在视口内发生干脆利落的物理切条解构。**

### 5.1 窗口结构与极简约束（Anti-Bloat UI Rules）
1. **黄金单窗尺幅**：默认 `960 × 640 px`，无左侧多层导航树、无顶部 Banner、无设置迷宫、无登录头像、无评分恐吓。
2. **三段式垂直秩序**：
   - **顶栏 · C 盘物理水位尺（Mass Horizon Bar）**：一条高精度分段水平条，左侧实时显示已用系统/个人数据、中间高亮本次可腾退体素块（绿/青/琥珀分色）、右侧剩余空间；全部数字启用 `tabular-nums` 等宽对齐，杜绝跳字抖动。
   - **中舱 · 比例体素工作台（Proportional Shred Deck）**：左侧 `62%` 为三色分级清理与无损压实清单（每行自带微型质量条与可重生/隔离保护标签）；右侧 `38%` 为 **白盒证据检视器（White-Box Inspector）**——点击任意条目，立即透明展示物理路径、占用进程探针结果、闲置天数信号来源与瘦身方式说明。
   - **底栏 · 瘦身通道切换器 + 长按蓄力粉碎键（Hold-to-Shred Trigger）**：底部居中偏右设唯一主操作键，显示精确到 `0.1 GB` 的本次预计腾退总量。

### 5.2 动态粉碎核心微交互四部曲（60/120fps，耗时严格 ≤ 900ms）

| 阶段 | 交互与物理动效表现 | 工程与克制边界 |
| --- | --- | --- |
| **① 悬停预切线（Laser Pre-Score）** | 鼠标移入底部粉碎按钮时，待执行条目的质量色块表面浮现极细的 `2px` 纵向激光预切虚线，暗示即将发生物理切割，其余未勾选项保持静止 | 纯 CSS/Shader 透明度变化，零 CPU 开销 |
| **② 1.0 秒阻尼长按蓄力（Tension Charge）** | 抛弃烦人的“确定要删除吗？”弹窗！采用 **长按 `1.0s` 充能确认**：按下瞬间进度光带从左向右匀速拉满，伴随轻微横向高频张力微颤（振幅 `1px`）；中途松手立即归零取消 | 彻底杜绝手滑误点，同时为后续释放蓄满心理期待感 |
| **③ 语义同构三态解构（Tri-Mode Kinetic Action）** | **A. 粉碎直清（Shred）**：色块沿预切线瞬间裂解为数百枚 `3×8 px` 矩形体素微粒，受向右上方涡流场牵引加速剥离、透明消散；<br>**B. WOF 无损压实（Hydraulic Crush）**：色块**不碎裂**，两侧金属卡尺向内合拢将其横向压窄 `40%`，表面浮现高密斜纹锁扣；<br>**C. 跨盘后悔舱（Vault Eject）**：色块整体向右高速滑入舱门，折叠打印出一张可点击的「7 天后悔存根条」 | 动效时长绑定真实异步 I/O 进度，最短 `550ms`、封顶 `900ms`，绝不为了演动画故意拖慢清理速度；遵循系统 `prefers-reduced-motion` 自动降级为瞬时淡出 |
| **④ 水位退潮与等宽回执（Receding Tide & Receipt）** | 随微粒消散，顶部 C 盘红色警戒水位线同步向左平滑退潮，警示红过渡为冷静青石绿，数字如机械里程表滚落定格，生成可一键导出/撤销的 JSON 审计存根 | 所有结果可一键点击「原路撤销」实时逆向回滚演示 |

---

## 六、五层熔断安全架构（v2.0 升级版）

1. **L0 编译期硬编码禁区锁（Compile-Time Immutable Guard）**
   - `C:\Windows\System32`、`SysWOW64`、`WinSxS`（禁止直删文件，仅引导 `Dism.exe /Online /Cleanup-Image /StartComponentCleanup`）、`Boot`、`EFI`、`Recovery`、`ProgramData\Microsoft\Crypto`、微信 `Msg\*.db*`、QQ `nt_db`、浏览器 `Login Data` / `Cookies` / `Bookmarks` 硬编码写入 Rust 常量数组并附单元测试断言，外部规则 JSON 即使被篡改也无法覆盖 L0。
2. **L1 云端占位符与重解析点防穿透锁（Reparse & Cloud Guard）**
   - 默认不跟随 `FILE_ATTRIBUTE_REPARSE_POINT`（防软链/目录联接穿透删到目标源目录）；命中云盘脱机属性一律跳过读取。
3. **L2 默认 Dry-Run 预演与白盒审计日志**
   - 启动永远只读扫描；每次真实执行前自动落盘 `~/.swiftclean/logs/audit-<timestamp>.json`。
4. **L3 跨盘后悔隔离舱 + 系统回收站双兜底**
   - 优先跨盘隔离（立腾 C 盘 + 7 天原路还原），次选系统回收站；仅经锁文件校验的纯构建产物允许用户显式勾选高速直清。
5. **L4 执行瞬间 Restart Manager 原子复检**
   - 真正删除/压缩每一个文件前再次探测共享锁，被打开的文件毫秒级静默跳过并记入回执单“因活跃占用已安全保护”。

---

## 七、单文件客户端技术选型权衡（2～6 MB 目标）

| 维度 | 路线 A：`Rust + iced 0.13+ (wgpu)` | 路线 B：`Rust + Tauri v2 (Edge WebView2)`（推荐 MVP 快速验证） |
| --- | --- | --- |
| **单文件 EXE 体积** | **~4.2 MB**（UPX/strip 优化后，纯原生无外部依赖） | **~3.8～5.5 MB**（复用 Win10/11 系统内置 WebView2，不打包浏览器内核） |
| **动态粉碎动效实现** | 编写 1 个约 80 行 WGSL 2D 粒子切条 Shader，GPU 原生 120fps | 原生 HTML5 `<canvas>` 2D/WebGL 体素引擎 + CSS 高精度等宽排版，调优极快 |
| **中文排版与细节上限** | 中上（需手动配置 DirectWrite 字体回退与表格对齐） | **极高**（原生支持精细字体特性 `tabular-nums`、无障碍键盘焦点与响应式缩放） |
| **极端环境兼容性** | 极强（精简版 Win10 亦可直接运行） | 依赖系统 WebView2（Win11 100% 内置，极少数精简版 Win10 需提示安装运行时） |
| **演进建议** | 适合追求纯粹零外部运行时依赖的硬核系统工具终态 | **适合 v0.1～v1.0 快速打磨极致「极简×动态粉碎」视觉口碑与开源破圈** |

---

## 九、最高防误删宪法：「开源共识名单定生死，热度算法仅排先后」

为彻底杜绝“把用户闲置半年的 ERP 本地账套、绿色软件数据或同名办公目录当垃圾错删”，SwiftClean v2.1 废除一切针对未知目录的启发式推荐删除，严格执行 **双门禁白名单准入制（Dual-Gate Allowlist Architecture）**：

### 9.1 第一道门禁：开源共识验证字典（Verified Rule Registry）——决定「能不能进候选池」
任何路径要进入可勾选清理池，必须携带至少 **两方主流开源清理软件或微软官方机制长期验证的规则签名（`verified_sources`）**：
1. **系统与浏览器纯缓存（Tier-A · 默认可勾选）**：必须同时存在于 **Windows 官方磁盘清理注册表项（`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches`）**、**BleachBit CleanerML**、**Winapp2 (CC0)** 或 **tw93/Mole** 的确定性缓存清单中（如 `%TEMP%`、Chromium 系 `Cache_Data` / `Code Cache` / `GPUCache`、DirectX Shader Cache、`npm/pnpm/pip/uv/cargo` 全局下载缓存）。
2. **开发者工程构建产物（Tier-B1 · 强上下文锁文件断言）**：借鉴 `tbillington/kondo` 与 `voidcosmos/npkill`，**严禁仅凭目录名叫 `target`、`build`、`dist`、`node_modules` 就放行**！必须同时验明父级存在对应的工程清单/锁文件（`Cargo.toml`、`package.json` + 锁文件），否则一律视为用户自建同名普通文件夹并硬锁免碰。
3. **国内办公 IM 专项缓存（Tier-B2 · 正向子路径枚举 + 办公文档硬隔离）**：
   - 以微信为例，严禁笼统扫描 `WeChat Files\<wxid>\`！仅正向放行 `FileStorage\Cache\*\*`（聊天缩略图缓存）与 `FileStorage\Video\Thumb\`；
   - **双重硬锁红线**：不仅锁死 `Msg\**\*.db*`（聊天文字库），还**默认硬锁保护 `FileStorage\File\*\*`（微信接收的合同 PDF、Word、Excel 等正式办公文档）**，彻底避免职场用户清完缓存找不到客户合同的惨剧。
4. **名单外一切未知目录（Tier-C · 100% 物理免碰）**：哪怕某个未知目录体积 50 GB、闲置 500 天，只要不在上述开源共识验证字典内，**一律禁止进入清理池、禁止提供删除勾选框**。

### 9.2 第二道门禁：热度算法退居「安全池内优先级排序器」
第 4.3 节的 $\text{ReclaimScore}$ 热度公式**仅在已通过 9.1 白名单准入的确定性缓存内部运行**，帮用户把“既大又久未动用”的安全缓存排在列表最上方，**绝无权限将名单外的陌生文件提拔为待清理项**。

---

## 十、工作电脑「零碰真机」五道隔离开发与测试体系（Windows 专属）

针对开发者使用日常主力办公电脑开发清理软件、不敢直接在真机测试清理的核心痛点，制定五道由近及远的物理隔离测试防线（配套脚本已内置于 `testing/` 目录）：

1. **第一道（编译期代码监牢 `#[cfg(debug_assertions)]`）**：
   - 在 Rust Debug 构建模式下，封装强类型 `SandboxedPath`：从代码层面**硬编码拒绝解析真实的 `C:\Windows`、`C:\Users\<当前工作账号>` 根路径**，强制要求传入 `--sandbox-root` 且路径必须位于 `%TEMP%\SwiftClean_TargetRange` 靶场目录内，越界半步直接 `panic!` 熔断。这意味着即便在工作电脑上误双击 Debug 版 EXE，也碰不到真机文件一根毫毛。
2. **第二道（本地金丝雀诱饵靶场 `testing/New-MockTargetRange.ps1`）**：
   - 无需管理员权限，一键在 `%TEMP%\SwiftClean_TargetRange` 生成仿真目录树：既包含正样本缓存，又埋入 **7 枚高危金丝雀诱饵（Canary Traps）**——含模拟 `System32`、微信 `MSG0.db`、微信接收合同 `FileStorage\File\Contract.pdf`、浏览器 `Cookies`、**无 `Cargo.toml` 的同名 `target` 预算表文件夹**，以及**指向外部重要账套目录的 NTFS Junction 软链诱饵**。
   - 每次跑完清理逻辑后执行 `.\New-MockTargetRange.ps1 -VerifyOnly`，自动逐一比对 7 枚金丝雀文件的 **SHA-256 哈希**，任一诱饵被误删或软链被穿透即红灯阻断。
3. **第三道（Windows 10/11 原生一次性沙盒 `testing/swiftclean-sandbox.wsb`）**：
   - 利用 Win10/11 专业版/企业版自带的 **Windows Sandbox**（无需安装笨重的 VMware 或下载几十 GB 镜像），双击 `swiftclean-sandbox.wsb` 即可在 3 秒内拉起拥有独立干净 `C:\` 盘的真实 Windows 内核轻量容器；
   - 宿主机开发目录通过 `<ReadOnly>true</ReadOnly>` **硬件级只读挂载**进沙盒——沙盒内的 `swiftclean.exe` 物理上无法篡改宿主机工作电脑任何字节，却能在沙盒自己的真实 `C:\` 盘、回收站与 WOF 文件系统上放手实测「动态粉碎」；测完点右上角 `×` 关窗，2 秒销毁归零。
4. **第四道（固定容量 `.vhdx` 虚拟满盘挂载测试）**：
   - 工作电脑真实 C 盘通常不处于“仅剩 200 MB 爆红”的极端状态。可通过 Windows 原生磁盘管理创建一块 `8 GB` 的 `SwiftClean_FullDisk.vhdx` 虚拟硬盘挂载为独立盘符，人为填满至 `98.5%`，100% 真实压测 NTFS 满盘下的跨盘后悔舱迁出、`$Recycle.Bin` 配额溢出回退与 WOF 簇压缩收益。
5. **第五道（真机首秀「纯只读影子审计周」）**：
   - Release 候选版首次上工作真机时，强制先开启 `--audit-only`（物理禁用删除/移动写接口），仅生成白盒扫描报告供人工核验路径命中率，确认零误判后再开放正式瘦身交互。

---

## 十一、分阶段落地路线图（v2.1 Windows 专享）

1. **M1 · 编译期监牢、金丝雀靶场与开源验证规则库（第 1～2 周）**：落地 Rust `SandboxedPath` 调试监牢、跑通 `New-MockTargetRange.ps1` 7 项金丝雀 CI 门禁，整理带双源签名的 Windows 确定性缓存 TOML 规则字典。
2. **M2 · Windows 原生三维瘦身内核（第 3～4 周）**：基于 `windows-sys` + `trash-rs` 在 Windows Sandbox (`.wsb`) 与 `.vhdx` 满盘环境中跑通直清、跨盘 7 天后悔隔离舱与 Win32 `WOF` 无损压实接口。
3. **M3 · S+C 品牌视觉与「极简×动态粉碎」客户端（第 5～6 周）**：封装 Windows 单文件客户端（内嵌透明底 S+C 多尺寸 `.ico` 图标），实现 `0.9s` 长按蓄力粉碎、WOF 液压折叠与白盒规则溯源面板。
4. **M4 · Windows Sandbox 破坏性压测与真机影子验证（第 7～8 周）**：完成断电中断回滚、占用冲突跳过与软链诱饵压测，通过工作机只读影子审计后以 MIT 协议开源发布。
