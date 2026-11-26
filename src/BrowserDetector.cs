using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BrowserWheel
{
    public static class BrowserDetector
    {
        public const string SelfAppKeyName = "BrowserWheel";

        public static List<BrowserInfo> DetectInstalledBrowsers(AppConfig config)
        {
            List<BrowserInfo> results = new List<BrowserInfo>();
            HashSet<string> seenExePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hideIe = config == null || config.HideInternetExplorer;

            // 1. Standard StartMenuInternet across HKCU, HKLM (64-bit), HKLM (32-bit / WOW6432Node)
            ScanStartMenuInternet(RegistryHive.CurrentUser, RegistryView.Default, true, results, seenExePaths, hideIe);
            ScanStartMenuInternet(RegistryHive.LocalMachine, RegistryView.Registry64, false, results, seenExePaths, hideIe);
            ScanStartMenuInternet(RegistryHive.LocalMachine, RegistryView.Registry32, false, results, seenExePaths, hideIe);

            // 2. RegisteredApplications (catches UWP/MSIX/modern browsers registered outside StartMenuInternet)
            ScanRegisteredApplications(RegistryHive.CurrentUser, RegistryView.Default, true, results, seenExePaths, hideIe);
            ScanRegisteredApplications(RegistryHive.LocalMachine, RegistryView.Registry64, false, results, seenExePaths, hideIe);
            ScanRegisteredApplications(RegistryHive.LocalMachine, RegistryView.Registry32, false, results, seenExePaths, hideIe);

            // 3. Well-known fallback installation paths for portable/non-registered browsers
            ScanWellKnownInstallPaths(results, seenExePaths);

            // 4. User custom browsers from config
            if (config != null && config.CustomBrowsers != null)
            {
                for (int i = 0; i < config.CustomBrowsers.Count; i++)
                {
                    CustomBrowserEntry entry = config.CustomBrowsers[i];
                    if (entry == null || string.IsNullOrEmpty(entry.ExecutablePath))
                    {
                        continue;
                    }
                    string exe = NormalizePath(entry.ExecutablePath);
                    if (string.IsNullOrEmpty(exe) || !File.Exists(exe) || seenExePaths.Contains(exe))
                    {
                        continue;
                    }
                    if (IsSelfExecutable(exe))
                    {
                        continue;
                    }

                    BrowserInfo info = new BrowserInfo();
                    info.Id = BuildBrowserId(exe);
                    info.Name = string.IsNullOrEmpty(entry.Name) ? Path.GetFileNameWithoutExtension(exe) : entry.Name.Trim();
                    info.ShortName = MakeShortName(info.Name);
                    info.ExecutablePath = exe;
                    info.CommandTemplate = "\"" + exe + "\" \"%1\"";
                    info.IconSource = exe + ",0";
                    info.IsCustom = true;
                    LoadBrowserIcons(info);
                    seenExePaths.Add(exe);
                    results.Add(info);
                }
            }

            // Sort deterministically so browser angles stay consistent across sessions
            results.Sort(delegate(BrowserInfo a, BrowserInfo b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });

            return results;
        }

        private static void ScanStartMenuInternet(
            RegistryHive hive,
            RegistryView view,
            bool isUser,
            List<BrowserInfo> results,
            HashSet<string> seenExePaths,
            bool hideIe)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey clientsKey = baseKey.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet"))
                {
                    if (clientsKey == null)
                    {
                        return;
                    }

                    string[] subNames = clientsKey.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        string subName = subNames[i];
                        if (string.Equals(subName, SelfAppKeyName, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        try
                        {
                            using (RegistryKey browserKey = clientsKey.OpenSubKey(subName))
                            {
                                if (browserKey == null)
                                {
                                    continue;
                                }

                                BrowserInfo info = ParseStartMenuInternetKey(browserKey, subName, isUser);
                                TryAddBrowser(info, results, seenExePaths, hideIe);
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static BrowserInfo ParseStartMenuInternetKey(RegistryKey browserKey, string subName, bool isUser)
        {
            string openCmd = ReadSubKeyDefault(browserKey, @"shell\open\command");
            string progId = string.Empty;
            string httpProgId = string.Empty;
            string capAppName = string.Empty;
            string capAppIcon = string.Empty;

            using (RegistryKey capKey = browserKey.OpenSubKey("Capabilities"))
            {
                if (capKey != null)
                {
                    capAppName = capKey.GetValue("ApplicationName") as string;
                    capAppIcon = capKey.GetValue("ApplicationIcon") as string;

                    using (RegistryKey urlKey = capKey.OpenSubKey("URLAssociations"))
                    {
                        if (urlKey != null)
                        {
                            progId = urlKey.GetValue("https") as string;
                            httpProgId = urlKey.GetValue("http") as string;
                            if (string.IsNullOrEmpty(progId))
                            {
                                progId = httpProgId;
                            }
                            if (string.IsNullOrEmpty(httpProgId))
                            {
                                httpProgId = progId;
                            }
                        }
                    }
                }
            }

            string progIdCommand = ResolveProgIdOpenCommand(progId);
            if (string.IsNullOrEmpty(progIdCommand) && !string.IsNullOrEmpty(httpProgId))
            {
                progIdCommand = ResolveProgIdOpenCommand(httpProgId);
            }
            string commandTemplate = !string.IsNullOrEmpty(progIdCommand) ? progIdCommand : openCmd;
            string exePath = ExtractExecutablePath(openCmd);
            if (string.IsNullOrEmpty(exePath))
            {
                exePath = ExtractExecutablePath(progIdCommand);
            }

            if (string.IsNullOrEmpty(exePath))
            {
                return null;
            }

            string name = ResolveDisplayName(
                capAppName,
                browserKey.GetValue("LocalizedString") as string,
                browserKey.GetValue(null) as string,
                subName,
                exePath);

            // Prefer StartMenuInternet\DefaultIcon and Capabilities\ApplicationIcon (actual app logo, not document icon)
            string defaultIcon = ReadSubKeyDefault(browserKey, "DefaultIcon");
            string iconSource = !string.IsNullOrEmpty(defaultIcon)
                ? defaultIcon
                : (!string.IsNullOrEmpty(capAppIcon) ? capAppIcon : (exePath + ",0"));

            BrowserInfo info = new BrowserInfo();
            info.Id = BuildBrowserId(exePath);
            info.Name = name;
            info.ShortName = MakeShortName(name);
            info.ExecutablePath = NormalizePath(exePath);
            info.CommandTemplate = commandTemplate ?? string.Empty;
            info.IconSource = iconSource;
            info.ProgId = progId ?? string.Empty;
            info.HttpProgId = httpProgId ?? string.Empty;
            info.RegisteredAppName = !string.IsNullOrEmpty(capAppName)
                ? NativeMethods.ResolveIndirectString(capAppName)
                : subName;
            info.IsUserRegistered = isUser;
            info.IsInternetExplorer = IsInternetExplorerExe(info.ExecutablePath, subName);
            return info;
        }

        private static void ScanRegisteredApplications(
            RegistryHive hive,
            RegistryView view,
            bool isUser,
            List<BrowserInfo> results,
            HashSet<string> seenExePaths,
            bool hideIe)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey regApps = baseKey.OpenSubKey(@"SOFTWARE\RegisteredApplications"))
                {
                    if (regApps == null)
                    {
                        return;
                    }

                    string[] valueNames = regApps.GetValueNames();
                    for (int i = 0; i < valueNames.Length; i++)
                    {
                        string appName = valueNames[i];
                        if (string.Equals(appName, SelfAppKeyName, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string capPath = regApps.GetValue(appName) as string;
                        if (string.IsNullOrEmpty(capPath))
                        {
                            continue;
                        }

                        try
                        {
                            using (RegistryKey capKey = baseKey.OpenSubKey(capPath))
                            {
                                if (capKey == null)
                                {
                                    continue;
                                }

                                string httpsProgId = null;
                                string httpProgId = null;
                                using (RegistryKey urlKey = capKey.OpenSubKey("URLAssociations"))
                                {
                                    if (urlKey == null)
                                    {
                                        continue;
                                    }
                                    httpsProgId = urlKey.GetValue("https") as string;
                                    httpProgId = urlKey.GetValue("http") as string;
                                }

                                // Must handle both http and https to qualify as a web browser
                                if (string.IsNullOrEmpty(httpsProgId) || string.IsNullOrEmpty(httpProgId))
                                {
                                    continue;
                                }

                                if (string.Equals(httpsProgId, BrowserSwitcher.UrlProgId, StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(httpsProgId, BrowserSwitcher.HtmlProgId, StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                string progIdCommand = ResolveProgIdOpenCommand(httpsProgId);
                                if (string.IsNullOrEmpty(progIdCommand))
                                {
                                    progIdCommand = ResolveProgIdOpenCommand(httpProgId);
                                }

                                string exePath = ExtractExecutablePath(progIdCommand);
                                if (string.IsNullOrEmpty(exePath))
                                {
                                    continue;
                                }

                                string capAppName = capKey.GetValue("ApplicationName") as string;
                                string capAppIcon = capKey.GetValue("ApplicationIcon") as string;
                                string name = ResolveDisplayName(capAppName, null, appName, appName, exePath);

                                BrowserInfo info = new BrowserInfo();
                                info.Id = BuildBrowserId(exePath);
                                info.Name = name;
                                info.ShortName = MakeShortName(name);
                                info.ExecutablePath = NormalizePath(exePath);
                                info.CommandTemplate = progIdCommand ?? string.Empty;
                                info.IconSource = !string.IsNullOrEmpty(capAppIcon) ? capAppIcon : (exePath + ",0");
                                info.ProgId = httpsProgId;
                                info.HttpProgId = httpProgId;
                                info.RegisteredAppName = appName;
                                info.IsUserRegistered = isUser;
                                info.IsInternetExplorer = IsInternetExplorerExe(info.ExecutablePath, appName);

                                TryAddBrowser(info, results, seenExePaths, hideIe);
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void ScanWellKnownInstallPaths(List<BrowserInfo> results, HashSet<string> seenExePaths)
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            string[,] known = new string[,]
            {
                { "Google Chrome", Path.Combine(pf, @"Google\Chrome\Application\chrome.exe") },
                { "Google Chrome", Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe") },
                { "Google Chrome", Path.Combine(local, @"Google\Chrome\Application\chrome.exe") },
                { "Chrome Canary", Path.Combine(local, @"Google\Chrome SxS\Application\chrome.exe") },
                { "Microsoft Edge", Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe") },
                { "Microsoft Edge", Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe") },
                { "Mozilla Firefox", Path.Combine(pf, @"Mozilla Firefox\firefox.exe") },
                { "Mozilla Firefox", Path.Combine(pf86, @"Mozilla Firefox\firefox.exe") },
                { "Brave", Path.Combine(pf, @"BraveSoftware\Brave-Browser\Application\brave.exe") },
                { "Brave", Path.Combine(local, @"BraveSoftware\Brave-Browser\Application\brave.exe") },
                { "Opera", Path.Combine(local, @"Programs\Opera\opera.exe") },
                { "Opera GX", Path.Combine(local, @"Programs\Opera GX\opera.exe") },
                { "Vivaldi", Path.Combine(local, @"Vivaldi\Application\vivaldi.exe") },
                { "Vivaldi", Path.Combine(pf, @"Vivaldi\Application\vivaldi.exe") },
                { "Zen Browser", Path.Combine(pf, @"Zen Browser\zen.exe") },
                { "Zen Browser", Path.Combine(local, @"Zen Browser\zen.exe") },
                { "Arc", Path.Combine(local, @"Microsoft\WindowsApps\Arc.exe") },
                { "Floorp", Path.Combine(pf, @"Ablaze Floorp\floorp.exe") },
                { "LibreWolf", Path.Combine(pf, @"LibreWolf\librewolf.exe") },
                { "Waterfox", Path.Combine(pf, @"Waterfox\waterfox.exe") },
                { "Tor Browser", Path.Combine(local, @"Tor Browser\Browser\firefox.exe") },
                { "360安全浏览器", Path.Combine(local, @"360se6\Application\360se.exe") },
                { "360极速浏览器", Path.Combine(local, @"360Chrome\Chrome\Application\360chrome.exe") },
                { "360极速浏览器X", Path.Combine(local, @"360ChromeX\Chrome\Application\360chromex.exe") },
                { "QQ浏览器", Path.Combine(pf86, @"Tencent\QQBrowser\QQBrowser.exe") },
                { "QQ浏览器", Path.Combine(pf, @"Tencent\QQBrowser\QQBrowser.exe") },
                { "夸克浏览器", Path.Combine(local, @"Quark\Application\quark.exe") },
                { "Yandex", Path.Combine(local, @"Yandex\YandexBrowser\Application\browser.exe") }
            };

            int count = known.GetLength(0);
            for (int i = 0; i < count; i++)
            {
                string displayName = known[i, 0];
                string rawPath = known[i, 1];
                if (string.IsNullOrEmpty(rawPath))
                {
                    continue;
                }

                string exe = NormalizePath(rawPath);
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe) || seenExePaths.Contains(exe))
                {
                    continue;
                }

                BrowserInfo info = new BrowserInfo();
                info.Id = BuildBrowserId(exe);
                info.Name = displayName;
                info.ShortName = MakeShortName(displayName);
                info.ExecutablePath = exe;
                info.CommandTemplate = "\"" + exe + "\" \"%1\"";
                info.IconSource = exe + ",0";
                LoadBrowserIcons(info);
                seenExePaths.Add(exe);
                results.Add(info);
            }
        }

        private static void TryAddBrowser(
            BrowserInfo info,
            List<BrowserInfo> results,
            HashSet<string> seenExePaths,
            bool hideIe)
        {
            if (info == null || string.IsNullOrEmpty(info.ExecutablePath))
            {
                return;
            }
            if (IsSelfExecutable(info.ExecutablePath))
            {
                return;
            }
            if (hideIe && info.IsInternetExplorer)
            {
                return;
            }
            if (!File.Exists(info.ExecutablePath))
            {
                return;
            }
            if (seenExePaths.Contains(info.ExecutablePath))
            {
                return;
            }

            LoadBrowserIcons(info);
            seenExePaths.Add(info.ExecutablePath);
            results.Add(info);
        }

        private static bool IsSelfExecutable(string exePath)
        {
            try
            {
                string selfPath = NormalizePath(System.Reflection.Assembly.GetExecutingAssembly().Location);
                if (!string.IsNullOrEmpty(selfPath) &&
                    string.Equals(NormalizePath(exePath), selfPath, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                string fileName = Path.GetFileName(exePath);
                return string.Equals(fileName, "BrowserWheel.exe", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsInternetExplorerExe(string exePath, string keyName)
        {
            string file = Path.GetFileName(exePath ?? string.Empty);
            if (string.Equals(file, "iexplore.exe", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (!string.IsNullOrEmpty(keyName) &&
                string.Equals(keyName, "IEXPLORE.EXE", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        private static string ResolveProgIdOpenCommand(string progId)
        {
            if (string.IsNullOrEmpty(progId))
            {
                return string.Empty;
            }

            string subPath = @"Software\Classes\" + progId + @"\shell\open\command";
            string cmd = ReadRegistryDefault(Registry.CurrentUser, subPath);
            if (!string.IsNullOrEmpty(cmd))
            {
                return cmd;
            }
            cmd = ReadRegistryDefault(Registry.LocalMachine, subPath);
            if (!string.IsNullOrEmpty(cmd))
            {
                return cmd;
            }
            return ReadRegistryDefault(Registry.ClassesRoot, progId + @"\shell\open\command");
        }

        private static string ReadRegistryDefault(RegistryKey root, string subPath)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(subPath))
                {
                    if (key != null)
                    {
                        return key.GetValue(null) as string;
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        private static string ReadSubKeyDefault(RegistryKey parent, string subPath)
        {
            try
            {
                using (RegistryKey key = parent.OpenSubKey(subPath))
                {
                    if (key != null)
                    {
                        return key.GetValue(null) as string;
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        public static string ExtractExecutablePath(string command)
        {
            if (string.IsNullOrEmpty(command))
            {
                return string.Empty;
            }

            string expanded = Environment.ExpandEnvironmentVariables(command.Trim());
            if (expanded.StartsWith("\"", StringComparison.Ordinal))
            {
                int closingQuote = expanded.IndexOf('"', 1);
                if (closingQuote > 1)
                {
                    return expanded.Substring(1, closingQuote - 1).Trim();
                }
            }

            // Unquoted path: look for .exe boundary first (handles spaces in Program Files without quotes)
            int exeIdx = expanded.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0)
            {
                return expanded.Substring(0, exeIdx + 4).Trim();
            }

            int spaceIdx = expanded.IndexOf(' ');
            if (spaceIdx > 0)
            {
                return expanded.Substring(0, spaceIdx).Trim();
            }

            return expanded;
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
                return Path.GetFullPath(expanded);
            }
            catch
            {
                return path.Trim().Trim('"');
            }
        }

        public static string BuildBrowserId(string exePath)
        {
            return NormalizePath(exePath).ToLowerInvariant();
        }

        private static string ResolveDisplayName(string capName, string localized, string defaultVal, string fallbackKey, string exePath)
        {
            string[] candidates = new string[] { capName, localized, defaultVal, fallbackKey };
            for (int i = 0; i < candidates.Length; i++)
            {
                string resolved = NativeMethods.ResolveIndirectString(candidates[i]);
                if (!string.IsNullOrEmpty(resolved) && !resolved.StartsWith("@", StringComparison.Ordinal))
                {
                    return resolved.Trim();
                }
            }

            try
            {
                System.Diagnostics.FileVersionInfo fvi = System.Diagnostics.FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrEmpty(fvi.ProductName))
                {
                    return fvi.ProductName.Trim();
                }
            }
            catch
            {
            }

            return Path.GetFileNameWithoutExtension(exePath);
        }

        public static string MakeShortName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "Browser";
            }
            string s = name.Trim();
            if (s.Equals("Google Chrome", StringComparison.OrdinalIgnoreCase)) return "Chrome";
            if (s.Equals("Microsoft Edge", StringComparison.OrdinalIgnoreCase)) return "Edge";
            if (s.Equals("Mozilla Firefox", StringComparison.OrdinalIgnoreCase)) return "Firefox";
            if (s.Equals("Brave Browser", StringComparison.OrdinalIgnoreCase)) return "Brave";
            if (s.Equals("Internet Explorer", StringComparison.OrdinalIgnoreCase)) return "IE";
            if (s.Length > 14)
            {
                return s.Substring(0, 13) + "…";
            }
            return s;
        }

        public static void LoadBrowserIcons(BrowserInfo info)
        {
            if (info == null)
            {
                return;
            }

            Bitmap bmp = ExtractHighResIconBitmap(info.IconSource);
            if (bmp == null && !string.IsNullOrEmpty(info.ExecutablePath))
            {
                bmp = ExtractHighResIconBitmap(info.ExecutablePath + ",0");
            }
            if (bmp == null)
            {
                bmp = AppIconFactory.CreateFallbackBrowserBitmap(
                    !string.IsNullOrEmpty(info.ShortName) ? info.ShortName : info.Name,
                    128);
            }

            info.IconBitmap = bmp;
            info.TrayIcon = AppIconFactory.CreateBrowserTrayIcon(bmp);
        }

        public static Bitmap ExtractHighResIconBitmap(string iconSource)
        {
            if (string.IsNullOrEmpty(iconSource))
            {
                return null;
            }

            string filePath;
            int iconIndex;
            ParseIconLocation(iconSource, out filePath, out iconIndex);
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            // Direct image file (.png / .bmp / .jpg)
            string ext = Path.GetExtension(filePath);
            if (string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".bmp", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using (Bitmap raw = new Bitmap(filePath))
                    {
                        return ResizeToSquareBitmap(raw, 128);
                    }
                }
                catch
                {
                }
            }

            // Try PrivateExtractIcons at progressively smaller high-res sizes for sharpest quality
            int[] targetSizes = new int[] { 128, 64, 48, 32 };
            for (int i = 0; i < targetSizes.Length; i++)
            {
                int sz = targetSizes[i];
                IntPtr[] icons = new IntPtr[1];
                uint[] ids = new uint[1];
                uint extracted = NativeMethods.PrivateExtractIcons(filePath, iconIndex, sz, sz, icons, ids, 1, 0);
                if (extracted > 0 && icons[0] != IntPtr.Zero)
                {
                    try
                    {
                        using (Icon ic = Icon.FromHandle(icons[0]))
                        using (Bitmap raw = ic.ToBitmap())
                        {
                            return ResizeToSquareBitmap(raw, 128);
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        NativeMethods.DestroyIcon(icons[0]);
                    }
                }
            }

            // Fallback: ExtractIconEx
            try
            {
                IntPtr[] large = new IntPtr[1];
                uint count = NativeMethods.ExtractIconEx(filePath, iconIndex, large, null, 1);
                if (count > 0 && large[0] != IntPtr.Zero)
                {
                    try
                    {
                        using (Icon ic = Icon.FromHandle(large[0]))
                        using (Bitmap raw = ic.ToBitmap())
                        {
                            return ResizeToSquareBitmap(raw, 128);
                        }
                    }
                    finally
                    {
                        NativeMethods.DestroyIcon(large[0]);
                    }
                }
            }
            catch
            {
            }

            // Fallback: SHGetFileInfo
            try
            {
                NativeMethods.SHFILEINFO shfi = new NativeMethods.SHFILEINFO();
                IntPtr res = NativeMethods.SHGetFileInfo(
                    filePath,
                    0,
                    ref shfi,
                    (uint)Marshal.SizeOf(shfi),
                    NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);
                if (res != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        using (Icon ic = Icon.FromHandle(shfi.hIcon))
                        using (Bitmap raw = ic.ToBitmap())
                        {
                            return ResizeToSquareBitmap(raw, 128);
                        }
                    }
                    finally
                    {
                        NativeMethods.DestroyIcon(shfi.hIcon);
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        public static void ParseIconLocation(string iconLocation, out string filePath, out int iconIndex)
        {
            filePath = string.Empty;
            iconIndex = 0;
            if (string.IsNullOrEmpty(iconLocation))
            {
                return;
            }

            string raw = Environment.ExpandEnvironmentVariables(iconLocation.Trim());
            int lastComma = raw.LastIndexOf(',');
            if (lastComma > 0)
            {
                string indexStr = raw.Substring(lastComma + 1).Trim();
                int parsedIndex;
                if (int.TryParse(indexStr, out parsedIndex))
                {
                    iconIndex = parsedIndex;
                    raw = raw.Substring(0, lastComma).Trim();
                }
            }

            filePath = raw.Trim().Trim('"');
        }

        private static Bitmap ResizeToSquareBitmap(Bitmap source, int size)
        {
            Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(source, new Rectangle(0, 0, size, size));
            }
            return dst;
        }
    }
}
