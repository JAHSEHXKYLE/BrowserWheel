using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace BrowserWheel
{
    public struct TakeoverStatus
    {
        public bool HttpTakenOver;
        public bool HttpsTakenOver;
        public string HttpProgId;
        public string HttpsProgId;

        public bool IsFullyTakenOver
        {
            get { return HttpTakenOver && HttpsTakenOver; }
        }

        public bool IsPartiallyTakenOver
        {
            get { return (HttpTakenOver || HttpsTakenOver) && !IsFullyTakenOver; }
        }
    }

    public static class BrowserSwitcher
    {
        public const string RegisteredAppName = "BrowserWheel";
        public const string DisplayName = "BrowserWheel 快捷默认浏览器";
        public const string AppUserModelId = "BrowserWheel.App";
        public const string UrlProgId = "BrowserWheelURL";
        public const string HtmlProgId = "BrowserWheelHTML";

        /// <summary>
        /// Registers BrowserWheel in HKCU (no admin required) matching Chrome/Edge's exact Windows 11
        /// StartMenuInternet + Capabilities + ProgId\Application schema so Windows Default Apps
        /// "Set default" binds HTTP, HTTPS, .htm, and .html cleanly together.
        /// </summary>
        public static bool EnsureBrowserRegistration(string exePath)
        {
            if (string.IsNullOrEmpty(exePath))
            {
                return false;
            }

            string fullExe = BrowserDetector.NormalizePath(exePath);
            string openUrlCmd = "\"" + fullExe + "\" --open \"%1\"";
            string openAppCmd = "\"" + fullExe + "\" --open";
            string iconLoc = fullExe + ",0";

            try
            {
                // 1. Unified HTML/HTTP/HTTPS ProgId (mirrors ChromeHTML / MSEdgeHTM structure)
                RegisterProgId(HtmlProgId, "BrowserWheel Web Document", openUrlCmd, iconLoc);

                // 2. Keep BrowserWheelURL identically registered for backward compatibility
                //    (and remove any legacy 'URL Protocol' value that could confuse http association)
                RegisterProgId(UrlProgId, "BrowserWheel Web Link", openUrlCmd, iconLoc);

                // 3. Applications\BrowserWheel.exe entry
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\BrowserWheel.exe"))
                {
                    if (key != null)
                    {
                        key.SetValue("FriendlyAppName", DisplayName);
                    }
                }
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\BrowserWheel.exe\DefaultIcon"))
                {
                    if (key != null) key.SetValue(null, iconLoc);
                }
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\BrowserWheel.exe\shell\open\command"))
                {
                    if (key != null) key.SetValue(null, openUrlCmd);
                }

                // 4. StartMenuInternet Client registration
                string clientBase = @"Software\Clients\StartMenuInternet\" + RegisteredAppName;
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(clientBase))
                {
                    if (key != null) key.SetValue(null, DisplayName);
                }
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(clientBase + @"\DefaultIcon"))
                {
                    if (key != null) key.SetValue(null, iconLoc);
                }
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(clientBase + @"\shell\open\command"))
                {
                    if (key != null) key.SetValue(null, openAppCmd);
                }
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(clientBase + @"\InstallInfo"))
                {
                    if (key != null)
                    {
                        key.SetValue("ReinstallCommand", "\"" + fullExe + "\" --minimized");
                        key.SetValue("HideIconsCommand", "\"" + fullExe + "\" --minimized");
                        key.SetValue("ShowIconsCommand", "\"" + fullExe + "\" --minimized");
                        key.SetValue("IconsVisible", 1, RegistryValueKind.DWord);
                    }
                }
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(clientBase + @"\Capabilities"))
                {
                    if (key != null)
                    {
                        key.SetValue("ApplicationName", DisplayName);
                        key.SetValue("ApplicationDescription", "按住 Alt+` 呼出环形菜单，毫秒级切换 Windows 全局默认浏览器（同时支持 HTTP 与 HTTPS 链接）");
                        key.SetValue("ApplicationIcon", iconLoc);
                    }
                }
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(clientBase + @"\Capabilities\Startmenu"))
                {
                    if (key != null) key.SetValue("StartMenuInternet", RegisteredAppName);
                }
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(clientBase + @"\Capabilities\URLAssociations"))
                {
                    if (key != null)
                    {
                        // Use unified HtmlProgId identically to ChromeHTML / MSEdgeHTM so "Set default" binds both http & https cleanly
                        key.SetValue("http", HtmlProgId);
                        key.SetValue("https", HtmlProgId);
                    }
                }
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(clientBase + @"\Capabilities\FileAssociations"))
                {
                    if (key != null)
                    {
                        key.SetValue(".htm", HtmlProgId);
                        key.SetValue(".html", HtmlProgId);
                        key.SetValue(".shtml", HtmlProgId);
                        key.SetValue(".xht", HtmlProgId);
                        key.SetValue(".xhtml", HtmlProgId);
                    }
                }

                // 5. RegisteredApplications entry
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
                {
                    if (key != null)
                    {
                        key.SetValue(RegisteredAppName, clientBase + @"\Capabilities");
                    }
                }

                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void RegisterProgId(string progId, string friendlyDocName, string openUrlCmd, string iconLoc)
        {
            string basePath = @"Software\Classes\" + progId;
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(basePath))
            {
                if (key != null)
                {
                    key.SetValue(null, friendlyDocName);
                    key.SetValue("AppUserModelId", AppUserModelId);
                    // Remove legacy 'URL Protocol' marker if present (ChromeHTML / MSEdgeHTM do not set it)
                    if (key.GetValue("URL Protocol") != null)
                    {
                        key.DeleteValue("URL Protocol", false);
                    }
                }
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(basePath + @"\Application"))
            {
                if (key != null)
                {
                    key.SetValue("AppUserModelId", AppUserModelId);
                    key.SetValue("ApplicationIcon", iconLoc);
                    key.SetValue("ApplicationName", DisplayName);
                    key.SetValue("ApplicationDescription", "快速切换全局默认浏览器");
                    key.SetValue("ApplicationCompany", "BrowserWheel");
                }
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(basePath + @"\DefaultIcon"))
            {
                if (key != null) key.SetValue(null, iconLoc);
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(basePath + @"\shell\open\command"))
            {
                if (key != null) key.SetValue(null, openUrlCmd);
            }
        }

        public static void UnregisterBrowserHandler()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true))
                {
                    if (key != null && key.GetValue(RegisteredAppName) != null)
                    {
                        key.DeleteValue(RegisteredAppName, false);
                    }
                }
            }
            catch { }

            TryDeleteSubKeyTree(Registry.CurrentUser, @"Software\Clients\StartMenuInternet\" + RegisteredAppName);
            TryDeleteSubKeyTree(Registry.CurrentUser, @"Software\Classes\" + UrlProgId);
            TryDeleteSubKeyTree(Registry.CurrentUser, @"Software\Classes\" + HtmlProgId);
            TryDeleteSubKeyTree(Registry.CurrentUser, @"Software\Classes\Applications\BrowserWheel.exe");

            try
            {
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        private static void TryDeleteSubKeyTree(RegistryKey root, string subPath)
        {
            try
            {
                root.DeleteSubKeyTree(subPath, false);
            }
            catch
            {
            }
        }

        /// <summary>
        /// Queries Windows Shell for the currently effective default handler ProgId for a URL protocol ("http" or "https").
        /// Works across Windows 10 and Windows 11 24H2/25H2/26H2 (UserChoice & UserChoiceLatest).
        /// </summary>
        public static string QuerySystemDefaultProgId(string protocol)
        {
            string proto = string.IsNullOrEmpty(protocol) ? "https" : protocol.ToLowerInvariant();
            string progId = QueryAssocString(NativeMethods.ASSOCSTR_PROGID, proto);
            if (!string.IsNullOrEmpty(progId))
            {
                return progId;
            }

            string[] regPaths = new string[]
            {
                @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\" + proto + @"\UserChoiceLatest\ProgId",
                @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\" + proto + @"\UserChoice"
            };
            for (int i = 0; i < regPaths.Length; i++)
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(regPaths[i]))
                    {
                        if (key != null)
                        {
                            string val = key.GetValue("ProgId") as string;
                            if (!string.IsNullOrEmpty(val))
                            {
                                return val;
                            }
                        }
                    }
                }
                catch { }
            }
            return string.Empty;
        }

        public static string QuerySystemDefaultHttpsProgId()
        {
            return QuerySystemDefaultProgId("https");
        }

        public static string QuerySystemDefaultHttpProgId()
        {
            return QuerySystemDefaultProgId("http");
        }

        public static string QuerySystemDefaultExecutable(string protocol)
        {
            string proto = string.IsNullOrEmpty(protocol) ? "https" : protocol.ToLowerInvariant();
            return QueryAssocString(NativeMethods.ASSOCSTR_EXECUTABLE, proto);
        }

        public static string QuerySystemDefaultHttpsExecutable()
        {
            return QuerySystemDefaultExecutable("https");
        }

        public static bool IsProtocolHandledByBrowserWheel(string protocol)
        {
            string progId = QuerySystemDefaultProgId(protocol);
            if (IsBrowserWheelProgId(progId))
            {
                return true;
            }

            string exe = QuerySystemDefaultExecutable(protocol);
            if (!string.IsNullOrEmpty(exe))
            {
                string fileName = Path.GetFileName(exe);
                if (string.Equals(fileName, "BrowserWheel.exe", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsBrowserWheelProgId(string progId)
        {
            if (string.IsNullOrEmpty(progId))
            {
                return false;
            }
            return string.Equals(progId, HtmlProgId, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(progId, UrlProgId, StringComparison.OrdinalIgnoreCase);
        }

        public static TakeoverStatus GetTakeoverStatus()
        {
            TakeoverStatus status = new TakeoverStatus();
            status.HttpProgId = QuerySystemDefaultHttpProgId();
            status.HttpsProgId = QuerySystemDefaultHttpsProgId();
            status.HttpTakenOver = IsProtocolHandledByBrowserWheel("http");
            status.HttpsTakenOver = IsProtocolHandledByBrowserWheel("https");
            return status;
        }

        /// <summary>
        /// Returns true ONLY when BOTH http and https protocols are handled by BrowserWheel.
        /// </summary>
        public static bool IsBrowserWheelSystemDefault()
        {
            return GetTakeoverStatus().IsFullyTakenOver;
        }

        public static BrowserInfo MatchSystemDefaultBrowser(List<BrowserInfo> browsers)
        {
            if (browsers == null || browsers.Count == 0)
            {
                return null;
            }

            string sysProgId = QuerySystemDefaultHttpsProgId();
            if (string.IsNullOrEmpty(sysProgId) || IsBrowserWheelProgId(sysProgId))
            {
                sysProgId = QuerySystemDefaultHttpProgId();
            }

            string sysExe = BrowserDetector.NormalizePath(QuerySystemDefaultExecutable("https"));
            if (string.IsNullOrEmpty(sysExe) ||
                string.Equals(Path.GetFileName(sysExe), "BrowserWheel.exe", StringComparison.OrdinalIgnoreCase))
            {
                sysExe = BrowserDetector.NormalizePath(QuerySystemDefaultExecutable("http"));
            }

            for (int i = 0; i < browsers.Count; i++)
            {
                BrowserInfo b = browsers[i];
                if (!string.IsNullOrEmpty(sysProgId) && !IsBrowserWheelProgId(sysProgId))
                {
                    if ((!string.IsNullOrEmpty(b.ProgId) && string.Equals(b.ProgId, sysProgId, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrEmpty(b.HttpProgId) && string.Equals(b.HttpProgId, sysProgId, StringComparison.OrdinalIgnoreCase)))
                    {
                        return b;
                    }
                }
                if (!string.IsNullOrEmpty(sysExe) &&
                    string.Equals(b.ExecutablePath, sysExe, StringComparison.OrdinalIgnoreCase))
                {
                    return b;
                }
            }

            return browsers[0];
        }

        public static void OpenDefaultAppsSettingsForBrowserWheel()
        {
            OpenSettingsUri("ms-settings:defaultapps?registeredAppUser=" + Uri.EscapeDataString(RegisteredAppName));
        }

        public static void OpenDefaultAppsSettingsForBrowser(BrowserInfo browser)
        {
            if (browser != null && !string.IsNullOrEmpty(browser.RegisteredAppName))
            {
                string param = browser.IsUserRegistered ? "registeredAppUser" : "registeredAppMachine";
                OpenSettingsUri("ms-settings:defaultapps?" + param + "=" + Uri.EscapeDataString(browser.RegisteredAppName));
                return;
            }
            OpenSettingsUri("ms-settings:defaultapps");
        }

        public static void OpenDefaultAppsSettingsRoot()
        {
            OpenSettingsUri("ms-settings:defaultapps");
        }

        private static void OpenSettingsUri(string uri)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = uri;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
                try
                {
                    ProcessStartInfo fallback = new ProcessStartInfo();
                    fallback.FileName = "ms-settings:defaultapps";
                    fallback.UseShellExecute = true;
                    Process.Start(fallback);
                }
                catch { }
            }
        }

        /// <summary>
        /// Launches the specified browser directly (with no URL) so a clean browser window opens.
        /// </summary>
        public static bool LaunchBrowser(BrowserInfo browser)
        {
            if (browser == null || string.IsNullOrEmpty(browser.ExecutablePath))
            {
                return false;
            }

            string exePath = BrowserDetector.NormalizePath(browser.ExecutablePath);
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                return false;
            }

            if (string.Equals(Path.GetFileName(exePath), "BrowserWheel.exe", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string launchExe;
            string launchArgs;
            BuildLaunchCommand(browser.CommandTemplate, exePath, string.Empty, out launchExe, out launchArgs);

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = launchExe;
                psi.Arguments = launchArgs;
                string workDir = Path.GetDirectoryName(launchExe);
                if (!string.IsNullOrEmpty(workDir) && Directory.Exists(workDir))
                {
                    psi.WorkingDirectory = workDir;
                }
                psi.UseShellExecute = false;
                Process.Start(psi);
                return true;
            }
            catch
            {
                try
                {
                    ProcessStartInfo fallback = new ProcessStartInfo();
                    fallback.FileName = exePath;
                    fallback.UseShellExecute = true;
                    Process.Start(fallback);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Ultra-fast URL / HTML forwarder invoked when Windows launches BrowserWheel.exe --open &lt;target&gt;
        /// for either http://, https://, or local HTML files.
        /// </summary>
        public static bool ForwardOpenTarget(string target, AppConfig config)
        {
            string exePath = config != null ? config.ActiveBrowserExePath : string.Empty;
            string cmdTemplate = config != null ? config.ActiveBrowserCommandTemplate : string.Empty;
            bool isHttp = !string.IsNullOrEmpty(target) && target.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
            string progId = string.Empty;
            if (config != null)
            {
                progId = isHttp && !string.IsNullOrEmpty(config.ActiveBrowserHttpProgId)
                    ? config.ActiveBrowserHttpProgId
                    : config.ActiveBrowserProgId;
            }

            // If config has no valid browser or it was uninstalled, auto-discover the first available browser
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                List<BrowserInfo> detected = BrowserDetector.DetectInstalledBrowsers(config);
                if (detected.Count == 0)
                {
                    return false;
                }
                BrowserInfo fallback = detected[0];
                exePath = fallback.ExecutablePath;
                cmdTemplate = fallback.CommandTemplate;
                progId = isHttp && !string.IsNullOrEmpty(fallback.HttpProgId) ? fallback.HttpProgId : fallback.ProgId;
                if (config != null)
                {
                    config.SetActiveBrowser(fallback);
                    config.Save(null);
                }
                for (int i = 0; i < detected.Count; i++)
                {
                    detected[i].Dispose();
                }
            }

            // Guard against infinite self-invocation loop
            if (string.Equals(Path.GetFileName(exePath), "BrowserWheel.exe", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            try
            {
                string launchExe;
                string launchArgs;
                BuildLaunchCommand(cmdTemplate, exePath, target, out launchExe, out launchArgs);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = launchExe;
                psi.Arguments = launchArgs;
                psi.UseShellExecute = false;
                Process.Start(psi);
                return true;
            }
            catch
            {
                // Fallback via ProgId ShellExecuteEx (handles special MSIX/UWP DelegateExecute browsers)
                if (!string.IsNullOrEmpty(progId) && !string.IsNullOrEmpty(target))
                {
                    try
                    {
                        NativeMethods.SHELLEXECUTEINFO sei = new NativeMethods.SHELLEXECUTEINFO();
                        sei.cbSize = Marshal.SizeOf(typeof(NativeMethods.SHELLEXECUTEINFO));
                        sei.fMask = NativeMethods.SEE_MASK_CLASSNAME;
                        sei.lpVerb = "open";
                        sei.lpFile = target;
                        sei.lpClass = progId;
                        sei.nShow = NativeMethods.SW_SHOWNORMAL;
                        return NativeMethods.ShellExecuteEx(ref sei);
                    }
                    catch
                    {
                    }
                }
                return false;
            }
        }

        public static void BuildLaunchCommand(
            string commandTemplate,
            string fallbackExePath,
            string targetUrl,
            out string launchExe,
            out string launchArgs)
        {
            string trimmedTarget = targetUrl == null ? string.Empty : targetUrl.Trim();
            string template = commandTemplate == null ? string.Empty : commandTemplate.Trim();

            string parsedExe;
            string templateArgs;
            SplitCommandTemplate(template, out parsedExe, out templateArgs);

            launchExe = (!string.IsNullOrEmpty(parsedExe) && File.Exists(parsedExe))
                ? parsedExe
                : fallbackExePath;

            if (string.IsNullOrEmpty(trimmedTarget))
            {
                launchArgs = StripPlaceholderArgs(templateArgs);
                return;
            }

            if (string.IsNullOrEmpty(templateArgs))
            {
                launchArgs = QuoteArg(trimmedTarget);
                return;
            }

            // Chromium/Edge pattern: --single-argument %1 expects raw unquoted remainder
            int singleArgIdx = templateArgs.IndexOf("--single-argument", StringComparison.OrdinalIgnoreCase);
            if (singleArgIdx >= 0 &&
                (templateArgs.IndexOf("%1", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 templateArgs.IndexOf("%L", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                string replaced = ReplaceIgnoreCase(templateArgs, "\"%1\"", trimmedTarget);
                replaced = ReplaceIgnoreCase(replaced, "%1", trimmedTarget);
                replaced = ReplaceIgnoreCase(replaced, "\"%L\"", trimmedTarget);
                replaced = ReplaceIgnoreCase(replaced, "%L", trimmedTarget);
                launchArgs = replaced.Trim();
                return;
            }

            if (templateArgs.IndexOf("\"%1\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                templateArgs.IndexOf("\"%L\"", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string quoted = QuoteArg(trimmedTarget);
                string replaced = ReplaceIgnoreCase(templateArgs, "\"%1\"", quoted);
                replaced = ReplaceIgnoreCase(replaced, "\"%L\"", quoted);
                launchArgs = replaced.Trim();
                return;
            }

            if (templateArgs.IndexOf("%1", StringComparison.OrdinalIgnoreCase) >= 0 ||
                templateArgs.IndexOf("%L", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string quoted = QuoteArg(trimmedTarget);
                string replaced = ReplaceIgnoreCase(templateArgs, "%1", quoted);
                replaced = ReplaceIgnoreCase(replaced, "%L", quoted);
                launchArgs = replaced.Trim();
                return;
            }

            // No placeholder in templateArgs: append target URL safely
            launchArgs = (templateArgs + " " + QuoteArg(trimmedTarget)).Trim();
        }

        private static void SplitCommandTemplate(string template, out string exePath, out string args)
        {
            exePath = string.Empty;
            args = string.Empty;
            if (string.IsNullOrEmpty(template))
            {
                return;
            }

            string expanded = Environment.ExpandEnvironmentVariables(template.Trim());
            if (expanded.StartsWith("\"", StringComparison.Ordinal))
            {
                int closeQuote = expanded.IndexOf('"', 1);
                if (closeQuote > 1)
                {
                    exePath = expanded.Substring(1, closeQuote - 1).Trim();
                    args = expanded.Substring(closeQuote + 1).Trim();
                    return;
                }
            }

            int exeIdx = expanded.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0)
            {
                int endIdx = exeIdx + 4;
                exePath = expanded.Substring(0, endIdx).Trim();
                args = endIdx < expanded.Length ? expanded.Substring(endIdx).Trim() : string.Empty;
                return;
            }

            int spaceIdx = expanded.IndexOf(' ');
            if (spaceIdx > 0)
            {
                exePath = expanded.Substring(0, spaceIdx).Trim();
                args = expanded.Substring(spaceIdx + 1).Trim();
            }
            else
            {
                exePath = expanded;
                args = string.Empty;
            }
        }

        private static string StripPlaceholderArgs(string templateArgs)
        {
            if (string.IsNullOrEmpty(templateArgs))
            {
                return string.Empty;
            }

            string s = templateArgs;
            s = ReplaceIgnoreCase(s, "--single-argument \"%1\"", string.Empty);
            s = ReplaceIgnoreCase(s, "--single-argument %1", string.Empty);
            s = ReplaceIgnoreCase(s, "-osint -url \"%1\"", string.Empty);
            s = ReplaceIgnoreCase(s, "-url \"%1\"", string.Empty);
            s = ReplaceIgnoreCase(s, "-- \"%1\"", string.Empty);
            s = ReplaceIgnoreCase(s, "-- %1", string.Empty);
            s = ReplaceIgnoreCase(s, "\"%1\"", string.Empty);
            s = ReplaceIgnoreCase(s, "%1", string.Empty);
            s = ReplaceIgnoreCase(s, "\"%L\"", string.Empty);
            s = ReplaceIgnoreCase(s, "%L", string.Empty);
            s = s.Trim();
            if (s == "--")
            {
                return string.Empty;
            }
            return s;
        }

        private static string QuoteArg(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "\"\"";
            }
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string ReplaceIgnoreCase(string source, string oldValue, string newValue)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(oldValue))
            {
                return source;
            }
            StringBuilder sb = new StringBuilder();
            int pos = 0;
            while (pos < source.Length)
            {
                int idx = source.IndexOf(oldValue, pos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                {
                    sb.Append(source, pos, source.Length - pos);
                    break;
                }
                sb.Append(source, pos, idx - pos);
                sb.Append(newValue);
                pos = idx + oldValue.Length;
            }
            return sb.ToString();
        }

        private static string QueryAssocString(uint assocStr, string protocol)
        {
            try
            {
                uint length = 0;
                NativeMethods.AssocQueryString(NativeMethods.ASSOCF_NONE, assocStr, protocol, "open", null, ref length);
                if (length == 0)
                {
                    return string.Empty;
                }
                StringBuilder sb = new StringBuilder((int)length + 2);
                uint hr = NativeMethods.AssocQueryString(NativeMethods.ASSOCF_NONE, assocStr, protocol, "open", sb, ref length);
                if (hr == 0)
                {
                    return sb.ToString();
                }
            }
            catch
            {
            }
            return string.Empty;
        }
    }
}
