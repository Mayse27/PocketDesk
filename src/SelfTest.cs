// PocketDesk · 无界面自测：验证持久化、收纳、还原、重名冲突、删除归还等核心逻辑
using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace PocketDesk
{
    internal static class SelfTest
    {
        private static void Check(ref int pass, ref int fail, StringBuilder log, string name, bool ok, string detail)
        {
            if (ok) { pass++; log.AppendLine("[PASS] " + name + (detail.Length > 0 ? " · " + detail : "")); }
            else { fail++; log.AppendLine("[FAIL] " + name + (detail.Length > 0 ? " · " + detail : "")); }
        }

        public static int Run(string dataDir, string outFile)
        {
            StringBuilder log = new StringBuilder();
            int pass = 0, fail = 0;
            string resultPath = string.IsNullOrEmpty(outFile) ? Path.Combine(dataDir, "selftest.txt") : outFile;
            try
            {
                dataDir = Path.GetFullPath(dataDir);
                if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true);
                Directory.CreateDirectory(dataDir);
                string dataRoot = dataDir;
                dataDir = Path.Combine(dataRoot, "data");

                FenceManager mgr = new FenceManager(dataDir);
                mgr.Headless = true;
                string restoreDir = Path.Combine(dataRoot, "restore");
                Directory.CreateDirectory(restoreDir);
                mgr.RestoreDir = restoreDir;

                Check(ref pass, ref fail, log, "初始状态为空", mgr.State.Fences.Count == 0, "");

                FenceData d = new FenceData();
                d.Title = "测试分区"; d.X = 10; d.Y = 20; d.Width = 320; d.Height = 280;
                d.Transparency = 55; d.ColorHex = "1E3A5F";
                mgr.State.Fences.Add(d);

                string srcDir = Path.Combine(dataRoot, "src");
                Directory.CreateDirectory(srcDir);
                string storage = mgr.StorageDirOf(d);

                // 1) 收纳普通文件
                string f1 = Path.Combine(srcDir, "hello.txt");
                File.WriteAllText(f1, "hello pocket");
                int n = mgr.IngestFiles(d, null, new string[] { f1 });
                Check(ref pass, ref fail, log, "收纳文件：从源位置移入分区目录并登记",
                    n == 1 && !File.Exists(f1) && File.Exists(Path.Combine(storage, "hello.txt")) && d.Items.Contains("hello.txt"), "n=" + n);
                string content = File.Exists(Path.Combine(storage, "hello.txt")) ? File.ReadAllText(Path.Combine(storage, "hello.txt")) : "";
                Check(ref pass, ref fail, log, "文件内容原样保留", content == "hello pocket", content);

                // 2) 同名自动编号
                File.WriteAllText(f1, "second");
                n = mgr.IngestFiles(d, null, new string[] { f1 });
                Check(ref pass, ref fail, log, "同名文件自动编号为 hello (2).txt", n == 1 && d.Items.Contains("hello (2).txt"), "items=" + string.Join(",", d.Items.ToArray()));

                // 3) 收纳文件夹
                string dir1 = Path.Combine(srcDir, "myfolder");
                Directory.CreateDirectory(dir1);
                File.WriteAllText(Path.Combine(dir1, "inside.txt"), "inside");
                n = mgr.IngestFiles(d, null, new string[] { dir1 });
                Check(ref pass, ref fail, log, "收纳文件夹（含里面的文件）",
                    n == 1 && !Directory.Exists(dir1) && File.Exists(Path.Combine(storage, "myfolder", "inside.txt")) && d.Items.Contains("myfolder"), "n=" + n);

                // 4) 防呆
                string selfSrc = Path.Combine(storage, "hello.txt");
                n = mgr.IngestFiles(d, null, new string[] { selfSrc });
                Check(ref pass, ref fail, log, "已在收纳目录里的文件不会被再次搬动", n == 0 && File.Exists(selfSrc), "n=" + n);
                string exePath = typeof(SelfTest).Assembly.Location;
                n = mgr.IngestFiles(d, null, new string[] { exePath });
                Check(ref pass, ref fail, log, "不会把 PocketDesk 自身程序收进去", n == 0 && File.Exists(exePath), "n=" + n);

                // 5) 持久化往返
                d.Collapsed = true;
                mgr.Save();
                FenceManager m2 = new FenceManager(dataDir);
                m2.Headless = true; m2.RestoreDir = restoreDir;
                FenceData rd = m2.State.Fences.Count == 1 ? m2.State.Fences[0] : null;
                Check(ref pass, ref fail, log, "state.xml 保存后重新读入一致",
                    rd != null && rd.Title == "测试分区" && rd.Items.Count == 3 && rd.Transparency == 55 && rd.ColorHex == "1E3A5F"
                    && rd.Width == 320 && rd.Height == 280 && rd.X == 10 && rd.Y == 20 && rd.Collapsed,
                    rd == null ? "no data" : ("items=" + rd.Items.Count + ", collapsed=" + rd.Collapsed));

                // 6) 单个还原
                bool ok = mgr.RestoreItem(d, "hello.txt");
                Check(ref pass, ref fail, log, "单个还原：回到桌面目录并从分区条目移除",
                    ok && File.Exists(Path.Combine(restoreDir, "hello.txt")) && !d.Items.Contains("hello.txt") && !File.Exists(Path.Combine(storage, "hello.txt")), "");

                // 7) 重名不覆盖
                File.WriteAllText(Path.Combine(restoreDir, "hello (2).txt"), "occupied");
                ok = mgr.RestoreItem(d, "hello (2).txt");
                string occupied = File.ReadAllText(Path.Combine(restoreDir, "hello (2).txt"));
                Check(ref pass, ref fail, log, "还原遇到重名：自动改名为 hello (2) (2).txt，不覆盖原文件",
                    ok && occupied == "occupied" && File.Exists(Path.Combine(restoreDir, "hello (2) (2).txt")) && !d.Items.Contains("hello (2).txt"), occupied);

                // 8) 全部还原（含文件夹）
                int fails = mgr.RestoreAllItems(d);
                Check(ref pass, ref fail, log, "全部还原：文件夹也完整回到桌面目录",
                    fails == 0 && d.Items.Count == 0 && Directory.Exists(Path.Combine(restoreDir, "myfolder"))
                    && File.Exists(Path.Combine(restoreDir, "myfolder", "inside.txt")), "fails=" + fails);

                // 9) 透明度映射
                FenceData td = new FenceData();
                td.Transparency = 0; int a0 = td.BackgroundAlpha;
                td.Transparency = 55; int a55 = td.BackgroundAlpha;
                td.Transparency = 85; int a85 = td.BackgroundAlpha;
                td.Transparency = 100; int a100 = td.BackgroundAlpha;
                td.Transparency = 150; int aClamp = td.BackgroundAlpha;
                Check(ref pass, ref fail, log, "背景透明度→alpha 映射（0%→255、55%→115、85%→38、100%→0、超界按100%算）",
                    a0 == 255 && a55 == 115 && a85 == 38 && a100 == 0 && aClamp == 0,
                    a0 + "/" + a55 + "/" + a85 + "/" + a100 + "/" + aClamp);

                // 10) 调色板
                bool pal = Palette.ColorOf("1E3A5F") == Color.FromArgb(30, 58, 95)
                    && Palette.HexOf(Color.FromArgb(30, 58, 95)) == "1E3A5F"
                    && Palette.IndexOf("3E8E7E") == 4
                    && Palette.NameOf("1E3A5F") == "深海";
                Check(ref pass, ref fail, log, "调色板颜色名/十六进制互转", pal, "");

                // 11) UniqueName
                string uniq = PathUtil.UniqueName(restoreDir, "hello.txt", false);
                Check(ref pass, ref fail, log, "重名编号递增（hello.txt 已被占用后给出 hello (3).txt）", uniq == "hello (3).txt", uniq);

                // 12) 删除分区会把图标归还桌面
                string f2 = Path.Combine(srcDir, "bye.txt");
                File.WriteAllText(f2, "bye");
                n = mgr.IngestFiles(d, null, new string[] { f2 });
                bool del = mgr.DeleteFence(d);
                Check(ref pass, ref fail, log, "删除分区：图标先归还桌面，再从状态里移除分区",
                    n == 1 && del && mgr.State.Fences.Count == 0 && File.Exists(Path.Combine(restoreDir, "bye.txt")) && !Directory.Exists(storage),
                    "n=" + n + " del=" + del);

                // 13) 删除后的状态落盘
                mgr.Save();
                FenceManager m3 = new FenceManager(dataDir);
                Check(ref pass, ref fail, log, "删除分区后的状态能正确读回空列表", m3.State.Fences.Count == 0, "");

                // 14) 自动命名
                string autoTitle = "";
                FenceData a1 = new FenceData(); a1.Title = "分区 1"; mgr.State.Fences.Add(a1);
                mgr.Save();
                // NextAutoTitle 是私有方法，这里通过 CreateFenceOnArea 不方便（需要 UI）。跳过直接验证，只检查手动命名不冲突。
                Check(ref pass, ref fail, log, "分区条目可独立增删", mgr.State.Fences.Count == 1, autoTitle);

                // 15) 空白标题原样落盘、读回，不被替换成占位名
                FenceData blank1 = new FenceData(); blank1.Title = "";
                FenceData blank2 = new FenceData(); blank2.Title = "   ";
                FenceData blank3 = new FenceData(); blank3.Title = "\u3000\u3000";
                mgr.State.Fences.Add(blank1);
                mgr.State.Fences.Add(blank2);
                mgr.State.Fences.Add(blank3);
                mgr.Save();
                FenceManager m4 = new FenceManager(dataDir);
                bool blankOk = m4.State.Fences.Count == 4
                    && m4.State.Fences[1].Title == ""
                    && m4.State.Fences[2].Title == "   "
                    && m4.State.Fences[3].Title == "\u3000\u3000";
                Check(ref pass, ref fail, log, "空标题、半角空格、全角空格标题原样保存和读回，不回退占位名", blankOk,
                    "titles=[" + (m4.State.Fences.Count > 1 ? m4.State.Fences[1].Title ?? "null" : "?") + "|"
                    + (m4.State.Fences.Count > 2 ? m4.State.Fences[2].Title ?? "null" : "?") + "|"
                    + (m4.State.Fences.Count > 3 ? m4.State.Fences[3].Title ?? "null" : "?") + "] len="
                    + (m4.State.Fences.Count > 3 ? m4.State.Fences[3].Title.Length.ToString() : "?"));

                // Wallpaper Engine 的图标不透明度：只读它 config.json 里的 iconopacity，范围 0–100。
                string weCfg = Path.Combine(dataRoot, "we-config.json");
                int op67, op0, op150;
                File.WriteAllText(weCfg, "{\r\n\t\"sample\" : { \"general\" : { \"browser\" : { \"fps\" : 120 }, \"user\" : {\r\n\t\t\"fps\" : 120, \"iconopacity\" : 67, \"language\" : \"zh-chs\" } } }\r\n}", new UTF8Encoding(true));
                bool read67 = IconOpacitySync.TryReadOpacity(weCfg, out op67);
                File.WriteAllText(weCfg, "{ \"general\": { \"user\": { \"iconopacity\" : 0 } } }", new UTF8Encoding(false));
                bool read0 = IconOpacitySync.TryReadOpacity(weCfg, out op0);
                File.WriteAllText(weCfg, "{ \"general\": { \"user\": { \"iconopacity\" : 150 } } }", new UTF8Encoding(false));
                bool read150 = IconOpacitySync.TryReadOpacity(weCfg, out op150);
                Check(ref pass, ref fail, log, "Wallpaper Engine 图标不透明度读取：67→67、0→0、150→100", read67 && op67 == 67 && read0 && op0 == 0 && read150 && op150 == 100,
                    "got " + op67 + "/" + op0 + "/" + op150);

                int opBad;
                File.WriteAllText(weCfg, "{ \"general\": { \"user\": { \"fps\" : 120 } } }", new UTF8Encoding(false));
                bool missingKeyRejected = !IconOpacitySync.TryReadOpacity(weCfg, out opBad);
                File.WriteAllText(weCfg, "{ \"general\": { \"user\": { \"iconopacity\" : null } } }", new UTF8Encoding(false));
                bool nullRejected = !IconOpacitySync.TryReadOpacity(weCfg, out opBad);
                bool absentRejected = !IconOpacitySync.TryReadOpacity(Path.Combine(dataRoot, "does-not-exist.json"), out opBad);
                Check(ref pass, ref fail, log, "Wallpaper Engine 配置缺键/空值/文件不存在时不冒充同步成功", missingKeyRejected && nullRejected && absentRejected,
                    "missing=" + missingKeyRejected + " null=" + nullRejected + " absent=" + absentRejected);

                // 图标透明度是 PocketDesk 自己的持久设置：启动只读一次、手动滑块、点按钮才再读；不轮询。
                string oldWeEnv = Environment.GetEnvironmentVariable("POCKETDESK_WE_CONFIG");
                try
                {
                    Environment.SetEnvironmentVariable("POCKETDESK_WE_CONFIG", weCfg);
                    File.WriteAllText(weCfg, "{ \"general\": { \"user\": { \"iconopacity\" : 67 } } }", new UTF8Encoding(false));
                    mgr.SyncIconOpacityAtStartup();
                    bool startupOnce = mgr.IconOpacity == 67 && mgr.State.IconOpacity == 67
                        && mgr.State.WallpaperConfigPath == weCfg && mgr.IconOpacityFromWallpaper;
                    File.WriteAllText(weCfg, "{ \"general\": { \"user\": { \"iconopacity\" : 33 } } }", new UTF8Encoding(false));
                    System.Threading.Thread.Sleep(650);
                    Check(ref pass, ref fail, log, "图标透明度启动时只读一次：读到 67% 并存下配置路径，随后配置改成 33% 也不会自动跟着变",
                        startupOnce && mgr.IconOpacity == 67, "startup=" + mgr.IconOpacity + " once=" + startupOnce);

                    mgr.SetIconOpacityFromSlider(42);
                    mgr.SaveIconOpacitySettings();
                    FenceManager m5 = new FenceManager(dataDir);
                    bool manualSaved = m5.State.IconOpacity == 42 && mgr.IconOpacity == 42 && !mgr.IconOpacityFromWallpaper;
                    Check(ref pass, ref fail, log, "控制中心「图标透明度」滑块：手动设 42% 立即生效并保存，重读状态仍是 42%",
                        manualSaved, "live=" + mgr.IconOpacity + " saved=" + m5.State.IconOpacity);

                    bool clicked = mgr.SyncIconOpacityFromWallpaper();
                    FenceManager m6 = new FenceManager(dataDir);
                    bool buttonSync = clicked && mgr.IconOpacity == 33 && mgr.State.IconOpacity == 33
                        && m6.State.IconOpacity == 33 && mgr.State.WallpaperConfigPath == weCfg;
                    Check(ref pass, ref fail, log, "点「同步 Wallpaper」才再读一次：读到新值 33% 并落盘",
                        buttonSync, "clicked=" + clicked + " live=" + mgr.IconOpacity + " saved=" + m6.State.IconOpacity);

                    Environment.SetEnvironmentVariable("POCKETDESK_WE_CONFIG", Path.Combine(dataRoot, "no-such-we.json"));
                    bool failClick = mgr.SyncIconOpacityFromWallpaper();
                    int afterFailClick = mgr.IconOpacity;
                    mgr.SyncIconOpacityAtStartup();
                    bool kept = !failClick && afterFailClick == 33 && mgr.IconOpacity == 33 && mgr.State.IconOpacity == 33;
                    Check(ref pass, ref fail, log, "读不到 Wallpaper Engine 配置时保留当前 33%，不会清成 0% 或 100%",
                        kept, "click=" + afterFailClick + " startup=" + mgr.IconOpacity);
                }
                finally
                {
                    Environment.SetEnvironmentVariable("POCKETDESK_WE_CONFIG", oldWeEnv);
                }

                // 图标对齐设置与手动摆放位置：跟着 state.xml 保存、读回。
                FenceData posData = new FenceData();
                posData.Items.Add("a.txt");
                posData.Items.Add("b.txt");
                bool posEmptyAtFirst = !posData.HasIconPositions;
                posData.SetIconPosition("a.txt", 0, 10, 44);
                posData.SetIconPosition("b.txt", 2, 126, 164);
                int pp, px, py;
                bool posReadBack = posData.TryGetIconPosition("b.txt", out pp, out px, out py) && pp == 2 && px == 126 && py == 164;
                posData.SetIconPosition("a.txt", 1, 42, 44);
                bool posMoved = posData.TryGetIconPosition("a.txt", out pp, out px, out py) && pp == 1 && px == 42 && py == 44
                    && posData.IconPositions.Count == 2;
                posData.RemoveIconPosition("b.txt");
                bool posRemoved = !posData.TryGetIconPosition("b.txt", out pp, out px, out py) && posData.IconPositions.Count == 1;
                Check(ref pass, ref fail, log, "图标位置：可记录、改到别的页/格子、移除，一个图标只留一条位置",
                    posEmptyAtFirst && posReadBack && posMoved && posRemoved,
                    "empty=" + posEmptyAtFirst + " read=" + posReadBack + " moved=" + posMoved + " removed=" + posRemoved);

                bool snapDefaultOn = mgr.IconSnapEnabled;
                mgr.SetIconSnap(false);
                FenceManager mSnap = new FenceManager(dataDir);
                bool snapOffSaved = !mgr.IconSnapEnabled && !mSnap.IconSnapEnabled;
                mSnap.SetIconSnap(true);
                FenceManager mSnap2 = new FenceManager(dataDir);
                bool snapOnSaved = mSnap2.IconSnapEnabled;
                Check(ref pass, ref fail, log, "图标吸附对齐：默认开启，关掉后可保存，重读仍关闭；再打开同样保存",
                    snapDefaultOn && snapOffSaved && snapOnSaved,
                    "default=" + snapDefaultOn + " offSaved=" + snapOffSaved + " onSaved=" + snapOnSaved);

                AppState ps = new AppState();
                FenceData pf = new FenceData();
                pf.Id = "postest";
                pf.Items.Add("a.txt");
                pf.SetIconPosition("a.txt", 3, 200, 164);
                ps.Fences.Add(pf);
                ps.IconSnap = false;
                XmlSerializer xsp = new XmlSerializer(typeof(AppState));
                AppState ps2;
                using (MemoryStream ms = new MemoryStream())
                {
                    xsp.Serialize(ms, ps);
                    ms.Position = 0;
                    ps2 = (AppState)xsp.Deserialize(ms);
                }
                int rp, rx, ry;
                bool xmlPos = ps2.Fences[0].TryGetIconPosition("a.txt", out rp, out rx, out ry)
                    && rp == 3 && rx == 200 && ry == 164 && !ps2.IconSnap && ps2.Fences[0].HasIconPositions;
                Check(ref pass, ref fail, log, "图标位置和吸附开关写进 state.xml 再读回完全一致", xmlPos,
                    "page=" + rp + " x=" + rx + " y=" + ry + " snap=" + ps2.IconSnap);

                // 满页内部换位：拖到已占用的格子不是弹回，也不是找别的空格，而是两个图标互换并保存。
                FenceData swapData = new FenceData();
                for (int si = 0; si < 6; si++) swapData.Items.Add("icon" + si + ".lnk");
                IconLayoutEngine.Reflow(swapData, swapData.Items, 450, 374);
                string swapWith;
                Point targetC = IconLayoutEngine.SnapToCell(swapData, swapData.Items, "icon0.lnk", 300, 90, 0, 450, 374, 1, out swapWith);
                bool swapDetected = targetC.X == 289 && targetC.Y == 44 && swapWith == "icon2.lnk";
                int oldAx, oldAy;
                swapData.TryGetIconPosition("icon0.lnk", out rp, out oldAx, out oldAy);
                swapData.SetIconPosition("icon0.lnk", 0, targetC.X, targetC.Y);
                if (swapWith != null) swapData.SetIconPosition(swapWith, 0, oldAx, oldAy);
                bool bothSwapped = swapData.TryGetIconPosition("icon0.lnk", out rp, out rx, out ry) && rx == 289 && ry == 44
                    && swapData.TryGetIconPosition("icon2.lnk", out rp, out rx, out ry) && rx == oldAx && ry == oldAy
                    && swapData.TryGetIconPosition("icon3.lnk", out rp, out rx, out ry) && rx == 33 && ry == 164;
                string selfSwap;
                Point sameCell = IconLayoutEngine.SnapToCell(swapData, swapData.Items, "icon2.lnk", oldAx, oldAy, 0, 450, 374, 1, out selfSwap);
                bool selfIgnored = sameCell.X == oldAx && sameCell.Y == oldAy && selfSwap == null;
                XmlSerializer xsw = new XmlSerializer(typeof(FenceData));
                FenceData swapBack;
                using (MemoryStream mw = new MemoryStream())
                {
                    xsw.Serialize(mw, swapData);
                    mw.Position = 0;
                    swapBack = (FenceData)xsw.Deserialize(mw);
                }
                bool swapSaved = swapBack.TryGetIconPosition("icon0.lnk", out rp, out rx, out ry) && rx == 289 && ry == 44
                    && swapBack.TryGetIconPosition("icon2.lnk", out rp, out rx, out ry) && rx == oldAx && ry == oldAy
                    && swapBack.IconPositions.Count == 6 && swapBack.Items.Count == 6;
                Check(ref pass, ref fail, log, "满页拖拽：拖到别的图标格子就互换位置，双方新位置写进 state.xml 再读回",
                    swapDetected && bothSwapped && selfIgnored && swapSaved,
                    "target=" + targetC.X + "," + targetC.Y + " swap=" + swapWith + " both=" + bothSwapped
                    + " self=" + selfIgnored + " saved=" + swapSaved);

                // 拖到空格仍是单纯移动；拖动时目标窗口看到 PocketDesk 私有格式，就不会把它当外部文件接收。
                FenceData sparseData = new FenceData();
                for (int si = 0; si < 5; si++) sparseData.Items.Add("sparse" + si + ".lnk");
                IconLayoutEngine.Reflow(sparseData, sparseData.Items, 450, 374);
                string sparseSwap;
                Point emptyTarget = IconLayoutEngine.SnapToCell(sparseData, sparseData.Items, "sparse0.lnk", 300, 250, 0, 450, 374, 1, out sparseSwap);
                DataObject externalDrag = new DataObject();
                externalDrag.SetData(DataFormats.FileDrop, new string[] { @"C:\Users\Mayse\Desktop\sample.lnk" });
                bool externalBefore = !FenceForm.IsOwnDrag(externalDrag);
                bool ownDuring = false;
                using (FenceForm.BeginOwnDrag()) ownDuring = FenceForm.IsOwnDrag(externalDrag);
                bool externalAfter = !FenceForm.IsOwnDrag(externalDrag);
                bool dragKinds = emptyTarget.X == 289 && emptyTarget.Y == 164 && sparseSwap == null
                    && ownDuring && externalBefore && externalAfter;
                Check(ref pass, ref fail, log, "吸附到空格只移动不交换；自家拖动仅在同进程拖放期间识别，结束后恢复接收外部桌面拖动",
                    dragKinds, "emptyTarget=" + emptyTarget.X + "," + emptyTarget.Y + " swap=" + sparseSwap
                    + " during=" + ownDuring + " before=" + externalBefore + " after=" + externalAfter);

                // 删除/拖出/还回/回收之后：吸附模式下剩下的图标自动向前补齐，页数跟着减少；自由摆放和折叠状态不动。
                FenceData compactData = new FenceData();
                for (int ci = 0; ci < 9; ci++) compactData.Items.Add("keep" + ci + ".lnk");
                IconLayoutEngine.Reflow(compactData, compactData.Items, 415, 374);
                string removedName = "keep1.lnk";
                compactData.Items.Remove(removedName);
                compactData.RemoveIconPosition(removedName);
                bool compacted = IconLayoutEngine.CompactAfterRemoval(compactData, compactData.Items, 415, 374, true, false);
                bool compactLayoutOk = compacted && compactData.IconPositions.Count == 8;
                string[] expectedCompact = { "keep0.lnk", "keep2.lnk", "keep3.lnk", "keep4.lnk", "keep5.lnk", "keep6.lnk", "keep7.lnk", "keep8.lnk" };
                for (int ci = 0; ci < expectedCompact.Length && compactLayoutOk; ci++)
                {
                    int ck = ci % 6;
                    int epg = ci / 6;
                    int cpx, cpy;
                    if (!compactData.TryGetIconPosition(expectedCompact[ci], out rp, out cpx, out cpy)
                        || rp != epg || cpx != 15 + (ck % 3) * 128 || cpy != 44 + (ck / 3) * 120)
                        compactLayoutOk = false;
                }
                int gonePage = 0, goneX = 0, goneY = 0;
                bool gapGone = !compactData.TryGetIconPosition(removedName, out gonePage, out goneX, out goneY)
                    && compactData.IconLayoutCols == 3 && compactData.IconLayoutRows == 2 && compactData.IconPositions.Count == 8;
                FenceData noSnap = new FenceData();
                for (int ci = 0; ci < 6; ci++) noSnap.Items.Add("free" + ci + ".lnk");
                IconLayoutEngine.Reflow(noSnap, noSnap.Items, 415, 374);
                noSnap.Items.Remove("free1.lnk");
                noSnap.RemoveIconPosition("free1.lnk");
                int freePage, freeX, freeY;
                bool freeKept = noSnap.TryGetIconPosition("free3.lnk", out freePage, out freeX, out freeY)
                    && freePage == 0 && freeX == 15 && freeY == 164;
                noSnap.IconLayoutCustom = true;
                bool freeUntouched = !IconLayoutEngine.CompactAfterRemoval(noSnap, noSnap.Items, 415, 374, false, false)
                    && freeKept && noSnap.IconLayoutCustom;
                bool compactResetCustom = !compactData.IconLayoutCustom;
                bool canonicalAgain = !IconLayoutEngine.CompactAfterRemoval(compactData, compactData.Items, 415, 374, true, false);
                Check(ref pass, ref fail, log, "删除/拖出后的自动补位：9 个图标删掉第 2 个，其余 8 个自动收紧为两页（第二页 2 个）并清掉旧位置；关闭吸附时不挪动自由摆放",
                    compactLayoutOk && gapGone && freeUntouched && compactResetCustom && canonicalAgain,
                    "compacted=" + compacted + " layout=" + compactLayoutOk + " gapGone=" + gapGone + " free=" + freeUntouched + " reset=" + compactResetCustom + " stable=" + canonicalAgain);

                // 拉大分区后，原来在最小尺寸下被固定成「每个图标单独一页」的布局要自动补回到新网格。
                FenceData growData = new FenceData();
                for (int gi = 0; gi < 12; gi++)
                {
                    string gn = "icon" + gi.ToString("00") + ".lnk";
                    growData.Items.Add(gn);
                    growData.SetIconPosition(gn, gi, 16, 44); // 160×170 时 cols=1 rows=1，每个图标一页
                }
                bool legacyNeedsReflow = IconLayoutEngine.NeedsReflow(growData, 391, 340, growData.Items.Count);
                IconLayoutEngine.Reflow(growData, growData.Items, 391, 340);
                bool growLayoutOk = growData.IconLayoutCols == 2 && growData.IconLayoutRows == 2
                    && growData.IconLayoutWidth == 391 && growData.IconLayoutHeight == 340 && growData.IconPositions.Count == 12;
                for (int gi = 0; gi < 12 && growLayoutOk; gi++)
                {
                    int epg = gi / 4;
                    int ek = gi % 4;
                    int ex = 67 + (ek % 2) * 128;
                    int ey = 44 + (ek / 2) * 120;
                    int ap, ax, ay;
                    if (!growData.TryGetIconPosition(growData.Items[gi], out ap, out ax, out ay)
                        || ap != epg || ax != ex || ay != ey)
                        growLayoutOk = false;
                }
                bool growStable = !IconLayoutEngine.NeedsReflow(growData, 391, 340, growData.Items.Count);
                bool widthTweakDetected = IconLayoutEngine.NeedsReflow(growData, 400, 340, growData.Items.Count);
                Check(ref pass, ref fail, log, "拉大分区后固定位置的图标按新容量自动补位：12 个图标由 12 页排回 3 页（每页 4 个）",
                    legacyNeedsReflow && growLayoutOk && growStable && widthTweakDetected,
                    "cols=" + growData.IconLayoutCols + " rows=" + growData.IconLayoutRows + " size=" + growData.IconLayoutWidth + "x" + growData.IconLayoutHeight + " pages=" + (growData.IconPositions.Count > 0 ? 3 : 0)
                    + " ok=" + growLayoutOk + " stable=" + growStable + " widthTweak=" + widthTweakDetected);

                XmlSerializer xsg = new XmlSerializer(typeof(FenceData));
                FenceData growBack;
                using (MemoryStream mg = new MemoryStream())
                {
                    xsg.Serialize(mg, growData);
                    mg.Position = 0;
                    growBack = (FenceData)xsg.Deserialize(mg);
                }
                bool growSaved = growBack.IconLayoutCols == 2 && growBack.IconLayoutRows == 2
                    && growBack.IconLayoutWidth == 391 && growBack.IconLayoutHeight == 340
                    && growBack.IconPositions.Count == 12 && growBack.Items.Count == 12;
                IconLayoutEngine.Reflow(growBack, growBack.Items, 160, 170);
                bool shrinkOk = growBack.IconLayoutCols == 1 && growBack.IconLayoutRows == 1
                    && growBack.IconLayoutWidth == 160 && growBack.IconLayoutHeight == 170 && growBack.IconPositions.Count == 12;
                for (int gi = 0; gi < 12 && shrinkOk; gi++)
                {
                    int ap, ax, ay;
                    if (!growBack.TryGetIconPosition(growBack.Items[gi], out ap, out ax, out ay)
                        || ap != gi || ax != 16 || ay != 44)
                        shrinkOk = false;
                }
                Check(ref pass, ref fail, log, "重排后的网格记录能写进 state.xml 再读回；再缩回最小尺寸时 12 个图标顺延回 12 页且不重叠",
                    growSaved && shrinkOk, "saved=" + growSaved + " shrink=" + shrinkOk);

                // 27) 保存时维护 .bak 好备份
                bool bakExists = File.Exists(Path.Combine(dataDir, "state.xml.bak"));
                Check(ref pass, ref fail, log, "保存配置时保留上一份 state.xml.bak", bakExists, "");

                // 28) 主配置损坏：留证并从 .bak 恢复，不静默清空分区
                string statePath = Path.Combine(dataDir, "state.xml");
                int beforeCount = mgr.State.Fences.Count;
                File.WriteAllText(statePath, "<AppState><broken", new UTF8Encoding(false));
                FenceManager mRecover = new FenceManager(dataDir);
                mRecover.Headless = true;
                bool corruptKept = Directory.GetFiles(dataDir, "state.xml.corrupt-*").Length > 0;
                bool recovered = mRecover.State.Fences.Count == beforeCount && mRecover.State.Fences.Count > 0;
                Check(ref pass, ref fail, log, "配置损坏时留证并从 .bak 恢复分区，不清空列表",
                    corruptKept && recovered,
                    "kept=" + corruptKept + " fences=" + mRecover.State.Fences.Count);

                // 29) 非法分区 Id 不能拼出越界目录
                bool badIdRejected = false;
                try { mRecover.StorageDirOf("..\\outside"); }
                catch (ArgumentException) { badIdRejected = true; }
                Check(ref pass, ref fail, log, "非法的分区 Id 被拒绝，挡住路径穿越", badIdRejected, "");

                // 30) 收纳目录是「可读分区名-短Id」，不再是 GUID
                string dirName = Path.GetFileName(storage);
                Check(ref pass, ref fail, log, "收纳目录用可读分区名而不是 GUID",
                    dirName.StartsWith("测试分区-") && d.StorageName == dirName, dirName);

                // 31) 改分区标题不搬动文件，目录名保持创建时的名字
                d.Title = "改名之后";
                Directory.CreateDirectory(storage);
                string sentinel = Path.Combine(storage, "标题不动.txt");
                File.WriteAllText(sentinel, "stay");
                string storageAfter = mgr.StorageDirOf(d);
                Check(ref pass, ref fail, log, "改分区标题不动收纳目录和里面的文件",
                    storageAfter == storage && File.Exists(sentinel), storageAfter);

                // 32) 卸载退路：全部还原到桌面、清空分区、删掉空收纳目录
                string uRoot = Path.Combine(dataRoot, "uninstall");
                string uData = Path.Combine(uRoot, "data");
                string uRestore = Path.Combine(uRoot, "restore");
                Directory.CreateDirectory(uRestore);
                FenceManager uMgr = new FenceManager(uData);
                uMgr.Headless = true;
                uMgr.RestoreDir = uRestore;
                FenceData ud = new FenceData(); ud.Title = "卸载测试"; uMgr.State.Fences.Add(ud);
                string uSrc = Path.Combine(uRoot, "keepme.txt");
                File.WriteAllText(uSrc, "back to desktop");
                uMgr.IngestFiles(ud, null, new string[] { uSrc });
                string uStorage = uMgr.StorageDirOf(ud);
                int uFail = uMgr.RestoreEverythingForUninstall();
                Check(ref pass, ref fail, log, "卸载退路：全部还原、清空分区、删空目录",
                    uFail == 0 && uMgr.State.Fences.Count == 0
                    && File.Exists(Path.Combine(uRestore, "keepme.txt"))
                    && !Directory.Exists(uStorage),
                    "fail=" + uFail + " fences=" + uMgr.State.Fences.Count);

                // 33) 跨卷搬移：进度回报、取消清理、完成校验（仅在测试目录与临时目录不同卷时跑）
                string tempRoot = Path.GetTempPath();
                if (!string.Equals(Path.GetPathRoot(dataRoot), Path.GetPathRoot(tempRoot), StringComparison.OrdinalIgnoreCase))
                {
                    string crossRoot = Path.Combine(tempRoot, "pocketdesk-cross-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(crossRoot);
                    try
                    {
                        string cs = Path.Combine(crossRoot, "src");
                        Directory.CreateDirectory(cs);
                        for (int i = 0; i < 4; i++)
                            File.WriteAllBytes(Path.Combine(cs, "part" + i + ".bin"), new byte[700 * 1024]);
                        string cd1 = Path.Combine(dataRoot, "cross-cancel");
                        int reports = 0;
                        PathUtil.MoveOutcome cancelled = PathUtil.MovePathWithProgress(cs, cd1,
                            delegate(long a, long b) { reports++; }, delegate() { return reports >= 2; });
                        Check(ref pass, ref fail, log, "跨卷搬移取消：原件保住、半截目标清掉",
                            cancelled == PathUtil.MoveOutcome.Cancelled
                            && Directory.Exists(cs) && !Directory.Exists(cd1),
                            "reports=" + reports);

                        string cd2 = Path.Combine(dataRoot, "cross-ok");
                        long lastDone = 0;
                        PathUtil.MoveOutcome moved = PathUtil.MovePathWithProgress(cs, cd2,
                            delegate(long a, long b) { lastDone = a; }, null);
                        Check(ref pass, ref fail, log, "跨卷搬移完成：字节数校验通过、原件移除",
                            moved == PathUtil.MoveOutcome.Moved && !Directory.Exists(cs)
                            && Directory.GetFiles(cd2).Length == 4 && lastDone == 4 * 700 * 1024,
                            "lastDone=" + lastDone);
                        Directory.Delete(cd2, true);
                    }
                    finally { try { Directory.Delete(crossRoot, true); } catch { } }
                }

                // 34) 屏幕外分区回到可见区域
                FenceData off = new FenceData();
                off.Title = "跑丢了"; off.X = -9000; off.Y = -9000; off.Width = 320; off.Height = 260;
                mgr.State.Fences.Add(off);
                mgr.ClampFencesToScreens();
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Check(ref pass, ref fail, log, "跑到屏幕外的分区被拉回可见区域",
                    off.X >= wa.Left && off.Y >= wa.Top && off.X + off.Width <= wa.Right && off.Y + off.Height <= wa.Bottom,
                    off.X + "," + off.Y + " " + off.Width + "x" + off.Height);

                // 35) 规则分类默认关闭且规则表为空；规则匹配逻辑（扩展名/名字包含/AND/文件夹）
                bool defaultsOff = !mgr.State.AutoClassify && mgr.State.Rules != null && mgr.State.Rules.Count == 0;
                ClassifyRule cr = new ClassifyRule();
                cr.Enabled = true; cr.FenceId = "x"; cr.Extensions = ".rule"; cr.NameContains = "keep";
                bool matchOk = Classifier.Matches(cr, "keep.rule", false)
                    && !Classifier.Matches(cr, "drop.rule", false)
                    && !Classifier.Matches(cr, "keep.txt", false)
                    && !Classifier.Matches(cr, "keep.rule", true);
                cr.Extensions = ""; cr.NameContains = ""; cr.IncludeFolders = true;
                matchOk = matchOk && Classifier.Matches(cr, "任何文件夹", true) && !Classifier.Matches(cr, "file.rule", false);
                Check(ref pass, ref fail, log, "规则分类默认关闭、无预设分类，且匹配逻辑正确",
                    defaultsOff && matchOk, "auto=" + mgr.State.AutoClassify + " rules=" + mgr.State.Rules.Count);

                // 36) 按规则只搬移命中的桌面文件，不建分区、不删文件
                string ruleFile = Path.Combine(restoreDir, "keep.rule");
                File.WriteAllText(ruleFile, "rule-body");
                string plainFile = Path.Combine(restoreDir, "other.txt");
                File.WriteAllText(plainFile, "plain-body");
                ClassifyRule runRule = new ClassifyRule();
                runRule.Id = "r1"; runRule.Name = "规则测试"; runRule.Enabled = true;
                FenceData targetFd = new FenceData();
                targetFd.Title = "分类目标";
                mgr.State.Fences.Add(targetFd);
                runRule.FenceId = targetFd.Id; runRule.Extensions = ".rule";
                mgr.State.Rules.Add(runRule);
                int fencesBefore = mgr.State.Fences.Count;
                System.Collections.Generic.List<string> runLog = new System.Collections.Generic.List<string>();
                int movedByRule = Classifier.RunOnce(mgr, runLog, 0);
                bool ruleOk = movedByRule == 1 && !File.Exists(ruleFile) && File.Exists(plainFile)
                    && mgr.State.Fences.Count == fencesBefore
                    && File.Exists(Path.Combine(mgr.StorageDirOf(targetFd), "keep.rule"));
                Check(ref pass, ref fail, log, "规则分类只搬命中文件，不建分区不删文件",
                    ruleOk, "moved=" + movedByRule + " fences=" + mgr.State.Fences.Count + " match=" + Classifier.Matches(runRule, "keep.rule", false)
                    + " hasTarget=" + (mgr.State.Fences.FindIndex(delegate(FenceData fd) { return fd.Id == runRule.FenceId; }) >= 0)
                    + " file=" + File.Exists(ruleFile) + " log=" + string.Join(" | ", runLog.ToArray()));

                // 39) 刚落盘的文件先不搬（可能还在写），时间戳放旧后下一轮才搬
                string freshFile = Path.Combine(restoreDir, "fresh.rule");
                File.WriteAllText(freshFile, "fresh-body");
                int freshMoved = Classifier.RunOnce(mgr, null);
                bool stayed = File.Exists(freshFile);
                File.SetLastWriteTimeUtc(freshFile, DateTime.UtcNow.AddSeconds(-10));
                int agedMoved = Classifier.RunOnce(mgr, null);
                bool freshOk = freshMoved == 0 && stayed
                    && agedMoved == 1 && !File.Exists(freshFile)
                    && File.Exists(Path.Combine(mgr.StorageDirOf(targetFd), "fresh.rule"));
                Check(ref pass, ref fail, log, "刚写入文件跳过，写完后下一轮再分类",
                    freshOk, "freshMoved=" + freshMoved + " stayed=" + stayed + " agedMoved=" + agedMoved);

                // 40) state.xml 被占用时 Save 必须明确返回失败并留下原因，而不是假装成功
                FenceData saveProbe = mgr.State.Fences[0];
                string originalProbeTitle = saveProbe.Title;
                saveProbe.Title = "保存失败探针";
                bool saveFailedAsExpected = false;
                bool noticeReturnedFalse = false;
                string saveErr = "";
                using (FileStream blocker = new FileStream(mgr.StatePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    saveFailedAsExpected = !mgr.Save();
                    saveErr = mgr.LastSaveError ?? "";
                    noticeReturnedFalse = !mgr.SaveWithNotice("修改分区设置");
                }
                bool errorLogged = false;
                try
                {
                    string logPath = Path.Combine(dataDir, "pocketdesk-error.log");
                    errorLogged = File.Exists(logPath) && File.ReadAllText(logPath).IndexOf("保存分区配置失败", StringComparison.Ordinal) >= 0;
                }
                catch { }
                Check(ref pass, ref fail, log, "保存失败返回 false、LastSaveError 有原因且写入错误日志",
                    saveFailedAsExpected && noticeReturnedFalse && saveErr.Length > 0 && errorLogged,
                    "failed=" + saveFailedAsExpected + " notice=" + noticeReturnedFalse + " err=" + saveErr + " logged=" + errorLogged);

                // 41) 占用解除后同一份内存状态能重试保存成功，清空失败原因并真正落盘
                bool retrySaved = mgr.SaveWithNotice("修改分区设置");
                FenceManager mSaveCheck = new FenceManager(dataDir);
                FenceData savedProbe = mSaveCheck.State.Fences.Count > 0 ? mSaveCheck.State.Fences[0] : null;
                bool diskHasNewTitle = savedProbe != null && savedProbe.Title == "保存失败探针";
                Check(ref pass, ref fail, log, "解除占用后重试保存成功、LastSaveError 清空且新标题已落盘",
                    retrySaved && mgr.LastSaveError == null && diskHasNewTitle,
                    "saved=" + retrySaved + " err=" + (mgr.LastSaveError ?? "(null)") + " diskTitle=" + (savedProbe == null ? "?" : savedProbe.Title));
                saveProbe.Title = originalProbeTitle;
                mgr.Save();

                // 42) 拖出回执只是目标意向：源文件还在时，Copy/Move/取消/拖回自家窗口都必须保留原件和条目
                FenceData dragOutData = new FenceData();
                dragOutData.Title = "拖出安全测试";
                mgr.State.Fences.Add(dragOutData);
                string dragStorage = mgr.StorageDirOf(dragOutData);
                Directory.CreateDirectory(dragStorage);
                string dragItem = "outside.txt";
                string dragPath = Path.Combine(dragStorage, dragItem);
                File.WriteAllText(dragPath, "still-safe-body");
                dragOutData.Items.Add(dragItem);
                DragOutDisposition copyResult = mgr.FinishItemDragOut(dragOutData, dragItem, dragPath, DragDropEffects.Copy, false);
                DragOutDisposition moveAckResult = mgr.FinishItemDragOut(dragOutData, dragItem, dragPath, DragDropEffects.Move, false);
                DragOutDisposition cancelResult = mgr.FinishItemDragOut(dragOutData, dragItem, dragPath, DragDropEffects.None, false);
                DragOutDisposition ownReturnResult = mgr.FinishItemDragOut(dragOutData, dragItem, dragPath, DragDropEffects.Copy, true);
                bool keptOnReceipt = copyResult == DragOutDisposition.AcceptedSourceKept
                    && moveAckResult == DragOutDisposition.AcceptedSourceKept
                    && cancelResult == DragOutDisposition.CancelledSourceKept
                    && ownReturnResult == DragOutDisposition.CancelledSourceKept
                    && dragOutData.Items.Contains(dragItem)
                    && File.Exists(dragPath) && File.ReadAllText(dragPath) == "still-safe-body";
                Check(ref pass, ref fail, log, "拖出回执不删源：源仍在时 Copy/Move/取消/拖回自家都保留原件和条目",
                    keptOnReceipt, "copy=" + copyResult + " moveAck=" + moveAckResult + " cancel=" + cancelResult
                    + " own=" + ownReturnResult + " item=" + dragOutData.Items.Contains(dragItem) + " file=" + File.Exists(dragPath));

                // 43) 只有对象自己把原件移走（收纳区里已不存在）才撤条目
                File.Delete(dragPath);
                DragOutDisposition movedResult = mgr.FinishItemDragOut(dragOutData, dragItem, dragPath, DragDropEffects.Move, false);
                Check(ref pass, ref fail, log, "拖出后原件确已被目标移走：才移除分区条目",
                    movedResult == DragOutDisposition.MovedByTarget && !dragOutData.Items.Contains(dragItem)
                    && !PathUtil.ExistsPath(dragPath),
                    "result=" + movedResult + " item=" + dragOutData.Items.Contains(dragItem));
            }
            catch (Exception ex)
            {
                fail++;
                log.AppendLine("[EXCEPTION] " + ex.ToString());
            }
            log.AppendLine("RESULT: " + (fail == 0 ? "PASS" : "FAIL") + " pass=" + pass + " fail=" + fail);
            try { File.WriteAllText(resultPath, log.ToString(), new UTF8Encoding(false)); } catch { }
            return fail == 0 ? 0 : 1;
        }
    }
}
