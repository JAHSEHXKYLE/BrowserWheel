using System;
using Microsoft.Win32;

namespace BrowserWheel
{
    public static class AutoStartManager
    {
        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "BrowserWheel";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    string val = key.GetValue(ValueName) as string;
                    return !string.IsNullOrEmpty(val);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetEnabled(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunRegistryPath))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    if (enable)
                    {
                        string fullPath = BrowserDetector.NormalizePath(exePath);
                        string command = "\"" + fullPath + "\" --minimized";
                        key.SetValue(ValueName, command, RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(ValueName) != null)
                        {
                            key.DeleteValue(ValueName, false);
                        }
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SyncWithConfig(AppConfig config, string exePath)
        {
            if (config == null)
            {
                return;
            }
            SetEnabled(config.AutoStart, exePath);
        }
    }
}
