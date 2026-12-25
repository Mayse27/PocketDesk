// PocketDesk · 全屏画框覆盖层：在桌面上拖一个矩形，松手即生成分区
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PocketDesk
{
    public class DrawOverlay : Form
    {
        private readonly FenceManager manager;
        private readonly bool mainWasVisible;
        private readonly Rectangle vs;
        private LayeredCanvas canvas;
        private Point p0, p1;
        private bool down;
        private string note = "";
        private Rectangle picked = Rectangle.Empty;
        private readonly Font hintFont, noteFont, sizeFont;

        public DrawOverlay(FenceManager mgr, bool mainVisible)
        {
            manager = mgr;
            mainWasVisible = mainVisible;
            vs = SystemInformation.VirtualScreen;

            hintFont = Ui.Font(17f, FontStyle.Bold);
            noteFont = Ui.Font(16f);
            sizeFont = Ui.Font(15f, FontStyle.Bold);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = vs;
            TopMost = true;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            Text = "PocketDesk 画框模式";
            doubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        private bool doubleBuffered;
        protected override bool DoubleBuffered
        {
            get { return doubleBuffered; }
            set { doubleBuffered = value; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // 画面由 UpdateLayeredWindow 呈现
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Render();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Native.SetForegroundWindow(Handle);
            Render();
        }

        private static Rectangle RectFromPoints(Point a, Point b)
        {
            int l = Math.Min(a.X, b.X), t = Math.Min(a.Y, b.Y);
            int r = Math.Max(a.X, b.X), bt = Math.Max(a.Y, b.Y);
            return new Rectangle(l, t, r - l, bt - t);
        }

        private void Render()
        {
            if (!IsHandleCreated) return;
            int W = vs.Width, H = vs.Height;
            if (canvas == null) canvas = new LayeredCanvas(W, H);
            Graphics g = canvas.G;

            g.Clear(Color.FromArgb(96, 8, 14, 26));

            // 顶部提示条
            string hint = "按住左键拖一个框，松手就建好分区    ·    Esc / 右键取消";
            SizeF sz = g.MeasureString(hint, hintFont);
            float bh = 46f, bw = Math.Min(W - 40f, sz.Width + 70f);
            float bx = (W - bw) / 2f, by = 30f;
            using (GraphicsPath path = DrawUtil.RoundRect(new RectangleF(bx, by, bw, bh), bh / 2f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(242, 250, 252, 255)))
            {
                g.FillPath(b, path);
            }
            using (SolidBrush b = new SolidBrush(Ui.Accent))
                g.FillEllipse(b, bx + 16f, by + bh / 2f - 4f, 8f, 8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 22, 34, 56)))
                g.DrawString(hint, hintFont, b, new PointF(bx + 36f, by + (bh - sz.Height) / 2f));

            if (down)
            {
                Rectangle r = RectFromPoints(p0, p1);
                r.Intersect(new Rectangle(0, 0, W, H));
                if (r.Width > 0 && r.Height > 0)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(46, 124, 204, 255)))
                        g.FillRectangle(b, r);
                    using (Pen p = new Pen(Color.FromArgb(250, 124, 214, 255), 3f))
                        g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);

                    // 四角的小角标
                    int k = Math.Min(16, Math.Min(r.Width, r.Height) / 3);
                    using (Pen wp = new Pen(Color.White, 2.2f))
                    {
                        wp.StartCap = LineCap.Round;
                        wp.EndCap = LineCap.Round;
                        // 左上
                        g.DrawLine(wp, r.Left, r.Top + k, r.Left, r.Top); g.DrawLine(wp, r.Left, r.Top, r.Left + k, r.Top);
                        // 右上
                        g.DrawLine(wp, r.Right - k, r.Top, r.Right, r.Top); g.DrawLine(wp, r.Right, r.Top, r.Right, r.Top + k);
                        // 左下
                        g.DrawLine(wp, r.Left, r.Bottom - k, r.Left, r.Bottom); g.DrawLine(wp, r.Left, r.Bottom, r.Left + k, r.Bottom);
                        // 右下
                        g.DrawLine(wp, r.Right - k, r.Bottom, r.Right, r.Bottom); g.DrawLine(wp, r.Right, r.Bottom, r.Right, r.Bottom - k);
                    }

                    string lab = r.Width + " × " + r.Height + " px";
                    SizeF ls = g.MeasureString(lab, sizeFont);
                    float lx = r.X + 10f, ly = r.Y - 36f;
                    if (ly < by + bh + 8f) ly = r.Y + 10f;
                    if (lx + ls.Width + 24f > W) lx = W - ls.Width - 34f;
                    using (GraphicsPath lp = DrawUtil.RoundRect(new RectangleF(lx, ly, ls.Width + 22f, ls.Height + 10f), 8f))
                    using (SolidBrush lb = new SolidBrush(Color.FromArgb(225, 20, 30, 46)))
                        g.FillPath(lb, lp);
                    using (SolidBrush tb = new SolidBrush(Color.White))
                        g.DrawString(lab, sizeFont, tb, new PointF(lx + 11f, ly + 4f));
                }
            }
            else if (note.Length > 0)
            {
                SizeF ns = g.MeasureString(note, noteFont);
                float nw = ns.Width + 44f, nh = ns.Height + 24f;
                float nx = (W - nw) / 2f, ny = H / 2f - nh / 2f;
                using (GraphicsPath np = DrawUtil.RoundRect(new RectangleF(nx, ny, nw, nh), 12f))
                using (SolidBrush nb = new SolidBrush(Color.FromArgb(230, 30, 38, 54)))
                    g.FillPath(nb, np);
                using (SolidBrush tb = new SolidBrush(Color.White))
                    g.DrawString(note, noteFont, tb, new PointF(nx + 22f, ny + 11f));
            }

            canvas.Present(Handle, vs.Left, vs.Top);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) { Close(); return; }
            if (e.Button == MouseButtons.Left)
            {
                down = true;
                p0 = p1 = e.Location;
                note = "";
                Render();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (down)
            {
                p1 = e.Location;
                Render();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !down) return;
            p1 = e.Location;
            Rectangle r = RectFromPoints(p0, p1);
            r.Intersect(new Rectangle(0, 0, vs.Width, vs.Height));
            if (r.Width >= 120 && r.Height >= 80)
            {
                down = false;
                picked = new Rectangle(r.X + vs.Left, r.Y + vs.Top, r.Width, r.Height);
                Close();
            }
            else
            {
                down = false;
                note = "框太小了，至少拖到 120 × 80 再松手";
                Render();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            Rectangle? result = picked.IsEmpty ? (Rectangle?)null : picked;
            manager.NotifyOverlayClosed(result, mainWasVisible);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (canvas != null) { canvas.Dispose(); canvas = null; }
                hintFont.Dispose(); noteFont.Dispose(); sizeFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
