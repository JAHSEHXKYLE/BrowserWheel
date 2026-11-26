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
            CustomBrowsers = new List<CustomBrowserEntry>();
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
