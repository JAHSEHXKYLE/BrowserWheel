using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BrowserWheel
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\BrowserWheel_SingleInstance_v1";

        [STAThread]
        private static int Main(string[] args)
        {
            // 1. Internal helper CLI for generating multi-resolution .ico during build
            if (args != null && args.Length >= 2 &&
                string.Equals(args[0], "--generate-icon", StringComparison.OrdinalIgnoreCase))
            {
                AppIconFactory.SaveMultiSizeIco(args[1]);
                return 0;
            }

            // 2. Ultra-fast headless URL / HTML forwarder mode (bypasses UI & single-instance mutex)
            string openTarget;
            if (TryExtractOpenTarget(args, out openTarget))
            {
                AppConfig cfg = AppConfig.Load(null);
                bool ok = BrowserSwitcher.ForwardOpenTarget(openTarget, cfg);
                return ok ? 0 : 1;
            }

            // 3. Normal resident system-tray mode
            NativeMethods.EnablePerMonitorDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool startMinimized = HasFlag(args, "--minimized");
            bool openSettingsFlag = HasFlag(args, "--settings");

            bool createdNew;
            using (Mutex mutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (!startMinimized)
                    {
                        bool signaled = KeyboardHookManager.SendSignalToRunningInstance(openSettingsFlag);
                        if (!signaled)
                        {
                            AppConfig existingCfg = AppConfig.Load(null);
                            MessageBox.Show(
                                string.Format(
                                    "BrowserWheel 已在系统托盘运行。\n请按 {0} 呼出环形切换菜单，或右键右下角托盘图标进行设置。",
                                    existingCfg.GetActiveHotkeysSummary()),
                                "BrowserWheel",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                        }
                    }
                    return 0;
                }

                using (TrayAppContext context = new TrayAppContext(startMinimized))
                {
                    if (openSettingsFlag)
                    {
                        context.OpenHotkeySettingsOnLoad();
                    }
                    Application.Run(context);
                }
                GC.KeepAlive(mutex);
            }

            return 0;
        }

        public static bool TryExtractOpenTarget(string[] args, out string target)
        {
            target = string.Empty;
            if (args == null || args.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--open", StringComparison.OrdinalIgnoreCase))
                {
                    target = (i + 1 < args.Length) ? args[i + 1] : string.Empty;
                    return true;
                }
            }

            // Direct URL or HTML file invocation (e.g., ShellExecute passing a URL as arg[0])
            string first = args[0] ?? string.Empty;
            if (first.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                first.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                first.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                target = first;
                return true;
            }

            string ext = Path.GetExtension(first);
            if (!string.IsNullOrEmpty(ext) &&
                (string.Equals(ext, ".htm", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(ext, ".html", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(ext, ".shtml", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(ext, ".xhtml", StringComparison.OrdinalIgnoreCase)))
            {
                target = first;
                return true;
            }

            return false;
        }

        private static bool HasFlag(string[] args, string flag)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
