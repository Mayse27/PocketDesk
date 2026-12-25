// 分区图标文字：按系统桌面标题的字体（注册表 IconFont）和 ClearType 子像素栅格化来画。
// 原生实测（2560×1600，Wallpaper Engine 图标不透明度 67%）：白字本身也淡到约 67%，
// 字下面是向下晕开的软黑影（峰值约 0.4，逐行衰减），不是 GDI+ 硬描边。
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace PocketDesk
{
    internal static class NativeText
    {
        private const uint DT_CENTER = 0x00000001;
        private const uint DT_VCENTER = 0x00000004;
        private const uint DT_SINGLELINE = 0x00000020;
        private const uint DT_NOPREFIX = 0x00000800;
        private const uint DT_END_ELLIPSIS = 0x00008000;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFontW(int cHeight, int cWidth, int cEscapement, int cOrientation,
            int cWeight, uint bItalic, uint bUnderline, uint bStrikeOut, uint iCharSet, uint iOutPrecision,
            uint iClipPrecision, uint iQuality, uint iPitchAndFamily, string pszFaceName);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr hdc, uint color);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int DrawTextW(IntPtr hdc, string text, int cch, ref RECT rect, uint flags);

        public static readonly string FaceName;
        public static readonly int PixelHeight;
        public static readonly int Weight;

        static NativeText()
        {
            // HKCU\Control Panel\Desktop\WindowMetrics\IconFont 就是 Explorer 桌面图标标题用的 LOGFONTW。
            // 150% 缩放时这里通常是 -18（18 物理像素 = 9pt@96dpi×1.5）、Regular(400)、Microsoft YaHei UI。
            string face = "Microsoft YaHei UI";
            int height = -18, weight = 400;
            try
            {
                byte[] b = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop\WindowMetrics", "IconFont", null) as byte[];
                if (b != null && b.Length >= 92)
                {
                    int h = BitConverter.ToInt32(b, 0);
                    int w = BitConverter.ToInt32(b, 16);
                    int faceLen = b.Length - 28;
                    string f = Encoding.Unicode.GetString(b, 28, Math.Min(64, faceLen)).TrimEnd('\0');
                    if (h < 0 && h >= -80) height = h;
                    if (w >= 100 && w <= 900) weight = w;
                    if (!string.IsNullOrEmpty(f) && f.Trim().Length > 0) face = f.Trim();
                }
            }
            catch { }
            FaceName = face;
            PixelHeight = height;
            Weight = weight;
        }

        /// <summary>用系统字体和 GDI ClearType 栅格化，返回每像素的 R/G/B 子像素覆盖度（黑底白字）。</summary>
        private static byte[] Coverage(string text, int width, int height)
        {
            byte[] result = new byte[width * height * 3];
            using (Bitmap mask = new Bitmap(width, height, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(mask))
                {
                    g.Clear(Color.Black);
                    IntPtr hdc = g.GetHdc();
                    IntPtr font = IntPtr.Zero, old = IntPtr.Zero;
                    try
                    {
                        // CLEARTYPE_QUALITY：和桌面标题同一套子像素栅格化，三个通道在边缘强度不同，字更实、更接近原生。
                        font = CreateFontW(PixelHeight, 0, 0, 0, Weight, 0, 0, 0, 1, 0, 0, 5, 0, FaceName);
                        if (font == IntPtr.Zero) return result;
                        old = SelectObject(hdc, font);
                        SetBkMode(hdc, 1);
                        SetTextColor(hdc, 0x00FFFFFF);
                        RECT r = new RECT();
                        r.Left = 0; r.Top = 0; r.Right = width; r.Bottom = height;
                        DrawTextW(hdc, text, text.Length, ref r,
                            DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS | DT_NOPREFIX);
                    }
                    finally
                    {
                        if (old != IntPtr.Zero) SelectObject(hdc, old);
                        if (font != IntPtr.Zero) DeleteObject(font);
                        g.ReleaseHdc(hdc);
                    }
                }
                BitmapData d = mask.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try
                {
                    byte[] row = new byte[Math.Abs(d.Stride)];
                    for (int y = 0; y < height; y++)
                    {
                        Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row, 0, Math.Abs(d.Stride));
                        for (int x = 0; x < width; x++)
                        {
                            int i = x * 4;
                            // 黑底白字的 32bpp DIB 是 B,G,R,0；ClearType 下三个通道分别是三个子像素的覆盖度。
                            int o = (y * width + x) * 3;
                            result[o] = row[i + 2];
                            result[o + 1] = row[i + 1];
                            result[o + 2] = row[i];
                        }
                    }
                }
                finally { mask.UnlockBits(d); }
            }
            return result;
        }

        // 从原生截图反推的影像扩散：笔画下方 1..4 行明显变暗，字与字之间的空隙也被晕开。
        // 纵向用向下多拷贝叠加，横向是半径 4px 的钟形晕开（σ≈1.6px），再按实测暗度加权。
        private static readonly double[] ShadowY = { 0.40, 0.288, 0.252, 0.252, 0.054, 0.011, 0.0 };
        private static readonly double[] ShadowX = { 0.011, 0.043, 0.115, 0.206, 0.251, 0.206, 0.115, 0.043, 0.011 };

        public static Bitmap RenderLabel(string text, int width, int height, Color fill)
        {
            return RenderLabel(text, width, height, fill, 1f);
        }

        /// <summary>
        /// 生成预乘 ARGB 的文字贴图。白字的覆盖度按 opacity 淡出（原生 67% 时就是淡的）；
        /// 下面的软黑影保持实测的暗度，不被提亮，也不会像硬描边那样把字圈起来。
        /// </summary>
        public static Bitmap RenderLabel(string text, int width, int height, Color fill, float opacity)
        {
            if (string.IsNullOrEmpty(text) || width <= 0 || height <= 0) return null;
            if (opacity <= 0f) return null;
            if (opacity > 1f) opacity = 1f;
            byte[] raw = Coverage(text, width, height);
            bool any = false;
            for (int i = 0; i < raw.Length; i++) { if (raw[i] != 0) { any = true; break; } }
            if (!any) return null;

            int n = width * height;
            double[] cov = new double[n];
            for (int i = 0; i < n; i++)
                cov[i] = (raw[i * 3] + raw[i * 3 + 1] + raw[i * 3 + 2]) / (3.0 * 255.0);
            double[] hx = new double[n];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    double s = 0;
                    for (int k = 0; k < ShadowX.Length; k++)
                    {
                        int xx = x + k - 4;
                        if (xx >= 0 && xx < width) s += cov[y * width + xx] * ShadowX[k];
                    }
                    hx[y * width + x] = s;
                }
            }

            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            BitmapData d = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                byte[] row = new byte[width * 4];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int idx = y * width + x;
                        int pr = raw[idx * 3], pg = raw[idx * 3 + 1], pb = raw[idx * 3 + 2];
                        int pmax = Math.Max(pr, Math.Max(pg, pb));
                        double fillA = pmax * opacity; // 0..255，三通道里最实的子像素决定这块白字的覆盖度
                        // 阴影只留在字的外面：字形内部不垫黑影，否则原生实测的满覆盖区不会这么亮。
                        double sa = 0;
                        if (pmax == 0)
                        {
                            for (int k = 0; k < ShadowY.Length; k++)
                            {
                                int yy = y - k;
                                if (yy >= 0) sa += ShadowY[k] * hx[yy * width + x];
                            }
                            if (sa > 1) sa = 1;
                        }
                        double alpha = fillA + sa * (255.0 - fillA);
                        int i = x * 4;
                        // 预乘色：ClearType 各子像素的彩边保留，再乘填充色和整体不透明度。
                        row[i] = (byte)Math.Round(pb * (fill.B / 255.0) * opacity);
                        row[i + 1] = (byte)Math.Round(pg * (fill.G / 255.0) * opacity);
                        row[i + 2] = (byte)Math.Round(pr * (fill.R / 255.0) * opacity);
                        row[i + 3] = (byte)Math.Round(alpha);
                    }
                    Marshal.Copy(row, 0, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row.Length);
                }
            }
            finally { bmp.UnlockBits(d); }
            return bmp;
        }
    }
}
