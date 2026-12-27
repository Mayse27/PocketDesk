// PocketDesk · 桌面分区窗口：分层半透明背景、图标收纳、拖拽与缩放手势
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Automation.Provider;
using System.Windows.Forms;

namespace PocketDesk
{
    public class FenceForm : Form
    {
        public const int TitleHeight = IconLayoutEngine.TitleHeight;
        public const int GridTop = IconLayoutEngine.GridTop;
        public const int MinWidth = 160;
        public const int MinHeight = 170;
        private const int CellW = IconLayoutEngine.CellW;
        private const int CellH = IconLayoutEngine.CellH;
        private const int IconPx = 72;
        private const int LabelH = 28;
        private const int PadX = IconLayoutEngine.PadX;
        private const float Radius = 14f;
        private const int SnapDistance = 10;

        private enum DragMode { None, Move, ResizeE, ResizeW, ResizeS, ResizeN, ResizeSE, ResizeSW, ResizeNE, ResizeNW, Item }

        private sealed class HitRect
        {
            public string FileName;
            public Rectangle Rect;
        }

        public FenceData Data;
        private FenceManager manager;

        // 窗口几何（物理屏幕像素），由我们自己管理，和 UpdateLayeredWindow 保持同步
        private int x, y, w, h;

        private LayeredCanvas canvas;
        private DragMode mode = DragMode.None;
        private int startCursorX, startCursorY, startX, startY, startW, startH;
        private int hoverIndex = -1;
        private bool hover = false;
        private bool dragOver = false;
        private int pressItemIndex = -1;
        private ContextMenuStrip menu;
        private Native.MouseHookDelegate menuMouseHookProc;
        private IntPtr menuMouseHook = IntPtr.Zero;
        private Point itemDragStart;
        private bool draggingOut = false;
        private string dragIconName = null;
        private Rectangle dragIconStartRect = Rectangle.Empty;
        private Rectangle dragPreviewRect = Rectangle.Empty;
        private string dragSwapName = null;
        // 自家拖拽只在同进程的 DoDragDrop 嵌套消息循环里生效，不往剪贴板/拖动数据里塞私有格式。
        private static int ownDragDepth;
        private bool ownDragReturnSeen = false;
        private int dragGrabDX = 0, dragGrabDY = 0;
        private readonly List<HitRect> hits = new List<HitRect>();
        // 虚拟列表：只缓存并绘制当前页可见项，磁盘存在性检查按冷却期节流，悬停/拖动重绘不反复 stat
        private readonly List<string> visibleCache = new List<string>();
        private string visibleSignature = null;
        private DateTime visibleCheckedAt = DateTime.MinValue;
        private const int VisibleCheckCooldownMs = 1200;
        private const int MaxIconCache = 256;
        private FenceUiaProvider uiaProvider;
        private string uiaTitle = null;
        private Dictionary<string, Bitmap> iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Bitmap> labelCache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
        private int labelCacheOpacity = -1;
        private readonly Font titleFont, hintFont, smallFont;
        // 图标多页时的页码与翻页按钮（DrawTo 里重算）
        private int page = 0;
        private int lastPageCount = 1;
        private Rectangle rectPrev = Rectangle.Empty;
        private Rectangle rectNext = Rectangle.Empty;
        private bool ghostRegionSet = false;
        private int ghostRegionW = 0, ghostRegionH = 0;

        public FenceForm(FenceData data, FenceManager mgr)
        {
            manager = mgr;
            Data = data;

            titleFont = Ui.Font(16f, FontStyle.Bold);
            hintFont = Ui.Font(14f);
            smallFont = Ui.Font(11.5f);

            x = data.X; y = data.Y;
            w = Math.Max(MinWidth, data.Width);
            h = data.Collapsed ? TitleHeight : Math.Max(MinHeight, data.Height);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(x, y, w, h);
            Text = "PocketDesk 分区";
            BackColor = Color.FromArgb(30, 34, 44);
            AllowDrop = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            MouseDown += OnWndMouseDown;
            MouseMove += OnWndMouseMove;
            MouseUp += OnWndMouseUp;
            MouseLeave += OnWndMouseLeave;
            MouseWheel += OnWndMouseWheel;
            DragEnter += OnWndDragEnter;
            DragOver += OnWndDragOver;
            DragLeave += OnWndDragLeave;
            DragDrop += OnWndDragDrop;

            // 旧版留下的固定坐标（没有网格记录）或尺寸变了：按当前大小重排一次，后面的页也会自动补进来。
            try
            {
                bool startupLayoutChanged = NormalizePinnedLayoutIfNeeded();
                // 也修复旧版删除图标后没补齐留下的空洞；用户自己拖到空格留出的排布会带 IconLayoutCustom，不在这里动。
                if (!startupLayoutChanged && Data.HasIconPositions && manager.IconSnapEnabled && !Data.Collapsed
                    && !Data.IconLayoutCustom)
                {
                    List<string> startupVisible = VisibleItemNames();
                    startupLayoutChanged = IconLayoutEngine.CompactAfterRemoval(Data, startupVisible,
                        Math.Max(MinWidth, w), Math.Max(MinHeight, h), true, false);
                }
                if (startupLayoutChanged) manager.Save();
            }
            catch { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Redraw();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SendToBottom();
            Redraw();
        }

        private void SendToBottom()
        {
            SettleAboveDesktop(IntPtr.Zero);
        }

        /// <summary>
        /// 把分区放回桌面层：紧挨在 Progman（桌面的承载窗口）之上、所有普通窗口之下。
        /// Win+D 会把 Progman 抬到最上面；收到桌面重新前台的通知时再这样放一次，分区就回到可见的桌面层。
        /// 经验：SetWindowPos 的 hWndInsertAfter 传入某个窗口时，是插在它下面；
        /// 所以要用 Progman 上面紧邻的那个窗口当锚点。Progman 上面只剩 topmost 窗口时走 topmost→notopmost。
        /// </summary>
        public void SettleAboveDesktop(IntPtr desktopHwnd)
        {
            if (IsDisposed || !IsHandleCreated) return;
            IntPtr anchor = Native.FindWindow("Progman", null);
            if (anchor == IntPtr.Zero) anchor = desktopHwnd;
            uint flags = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
            if (anchor == IntPtr.Zero)
            {
                Native.SetWindowPos(Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, flags);
                return;
            }
            IntPtr above = Native.GetWindow(anchor, Native.GW_HWNDPREV);
            if (above != IntPtr.Zero && !Native.IsTopmostWindow(above))
            {
                // 插在 above 下面 → 正好落在 above 与 Progman 之间，也就是桌面正上方、普通窗口下面
                Native.SetWindowPos(Handle, above, 0, 0, 0, 0, flags);
                return;
            }
            // Progman 上面只剩 topmost 窗口（比如任务栏/托盘）：先当 topmost，再降回普通层，成为普通层里最高的那个
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, flags);
            Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, flags);
        }

        public string StorageDir
        {
            get { return manager.StorageDirOf(Data); }
        }

        // ───────────────────────── 绘制 ─────────────────────────

        public void RefreshAfterStorageChange()
        {
            foreach (Bitmap b in iconCache.Values) { try { b.Dispose(); } catch { } }
            iconCache.Clear();
            visibleSignature = null;
            visibleCheckedAt = DateTime.MinValue;
            bool layoutChanged = false;
            if (Data.HasIconPositions)
            {
                List<string> visible = VisibleItemNames();
                // 吸附模式下的位置是紧凑网格：删掉、还回、拖出或回收图标后，后面的图标要立刻补位。
                // 自由摆放（关闭吸附）保留用户手动放置的位置，不自动挪动。
                layoutChanged = IconLayoutEngine.CompactAfterRemoval(Data, visible,
                    Math.Max(MinWidth, w), Math.Max(MinHeight, h), manager.IconSnapEnabled, Data.Collapsed);
                if (!layoutChanged) layoutChanged = AssignMissingIconPositions();
            }
            if (layoutChanged) manager.Save();
            Redraw();
        }

        private string ComputeItemsSignature()
        {
            string dir = StorageDir;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            if (Data.Items != null)
            {
                foreach (string n in Data.Items)
                {
                    string p = Path.Combine(dir, n);
                    sb.Append(n).Append('|');
                    try
                    {
                        if (Directory.Exists(p)) sb.Append("D");
                        else if (File.Exists(p)) sb.Append(new FileInfo(p).Length).Append('@').Append(File.GetLastWriteTimeUtc(p).Ticks);
                    }
                    catch { }
                    sb.Append(';');
                }
            }
            return sb.ToString();
        }

        /// <summary>用当前数据重绘并更新分层窗口（大小/位置都可能变化）。</summary>
        public void Redraw()
        {
            if (!IsHandleCreated) return;
            string title = "PocketDesk 分区：" + (Data.Title ?? "");
            if (title != uiaTitle) { uiaTitle = title; Text = title; }
            int nw = Math.Max(MinWidth, w);
            int nh = Data.Collapsed ? TitleHeight : Math.Max(MinHeight, h);
            if (nw != w || nh != h)
            {
                w = nw; h = nh;
                Data.Width = w;
                if (!Data.Collapsed) Data.Height = h;
            }

            try
            {
                // 尺寸不变就复用同一块 DIB，悬停/拖动时不再反复创建 GDI 对象
                LayeredCanvas c = canvas;
                if (c == null || c.Width != w || c.Height != h)
                {
                    LayeredCanvas old = c;
                    c = new LayeredCanvas(w, h);
                    canvas = c;
                    if (old != null) old.Dispose();
                }
                DrawTo(c.G, w, h);
                c.Present(Handle, x, y);
                UpdateHitRegion(nw, nh);
            }
            catch
            {
                if (canvas != null) canvas.Present(Handle, x, y);
            }
        }

        /// <summary>
        /// 100% 透明（只显示图标）时，窗口的大部分像素 alpha 是 0，Windows 默认会让鼠标穿过去。
        /// 给整个分区矩形设一个显式窗口区域，鼠标落在框内任何位置都先命中分区，右键/拖动才可用。
        /// </summary>
        private void UpdateHitRegion(int rw, int rh)
        {
            if (Data.BackgroundAlpha == 0)
            {
                if (ghostRegionSet && ghostRegionW == rw && ghostRegionH == rh) return;
                IntPtr rgn = Native.CreateRectRgn(0, 0, rw, rh);
                if (rgn == IntPtr.Zero) return;
                if (Native.SetWindowRgn(Handle, rgn, true) != 0)
                {
                    ghostRegionSet = true;
                    ghostRegionW = rw;
                    ghostRegionH = rh;
                }
                else
                {
                    Native.DeleteObject(rgn);
                }
            }
            else if (ghostRegionSet)
            {
                Native.SetWindowRgn(Handle, IntPtr.Zero, true);
                ghostRegionSet = false;
                ghostRegionW = 0;
                ghostRegionH = 0;
            }
        }

        private void PresentOnly()
        {
            if (canvas == null) { Redraw(); return; }
            canvas.Present(Handle, x, y);
        }

        private Bitmap GetItemIcon(string fileName)
        {
            Bitmap bmp;
            if (iconCache.TryGetValue(fileName, out bmp)) return bmp;
            bmp = IconUtil.GetIcon(Path.Combine(StorageDir, fileName), IconPx);
            if (iconCache.Count >= MaxIconCache)
            {
                int drop = MaxIconCache / 2;
                List<string> keys = new List<string>(iconCache.Keys);
                for (int i = 0; i < drop && i < keys.Count; i++)
                {
                    try { iconCache[keys[i]].Dispose(); } catch { }
                    iconCache.Remove(keys[i]);
                }
            }
            iconCache[fileName] = bmp;
            return bmp;
        }

        /// <summary>按 Wallpaper Engine 的图标不透明度绘制图标；透明底保持不变，只整体乘 alpha。</summary>
        private static void DrawItemBitmap(Graphics g, Bitmap bmp, Rectangle dest, float opacity)
        {
            if (bmp == null) return;
            if (opacity >= 0.999f) { g.DrawImage(bmp, dest); return; }
            if (opacity <= 0.001f) return;
            ColorMatrix cm = new ColorMatrix();
            cm.Matrix00 = 1f; cm.Matrix11 = 1f; cm.Matrix22 = 1f;
            cm.Matrix33 = opacity; cm.Matrix44 = 1f;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                g.DrawImage(bmp, dest, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
            }
        }

        private static string DisplayNameOf(string fileName, bool isDir)
        {
            if (isDir) return fileName;
            string stem = Path.GetFileNameWithoutExtension(fileName);
            return string.IsNullOrEmpty(stem) ? fileName : stem;
        }

        private void DrawTo(Graphics g, int cw, int ch)
        {
            g.Clear(Color.Transparent);
            hits.Clear();
            rectPrev = Rectangle.Empty;
            rectNext = Rectangle.Empty;
            lastPageCount = 1;
            bool collapsed = Data.Collapsed;

            Color bg = Palette.ColorOf(Data.ColorHex);
            Color fg = Palette.ForeColorOf(bg);
            int alpha = Data.BackgroundAlpha;
            bool active = mode != DragMode.None || dragOver;

            // 100%：背景、标题、边框、手柄、翻页条全都不画，只留图标。
            if (alpha == 0)
            {
                DrawGhostItems(g, cw, ch);
                return;
            }

            RectangleF frame = new RectangleF(1f, 1f, cw - 2f, ch - 2f);
            using (GraphicsPath path = DrawUtil.RoundRect(frame, Radius))
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(alpha, bg)))
                    g.FillPath(sb, path);

                // 标题条淡淡提亮
                GraphicsState st = g.Save();
                g.SetClip(path);
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(20, 255, 255, 255)))
                    g.FillRectangle(tb, 0, 0, cw, TitleHeight);
                g.Restore(st);

                using (Pen div = new Pen(Color.FromArgb(36, 255, 255, 255), 1f))
                    g.DrawLine(div, 14f, TitleHeight - 1f, cw - 14f, TitleHeight - 1f);

                Color edge = active ? Color.FromArgb(235, 128, 222, 255)
                    : (hover ? Color.FromArgb(115, 255, 255, 255) : Color.FromArgb(62, 255, 255, 255));
                using (Pen p = new Pen(edge, active ? 2.2f : 1.2f))
                    g.DrawPath(p, path);
            }

            int itemCount = Data.Items != null ? Data.Items.Count : 0;
            bool showBadge = collapsed && itemCount > 0;
            float chevX = Data.Locked ? cw - 62f : cw - 30f;
            float reserve = Data.Locked ? 78f : 48f;
            if (showBadge) reserve += 86f;

            // 标题：空字符串或纯空白都照用户的意思留白，不拿占位名顶上去
            string title = Data.Title ?? "";
            if (title.Length > 0)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(248, fg)))
                using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                {
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Alignment = StringAlignment.Near;
                    g.DrawString(title, titleFont, b, new RectangleF(14f, 0f, Math.Max(10f, cw - 14f - reserve), TitleHeight), sf);
                }
            }

            // 收起时在标题栏右侧显示图标数量
            if (showBadge)
            {
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Far;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(190, fg)))
                        g.DrawString(itemCount + " 个图标", smallFont, b, new RectangleF(chevX - 98f, 0f, 86f, TitleHeight), sf);
                }
            }

            // 收起 / 展开的小箭头（双击标题栏或右键菜单切换）
            using (Pen cp = new Pen(Color.FromArgb(185, fg), 1.8f))
            {
                cp.StartCap = LineCap.Round;
                cp.EndCap = LineCap.Round;
                float cy0 = TitleHeight / 2f;
                if (collapsed)
                {
                    g.DrawLine(cp, chevX - 5f, cy0 - 2f, chevX, cy0 + 3f);
                    g.DrawLine(cp, chevX, cy0 + 3f, chevX + 5f, cy0 - 2f);
                }
                else
                {
                    g.DrawLine(cp, chevX - 5f, cy0 + 2f, chevX, cy0 - 3f);
                    g.DrawLine(cp, chevX, cy0 - 3f, chevX + 5f, cy0 + 2f);
                }
            }

            // 小锁
            if (Data.Locked)
            {
                float lx = cw - 34f, ly = 15f;
                using (Pen pen = new Pen(Color.FromArgb(180, fg), 1.7f))
                {
                    g.DrawArc(pen, lx + 3f, ly, 10f, 12f, 180f, 180f);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(210, fg)))
                using (GraphicsPath lp = DrawUtil.RoundRect(new RectangleF(lx, ly + 7f, 16f, 11f), 2.5f))
                {
                    g.FillPath(b, lp);
                }
            }

            if (collapsed)
            {
                // 收起状态只画标题栏（和展开箭头），不画图标网格
            }
            else
            {
            // 图标网格（自动排列或按保存的位置摆放）
            List<string> visible = VisibleItemNames();
            List<HitRect> slots = LayoutIconSlots(cw, ch, visible);

            if (visible.Count == 0)
            {
                if (ch - TitleHeight >= 56)
                {
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        sf.FormatFlags |= StringFormatFlags.NoWrap;
                        RectangleF area = new RectangleF(8f, TitleHeight + 2f, cw - 16f, ch - TitleHeight - 10f);
                        if (dragOver)
                        {
                            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 214, 244, 255)))
                                g.DrawString("松手就收进来", hintFont, b, area, sf);
                        }
                        else
                        {
                            using (SolidBrush b = new SolidBrush(Color.FromArgb(160, fg)))
                                g.DrawString("把图标拖进来", hintFont, b, new RectangleF(area.X, area.Y - 12f, area.Width, area.Height), sf);
                            if (ch - TitleHeight >= 84)
                            {
                                using (SolidBrush b = new SolidBrush(Color.FromArgb(120, fg)))
                                using (Font f2 = Ui.Font(12.5f))
                                    g.DrawString("或右键 → 添加桌面图标", f2, b, new RectangleF(area.X, area.Y + 16f, area.Width, area.Height), sf);
                            }
                        }
                    }
                }
            }
            else
            {
                int totalPages = lastPageCount;
                float iconFade = manager.IconOpacity / 100f;
                foreach (HitRect slot in slots)
                {
                    string name = slot.FileName;
                    Rectangle cell = slot.Rect;
                    hits.Add(slot);
                    int k = hits.Count - 1;

                    bool isDir = Directory.Exists(Path.Combine(StorageDir, name));
                    string disp = DisplayNameOf(name, isDir);

                    if (k == hoverIndex || k == pressItemIndex)
                    {
                        using (SolidBrush hb = new SolidBrush(Color.FromArgb(k == pressItemIndex ? 46 : 30, 255, 255, 255)))
                        using (GraphicsPath hp = DrawUtil.RoundRect(new RectangleF(cell.X + 5f, cell.Y + 1f, cell.Width - 10f, cell.Height - 4f), 9f))
                            g.FillPath(hb, hp);
                    }

                    int ix = cell.X + (CellW - IconPx) / 2;
                    int iy = cell.Y + 4;

                    Bitmap bmp = GetItemIcon(name);
                    DrawItemBitmap(g, bmp, new Rectangle(ix, iy, IconPx, IconPx), iconFade);

                    RectangleF tr = new RectangleF(cell.X + 2f, cell.Y + IconPx + 7f, cell.Width - 4f, LabelH);
                    DrawIconLabel(g, disp, tr, fg);
                }

                if (totalPages > 1)
                {
                    // 左下角的翻页条：三角形按钮 + 页码（避开右下角缩放手柄）
                    // 跟分区背景一起随透明度淡出，透明度 100% 时已经在上面的纯图标分支里整个不画。
                    double fade = alpha / 255.0;
                    int barA = (int)Math.Round(120 * fade);
                    int arrowOnA = (int)Math.Round(235 * fade);
                    int arrowOffA = (int)Math.Round(70 * fade);
                    int pageTextA = (int)Math.Round(235 * fade);
                    Rectangle bar = new Rectangle(10, ch - 32, 96, 24);
                    using (GraphicsPath bp = DrawUtil.RoundRect(new RectangleF(bar.X, bar.Y, bar.Width, bar.Height), 12f))
                    using (SolidBrush bb = new SolidBrush(Color.FromArgb(barA, 0, 0, 0)))
                        g.FillPath(bb, bp);
                    rectPrev = new Rectangle(bar.X, bar.Y, 26, bar.Height);
                    rectNext = new Rectangle(bar.Right - 26, bar.Y, 26, bar.Height);
                    int cy1 = bar.Y + bar.Height / 2;
                    int pcx = rectPrev.X + 13, ncx = rectNext.X + 13;
                    using (SolidBrush ab = new SolidBrush(Color.FromArgb(page > 0 ? arrowOnA : arrowOffA, 255, 255, 255)))
                        g.FillPolygon(ab, new Point[] { new Point(pcx - 4, cy1), new Point(pcx + 4, cy1 - 5), new Point(pcx + 4, cy1 + 5) });
                    using (SolidBrush ab = new SolidBrush(Color.FromArgb(page < totalPages - 1 ? arrowOnA : arrowOffA, 255, 255, 255)))
                        g.FillPolygon(ab, new Point[] { new Point(ncx + 4, cy1), new Point(ncx - 4, cy1 - 5), new Point(ncx - 4, cy1 + 5) });
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        sf.FormatFlags |= StringFormatFlags.NoWrap;
                        using (SolidBrush tb = new SolidBrush(Color.FromArgb(pageTextA, 255, 255, 255)))
                            g.DrawString((page + 1) + " / " + totalPages, smallFont, tb, new RectangleF(bar.X + 26, bar.Y, bar.Width - 52, bar.Height), sf);
                    }
                }
            }
            } // end 非收起状态

            // 右下角调整手柄
            if (!Data.Locked)
            {
                using (Pen gp = new Pen(Color.FromArgb(active ? 190 : 95, fg), 1.5f))
                {
                    gp.StartCap = LineCap.Round;
                    gp.EndCap = LineCap.Round;
                    g.DrawLine(gp, cw - 16f, ch - 6f, cw - 6f, ch - 16f);
                    g.DrawLine(gp, cw - 11f, ch - 6f, cw - 6f, ch - 11f);
                }
            }
        }

        // ───────────────────────── 图标位置：网格 / 自由摆放 / 吸附 ─────────────────────────

        private List<string> VisibleItemNames()
        {
            DateTime now = DateTime.UtcNow;
            if (visibleSignature != null && (now - visibleCheckedAt).TotalMilliseconds < VisibleCheckCooldownMs)
                return new List<string>(visibleCache);
            string sig = ComputeItemsSignature();
            visibleCheckedAt = now;
            if (sig != visibleSignature)
            {
                visibleSignature = sig;
                visibleCache.Clear();
                if (Data.Items != null)
                {
                    string dir = StorageDir;
                    foreach (string name in Data.Items)
                        if (PathUtil.ExistsPath(Path.Combine(dir, name))) visibleCache.Add(name);
                }
            }
            return new List<string>(visibleCache);
        }

        private int GridCols(int cw)
        {
            return Math.Max(1, (cw - 2 * PadX) / CellW);
        }

        private int GridRows(int ch, bool multiPage)
        {
            int rows = Math.Max(1, (ch - GridTop - 6 - (multiPage ? 24 : 0)) / CellH);
            return rows;
        }

        private int GridLeft(int cw, int cols)
        {
            return PadX + Math.Max(0, (cw - 2 * PadX - cols * CellW) / 2);
        }

        /// <summary>该格是否被别的图标占着（按格子矩形相交判断，自由摆放的图标也会挡住格子）。</summary>
        private bool IsCellTaken(List<string> visible, string except, int pg, int cellX, int cellY)
        {
            Rectangle probe = new Rectangle(cellX, cellY, CellW, CellH);
            foreach (string name in visible)
            {
                if (name == except) continue;
                int pp, px, py;
                if (Data.TryGetIconPosition(name, out pp, out px, out py) && pp == pg
                    && probe.IntersectsWith(new Rectangle(px, py, CellW, CellH))) return true;
            }
            return false;
        }

        /// <summary>给还没记录位置的（比如后来新收进来的）图标在现有页里找空格，页满就开新页。</summary>
        private bool AssignMissingIconPositions()
        {
            List<string> visible = VisibleItemNames();
            List<string> missing = new List<string>();
            int maxPage = 0;
            bool any = false;
            foreach (string name in visible)
            {
                int pp, px, py;
                if (Data.TryGetIconPosition(name, out pp, out px, out py))
                {
                    if (!any || pp > maxPage) maxPage = pp;
                    any = true;
                }
                else missing.Add(name);
            }
            if (missing.Count == 0) return false;
            int cols = GridCols(w);
            int startX = GridLeft(w, cols);
            foreach (string name in missing)
            {
                bool placed = false;
                for (int pg = 0; pg <= maxPage && !placed; pg++)
                {
                    int rows = GridRows(h, maxPage > 0);
                    for (int r = 0; r < rows && !placed; r++)
                    {
                        for (int c = 0; c < cols && !placed; c++)
                        {
                            int gx = startX + c * CellW, gy = GridTop + r * CellH;
                            if (IsCellTaken(visible, name, pg, gx, gy)) continue;
                            Data.SetIconPosition(name, pg, gx, gy);
                            placed = true;
                        }
                    }
                }
                if (!placed)
                {
                    maxPage++;
                    int gx = startX, gy = GridTop;
                    for (int r = 0; r < GridRows(h, true) && !placed; r++)
                        for (int c = 0; c < cols && !placed; c++)
                        {
                            int tx = startX + c * CellW, ty = GridTop + r * CellH;
                            if (IsCellTaken(visible, name, maxPage, tx, ty)) continue;
                            gx = tx; gy = ty; placed = true;
                        }
                    Data.SetIconPosition(name, maxPage, gx, gy);
                }
            }
            return true;
        }

        /// <summary>把分区窗口缩小时跑到外面的图标挪回可见范围，别让它们永远点不到。</summary>
        private void ClampPinnedPositions(List<string> visible, int cw, int ch, bool multiPage)
        {
            int minX = 2;
            int maxX = Math.Max(minX, cw - CellW - 2);
            int minY = GridTop;
            int maxY = Math.Max(minY, ch - CellH - 6 - (multiPage ? 24 : 0));
            foreach (string name in visible)
            {
                int pp, px, py;
                if (!Data.TryGetIconPosition(name, out pp, out px, out py)) continue;
                int nx = Math.Max(minX, Math.Min(maxX, px));
                int ny = Math.Max(minY, Math.Min(maxY, py));
                if (nx != px || ny != py) Data.SetIconPosition(name, pp, nx, ny);
            }
        }

        /// <summary>
        /// 算出当前页要画的图标矩形（格子的左上角 + CellW × CellH）。
        /// 没进过手动摆放模式时沿用原来的自动网格；一旦有图标被拖过，就全部按保存的位置来。
        /// </summary>
        private List<HitRect> LayoutIconSlots(int cw, int ch, List<string> visible)
        {
            List<HitRect> slots = new List<HitRect>();
            if (visible.Count == 0) { lastPageCount = 1; return slots; }
            int cols = GridCols(cw);
            int startX = GridLeft(cw, cols);

            if (!Data.HasIconPositions)
            {
                int rows = Math.Max(0, (ch - GridTop - 6) / CellH);
                if (rows > 0 && visible.Count > cols * rows)
                    rows = Math.Max(1, (ch - GridTop - 6 - 24) / CellH);
                int total = cols * rows;
                if (rows <= 0 || total <= 0) { lastPageCount = 1; return slots; }
                int totalPages = Math.Max(1, (visible.Count + total - 1) / total);
                if (page < 0) page = 0;
                if (page >= totalPages) page = totalPages - 1;
                lastPageCount = totalPages;
                int start = page * total;
                int shown = Math.Min(total, visible.Count - start);
                for (int k = 0; k < shown; k++)
                {
                    int row = k / cols, col = k % cols;
                    slots.Add(new HitRect
                    {
                        FileName = visible[start + k],
                        Rect = new Rectangle(startX + col * CellW, GridTop + row * CellH, CellW, CellH)
                    });
                }
                return slots;
            }

            if (AssignMissingIconPositions()) manager.Save();
            int maxPage = 0;
            foreach (string name in visible)
            {
                int pp, px, py;
                if (Data.TryGetIconPosition(name, out pp, out px, out py) && pp > maxPage) maxPage = pp;
            }
            int pages = maxPage + 1;
            if (page < 0) page = 0;
            if (page >= pages) page = pages - 1;
            lastPageCount = pages;
            bool multi = pages > 1;
            ClampPinnedPositions(visible, cw, ch, multi);

            foreach (string name in visible)
            {
                int pp, px, py;
                if (!Data.TryGetIconPosition(name, out pp, out px, out py)) continue;
                if (pp != page) continue;
                Rectangle cell = new Rectangle(px, py, CellW, CellH);
                if (mode == DragMode.Item)
                {
                    if (name == dragIconName) cell = dragPreviewRect;
                    else if (name == dragSwapName) cell = dragIconStartRect;
                }
                slots.Add(new HitRect { FileName = name, Rect = cell });
            }
            return slots;
        }

        /// <summary>
        /// 桌面图标标题的原生画法：IconFont + ClearType 栅格化。实测原生白字也随图标不透明度淡出，
        /// 所以按实际 opacity 生成贴图，不再自己乘系数提亮。
        /// </summary>
        private Bitmap GetItemLabelBitmap(string text, Color fillColor, float opacity)
        {
            int opKey = (int)Math.Round(opacity * 100f);
            if (labelCacheOpacity != opKey)
            {
                foreach (Bitmap b in labelCache.Values) { if (b != null) { try { b.Dispose(); } catch { } } }
                labelCache.Clear();
                labelCacheOpacity = opKey;
            }
            string key = fillColor.ToArgb().ToString() + "|" + text;
            Bitmap bmp;
            if (labelCache.TryGetValue(key, out bmp)) return bmp;
            bmp = NativeText.RenderLabel(text, CellW - 4, LabelH, fillColor, opacity);
            labelCache[key] = bmp;
            return bmp;
        }

        private void DrawIconLabel(Graphics g, string text, RectangleF rect, Color fillColor)
        {
            float opacity = manager.IconOpacity / 100f;
            if (opacity <= 0.001f) return;
            Bitmap bmp = GetItemLabelBitmap(text, fillColor, opacity);
            if (bmp == null) return;
            Rectangle dest = new Rectangle((int)Math.Round(rect.X), (int)Math.Round(rect.Y), (int)Math.Round(rect.Width), (int)Math.Round(rect.Height));
            g.DrawImage(bmp, dest);
        }

        /// <summary>透明度 100% 时的画法：透明底上只绘制图标和名字（白字带阴影，和桌面图标一个观感）。</summary>
        private void DrawGhostItems(Graphics g, int cw, int ch)
        {
            // 极低 alpha 的整块底：肉眼看不出来，但分层窗口只有像素非全透明时才参与鼠标命中；
            // 配合 UpdateHitRegion 的窗口区域，100% 时不可见的标题栏、空白和边缘也都能右键和拖动。
            using (SolidBrush veil = new SolidBrush(Color.FromArgb(2, 0, 0, 0)))
                g.FillRectangle(veil, 0, 0, cw, ch);
            if (Data.Collapsed) return;
            List<string> visible = VisibleItemNames();
            if (visible.Count == 0) { lastPageCount = 1; return; }
            List<HitRect> slots = LayoutIconSlots(cw, ch, visible);
            if (slots.Count == 0) return;
            float iconFade = manager.IconOpacity / 100f;
            foreach (HitRect slot in slots)
            {
                string name = slot.FileName;
                Rectangle cell = slot.Rect;
                hits.Add(slot);

                bool isDir = Directory.Exists(Path.Combine(StorageDir, name));
                string disp = DisplayNameOf(name, isDir);
                int ix = cell.X + (CellW - IconPx) / 2;
                int iy = cell.Y + 4;

                Bitmap bmp = GetItemIcon(name);
                DrawItemBitmap(g, bmp, new Rectangle(ix, iy, IconPx, IconPx), iconFade);

                RectangleF tr = new RectangleF(cell.X + 2f, cell.Y + IconPx + 7f, cell.Width - 4f, LabelH);
                DrawIconLabel(g, disp, tr, Color.White);
            }
        }

        // ───────────────────────── 鼠标几何 ─────────────────────────

        private Point CursorLocal()
        {
            Point c = Cursor.Position;
            return new Point(c.X - x, c.Y - y);
        }

        private static DragMode HitEdge(int mx, int my, int cw, int ch, bool lockCheck)
        {
            if (mx < 0 || my < 0 || mx >= cw || my >= ch) return DragMode.None;
            const int B = 7;
            if (mx >= cw - 20 && my >= ch - 20) return DragMode.ResizeSE;
            if (mx < B && my < B) return DragMode.ResizeNW;
            if (mx >= cw - B && my < B) return DragMode.ResizeNE;
            if (mx < B && my >= ch - B) return DragMode.ResizeSW;
            bool left = mx < B, right = mx >= cw - B, top = my < B, bottom = my >= ch - B;
            if (left) return DragMode.ResizeW;
            if (right) return DragMode.ResizeE;
            if (top) return DragMode.ResizeN;
            if (bottom) return DragMode.ResizeS;
            return DragMode.None;
        }

        private int ItemIndexAt(int mx, int my)
        {
            for (int i = 0; i < hits.Count; i++)
                if (hits[i].Rect.Contains(mx, my)) return i;
            return -1;
        }

        private string ItemFileAt(int mx, int my)
        {
            int i = ItemIndexAt(mx, my);
            return i >= 0 ? hits[i].FileName : null;
        }

        private static Cursor CursorFor(DragMode m)
        {
            switch (m)
            {
                case DragMode.ResizeSE:
                case DragMode.ResizeNW: return Cursors.SizeNWSE;
                case DragMode.ResizeSW:
                case DragMode.ResizeNE: return Cursors.SizeNESW;
                case DragMode.ResizeE:
                case DragMode.ResizeW: return Cursors.SizeWE;
                case DragMode.ResizeN:
                case DragMode.ResizeS: return Cursors.SizeNS;
                default: return Cursors.Default;
            }
        }

        private void OnWndMouseMove(object sender, MouseEventArgs e)
        {
            int cx = Cursor.Position.X, cy = Cursor.Position.Y;
            int mx = cx - x, my = cy - y;

            // 按住分区里的图标往外拖：超过一点距离就交给 OLE 拖放，桌面 / 资源管理器都能接
            if (mode == DragMode.None && pressItemIndex >= 0 && !draggingOut
                && (Control.MouseButtons & MouseButtons.Left) != 0)
            {
                int th = Math.Max(6, SystemInformation.DragSize.Width);
                if (Math.Abs(cx - itemDragStart.X) >= th || Math.Abs(cy - itemDragStart.Y) >= th)
                {
                    BeginItemDrag();
                    return;
                }
            }

            if (mode != DragMode.None)
            {
                UpdateDrag(cx, cy);
                return;
            }

            int newHover = ItemIndexAt(mx, my);
            DragMode edge = HitEdge(mx, my, w, h, true);
            if (Data.Collapsed) edge = DragMode.None;
            bool newHoverWin = mx >= 0 && my >= 0 && mx < w && my < h;
            Point localPt = new Point(mx, my);
            bool overPager = rectPrev.Contains(localPt) || rectNext.Contains(localPt);

            Cursor cur = Cursors.Default;
            if (edge != DragMode.None)
                cur = Data.Locked ? Cursors.Default : CursorFor(edge);
            else if (newHover >= 0 || overPager)
                cur = Cursors.Hand;
            else if (my >= 0 && my < TitleHeight)
                cur = Data.Locked ? Cursors.Default : Cursors.SizeAll;

            if (Cursor != cur) Cursor = cur;

            bool need = newHover != hoverIndex || newHoverWin != hover;
            hoverIndex = newHover;
            hover = newHoverWin;
            if (need) Redraw();
        }

        private void OnWndMouseLeave(object sender, EventArgs e)
        {
            if (mode != DragMode.None) return;
            if (hoverIndex != -1 || hover || pressItemIndex != -1)
            {
                hoverIndex = -1; hover = false; pressItemIndex = -1;
                Redraw();
            }
        }

        private void OnWndMouseDown(object sender, MouseEventArgs e)
        {
            Point pl = CursorLocal();
            int mx = pl.X, my = pl.Y;

            if (e.Button == MouseButtons.Right)
            {
                if (mode != DragMode.None) EndDrag();
                string item = ItemFileAt(mx, my);
                ShowContextMenu(item, Cursor.Position.X, Cursor.Position.Y);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks >= 2) return;

            Point lp = new Point(mx, my);
            if (rectPrev.Contains(lp)) { ChangePage(-1); return; }
            if (rectNext.Contains(lp)) { ChangePage(1); return; }

            pressItemIndex = ItemIndexAt(mx, my);
            if (pressItemIndex >= 0)
            {
                itemDragStart = new Point(Cursor.Position.X, Cursor.Position.Y);
                dragIconName = hits[pressItemIndex].FileName;
                dragIconStartRect = hits[pressItemIndex].Rect;
                dragPreviewRect = dragIconStartRect;
                dragGrabDX = mx - dragIconStartRect.X;
                dragGrabDY = my - dragIconStartRect.Y;
            }
            DragMode dm = HitEdge(mx, my, w, h, true);
            if (Data.Collapsed) dm = DragMode.None;
            if (dm != DragMode.None)
            {
                if (Data.Locked) return;
                StartDrag(dm);
                return;
            }
            if (my >= 0 && my < TitleHeight && !Data.Locked)
            {
                StartDrag(DragMode.Move);
                return;
            }
            if (pressItemIndex >= 0) Redraw();
        }

        /// <summary>第一次拖动图标前：把当前自动网格里的每个图标记成明确位置，之后的分页和自由摆放就固定下来。</summary>
        private void PinAllVisibleToCurrentLayout()
        {
            List<string> visible = VisibleItemNames();
            if (visible.Count == 0) return;
            int cols = GridCols(w);
            int rows = Math.Max(0, (h - GridTop - 6) / CellH);
            if (rows > 0 && visible.Count > cols * rows)
                rows = Math.Max(1, (h - GridTop - 6 - 24) / CellH);
            int total = cols * rows;
            if (total <= 0) return;
            int startX = GridLeft(w, cols);
            for (int i = 0; i < visible.Count; i++)
            {
                int k = i % total;
                int pg = i / total;
                Data.SetIconPosition(visible[i], pg, startX + (k % cols) * CellW, GridTop + (k / cols) * CellH);
            }
            Data.IconLayoutCols = cols;
            Data.IconLayoutRows = rows;
            Data.IconLayoutWidth = w;
            Data.IconLayoutHeight = h;
        }

        /// <summary>
        /// 吸附对齐时，分区尺寸/容量变了就按新网格重排固定的图标；尺寸没变或自由摆放模式不动已摆好的位置。
        /// 旧版没有 IconLayoutCols/Rows，视为需要迁移一次。
        /// </summary>
        private bool NormalizePinnedLayoutIfNeeded()
        {
            if (Data == null || !Data.HasIconPositions || !manager.IconSnapEnabled) return false;
            if (Data.Collapsed) return false;
            List<string> visible = VisibleItemNames();
            if (visible.Count == 0) return false;
            int cw = Math.Max(MinWidth, w);
            int ch = Math.Max(MinHeight, h);
            if (!IconLayoutEngine.NeedsReflow(Data, cw, ch, visible.Count)) return false;
            IconLayoutEngine.Reflow(Data, visible, cw, ch);
            page = 0;
            return true;
        }

        private void BeginItemDrag()
        {
            if (mode != DragMode.None || pressItemIndex < 0 || pressItemIndex >= hits.Count) return;
            string name = hits[pressItemIndex].FileName;
            if (!Data.HasIconPositions) PinAllVisibleToCurrentLayout();
            int pg, px, py;
            if (!Data.TryGetIconPosition(name, out pg, out px, out py)) return;
            dragIconName = name;
            dragIconStartRect = new Rectangle(px, py, CellW, CellH);
            dragPreviewRect = dragIconStartRect;
            dragSwapName = null;
            dragGrabDX = Math.Max(0, Math.Min(CellW - 1, dragGrabDX));
            dragGrabDY = Math.Max(0, Math.Min(CellH - 1, dragGrabDY));
            mode = DragMode.Item;
            hoverIndex = -1;
            Capture = true;
            Redraw();
        }

        private void UpdateItemDrag(int mx, int my, int cx, int cy)
        {
            string name = dragIconName;
            if (name == null) return;
            // 拖出窗口边缘：交回给 OLE，拖到桌面或文件夹就是「拿出来」，不保存刚才的预览位置
            if (mx < -16 || my < -16 || mx > w + 16 || my > h + 16)
            {
                mode = DragMode.None;
                Capture = false;
                pressItemIndex = -1;
                hoverIndex = -1;
                dragIconName = null;
                dragSwapName = null;
                Cursor = Cursors.Default;
                Redraw();
                BeginItemDragOutByName(name);
                return;
            }
            int rawX = mx - dragGrabDX;
            int rawY = my - dragGrabDY;
            int maxX = Math.Max(2, w - CellW - 2);
            int maxY = Math.Max(GridTop, h - CellH - 6 - (lastPageCount > 1 ? 24 : 0));
            rawX = Math.Max(2, Math.Min(maxX, rawX));
            rawY = Math.Max(GridTop, Math.Min(maxY, rawY));
            Point target;
            string swapWith = null;
            if (manager.IconSnapEnabled)
                target = IconLayoutEngine.SnapToCell(Data, VisibleItemNames(), name, rawX, rawY, page, w, h, lastPageCount, out swapWith);
            else
                target = new Point(rawX, rawY);
            Rectangle nr = new Rectangle(target.X, target.Y, CellW, CellH);
            bool swapChanged = !string.Equals(swapWith, dragSwapName, StringComparison.OrdinalIgnoreCase);
            if (nr != dragPreviewRect || swapChanged)
            {
                dragPreviewRect = nr;
                dragSwapName = swapWith;
                Redraw();
            }
        }

        /// <summary>把分区里的条目作为文件拖出去；目标移动了文件（原件不在了）就同步移除条目。</summary>
        private void BeginItemDragOut()
        {
            if (draggingOut || pressItemIndex < 0 || pressItemIndex >= hits.Count) return;
            string name = hits[pressItemIndex].FileName;
            BeginItemDragOutByName(name);
        }

        private void BeginItemDragOutByName(string name)
        {
            if (draggingOut || string.IsNullOrEmpty(name)) return;
            string src = Path.Combine(StorageDir, name);
            if (!PathUtil.ExistsPath(src)) { pressItemIndex = -1; Redraw(); return; }

            draggingOut = true;
            DragDropEffects effect = DragDropEffects.None;
            ownDragReturnSeen = false;
            try
            {
                using (BeginOwnDrag())
                {
                    try
                    {
                        DataObject data = new DataObject();
                        data.SetData(DataFormats.FileDrop, new string[] { src });
                        effect = DoDragDrop(data, DragDropEffects.Move | DragDropEffects.Copy);
                    }
                    catch { }
                }
            }
            finally
            {
                draggingOut = false;
                pressItemIndex = -1;
                hoverIndex = -1;
                Cursor = Cursors.Default;
                try
                {
                    if (!PathUtil.ExistsPath(src)) manager.NotifyItemMovedOut(Data, name);
                    else if (effect != DragDropEffects.None && !ownDragReturnSeen)
                    {
                        // 跨盘拖到桌面/资源管理器时，Windows 默认按「复制」办：目标已拿到文件，源还留着。
                        // 分区里拖出来对用户来说就是「拿走」，所以目标端成功后，把分区里的这份源删掉并撤掉条目。
                        // 只有拖放真的被外部目标接受（effect 非 None）才删。拖到自己窗口时 OnWndDragOver 返回 None，
                        // 同时记下 ownDragReturnSeen 作为双保险：绝不在文件仍属于收纳区时永久删除原件。
                        PathUtil.DeletePath(src);
                        manager.NotifyItemMovedOut(Data, name);
                    }
                    else Redraw();
                }
                catch { Redraw(); }
            }
        }

        private void StartDrag(DragMode dm)
        {
            mode = dm;
            startCursorX = Cursor.Position.X;
            startCursorY = Cursor.Position.Y;
            startX = x; startY = y; startW = w; startH = h;
            Capture = true;
            Redraw();
        }

        private void UpdateDrag(int cx, int cy)
        {
            int dx = cx - startCursorX, dy = cy - startCursorY;
            Rectangle vs = SystemInformation.VirtualScreen;

            if (mode == DragMode.Item)
            {
                UpdateItemDrag(cx - x, cy - y, cx, cy);
                return;
            }

            if (mode == DragMode.Move)
            {
                int nx = startX + dx, ny = startY + dy;
                nx = Math.Max(vs.Left - w + 120, Math.Min(vs.Right - 120, nx));
                ny = Math.Max(vs.Top, Math.Min(vs.Bottom - TitleHeight, ny));
                // 关掉「吸附对齐」时，分区移动也完全跟手，不再被屏幕边缘或其他分区吸住。
                if (manager.IconSnapEnabled)
                {
                    nx = SnapMoveX(nx, w, vs);
                    ny = SnapMoveY(ny, h, vs);
                }
                if (nx != x || ny != y)
                {
                    x = nx; y = ny;
                    PresentOnly();
                }
                if (menu != null) menu.Close();
                return;
            }

            int nl = startX, nt = startY, nr = startX + startW, nb = startY + startH;
            bool touchL = false, touchR = false, touchT = false, touchB = false;
            switch (mode)
            {
                case DragMode.ResizeE: nr = startX + startW + dx; touchR = true; break;
                case DragMode.ResizeW: nl = startX + dx; touchL = true; break;
                case DragMode.ResizeS: nb = startY + startH + dy; touchB = true; break;
                case DragMode.ResizeN: nt = startY + dy; touchT = true; break;
                case DragMode.ResizeSE: nr = startX + startW + dx; nb = startY + startH + dy; touchR = true; touchB = true; break;
                case DragMode.ResizeSW: nl = startX + dx; nb = startY + startH + dy; touchL = true; touchB = true; break;
                case DragMode.ResizeNE: nr = startX + startW + dx; nt = startY + dy; touchR = true; touchT = true; break;
                case DragMode.ResizeNW: nl = startX + dx; nt = startY + dy; touchL = true; touchT = true; break;
            }
            if (nr > vs.Right) nr = vs.Right;
            if (nb > vs.Bottom) nb = vs.Bottom;
            if (nl < vs.Left) nl = vs.Left;
            if (nt < vs.Top) nt = vs.Top;

            if (nr - nl < MinWidth)
            {
                if (touchL) nl = nr - MinWidth; else nr = nl + MinWidth;
            }
            if (nb - nt < MinHeight)
            {
                if (touchT) nt = nb - MinHeight; else nb = nt + MinHeight;
            }
            if (nr - nl < MinWidth)
            {
                if (touchR) nr = nl + MinWidth;
                if (nl < vs.Left) nl = vs.Left;
            }
            if (nb - nt < MinHeight)
            {
                if (touchB) nb = nt + MinHeight;
                if (nt < vs.Top) nt = vs.Top;
            }

            int nw = Math.Max(MinWidth, nr - nl);
            int nh = Math.Max(MinHeight, nb - nt);
            if (nl != x || nt != y || nw != w || nh != h)
            {
                x = nl; y = nt; w = nw; h = nh;
                Redraw();
            }
        }

        private void EndDrag()
        {
            if (mode == DragMode.None) return;
            if (mode == DragMode.Item)
            {
                string name = dragIconName;
                Rectangle r = dragPreviewRect;
                Rectangle oldSlot = dragIconStartRect;
                string swapName = dragSwapName;
                mode = DragMode.None;
                Capture = false;
                pressItemIndex = -1;
                hoverIndex = -1;
                dragIconName = null;
                dragSwapName = null;
                Cursor = Cursors.Default;
                if (name != null)
                {
                    Data.SetIconPosition(name, page, r.X, r.Y);
                    if (!string.IsNullOrEmpty(swapName) && !string.Equals(swapName, name, StringComparison.OrdinalIgnoreCase))
                        Data.SetIconPosition(swapName, page, oldSlot.X, oldSlot.Y);
                    if (manager.IconSnapEnabled)
                    {
                        Data.IconLayoutCols = IconLayoutEngine.GridCols(w);
                        Data.IconLayoutRows = IconLayoutEngine.RowsForItems(w, h, VisibleItemNames().Count);
                        Data.IconLayoutWidth = w;
                        Data.IconLayoutHeight = h;
                        // 用户亲手拖到空位/换了顺序：这是有意摆放，保留空格，不在下次启动时擅自压紧。
                        Data.IconLayoutCustom = true;
                    }
                    manager.Save();
                }
                Redraw();
                return;
            }
            bool changed = x != startX || y != startY || w != startW || h != startH;
            mode = DragMode.None;
            Capture = false;
            pressItemIndex = -1;
            if (changed)
            {
                Data.X = x; Data.Y = y; Data.Width = w; Data.Height = h;
                if (w != startW || h != startH) NormalizePinnedLayoutIfNeeded();
                manager.Save();
            }
            Cursor = Cursors.Default;
            // 鼠标可能还停在窗口上，重算一次 hover
            hoverIndex = -1;
            Redraw();
        }

        private void OnWndMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (mode != DragMode.None) EndDrag();
                else if (pressItemIndex >= 0)
                {
                    pressItemIndex = -1;
                    Redraw();
                }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (mode != DragMode.None) EndDrag();
            pressItemIndex = -1;

            Point pl = CursorLocal();
            string item = ItemFileAt(pl.X, pl.Y);
            if (item != null)
            {
                manager.OpenItem(Data, item);
                return;
            }
            if (pl.Y >= 0 && pl.Y < TitleHeight)
                ToggleCollapsed();
        }

        private void OnWndMouseWheel(object sender, MouseEventArgs e)
        {
            if (e.Delta == 0) return;
            ChangePage(e.Delta > 0 ? -1 : 1);
        }

        // ───────────────────────── 收起 / 展开 / 翻页 / 吸附 ─────────────────────────

        private void ChangePage(int delta)
        {
            if (Data.Collapsed || lastPageCount <= 1) return;
            int np = page + delta;
            if (np < 0) np = 0;
            if (np > lastPageCount - 1) np = lastPageCount - 1;
            if (np == page) return;
            page = np;
            hoverIndex = -1;
            pressItemIndex = -1;
            Redraw();
        }

        private void ToggleCollapsed()
        {
            bool expanding = Data.Collapsed;
            if (expanding)
            {
                Data.Collapsed = false;
                h = Math.Max(MinHeight, Data.Height);
                w = Math.Max(MinWidth, w);
                Data.Height = h;
                Data.Width = w;
            }
            else
            {
                Data.Height = Math.Max(MinHeight, h);
                Data.Collapsed = true;
            }
            page = 0;
            if (expanding) NormalizePinnedLayoutIfNeeded();
            hoverIndex = -1;
            pressItemIndex = -1;
            hover = false;
            manager.ApplyStyleChange(Data);
        }

        private int SnapMoveX(int nx, int ww, Rectangle vs)
        {
            int best = nx, bestDist = SnapDistance + 1;
            ConsiderSnap(nx, vs.Left, ref best, ref bestDist);
            ConsiderSnap(nx, vs.Right - ww, ref best, ref bestDist);
            foreach (FenceForm o in manager.Windows.Values)
            {
                if (o == this) continue;
                int ox = o.x, ow = o.w;
                ConsiderSnap(nx, ox, ref best, ref bestDist);
                ConsiderSnap(nx, ox + ow, ref best, ref bestDist);
                ConsiderSnap(nx, ox + ow - ww, ref best, ref bestDist);
                ConsiderSnap(nx, ox - ww, ref best, ref bestDist);
            }
            return Math.Max(vs.Left - ww + 120, Math.Min(vs.Right - 120, best));
        }

        private int SnapMoveY(int ny, int hh, Rectangle vs)
        {
            int best = ny, bestDist = SnapDistance + 1;
            ConsiderSnap(ny, vs.Top, ref best, ref bestDist);
            ConsiderSnap(ny, vs.Bottom - hh, ref best, ref bestDist);
            foreach (FenceForm o in manager.Windows.Values)
            {
                if (o == this) continue;
                int oy = o.y, oh = o.h;
                ConsiderSnap(ny, oy, ref best, ref bestDist);
                ConsiderSnap(ny, oy + oh, ref best, ref bestDist);
                ConsiderSnap(ny, oy + oh - hh, ref best, ref bestDist);
                ConsiderSnap(ny, oy - hh, ref best, ref bestDist);
            }
            return Math.Max(vs.Top, Math.Min(vs.Bottom - TitleHeight, best));
        }

        private static void ConsiderSnap(int value, int candidate, ref int best, ref int bestDist)
        {
            int d = Math.Abs(value - candidate);
            if (d <= SnapDistance && d < bestDist)
            {
                best = candidate;
                bestDist = d;
            }
        }

        // 文件拖到分区上
        /// <summary>标记本进程的 DoDragDrop 正在进行。单实例程序里此时收到的拖动只可能来自自家分区。</summary>
        internal static IDisposable BeginOwnDrag()
        {
            ownDragDepth++;
            return new OwnDragScope();
        }

        private sealed class OwnDragScope : IDisposable
        {
            private bool disposed;
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (ownDragDepth > 0) ownDragDepth--;
            }
        }

        /// <summary>自家的拖动在拖放期间一律返回 None，避免仍在收纳区的原件被误删；外部桌面拖动不受影响。</summary>
        internal static bool IsOwnDrag(IDataObject data)
        {
            return data != null && ownDragDepth > 0;
        }

        private void OnWndDragEnter(object sender, DragEventArgs e)
        {
            if (IsOwnDrag(e.Data))
            {
                ownDragReturnSeen = true;
                e.Effect = DragDropEffects.None;
            }
            else if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Move;
                if (!dragOver) { dragOver = true; hoverIndex = -1; Redraw(); }
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void OnWndDragOver(object sender, DragEventArgs e)
        {
            if (IsOwnDrag(e.Data))
            {
                ownDragReturnSeen = true;
                e.Effect = DragDropEffects.None;
            }
            else if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Move;
            else
                e.Effect = DragDropEffects.None;
        }

        private void OnWndDragLeave(object sender, EventArgs e)
        {
            if (dragOver) { dragOver = false; Redraw(); }
        }

        private void OnWndDragDrop(object sender, DragEventArgs e)
        {
            dragOver = false;
            try
            {
                if (!IsOwnDrag(e.Data) && e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0)
                        manager.IngestFiles(this, files);
                }
            }
            catch { }
            Redraw();
        }

        // ───────────────────────── 右键菜单与重命名 ─────────────────────────

        private void BeginRename()
        {
            using (RenameDialog dlg = new RenameDialog(Data.Title))
            {
                Rectangle wa = Screen.FromPoint(new Point(x + w / 2, y + TitleHeight / 2)).WorkingArea;
                int lx = Math.Min(Math.Max(wa.Left + 40, x + 20), wa.Right - dlg.Width - 40);
                int ly = Math.Min(Math.Max(wa.Top + 40, y + 40), wa.Bottom - dlg.Height - 40);
                dlg.Location = new Point(Math.Max(wa.Left, lx), Math.Max(wa.Top, ly));
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    // 不 Trim、不回退占位名：没输入或只打了空白符号，就保留成空白标题
                    string t = dlg.Result ?? "";
                    if (t.Length > 48) t = t.Substring(0, 48);
                    Data.Title = t;
                    manager.ApplyStyleChange(Data);
                }
            }
        }

        private void ShowContextMenu(string itemFile, int sx, int sy)
        {
            ContextMenuStrip old = menu;
            StopMenuMouseHook();
            menu = null;
            if (old != null) { try { old.Close(); old.Dispose(); } catch { } }

            ContextMenuStrip m = BuildMenu(itemFile);
            menu = m;
            m.Closed += delegate { if (menu == m) StopMenuMouseHook(); };
            StartMenuMouseHook();
            m.Show(new Point(sx, sy));
        }

        /// <summary>菜单打开期间挂低级鼠标钩子：点到菜单外面任一位置就收起，避免菜单悬在半空不消失。</summary>
        private void StartMenuMouseHook()
        {
            if (menuMouseHook != IntPtr.Zero) return;
            menuMouseHookProc = new Native.MouseHookDelegate(OnMenuMouseHook);
            IntPtr hMod = Native.GetModuleHandle(Process.GetCurrentProcess().MainModule.ModuleName);
            menuMouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, menuMouseHookProc, hMod, 0);
            if (menuMouseHook == IntPtr.Zero)
                menuMouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, menuMouseHookProc, IntPtr.Zero, 0);
        }

        private void StopMenuMouseHook()
        {
            if (menuMouseHook != IntPtr.Zero)
            {
                try { Native.UnhookWindowsHookEx(menuMouseHook); } catch { }
                menuMouseHook = IntPtr.Zero;
            }
            menuMouseHookProc = null;
        }

        private IntPtr OnMenuMouseHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_RBUTTONDOWN
                    || msg == Native.WM_MBUTTONDOWN || msg == Native.WM_XBUTTONDOWN)
                {
                    Native.MSLLHOOKSTRUCT info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    ContextMenuStrip m = menu;
                    if (m != null && m.Visible && !MenuContainsPoint(m, new Point(info.pt.X, info.pt.Y)))
                    {
                        try
                        {
                            BeginInvoke(new MethodInvoker(delegate
                            {
                                ContextMenuStrip cur = menu;
                                if (cur != null && cur.Visible && !MenuContainsPoint(cur, Cursor.Position)) cur.Close();
                            }));
                        }
                        catch { }
                    }
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        private static bool MenuContainsPoint(ToolStripDropDown dropDown, Point p)
        {
            if (dropDown.Bounds.Contains(p)) return true;
            foreach (ToolStripItem it in dropDown.Items)
            {
                ToolStripDropDownItem dd = it as ToolStripDropDownItem;
                if (dd != null && dd.HasDropDownItems && dd.DropDown.Visible && MenuContainsPoint(dd.DropDown, p))
                    return true;
            }
            return false;
        }

        private ContextMenuStrip BuildMenu(string itemFile)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Font = Ui.Font(16.5f);
            m.ShowImageMargin = false;
            m.ShowCheckMargin = true;

            if (itemFile != null)
            {
                string item = itemFile;
                ToolStripMenuItem open = new ToolStripMenuItem("打开");
                open.Font = Ui.Font(17f, FontStyle.Bold);
                open.Click += delegate { manager.OpenItem(Data, item); };
                m.Items.Add(open);

                // 还原是图标右键里最常用的一项：单独放大字号并加高点击行，别和别的菜单项一样小。
                ToolStripMenuItem restoreOne = new ToolStripMenuItem("还原到桌面");
                restoreOne.Font = Ui.Font(20f, FontStyle.Bold);
                restoreOne.Padding = new Padding(6, 9, 6, 9);
                restoreOne.Click += delegate { manager.RestoreItem(Data, item); };
                m.Items.Add(restoreOne);
                m.Items.Add("在资源管理器中显示", null, delegate { manager.RevealItem(Data, item); });
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add("移到回收站…", null, delegate { manager.RecycleItem(Data, item); });
                m.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem itemCenter = new ToolStripMenuItem("控制中心…（能改透明度）");
                itemCenter.Font = Ui.Font(16.5f);
                itemCenter.Click += delegate { manager.ShowMainFor(Data.Id); };
                m.Items.Add(itemCenter);
                return m;
            }

            int count = 0;
            if (Data.Items != null) count = Data.Items.Count;

            m.Items.Add(new ToolStripMenuItem(Data.Collapsed ? "展开分区" : "收起分区（只留标题栏）", null, delegate { ToggleCollapsed(); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("重命名分区…", null, delegate { BeginRename(); });

            ToolStripMenuItem colorRoot = new ToolStripMenuItem("背景颜色");
            for (int i = 0; i < Palette.Hexes.Length; i++)
            {
                string hex = Palette.Hexes[i];
                ToolStripMenuItem mi = new ToolStripMenuItem(Palette.Names[i]);
                mi.Checked = string.Equals(hex, Data.ColorHex, StringComparison.OrdinalIgnoreCase);
                mi.Click += delegate { Data.ColorHex = hex; manager.ApplyStyleChange(Data); };
                colorRoot.DropDownItems.Add(mi);
            }
            m.Items.Add(colorRoot);

            ToolStripMenuItem transRoot = new ToolStripMenuItem("背景透明度");
            int currentTrans = Data.Transparency;
            bool hasCurrent = false;
            int[] steps = { 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 };
            foreach (int p in steps)
            {
                int val = p;
                ToolStripMenuItem mi = new ToolStripMenuItem(val + "%" + (val == 0 ? "  完全不透明" : (val == 100 ? "  仅显示图标" : "")));
                if (val == currentTrans) { mi.Checked = true; hasCurrent = true; }
                mi.Click += delegate { Data.Transparency = val; manager.ApplyStyleChange(Data); };
                transRoot.DropDownItems.Add(mi);
            }
            if (!hasCurrent)
            {
                ToolStripMenuItem mi = new ToolStripMenuItem(currentTrans + "%  当前");
                mi.Checked = true;
                int val = currentTrans;
                mi.Click += delegate { Data.Transparency = val; manager.ApplyStyleChange(Data); };
                transRoot.DropDownItems.Add(mi);
            }
            ToolStripMenuItem more = new ToolStripMenuItem("更多档位（控制中心滑块）…");
            more.Click += delegate { manager.ShowMainFor(Data.Id); };
            transRoot.DropDownItems.Add(new ToolStripSeparator());
            transRoot.DropDownItems.Add(more);
            m.Items.Add(transRoot);

            ToolStripMenuItem lockItem = new ToolStripMenuItem("锁定位置和大小");
            lockItem.Checked = Data.Locked;
            lockItem.Click += delegate { Data.Locked = !Data.Locked; manager.ApplyStyleChange(Data); };
            m.Items.Add(lockItem);

            ToolStripMenuItem snapItem = new ToolStripMenuItem("吸附对齐（图标按格子对齐，分区靠边吸附）");
            snapItem.Checked = manager.IconSnapEnabled;
            snapItem.Click += delegate { manager.SetIconSnap(!manager.IconSnapEnabled); };
            m.Items.Add(snapItem);

            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("添加桌面图标…", null, delegate { manager.ShowAddDesktopDialog(this); });
            ToolStripMenuItem restoreAll = new ToolStripMenuItem("全部还原到桌面 (" + count + ")");
            restoreAll.Enabled = count > 0;
            restoreAll.Click += delegate { manager.AskRestoreAll(Data); };
            m.Items.Add(restoreAll);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("画一个新分区   (Ctrl+Alt+N)", null, delegate { manager.StartDraw(); });
            m.Items.Add("控制中心…", null, delegate { manager.ShowMain(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("删除分区…", null, delegate { manager.AskDelete(this); });
            return m;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (canvas != null) { canvas.Dispose(); canvas = null; }
                StopMenuMouseHook();
                if (menu != null) { menu.Dispose(); menu = null; }
                foreach (Bitmap b in iconCache.Values) { try { b.Dispose(); } catch { } }
                iconCache.Clear();
                foreach (Bitmap b in labelCache.Values) { if (b != null) { try { b.Dispose(); } catch { } } }
                labelCache.Clear();
                titleFont.Dispose(); hintFont.Dispose(); smallFont.Dispose();
            }
            base.Dispose(disposing);
        }

        // UI Automation：按需（pull）暴露分区与当前页图标，供读屏软件及外部 agent 读取
        protected override void WndProc(ref Message m)
        {
            const int WM_GETOBJECT = 0x003D;
            // UIA/MSAA 请求根对象用 OBJID_CLIENT (0xFFFFFFFC)，兼容 0xFFFFFFFF；
            // Win64 下 LParam 是 32 位值零扩展，必须按低 32 位比较，不能直接用 new IntPtr(-4)。
            long objId = m.LParam.ToInt64() & 0xFFFFFFFFL;
            // UIA 请求根对象用 UIA_ROOT_OBJECT_ID (0xFFFFFFE7) 等，MSAA 用 OBJID_CLIENT (0xFFFFFFFC)
            if (m.Msg == WM_GETOBJECT && (objId == 0xFFFFFFE7L || objId == 0xFFFFFFF4L
                || objId == 0xFFFFFFFCL || objId == 0xFFFFFFFFL))
            {
                if (uiaProvider == null) uiaProvider = new FenceUiaProvider(Handle, this);
                m.Result = AutomationInteropProvider.ReturnRawElementProvider(Handle, m.WParam, m.LParam, uiaProvider);
                return;
            }
            base.WndProc(ref m);
        }

        internal List<UiaItemInfo> UiaItems()
        {
            List<UiaItemInfo> list = new List<UiaItemInfo>();
            if (Data == null || Data.Collapsed || Data.Items == null) return list;
            foreach (HitRect hit in hits)
            {
                bool isDir = Directory.Exists(Path.Combine(StorageDir, hit.FileName));
                Rectangle r = hit.Rect;
                list.Add(new UiaItemInfo(DisplayNameOf(hit.FileName, isDir),
                    new Rectangle(x + r.X, y + r.Y, r.Width, r.Height)));
            }
            return list;
        }
    }
}
