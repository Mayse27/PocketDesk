// PocketDesk · 入口：单实例、参数解析、全局异常日志
using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PocketDesk
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool selftest = false;
            bool drawFlag = false;
            bool startHidden = false;
            string dataDir = null;
            string resultFile = null;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--selftest") selftest = true;
                else if (a == "--draw") drawFlag = true;
                else if (a == "--tray" || a == "--minimized" || a == "--silent") startHidden = true;
                else if (a == "--datadir" && i + 1 < args.Length) dataDir = args[++i];
                else if (a == "--result" && i + 1 < args.Length) resultFile = args[++i];
            }
            if (string.IsNullOrEmpty(dataDir))
                dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PocketDesk Data");

            if (selftest)
            {
                int code = SelfTest.Run(dataDir, resultFile);
                Environment.ExitCode = code;
                return code;
            }

            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\PocketDesk.SingleInstance.v1", out createdNew))
            {
                if (!createdNew)
                {
                    // 已有实例在跑：直接找到它的控制中心窗口，同步发激活消息（广播对隐藏窗口不可靠）
                    uint msgActivate = Native.RegisterWindowMessage("PocketDesk.Activate");
                    uint msgDraw = Native.RegisterWindowMessage("PocketDesk.Draw");
                    uint msg = drawFlag ? msgDraw : msgActivate;
                    IntPtr hMain = FindMainWindow();
                    if (hMain != IntPtr.Zero)
                    {
                        IntPtr result;
                        Native.SendMessageTimeout(hMain, msg, IntPtr.Zero, IntPtr.Zero, 0x0002, 2000, out result);
                    }
                    else
                    {
                        Native.SendNotifyMessage(new IntPtr(0xffff), msg, IntPtr.Zero, IntPtr.Zero);
                    }
                    return 0;
                }

                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { LogError(e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { LogError(e.ExceptionObject as Exception); };

                try
                {
                    FenceManager mgr = new FenceManager(dataDir);
                    MainForm main = new MainForm(mgr);
                    mgr.CreateWindows();
                    if (startHidden) main.StartHiddenInTray();
                    if (drawFlag) main.BeginDrawOnShown();
                    Application.Run(main);
                }
                catch (Exception ex)
                {
                    LogError(ex);
                    MessageBox.Show("PocketDesk 启动出错：" + ex.Message, "PocketDesk", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
            return 0;
        }

        private static void LogError(Exception ex)
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pocketdesk-error.log");
                File.AppendAllText(path, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + (ex != null ? ex.ToString() : "null") + "\r\n\r\n");
            }
            catch { }
        }

        private static IntPtr FindMainWindow()
        {
            IntPtr found = IntPtr.Zero;
            try
            {
                Native.EnumWindows(delegate(IntPtr h, IntPtr p)
                {
                    if (Native.GetProp(h, "PocketDeskControlCenter") != IntPtr.Zero) { found = h; return false; }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return found;
        }
    }
}
