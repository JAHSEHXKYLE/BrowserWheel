using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace BrowserWheel
{
    public sealed class BrowserInfo : IDisposable
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ShortName { get; set; }
        public string ExecutablePath { get; set; }
        public string CommandTemplate { get; set; }
        public string IconSource { get; set; }
        public string ProgId { get; set; }
        public string HttpProgId { get; set; }
        public string RegisteredAppName { get; set; }
        public bool IsUserRegistered { get; set; }
        public bool IsInternetExplorer { get; set; }
        public bool IsCustom { get; set; }

        [ScriptIgnore]
        public Bitmap IconBitmap { get; set; }

        [ScriptIgnore]
        public Icon TrayIcon { get; set; }

        public BrowserInfo()
        {
            Id = string.Empty;
            Name = string.Empty;
            ShortName = string.Empty;
            ExecutablePath = string.Empty;
            CommandTemplate = string.Empty;
            IconSource = string.Empty;
            ProgId = string.Empty;
            HttpProgId = string.Empty;
            RegisteredAppName = string.Empty;
        }

        public void Dispose()
        {
            if (IconBitmap != null)
            {
                IconBitmap.Dispose();
                IconBitmap = null;
            }
            if (TrayIcon != null)
            {
                TrayIcon.Dispose();
                TrayIcon = null;
            }
        }
    }

    public sealed class CustomBrowserEntry
    {
        public string Name { get; set; }
        public string ExecutablePath { get; set; }

        public CustomBrowserEntry()
        {
            Name = string.Empty;
            ExecutablePath = string.Empty;
        }
    }

    public sealed class HotkeyBinding
    {
        public bool Enabled { get; set; }
        public bool Alt { get; set; }
        public bool Ctrl { get; set; }
        public bool Shift { get; set; }
        public bool Win { get; set; }
        public uint VirtualKey { get; set; }
        public uint ScanCode { get; set; }
        public bool MatchScanCode { get; set; }

        public HotkeyBinding()
        {
            Enabled = true;
            Alt = true;
            Ctrl = false;
            Shift = false;
            Win = false;
            VirtualKey = NativeMethods.VK_OEM_3;
            ScanCode = NativeMethods.SCAN_BACKTICK;
            MatchScanCode = true;
        }

        public bool HasAnyModifier
        {
            get { return Alt || Ctrl || Shift || Win; }
        }

        public bool IsValid
        {
            get { return VirtualKey != 0; }
        }

        public static HotkeyBinding CreateDefaultPrimary()
        {
            HotkeyBinding binding = new HotkeyBinding();
            binding.Enabled = true;
            binding.Alt = true;
            binding.Ctrl = false;
            binding.Shift = false;
            binding.Win = false;
            binding.VirtualKey = NativeMethods.VK_OEM_3;
            binding.ScanCode = NativeMethods.SCAN_BACKTICK;
            binding.MatchScanCode = true;
            return binding;
        }

        public static HotkeyBinding CreateDefaultSecondary()
        {
            return CreatePreset(false, true, false, false, false, 0x51, 0x10, true); // Alt + Q
        }

        public static HotkeyBinding CreatePreset(
            bool enabled,
            bool alt,
            bool ctrl,
            bool shift,
            bool win,
            uint vk,
            uint scanCode,
            bool matchScanCode)
        {
            HotkeyBinding binding = new HotkeyBinding();
            binding.Enabled = enabled;
            binding.Alt = alt;
            binding.Ctrl = ctrl;
            binding.Shift = shift;
            binding.Win = win;
            binding.VirtualKey = vk;
            binding.ScanCode = scanCode != 0 ? scanCode : NativeMethods.MapVirtualKey(vk, 0);
            binding.MatchScanCode = matchScanCode;
            return binding;
        }

        public HotkeyBinding Clone()
        {
            HotkeyBinding copy = new HotkeyBinding();
            copy.Enabled = Enabled;
            copy.Alt = Alt;
            copy.Ctrl = Ctrl;
            copy.Shift = Shift;
            copy.Win = Win;
            copy.VirtualKey = VirtualKey;
            copy.ScanCode = ScanCode;
            copy.MatchScanCode = MatchScanCode;
            return copy;
        }

        public bool EqualsKeyCombo(HotkeyBinding other)
        {
            if (other == null)
            {
                return false;
            }
            return Alt == other.Alt &&
                   Ctrl == other.Ctrl &&
                   Shift == other.Shift &&
                   Win == other.Win &&
                   VirtualKey == other.VirtualKey &&
                   ScanCode == other.ScanCode;
        }

        public uint ToWin32Modifiers()
        {
            uint mods = 0;
            if (Alt) mods |= NativeMethods.MOD_ALT;
            if (Ctrl) mods |= NativeMethods.MOD_CONTROL;
            if (Shift) mods |= NativeMethods.MOD_SHIFT;
            if (Win) mods |= NativeMethods.MOD_WIN;
            return mods;
        }

        public string ToDisplayString()
        {
            if (VirtualKey == 0)
            {
                return "未设置";
            }
            StringBuilder sb = new StringBuilder();
            if (Ctrl) sb.Append("Ctrl + ");
            if (Alt) sb.Append("Alt + ");
            if (Shift) sb.Append("Shift + ");
            if (Win) sb.Append("Win + ");
            sb.Append(FormatVirtualKey(VirtualKey, ScanCode));
            return sb.ToString();
        }

        public static string FormatVirtualKey(uint vk, uint scanCode)
        {
            if (vk == NativeMethods.VK_OEM_3 || scanCode == NativeMethods.SCAN_BACKTICK)
            {
                return "`";
            }
            if (vk >= 0x30 && vk <= 0x39)
            {
                return ((char)vk).ToString();
            }
            if (vk >= 0x41 && vk <= 0x5A)
            {
                return ((char)vk).ToString();
            }
            if (vk >= 0x70 && vk <= 0x87)
            {
                return "F" + (vk - 0x6F).ToString();
            }
            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x14: return "CapsLock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
                default:
                    return string.Format("Key(0x{0:X2})", vk);
            }
        }
    }

    public sealed class AppConfig
    {
        public string ActiveBrowserId { get; set; }
        public string ActiveBrowserName { get; set; }
        public string ActiveBrowserExePath { get; set; }
        public string ActiveBrowserCommandTemplate { get; set; }
        public string ActiveBrowserProgId { get; set; }
        public string ActiveBrowserHttpProgId { get; set; }
        public bool AutoStart { get; set; }
        public bool HideInternetExplorer { get; set; }
        public bool ShowSwitchToast { get; set; }
        public bool HasShownSetupGuide { get; set; }
        public HotkeyBinding PrimaryHotkey { get; set; }
        public HotkeyBinding SecondaryHotkey { get; set; }
        public List<CustomBrowserEntry> CustomBrowsers { get; set; }

        public AppConfig()
        {
            ActiveBrowserId = string.Empty;
            ActiveBrowserName = string.Empty;
            ActiveBrowserExePath = string.Empty;
            ActiveBrowserCommandTemplate = string.Empty;
            ActiveBrowserProgId = string.Empty;
            ActiveBrowserHttpProgId = string.Empty;
            AutoStart = true; // Requirement #3: enabled by default
            HideInternetExplorer = true;
            ShowSwitchToast = true;
            HasShownSetupGuide = false;
            PrimaryHotkey = HotkeyBinding.CreateDefaultPrimary();
            SecondaryHotkey = HotkeyBinding.CreateDefaultSecondary();
            CustomBrowsers = new List<CustomBrowserEntry>();
        }

        public string GetPrimaryHotkeyDisplay()
        {
            if (PrimaryHotkey != null && PrimaryHotkey.Enabled && PrimaryHotkey.IsValid)
            {
                return PrimaryHotkey.ToDisplayString();
            }
            if (SecondaryHotkey != null && SecondaryHotkey.Enabled && SecondaryHotkey.IsValid)
            {
                return SecondaryHotkey.ToDisplayString();
            }
            return "Alt + `";
        }

        public string GetActiveHotkeysSummary()
        {
            List<string> parts = new List<string>();
            if (PrimaryHotkey != null && PrimaryHotkey.Enabled && PrimaryHotkey.IsValid)
            {
                parts.Add(PrimaryHotkey.ToDisplayString());
            }
            if (SecondaryHotkey != null && SecondaryHotkey.Enabled && SecondaryHotkey.IsValid)
            {
                string sec = SecondaryHotkey.ToDisplayString();
                if (parts.Count == 0 || !string.Equals(parts[0], sec, StringComparison.OrdinalIgnoreCase))
                {
                    parts.Add(sec);
                }
            }
            if (parts.Count == 0)
            {
                return "未启用";
            }
            return string.Join(" / ", parts.ToArray());
        }

        public static string DefaultConfigDirectory
        {
            get
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(localAppData, "BrowserWheel");
            }
        }

        public static string DefaultConfigPath
        {
            get { return Path.Combine(DefaultConfigDirectory, "config.json"); }
        }

        public static AppConfig Load(string customPath)
        {
            string path = string.IsNullOrEmpty(customPath) ? DefaultConfigPath : customPath;
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    AppConfig loaded = serializer.Deserialize<AppConfig>(json);
                    if (loaded != null)
                    {
                        if (loaded.CustomBrowsers == null)
                        {
                            loaded.CustomBrowsers = new List<CustomBrowserEntry>();
                        }
                        if (loaded.PrimaryHotkey == null || !loaded.PrimaryHotkey.IsValid)
                        {
                            loaded.PrimaryHotkey = HotkeyBinding.CreateDefaultPrimary();
                        }
                        if (loaded.SecondaryHotkey == null || !loaded.SecondaryHotkey.IsValid)
                        {
                            loaded.SecondaryHotkey = HotkeyBinding.CreateDefaultSecondary();
                        }
                        return loaded;
                    }
                }
            }
            catch
            {
            }
            return new AppConfig();
        }

        public void Save(string customPath)
        {
            string path = string.IsNullOrEmpty(customPath) ? DefaultConfigPath : customPath;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                string rawJson = serializer.Serialize(this);
                string tempPath = path + ".tmp";
                File.WriteAllText(tempPath, rawJson, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(tempPath, path);
            }
            catch
            {
            }
        }

        public void SetActiveBrowser(BrowserInfo browser)
        {
            if (browser == null)
            {
                return;
            }
            ActiveBrowserId = browser.Id ?? string.Empty;
            ActiveBrowserName = browser.Name ?? string.Empty;
            ActiveBrowserExePath = browser.ExecutablePath ?? string.Empty;
            ActiveBrowserCommandTemplate = browser.CommandTemplate ?? string.Empty;
            ActiveBrowserProgId = browser.ProgId ?? string.Empty;
            ActiveBrowserHttpProgId = !string.IsNullOrEmpty(browser.HttpProgId)
                ? browser.HttpProgId
                : (browser.ProgId ?? string.Empty);
        }
    }
}
