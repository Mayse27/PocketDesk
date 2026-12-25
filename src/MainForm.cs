// PocketDesk · 控制中心窗口：分区列表、属性编辑与全局热键（不留托盘图标）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PocketDesk
{
    public class MainForm : Form
    {
        private readonly FenceManager manager;

        private Label lblTitle, lblSub, lblHotkey, lblEdit, lblName, lblTrans, lblTransVal, lblColor, lblHelp, lblNoSel, lblIconSync, lblIcon, lblIconVal;
        private Button btnDraw, btnRename, btnRestoreAll, btnDelete, btnRules, btnRunClassify, btnTray, btnQuit, btnSyncWallpaper, btnUninstall;
        private ListView lst;
        private TextBox txtName;
        private TrackBar trkTrans, trkIcon;
        private ComboBox cmbColor;
        private Panel pnlSwatch;
        private CheckBox chkLock, chkAutoStart, chkSnap;

        private NotifyIcon tray;

        private bool loading = false;
        private string selectedId = null;
        private bool realExit = false;
        private bool pendingDraw = false;
        private bool suppressShowOnStart = false;
        private bool hotkeyOk = false;
        private bool hotkeyShowOk = false;
        private string hotkeyShowName = null;
        private const int HOTKEY_ID = 0x5751;
        private const int HOTKEY_ID_SHOW = 0x5752;
        private const string RunKeyName = "PocketDesk";
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        private static readonly uint WM_ACTIVATE_APP = Native.RegisterWindowMessage("PocketDesk.Activate");
        private static readonly uint WM_DRAW_APP = Native.RegisterWindowMessage("PocketDesk.Draw");

        public MainForm(FenceManager mgr)
        {
            manager = mgr;
            manager.Main = this;
            manager.Changed += OnManagerChanged;

            BuildUi();
            ApplyAutoStartState();
            RefreshList();
            UpdateIconOpacityEditor();
        }

        // ───────────────────────── 界面搭建 ─────────────────────────

        private Button MakeButton(string text, int x, int y, int w, int h, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.Cursor = Cursors.Hand;
            b.Font = primary ? Ui.Font(17f, FontStyle.Bold) : Ui.Font(14.5f);
            b.UseVisualStyleBackColor = false;
            if (primary)
            {
                b.BackColor = Ui.Accent;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(56, 126, 198);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(34, 92, 152);
            }
            else
            {
                b.BackColor = Color.White;
                b.ForeColor = Ui.Ink;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = Color.FromArgb(196, 206, 216);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(236, 243, 250);
            }
            return b;
        }

        private Label MakeLabel(string text, int x, int y, float px, Color color, bool bold)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(x, y);
            l.Font = Ui.Font(px, bold ? FontStyle.Bold : FontStyle.Regular);
            l.ForeColor = color;
            l.BackColor = Color.Transparent;
            return l;
        }

        private void BuildUi()
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = "PocketDesk · 口袋桌面";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(700, 942);
            BackColor = Color.FromArgb(246, 249, 252);
            Font = Ui.Font(15f);
            ShowInTaskbar = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            lblTitle = MakeLabel("PocketDesk · 口袋桌面", 24, 16, 26f, Color.FromArgb(22, 40, 60), true);
            lblSub = MakeLabel("在桌面上拖出一个框，就是一个属于自己的半透明分区。", 26, 55, 14f, Ui.SubInk, false);
            Controls.Add(lblTitle);
            Controls.Add(lblSub);

            btnDraw = MakeButton("✏  画一个新分区", 24, 88, 224, 46, true);
            btnDraw.Click += delegate { BeginDrawFromUi(); };
            Controls.Add(btnDraw);

            lblHotkey = MakeLabel("快捷键 Ctrl+Alt+N", 264, 103, 13.5f, Ui.SubInk, false);
            Controls.Add(lblHotkey);

            lst = new ListView();
            lst.Location = new Point(24, 150);
            lst.Size = new Size(652, 212);
            lst.View = View.Details;
            lst.FullRowSelect = true;
            lst.HideSelection = false;
            lst.MultiSelect = false;
            lst.LabelEdit = false;
            lst.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lst.Font = Ui.Font(14.5f);
            lst.BackColor = Color.White;
            lst.BorderStyle = BorderStyle.FixedSingle;
            lst.Columns.Add("分区名称", 290, HorizontalAlignment.Left);
            lst.Columns.Add("图标", 66, HorizontalAlignment.Center);
            lst.Columns.Add("背景透明度", 100, HorizontalAlignment.Center);
            lst.Columns.Add("状态", 120, HorizontalAlignment.Center);
            lst.SelectedIndexChanged += delegate { if (!loading) LoadSelectedFromList(); };
            Controls.Add(lst);

            lblEdit = MakeLabel("选中分区的设置", 24, 376, 15.5f, Ui.Ink, true);
            Controls.Add(lblEdit);

            lblName = MakeLabel("名字", 24, 410, 14.5f, Ui.Ink, false);
            Controls.Add(lblName);

            txtName = new TextBox();
            txtName.Location = new Point(72, 404);
            txtName.Size = new Size(322, 32);
            txtName.Font = Ui.Font(15f);
            txtName.BorderStyle = BorderStyle.FixedSingle;
            txtName.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ApplyNameFromBox(); }
            };
            Controls.Add(txtName);

            btnRename = MakeButton("改名字", 402, 404, 88, 32, false);
            btnRename.Click += delegate { ApplyNameFromBox(); };
            Controls.Add(btnRename);

            chkLock = new CheckBox();
            chkLock.Text = "锁定位置和大小";
            chkLock.AutoSize = true;
            chkLock.Location = new Point(510, 408);
            chkLock.Font = Ui.Font(14f);
            chkLock.ForeColor = Ui.Ink;
            chkLock.BackColor = Color.Transparent;
            chkLock.CheckedChanged += delegate
            {
                if (loading) return;
                FenceData d = CurrentData();
                if (d == null) return;
                d.Locked = chkLock.Checked;
                manager.ApplyStyleChange(d);
            };
            Controls.Add(chkLock);

            lblTrans = MakeLabel("背景透明度", 24, 455, 14.5f, Ui.Ink, false);
            Controls.Add(lblTrans);

            trkTrans = new TrackBar();
            trkTrans.Location = new Point(114, 444);
            trkTrans.Size = new Size(318, 42);
            trkTrans.Minimum = 0;
            trkTrans.Maximum = 100;
            trkTrans.TickFrequency = 5;
            trkTrans.SmallChange = 1;
            trkTrans.LargeChange = 5;
            trkTrans.AutoSize = false;
            trkTrans.BackColor = Color.FromArgb(246, 249, 252);
            trkTrans.ValueChanged += delegate
            {
                if (loading) return;
                FenceData d = CurrentData();
                if (d == null) return;
                d.Transparency = trkTrans.Value;
                lblTransVal.Text = TransparencyLabel(trkTrans.Value);
                FenceForm f;
                if (manager.Windows.TryGetValue(d.Id, out f)) f.Redraw();
            };
            trkTrans.MouseUp += delegate { CommitSlider(); };
            trkTrans.KeyUp += delegate { CommitSlider(); };
            Controls.Add(trkTrans);

            lblTransVal = MakeLabel("55%   (越高越透)", 446, 455, 13.5f, Ui.Ink, false);
            Controls.Add(lblTransVal);

            lblColor = MakeLabel("背景颜色", 24, 496, 14.5f, Ui.Ink, false);
            Controls.Add(lblColor);

            cmbColor = new ComboBox();
            cmbColor.Location = new Point(114, 490);
            cmbColor.Size = new Size(178, 32);
            cmbColor.Font = Ui.Font(14.5f);
            cmbColor.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbColor.FlatStyle = FlatStyle.Flat;
            cmbColor.Items.AddRange(Palette.Names);
            cmbColor.SelectedIndexChanged += delegate
            {
                if (loading) return;
                FenceData d = CurrentData();
                if (d == null || cmbColor.SelectedIndex < 0) return;
                d.ColorHex = Palette.Hexes[cmbColor.SelectedIndex];
                pnlSwatch.BackColor = Palette.ColorOf(d.ColorHex);
                manager.ApplyStyleChange(d);
            };
            Controls.Add(cmbColor);

            pnlSwatch = new Panel();
            pnlSwatch.Location = new Point(304, 493);
            pnlSwatch.Size = new Size(24, 24);
            pnlSwatch.BackColor = Palette.ColorOf(Palette.DefaultHex);
            pnlSwatch.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(pnlSwatch);

            btnRestoreAll = MakeButton("全部还原到桌面", 24, 540, 176, 36, false);
            btnRestoreAll.Click += delegate
            {
                FenceData d = CurrentData();
                if (d != null) manager.AskRestoreAll(d);
            };
            Controls.Add(btnRestoreAll);

            btnDelete = MakeButton("删除分区…", 212, 540, 120, 36, false);
            btnDelete.Click += delegate
            {
                FenceData d = CurrentData();
                if (d == null) return;
                FenceForm f;
                if (manager.Windows.TryGetValue(d.Id, out f)) manager.AskDelete(f);
                else manager.DeleteFence(d);
            };
            Controls.Add(btnDelete);

            btnRules = MakeButton("自动分类规则…", 344, 540, 160, 36, false);
            btnRules.Click += delegate { new RulesForm(manager).ShowDialog(this); };
            Controls.Add(btnRules);

            btnRunClassify = MakeButton("立即自动分类", 516, 540, 160, 36, false);
            btnRunClassify.Click += delegate
            {
                if (manager.State.Rules == null || manager.State.Rules.Count == 0)
                {
                    MessageBox.Show("自动分类规则表还是空的，先点左边的「自动分类规则…」添几条，再回来点「立即自动分类」。", "PocketDesk");
                    return;
                }
                List<string> log = new List<string>();
                int n = Classifier.RunOnce(manager, log);
                MessageBox.Show(n == 0 ? "这一轮没有文件被搬动。" : "搬进了 " + n + " 项：\n" + string.Join("\n", log.ToArray()),
                    "分类结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            Controls.Add(btnRunClassify);
            Label lblClassifyHint = MakeLabel("自动分类：按规则收桌面文件，点一次跑一轮", 344, 580, 12.5f, Ui.Accent, true);
            Controls.Add(lblClassifyHint);

            lblIcon = MakeLabel("图标透明度", 24, 606, 14.5f, Ui.Ink, false);
            Controls.Add(lblIcon);

            trkIcon = new TrackBar();
            trkIcon.Location = new Point(114, 594);
            trkIcon.Size = new Size(318, 42);
            trkIcon.Minimum = 0;
            trkIcon.Maximum = 100;
            trkIcon.TickFrequency = 5;
            trkIcon.SmallChange = 1;
            trkIcon.LargeChange = 5;
            trkIcon.AutoSize = false;
            trkIcon.BackColor = Color.FromArgb(246, 249, 252);
            trkIcon.Value = Math.Max(0, Math.Min(100, manager.IconOpacity));
            trkIcon.ValueChanged += delegate
            {
                if (loading) return;
                manager.SetIconOpacityFromSlider(trkIcon.Value);
                lblIconVal.Text = trkIcon.Value + "%";
            };
            trkIcon.MouseUp += delegate { if (!loading) manager.SaveIconOpacitySettings(); };
            trkIcon.KeyUp += delegate { if (!loading) manager.SaveIconOpacitySettings(); };
            Controls.Add(trkIcon);

            lblIconVal = MakeLabel(Math.Max(0, Math.Min(100, manager.IconOpacity)) + "%", 446, 606, 13.5f, Ui.Ink, false);
            Controls.Add(lblIconVal);

            btnSyncWallpaper = MakeButton("同步 Wallpaper", 510, 600, 166, 36, false);
            btnSyncWallpaper.Click += delegate { manager.SyncIconOpacityFromWallpaper(); };
            Controls.Add(btnSyncWallpaper);

            lblHelp = new Label();
            lblHelp.AutoSize = false;
            lblHelp.Location = new Point(24, 660);
            lblHelp.Size = new Size(652, 62);
            lblHelp.Font = Ui.Font(13f);
            lblHelp.ForeColor = Ui.SubInk;
            lblHelp.Text = "右键分区可改名字、颜色、透明度和锁定。把桌面图标直接拖进分区就会收进来（文件从原位置移入本工具的数据目录）；右键分区里的图标可以打开、还原到桌面或移到回收站。";
            Controls.Add(lblHelp);

            chkSnap = new CheckBox();
            chkSnap.Text = "拖动时吸附对齐（图标按格子对齐，分区靠边吸附；关掉后图标和分区都能自由摆放）";
            chkSnap.AutoSize = true;
            chkSnap.Location = new Point(24, 744);
            chkSnap.Font = Ui.Font(14f);
            chkSnap.ForeColor = Ui.Ink;
            chkSnap.BackColor = Color.Transparent;
            chkSnap.Checked = manager.IconSnapEnabled;
            chkSnap.CheckedChanged += delegate
            {
                if (!loading) manager.SetIconSnap(chkSnap.Checked);
            };
            Controls.Add(chkSnap);

            chkAutoStart = new CheckBox();
            chkAutoStart.Text = "开机自动启动（登录后自动显示分区）";
            chkAutoStart.AutoSize = true;
            chkAutoStart.Location = new Point(24, 788);
            chkAutoStart.Font = Ui.Font(14f);
            chkAutoStart.ForeColor = Ui.Ink;
            chkAutoStart.BackColor = Color.Transparent;
            chkAutoStart.CheckedChanged += delegate
            {
                if (!loading) SetAutoStart(chkAutoStart.Checked);
            };
            Controls.Add(chkAutoStart);

            Label lblAutoStartHint = MakeLabel("取消后开机不会自动显示分区，要手动打开 PocketDesk；收纳的文件和设置都还在。", 24, 818, 12.5f, Ui.SubInk, false);
            Controls.Add(lblAutoStartHint);

            btnTray = MakeButton("隐藏窗口", 470, 780, 106, 36, false);
            btnTray.Click += delegate { HideToTray(); };
            Controls.Add(btnTray);

            btnQuit = MakeButton("退出", 584, 780, 92, 36, false);
            btnQuit.Click += delegate { QuitApplication(); };
            Controls.Add(btnQuit);

            btnUninstall = MakeButton("还原所有分区到桌面并退出（卸载前用）", 24, 850, 652, 36, false);
            btnUninstall.Click += delegate
            {
                int total = 0;
                foreach (FenceData d in manager.State.Fences) total += d.Items.Count;
                DialogResult r = MessageBox.Show(
                    "会把所有分区里收着的文件（共 " + total + " 项）搬回桌面，然后清空分区并退出。\n" +
                    "文件多或体积大时可能要等一会儿，确认继续吗？",
                    "PocketDesk 卸载准备", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                if (r != DialogResult.OK) return;
                if (manager.RestoreEverythingForUninstall() == 0) QuitApplication();
            };
            Controls.Add(btnUninstall);

            lblNoSel = MakeLabel("还没有分区，点左边的按钮画一个。", 264, 124, 13.5f, Ui.SubInk, false);
            lblNoSel.Visible = false;
            Controls.Add(lblNoSel);

            lblIconSync = MakeLabel("", 24, 896, 12.5f, Ui.SubInk, false);
            Controls.Add(lblIconSync);
        }

        // ───────────────────────── 热键 / 单实例消息 ─────────────────────────

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetProp(Handle, "PocketDeskControlCenter", new IntPtr(1));
            hotkeyOk = Native.RegisterHotKey(Handle, HOTKEY_ID, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.N);
            hotkeyShowOk = false;
            hotkeyShowName = null;
            Keys[] showKeys = new Keys[] { Keys.M, Keys.W, Keys.F, Keys.C, Keys.H, Keys.J, Keys.T, Keys.E, Keys.G };
            foreach (Keys k in showKeys)
            {
                if (Native.RegisterHotKey(Handle, HOTKEY_ID_SHOW, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)k))
                {
                    hotkeyShowOk = true;
                    hotkeyShowName = k.ToString();
                    break;
                }
            }
            UpdateHotkeyHint();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (hotkeyOk)
            {
                Native.UnregisterHotKey(Handle, HOTKEY_ID);
                hotkeyOk = false;
            }
            if (hotkeyShowOk)
            {
                Native.UnregisterHotKey(Handle, HOTKEY_ID_SHOW);
                hotkeyShowOk = false;
            }
            base.OnHandleDestroyed(e);
        }

        private void UpdateHotkeyHint()
        {
            if (lblHotkey == null) return;
            if (hotkeyOk)
            {
                lblHotkey.Text = hotkeyShowOk
                    ? "Ctrl+Alt+N 画分区 · Ctrl+Alt+" + hotkeyShowName + " 控制中心"
                    : "Ctrl+Alt+N 画分区 · 再次运行程序打开控制中心";
                lblHotkey.ForeColor = Ui.SubInk;
            }
            else
            {
                lblHotkey.Text = hotkeyShowOk
                    ? "Ctrl+Alt+N 被占用了，点左边按钮画框；Ctrl+Alt+" + hotkeyShowName + " 打开控制中心"
                    : "Ctrl+Alt+N 被占用了，点左边按钮画框；再次运行程序打开控制中心";
                lblHotkey.ForeColor = Color.FromArgb(176, 72, 48);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                if (manager.Overlay == null) BeginDrawFromUi();
                return;
            }
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID_SHOW)
            {
                ShowMain();
                return;
            }
            if (m.Msg != 0 && WM_ACTIVATE_APP != 0 && (m.Msg == (int)WM_ACTIVATE_APP || m.Msg == (int)WM_DRAW_APP))
            {
                if (m.Msg == (int)WM_DRAW_APP) BeginDrawFromUi();
                else ShowMain();
                return;
            }
            base.WndProc(ref m);
        }

        // ───────────────────────── 显示 / 隐藏 ─────────────────────────

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (pendingDraw)
            {
                pendingDraw = false;
                BeginDrawFromUi();
            }
        }

        // 登录自启动用：不显示控制中心、不占任务栏、不留托盘图标，只留桌面上的分区。
        public void StartHiddenInTray()
        {
            suppressShowOnStart = true;
        }

        // 关键：静默启动时直接不显示窗体（仍创建句柄），不要把窗口最小化到屏幕外再 Hide，否则之后叫不回来。
        protected override void SetVisibleCore(bool value)
        {
            if (suppressShowOnStart)
            {
                suppressShowOnStart = false;
                if (!IsHandleCreated) CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        public void BeginDrawOnShown()
        {
            pendingDraw = true;
        }

        public void BeginDrawFromUi()
        {
            if (manager.Overlay != null) return;
            manager.StartDraw();
        }

        public void ShowMain()
        {
            if (IsDisposed) return;
            if (!IsHandleCreated) CreateHandle();
            Native.ShowWindow(Handle, 5);
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!Visible) Show();
            Activate();
            BringToFront();
            RefreshList();
        }

        public void ShowMainFor(string id)
        {
            if (!string.IsNullOrEmpty(id)) selectedId = id;
            ShowMain();
            RefreshList();
        }

        private void HideToTray()
        {
            Hide();
        }

        public void Notify(string title, string text)
        {
            if (tray == null) return;
            try { tray.ShowBalloonTip(2600, title, text, ToolTipIcon.Info); }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!realExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnFormClosing(e);
        }

        // ───────────────────────── 列表与编辑区 ─────────────────────────

        private FenceData CurrentData()
        {
            if (selectedId == null) return null;
            foreach (FenceData d in manager.State.Fences)
                if (d.Id == selectedId) return d;
            return null;
        }

        private static string TransparencyLabel(int v)
        {
            if (v >= 100) return "100%   仅显示图标";
            if (v <= 0) return "0%   完全不透明";
            return v + "%   (越高越透)";
        }

        private void OnManagerChanged(object sender, EventArgs e)
        {
            RefreshList();
        }

        public void RefreshList()
        {
            if (IsDisposed || lst == null) return;
            loading = true;
            try
            {
                if (chkSnap != null) chkSnap.Checked = manager.IconSnapEnabled;
                lst.BeginUpdate();
                lst.Items.Clear();
                int selIndex = -1, idx = 0;
                foreach (FenceData d in manager.State.Fences)
                {
                    // 列表里也照实显示：空白标题就留空，不冒充成一个名字
                    ListViewItem it = new ListViewItem(d.Title ?? "");
                    it.Tag = d.Id;
                    it.SubItems.Add((d.Items != null ? d.Items.Count : 0).ToString());
                    it.SubItems.Add(d.Transparency + "%");
                    it.SubItems.Add((d.Locked ? "已锁定" : "可移动") + (d.Collapsed ? " · 已收起" : ""));
                    lst.Items.Add(it);
                    if (d.Id == selectedId) selIndex = idx;
                    idx++;
                }
                lst.EndUpdate();
                if (selIndex < 0 && lst.Items.Count > 0) selIndex = 0;
                if (selIndex >= 0 && selIndex < lst.Items.Count)
                {
                    lst.Items[selIndex].Selected = true;
                    lst.Items[selIndex].Focused = true;
                    selectedId = (string)lst.Items[selIndex].Tag;
                    lst.EnsureVisible(selIndex);
                }
                else
                {
                    selectedId = null;
                }
                lblNoSel.Visible = lst.Items.Count == 0;
            }
            finally
            {
                loading = false;
            }
            LoadSelectedFromList();
        }

        /// <summary>把图标透明度滑块的当前位置和数值同步到控制中心（启动读完、点按钮、手动拖动后都会调用）。</summary>
        public void UpdateIconOpacityEditor()
        {
            if (IsDisposed || trkIcon == null) return;
            loading = true;
            try
            {
                int v = Math.Max(0, Math.Min(100, manager.IconOpacity));
                trkIcon.Value = v;
                lblIconVal.Text = v + "%";
            }
            finally { loading = false; }
            UpdateIconOpacityStatus();
        }

        /// <summary>控制中心底部的一行状态：启动时读没读到、有没有手动改、按钮同步的结果。</summary>
        public void UpdateIconOpacityStatus()
        {
            if (lblIconSync == null || IsDisposed) return;
            lblIconSync.Text = manager.IconOpacityStatus;
            lblIconSync.ForeColor = manager.IconOpacityFromWallpaper ? Ui.Ink : Ui.SubInk;
        }

        private void LoadSelectedFromList()
        {
            if (loading) return;
            if (lst.SelectedItems.Count == 0)
            {
                selectedId = null;
                loading = true;
                try
                {
                    txtName.Text = "";
                    trkTrans.Value = 55;
                    lblTransVal.Text = "—";
                    cmbColor.SelectedIndex = 0;
                    chkLock.Checked = false;
                    pnlSwatch.BackColor = Palette.ColorOf(Palette.DefaultHex);
                    SetEditorEnabled(false);
                }
                finally { loading = false; }
                return;
            }
            selectedId = (string)lst.SelectedItems[0].Tag;
            FenceData d = CurrentData();
            loading = true;
            try
            {
                if (d == null) { SetEditorEnabled(false); return; }
                SetEditorEnabled(true);
                txtName.Text = d.Title ?? "";
                int t = Math.Max(trkTrans.Minimum, Math.Min(trkTrans.Maximum, d.Transparency));
                trkTrans.Value = t;
                lblTransVal.Text = TransparencyLabel(d.Transparency);
                cmbColor.SelectedIndex = Palette.IndexOf(d.ColorHex);
                pnlSwatch.BackColor = Palette.ColorOf(d.ColorHex);
                chkLock.Checked = d.Locked;
            }
            finally { loading = false; }
        }

        private void SetEditorEnabled(bool on)
        {
            txtName.Enabled = on;
            btnRename.Enabled = on;
            trkTrans.Enabled = on;
            cmbColor.Enabled = on;
            chkLock.Enabled = on;
            btnRestoreAll.Enabled = on;
            btnDelete.Enabled = on;
        }

        private void ApplyNameFromBox()
        {
            FenceData d = CurrentData();
            if (d == null) return;
            // 留空或纯空白都允许，原样保存，方便用户故意不要标题
            string t = txtName.Text ?? "";
            if (t.Length > 48) t = t.Substring(0, 48);
            if (t == d.Title) { txtName.Text = t; return; }
            d.Title = t;
            manager.ApplyStyleChange(d);
        }

        private void CommitSlider()
        {
            if (loading) return;
            FenceData d = CurrentData();
            if (d == null) return;
            manager.Save();
            manager.RaiseChanged();
        }

        private void ResetEditorIfNeeded()
        {
            // FenceManager.AskDelete 之后 Changed 会调用 RefreshList；这里只是占位保持对称。
        }

        // ───────────────────────── 开机启动 ─────────────────────────

        private bool IsAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (k == null) return false;
                    object v = k.GetValue(RunKeyName);
                    if (v == null) return false;
                    return v.ToString().IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        private void ApplyAutoStartState()
        {
            loading = true;
            try { chkAutoStart.Checked = IsAutoStart(); }
            finally { loading = false; }
        }

        private void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (k == null)
                    {
                        MessageBox.Show(this, "设置开机启动失败：找不到自启动注册表项。", "PocketDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        ApplyAutoStartState();
                        return;
                    }
                    if (on) k.SetValue(RunKeyName, "\"" + Application.ExecutablePath + "\" --tray");
                    else
                    {
                        try { k.DeleteValue(RunKeyName, false); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "设置开机启动失败：" + ex.Message, "PocketDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                ApplyAutoStartState();
            }
        }

        // ───────────────────────── 退出 ─────────────────────────

        public void QuitApplication()
        {
            if (realExit) return;
            realExit = true;
            try { manager.Save(); } catch { }
            try
            {
                if (tray != null)
                {
                    tray.Visible = false;
                    tray.Dispose();
                    tray = null;
                }
            }
            catch { }
            try { manager.CloseAllWindows(); } catch { }
            Close();
            Application.Exit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                manager.Changed -= OnManagerChanged;
                if (tray != null) { try { tray.Dispose(); } catch { } }
            }
            base.Dispose(disposing);
        }
    }
}
