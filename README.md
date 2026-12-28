# PocketDesk · 口袋桌面

中文 | [English](README.en.md)

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Version](https://img.shields.io/badge/version-1.0.3-2ea44f.svg)](CHANGELOG.md)

轻量的 Windows 桌面图标分区工具（desktop icon organizer / fence）：在桌面上拖一个框，就得到一块半透明分区；把桌面图标拖进去，分区替你收着，拖动、排序、翻页与图标位置都会记下来。

单文件 exe，不需要安装、不常驻托盘、不写系统文件；任务管理器里约 3 MB 内存，MIT 开源。适合想把桌面图标整理干净，又不想为一套整理软件装驱动或开账号的人。

![实机演示：在壁纸桌面上用 PocketDesk 整理半透明分区里的图标](docs/demo/pocketdesk-demo.gif)

8 秒实机动图（Windows，2560×1600，150% 缩放）：在半透明分区里拖拽图标、调整顺序与翻页。

### 控制中心截图
分区列表、背景透明度、图标透明度、吸附对齐、开机自启与自动分类规则都在这里设置。

<img src="docs/demo/control-center.png" width="380" alt="PocketDesk 口袋桌面控制中心实机截图">

- **下载**：见 [Releases](https://github.com/Mayse27/PocketDesk/releases/latest)（`PocketDesk-v1.0.3.zip`，解压后用）
- **当前版本**：`1.0.3`（见 [VERSION](VERSION) 与 [CHANGELOG.md](CHANGELOG.md)）
- **许可**：[MIT](LICENSE)

> 运行时：Windows + .NET Framework 4.x（系统自带，无需另外安装）。本项目是一个纯 C# WinForms 程序，使用系统自带的 `csc.exe` 编译。
> 提示：请把 exe 放在普通可写目录运行。程序会在 exe 同级创建 `PocketDesk Data\` 保存分区配置和收纳的文件。

## 资源占用

以下为 Windows 实机空闲状态实测（5 个分区 + 控制中心，.NET Framework 4.x，2560×1600 / 150% 缩放），不同机器和分区数量会有浮动：

| 项目 | 大小 |
| --- | --- |
| 程序本体 `PocketDesk.exe` | 221 KB（226,304 字节） |
| 配置文件 `state.xml` + `state.xml.bak` | 约 14 KB（各 6,955 字节） |
| 发布包 `PocketDesk-v1.0.3.zip` | 约 312 KB |
| 解压后全部 28 个文件 | 665,356 字节（约 650 KB） |
| 运行内存（任务管理器「内存」列，专用工作集） | 约 3 MB；总工作集约 46–49 MB（含共享的 .NET 运行时与系统 DLL） |
| CPU | 空闲 0%，启动 40 分钟累计 0.69 秒（事件驱动，无常驻轮询） |

发行包只含运行和二次构建需要的东西：exe 221 KB、19 个 C# 源文件 334 KB、图标与文档等 95 KB。上方演示动图（2.07 MB）和控制中心截图都留在仓库里由 GitHub 页面展示，不塞进 zip；安装包因此从 2.33 MiB 降到约 312 KB。

`PocketDesk Data\storage\` 中是你拖进分区的文件，属于被收纳的原文件，不算程序自身占用（测试环境为 107.55 MB / 971 个文件，清掉或挪走不影响程序运行）。任务管理器里若显示数 GB 的「虚拟内存」，那是 .NET 预留的虚拟地址空间，不是实际物理占用。

任务管理器「进程」页的「内存」列只计**专用工作集**（约 3 MB）；「详细信息」页勾上「工作集 (内存)」列可以看到总工作集 46–49 MB，其中约 46 MB 是 .NET Framework 运行时与系统 DLL 的共享映射，多个 .NET 程序共用同一份，不算 PocketDesk 独占。

## 功能

### 分区
- **画一个新分区**：控制中心点「✏ 画一个新分区」，或按全局热键 `Ctrl+Alt+N`。屏幕暗下来后按住左键拖框，松手生成分区；`Esc` 或右键取消。
- **挪动 / 缩放**：拖空白处或标题栏移动，拖右下角手柄缩放；开启「吸附对齐」时，靠近屏幕边缘或其它分区边缘会吸附（10px），关掉后分区可以停在任意位置；右键可锁定位置和大小。
- **收起 / 展开**：双击标题栏收成一条标题栏，再双击或右键「展开分区」恢复；收起时右侧显示图标数量。
- **标题**：右键「重命名分区…」或控制中心里改；留空或只打空格就是不显示标题。
- **外观**：8 套背景色（石墨、深海、樱花、雾蓝、薄荷、暮紫、暖棕、午夜）；背景透明度 0–100%。调到 **100%** 时底板、标题栏、边框、空状态提示全部隐去，只留下图标和名字（分区仍可正常点击、拖动）。
- **隐藏桌面图标联动（事件驱动，无常驻轮询）**：在 [Lume](https://github.com/HloongDev/Lumedesktop) 里双击桌面空白隐藏图标（或开启自动隐藏）时，所有 PocketDesk 分区会跟着隐藏；图标恢复显示时，分区也自动恢复并留在桌面层。Fences 或其它同样通过隐藏桌面图标列表来收起图标的软件，也走这一通用联动。控制中心不受影响。PocketDesk 只在启动时以及 Explorer 的窗口显示/隐藏事件到达时观察桌面图标列表的可见性，不修改 Lume 的配置或文件；实机验证了 5 个分区隐藏→恢复、控制中心保持可见，以及 Win+D 后分区仍可见。

### 图标收纳
- **拖进分区**：从桌面或资源管理器把文件、快捷方式、文件夹拖进分区，它们会被**移动到分区的收纳目录**，分区显示图标和名字。外部拖动始终可以接收；PocketDesk 分区之间的自家拖动会被单独识别，不会被当成外部投放而误删仍在收纳区里的原件。
- **拖出 / 还原**：把分区里的图标拖出去时，PocketDesk 不自行删除原件，只认收纳区里的文件是否真的已经不在。同卷目标（例如 D 盘内的资源管理器窗口）完成移动、原件已移走时，分区条目同步移除；跨卷拖放（例如到 C 盘桌面）Windows 通常执行复制，原件与条目会安全保留，托盘会提示可右键图标选「还原到桌面」来移走原件、重名自动编号。拖到空白处取消、拖给不接收文件的软件、或拖回 PocketDesk 自己窗口，文件都留原处。右键图标还有「打开 / 还原到桌面 / 在资源管理器中显示 / 移到回收站…」；右键分区或控制中心可「全部还原到桌面」。
- **受保护的原件**：公共桌面等普通权限移不动原件的快捷方式，会复制一份进分区并保留原件；还原时若原件还在，只清理副本。
- **分页**：一页放不下时自动分页，左下角 `1 / N` 翻页条，点小三角或滚轮翻页；翻页条随背景透明度淡出。
- **图标吸附与换位**：分区里图标默认按网格对齐；拖动时松手吸附到最近的格子，空格直接移过去，已经被别的图标占用就**两个图标互换位置**（满页也能调整顺序），双方的新位置一起写进配置保存。右键分区或控制中心可关闭「吸附对齐」：图标停在任意位置（同样会保存，只移动被拖的那个、不与别的图标互换），分区移动也不再吸附屏幕或其它分区边缘。
- **图标自动补位**：拉大或缩小分区后，已固定位置的图标会按新的列数、行数自动重排补齐（例如 12 个图标从 160×170 的 12 页重排为 391×340 的 3 页，每页 4 个）；缩回最小也按容量顺延分页，不重叠、不丢位置记录。开启吸附对齐时，**删除、还原到桌面、拖出到外部或移到回收站**后，剩余图标也会立刻按原来的阅读顺序向前补位，页数跟着收紧；升级后首次启动会自动整理旧版删除后留下的空位。关闭吸附后的自由摆放、以及手动拖到空格留下的排布会保留，不被启动时压缩。
- **图标外观**：大尺寸图标（接近桌面观感）、保留透明通道、图标名使用系统 `IconFont` 的 ClearType 渲染与柔和阴影；图标全局透明度可调（0–100%）。
- **Wallpaper Engine 图标透明度**：启动时只读一次 Wallpaper Engine 的 `config.json` 中 `general.user.iconopacity`，之后可在控制中心点「同步 Wallpaper」再次同步；不修改 Wallpaper Engine 的配置。

### 控制中心（无托盘图标）
- 程序**不创建托盘图标**。关闭或「隐藏窗口」后，程序仍在后台，桌面分区照常显示。
- 再次调出：按 `Ctrl+Alt+F`（若被占用会自动回退到 C/H/J… 可用键，界面会显示实际热键）；或分区右键 →「控制中心…」；或再次运行 exe/快捷方式。
- 可选「开机自动启动（登录后自动显示分区）」：写入当前用户 `HKCU\...\Run`，登录后静默启动（只显示分区，不弹控制中心、不占任务栏、无托盘图标）；取消勾选即移除。取消后开机不会自动显示分区，要手动打开 PocketDesk 才能看到；收纳的文件和设置都还在，不会丢。
- 「还原所有分区到桌面并退出（卸载前用）」：把收纳的文件全部还回桌面、清空分区并删除空收纳目录后再退出。

### 自动分类（规则驱动，手动执行，无预设）
- 在「自动分类规则…」里自建规则：规则名称、目标分区、扩展名（逗号分隔）、名称关键词、是否匹配文件夹、是否启用；一条规则同时填扩展名和关键词时两者需同时满足。控制中心按钮下方有「自动分类：按规则收桌面文件，点一次跑一轮」提示。
- 规则表默认为空，新规则默认不启用。程序**没有定时扫描、没有常驻文件监听**；配好规则后，点控制中心的「立即自动分类」或规则窗里的「开始自动分类（跑一轮）」才按规则表执行一次，把当前桌面命中的顶层条目搬进目标分区（刚落盘 2 秒内的文件先跳过）。
- 只搬命中的普通条目，不碰程序自身、隐藏/系统项、数据目录与收纳目录；不建分区、不删文件。

### 无障碍 / 自动化
- 分区窗口实现轻量 UI Automation Provider（pull 模型，平时不轮询）：每个分区是 `PocketDesk.Fence` 窗格，`AutomationId=Fence_<分区Id>`，`HelpText=含 N 个图标`；子节点是当前页可见图标（`ListItem`，带显示名与屏幕坐标）。读屏软件或外部 agent 可按需读取。

### 性能
- 虚拟列表：只为当前页取图标、只为当前页绘制；磁盘存在性检查有冷却节流；图标位图缓存上限 256 张。图标数量多时不会一次性加载全部位图。

## 系统要求与适用范围

- 仅支持 Windows；需要 .NET Framework 4.x（Windows 10/11 自带）。
- 当前版本仅在一台 Windows 机器（2560×1600，150% 缩放）实机验证；其他 Windows 版本、分辨率、多显示器/DIP 混合缩放组合尚未全面测试。
- 自动分类规则只做顶层桌面条目的整理；只在点「立即自动分类」/「开始自动分类」时执行一轮，不在后台定时运行。
- UIA 树只暴露当前页可见图标，翻页后子节点跟着变。
- 多屏 / 分辨率变化时会尝试把分区拉回可见区域，但极端布局组合未全量验证。

## 下载与安装

1. 到 [Releases](https://github.com/Mayse27/PocketDesk/releases/latest) 下载 `PocketDesk-v1.0.3.zip` 并解压到普通目录（例如 `D:\Apps\PocketDesk\`）。
2. 双击 `PocketDesk.exe` 打开控制中心；在桌面按 `Ctrl+Alt+N` 或点「画一个新分区」开始使用。
3. 需要开机常驻时在控制中心勾选「开机自动启动」，或自行在 `Shell:startup` 放快捷方式并把参数设为 `--tray`（静默启动别名，不创建托盘图标）。

> **数据安全提示**：拖进分区的文件是真的移动了位置，存放在 exe 同级的 `PocketDesk Data\storage\` 下。升级、移动或卸载前请先用控制中心的「还原所有分区到桌面并退出」，不要直接删除 `PocketDesk Data\`。

## 源码结构

```
src\
  Program.cs           入口；参数解析（--selftest / --draw / --datadir / --result / --tray 等）；单实例互斥
  Manager.cs           业务核心：状态读写、分区创建/删除、收纳/还原、打开/回收站、自启动、桌面守护、热键消息
  FenceForm.cs         分区窗口：无边框分层窗口绘制、拖动缩放、右键菜单、拖放、图标网格/分页/吸附、Ghost 模式、UIA 接线
  MainForm.cs          控制中心：分区列表、各滑块、按钮、开机自启、热键、单实例唤回
  Classifier.cs        规则匹配 + 手动分类执行
  RulesForm.cs         分类规则编辑窗
  UiaProvider.cs       轻量 UI Automation Provider（pull）
  DrawOverlay.cs       全屏画框遮罩
  Dialogs.cs           重命名、添加桌面图标对话框、LayeredCanvas
  MoveProgressForm.cs  大文件夹跨卷搬移进度与取消
  Model.cs             数据模型（AppState / FenceData / ClassifyRule）、调色板、透明度映射
  IconOpacitySync.cs   单次读取 Wallpaper Engine iconopacity
  IconUtil.cs          图标/快捷方式图标提取（保留 alpha）
  NativeText.cs        图标标题：系统 IconFont + ClearType + 阴影
  Native.cs            Win32 P/Invoke
  Ui.cs                共用字体、配色、圆角绘制
  AssemblyInfo.cs      版本信息（1.0.3.0）
  SelfTest.cs          无界面自测（48 项）
  IconLayout.cs        固定图标网格重排、删除后补位、吸附换位
build.ps1              使用系统 csc.exe 编译
app.ico / app.manifest 图标与 DPI manifest
VERSION / CHANGELOG.md / LICENSE / .gitignore
```

运行时数据默认在 exe 旁边的 `PocketDesk Data\`：

```
PocketDesk Data\
  state.xml              分区列表、位置、透明度、颜色、图标条目
  state.xml.bak          上一份好配置，主文件损坏时用于恢复
  storage\<分区名-短Id>\  被收进来的文件本体
```

可用 `PocketDesk.exe --datadir "D:\SomeDir"` 指定别的位置。

## 构建

要求：Windows 自带的 .NET Framework 4.x（`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 及同目录下的 `WPF\UIAutomationProvider.dll`、`UIAutomationTypes.dll`、`WindowsBase.dll`）。无 NuGet 或外部依赖。

```powershell
# 编译（产物在 bin\PocketDesk.exe）
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# 无界面自测（隔离数据目录，不碰正式数据）
.\bin\PocketDesk.exe --selftest --datadir "$PWD\test-sandbox" --result "$PWD\selftest-result.txt"
```

当前源码的 48 项自测全部通过（`RESULT: PASS pass=48 fail=0`）。自测覆盖：状态保存/恢复与 `.bak` 损坏恢复、保存失败时返回 `false` 并记录原因和错误日志、拖出回执不删源（Copy/Move/取消/拖回自家均保留原件与条目，原件确已移走才撤条目）、路径穿越拦截、收纳与重名编号、文件夹收纳、跨卷取消/字节校验、还原与删除归还、规则匹配/手动触发的分类/刚写入跳过、透明度映射、标题空白保留、Wallpaper Engine 配置解析与单次同步、图标位置记录与吸附开关、满页拖拽互换与写回、外部拖动与自家拖动识别、删除后的自动补位、分区放大/缩小后的图标重排与写回等。

## 版本与发布

- 版本号同时记录在 `VERSION`、`src\AssemblyInfo.cs`（程序集/文件版本 `1.0.3.0`）、`CHANGELOG.md`、Git tag（`v1.0.3`）和 GitHub Release。
- 发行包不包含运行时数据，只包含程序、源码、构建脚本与文档。

## 许可

[MIT License](LICENSE) © 2026 Mayse27

## 说明

- 本项目是一个独立的桌面分区小工具，不使用或附带 Stardock Fences 的代码。若机器上装有原版 Fences，其桌面右键菜单项与本程序无关。
- 使用前请自行评估文件搬移工具对工作流的影响；重要数据请保持备份。
