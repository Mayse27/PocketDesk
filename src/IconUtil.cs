// PocketDesk · 图标提取（Shell 大图标，带透明通道）
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace PocketDesk
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage([In] Native.SIZE size, int flags, out IntPtr phbm);
    }

    internal static class IconUtil
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [StructLayout(LayoutKind.Sequential)]
        private struct GDI_BITMAP
        {
            public int bmType;
            public int bmWidth;
            public int bmHeight;
            public int bmWidthBytes;
            public ushort bmPlanes;
            public ushort bmBitsPixel;
            public IntPtr bmBits;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GDI_BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
        private static extern int GetObject(IntPtr hgdiobj, int cbBuffer, out GDI_BITMAP lpvObject);

        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint cLines, byte[] lpvBits,
            ref GDI_BITMAPINFOHEADER lpbmi, uint usage);

        /// <summary>
        /// 把 Shell 返回的 32bpp HBITMAP 转成带 alpha 的 GDI+ 位图。
        /// Image.FromHbitmap 会丢掉 alpha，把透明像素变成实心黑块，所以这里自己读 DIB 像素。
        /// </summary>
        private static Bitmap AlphaBitmapFromHBitmap(IntPtr hbm)
        {
            GDI_BITMAP bm;
            if (GetObject(hbm, Marshal.SizeOf(typeof(GDI_BITMAP)), out bm) == 0) return null;
            int w = bm.bmWidth, h = bm.bmHeight;
            if (w <= 0 || h <= 0 || bm.bmBitsPixel != 32) return null;
            byte[] pixels = new byte[w * h * 4];
            GDI_BITMAPINFOHEADER bi = new GDI_BITMAPINFOHEADER();
            bi.biSize = (uint)Marshal.SizeOf(typeof(GDI_BITMAPINFOHEADER));
            bi.biWidth = w;
            bi.biHeight = -h; // top-down
            bi.biPlanes = 1;
            bi.biBitCount = 32;
            bi.biCompression = 0; // BI_RGB
            IntPtr dc = Native.GetDC(IntPtr.Zero);
            int lines;
            try { lines = GetDIBits(dc, hbm, 0, (uint)h, pixels, ref bi, 0); }
            finally { Native.ReleaseDC(IntPtr.Zero, dc); }
            if (lines == 0) return null;
            // 判断 alpha 是否已预乘：有半透明像素的 RGB 大于 alpha，或者 alpha=0 但 RGB 非零，说明是直通 alpha
            bool premultiplied = true;
            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                int a = pixels[i + 3];
                if (a < 255 && (pixels[i] > a || pixels[i + 1] > a || pixels[i + 2] > a)) { premultiplied = false; break; }
            }
            PixelFormat fmt = premultiplied ? PixelFormat.Format32bppPArgb : PixelFormat.Format32bppArgb;
            Bitmap bmp = new Bitmap(w, h, fmt);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, fmt);
            try
            {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(pixels, y * w * 4, IntPtr.Add(bd.Scan0, y * bd.Stride), w * 4);
            }
            finally { bmp.UnlockBits(bd); }
            return bmp;
        }

        private const uint SHGFI_ICON = 0x100;
        private const uint SHGFI_LARGEICON = 0x0;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x10;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;

        /// <summary>返回 px×px 的 PARGB 位图（图标居中，带透明底）。失败返回一个简单占位图。</summary>
        public static Bitmap GetIcon(string path, int px)
        {
            Bitmap result = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                bool drawn = false;
                try
                {
                    Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                    IShellItemImageFactory fac = null;
                    SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out fac);
                    if (fac != null)
                    {
                        IntPtr hbm;
                        // ICONONLY | BIGGERSIZEOK
                        int hr = fac.GetImage(new Native.SIZE(px, px), 0x4 | 0x1, out hbm);
                        if (hr == 0 && hbm != IntPtr.Zero)
                        {
                            try
                            {
                                using (Bitmap raw = AlphaBitmapFromHBitmap(hbm))
                                {
                                    if (raw == null) throw new InvalidOperationException("HBITMAP conversion failed");
                                    float scale = Math.Min((float)px / raw.Width, (float)px / raw.Height);
                                    int dw = Math.Max(1, (int)Math.Round(raw.Width * scale));
                                    int dh = Math.Max(1, (int)Math.Round(raw.Height * scale));
                                    g.DrawImage(raw, new Rectangle((px - dw) / 2, (px - dh) / 2, dw, dh));
                                }
                                drawn = true;
                            }
                            finally
                            {
                                Native.DeleteObject(hbm);
                            }
                        }
                        Marshal.ReleaseComObject(fac);
                    }
                }
                catch
                {
                    drawn = false;
                }

                if (!drawn)
                {
                    SHFILEINFO sh = new SHFILEINFO();
                    uint attr = 0;
                    uint flags = SHGFI_ICON | SHGFI_LARGEICON;
                    if (!PathUtil.ExistsPath(path))
                    {
                        flags |= SHGFI_USEFILEATTRIBUTES;
                        attr = File.Exists(path) ? FILE_ATTRIBUTE_NORMAL : FILE_ATTRIBUTE_DIRECTORY;
                    }
                    IntPtr r = SHGetFileInfo(path, attr, ref sh, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), flags);
                    if (r != IntPtr.Zero && sh.hIcon != IntPtr.Zero)
                    {
                        try
                        {
                            using (Icon ic = Icon.FromHandle(sh.hIcon))
                            {
                                using (Bitmap raw = ic.ToBitmap())
                                {
                                    float scale = Math.Min((float)px / raw.Width, (float)px / raw.Height);
                                    int dw = Math.Max(1, (int)Math.Round(raw.Width * scale));
                                    int dh = Math.Max(1, (int)Math.Round(raw.Height * scale));
                                    g.DrawImage(raw, new Rectangle((px - dw) / 2, (px - dh) / 2, dw, dh));
                                }
                            }
                            drawn = true;
                        }
                        finally
                        {
                            Native.DestroyIcon(sh.hIcon);
                        }
                    }
                }

                if (!drawn)
                {
                    // 兜底：一个简单的小方块，至少能点开
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(200, 220, 240)))
                        g.FillRectangle(b, px / 5, px / 5, px * 3 / 5, px * 3 / 5);
                }
            }
            return result;
        }
    }
}
