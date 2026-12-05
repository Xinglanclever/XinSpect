# XinSpect — 產品方向與完成標準 / Product direction

[繁體中文](#zh-tw) · [简体中文](#zh-cn) · [English](#en)

<a id="zh-tw"></a>

## 繁體中文

### 本心：一個好用、可信的電腦工具箱

XinSpect 的方向是把日常維護、硬體驗機、周邊測試、監控與排錯放在同一個工具箱。一般使用者能找到要用的工具，進階使用者能繼續追到資料來源、解碼與匯出紀錄。XS 核心的強化要回到這些使用情境。

本文件記錄發展方向與驗收要求。已發佈能力與限制，以 [README](../README.md)、[發佈資產](https://github.com/Xinglanclever/XinSpect/releases)及對應版本說明為準；此處目標仍須逐項完成驗證與交付。

### 下一階段

| 方向 | 現有基礎 | 後續工作與完成要求 |
|---|---|---|
| 工具箱體驗 | 系統工具、硬體測試、內建工具與自訂 EXE／網址入口 | 依任務整理導覽、搜尋與說明；標明工具來源、權限、影響範圍及可用的復原方式 |
| XS 核心與 U10000 | 採集服務、解碼器、事實目錄與 XsRegProbe；後端整合仍有缺口 | 逐項驗證來源、解碼、正式入口、匯出與失敗狀態；保留第三方後端的來源與授權 |
| 相容性與穩定性 | 已有測試與具名缺值原因，硬體覆蓋仍有限 | 累積可重現的 Intel／AMD、桌機／工作站／伺服器與 Windows 環境矩陣；驗證權限、逾時、取消、部分結果及長時間使用 |
| 發佈與信任 | 可攜版、CLI、部署器與雜湊校驗；XsRegProbe 尚未取得微軟簽章 | 推進正式程式碼簽章（含 EV）與驅動簽章流程，逐資產公開驗證結果；兩者分別驗收 |
| 社群與擴充 | 硬體回報、Issue、PR、自訂工具入口與 CLI／唯讀橋接基礎 | 改善貢獻文件、fixture 與相容性回報；擴充介面以版本化契約逐步穩定 |

### 怎樣才算完成

**U10000 是 10,000 筆候選條目的目錄**，其中包含欄位、枚舉、解碼與診斷項，不能換算成 10,000 個已完成的獨立功能。目錄、實作、生產接線、測試、實機驗證與發佈分開記錄；只寫好解碼器或通過合成測試，仍不能代表實機支援。

一項能力至少要交代：

1. 解決什麼問題，以及輸入、單位、範圍與規格來源。
2. 真正採集資料的路徑與資料狀態；讀不到時保留原因，不以 0 或典型值填補。
3. 實際可到達的 GUI／CLI 入口，以及適用時的報告或匯出。
4. 有效輸入、邊界、權限、逾時與部分失敗的驗證證據。
5. 已驗證的平台、尚缺的實機證據與對應版本。

「完全體」代表這條使用與驗證流程更完整，也包含日常工具的易用性、效能與維護品質。鍵數、測試數、憑證或畫面數，各自只能說明自己的範圍。

### 擴充與社群

- 保留內建工具與自訂 EXE／網址入口；穩定外掛 SDK 仍是後續方向。
- Agent 維持獨立應用方向；XinSpect 透過版本化 CLI／唯讀橋接提供資料，桌面工具箱保有自己的用途與邊界。
- 預設本機處理、網路逐項選擇、進階負載與硬體寫入逐項控管。擴充仍須保留來源、授權與安全邊界。
- 歡迎硬體相容性紀錄、遮蔽敏感值的 fixture、工具箱操作回饋、文件與翻譯；先從 [CONTRIBUTING.md](../CONTRIBUTING.md) 選一個可驗收的小範圍。

相關依據：[功能與資料源](FEATURE-REFERENCE.md)、[工程憲法](ENGINEERING-CONSTITUTION.md)、[安全性政策](../SECURITY.md)。

<a id="zh-cn"></a>

## 简体中文

### 本心：一个好用、可信的电脑工具箱

XinSpect 的方向是把日常维护、硬件验机、周边测试、监控与排错放在同一个工具箱。普通用户能找到要用的工具，进阶用户能继续追到数据来源、解码与导出记录。XS 核心的强化要回到这些使用场景。

本文件记录发展方向与验收要求。已发布能力与限制，以 [README](../README.zh-CN.md)、[发布资产](https://github.com/Xinglanclever/XinSpect/releases)及对应版本说明为准；此处目标仍须逐项完成验证与交付。

### 下一阶段

| 方向 | 现有基础 | 后续工作与完成要求 |
|---|---|---|
| 工具箱体验 | 系统工具、硬件测试、内置工具与自定义 EXE／网址入口 | 按任务整理导航、搜索与说明；标明工具来源、权限、影响范围及可用的恢复方式 |
| XS 核心与 U10000 | 采集服务、解码器、事实目录与 XsRegProbe；后端整合仍有缺口 | 逐项验证来源、解码、正式入口、导出与失败状态；保留第三方后端的来源与授权 |
| 兼容性与稳定性 | 已有测试与明确的缺值原因，硬件覆盖仍有限 | 积累可重现的 Intel／AMD、台式机／工作站／服务器与 Windows 环境矩阵；验证权限、超时、取消、部分结果及长时间使用 |
| 发布与信任 | 便携版、CLI、部署器与哈希校验；XsRegProbe 尚未取得微软签名 | 推进正式代码签名（含 EV）与驱动签名流程，逐资产公开验证结果；两者分别验收 |
| 社区与扩展 | 硬件反馈、Issue、PR、自定义工具入口与 CLI／只读桥接基础 | 改善贡献文档、fixture 与兼容性反馈；扩展接口以版本化契约逐步稳定 |

### 怎样才算完成

**U10000 是 10,000 条候选条目的目录**，其中包含字段、枚举、解码与诊断项，不能换算成 10,000 个已完成的独立功能。目录、实现、生产接线、测试、实机验证与发布分别记录；只写好解码器或通过合成测试，仍不能代表实机支持。

一项能力至少要交代：

1. 解决什么问题，以及输入、单位、范围与规范来源。
2. 真正采集数据的路径与数据状态；读不到时保留原因，不以 0 或典型值填补。
3. 实际可到达的 GUI／CLI 入口，以及适用时的报告或导出。
4. 有效输入、边界、权限、超时与部分失败的验证证据。
5. 已验证的平台、尚缺的实机证据与对应版本。

「完全体」代表这条使用与验证流程更完整，也包含日常工具的易用性、性能与维护质量。键数、测试数、证书或画面数，各自只能说明自己的范围。

### 扩展与社区

- 保留内置工具与自定义 EXE／网址入口；稳定插件 SDK 仍是后续方向。
- Agent 维持独立应用方向；XinSpect 通过版本化 CLI／只读桥接提供数据，桌面工具箱保有自己的用途与边界。
- 默认本机处理、网络逐项选择、进阶负载与硬件写入逐项管控。扩展仍须保留来源、授权与安全边界。
- 欢迎硬件兼容性记录、遮蔽敏感值的 fixture、工具箱操作反馈、文档与翻译；先从 [CONTRIBUTING.md](../CONTRIBUTING.md) 选择一个可验收的小范围。

相关依据：[功能与数据源](FEATURE-REFERENCE.md)、[工程宪法](ENGINEERING-CONSTITUTION.md)、[安全政策](../SECURITY.md)。

<a id="en"></a>

## English

### Purpose: a useful, trustworthy PC toolbox

XinSpect brings everyday maintenance, hardware inspection, peripheral tests, monitoring and troubleshooting into one toolbox. Everyday tasks should be easy to find; deeper investigation should lead to original data sources, decoding and exportable records. Work on the XS core must serve these uses.

This document sets direction and acceptance criteria. For released capabilities and limits, use the [README](../README.en.md), [release assets](https://github.com/Xinglanclever/XinSpect/releases) and the notes for that version. The goals below still require validation and delivery.

### Next stage

| Area | Existing foundation | Further work and acceptance requirements |
|---|---|---|
| Toolbox experience | System tools, hardware tests, built-in tools and custom EXE/URL entries | Organise navigation, search and guidance around tasks; show each tool's origin, privileges, effects and available recovery steps |
| XS core and U10000 | Acquisition services, decoders, fact catalogues and XsRegProbe; backend integration has gaps | Validate sources, decoding, production entry points, export and failure states item by item; retain third-party provenance and licences |
| Compatibility and stability | Existing tests and explicit reasons for missing data; hardware coverage remains limited | Build a reproducible Intel/AMD, desktop/workstation/server and Windows validation matrix; cover privileges, timeouts, cancellation, partial results and sustained use |
| Distribution and trust | Portable builds, CLI, deployer and hash checks; XsRegProbe lacks Microsoft signing | Develop formal code-signing, including EV, and driver-signing workflows, each with separate acceptance and published checks for individual assets |
| Community and extension | Hardware reports, Issues, PRs, custom tool entries and CLI/read-only bridge foundations | Improve contribution guides, fixtures and compatibility reports; stabilise extension interfaces through versioned contracts |

### What counts as complete

**U10000 is a catalogue of 10,000 candidate entries**, including fields, enumerations, decoders and diagnostic items. It is not a count of completed independent features. Catalogue entries, implementation, production wiring, tests, hardware validation and releases are tracked separately. A decoder or a passing synthetic test alone does not establish hardware support.

Each capability must account for:

1. The problem it solves, its inputs, units, scope and specification sources.
2. The actual acquisition path and data states, with reasons for missing data rather than zeroes or typical values.
3. Reachable GUI/CLI entry points and, where applicable, reports or exports.
4. Evidence covering valid inputs, boundaries, privileges, timeouts and partial failures.
5. Validated platforms, remaining hardware evidence and the corresponding version.

A more complete XinSpect must also improve everyday usability, performance and maintainability. Key counts, test counts, certificates and page counts each describe only their own scope.

### Extension and community

- Keep built-in tools and custom EXE/URL entries. A stable plugin SDK remains a future direction.
- Keep the Agent as a separate application direction. XinSpect supplies data through versioned CLI/read-only bridge contracts while the desktop toolbox retains its own purpose and boundaries.
- Keep local processing by default, opt-in network features, and explicit controls for advanced load tests and hardware writes. Extensions must retain provenance, licences and safety boundaries.
- Help with reproducible hardware reports, redacted fixtures, toolbox usability, documentation or translation. Choose a small contribution with clear acceptance criteria using [CONTRIBUTING.md](../CONTRIBUTING.md). Its detailed engineering workflow is currently in Traditional Chinese; the [English README](../README.en.md#building-from-source) provides build commands.

References: [features and data sources](FEATURE-REFERENCE.md), [engineering constitution](ENGINEERING-CONSTITUTION.md), [security policy](../SECURITY.md).
