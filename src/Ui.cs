// PocketDesk · 绘制与界面小工具
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PocketDesk
{
    internal static class DrawUtil
    {
        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            if (radius <= 0.1f)
            {
                p.AddRectangle(r);
                return p;
            }
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal static class Ui
    {
        public const string FontName = "Microsoft YaHei UI";

        public static Font Font(float px, FontStyle style)
        {
            return new Font(FontName, px, style, GraphicsUnit.Pixel);
        }

        public static Font Font(float px)
        {
            return Font(px, FontStyle.Regular);
        }

        public static Color Ink = Color.FromArgb(26, 36, 52);
        public static Color SubInk = Color.FromArgb(95, 108, 124);
        public static Color Accent = Color.FromArgb(43, 108, 176);
        public static Color AccentHover = Color.FromArgb(56, 126, 198);
        public static Color AccentDown = Color.FromArgb(34, 92, 152);
        public static Color AccentLight = Color.FromArgb(232, 243, 252);
        public static Color Line = Color.FromArgb(216, 224, 232);
        public static Color PageBack = Color.FromArgb(246, 249, 252);
        public static Color CardBack = Color.White;
        public static Color CardBorder = Color.FromArgb(220, 228, 236);
        public static Color SoftBtnBorder = Color.FromArgb(210, 219, 228);
        public static Color SoftBtnHover = Color.FromArgb(240, 245, 250);
        public static Color SoftBtnDown = Color.FromArgb(228, 236, 245);
        public static Color DangerInk = Color.FromArgb(180, 48, 48);
        public static Color DangerHover = Color.FromArgb(253, 241, 241);
        public static Color DangerDown = Color.FromArgb(248, 226, 226);
        public static Color DangerBorder = Color.FromArgb(235, 188, 188);
        public static Color PillBack = Color.FromArgb(236, 242, 248);
        public static Color PillBorder = Color.FromArgb(216, 226, 236);
    }

    internal sealed class CardPanel : Panel
    {
        public float Radius = 10f;
        public Color BorderColor = Ui.CardBorder;
        public Color FillColor = Ui.CardBack;

        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.PageBack;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Ui.PageBack);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = DrawUtil.RoundRect(rect, Radius))
            {
                using (SolidBrush br = new SolidBrush(FillColor))
                    g.FillPath(br, path);
                using (Pen pen = new Pen(BorderColor, 1f))
                    g.DrawPath(pen, path);
            }
        }
    }

    internal enum ButtonVariant { Primary, Secondary, Danger }

    internal sealed class RoundedButton : Button
    {
        public float Radius = 6f;
        public ButtonVariant Variant = ButtonVariant.Secondary;
        private bool isHover = false;
        private bool isDown = false;

        public RoundedButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
        }

        protected override void OnMouseEnter(EventArgs e) { isHover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { isHover = false; isDown = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left) { isDown = true; Invalidate(); }
            base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent) { isDown = false; Invalidate(); base.OnMouseUp(mevent); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parentBg = Parent != null ? (Parent is CardPanel ? ((CardPanel)Parent).FillColor : Parent.BackColor) : Ui.PageBack;
            g.Clear(parentBg);

            Color fill, border, text;
            if (!Enabled)
            {
                fill = Color.FromArgb(245, 247, 250);
                border = Color.FromArgb(224, 230, 236);
                text = Color.FromArgb(160, 170, 182);
            }
            else if (Variant == ButtonVariant.Primary)
            {
                fill = isDown ? Ui.AccentDown : (isHover ? Ui.AccentHover : Ui.Accent);
                border = fill;
                text = Color.White;
            }
            else if (Variant == ButtonVariant.Danger)
            {
                fill = isDown ? Ui.DangerDown : (isHover ? Ui.DangerHover : Color.White);
                border = (isHover || isDown) ? Ui.DangerBorder : Ui.SoftBtnBorder;
                text = (isHover || isDown) ? Ui.DangerInk : Color.FromArgb(132, 62, 62);
            }
            else
            {
                fill = isDown ? Ui.SoftBtnDown : (isHover ? Ui.SoftBtnHover : Color.White);
                border = Ui.SoftBtnBorder;
                text = Ui.Ink;
            }

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = DrawUtil.RoundRect(rect, Radius))
            {
                using (SolidBrush br = new SolidBrush(fill))
                    g.FillPath(br, path);
                if (Variant != ButtonVariant.Primary || !Enabled)
                {
                    using (Pen pen = new Pen(border, 1f))
                        g.DrawPath(pen, path);
                }
            }

            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(2, 0, Width - 4, Height), text, flags);
        }
    }

    internal sealed class PillLabel : Control
    {
        public float Radius = 6f;
        public Color FillColor = Ui.PillBack;
        public Color BorderColor = Ui.PillBorder;

        public PillLabel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ForeColor = Ui.SubInk;
            Font = Ui.Font(12.5f);
            Size = new Size(200, 28);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Ui.PageBack);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = DrawUtil.RoundRect(rect, Radius))
            {
                using (SolidBrush br = new SolidBrush(FillColor))
                    g.FillPath(br, path);
                using (Pen pen = new Pen(BorderColor, 1f))
                    g.DrawPath(pen, path);
            }
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(4, 0, Width - 8, Height), ForeColor, flags);
        }
    }

    internal sealed class HelpBadge : Control
    {
        private readonly ToolTip tip;
        private string tipText = "";
        private bool isHover = false;
        private bool tipOpenByClick = false;
        private readonly Font qFont;

        public string TipText
        {
            get { return tipText; }
            set
            {
                tipText = value ?? "";
                if (tip != null) tip.SetToolTip(this, tipText);
            }
        }

        public HelpBadge(ToolTip sharedTip, string text)
        {
            tip = sharedTip;
            qFont = Ui.Font(11.5f, FontStyle.Bold);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(19, 19);
            Cursor = Cursors.Help;
            TabStop = false;
            TipText = text;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            isHover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            isHover = false;
            if (tipOpenByClick && tip != null)
            {
                tip.Hide(this);
                tipOpenByClick = false;
            }
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (tip == null || string.IsNullOrEmpty(tipText)) return;
            tipOpenByClick = true;
            tip.Show(tipText, this, Width + 6, -4, 9000);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parentBg = Parent != null ? (Parent is CardPanel ? ((CardPanel)Parent).FillColor : Parent.BackColor) : Ui.PageBack;
            g.Clear(parentBg);

            RectangleF r = new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f);
            Color fill = isHover ? Ui.AccentLight : Color.FromArgb(248, 250, 252);
            Color border = isHover ? Ui.Accent : Color.FromArgb(196, 206, 218);
            Color ink = isHover ? Ui.Accent : Ui.SubInk;

            using (SolidBrush br = new SolidBrush(fill))
                g.FillEllipse(br, r);
            using (Pen pen = new Pen(border, 1f))
                g.DrawEllipse(pen, r);

            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, "?", qFont, new Rectangle(0, 0, Width, Height - 1), ink, flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) qFont.Dispose();
            base.Dispose(disposing);
        }
    }
}
