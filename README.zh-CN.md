[繁體中文](README.md) · 简体中文 · [English](README.en.md)

[![官方网站](https://img.shields.io/badge/%F0%9F%8C%90_%E5%AE%98%E6%96%B9%E7%BD%91%E7%AB%99-xinspect.de5.net-4C8DFF?style=for-the-badge&logo=cloudflare&logoColor=white)](https://xinspect.de5.net)

> 官方网站只呈现说明（产品总览、事实目录、版本沿革、下载），**不会扫描你的电脑**，也不需要安装。

# 曦览 XinSpect

**免费开源的 Windows 电脑工具箱：日常维护、硬件验机、实时监控与深入诊断。**

让常用工具好找，让每一个读值有据可查。

**更深、更准、更稳——更诚实。**

*Altius, accuratius, stabilius—veracius.*

[下载](#下载) · [从任务开始](#从你要做的事开始) · [发展方向](#走向更完整的工具箱) · [参与开发](CONTRIBUTING.md)

![版本](https://img.shields.io/badge/version-3.36-4C8DFF)
![平台](https://img.shields.io/badge/platform-Windows%20x64-0A7EA4)
![框架](https://img.shields.io/badge/.NET-10.0--windows%20(WPF)-512BD4)
![测试](https://img.shields.io/badge/tests-12094%20passed-3FB950)
![突变分数](https://img.shields.io/badge/Stryker-82%25-8B5CF6)
> Stryker 82% 仅覆盖 `XinSpect.Decoders` 纯解码器类库，不代表整个 GUI、CLI 或内核访问层。
![授权](https://img.shields.io/badge/license-AGPL--3.0--or--later-blue)
![商业授权](https://img.shields.io/badge/license-%E5%95%86%E4%B8%9A%E6%8E%88%E6%9D%83%E5%8F%AF%E8%B0%88-8B5CF6)

从 DNS、Hosts、启动项与清理，到键盘／鼠标／屏幕测试、传感器、压力测试与固件检查，按你要解决的问题选工具。内置工具、可自定义的 EXE／网址入口，以及可导出的诊断数据，都服务同一件事：把电脑看清楚、用顺手。

单一运行档、免安装。底层读取**默认只读**；进阶诊断与 CPU／DRAM 压力测试**默认关闭**；硬件写入另有第二级开关并需逐项确认。**不收集、不上传任何用户数据。**

> 测试徽章对应下方已记录的完整回归基线；开发中的分支与硬件兼容性须另外验证。

## 目录

- [这是什么](#这是什么)
- [从你要做的事开始](#从你要做的事开始)
- [画面](#画面)
- [主要功能](#主要功能)
- [走向更完整的工具箱](#走向更完整的工具箱)
- [三源对账与六态](#三源对账与六态)
- [下载](#下载)
- [快速开始](#快速开始)
- [xsc 终端机](#xsc-终端机)
- [安全边界与数据主权](#安全边界与数据主权)
- [可复算的事实表](#可复算的事实表)
- [诚实边界](#诚实边界)
- [从源码构建](#从源码构建)
- [文档导航](#文档导航)
- [参与与回馈](#参与与回馈)
- [授权](#授权)

## 这是什么

曦览把日常系统工具、硬件查看与深入诊断放在同一个入口。普通用户可以先处理网络、启动项与周边测试；需要追查问题时，再深入传感器、固件、原始来源与报告。

曦览的立场很简单：**一台电脑的每一性质，都应该分成三份陈述来看**——硬件自己说的（寄存器、SPD、SMART）、固件说的（SMBIOS、ACPI、SPI 防写状态）、操作系统说的（WMI、PnP、ETW）。三者一致时你得到一个可信的数字；三者不一致时，工具的工作是**把矛盾指出来**，而不是挑一个顺眼的盖掉。

- **适合**：日常维护与网络工具、验机与周边测试、传感器监控、蓝屏与性能排查，以及需要保留来源与记录的深入检查。
- **不适合**：想要「跑分排名」、想要「一键超频到最高」、想要一句「这台值不值得买」。本工具不给采购建议，也不跨机型排名。

## 从你要做的事开始

| 你想做什么 | 可用工具与入口 |
|---|---|
| 处理日常系统问题 | DNS、Hosts、启动项、右键菜单、垃圾清理、电源设置 |
| 检查新机、二手机或升级结果 | 处理器、内存三来源、主板、显卡、SMART／NVMe |
| 测试周边与稳定性 | 键盘／鼠标／屏幕测试；需要负载时再开启对应压力测试 |
| 追查卡顿、温度与蓝屏 | 传感器、历史回放、帧时间、DPC 延迟、蓝屏分析 |
| 留下记录或交给脚本处理 | 报告与事实导出、[xsc 终端机](#xsc-终端机)、离线百科 |

普通功能先以普通权限使用；需要提权、负载或写入的操作，依功能说明与安全开关逐项启用。

## 画面

| 处理器 | 深测中心 |
|---|---|
| ![处理器页](docs/screenshots/cpu.png) | ![深测中心](docs/screenshots/deepbench.png) |
| 规格与即时状态并列，读值附出处 | 38 项可执行项全量登记，不做的项目也列出来 |

| 固件安全 | 防护 |
|---|---|
| ![固件安全](docs/screenshots/firmware-security.png) | ![防护](docs/screenshots/bluesquadron.png) |
| 读到就给裁决，缺权限就诚实标示原因 | 防护页与独立桥接入口（尚未完工） |

> 上列画面截取自 **v2.5.0**；v3.28 的页面数量、版式与信息密度均已变动，实际以程序为准。

## 主要功能

63 个可到达导航页面，依用途分六组：

| 分组 | 内容 |
|---|---|
| **验机与对账** | 总览、处理器（含脚座位脚图）、NPU 检测、内存（SPD 直读／SMBIOS-WMI／CPU-Z 三来源并列）、主板、显卡、存储设备（SMART／NVMe）、网络、传感器、事实地图 |
| **监控与量测** | 即时传感器、历史回放、传感器仪表板、帧时间（ETW）、DPC 延迟、网络速度、功耗（RAPL 能量计验证）、健康 |
| **效能与压力** | 效能天花板、算力图、绘图管线测试、GPU 渲染测试、深测中心（44 项 Run Session）、CPU／DRAM／GPU 压力测试、磁盘扫描、硬件测试（键盘／鼠标／屏幕）、瓶颈诊断 |
| **固件与安全** | 固件安全（芯片组安全寄存器、ACPI 错误表、SPI BIOS 防写）、驱动分析、系统分析、BlueSquadron 防护入口（未完工；保留桥接接口） |
| **系统工具** | DNS、Hosts、右键菜单、启动修复、启动项、垃圾清理、内存清理、休眠／显示链接／NVMe 电源、端口、蓝屏分析、系统迁移、超频（CPU／GPU）、风扇、监控规划（工具箱窗口；日／韩标注未完工） |
| **证据与治理** | 证据实验室、合规报告、Merkle 证据、审计日志哈希链、企业离线基准、来源与授权页 |

另有 **AI 评价**（自备 API 密钥）与**内置浏览器**（只开 http／https，边界见下节）。

## 走向更完整的工具箱

下一阶段会同时推进**工具箱的易用性**与**XS 核心的深度、稳定性和兼容性**：常用工具更容易找到，深入检查仍保留来源、失败原因与安全边界。

- **工具箱体验**：整理任务入口、搜索与说明，让内置工具和外部工具的来源、用途与操作后果更清楚。
- **U10000 与 XS 核心**：逐项补齐采集、解码、GUI／CLI 接线、导出与验证；10,000 是候选目录规模，不能当成已完成的独立功能数。
- **兼容性、发布与社区**：积累实机矩阵、改善分发与签名流程，让硬件反馈、文档与测试都能成为可合并的贡献。

这些是发展方向，**不代表目前已完成 U10000、EV 代码签名或微软驱动签名**。范围、完成标准与参与方式见[产品方向与完成标准](docs/PRODUCT-DIRECTION.md#zh-cn)。

## 三源对账与六态

每一页的数据都标出**它从哪里来**。同一个字段有两条以上来源时，曦览会并列列出，不一致就用红字标示「硬件说 X／操作系统说 Y」。

读不到的时候，它不是填 0、也不是填一条看起来很正常的假值，而是给出**原因**：缺权限、硬件不支持、驱动未载入、固件未实现、超时、被安全设置挡下。这就是所谓的六态：**「读不到」与「值是零」在画面上必须长得不一样**，否则一份看起来完整的报告就是一份骗人的报告。

未提权不是坏掉——那些页面会整片显示「—」与原因，这正是六态降级设计存在的理由。

## 下载

| 文件 | 大小 | 说明 |
|---|---|---|
| [XinSpect.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpect.exe) | 28,186,777 bytes | 主程序；不内嵌蓝色中队。防护页标注未完工并保留桥接接口；关于页面提供 CLI 下载入口 |
| [XinSpectConsole.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectConsole.exe) | 94,922,012 bytes | XinSpect CLI+TUI（TUI 测试版）。可独立运行；自带 .NET 10 运行时故体积较大 |
| [BlueSquadronBridge.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/BlueSquadronBridge.exe) | 6,531,620 bytes | 独立桥接资产；蓝色中队功能尚未完工，不会内嵌于 Desktop |
| [XinSpect-full.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpect-full.exe) | 200,953,024 bytes | 主程序・带环境版：.NET 10 Desktop Runtime 一并打包，免装运行时（功能与 XinSpect.exe 相同） |
| [XinSpectConsole-nort.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectConsole-nort.exe) | 56,510,470 bytes | 曦览终端机・Windows 11／Server 2025・不带环境：需已装 .NET 10 Desktop Runtime |
| [XinSpectConsole-legacy-nort.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectConsole-legacy-nort.exe) | 56,506,462 bytes | 曦览终端机・Windows 10／2016/2019/2022・不带环境：纯文本界面，需已装 .NET 10 Desktop Runtime |
| [XinSpectDeploy.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectDeploy.exe) | 65,536 bytes | 部署器：A＝Desktop、B＝CLI+TUI、AC／BC＝产品加百科、C＝只下载百科；产品可选 GitHub／Drive／加速节点，百科固定从 GitHub Release 下载并校验 |
| [中文部署器 · XinSpectDeploy-zh-TC.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectDeploy-zh-TC.exe) | 65,536 bytes | 独立执行文件：默认繁体中文，按 K 切换简体中文 |
| [XinSpect-Encyclopedia.html](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpect-Encyclopedia.html) | 2,079,540 bytes | Desktop 用户点击「百科」后自动下载、校验并缓存；CLI 百科仍自包含 |
| [XsRegProbe.sys](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XsRegProbe.sys) | 24,064 bytes | XsRegProbe 内核探测驱动（白名单只读 MSR／MMIO；内部检视不构成第三方认证）。未微软签名：主程序以提权会话安装到 `ProgramData\XinSpect\Driver\` 并建服务；手动加载需测试签名环境（testsigning） |
| [XinSpectConsole-legacy.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectConsole-legacy.exe) | 94,918,004 bytes | 曦览终端机（CLI）**纯文本兼容版**：给 Windows 10／Windows Server 2016、2019、2022 的传统主控台——无色彩、无框线定位，其余功能（facts／book／help）相同 |

> 本表字节数为本版（v3.36）实际发布的文件大小；下载后可用 `SHA256SUMS.txt` 校验。

v3.33 提供英文 `XinSpectDeploy.exe` 和默认繁体中文的 `XinSpect部署器.exe`。两个发布文件均为 62,976 bytes，部署器大小上限为 128 KB（131,072 bytes）。

**需求**：Windows 10 1903 以上／Windows 11、x64。不带环境的版本需先安装 .NET 10 Desktop Runtime；`XinSpect-full.exe` 与 `XinSpectConsole.exe` 已自带运行时。

**安装器**（`XinSpectDeploy.exe`）接受 **A**（Desktop，另下载独立桥接文件）、**B**（CLI）、**AC**（Desktop＋百科）、**BC**（CLI＋百科）及 **C**（只下载百科）。百科是独立 HTML 资产，固定从 GitHub Release 下载并以 `SHA256SUMS.txt` 校验，不跟随产品镜像选择；CLI 仍自包含百科。执行档下载则检查 PE 标头与大小门槛；第三方加速节点只验 PE 标头，不能验发布者签名。

## 快速开始

1. **下载** `XinSpect.exe`（或运行 `XinSpectDeploy.exe` 一键安装）。想先看它会做什么，可开[官方网站](https://xinspect.de5.net)。
2. **直接运行**。默认以一般权限启动（asInvoker，最小特权）：验机、对账、导出报告都能用。
3. **要看完整功能**（传感器、MSR 直读、超频、固件安全深层项）时，才「以系统管理员身分运行」——不提权只是那些页面显示「—」与原因，不是坏掉。
4. 进阶诊断与压力测试在**安全页**才打得开；硬件写入是第二级开关，且每一次写入都要逐项确认。

卸载：主程序是单一运行档，删掉即可；若曾安装 XsRegProbe 服务，于安全页或 `xsc --repair-ring0` 清理。

## xsc 终端机

**XinSpect CLI+TUI**：TUI 仍处于测试阶段，不保证功能完整或操作完善；可用 F2 或 `cli` 返回命令行。

`XinSpectConsole.exe`（`xsc`）是同一个产品对终端与脚本的入口：**53 个已编入指令目录的命令**，与 GUI 共用同一套只读服务——不新增写入、不常驻、不联网。

```text
xsc                          # 进入 REPL（↑↓ 历史、Tab 补全、Ctrl+C 停）
xsc help                     # 指令总表
xsc facts                    # 采集全机事实
xsc page cpu                 # 单页事实
xsc domain storage           # 依事实域查询
xsc fact cpu.model           # 单一事实
xsc msr 0x19C                # 直读 MSR（需提权）
xsc pci scan                 # PCI 扫描
xsc health                   # 健康摘要
xsc compliance               # 合规证据导出
xsc merkle                   # Merkle 证据
xsc book                     # 离线百科（CLI 自包含）
xsc --lang zh-T             # 界面语言（繁體中文）
```

- `xsc top` 是即时刷新视图，**Ctrl+C 停止**；管道模式下会拒绝启动，不让脚本挂死。
- `xsc --repair-ring0` 是**明示**的修复动作（删除死指针的 WinRing0 服务）——系统写入不藏在别的旗标底下；只读健检另有 `DiagnoseRing0Service`。
- `xsc --verify-audit [日志路径]` 逐笔重算审计日志的哈希链：退出码 0＝链完整、2＝链断或文件损毁、1＝致命。

## 安全边界与数据主权

- **默认采用安全读取政策**。读取通路可能包含受限的地址选择或控制事务，仍须处理副作用、所有权及超时；未核安全条件的通路拒绝执行。进阶诊断与 CPU／DRAM 压力测试默认关闭；硬件状态变更需第二级开关＋逐项确认。
- **没有任何遥测**。不收集、不上传用户数据，没有账号、没有云端同步；所有即时数据只留在这台机器。
- **需要联网的功能全部逐项 opt-in**，共五条路径；其余一律本机完成。
- **API 密钥以 Windows DPAPI 加密后才写进 settings.json**，解不开就是「没有密钥＋原因」，设置页显示磁盘上实际的存放方式。
- **内置浏览器只开 http／https**：`file://`、`javascript:`、`data:`、`about:` 等一律挡下，左下角说明被挡的是什么。
- **浏览器下载落在 `%USERPROFILE%\XinSpect\Downloads`**，不落系统下载文件夹。
- **暂时性失败重试**（429／502／503／504／408，最多重试 10 次、依端点的 `Retry-After`），且只在还没吐出任何字之前重试。
- **开发者工具默认关闭**，只在明确设置 `XINSPECT_BROWSER_DEVTOOLS=1` 后才开启。
- **提权是可选的**：主程序以最小特权启动，只有需要内核通路的页面才要求管理员。

## 可复算的事实表

下表每一个数字都能在干净 checkout 上当场数出来。**数法是内容的一部分**：换一种数法得到别的数字是正常的，但数法必须写出来。

| 项目 | 数量 | 数法（在仓库根运行） |
|---|---:|---|
| 事实键目录 | 1,225 键／162 个前缀 | `Services/FactKeyCatalog.cs` 的 `Keys` 成员数，取第一段前缀去重 |
| 动态键家族 | 72 个 | `Services/FactKeyDynamicCatalog.cs` 的 `Families` 成员数 |
| 可到达导航页面 | 63 | `Nav/PageRegistry.cs` 的 `Key =` 条目数 |
| XAML 文件（含对话框与控件） | 87 | `ls Views/*.xaml` |
| 说明条目 | 287 | `Nav/HelpCatalog.cs` 的 `Entries` 成员数 |
| 服务文件 | 739 | `find Services -name '*.cs' \| wc -l` |
| 全局 C# 文件 | 1,942 | 遍历 `*.cs`，排除构建、发布、工作与依赖目录 |
| 最近一次完整测试 | 12,094 | R432–441 开发树完整回归（2026-12-02）实跑结果 |
| 项目测试基线 | 12,094（`TestSuiteBaseline.ProjectTests`） | `Tests/TestSuiteBaseline.cs` |
| 运行期测试案例 | 12,094（`TestSuiteBaseline.ProjectTests`） | R432–441 开发树完整回归（2026-12-02）；方法数另列 |
| 测试文件与方法 | 899 个顶层测试文件；8,473 个 Fact＋1,454 个 Theory＝9,927 个方法 | 源码目录与编译后测试组件的 public instance DeclaredOnly 计数；不换算成运行期案例 |
| CLI Execute case 标签 | 54 | `grep -c 'case "' XinSpectCli/Program.cs` |
| 版本记录 | 141 | `Nav/ChangelogCatalog.cs` 的 `Entries` 成员数 |

源码快照（2026-12-05，提交 `23e9dfe1`）：739 个服务文件、1,942 个 C# 文件、899 个顶层测试文件；编译后测试组件共有 8,473 个 public instance Fact 方法及 1,454 个 Theory 方法，共 9,927 个（`DeclaredOnly` 口径，Fact 含 FsCheck Property）。这是源码与方法盘点，不换算为运行期案例或 ULTIMATE-10000 完成率；12,094 仍是 R432–441 开发树最近一次完整回归实跑案例数。

**这张表不能证明什么。** 1,225 是硬件、操作系统、安全、诊断、来源与治理等项目的整体目录数，不是 1,225 项硬件读值。

## 诚实边界

1. **核心后端边界**：共用 `IKernelBackend` 选路只完成部分接线，不能宣称所有核心读取都已可互换切换。**PawnIO Native 尚未绑定**；WMI 是独立的 Windows 回报来源，不是核心后端；WinRing0 与 XsRegProbe 的既有调用尚未全面纳入共用选路。**BlueSquadron** 的 C 核心驱动未封装、未签名、未执行验证，**不列为生产核心路径**。
2. **没有微软签名**（EV 证书＋WHQL 是钱与流程）。因此「从 GitHub Release 直连下载」是使用者的必要纪律；`SHA256SUMS.txt` 只能防传输损毁。
3. **审查不是第三方认证**。v3.17 的 116 条与 v3.18 的 111 条是作者与 AI 代理辅助的内部检视，含审查者自己的误报；见 [docs/審查報告-v3.17.md](docs/審查報告-v3.17.md)。
4. **硬件长尾**：特殊芯片组、OEM 定制 BIOS、虚拟机与老平台会落回六态的「读不到＋原因」。
5. **判断留给人**：本工具不回答性能排名、推荐配置、购买建议，也不跨机型比大小。
6. **文档税**：代码、键目录、说明条目、百科、README 是五重表示；守门测试钉住一致性，而守门也会红灯失守。
7. **bus factor**：项目由单人＋AI 代理维护，质量依赖守门人本人。

## 从源码构建

需要 .NET 10 SDK（本项目以 `net10.0-windows` 编译，WPF＋WinForms 系统托盘），文档工具另需 Python 3。

```bash
git clone https://github.com/Xinglanclever/XinSpect.git
cd XinSpect

dotnet build XinSpect.csproj -c Release
dotnet build XinSpectCli/XinSpectCli.csproj -c Release
dotnet test Tests/XinSpect.Tests.csproj          # 最近一次完整回归：12,094 项通过（R432–441 开发树）

python Tools/gen-docs-html.py                    # 生成 百科.html／手册.html
python Tools/gen-readme-domains.py --check       # 守门：百科逐域展开与键目录一致
```

送 PR 前请先读 [CONTRIBUTING.md](CONTRIBUTING.md)；安全问题请依 [SECURITY.md](SECURITY.md) 回报。

## 文档导航

| 文件 | 内容 |
|---|---|
| [官方网站](https://xinspect.de5.net) | 产品总览、事实目录、功能与数据源、版本沿革、下载（双语） |
| [百科.html](百科.html) · [手册.html](手冊.html) | 自足 HTML，含目录与锚点，离线可读；Desktop 用户点击「百科」后下载、校验并缓存，CLI 仍内嵌百科 |
| [docs/百科-v3.17.md](docs/百科-v3.17.md) | 百科叙述主体：逐页解剖、逐键出处、门槛速查 |
| [docs/FEATURE-REFERENCE.md](docs/FEATURE-REFERENCE.md) | 功能与数据源对照 |
| [产品方向与完成标准](docs/PRODUCT-DIRECTION.md#zh-cn) | 工具箱、XS 核心、U10000、兼容性与社区的后续方向 |
| [WHITEPAPER.zh-CN.md](WHITEPAPER.zh-CN.md) | 设计白皮书（简体中文） |
| [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) | 第三方组件授权与来源 |

## 参与与回馈

- 送 PR／回报问题前先读 [CONTRIBUTING.md](CONTRIBUTING.md)；行为准则见 [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)。
- 安全问题请依 [SECURITY.md](SECURITY.md) 私下回报，不要在 issue 里贴未修补的细节。
- 使用问题与已知限制见 [SUPPORT.md](SUPPORT.md)。

## 授权

双授权，两条路二选一、功能相同：

- **AGPL-3.0-or-later**：免费、可商业使用，但散布修改版或以网络服务提供时须以相同授权开源。
- **商业授权**（见 [COMMERCIAL-LICENSE.md](COMMERCIAL-LICENSE.md)）：付费，供闭源整合、随机出货或组织政策禁用 copyleft 的情况，不触发源码公开义务。

第三方组件（Intel XTU SDK／LibreHardwareMonitor／TraceEvent／NAudio／WebView2 等）维持各自授权。

## 版本沿革

- **v3.36 ULTIMA XXXVI**（2026-11-30）：终端权限状态、完整风扇盘点与新版操作手册
- **v3.35 ULTIMA XXXV**（2026-11-29）：三语 CLI／TUI 融合、键盘导航与徽章可读性修正
- **v3.34 ULTIMA XXXIV**（2026-11-28）：硬件工具整合与多语言界面修复
- **v3.33 ULTIMA XXXIII**（2026-11-22）：吉米国、实时监控与双语部署器
- **v3.32 ULTIMA XXXII**（2026-11-21）：百科下载、部署器选项与桌面功能更新
- **v3.31 特别版：CLI 記憶體來源與 PCIe ECAM 邊界硬化**（2026-11-18）：WMI 设置速率保留来源状态；修复 bus 255 回绕、短读和畸形 AER 解码。
- **v3.30 Veritas**（2026-11-16）：来源更清楚，测量更可靠
- **v3.29 Precise**（2026-11-16）：时序更精确，硬件扫描更可靠
- **v3.28 自定义工具箱与只读 Agent 桥接**（2026-11-14）：保留内置工具，新增自定义 EXE／网址及 protocol v1 只读桥接。
- **v3.27 内存 WMI 即时回退与 SPD 超时修正**（2026-11-12）：内存 WMI 即时回退与 SPD 超时修正。
- **v3.26 DIMM SPD 侦测与诊断修正**（2026-11-12）：iMC 改用 Windows PnP 定位；补上 DDR5 0x51–0x57 hub 侦测及三来源与耗时诊断。
- **v3.25 双级安全模式与平台靶向深测**（2026-11-11）：两级开关默认关闭；桌面与 CLI 共用安全设置及平台靶向 Deep Bench。
- **v3.24 监控效能修正**（2026-11-10）：降低即时监控开销与修正流量基准；SPD JEDEC 基准不再被当成目前运行时序。
- **v3.23 硬件判读修正**（2026-11-10）：硬件解码与证据准确度修正。
- **v3.22 企业离线基准**（2026-11-10）：企业离线基准与硬件来源契约。
- **v3.21 深审第二批修正版**（2026-11-09）：第三轮扫掠 15 补丁落地＋审计清单收口＋xsc 输入区单线。
- **v3.20 修复构建＋全库深审**（2026-11-08）：三处构建复通、CLI／桌面／服务层 30+ 修正。
- **v3.18 审计落实版**（2026-11-07）：116 条修正＋功耗诚实闸门＋按需提权。
- **v3.17 终端机定稿**（2026-11-05）：Claude Code 式界面、永不崩 REPL、百科嵌入。

完整 137 笔沿革见 [docs/百科-v3.17.md](docs/百科-v3.17.md) 第 11 部。

## 赞助

若你愿意支持个人维护，可请作者喝杯咖啡；每笔赞助请至少等值 **1.5 USD**。这只是自愿赞助渠道，不附带支持或回复承诺。请先核对币种与网络；链上转账通常无法撤回。

| 币种 | 网络 | 地址 |
|---|---|---|
| USDT | Tron (TRC20) | `TQPk1DfaHBCKNt8W5UUJDH3XkwAArmmNqH` |
| USDT | Solana | `34o5GGmamdV8k9vYYaaRABZpSNXpphbSXdhBsASN8XN4` |
| USDT | BNB Smart Chain (BEP20) | `0x8811d8EF822cC9cf546fe24C565b861291e1B704` |
| USDC | Ethereum (ERC20) | `0x8811d8EF822cC9cf546fe24C565b861291e1B704` |
| USDC | Solana | `34o5GGmamdV8k9vYYaaRABZpSNXpphbSXdhBsASN8XN4` |
| ETH | Ethereum | `0x8811d8EF822cC9cf546fe24C565b861291e1B704` |
| BTC | Bitcoin | `1PsY7aUbmHEVdM4g5EVQLncMFDEFnak3qF` |

---

**本文档对应 XinSpect v3.36 特别版（2026-11-30）**，与 [docs/百科-v3.17.md](docs/百科-v3.17.md) 的叙述主体同步；三份 README 的差异只在语言，数字与安全边界由守门测试钉成同一组。
