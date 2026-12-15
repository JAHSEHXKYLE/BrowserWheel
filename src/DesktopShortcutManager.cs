using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace BrowserWheel
{
    public static class DesktopShortcutManager
    {
        public const string ShortcutFileName = "BrowserWheel.lnk";

        public static string GetDefaultShortcutPath()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return Path.Combine(desktop, ShortcutFileName);
        }

        public static bool Exists()
        {
            return ExistsAt(GetDefaultShortcutPath());
        }

        public static bool ExistsAt(string shortcutPath)
        {
            try
            {
                return !string.IsNullOrEmpty(shortcutPath) && File.Exists(shortcutPath);
            }
            catch
            {
                return false;
            }
        }

        public static bool CreateOrUpdate(string exePath)
        {
            return CreateOrUpdateAt(GetDefaultShortcutPath(), exePath, string.Empty, "BrowserWheel - 快捷切换全局默认浏览器（双击呼出环形菜单）");
        }

        public static bool CreateOrUpdateAt(string shortcutPath, string exePath, string arguments, string description)
        {
            if (string.IsNullOrEmpty(shortcutPath) || string.IsNullOrEmpty(exePath))
            {
                return false;
            }

            string fullExe = BrowserDetector.NormalizePath(exePath);
            string workDir = Path.GetDirectoryName(fullExe);
            string shortcutDir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(shortcutDir) && !Directory.Exists(shortcutDir))
            {
                Directory.CreateDirectory(shortcutDir);
            }

            object shellLinkObj = null;
            try
            {
                shellLinkObj = new ShellLink();
                IShellLinkW link = (IShellLinkW)shellLinkObj;
                link.SetPath(fullExe);
                if (!string.IsNullOrEmpty(workDir))
                {
                    link.SetWorkingDirectory(workDir);
                }
                if (!string.IsNullOrEmpty(arguments))
                {
                    link.SetArguments(arguments);
                }
                if (!string.IsNullOrEmpty(description))
                {
                    link.SetDescription(description);
                }
                link.SetIconLocation(fullExe, 0);

                IPersistFile persistFile = (IPersistFile)shellLinkObj;
                persistFile.Save(shortcutPath, true);
                return File.Exists(shortcutPath);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (shellLinkObj != null)
                {
                    try { Marshal.FinalReleaseComObject(shellLinkObj); } catch { }
                }
            }
        }

        public static string ReadTargetPath(string shortcutPath)
        {
            if (string.IsNullOrEmpty(shortcutPath) || !File.Exists(shortcutPath))
            {
                return string.Empty;
            }

            object shellLinkObj = null;
            try
            {
                shellLinkObj = new ShellLink();
                IPersistFile persistFile = (IPersistFile)shellLinkObj;
                persistFile.Load(shortcutPath, 0);

                IShellLinkW link = (IShellLinkW)shellLinkObj;
                StringBuilder sb = new StringBuilder(520);
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                return sb.ToString();
            }
            catch
            {
                return string.Empty;
            }
            finally
            {
                if (shellLinkObj != null)
                {
                    try { Marshal.FinalReleaseComObject(shellLinkObj); } catch { }
                }
            }
        }

        public static void SyncPathIfExists(string exePath)
        {
            string shortcutPath = GetDefaultShortcutPath();
            if (!ExistsAt(shortcutPath))
            {
                return;
            }
            string currentTarget = BrowserDetector.NormalizePath(ReadTargetPath(shortcutPath));
            string desiredTarget = BrowserDetector.NormalizePath(exePath);
            if (!string.Equals(currentTarget, desiredTarget, StringComparison.OrdinalIgnoreCase))
            {
                CreateOrUpdate(exePath);
            }
        }

        public static bool Remove()
        {
            return RemoveAt(GetDefaultShortcutPath());
        }

        public static bool RemoveAt(string shortcutPath)
        {
            try
            {
                if (!string.IsNullOrEmpty(shortcutPath) && File.Exists(shortcutPath))
                {
                    File.Delete(shortcutPath);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out ushort pwHotkey);
            void SetHotkey(ushort wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }
    }
}
