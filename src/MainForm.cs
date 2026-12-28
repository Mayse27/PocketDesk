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

        private Label lblTitle, lblSub, lblEdit, lblName, lblTrans, lblTransVal, lblColor, lblNoSel, lblIcon, lblIconVal;
        private PillLabel lblHotkey;
        private RoundedButton btnDraw, btnRename, btnRestoreAll, btnDelete, btnRules, btnRunClassify, btnTray, btnQuit, btnSyncWallpaper, btnUninstall;
        private ListView lst;
        private TextBox txtName;
        private TrackBar trkTrans, trkIcon;
        private ComboBox cmbColor;
        private Panel pnlSwatch;
        private CheckBox chkLock, chkAutoStart, chkSnap;
        private ToolTip tip;
        private HelpBadge badgeIconSync;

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
            EnsureAutoStartDefault();
            ApplyAutoStartState();
            RefreshList();
            UpdateIconOpacityEditor();
        }

        // ───────────────────────── 界面搭建 ─────────────────────────

        private RoundedButton MakeButton(string text, int x, int y, int w, int h, ButtonVariant variant)
        {
            RoundedButton b = new RoundedButton();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.Variant = variant;
            b.Radius = 6f;
            b.Font = variant == ButtonVariant.Primary ? Ui.Font(15.5f, FontStyle.Bold) : Ui.Font(13.5f);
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
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            Text = "PocketDesk · 口袋桌面";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(680, 714);
            BackColor = Ui.PageBack;
            Font = Ui.Font(14f);
            ShowInTaskbar = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            tip = new ToolTip();
            tip.InitialDelay = 160;
            tip.AutoPopDelay = 12000;
            tip.ReshowDelay = 80;
            tip.ShowAlways = true;

            // ── 顶部标题与主操作 ──
            lblTitle = MakeLabel("PocketDesk · 口袋桌面", 22, 14, 24f, Color.FromArgb(22, 40, 60), true);
            lblSub = MakeLabel("在桌面上拖出一个框，就是一个属于自己的半透明分区。", 24, 50, 13.5f, Ui.SubInk, false);
            Controls.Add(lblTitle);
            Controls.Add(lblSub);

            HelpBadge badgeGuide = new HelpBadge(tip,
                "基本操作：\n• 把桌面或资源管理器里的文件直接拖进分区即可收纳（原文件会移入 PocketDesk Data\\storage\\）。\n• 右键分区可改名、换色、调透明度、锁定位置和大小。\n• 右键分区里的图标可打开、还原到桌面、在资源管理器中显示或移到回收站。");
            badgeGuide.Location = new Point(378, 50);
            Controls.Add(badgeGuide);

            btnDraw = MakeButton("✏  画一个新分区", 22, 82, 198, 42, ButtonVariant.Primary);
            btnDraw.Click += delegate { BeginDrawFromUi(); };
            Controls.Add(btnDraw);

            lblHotkey = new PillLabel();
            lblHotkey.Location = new Point(232, 87);
            lblHotkey.Size = new Size(426, 32);
            lblHotkey.Text = "Ctrl+Alt+N 画分区";
            Controls.Add(lblHotkey);

            // ── 卡片 1：分区列表 ──
            CardPanel cardList = new CardPanel();
            cardList.Location = new Point(22, 138);
            cardList.Size = new Size(636, 174);
            Controls.Add(cardList);

            lst = new ListView();
            lst.Location = new Point(12, 10);
            lst.Size = new Size(612, 154);
            lst.View = View.Details;
            lst.FullRowSelect = true;
            lst.HideSelection = false;
            lst.MultiSelect = false;
            lst.LabelEdit = false;
            lst.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lst.Font = Ui.Font(13.5f);
            lst.BackColor = Color.White;
            lst.BorderStyle = BorderStyle.None;
            lst.Columns.Add("分区名称", 290, HorizontalAlignment.Left);
            lst.Columns.Add("图标", 72, HorizontalAlignment.Center);
            lst.Columns.Add("背景透明度", 112, HorizontalAlignment.Center);
            lst.Columns.Add("状态", 118, HorizontalAlignment.Center);
            lst.SelectedIndexChanged += delegate { if (!loading) LoadSelectedFromList(); };
            cardList.Controls.Add(lst);

            lblNoSel = MakeLabel("还没有分区，点上方「画一个新分区」开始。", 20, 74, 13.5f, Ui.SubInk, false);
            lblNoSel.BackColor = Color.White;
            lblNoSel.Visible = false;
            cardList.Controls.Add(lblNoSel);
            lblNoSel.BringToFront();

            // ── 卡片 2：选中分区设置 ──
            CardPanel cardSelected = new CardPanel();
            cardSelected.Location = new Point(22, 326);
            cardSelected.Size = new Size(636, 156);
            Controls.Add(cardSelected);

            lblEdit = MakeLabel("选中分区", 16, 12, 14.5f, Ui.Ink, true);
            cardSelected.Controls.Add(lblEdit);

            lblName = MakeLabel("名字", 16, 48, 13.5f, Ui.SubInk, false);
            cardSelected.Controls.Add(lblName);

            txtName = new TextBox();
            txtName.Location = new Point(104, 44);
            txtName.Size = new Size(286, 28);
            txtName.Font = Ui.Font(14f);
            txtName.BorderStyle = BorderStyle.FixedSingle;
            txtName.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ApplyNameFromBox(); }
            };
            cardSelected.Controls.Add(txtName);

            btnRename = MakeButton("改名字", 398, 42, 82, 32, ButtonVariant.Secondary);
            btnRename.Click += delegate { ApplyNameFromBox(); };
            cardSelected.Controls.Add(btnRename);

            chkLock = new CheckBox();
            chkLock.Text = "锁定位置和大小";
            chkLock.AutoSize = true;
            chkLock.Location = new Point(496, 47);
            chkLock.Font = Ui.Font(13.5f);
            chkLock.ForeColor = Ui.Ink;
            chkLock.BackColor = Color.White;
            chkLock.CheckedChanged += delegate
            {
                if (loading) return;
                FenceData d = CurrentData();
                if (d == null) return;
                d.Locked = chkLock.Checked;
                manager.ApplyStyleChange(d);
            };
            cardSelected.Controls.Add(chkLock);

            lblTrans = MakeLabel("背景透明度", 16, 86, 13.5f, Ui.SubInk, false);
            cardSelected.Controls.Add(lblTrans);

            trkTrans = new TrackBar();
            trkTrans.Location = new Point(104, 78);
            trkTrans.Size = new Size(308, 36);
            trkTrans.Minimum = 0;
            trkTrans.Maximum = 100;
            trkTrans.TickFrequency = 5;
            trkTrans.SmallChange = 1;
            trkTrans.LargeChange = 5;
            trkTrans.AutoSize = false;
            trkTrans.BackColor = Color.White;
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
            cardSelected.Controls.Add(trkTrans);

            lblTransVal = new Label();
            lblTransVal.AutoSize = false;
            lblTransVal.Location = new Point(418, 86);
            lblTransVal.Size = new Size(48, 22);
            lblTransVal.TextAlign = ContentAlignment.MiddleRight;
            lblTransVal.Font = Ui.Font(13.5f);
            lblTransVal.ForeColor = Ui.Ink;
            lblTransVal.BackColor = Color.White;
            lblTransVal.Text = "55%";
            cardSelected.Controls.Add(lblTransVal);

            HelpBadge badgeTrans = new HelpBadge(tip,
                "数值越高越透明：\n• 0%：完全不透明\n• 100%：底板、边框与标题全部隐去，仅显示图标和名字（分区仍可点击、拖动和右键）。");
            badgeTrans.Location = new Point(474, 86);
            cardSelected.Controls.Add(badgeTrans);

            lblColor = MakeLabel("背景颜色", 16, 121, 13.5f, Ui.SubInk, false);
            cardSelected.Controls.Add(lblColor);

            cmbColor = new ComboBox();
            cmbColor.Location = new Point(104, 117);
            cmbColor.Size = new Size(168, 30);
            cmbColor.Font = Ui.Font(13.5f);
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
            cardSelected.Controls.Add(cmbColor);

            pnlSwatch = new Panel();
            pnlSwatch.Location = new Point(280, 120);
            pnlSwatch.Size = new Size(24, 24);
            pnlSwatch.BackColor = Palette.ColorOf(Palette.DefaultHex);
            pnlSwatch.BorderStyle = BorderStyle.FixedSingle;
            cardSelected.Controls.Add(pnlSwatch);

            btnRestoreAll = MakeButton("全部还原到桌面", 364, 115, 140, 32, ButtonVariant.Secondary);
            btnRestoreAll.Click += delegate
            {
                FenceData d = CurrentData();
                if (d != null) manager.AskRestoreAll(d);
            };
            cardSelected.Controls.Add(btnRestoreAll);

            btnDelete = MakeButton("删除分区…", 512, 115, 108, 32, ButtonVariant.Danger);
            btnDelete.Click += delegate
            {
                FenceData d = CurrentData();
                if (d == null) return;
                FenceForm f;
                if (manager.Windows.TryGetValue(d.Id, out f)) manager.AskDelete(f);
                else manager.DeleteFence(d);
            };
            cardSelected.Controls.Add(btnDelete);

            // ── 卡片 3：全局设置 ──
            CardPanel cardGlobal = new CardPanel();
            cardGlobal.Location = new Point(22, 496);
            cardGlobal.Size = new Size(636, 156);
            Controls.Add(cardGlobal);

            Label lblGlobal = MakeLabel("全局设置", 16, 12, 14.5f, Ui.Ink, true);
            cardGlobal.Controls.Add(lblGlobal);

            Label lblClassify = MakeLabel("自动分类", 16, 46, 13.5f, Ui.SubInk, false);
            cardGlobal.Controls.Add(lblClassify);

            btnRules = MakeButton("自动分类规则…", 104, 41, 136, 32, ButtonVariant.Secondary);
            btnRules.Click += delegate { new RulesForm(manager).ShowDialog(this); };
            cardGlobal.Controls.Add(btnRules);

            btnRunClassify = MakeButton("立即自动分类", 248, 41, 124, 32, ButtonVariant.Secondary);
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
            cardGlobal.Controls.Add(btnRunClassify);

            HelpBadge badgeClassify = new HelpBadge(tip,
                "按规则把桌面顶层文件收进目标分区。\n规则表默认为空、没有定时扫描；只有点击「立即自动分类」才会执行一轮，刚落盘 2 秒内的文件会先跳过。");
            badgeClassify.Location = new Point(380, 47);
            cardGlobal.Controls.Add(badgeClassify);

            lblIcon = MakeLabel("图标透明度", 16, 84, 13.5f, Ui.SubInk, false);
            cardGlobal.Controls.Add(lblIcon);

            trkIcon = new TrackBar();
            trkIcon.Location = new Point(104, 76);
            trkIcon.Size = new Size(308, 36);
            trkIcon.Minimum = 0;
            trkIcon.Maximum = 100;
            trkIcon.TickFrequency = 5;
            trkIcon.SmallChange = 1;
            trkIcon.LargeChange = 5;
            trkIcon.AutoSize = false;
            trkIcon.BackColor = Color.White;
            trkIcon.Value = Math.Max(0, Math.Min(100, manager.IconOpacity));
            trkIcon.ValueChanged += delegate
            {
                if (loading) return;
                manager.SetIconOpacityFromSlider(trkIcon.Value);
                lblIconVal.Text = trkIcon.Value + "%";
            };
            trkIcon.MouseUp += delegate { if (!loading) manager.SaveIconOpacitySettings(); };
            trkIcon.KeyUp += delegate { if (!loading) manager.SaveIconOpacitySettings(); };
            cardGlobal.Controls.Add(trkIcon);

            lblIconVal = new Label();
            lblIconVal.AutoSize = false;
            lblIconVal.Location = new Point(418, 84);
            lblIconVal.Size = new Size(48, 22);
            lblIconVal.TextAlign = ContentAlignment.MiddleRight;
            lblIconVal.Font = Ui.Font(13.5f);
            lblIconVal.ForeColor = Ui.Ink;
            lblIconVal.BackColor = Color.White;
            lblIconVal.Text = Math.Max(0, Math.Min(100, manager.IconOpacity)) + "%";
            cardGlobal.Controls.Add(lblIconVal);

            btnSyncWallpaper = MakeButton("同步 Wallpaper", 476, 78, 120, 32, ButtonVariant.Secondary);
            btnSyncWallpaper.Click += delegate { manager.SyncIconOpacityFromWallpaper(); };
            cardGlobal.Controls.Add(btnSyncWallpaper);

            badgeIconSync = new HelpBadge(tip, manager.IconOpacityStatus);
            badgeIconSync.Location = new Point(602, 85);
            cardGlobal.Controls.Add(badgeIconSync);

            Panel divider = new Panel();
            divider.Location = new Point(16, 114);
            divider.Size = new Size(604, 1);
            divider.BackColor = Color.FromArgb(234, 240, 246);
            cardGlobal.Controls.Add(divider);

            chkSnap = new CheckBox();
            chkSnap.Text = "拖动时吸附对齐";
            chkSnap.AutoSize = true;
            chkSnap.Location = new Point(16, 124);
            chkSnap.Font = Ui.Font(13.5f);
            chkSnap.ForeColor = Ui.Ink;
            chkSnap.BackColor = Color.White;
            chkSnap.Checked = manager.IconSnapEnabled;
            chkSnap.CheckedChanged += delegate
            {
                if (!loading) manager.SetIconSnap(chkSnap.Checked);
            };
            cardGlobal.Controls.Add(chkSnap);

            HelpBadge badgeSnap = new HelpBadge(tip,
                "开启后：图标按格子对齐，拖动分区靠近屏幕或其它分区边缘会自动吸附。\n关闭后：图标和分区都可以自由摆放在任意位置。");
            badgeSnap.Location = new Point(146, 124);
            cardGlobal.Controls.Add(badgeSnap);

            chkAutoStart = new CheckBox();
            chkAutoStart.Text = "开机自动启动";
            chkAutoStart.AutoSize = true;
            chkAutoStart.Location = new Point(222, 124);
            chkAutoStart.Font = Ui.Font(13.5f);
            chkAutoStart.ForeColor = Ui.Ink;
            chkAutoStart.BackColor = Color.White;
            chkAutoStart.CheckedChanged += delegate
            {
                if (!loading) SetAutoStart(chkAutoStart.Checked);
            };
            cardGlobal.Controls.Add(chkAutoStart);

            HelpBadge badgeAutoStart = new HelpBadge(tip,
                "登录后静默显示分区，不弹控制中心、不占任务栏、不留托盘图标。\n取消勾选后开机不会自动显示分区，需要手动打开 PocketDesk；收纳的文件和设置都会保留。");
            badgeAutoStart.Location = new Point(340, 124);
            cardGlobal.Controls.Add(badgeAutoStart);

            // ── 底部操作栏 ──
            btnUninstall = MakeButton("还原所有分区到桌面并退出（卸载前用）", 22, 666, 290, 34, ButtonVariant.Danger);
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

            btnTray = MakeButton("隐藏窗口", 464, 666, 102, 34, ButtonVariant.Secondary);
            btnTray.Click += delegate { HideToTray(); };
            Controls.Add(btnTray);

            btnQuit = MakeButton("退出", 574, 666, 84, 34, ButtonVariant.Secondary);
            btnQuit.Click += delegate { QuitApplication(); };
            Controls.Add(btnQuit);

            ResumeLayout(false);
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
                lblHotkey.FillColor = Ui.PillBack;
                lblHotkey.BorderColor = Ui.PillBorder;
            }
            else
            {
                lblHotkey.Text = hotkeyShowOk
                    ? "Ctrl+Alt+N 被占用 · Ctrl+Alt+" + hotkeyShowName + " 打开控制中心"
                    : "Ctrl+Alt+N 被占用 · 再次运行程序打开控制中心";
                lblHotkey.ForeColor = Color.FromArgb(176, 72, 48);
                lblHotkey.FillColor = Color.FromArgb(253, 244, 240);
                lblHotkey.BorderColor = Color.FromArgb(240, 204, 192);
            }
            lblHotkey.Invalidate();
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
            return v + "%";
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

        /// <summary>同步状态收进「同步 Wallpaper」右侧的问号提示，不占底部整行空间。</summary>
        public void UpdateIconOpacityStatus()
        {
            if (badgeIconSync == null || IsDisposed) return;
            badgeIconSync.TipText = string.IsNullOrEmpty(manager.IconOpacityStatus)
                ? "从 Wallpaper Engine 的 config.json 单次读取图标透明度；平时不轮询、不改写对方配置。"
                : manager.IconOpacityStatus;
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
            manager.SaveWithNotice("调整背景透明度");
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

        /// <summary>首次运行默认开启开机自启；主人手动取消过就不再强行写回。</summary>
        private void EnsureAutoStartDefault()
        {
            if (manager.State.AutoStartChosen || IsAutoStart()) return;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (k == null) return;
                    k.SetValue(RunKeyName, "\"" + Application.ExecutablePath + "\" --tray");
                }
            }
            catch { }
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
                manager.State.AutoStartChosen = true;
                manager.SaveWithNotice("设置开机自动启动");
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
            manager.SaveWithNotice("退出前的设置");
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
                if (tip != null) { try { tip.Dispose(); } catch { } }
                if (tray != null) { try { tray.Dispose(); } catch { } }
            }
            base.Dispose(disposing);
        }
    }
}
