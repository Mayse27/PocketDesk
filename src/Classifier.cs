// PocketDesk · 规则分类引擎：按用户自己配的规则，把桌面顶层条目搬进指定分区
using System;
using System.Collections.Generic;
using System.IO;

namespace PocketDesk
{
    public static class Classifier
    {
        private static string[] Split(string s)
        {
            if (string.IsNullOrEmpty(s)) return new string[0];
            string[] parts = s.Split(new char[] { ',', '，', ';' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> outList = new List<string>();
            foreach (string p in parts)
            {
                string t = p.Trim();
                if (t.Length > 0) outList.Add(t);
            }
            return outList.ToArray();
        }

        /// <summary>一条规则是否命中某个桌面条目；扩展名与关键词都填时要同时满足，都空则视为空规则不命中。</summary>
        public static bool Matches(ClassifyRule r, string fileName, bool isDir)
        {
            if (r == null || !r.Enabled || string.IsNullOrEmpty(r.FenceId)) return false;
            if (isDir && !r.IncludeFolders) return false;
            string[] exts = Split(r.Extensions);
            string[] words = Split(r.NameContains);
            if (exts.Length == 0 && words.Length == 0) return isDir && r.IncludeFolders;
            bool extOk = exts.Length == 0;
            if (!extOk && !isDir)
            {
                string ext = Path.GetExtension(fileName).ToLowerInvariant();
                foreach (string e in exts)
                {
                    string want = e.StartsWith(".") ? e.ToLowerInvariant() : "." + e.ToLowerInvariant();
                    if (ext == want) { extOk = true; break; }
                }
            }
            else if (!extOk && isDir)
            {
                // 文件夹不看扩展名：只填了扩展名的规则对文件夹不生效
                return false;
            }
            bool wordOk = words.Length == 0;
            if (!wordOk)
            {
                string lower = fileName.ToLowerInvariant();
                foreach (string w in words)
                {
                    if (lower.Contains(w.ToLowerInvariant())) { wordOk = true; break; }
                }
            }
            return extOk && wordOk;
        }

        /// <summary>
        /// 扫一次桌面顶层条目，按规则表顺序匹配第一条并把命中的搬进对应分区。
        /// 只动普通条目：不碰程序自身、隐藏/系统项、已在收纳目录里的路径；不建分区、不删文件。
        /// </summary>
        public static int RunOnce(FenceManager mgr, List<string> log, int skipRecentSeconds = 2)
        {
            if (mgr == null || mgr.State == null || mgr.State.Rules == null) return 0;
            List<ClassifyRule> rules = mgr.State.Rules;
            int moved = 0;
            string[] entries;
            try { entries = Directory.GetFileSystemEntries(mgr.RestoreDir); }
            catch { return 0; }
            Array.Sort(entries, StringComparer.Ordinal);
            foreach (string path in entries)
            {
                string name = Path.GetFileName(path);
                if (string.IsNullOrEmpty(name)) continue;
                if (name.StartsWith(".") || name.StartsWith("PocketDesk", StringComparison.OrdinalIgnoreCase)) continue;
                if (IsSameOrInside(mgr.DataDir, path) || IsSameOrInside(mgr.StorageRoot, path)) continue;
                bool isDir = Directory.Exists(path);
                try
                {
                    FileAttributes attr = File.GetAttributes(path);
                    if ((attr & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    // 刚落盘、可能还在写的文件先放过，等下一轮再搬，避免搬走半截下载
                    if (skipRecentSeconds > 0 && !isDir &&
                        (DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalSeconds < skipRecentSeconds)
                        continue;
                }
                catch { continue; }

                foreach (ClassifyRule r in rules)
                {
                    if (!Matches(r, name, isDir)) continue;
                    FenceData target = null;
                    foreach (FenceData d in mgr.State.Fences)
                    {
                        if (d.Id == r.FenceId) { target = d; break; }
                    }
                    if (target == null) break;
                    try
                    {
                        int n = mgr.IngestFiles(target, null, new string[] { path });
                        if (n > 0)
                        {
                            moved++;
                            if (log != null) log.Add("「" + name + "」→ " + target.Title);
                        }
                    }
                    catch (Exception ex)
                    {
                        if (log != null) log.Add("「" + name + "」搬移失败：" + ex.Message);
                    }
                    break; // 只按第一条命中的规则走
                }
            }
            if (moved > 0) mgr.Save();
            return moved;
        }

        private static bool IsSameOrInside(string dir, string path)
        {
            try
            {
                string a = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string b = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return b.StartsWith(a, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }
}
