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
        public static Color AccentLight = Color.FromArgb(232, 243, 252);
        public static Color Line = Color.FromArgb(216, 224, 232);
        public static Color PageBack = Color.FromArgb(246, 249, 252);
    }
}
