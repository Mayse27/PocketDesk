// PocketDesk · 从 Wallpaper Engine 的 config.json 读一次「桌面图标不透明度」（general/user/iconopacity）
// 只在启动时和用户点「同步 Wallpaper」按钮时各读一次，不轮询、不写回任何东西。
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PocketDesk
{
    internal static class IconOpacitySync
    {
        public const int FullOpacity = 100;

        // Wallpaper Engine 的 config.json 是固定缩进的 JSON；iconopacity 是唯一的整数/小数值。
        // 只取它，不解析整份配置，也不写回任何东西。
        private static readonly Regex OpacityKey = new Regex(
            "\"iconopacity\"\\s*:\\s*([0-9]+(?:\\.[0-9]+)?)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>从一份 config.json 读出图标不透明度（0–100）。读不到或没有这个键时返回 false。</summary>
        public static bool TryReadOpacity(string configPath, out int percent)
        {
            percent = FullOpacity;
            if (string.IsNullOrEmpty(configPath) || !File.Exists(configPath)) return false;
            try
            {
                string text;
                using (FileStream fs = new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
                    text = sr.ReadToEnd();
                Match m = OpacityKey.Match(text);
                if (!m.Success) return false;
                double v;
                if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
                if (double.IsNaN(v) || double.IsInfinity(v)) return false;
                if (v < 0) v = 0;
                if (v > 100) v = 100;
                percent = (int)Math.Round(v);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 读一次 Wallpaper Engine 当前的图标不透明度。按顺序找：运行中的 Wallpaper Engine 自己的
        /// config.json（wallpaper64 / wallpaper32）→ 上次记住的路径 savedConfigPath（开机后它还没启动时用）。
        /// 只读文件，不管 Wallpaper Engine 进程是不是还开着；读不到返回 false，不瞎猜一个值。
        /// 环境变量 POCKETDESK_WE_CONFIG 仅供隔离测试：设了就只读它，不再去碰本机真实的 Wallpaper Engine。
        /// </summary>
        public static bool TrySync(string savedConfigPath, out int percent, out string configPath)
        {
            percent = FullOpacity;
            configPath = "";

            string testCfg = Environment.GetEnvironmentVariable("POCKETDESK_WE_CONFIG");
            if (!string.IsNullOrEmpty(testCfg))
            {
                configPath = testCfg;
                return TryReadOpacity(testCfg, out percent);
            }

            string[] names = { "wallpaper64", "wallpaper32" };
            foreach (string name in names)
            {
                Process[] procs;
                try { procs = Process.GetProcessesByName(name); }
                catch { continue; }
                foreach (Process p in procs)
                {
                    using (p)
                    {
                        try
                        {
                            string exe = p.MainModule.FileName;
                            if (string.IsNullOrEmpty(exe)) continue;
                            string cfg = Path.Combine(Path.GetDirectoryName(exe), "config.json");
                            int v;
                            if (TryReadOpacity(cfg, out v))
                            {
                                percent = v;
                                configPath = cfg;
                                return true;
                            }
                        }
                        catch { }
                    }
                }
            }

            if (!string.IsNullOrEmpty(savedConfigPath))
            {
                int v;
                if (TryReadOpacity(savedConfigPath, out v))
                {
                    percent = v;
                    configPath = savedConfigPath;
                    return true;
                }
            }
            return false;
        }
    }
}
