# PocketDesk

[中文](README.md) | English

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Version](https://img.shields.io/badge/version-1.0.3-2ea44f.svg)](CHANGELOG.md)

A lightweight Windows desktop icon organizer (fence): drag a box on your desktop to create a translucent fence, then drag icons into it. Reordering, paging, and icon positions are all saved.

Single-file exe — no install, no tray icon, no system file changes, ~3 MB in Task Manager, MIT licensed. For anyone who wants a tidy desktop without drivers, accounts, or a background service.

![Live demo: organizing icons inside translucent PocketDesk fences on a wallpaper desktop](docs/demo/pocketdesk-demo.gif)

8-second live demo (Windows, 2560×1600, 150% scaling): dragging icons inside a translucent fence, reordering them, and paging.

### Control Center screenshot

Fence list, background opacity, icon opacity, snap-to-grid, Start with Windows, and auto-classification rules are all configured here.

<img src="docs/demo/control-center.png" width="380" alt="PocketDesk Control Center screenshot">

> The demo GIF and screenshot show the Chinese UI; the English equivalents of the controls are listed below.

- **Download**: [Releases](https://github.com/Mayse27/PocketDesk/releases/latest) (`PocketDesk-v1.0.3.zip`, extract before use)
- **Current version**: `1.0.3` (see [VERSION](VERSION) and [CHANGELOG.md](CHANGELOG.md))
- **License**: [MIT](LICENSE)

> Runtime: Windows + .NET Framework 4.x (built in, no extra install). Pure C# WinForms, compiled with the system's `csc.exe`.
> Note: keep the exe in a normal writable folder. It creates `PocketDesk Data\` next to the exe for fence configuration and the files you store.

## Resource footprint

Measured on a real Windows machine while idle (5 fences + Control Center, .NET Framework 4.x, 2560×1600 / 150% scaling); actual numbers vary with machine and number of fences:

| Item | Size |
| --- | --- |
| `PocketDesk.exe` | 221 KB (226,304 bytes) |
| Config `state.xml` + `state.xml.bak` | ~14 KB (6,955 bytes each) |
| Release archive `PocketDesk-v1.0.3.zip` | ~312 KB |
| All files after extraction | 665,356 bytes (~650 KB) |
| Memory (Task Manager "Memory" column, private working set) | ~3 MB; total working set ~46–49 MB (includes shared .NET runtime and system DLLs) |
| CPU | 0% idle, 0.69 s total CPU time over 40 minutes after launch (event-driven, no polling loop) |

The archive contains only what is needed to run or rebuild: the exe (221 KB), 19 C# source files (334 KB), and icons/docs (~95 KB). The demo GIF above (2.07 MB) and Control Center screenshot live in the repository and is displayed directly by GitHub instead of being bundled, which cut the download from 2.33 MiB to ~312 KB.

`PocketDesk Data\storage\` holds the files you dragged into fences — those are your original stored files, not program overhead (107.55 MB / 971 files in the test environment; removing or moving them does not affect the program). If Task Manager shows several GB of "virtual memory", that is virtual address space reserved by .NET, not actual physical usage.

Task Manager's **Processes** tab ("Memory" column) counts only the **private working set** (~3 MB). Enable the "Working set (memory)" column on the **Details** tab to see the total working set of 46–49 MB, of which ~46 MB are shared mappings of the .NET Framework runtime and system DLLs used by all .NET processes — not memory exclusively consumed by PocketDesk.

## Features

### Fences
- **Draw a new fence**: click "✏ 画一个新分区" (Draw a new fence) in Control Center, or press the global hotkey `Ctrl+Alt+N`. The screen dims; hold left mouse button to drag a box and release to create the fence. `Esc` or right-click cancels.
- **Move / resize**: drag empty space or the title bar to move; drag the bottom-right handle to resize. With "吸附对齐" (Snap to edges) enabled, fences snap to screen edges or other fence edges within 10 px; turn it off to place a fence anywhere. Right-click to lock position and size.
- **Collapse / expand**: double-click the title bar to collapse a fence into a thin title strip; double-click again or right-click → "展开分区" (Expand fence) to restore. The icon count is shown on the right while collapsed.
- **Title**: right-click → "重命名分区…" (Rename fence…), or edit in Control Center. Leave it empty or whitespace to hide the title.
- **Appearance**: 8 background themes (Graphite, Deep Sea, Sakura, Misty Blue, Mint, Dusk Purple, Warm Brown, Midnight); background opacity 0–100%. At **100%**, the backdrop, title bar, border, and empty-state hint all disappear, leaving only icons and their labels (the fence remains clickable and draggable).
- **Event-driven desktop icon visibility sync**: when desktop icons are hidden in [Lume](https://github.com/HloongDev/Lumedesktop) by double-clicking empty desktop space (or via auto-hide), all PocketDesk fences hide along with them; when icons reappear, fences return on the desktop layer. Other tools that hide desktop icons via the same Listview visibility mechanism (including Fences) follow the same general sync. Control Center stays visible. PocketDesk only observes icon-list visibility at startup and on Explorer window show/hide events; it does not modify Lume's config or files. Verified on a real machine: 5 fences hidden → restored, Control Center visible throughout, fences still visible after `Win+D`.

### Icon storage
- **Drag into a fence**: drag files, shortcuts, or folders from the desktop or Explorer into a fence; they are **moved into the fence's storage directory** and shown with their icon and name. External drops are always accepted; drags between PocketDesk fences are recognized as internal moves so the originals are not accidentally deleted.
- **Drag out / restore**: PocketDesk never deletes the stored original on its own when you drag an icon out. It only removes the item when the original is actually gone from the fence storage. A same-volume target (for example, an Explorer window on drive D) that completes the move removes the source, so the item disappears from the fence. Cross-volume drops (for example, to the desktop on drive C) usually copy; the original file and its item stay safely in the fence, and a tray notice points to right-click "还原到桌面" (Restore to desktop) to move the original out with collision-safe naming. Cancelling on empty space, dropping onto software that does not accept files, or dragging back into a PocketDesk window leaves the file untouched. Right-click an icon for "打开 / 还原到桌面 / 在资源管理器中显示 / 移到回收站…" (Open / Restore to desktop / Show in Explorer / Move to Recycle Bin…); right-click a fence or Control Center for "全部还原到桌面" (Restore all to desktop).
- **Protected originals**: shortcuts on the public desktop whose originals cannot be moved due to permissions are copied into the fence with the original left intact; on restore, only the copy is cleaned up if the original still exists.
- **Paging**: when a page fills up, additional pages are created automatically; use the `1 / N` pager at the bottom-left, click the arrows, or scroll to switch pages. The pager fades out with the background opacity.
- **Snap and swap**: icons snap to the nearest grid cell when dropped in an empty slot; dropping onto an occupied slot **swaps the two icons** (even on a full page), and both new positions are saved to config. Right-click a fence or Control Center to turn off "吸附对齐" (Snap to grid): icons stay wherever you drop them and are still saved (only the dragged icon moves, no swap), and fences no longer snap to screen or fence edges.
- **Automatic reflow**: after resizing a fence, fixed-position icons reflow to fit the new column/row count (e.g. 12 icons from 12 pages at 160×170 become 3 pages of 4 at 391×340); shrinking continues pagination by capacity without overlap or lost position records. With snap enabled, deleting, restoring to desktop, dragging out, or moving to the Recycle Bin immediately reflows remaining icons in reading order and tightens the page count; on first launch after upgrading, gaps left by older deletions are tidied automatically. Free placement with snap off and layouts created by manual drops into empty slots are preserved and not compacted at startup.
- **Icon appearance**: large icons close to desktop size, alpha-preserving extraction, labels rendered with the system `IconFont` using ClearType and a soft shadow; global icon opacity adjustable from 0–100%.
- **Wallpaper Engine icon opacity**: reads `general.user.iconopacity` from Wallpaper Engine's `config.json` once at startup; click "同步 Wallpaper" (Sync Wallpaper) in Control Center to sync again. Wallpaper Engine's config is never modified.

### Control Center (no tray icon)
- The program **does not create a tray icon**. Closing it or clicking "隐藏窗口" (Hide window) leaves it running in the background with desktop fences intact.
- Bring it back: press `Ctrl+Alt+F` (falls back to C/H/J… if taken; the UI shows the actual hotkey), or right-click a fence → "控制中心…" (Control Center…), or run the exe/shortcut again.
- Optional "开机自动启动（登录后自动显示分区）" (Start with Windows — show fences after sign-in): writes `HKCU\...\Run` for the current user and launches silently at sign-in (only fences, no Control Center, no taskbar button, no tray icon); unchecking removes it. After unchecking, fences are not shown automatically at sign-in — open PocketDesk manually to see them; stored files and settings remain untouched.
- "还原所有分区到桌面并退出（卸载前用）" (Restore all fences to desktop and exit — before uninstall): returns all stored files to the desktop, clears fences, removes empty storage directories, then exits.

### Auto-classification (rule-driven, manual, no presets)
- Create your own rules in "自动分类规则…" (Auto-classification rules…): rule name, target fence, extensions (comma-separated), name keywords, whether to match folders, and enabled flag. When both extensions and keywords are set, both must match.
- The rule table starts empty and new rules are disabled by default. There is **no scheduled scanning and no persistent file watcher**. After configuring rules, click "立即自动分类" (Classify now) in Control Center or "开始自动分类（跑一轮）" (Start classification — one pass) in the rules window to run one pass, moving matching top-level desktop items into the target fence (files written within the last 2 seconds are skipped).
- Only matching ordinary items are moved; the program never touches itself, hidden/system items, its data directory, or storage directories; it does not create fences or delete files.

### Accessibility / automation
- Fence windows implement a lightweight UI Automation Provider (pull model, no background polling): each fence is a `PocketDesk.Fence` pane with `AutomationId=Fence_<Id>` and `HelpText=contains N icons`; child nodes are the visible icons on the current page (`ListItem`, with display name and screen coordinates). Screen readers and external agents can read this on demand.

### Performance
- Virtual list: icon lookup and rendering only for the current page; throttled disk-existence checks; icon bitmap cache capped at 256 entries. Large icon collections do not load every bitmap at once.

## System requirements and scope

- Windows only; requires .NET Framework 4.x (included with Windows 10/11).
- Currently verified on one Windows machine (2560×1600, 150% scaling); other Windows versions, resolutions, and mixed-DPI multi-monitor setups are not yet fully tested.
- Auto-classification only organizes top-level desktop items, and only when you click "立即自动分类" / "开始自动分类" — never on a background timer.
- The UIA tree exposes only the icons visible on the current page; child nodes change when you page.
- Multi-monitor and resolution changes attempt to bring fences back into view, but extreme layouts are not exhaustively tested.

## Download and installation

1. Download `PocketDesk-v1.0.3.zip` from [Releases](https://github.com/Mayse27/PocketDesk/releases/latest) and extract it to a normal folder (e.g. `D:\Apps\PocketDesk\`).
2. Double-click `PocketDesk.exe` to open Control Center; press `Ctrl+Alt+N` on the desktop or click "画一个新分区" (Draw a new fence) to start.
3. For automatic start at sign-in, enable "开机自动启动" (Start with Windows) in Control Center, or put a shortcut in `Shell:startup` with the `--tray` argument (silent-start alias; does not create a tray icon).

> **Data safety**: files dragged into a fence are actually moved to `PocketDesk Data\storage\` next to the exe. Before upgrading, moving, or uninstalling, use "还原所有分区到桌面并退出" (Restore all fences to desktop and exit) in Control Center; do not delete `PocketDesk Data\` directly.

## Source layout

```
src\
  Program.cs            Entry point; arg parsing (--selftest / --draw / --datadir / --result / --tray, etc.); single-instance mutex
  Manager.cs            Core logic: state load/save, fence create/delete, store/restore, open/Recycle Bin, Run key, desktop guard, hotkeys
  FenceForm.cs          Fence window: borderless layered rendering, move/resize, context menu, drag-drop, icon grid/paging/snap, ghost mode, UIA wiring
  MainForm.cs           Control Center: fence list, sliders, buttons, Start with Windows, hotkey, single-instance recall
  Classifier.cs         Rule matching + one-pass manual classification
  RulesForm.cs          Classification rule editor
  UiaProvider.cs        Lightweight UI Automation Provider (pull)
  DrawOverlay.cs        Full-screen fence-drawing overlay
  Dialogs.cs            Rename, add desktop icon dialog, LayeredCanvas
  MoveProgressForm.cs   Progress and cancel for large cross-volume folder moves
  Model.cs              Data model (AppState / FenceData / ClassifyRule), palette, opacity mapping
  IconOpacitySync.cs    One-shot read of Wallpaper Engine iconopacity
  IconUtil.cs           Icon/shortcut icon extraction (preserves alpha)
  NativeText.cs         Icon labels: system IconFont + ClearType + shadow
  Native.cs             Win32 P/Invoke
  Ui.cs                 Shared fonts, colors, rounded-rectangle drawing
  AssemblyInfo.cs       Version info (1.0.3.0)
  SelfTest.cs           Headless self-tests (48 checks)
  IconLayout.cs         Fixed icon grid reflow, gap compaction, snap-and-swap
build.ps1               Builds with the system csc.exe
app.ico / app.manifest  Icon and DPI manifest
VERSION / CHANGELOG.md / LICENSE / .gitignore
```

Runtime data lives in `PocketDesk Data\` next to the exe by default:

```
PocketDesk Data\
  state.xml                Fence list, positions, opacity, colors, icon entries
  state.xml.bak            Last known-good config, used for recovery if state.xml is corrupted
  storage\<Fence-ShortId>\  Actual stored files
```

Use `PocketDesk.exe --datadir "D:\SomeDir"` to place the data elsewhere.

## Build

Requires the .NET Framework 4.x SDK included with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe` plus `WPF\UIAutomationProvider.dll`, `UIAutomationTypes.dll`, `WindowsBase.dll` in the same directory). No NuGet packages or external dependencies.

```powershell
# Build (output: bin\PocketDesk.exe)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# Headless self-tests (isolated data directory, does not touch real data)
.\bin\PocketDesk.exe --selftest --datadir "$PWD\test-sandbox" --result "$PWD\selftest-result.txt"
```

All 48 self-tests pass on the current source (`RESULT: PASS pass=48 fail=0`). Coverage includes state save/restore and `.bak` corruption recovery, explicit save-failure reporting with error details and log output, drag-out safety (Copy/Move/cancel/own-window returns keep both original and item; the item is removed only once the original is truly moved away), path-traversal rejection, store and collision numbering, folder storage, cross-volume cancel/byte verification, restore and delete-return, rule matching / manual classification / freshly-written skip, opacity mapping, blank title preservation, Wallpaper Engine config parsing and one-shot sync, icon position persistence and snap toggle, full-page drag swap and write-back, external vs. internal drag recognition, automatic gap compaction after deletion, and fence resize icon reflow and write-back.

## Versioning and releases

- The version is recorded in `VERSION`, `src\AssemblyInfo.cs` (assembly/file version `1.0.3.0`), `CHANGELOG.md`, the Git tag (`v1.0.3`), and the GitHub Release.
- The release archive contains no runtime data — only the program, source, build script, and documentation.

## License

[MIT License](LICENSE) © 2026 Mayse27

## Notes

- This is an independent desktop fence utility and does not use or bundle code from Stardock Fences. If the original Fences is installed, its desktop context-menu items are unrelated to this program.
- Evaluate how a file-moving tool fits your workflow before use; keep backups of important data.
