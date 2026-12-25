# PocketDesk · 口袋桌面

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Version](https://img.shields.io/badge/version-1.0.0-2ea44f.svg)](CHANGELOG.md)

轻量的 Windows 桌面图标分区工具：在桌面上拖一个框，就得到一块半透明分区；把桌面图标拖进去，分区替你收着。

单文件 exe，不需要安装，不依赖 Stardock Fences，也不修改系统文件。

- **下载**：见 [Releases](https://github.com/Mayse27/PocketDesk/releases/latest)（`PocketDesk-v1.0.0.zip`，解压后用）
- **当前版本**：`1.0.0`（见 [VERSION](VERSION) 与 [CHANGELOG.md](CHANGELOG.md)）
- **许可**：[MIT](LICENSE)

> 运行时：Windows + .NET Framework 4.x（系统自带，无需另外安装）。本项目是一个纯 C# WinForms 程序，使用系统自带的 `csc.exe` 编译。
> 提示：请把 exe 放在普通可写目录运行。程序会在 exe 同级创建 `PocketDesk Data\` 保存分区配置和收纳的文件。

## 功能

### 分区
- **画一个新分区**：控制中心点「✏ 画一个新分区」，或按全局热键 `Ctrl+Alt+N`。屏幕暗下来后按住左键拖框，松手生成分区；`Esc` 或右键取消。
- **挪动 / 缩放**：拖空白处或标题栏移动，拖右下角手柄缩放；靠近屏幕边缘或其它分区边缘时自动吸附（10px）；右键可锁定位置和大小。
- **收起 / 展开**：双击标题栏收成一条标题栏，再双击或右键「展开分区」恢复；收起时右侧显示图标数量。
- **标题**：右键「重命名分区…」或控制中心里改；留空或只打空格就是不显示标题。
- **外观**：8 套背景色（石墨、深海、樱花、雾蓝、薄荷、暮紫、暖棕、午夜）；背景透明度 0–100%。调到 **100%** 时底板、标题栏、边框、空状态提示全部隐去，只留下图标和名字（分区仍可正常点击、拖动）。
- **桌面常驻**：按 `Win+D` 显示桌面后，分区和里面的图标仍然留在桌面上，不用再 Alt+Tab 或点别的东西把它们叫回来。

### 图标收纳
- **拖进分区**：从桌面或资源管理器把文件、快捷方式、文件夹拖进分区，它们会被**移动到分区的收纳目录**，分区显示图标和名字。
- **拖出 / 还原**：把分区里的图标拖到桌面或资源管理器，目标接收成功后分区里那份移除；右键图标可「打开 / 还原到桌面 / 在资源管理器中显示 / 移到回收站…」；右键分区或控制中心可「全部还原到桌面」，重名自动编号、不覆盖。
- **受保护的原件**：公共桌面等普通权限移不动原件的快捷方式，会复制一份进分区并保留原件；还原时若原件还在，只清理副本。
- **分页**：一页放不下时自动分页，左下角 `1 / N` 翻页条，点小三角或滚轮翻页；翻页条随背景透明度淡出。
- **图标吸附**：分区里图标默认按网格对齐；拖动时松手吸附到最近的空格。右键分区或控制中心可关闭吸附，让图标停在任意位置；位置按分区保存。
- **图标外观**：大尺寸图标（接近桌面观感）、保留透明通道、图标名使用系统 `IconFont` 的 ClearType 渲染与柔和阴影；图标全局透明度可调（0–100%）。
- **Wallpaper Engine 图标透明度**：启动时只读一次 Wallpaper Engine 的 `config.json` 中 `general.user.iconopacity`，之后可在控制中心点「同步 Wallpaper」再次同步；不修改 Wallpaper Engine 的配置。

### 控制中心（无托盘图标）
- 程序**不创建托盘图标**。关闭或「隐藏窗口」后，程序仍在后台，桌面分区照常显示。
- 再次调出：按 `Ctrl+Alt+F`（若被占用会自动回退到 C/H/J… 可用键，界面会显示实际热键）；或分区右键 →「控制中心…」；或再次运行 exe/快捷方式。
- 可选「开机自动启动」：写入当前用户 `HKCU\...\Run`，登录后静默启动（只显示分区，不弹控制中心、不占任务栏、无托盘图标）；取消勾选即移除。
- 「还原所有分区到桌面并退出（卸载前用）」：把收纳的文件全部还回桌面、清空分区并删除空收纳目录后再退出。

### 规则分类（手动触发，无预设）
- 在「分类规则…」里自建规则：规则名称、目标分区、扩展名（逗号分隔）、名称关键词、是否匹配文件夹、是否启用；一条规则同时填扩展名和关键词时两者需同时满足。
- 规则表默认为空，新规则默认不启用。程序**没有定时扫描、没有常驻文件监听**；配好规则后，点控制中心或规则窗里的「开始自动分类」才按规则表跑一轮，把当前桌面命中的顶层条目搬进目标分区（刚落盘 2 秒内的文件先跳过）。
- 只搬命中的普通条目，不碰程序自身、隐藏/系统项、数据目录与收纳目录；不建分区、不删文件。

### 无障碍 / 自动化
- 分区窗口实现轻量 UI Automation Provider（pull 模型，平时不轮询）：每个分区是 `PocketDesk.Fence` 窗格，`AutomationId=Fence_<分区Id>`，`HelpText=含 N 个图标`；子节点是当前页可见图标（`ListItem`，带显示名与屏幕坐标）。读屏软件或外部 agent 可按需读取。

### 性能
- 虚拟列表：只为当前页取图标、只为当前页绘制；磁盘存在性检查有冷却节流；图标位图缓存上限 256 张。图标数量多时不会一次性加载全部位图。

## 系统要求与适用范围

- 仅支持 Windows；需要 .NET Framework 4.x（Windows 10/11 自带）。
- 当前版本仅在一台 Windows 机器（2560×1600，150% 缩放）实机验证；其他 Windows 版本、分辨率、多显示器/DIP 混合缩放组合尚未全面测试。
- 分类规则只做顶层桌面条目的手动整理；不做自动定时整理。
- UIA 树只暴露当前页可见图标，翻页后子节点跟着变。
- 多屏 / 分辨率变化时会尝试把分区拉回可见区域，但极端布局组合未全量验证。

## 下载与安装

1. 到 [Releases](https://github.com/Mayse27/PocketDesk/releases/latest) 下载 `PocketDesk-v1.0.0.zip` 并解压到普通目录（例如 `D:\Apps\PocketDesk\`）。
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
  AssemblyInfo.cs      版本信息（1.0.0.0）
  SelfTest.cs          无界面自测（39 项）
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

`v1.0.0` 的 39 项自测全部通过（`RESULT: PASS pass=39 fail=0`）。自测覆盖：状态保存/恢复与 `.bak` 损坏恢复、路径穿越拦截、收纳与重名编号、文件夹收纳、跨卷取消/字节校验、还原与删除归还、规则匹配/手动分类/刚写入跳过、透明度映射、标题空白保留、Wallpaper Engine 配置解析与单次同步等。

## 版本与发布

- 版本号同时记录在 `VERSION`、`src\AssemblyInfo.cs`（程序集/文件版本 `1.0.0.0`）、`CHANGELOG.md`、Git tag（`v1.0.0`）和 GitHub Release。
- 发行包不包含运行时数据，只包含程序、源码、构建脚本与文档。

## 许可

[MIT License](LICENSE) © 2026 Mayse27

## 说明

- 本项目是一个独立的桌面分区小工具，不使用或附带 Stardock Fences 的代码。若机器上装有原版 Fences，其桌面右键菜单项与本程序无关。
- 使用前请自行评估文件搬移工具对工作流的影响；重要数据请保持备份。
