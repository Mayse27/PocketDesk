// PocketDesk · 核心管理器：状态持久化、分区窗口、图标收纳/还原
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.VisualBasic.FileIO;

namespace PocketDesk
{
    /// <summary>一次从分区拖出结束后的安全判定，只看收纳区里的原件是否真的不在了。</summary>
    internal enum DragOutDisposition
    {
        CancelledSourceKept,        // 取消、目标不收，或回到了自己的分区
        AcceptedSourceKept,         // 外部目标接受了，但收纳区里的原件仍在（例如跨卷复制）
        MovedByTarget               // 原件确实已被目标移走
    }

    public class FenceManager
    {
        public readonly string DataDir;
        public readonly string StorageRoot;
        public readonly string StatePath;
        public readonly string DesktopDir;
        /// <summary>还原图标时放回的目录；正常就是用户桌面，自测时可指向临时目录。</summary>
        public string RestoreDir;

        public AppState State;
        public readonly Dictionary<string, FenceForm> Windows = new Dictionary<string, FenceForm>();
        public MainForm Main;
        public DrawOverlay Overlay;
        public bool Headless = false;
        private static readonly System.Text.RegularExpressions.Regex SafeIdPattern =
            new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9_-]{1,64}$", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>可读收纳目录名允许中文、字母、数字、空格、下划线和连字符，挡住路径分隔符和 ..。</summary>
        private static bool IsSafeStorageName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 80) return false;
            if (name.IndexOfAny(new char[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|', '.' }) >= 0) return false;
            return true;
        }

        public event EventHandler Changed;

        private Native.WinEventDelegate desktopGuardProc;
        private IntPtr desktopGuardHook = IntPtr.Zero;
        private System.Windows.Forms.Timer desktopSettleTimer;
        private Native.WinEventDelegate desktopIconProc;
        private IntPtr desktopIconHook = IntPtr.Zero;
        private uint desktopIconHookPid = 0;
        private IntPtr desktopIconsList = IntPtr.Zero;
        private readonly HashSet<string> fencesHiddenByDesktopIcons = new HashSet<string>();
        private bool desktopIconsHidden = false;
        private bool desktopIconsStateKnown = false;
        private int iconOpacity = IconOpacitySync.FullOpacity;
        private string iconOpacityStatus = "图标透明度：还没从 Wallpaper Engine 同步过。";
        private bool iconOpacityFromWallpaper = false;
        private string lastSaveError = null;
        /// <summary>最近一次 Save 失败的原因；保存成功后清空。界面可据此判断是否需要提示用户。</summary>
        public string LastSaveError { get { return lastSaveError; } }

        /// <summary>分区里图标和名字的不透明度（0–100）。独立设置：启动时或点按钮时从 Wallpaper Engine 读一次，平时不轮询。</summary>
        public int IconOpacity { get { return iconOpacity; } }
        public string IconOpacityStatus { get { return iconOpacityStatus; } }
        public bool IconOpacityFromWallpaper { get { return iconOpacityFromWallpaper; } }
        public bool IconSnapEnabled { get { return State.IconSnap; } }

        /// <summary>控制中心的「拖动时吸附对齐」开关：同时控制图标格子和分区靠边吸附；只影响之后的拖动，已经摆好的位置不会被打乱。</summary>
        public void SetIconSnap(bool enabled)
        {
            if (State.IconSnap == enabled) return;
            State.IconSnap = enabled;
            SaveWithNotice("切换吸附对齐");
            RaiseChanged();
        }

        public FenceManager(string dataDir)
        {
            DataDir = Path.GetFullPath(dataDir);
            // 老版本把用户文件藏在 exe 旁边的 data\ 里；升级到与程序平级的「PocketDesk Data」，
            // 同卷 Directory.Move 是瞬时改名，不复制、不改动里面的任何文件。
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string legacy = Path.Combine(exeDir, "data");
            string defaultNew = Path.Combine(exeDir, "PocketDesk Data");
            if (string.Equals(DataDir, Path.GetFullPath(defaultNew), StringComparison.OrdinalIgnoreCase)
                && !File.Exists(Path.Combine(DataDir, "state.xml"))
                && File.Exists(Path.Combine(legacy, "state.xml")))
            {
                try { Directory.Move(legacy, DataDir); }
                catch (Exception ex) { LogBackendError("旧数据目录迁移：" + ex.Message); }
            }
            StorageRoot = Path.Combine(DataDir, "storage");
            StatePath = Path.Combine(DataDir, "state.xml");
            DesktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            RestoreDir = DesktopDir;
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(StorageRoot);
            Load();
            ClampFencesToScreens();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { ClampFencesToScreens(); };
        }

        /// <summary>屏幕插拔 / 分辨率变化后，把跑到所有屏幕外的分区拉回可见区域。</summary>
        public void ClampFencesToScreens()
        {
            Screen[] screens = Screen.AllScreens;
            if (screens == null || screens.Length == 0 || State == null) return;
            Rectangle union = screens[0].Bounds;
            foreach (Screen s in screens) union = Rectangle.Union(union, s.Bounds);
            Rectangle work = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : union;
            bool dirty = false;
            foreach (FenceData d in State.Fences)
            {
                Rectangle r = new Rectangle(d.X, d.Y, d.Width, d.Height);
                Rectangle vis = Rectangle.Intersect(r, union);
                if (vis.Width >= 80 && vis.Height >= 60) continue;
                int w = Math.Min(Math.Max(120, d.Width), Math.Max(120, work.Width - 40));
                int h = Math.Min(Math.Max(80, d.Height), Math.Max(80, work.Height - 40));
                d.X = work.Left + 24;
                d.Y = work.Top + 24;
                d.Width = w;
                d.Height = h;
                FenceForm f;
                if (Windows.TryGetValue(d.Id, out f))
                {
                    try
                    {
                        f.Location = new Point(d.X, d.Y);
                        if (!d.Collapsed && f.Height > 40) f.Size = new Size(d.Width, d.Height);
                    }
                    catch { }
                }
                dirty = true;
            }
            if (dirty) Save();
        }

        private static bool SameVolume(string a, string b)
        {
            try
            {
                return string.Equals(Path.GetPathRoot(Path.GetFullPath(a)),
                    Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
            }
            catch { return true; }
        }

        private static long EstimateSize(string path)
        {
            try
            {
                if (File.Exists(path)) return new FileInfo(path).Length;
                long total = 0;
                int count = 0;
                foreach (string f in Directory.GetFiles(path, "*", System.IO.SearchOption.AllDirectories))
                {
                    total += new FileInfo(f).Length;
                    if (++count >= 2000) break;
                }
                return total;
            }
            catch { return 0; }
        }

        // ───────────────────────── 持久化 ─────────────────────────

        private void Load()
        {
            State = new AppState();
            bool corrupt = false;
            if (File.Exists(StatePath))
            {
                try
                {
                    XmlSerializer xs = new XmlSerializer(typeof(AppState));
                    using (FileStream fs = File.OpenRead(StatePath))
                        State = (AppState)xs.Deserialize(fs);
                }
                catch
                {
                    State = new AppState();
                    corrupt = true;
                }
            }
            if (State == null) { State = new AppState(); corrupt = true; }

            // 配置坏了先留证，再从上一份好备份恢复；绝不静默把分区列表清空。
            string corruptBackup = "";
            if (corrupt)
            {
                corruptBackup = StatePath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                try { File.Copy(StatePath, corruptBackup, true); } catch { corruptBackup = ""; }
                string backup = StatePath + ".bak";
                if (File.Exists(backup))
                {
                    try
                    {
                        XmlSerializer xs = new XmlSerializer(typeof(AppState));
                        using (FileStream fs = File.OpenRead(backup))
                            State = (AppState)xs.Deserialize(fs) ?? new AppState();
                    }
                    catch { State = new AppState(); }
                }
                if (State.Fences != null && State.Fences.Count > 0) Save();
                if (!Headless && Application.MessageLoop)
                {
                    string recovered = State.Fences != null && State.Fences.Count > 0
                        ? "已从上一份自动备份恢复了 " + State.Fences.Count + " 个分区。"
                        : "暂时按空列表启动。";
                    ShowMessage("分区配置读取失败，已把坏文件留成 " + Path.GetFileName(corruptBackup) + "，"
                        + recovered + "\nstorage 目录里的文件都还在，没有删除。",
                        "PocketDesk 配置恢复", MessageBoxIcon.Warning);
                }
            }

            if (State.Fences == null) State.Fences = new List<FenceData>();
            if (State.Rules == null) State.Rules = new List<ClassifyRule>();
            foreach (ClassifyRule r in State.Rules)
            {
                if (string.IsNullOrEmpty(r.Id)) r.Id = Guid.NewGuid().ToString("N");
                if (r.Name == null) r.Name = "";
                if (r.FenceId == null) r.FenceId = "";
                if (r.Extensions == null) r.Extensions = "";
                if (r.NameContains == null) r.NameContains = "";
            }
            if (State.IconOpacity.HasValue)
            {
                if (State.IconOpacity.Value < 0) State.IconOpacity = 0;
                if (State.IconOpacity.Value > 100) State.IconOpacity = 100;
            }
            if (State.WallpaperConfigPath == null) State.WallpaperConfigPath = "";
            foreach (FenceData f in State.Fences)
            {
                if (string.IsNullOrEmpty(f.Id) || !SafeIdPattern.IsMatch(f.Id)) f.Id = Guid.NewGuid().ToString("N");
                if (f.Items == null) f.Items = new List<string>();
                if (f.CopiedItems == null) f.CopiedItems = new List<string>();
                if (f.IconPositions == null) f.IconPositions = new List<string>();
                if (f.Title == null) f.Title = "";
                if (f.Width < FenceForm.MinWidth) f.Width = FenceForm.MinWidth;
                if (f.Height < FenceForm.MinHeight) f.Height = FenceForm.MinHeight;
                if (f.Transparency < 0) f.Transparency = 0;
                if (f.Transparency > 100) f.Transparency = 100;
                if (string.IsNullOrEmpty(f.ColorHex)) f.ColorHex = Palette.DefaultHex;
            }
        }

        /// <summary>把内存里的配置原子写入 state.xml。返回是否保存成功，失败原因见 LastSaveError。</summary>
        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                string tmp = StatePath + ".tmp";
                XmlSerializer xs = new XmlSerializer(typeof(AppState));
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                    xs.Serialize(fs, State);
                if (File.Exists(StatePath))
                {
                    try
                    {
                        // 留下上一份完好的配置，坏文件时还能回头
                        File.Copy(StatePath, StatePath + ".bak", true);
                        File.Replace(tmp, StatePath, null);
                    }
                    catch
                    {
                        File.Copy(tmp, StatePath, true);
                        File.Delete(tmp);
                    }
                }
                else
                {
                    File.Move(tmp, StatePath);
                }
                lastSaveError = null;
                return true;
            }
            catch (Exception ex)
            {
                lastSaveError = ex.GetType().Name + ": " + ex.Message;
                LogBackendError("保存分区配置失败: " + lastSaveError);
                return false;
            }
        }

        /// <summary>
        /// 面向用户操作的保存：失败时写明这次是什么操作没保存下来，并让用户选择重试。
        /// 自动整理、启动恢复这类后台保存仍直接调用 Save()，避免打扰。Headless 自测不弹窗口，直接返回 false。
        /// </summary>
        public bool SaveWithNotice(string action)
        {
            if (Save()) return true;
            if (Headless) return false;
            string err = lastSaveError ?? "未知错误";
            string what = string.IsNullOrEmpty(action) ? "刚才的改动" : action;
            DialogResult r = MessageBox.Show(
                "「" + what + "」已经生效，但没能写入配置文件。\n重启 PocketDesk 后，这项改动可能会丢失。\n\n" +
                "原因：" + err + "\n\n" +
                "点「重试」再保存一次；点「取消」放弃这次保存。\n配置文件位置：" + StatePath,
                "PocketDesk · 配置没有保存成功", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning);
            if (r == DialogResult.Retry) return Save();
            return false;
        }

        private void LogBackendError(string what)
        {
            try
            {
                File.AppendAllText(Path.Combine(DataDir, "pocketdesk-error.log"),
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + what + "\r\n");
            }
            catch { }
        }

        public string StorageDirOf(string id)
        {
            if (string.IsNullOrEmpty(id) || !SafeIdPattern.IsMatch(id))
                throw new ArgumentException("非法的分区 Id：" + (id ?? "(null)"), "id");
            return Path.Combine(StorageRoot, id);
        }

        /// <summary>
        /// 分区的收纳目录：老分区首次使用时从 GUID 瞬时改成「可读分区名-短Id」，
        /// 以后改分区标题也不搬文件。目录名创建时定死并写进 state.xml，卸载后打开就能认出来。
        /// </summary>
        public string StorageDirOf(FenceData data)
        {
            if (data == null) throw new ArgumentNullException("data");
            string id = data.Id;
            StorageDirOf(id); // 顺带校验 Id
            string dir = data.StorageName;
            if (IsSafeStorageName(dir))
                return Path.Combine(StorageRoot, dir);

            StringBuilder sb = new StringBuilder();
            string title = (data.Title ?? "").Trim();
            foreach (char c in title)
            {
                if (sb.Length >= 32) break;
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == ' ')
                    sb.Append(c);
                else if ("\\/:*?\"<>|".IndexOf(c) >= 0)
                    sb.Append('_');
            }
            string prefix = sb.ToString().Trim();
            if (string.IsNullOrEmpty(prefix)) prefix = "分区";
            dir = prefix + "-" + id.Substring(0, Math.Min(8, id.Length));
            string target = Path.Combine(StorageRoot, dir);
            string old = Path.Combine(StorageRoot, id);
            if (!Directory.Exists(target) && Directory.Exists(old))
            {
                try { Directory.Move(old, target); }
                catch { dir = id; } // 搬不动就继续用旧目录，绝不复制大数据
            }
            data.StorageName = dir;
            Save();
            return Path.Combine(StorageRoot, dir);
        }

        /// <summary>拼接分区内条目路径，挡住 state.xml 里被手改出来的 ../ 越界。</summary>
        private static string SafeItemPath(string storage, string item)
        {
            if (string.IsNullOrEmpty(item)) return null;
            if (item.IndexOfAny(new char[] { '/', '\\', ':' }) >= 0) return null;
            if (item == "." || item == "..") return null;
            if (!string.Equals(Path.GetFileName(item), item, StringComparison.Ordinal)) return null;
            return Path.Combine(storage, item);
        }

        public void RaiseChanged()
        {
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void ShowMessage(string text, string caption, MessageBoxIcon icon)
        {
            if (Headless) return;
            MessageBox.Show(text, caption, MessageBoxButtons.OK, icon);
        }

        public void Notify(string title, string text)
        {
            if (Main != null) Main.Notify(title, text);
        }

        private void RefreshFence(FenceData data)
        {
            FenceForm f;
            if (Windows.TryGetValue(data.Id, out f)) f.RefreshAfterStorageChange();
        }

        // ───────────────────────── 分区窗口 ─────────────────────────

        public void CreateWindows()
        {
            int idx = 0;
            Rectangle vs = SystemInformation.VirtualScreen;
            foreach (FenceData data in State.Fences)
            {
                Rectangle r = new Rectangle(data.X, data.Y, data.Width, data.Height);
                if (!vs.IntersectsWith(r))
                {
                    data.X = vs.Left + 80 + idx * 36;
                    data.Y = vs.Top + 80 + idx * 36;
                }
                idx++;
                FenceForm f = new FenceForm(data, this);
                Windows[data.Id] = f;
                f.Show();
                if (desktopIconsStateKnown && desktopIconsHidden)
                {
                    f.Hide();
                    fencesHiddenByDesktopIcons.Add(data.Id);
                }
            }
            StartDesktopGuard();
            SyncIconOpacityAtStartup();
        }

        // ───────────────────────── Win+D 守护：让分区留在桌面层 ─────────────────────────

        private void StartDesktopGuard()
        {
            if (Headless) return;
            if (desktopGuardHook == IntPtr.Zero)
            {
                desktopGuardProc = new Native.WinEventDelegate(OnForegroundChanged);
                desktopGuardHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero, desktopGuardProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
            }
            if (desktopSettleTimer == null)
            {
                // 不是轮询：只在收到「桌面变成前台」事件后启动一次，修正 Win+D 动画结束后的最终层序。
                desktopSettleTimer = new System.Windows.Forms.Timer();
                desktopSettleTimer.Interval = 180;
                desktopSettleTimer.Tick += OnDesktopSettleTick;
            }
            EnsureDesktopIconHook();
            SyncDesktopIconsVisibility();
        }

        private void OnDesktopSettleTick(object sender, EventArgs e)
        {
            if (desktopSettleTimer != null) desktopSettleTimer.Stop();
            IntPtr fg = Native.GetForegroundWindow();
            if (Native.IsDesktopShellWindow(fg)) PutFencesAboveDesktop(fg);
        }

        /// <summary>只订阅 Explorer 自己的窗口显示/隐藏事件；空闲时回调为零，不再定时轮询。</summary>
        private void EnsureDesktopIconHook()
        {
            if (Headless) return;
            IntPtr shell = Native.GetShellWindow();
            uint pid = 0;
            if (shell != IntPtr.Zero) Native.GetWindowThreadProcessId(shell, out pid);
            if (pid == 0) return;
            if (desktopIconHook != IntPtr.Zero && desktopIconHookPid == pid) return;
            if (desktopIconHook != IntPtr.Zero)
            {
                try { Native.UnhookWinEvent(desktopIconHook); } catch { }
                desktopIconHook = IntPtr.Zero;
            }
            desktopIconsList = Native.FindDesktopIconsList();
            if (desktopIconProc == null) desktopIconProc = new Native.WinEventDelegate(OnDesktopIconWindowEvent);
            desktopIconHook = Native.SetWinEventHook(Native.EVENT_OBJECT_SHOW, Native.EVENT_OBJECT_HIDE,
                IntPtr.Zero, desktopIconProc, pid, 0, Native.WINEVENT_OUTOFCONTEXT);
            desktopIconHookPid = pid;
        }

        /// <summary>桌面图标列表显示/隐藏时由系统回调；其它窗口的事件不处理。</summary>
        private void OnDesktopIconWindowEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (eventType != Native.EVENT_OBJECT_SHOW && eventType != Native.EVENT_OBJECT_HIDE) return;
            if (hwnd == IntPtr.Zero) return;
            if (desktopIconsList == IntPtr.Zero || !Native.IsWindow(desktopIconsList))
                desktopIconsList = Native.FindDesktopIconsList();
            if (hwnd != desktopIconsList) return;
            SyncDesktopIconsVisibility();
        }

        /// <summary>
        /// 通用联动：Lume、Fences 等工具双击隐藏桌面图标，最后都是切换 Explorer 的 SysListView32 可见性。
        /// 只在启动时、桌面图标列表显示/隐藏事件到达时读取状态；空闲不轮询。
        /// 这里只观察、不改桌面；图标被隐藏时一起藏起分区，恢复时把「被我们藏起的分区」重新显示。
        /// 找不到图标列表（比如 Explorer 正在重启）时保持现状，不误判成隐藏。
        /// </summary>
        private void SyncDesktopIconsVisibility()
        {
            IntPtr list = desktopIconsList;
            if (list == IntPtr.Zero || !Native.IsWindow(list))
            {
                list = Native.FindDesktopIconsList();
                desktopIconsList = list;
            }
            if (list == IntPtr.Zero) return;
            bool hidden = !Native.IsWindowVisible(list);
            if (desktopIconsStateKnown && hidden == desktopIconsHidden) return;
            desktopIconsStateKnown = true;
            desktopIconsHidden = hidden;
            if (hidden) HideFencesForHiddenDesktopIcons();
            else RestoreFencesAfterDesktopIcons();
        }

        private void HideFencesForHiddenDesktopIcons()
        {
            foreach (FenceForm f in Windows.Values)
            {
                try
                {
                    if (f == null || f.IsDisposed || !f.Visible) continue;
                    f.Hide();
                    fencesHiddenByDesktopIcons.Add(f.Data.Id);
                }
                catch { }
            }
        }

        private void RestoreFencesAfterDesktopIcons()
        {
            foreach (string id in new List<string>(fencesHiddenByDesktopIcons))
            {
                fencesHiddenByDesktopIcons.Remove(id);
                FenceForm f;
                if (!Windows.TryGetValue(id, out f) || f == null || f.IsDisposed) continue;
                try
                {
                    if (!f.Visible) f.Show();
                    f.SettleAboveDesktop(IntPtr.Zero);
                    f.Redraw();
                }
                catch { }
            }
        }

        private void StopDesktopGuard()
        {
            if (desktopSettleTimer != null)
            {
                try { desktopSettleTimer.Stop(); desktopSettleTimer.Dispose(); } catch { }
                desktopSettleTimer = null;
            }
            if (desktopGuardHook != IntPtr.Zero)
            {
                try { Native.UnhookWinEvent(desktopGuardHook); } catch { }
                desktopGuardHook = IntPtr.Zero;
            }
            if (desktopIconHook != IntPtr.Zero)
            {
                try { Native.UnhookWinEvent(desktopIconHook); } catch { }
                desktopIconHook = IntPtr.Zero;
            }
            desktopGuardProc = null;
            desktopIconProc = null;
            desktopIconHookPid = 0;
            desktopIconsList = IntPtr.Zero;
            fencesHiddenByDesktopIcons.Clear();
            desktopIconsStateKnown = false;
            desktopIconsHidden = false;
        }

        // ───────────────────────── 图标不透明度：只读一次，不轮询 ─────────────────────────

        private void UpdateIconOpacityVisuals()
        {
            foreach (FenceForm f in new List<FenceForm>(Windows.Values))
            {
                try { if (f != null && !f.IsDisposed) f.Redraw(); } catch { }
            }
            if (Main != null && !Main.IsDisposed)
            {
                try { Main.UpdateIconOpacityEditor(); } catch { }
            }
        }

        /// <summary>
        /// 程序启动（包括开机自启）时读一次 Wallpaper Engine 的设置，把读到的值存成自己的图标透明度。
        /// 之后不再自动刷新；读不到时沿用上次保存的值。
        /// </summary>
        public void SyncIconOpacityAtStartup()
        {
            int pct;
            string cfg;
            bool ok = IconOpacitySync.TrySync(State.WallpaperConfigPath, out pct, out cfg);
            if (ok)
            {
                iconOpacity = pct;
                State.IconOpacity = pct;
                State.WallpaperConfigPath = cfg;
                iconOpacityFromWallpaper = true;
                iconOpacityStatus = "启动时已从 Wallpaper Engine 读取一次（" + pct + "%）；之后不会自动刷新，点「同步 Wallpaper」可再读一次。";
                Save();
            }
            else
            {
                iconOpacity = State.IconOpacity.HasValue ? State.IconOpacity.Value : IconOpacitySync.FullOpacity;
                iconOpacityFromWallpaper = false;
                iconOpacityStatus = "启动时没读到 Wallpaper Engine 的设置，沿用上次的 " + iconOpacity + "%；点「同步 Wallpaper」可再试一次。";
            }
            UpdateIconOpacityVisuals();
        }

        /// <summary>控制中心的「图标透明度」滑块：改的是 PocketDesk 自己的设置，不再跟 Wallpaper Engine 联动。</summary>
        public void SetIconOpacityFromSlider(int value)
        {
            if (value < 0) value = 0;
            if (value > 100) value = 100;
            iconOpacity = value;
            State.IconOpacity = value;
            iconOpacityFromWallpaper = false;
            iconOpacityStatus = "图标透明度为手动设置的 " + value + "%（不会自动刷新）；点「同步 Wallpaper」可读取 Wallpaper Engine 当前值。";
            UpdateIconOpacityVisuals();
        }

        /// <summary>滑块松开鼠标时把当前图标透明度落盘。</summary>
        public void SaveIconOpacitySettings()
        {
            SaveWithNotice("调整图标透明度");
        }

        /// <summary>
        /// 点「同步 Wallpaper」：只读一次 Wallpaper Engine 当前的图标不透明度，成功就应用并保存；
        /// 读不到则保持当前值不变。不会留下任何刷新的定时器。
        /// </summary>
        public bool SyncIconOpacityFromWallpaper()
        {
            int pct;
            string cfg;
            bool ok = IconOpacitySync.TrySync(State.WallpaperConfigPath, out pct, out cfg);
            if (ok)
            {
                iconOpacity = pct;
                State.IconOpacity = pct;
                State.WallpaperConfigPath = cfg;
                iconOpacityFromWallpaper = true;
                iconOpacityStatus = "已从 Wallpaper Engine 同步为 " + pct + "%（只读这一次，之后不会自动刷新）。";
                SaveWithNotice("同步 Wallpaper 图标透明度");
            }
            else
            {
                iconOpacityFromWallpaper = false;
                iconOpacityStatus = "没读到 Wallpaper Engine 的图标不透明度，保持 " + iconOpacity + "% 不变；请确认它已安装并在运行时再点一次。";
            }
            UpdateIconOpacityVisuals();
            return ok;
        }

        private void OnForegroundChanged(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (eventType != Native.EVENT_SYSTEM_FOREGROUND || idObject != 0 || idChild != 0) return;
            // Explorer 重启后进程号会变：换绑图标事件，并顺手核对一次当前可见性。
            EnsureDesktopIconHook();
            SyncDesktopIconsVisibility();
            if (!Native.IsDesktopShellWindow(hwnd)) return;
            PutFencesAboveDesktop(hwnd);
            if (desktopSettleTimer != null)
            {
                desktopSettleTimer.Stop(); // 收到新事件先重置；只保留最后一次的时刻
                desktopSettleTimer.Start();
            }
        }

        /// <summary>Progman 被抬到最上面（比如按了 Win+D）后，把所有显示中的分区重新放回它上面。</summary>
        private void PutFencesAboveDesktop(IntPtr desktopHwnd)
        {
            foreach (FenceForm f in Windows.Values)
            {
                try
                {
                    if (f != null && !f.IsDisposed && f.Visible) f.SettleAboveDesktop(desktopHwnd);
                }
                catch { }
            }
        }

        private string NextAutoTitle()
        {
            string prefix = "分区 ";
            int n = 1;
            while (true)
            {
                string cand = prefix + n;
                bool used = false;
                foreach (FenceData f in State.Fences)
                    if (string.Equals(f.Title, cand, StringComparison.Ordinal)) { used = true; break; }
                if (!used) return cand;
                n++;
            }
        }

        public FenceData CreateFenceOnArea(Rectangle r)
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            int w = Math.Max(FenceForm.MinWidth, Math.Min(r.Width, vs.Width));
            int h = Math.Max(FenceForm.MinHeight, Math.Min(r.Height, vs.Height));
            int nx = Math.Max(vs.Left, Math.Min(r.X, vs.Right - w));
            int ny = Math.Max(vs.Top, Math.Min(r.Y, vs.Bottom - h));

            FenceData d = new FenceData();
            d.X = nx; d.Y = ny; d.Width = w; d.Height = h;
            d.Title = NextAutoTitle();
            d.Transparency = 55;
            d.ColorHex = Palette.DefaultHex;

            State.Fences.Add(d);
            FenceForm f = new FenceForm(d, this);
            Windows[d.Id] = f;
            f.Show();
            if (desktopIconsStateKnown && desktopIconsHidden)
            {
                f.Hide();
                fencesHiddenByDesktopIcons.Add(d.Id);
            }
            SaveWithNotice("画新分区");
            RaiseChanged();
            return d;
        }

        /// <summary>分区窗口里改了名字/颜色/透明度/锁定时调用。</summary>
        public void ApplyStyleChange(FenceData data)
        {
            SaveWithNotice("修改分区设置");
            RefreshFence(data);
            RaiseChanged();
        }

        public void ShowMain()
        {
            if (Main != null) Main.ShowMain();
        }

        public void ShowMainFor(string id)
        {
            if (Main != null) Main.ShowMainFor(id);
        }

        public void SetAllVisible(bool show)
        {
            foreach (FenceForm f in Windows.Values)
            {
                if (show)
                {
                    if (!f.Visible) f.Show();
                    f.SettleAboveDesktop(IntPtr.Zero);
                    f.Redraw();
                }
                else
                {
                    if (f.Visible) f.Hide();
                }
            }
        }

        // ───────────────────────── 画框模式 ─────────────────────────

        public void StartDraw()
        {
            if (Overlay != null)
            {
                Overlay.Activate();
                return;
            }
            bool mainVisible = Main != null && Main.Visible;
            if (mainVisible) Main.Hide();
            Overlay = new DrawOverlay(this, mainVisible);
            Overlay.Show();
        }

        public void NotifyOverlayClosed(Rectangle? picked, bool mainWasVisible)
        {
            Overlay = null;
            if (picked.HasValue)
            {
                CreateFenceOnArea(picked.Value);
                Notify("分区已创建", "右键分区可以改名字、颜色和透明度；把桌面图标拖进去就会被收好。");
            }
            else if (mainWasVisible && Main != null)
            {
                Main.ShowMain();
            }
        }

        // ───────────────────────── 图标收纳 ─────────────────────────

        private static bool IsInside(string path, string dir)
        {
            string d = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return path.StartsWith(d, StringComparison.OrdinalIgnoreCase);
        }

        public int IngestFiles(FenceForm form, string[] paths)
        {
            return IngestFiles(form.Data, form, paths);
        }

        /// <summary>把文件/文件夹移进分区的收纳目录，并登记到分区条目里。</summary>
        public int IngestFiles(FenceData data, FenceForm form, string[] paths)
        {
            if (paths == null || paths.Length == 0) return 0;
            string storage = StorageDirOf(data);
            Directory.CreateDirectory(storage);
            int ok = 0;
            List<string> errs = new List<string>();
            List<string> keptOriginals = new List<string>();

            foreach (string raw in paths)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string src = raw;
                try
                {
                    if (!PathUtil.ExistsPath(src)) continue;
                    string full = Path.GetFullPath(src);
                    if (string.Equals(full, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) continue;
                    if (IsInside(full, DataDir)) continue;

                    string trimmed = full.TrimEnd(Path.DirectorySeparatorChar);
                    string name = Path.GetFileName(trimmed);
                    if (string.IsNullOrEmpty(name)) continue;
                    if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                    bool isDir = Directory.Exists(full);
                    string destName = PathUtil.UniqueName(storage, name, isDir);
                    string dst = Path.Combine(storage, destName);
                    bool showProgress = !Headless && Application.MessageLoop
                        && !SameVolume(full, dst) && EstimateSize(full) > 64L * 1024 * 1024;
                    PathUtil.MoveOutcome outcome = PathUtil.MoveOutcome.Cancelled;
                    if (showProgress)
                    {
                        MoveProgressForm prog = new MoveProgressForm(name);
                        Exception bgErr = null;
                        System.Threading.Thread worker = new System.Threading.Thread(delegate()
                        {
                            try
                            {
                                outcome = PathUtil.MovePathWithProgress(full, dst,
                                    prog.Report, delegate { return prog.Cancelled; });
                            }
                            catch (Exception ex) { bgErr = ex; }
                        });
                        worker.IsBackground = true;
                        worker.Start();
                        try { prog.ShowDialog(form); }
                        finally { worker.Join(); prog.Dispose(); }
                        if (bgErr != null) throw bgErr;
                    }
                    else
                    {
                        outcome = PathUtil.MovePathWithProgress(full, dst, null, null);
                    }
                    if (outcome == PathUtil.MoveOutcome.Cancelled) continue;
                    data.Items.Add(destName);
                    if (outcome == PathUtil.MoveOutcome.Moved) RemoveOriginRecord(data, destName);
                    else { RememberOrigin(data, destName, full); keptOriginals.Add(destName); }
                    ok++;
                }
                catch (Exception ex)
                {
                    string nm = "";
                    try { nm = Path.GetFileName(src.TrimEnd(Path.DirectorySeparatorChar)); } catch { }
                    errs.Add(nm + "：" + ex.Message);
                }
            }

            if (ok > 0)
            {
                SaveWithNotice("收纳图标");
                if (form != null) form.RefreshAfterStorageChange();
                RaiseChanged();
            }
            if (keptOriginals.Count > 0)
            {
                ShowMessage("有 " + keptOriginals.Count + " 个图标已经收进分区了，但原件没能移走（可能被占用、权限不够，或所在位置受保护），所以原处还留着一份：\n" +
                    string.Join("\n", keptOriginals.ToArray()) + "\n\n分区里放的是独立副本，原件没动。",
                    "PocketDesk", MessageBoxIcon.Information);
            }
            if (errs.Count > 0)
            {
                ShowMessage("有 " + errs.Count + " 个没能收进来（可能被占用或没有权限）：\n" + string.Join("\n", errs.ToArray()),
                    "PocketDesk", MessageBoxIcon.Warning);
            }
            return ok;
        }

        // 只复制、未移走原件的条目：记下原件路径，还原时才知道该丢弃副本还是搬回桌面。
        private static string FindOrigin(FenceData data, string item)
        {
            if (data.CopiedItems == null) return null;
            foreach (string e in data.CopiedItems)
            {
                int bar = e.IndexOf('|');
                if (bar <= 0) continue;
                if (string.Equals(e.Substring(0, bar), item, StringComparison.OrdinalIgnoreCase))
                    return e.Substring(bar + 1);
            }
            return null;
        }

        private static void RemoveOriginRecord(FenceData data, string item)
        {
            if (data.CopiedItems == null) return;
            data.CopiedItems.RemoveAll(delegate(string e)
            {
                int bar = e.IndexOf('|');
                string nm = bar > 0 ? e.Substring(0, bar) : e;
                return string.Equals(nm, item, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static void RememberOrigin(FenceData data, string item, string fullPath)
        {
            if (data.CopiedItems == null) data.CopiedItems = new List<string>();
            RemoveOriginRecord(data, item);
            data.CopiedItems.Add(item + "|" + fullPath);
        }

        /// <summary>还回一个条目：普通条目搬回桌面；只复制进来的，原件还在就只丢掉分区里的副本。</summary>
        private void RestoreOne(FenceData data, string item)
        {
            string storage = StorageDirOf(data);
            string src = SafeItemPath(storage, item);
            if (src == null) return;
            string origin = FindOrigin(data, item);
            bool originStillThere = origin != null && PathUtil.ExistsPath(origin);
            if (PathUtil.ExistsPath(src))
            {
                if (originStillThere)
                    PathUtil.DeletePath(src);
                else
                {
                    string dstName = PathUtil.UniqueName(RestoreDir, item, Directory.Exists(src));
                    PathUtil.MovePath(src, Path.Combine(RestoreDir, dstName));
                }
            }
            data.Items.Remove(item);
            RemoveOriginRecord(data, item);
            data.RemoveIconPosition(item);
        }

        public string DisplayTitle(FenceData d)
        {
            // 只给确认弹窗一个可读的称呼，绝不写回数据；真正存着的标题哪怕是空白也保持空白。
            return string.IsNullOrWhiteSpace(d.Title) ? "（空白标题）" : d.Title;
        }

        public bool RestoreItem(FenceData data, string item)
        {
            try
            {
                RestoreOne(data, item);
                bool saved = SaveWithNotice("还原图标到桌面");
                RefreshFence(data);
                RaiseChanged();
                return saved;
            }
            catch (Exception ex)
            {
                ShowMessage("还回桌面时出错：" + ex.Message, "PocketDesk", MessageBoxIcon.Warning);
                return false;
            }
        }

        /// <summary>分区条目被拖到桌面/资源管理器后源文件已经不在：把登记项和副本记录一起清掉。</summary>
        public void NotifyItemMovedOut(FenceData data, string item)
        {
            data.Items.Remove(item);
            RemoveOriginRecord(data, item);
            data.RemoveIconPosition(item);
            SaveWithNotice("把图标移出分区");
            RefreshFence(data);
            RaiseChanged();
        }
        internal static DragOutDisposition DecideDragOut(bool sourceStillExists, DragDropEffects effect, bool returnedToOwnFence)
        {
            if (!sourceStillExists) return DragOutDisposition.MovedByTarget;
            if (effect != DragDropEffects.None && !returnedToOwnFence) return DragOutDisposition.AcceptedSourceKept;
            return DragOutDisposition.CancelledSourceKept;
        }

        /// <summary>
        /// 判定拖出结果并更新记录；这里绝不删除收纳区里的文件。
        /// DragDropEffects 只是目标意向回执，不是落盘完成证明。只有目标已经自己把原件移走
        /// （PathUtil.ExistsPath(src) 为 false）才移除条目；跨卷复制等原件仍在，保留条目并提示。
        /// </summary>
        internal DragOutDisposition FinishItemDragOut(FenceData data, string item, string src, DragDropEffects effect, bool returnedToOwnFence)
        {
            DragOutDisposition outcome = DecideDragOut(PathUtil.ExistsPath(src), effect, returnedToOwnFence);
            if (outcome == DragOutDisposition.MovedByTarget)
                NotifyItemMovedOut(data, item);
            else if (outcome == DragOutDisposition.AcceptedSourceKept)
                Notify("分区里的原件先保留", "目标已接收一份，要移走分区里这份，请右键图标选「还原到桌面」。");
            return outcome;
        }

        /// <summary>把分区里全部条目还回桌面，返回失败个数。</summary>
        public int RestoreAllItems(FenceData data)
        {
            return RestoreAllItems(data, true);
        }

        private int RestoreAllItems(FenceData data, bool notifySave)
        {
            int fail = 0;
            string firstErr = "";
            List<string> snapshot = new List<string>(data.Items);
            foreach (string item in snapshot)
            {
                try
                {
                    RestoreOne(data, item);
                }
                catch (Exception ex)
                {
                    fail++;
                    if (firstErr.Length == 0) firstErr = item + "：" + ex.Message;
                }
            }
            if (notifySave) SaveWithNotice("还原分区里的图标到桌面");
            else Save();
            RefreshFence(data);
            RaiseChanged();
            if (fail > 0)
            {
                ShowMessage("有 " + fail + " 个图标没能还回桌面，仍留在分区里。\n" + firstErr,
                    "PocketDesk", MessageBoxIcon.Warning);
            }
            return fail;
        }

        /// <summary>卸载/退出前的退路：把所有分区的条目还回桌面，清空分区并删掉空收纳目录。返回失败个数。</summary>
        public int RestoreEverythingForUninstall()
        {
            int fail = 0;
            List<FenceData> snapshot = new List<FenceData>(State.Fences);
            foreach (FenceData d in snapshot)
                fail += RestoreAllItems(d, false);
            if (fail > 0) return fail;

            foreach (FenceData d in snapshot)
            {
                FenceForm f;
                if (Windows.TryGetValue(d.Id, out f))
                {
                    Windows.Remove(d.Id);
                    try { f.Close(); f.Dispose(); } catch { }
                }
                try
                {
                    string s = StorageDirOf(d);
                    if (Directory.Exists(s) && Directory.GetFileSystemEntries(s).Length == 0)
                        Directory.Delete(s, false);
                }
                catch { }
            }
            State.Fences.Clear();
            bool saved = SaveWithNotice("还原所有分区并退出");
            RaiseChanged();
            return saved ? 0 : 1;
        }

        public void AskRestoreAll(FenceData data)
        {
            if (data.Items == null || data.Items.Count == 0) return;
            DialogResult r = MessageBox.Show(
                "把「" + DisplayTitle(data) + "」里的 " + data.Items.Count + " 个图标全部还回桌面？\n\n如果桌面已有同名文件，会自动换个名字，不会覆盖。",
                "PocketDesk", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r == DialogResult.OK) RestoreAllItems(data);
        }

        public void AskDelete(FenceForm form)
        {
            FenceData d = form.Data;
            int n = d.Items != null ? d.Items.Count : 0;
            string msg = "删除分区「" + DisplayTitle(d) + "」？";
            if (n > 0) msg += "\n\n里面的 " + n + " 个图标会还回桌面，不会丢。";
            if (MessageBox.Show(msg, "PocketDesk", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            DeleteFence(d);
        }

        public bool DeleteFence(FenceData data)
        {
            if (data.Items != null && data.Items.Count > 0)
            {
                int fail = RestoreAllItems(data, false);
                if (fail > 0) return false;
            }
            FenceForm f;
            if (Windows.TryGetValue(data.Id, out f))
            {
                Windows.Remove(data.Id);
                try { f.Close(); f.Dispose(); } catch { }
            }
            State.Fences.Remove(data);
            bool saved = SaveWithNotice("删除分区");
            try
            {
                string storage = StorageDirOf(data);
                if (Directory.Exists(storage) && Directory.GetFileSystemEntries(storage).Length == 0)
                    Directory.Delete(storage, false);
            }
            catch { }
            RaiseChanged();
            return saved;
        }

        public void RecycleItem(FenceData data, string item)
        {
            string path = SafeItemPath(StorageDirOf(data), item);
            if (path == null) return;
            if (!PathUtil.ExistsPath(path))
            {
                data.Items.Remove(item);
                RemoveOriginRecord(data, item);
                data.RemoveIconPosition(item);
                SaveWithNotice("移除已经不存在的图标记录"); RefreshFence(data); RaiseChanged();
                return;
            }
            if (Headless) return;
            string origin = FindOrigin(data, item);
            bool originKept = origin != null && PathUtil.ExistsPath(origin);
            string prompt = originKept
                ? "把「" + item + "」在分区里的副本移到回收站？\n\n原件没能移走，还在原处留着（比如公共桌面的图标，或权限不够）；这里只清掉分区里这一份。"
                : "把「" + item + "」移到回收站？\n\n只动分区里收纳的这个文件，不影响桌面上其它东西。";
            DialogResult r = MessageBox.Show(prompt, "PocketDesk", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK) return;
            try
            {
                if (Directory.Exists(path))
                    FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                else
                    FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                data.Items.Remove(item);
                RemoveOriginRecord(data, item);
                data.RemoveIconPosition(item);
                SaveWithNotice("把图标移到回收站");
                RefreshFence(data);
                RaiseChanged();
            }
            catch (Exception ex)
            {
                ShowMessage("移到回收站失败：" + ex.Message, "PocketDesk", MessageBoxIcon.Warning);
            }
        }

        public void OpenItem(FenceData data, string item)
        {
            string path = SafeItemPath(StorageDirOf(data), item);
            if (path == null) return;
            if (!PathUtil.ExistsPath(path))
            {
                ShowMessage("找不到这个图标对应的文件了。", "PocketDesk", MessageBoxIcon.Information);
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                ShowMessage("打开失败：" + ex.Message, "PocketDesk", MessageBoxIcon.Warning);
            }
        }

        public void RevealItem(FenceData data, string item)
        {
            string path = SafeItemPath(StorageDirOf(data), item);
            if (path == null) return;
            try
            {
                if (PathUtil.ExistsPath(path))
                    Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch { }
        }

        // ───────────────────────── 从桌面添加 ─────────────────────────

        public List<string> GetDesktopCandidates()
        {
            List<string> res = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] dirs = {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };
            foreach (string dir in dirs)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                string[] entries = null;
                try { entries = Directory.GetFileSystemEntries(dir); } catch { continue; }
                Array.Sort(entries, StringComparer.OrdinalIgnoreCase);
                foreach (string e in entries)
                {
                    try
                    {
                        string nm = Path.GetFileName(e);
                        if (string.Equals(nm, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        FileAttributes attr = File.GetAttributes(e);
                        if ((attr & FileAttributes.Hidden) != 0 || (attr & FileAttributes.System) != 0) continue;
                        if (seen.Add(e)) res.Add(e);
                    }
                    catch { }
                }
            }
            return res;
        }

        public void ShowAddDesktopDialog(FenceForm form)
        {
            List<string> cands = GetDesktopCandidates();
            if (cands.Count == 0)
            {
                ShowMessage("桌面上没找到可以收纳的图标。", "PocketDesk", MessageBoxIcon.Information);
                return;
            }
            using (AddDesktopDialog dlg = new AddDesktopDialog(cands))
            {
                if (dlg.ShowDialog() == DialogResult.OK && dlg.SelectedPaths.Count > 0)
                {
                    IngestFiles(form, dlg.SelectedPaths.ToArray());
                }
            }
        }

        // ───────────────────────── 退出 ─────────────────────────

        public void CloseAllWindows()
        {
            StopDesktopGuard();
            Save();
            List<string> keys = new List<string>(Windows.Keys);
            foreach (string k in keys)
            {
                try { FenceForm f = Windows[k]; f.Close(); f.Dispose(); } catch { }
            }
            Windows.Clear();
            if (Overlay != null) { try { Overlay.Close(); } catch { } Overlay = null; }
        }
    }
}
