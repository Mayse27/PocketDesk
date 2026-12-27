// PocketDesk · 数据模型、调色板与配置持久化
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Xml.Serialization;

namespace PocketDesk
{
    public class FenceData
    {
        private string title = "";

        public string Id { get; set; }
        /// <summary>收纳目录名：老分区为空（用 Id），新建分区升级为可读名，改分区标题不会搬动文件。</summary>
        public string StorageName { get; set; }
        /// <summary>分区标题。允许空字符串和纯空白：用户故意不要标题时原样保留，不回退成占位名。</summary>
        [XmlIgnore]
        public string Title
        {
            get { return title; }
            set { title = value ?? ""; }
        }
        /// <summary>写进 state.xml 的标题。纯空白标题直接进 XML 会被解析器吞掉，所以这类值改由 TitleRaw 保存。</summary>
        [XmlElement("Title")]
        public string TitleText
        {
            get { return string.IsNullOrWhiteSpace(title) ? "" : title; }
            set { if (!string.IsNullOrEmpty(value)) title = value; }
        }
        /// <summary>仅当标题是空串/纯空白时出现：UTF-16 字节的 Base64，读回后一字不差。</summary>
        [XmlElement("TitleRaw")]
        public string TitleRaw
        {
            get
            {
                string t = title ?? "";
                if (t.Length == 0 || !string.IsNullOrWhiteSpace(t)) return null;
                return Convert.ToBase64String(Encoding.Unicode.GetBytes(t));
            }
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                try { title = Encoding.Unicode.GetString(Convert.FromBase64String(value)); }
                catch { }
            }
        }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        /// <summary>背景透明度百分比：0=完全不透明，100=全透明（只显示图标）。越高越透。</summary>
        public int Transparency { get; set; }
        public string ColorHex { get; set; }
        public bool Locked { get; set; }
        /// <summary>是否收起成只剩标题栏（Height 仍保存展开时的高度）。</summary>
        public bool Collapsed { get; set; }
        public List<string> Items { get; set; }
        /// <summary>只复制进来、原件因权限仍留在原处的条目：每项为「收纳名|原始完整路径」。</summary>
        public List<string> CopiedItems { get; set; }
        /// <summary>手动摆放过的图标位置：每项为「收纳名|页|分区内X|分区内Y」（X/Y 是 128×120 图标格的左上角）。</summary>
        public List<string> IconPositions { get; set; }
        /// <summary>这些固定坐标是在多大的网格里排的（列数、行数）；尺寸导致的容量变化时用来触发一次自动重排。</summary>
        public int IconLayoutCols { get; set; }
        public int IconLayoutRows { get; set; }
        /// <summary>排这份固定坐标时的分区像素尺寸；哪怕列数没变，宽高变了也要重新对齐格子。</summary>
        public int IconLayoutWidth { get; set; }
        public int IconLayoutHeight { get; set; }
        /// <summary>用户手动拖到空格留下的自由排布；启动迁移时不主动压紧，删除/还回等收纳变化后仍按吸附规则补齐。</summary>
        public bool IconLayoutCustom { get; set; }

        public FenceData()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = "";
            Width = 300;
            Height = 300;
            Transparency = 55;
            ColorHex = Palette.DefaultHex;
            Locked = false;
            Collapsed = false;
            Items = new List<string>();
            CopiedItems = new List<string>();
            IconPositions = new List<string>();
            IconLayoutCols = 0;
            IconLayoutRows = 0;
            IconLayoutWidth = 0;
            IconLayoutHeight = 0;
            IconLayoutCustom = false;
        }

        [XmlIgnore]
        public bool HasIconPositions
        {
            get { return IconPositions != null && IconPositions.Count > 0; }
        }

        /// <summary>读某个图标保存的位置；没有就返回 false。</summary>
        public bool TryGetIconPosition(string item, out int posPage, out int px, out int py)
        {
            posPage = 0; px = 0; py = 0;
            if (IconPositions == null || string.IsNullOrEmpty(item)) return false;
            foreach (string e in IconPositions)
            {
                string[] a = (e ?? "").Split('|');
                if (a.Length != 4 || !string.Equals(a[0], item, StringComparison.OrdinalIgnoreCase)) continue;
                if (int.TryParse(a[1], out posPage) && int.TryParse(a[2], out px) && int.TryParse(a[3], out py)) return true;
            }
            return false;
        }

        public void RemoveIconPosition(string item)
        {
            if (IconPositions == null || string.IsNullOrEmpty(item)) return;
            IconPositions.RemoveAll(delegate(string e)
            {
                int bar = (e ?? "").IndexOf('|');
                string nm = bar >= 0 ? e.Substring(0, bar) : e;
                return string.Equals(nm, item, StringComparison.OrdinalIgnoreCase);
            });
        }

        public void SetIconPosition(string item, int posPage, int px, int py)
        {
            if (IconPositions == null) IconPositions = new List<string>();
            RemoveIconPosition(item);
            IconPositions.Add(item + "|" + posPage + "|" + px + "|" + py);
        }

        /// <summary>按透明度百分比得到背景 alpha（0..255）；100% 时 alpha=0，只绘制图标。</summary>
        public int BackgroundAlpha
        {
            get
            {
                int t = Math.Max(0, Math.Min(100, Transparency));
                return 255 - (int)Math.Round(255.0 * t / 100.0);
            }
        }
    }

    public class AppState
    {
        public int Version { get; set; }
        public string Hotkey { get; set; }
        /// <summary>图标和名字的不透明度 0–100。独立于分区的背景透明度，手动改或点按钮同步后保存。</summary>
        public int? IconOpacity { get; set; }
        /// <summary>上次找到的 Wallpaper Engine config.json 路径，开机后 Wallpaper Engine 还没启动时也能读一次。</summary>
        public string WallpaperConfigPath { get; set; }
        /// <summary>图标拖动时是否吸附到分区网格（对齐其它图标）；默认开启，关闭后可以任意摆放。</summary>
        public bool IconSnap { get; set; }
        /// <summary>旧版自动分类开关字段，仅兼容已有 state.xml；现在分类只由主人点按钮手动触发，没有定时后台扫描。</summary>
        public bool AutoClassify { get; set; }
        /// <summary>用户是否手动改过开机自动启动；为 false 时首次运行默认写入启动项。</summary>
        public bool AutoStartChosen { get; set; }
        public List<ClassifyRule> Rules { get; set; }
        public List<FenceData> Fences { get; set; }

        public AppState()
        {
            Version = 1;
            Hotkey = "Ctrl+Alt+N";
            IconOpacity = 100;
            WallpaperConfigPath = "";
            IconSnap = true;
            AutoClassify = false;
            AutoStartChosen = false;
            Rules = new List<ClassifyRule>();
            Fences = new List<FenceData>();
        }
    }

    /// <summary>一条桌面文件归类规则：按扩展名和/或文件名关键词，把匹配的桌面条目搬进指定分区。</summary>
    public class ClassifyRule
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string FenceId { get; set; }
        public bool Enabled { get; set; }
        /// <summary>逗号分隔的小写扩展名，如 ".docx,.pdf"；留空表示不限扩展名。</summary>
        public string Extensions { get; set; }
        /// <summary>逗号分隔的文件名关键词，任一命中即可；留空表示不限名称。</summary>
        public string NameContains { get; set; }
        /// <summary>是否也匹配文件夹（文件夹不看扩展名）。</summary>
        public bool IncludeFolders { get; set; }

        public ClassifyRule()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "";
            FenceId = "";
            Enabled = true;
            Extensions = "";
            NameContains = "";
            IncludeFolders = false;
        }
    }

    public static class Palette
    {
        public const string DefaultHex = "3A3E4A";

        public static readonly string[] Names = { "石墨", "深海", "樱花", "雾蓝", "薄荷", "暮紫", "暖棕", "午夜" };
        public static readonly string[] Hexes = { "3A3E4A", "1E3A5F", "B26A86", "4E7CA8", "3E8E7E", "6B5AA6", "8A5B44", "14161F" };

        public static Color ColorOf(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length < 6) hex = DefaultHex;
            try
            {
                int r = Convert.ToInt32(hex.Substring(0, 2), 16);
                int g = Convert.ToInt32(hex.Substring(2, 2), 16);
                int b = Convert.ToInt32(hex.Substring(4, 2), 16);
                return Color.FromArgb(r, g, b);
            }
            catch
            {
                return Color.FromArgb(58, 62, 74);
            }
        }

        public static string HexOf(Color c)
        {
            return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        public static string NameOf(string hex)
        {
            if (string.IsNullOrEmpty(hex)) hex = DefaultHex;
            for (int i = 0; i < Hexes.Length; i++)
                if (string.Equals(Hexes[i], hex, StringComparison.OrdinalIgnoreCase)) return Names[i];
            return "自定义";
        }

        public static int IndexOf(string hex)
        {
            if (string.IsNullOrEmpty(hex)) hex = DefaultHex;
            for (int i = 0; i < Hexes.Length; i++)
                if (string.Equals(Hexes[i], hex, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        /// <summary>亮底用深色字，暗底用白字。</summary>
        public static Color ForeColorOf(Color bg)
        {
            double lum = (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255.0;
            return lum > 0.62 ? Color.FromArgb(28, 32, 42) : Color.FromArgb(248, 250, 255);
        }
    }

    public static class PathUtil
    {
        public enum MoveOutcome { Moved, CopiedOnly, Cancelled }

        /// <summary>
        /// 带进度与取消的搬移：同卷仍走瞬时 Move，不弹进度；跨卷复制时逐文件回报字节、
        /// 复制完核对总字节数再删源，中途取消或失败会清理已复制的目标，原件始终保住。
        /// </summary>
        public static MoveOutcome MovePathWithProgress(string src, string dst,
            Action<long, long> onProgress, Func<bool> cancel)
        {
            bool isDir = Directory.Exists(src);
            if (isDir)
            {
                try { Directory.Move(src, dst); return MoveOutcome.Moved; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }

                string[] files = Directory.GetFiles(src, "*", SearchOption.AllDirectories);
                long total = 0;
                foreach (string f in files)
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
                if (onProgress != null) onProgress(0, total);
                long done = 0;
                try
                {
                    foreach (string f in files)
                    {
                        if (cancel != null && cancel()) { TryDeletePath(dst); return MoveOutcome.Cancelled; }
                        string rel = f.Substring(src.Length).TrimStart(Path.DirectorySeparatorChar);
                        string to = Path.Combine(dst, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        File.Copy(f, to, false);
                        long sz = new FileInfo(f).Length;
                        if (new FileInfo(to).Length != sz)
                            throw new IOException("复制后大小不一致：" + rel);
                        done += sz;
                        if (onProgress != null) onProgress(done, total);
                    }
                    // 空目录也要保留
                    foreach (string sub in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
                        Directory.CreateDirectory(Path.Combine(dst, sub.Substring(src.Length).TrimStart(Path.DirectorySeparatorChar)));
                    try { Directory.Delete(src, true); return MoveOutcome.Moved; }
                    catch (UnauthorizedAccessException) { return MoveOutcome.CopiedOnly; }
                    catch (IOException) { return MoveOutcome.CopiedOnly; }
                }
                catch
                {
                    TryDeletePath(dst);
                    throw;
                }
            }

            if (!File.Exists(src)) return MoveOutcome.Moved;
            try { File.Move(src, dst); return MoveOutcome.Moved; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            long size = new FileInfo(src).Length;
            if (onProgress != null) onProgress(0, size);
            if (cancel != null && cancel()) return MoveOutcome.Cancelled;
            try
            {
                File.Copy(src, dst, false);
                if (new FileInfo(dst).Length != size)
                    throw new IOException("复制后大小不一致：" + Path.GetFileName(src));
                if (onProgress != null) onProgress(size, size);
                try
                {
                    FileAttributes attr = File.GetAttributes(src);
                    if ((attr & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(src, attr & ~FileAttributes.ReadOnly);
                    File.Delete(src);
                    return MoveOutcome.Moved;
                }
                catch (UnauthorizedAccessException) { return MoveOutcome.CopiedOnly; }
                catch (IOException) { return MoveOutcome.CopiedOnly; }
            }
            catch
            {
                TryDeletePath(dst);
                throw;
            }
        }

        /// <summary>在 dir 下找一个不与现有文件/文件夹冲突的名字。</summary>
        public static string UniqueName(string dir, string name, bool isDir)
        {
            string candidate = name;
            int i = 1;
            while (File.Exists(Path.Combine(dir, candidate)) || Directory.Exists(Path.Combine(dir, candidate)))
            {
                i++;
                if (isDir)
                {
                    candidate = name + " (" + i + ")";
                }
                else
                {
                    string stem = Path.GetFileNameWithoutExtension(name);
                    string ext = Path.GetExtension(name);
                    if (string.IsNullOrEmpty(stem)) { stem = name; ext = ""; }
                    candidate = stem + " (" + i + ")" + ext;
                }
            }
            return candidate;
        }

        /// <summary>
        /// 移动文件或目录；跨卷 / 原件所在位置受保护时退化为复制。
        /// 返回 true 表示原件已被移走，false 表示只复制成功、原件仍留在原处。
        /// </summary>
        public static bool MovePath(string src, string dst)
        {
            if (Directory.Exists(src))
            {
                try { Directory.Move(src, dst); return true; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }

                CopyDirectory(src, dst);
                try { Directory.Delete(src, true); return true; }
                catch (UnauthorizedAccessException) { return false; }
                catch (IOException) { TryDeletePath(dst); throw; }
            }

            try { File.Move(src, dst); return true; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            try { File.Copy(src, dst, false); }
            catch { TryDeletePath(dst); throw; }

            try
            {
                FileAttributes attr = File.GetAttributes(src);
                if ((attr & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(src, attr & ~FileAttributes.ReadOnly);
                File.Delete(src);
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException)
            {
                TryDeletePath(dst);
                throw;
            }
        }

        /// <summary>删除我们自己复制出来的副本（清掉只读属性，不跟回收站打交道）。</summary>
        public static void DeletePath(string path)
        {
            if (Directory.Exists(path))
            {
                foreach (string f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                {
                    FileAttributes a = File.GetAttributes(f);
                    if ((a & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(f, a & ~FileAttributes.ReadOnly);
                }
                Directory.Delete(path, true);
            }
            else if (File.Exists(path))
            {
                FileAttributes a = File.GetAttributes(path);
                if ((a & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
                File.Delete(path);
            }
        }

        private static void TryDeletePath(string path)
        {
            try { DeletePath(path); }
            catch { }
        }

        private static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), false);
            foreach (string d in Directory.GetDirectories(src))
                CopyDirectory(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        public static bool ExistsPath(string p)
        {
            return File.Exists(p) || Directory.Exists(p);
        }
    }
}
