using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BrowserWheel
{
    public sealed class TrayAppContext : ApplicationContext
    {
        private readonly string _exePath;
        private readonly AppConfig _config;
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly RadialMenuForm _radialForm;
        private readonly SwitchToastForm _toastForm;
        private readonly KeyboardHookManager _hookManager;
        private readonly Icon _fallbackTrayIcon;

        private List<BrowserInfo> _browsers;
        private SetupGuideForm _guideForm;
        private HotkeySettingsForm _hotkeySettingsForm;
        private bool _disposed;

        public TrayAppContext(bool startMinimized)
        {
            _exePath = BrowserDetector.NormalizePath(Assembly.GetExecutingAssembly().Location);
            _config = AppConfig.Load(null);
            _browsers = new List<BrowserInfo>();
            _fallbackTrayIcon = AppIconFactory.CreateDefaultTrayIcon();

            // 1. Register BrowserWheel as a legitimate HKCU Windows Web Browser (zero admin required)
            BrowserSwitcher.EnsureBrowserRegistration(_exePath);

            // 2. Sync Windows auto-start registry key & desktop shortcut path if present
            AutoStartManager.SyncWithConfig(_config, _exePath);
            DesktopShortcutManager.SyncPathIfExists(_exePath);

            // 3. Create overlay windows (handles pre-created for <2ms open latency)
            _radialForm = new RadialMenuForm();
            _toastForm = new SwitchToastForm();

            // 4. Install IME-independent low-level global keyboard hook + RegisterHotKey fallback + IPC
            _hookManager = new KeyboardHookManager(_radialForm);
            _hookManager.UpdateBindings(_config.PrimaryHotkey, _config.SecondaryHotkey);
            _hookManager.HotkeyPressed += OnHotkeyPressed;
            _hookManager.HotkeyReleasedConfirm += OnHotkeyReleasedConfirm;
            _hookManager.HotkeyCancelled += OnHotkeyCancelled;
            _hookManager.ExternalShowMenuRequested += OnExternalShowMenuRequested;
            _hookManager.ExternalShowSettingsRequested += OnExternalShowSettingsRequested;

            _radialForm.HoverSelectionStateChanged += delegate(object s, bool hovering)
            {
                _hookManager.IsHoveringSelection = hovering;
            };
            _radialForm.StickyModeChanged += delegate(object s, bool sticky)
            {
                _hookManager.IsStickyModeSynced = sticky;
            };
            _radialForm.BrowserSelectedByClick += delegate(object s, BrowserInfo chosen)
            {
                _radialForm.HideMenu();
                _hookManager.ForceResetState();
                ApplyBrowserSelection(chosen, false);
            };
            _radialForm.BrowserDoubleClicked += delegate(object s, BrowserInfo chosen)
            {
                _radialForm.HideMenu();
                _hookManager.ForceResetState();
                ApplyBrowserSelection(chosen, true);
            };
            _radialForm.CancelledByRightClick += delegate
            {
                _radialForm.HideMenu();
                _hookManager.ForceResetState();
            };
            _radialForm.FailsafeReleased += delegate
            {
                BrowserInfo chosen = _radialForm.HideAndTakeSelection();
                _hookManager.ForceResetState();
                if (chosen != null)
                {
                    ApplyBrowserSelection(chosen);
                }
            };

            bool hookOk = _hookManager.Install();

            // Auto-recover keyboard hook after Windows sleep/hibernate or lock/unlock
            SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;
            SystemEvents.SessionSwitch += OnSystemSessionSwitch;

            // 5. Build System Tray Icon & Context Menu
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Opening += delegate { RebuildTrayMenu(); };

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _fallbackTrayIcon;
            _notifyIcon.ContextMenuStrip = _trayMenu;
            _notifyIcon.Visible = true;
            _notifyIcon.DoubleClick += delegate { ShowSetupGuide(); };
            _notifyIcon.BalloonTipClicked += delegate { BrowserSwitcher.OpenDefaultAppsSettingsForBrowserWheel(); };

            // 6. Scan installed browsers & initialize active browser
            RefreshBrowsers(true);
            RebuildTrayMenu();

            if (!hookOk)
            {
                _notifyIcon.ShowBalloonTip(
                    4000,
                    "BrowserWheel 快捷键初始化异常",
                    "全局键盘钩子与系统热键均初始化失败，请右键托盘打开「快捷键与按键诊断设置」。",
                    ToolTipIcon.Warning);
            }
            else if (!BrowserSwitcher.IsBrowserWheelSystemDefault() && !_config.HasShownSetupGuide && !startMinimized)
            {
                _config.HasShownSetupGuide = true;
                _config.Save(null);
                ShowSetupGuide();
            }
            else if (!startMinimized)
            {
                BrowserInfo active = FindActiveBrowser();
                string activeName = active != null ? active.Name : "未选择";
                _notifyIcon.ShowBalloonTip(
                    2600,
                    "BrowserWheel 已在后台运行",
                    string.Format("当前默认浏览器：{0}\n按 {1} 随时呼出环形切换菜单。", activeName, _config.GetActiveHotkeysSummary()),
                    ToolTipIcon.Info);
            }
        }

        public void OpenHotkeySettingsOnLoad()
        {
            ShowHotkeySettings();
        }

        private void OnSystemPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume && !_disposed)
            {
                RecoverHookAsync();
            }
        }

        private void OnSystemSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (!_disposed &&
                (e.Reason == SessionSwitchReason.SessionUnlock ||
                 e.Reason == SessionSwitchReason.SessionLogon ||
                 e.Reason == SessionSwitchReason.ConsoleConnect ||
                 e.Reason == SessionSwitchReason.RemoteConnect))
            {
                RecoverHookAsync();
            }
        }

        private void RecoverHookAsync()
        {
            try
            {
                if (_radialForm != null && !_radialForm.IsDisposed && _radialForm.IsHandleCreated)
                {
                    _radialForm.BeginInvoke(new Action(delegate
                    {
                        if (_disposed) return;
                        _radialForm.HideMenu();
                        _hookManager.Reinstall();
                    }));
                }
            }
            catch
            {
            }
        }

        private void OnHotkeyPressed(object sender, HotkeyTriggeredEventArgs e)
        {
            if (_radialForm.IsMenuOpen)
            {
                return;
            }
            if (_browsers.Count == 0)
            {
                RefreshBrowsers(false);
            }
            HotkeyBinding binding = e != null ? e.Binding : _config.PrimaryHotkey;
            _radialForm.ShowAtCursor(_browsers, _config.ActiveBrowserId, binding, false);
            _hookManager.IsMenuOpenSynced = _radialForm.IsMenuOpen;
            _hookManager.IsStickyModeSynced = _radialForm.IsStickyMode;
        }

        private void OnHotkeyReleasedConfirm(object sender, EventArgs e)
        {
            if (!_radialForm.IsMenuOpen)
            {
                _hookManager.ForceResetState();
                return;
            }

            // Quick tap without leaving center enters sticky clickable mode instead of vanishing invisibly
            if (_radialForm.TryEnterStickyModeIfQuickTap())
            {
                _hookManager.IsMenuOpenSynced = true;
                _hookManager.IsStickyModeSynced = true;
                return;
            }

            BrowserInfo selected = _radialForm.HideAndTakeSelection();
            _hookManager.ForceResetState();
            if (selected != null)
            {
                ApplyBrowserSelection(selected);
            }
        }

        private void OnHotkeyCancelled(object sender, EventArgs e)
        {
            _radialForm.HideMenu();
            _hookManager.ForceResetState();
        }

        private void OnExternalShowMenuRequested(object sender, EventArgs e)
        {
            ShowRadialMenuSticky();
        }

        private void OnExternalShowSettingsRequested(object sender, EventArgs e)
        {
            ShowHotkeySettings();
        }

        private void ShowRadialMenuSticky()
        {
            if (_radialForm.IsMenuOpen)
            {
                _radialForm.HideMenu();
                _hookManager.ForceResetState();
                return;
            }
            if (_browsers.Count == 0)
            {
                RefreshBrowsers(false);
            }
            _radialForm.ShowAtCursor(_browsers, _config.ActiveBrowserId, null, true);
            _hookManager.IsMenuOpenSynced = _radialForm.IsMenuOpen;
            _hookManager.IsStickyModeSynced = _radialForm.IsStickyMode;
        }

        private void ApplyBrowserSelection(BrowserInfo selected)
        {
            ApplyBrowserSelection(selected, false);
        }

        private void ApplyBrowserSelection(BrowserInfo selected, bool launchBrowser)
        {
            if (selected == null)
            {
                return;
            }

            _config.SetActiveBrowser(selected);
            _config.Save(null);
            UpdateTrayVisuals();

            bool launched = false;
            if (launchBrowser)
            {
                launched = BrowserSwitcher.LaunchBrowser(selected);
            }

            TakeoverStatus status = BrowserSwitcher.GetTakeoverStatus();
            if (_config.ShowSwitchToast)
            {
                _toastForm.ShowSwitchNotice(selected, status, launched);
            }
        }

        private void RefreshBrowsers(bool initDefaultIfMissing)
        {
            List<BrowserInfo> oldList = _browsers;
            _browsers = BrowserDetector.DetectInstalledBrowsers(_config);

            // Dispose previous bitmaps/icons cleanly after replacing reference
            if (oldList != null)
            {
                // Temporarily reset tray icon before disposing old tray icons
                _notifyIcon.Icon = _fallbackTrayIcon;
                for (int i = 0; i < oldList.Count; i++)
                {
                    oldList[i].Dispose();
                }
            }

            BrowserInfo active = FindActiveBrowser();
            if (active == null && initDefaultIfMissing && _browsers.Count > 0)
            {
                BrowserInfo matched = BrowserSwitcher.MatchSystemDefaultBrowser(_browsers);
                if (matched != null)
                {
                    _config.SetActiveBrowser(matched);
                    _config.Save(null);
                }
            }

            UpdateTrayVisuals();
        }

        private BrowserInfo FindActiveBrowser()
        {
            if (_browsers == null || string.IsNullOrEmpty(_config.ActiveBrowserId))
            {
                return null;
            }
            for (int i = 0; i < _browsers.Count; i++)
            {
                if (string.Equals(_browsers[i].Id, _config.ActiveBrowserId, StringComparison.OrdinalIgnoreCase))
                {
                    return _browsers[i];
                }
            }
            return null;
        }

        private void UpdateTrayVisuals()
        {
            BrowserInfo active = FindActiveBrowser();
            if (active != null && active.TrayIcon != null)
            {
                _notifyIcon.Icon = active.TrayIcon;
            }
            else
            {
                _notifyIcon.Icon = _fallbackTrayIcon;
            }

            string hotkeyDisplay = _config.GetPrimaryHotkeyDisplay();
            string tip = active != null
                ? string.Format("BrowserWheel · 当前默认: {0}\n按 {1} 切换", active.ShortName, hotkeyDisplay)
                : string.Format("BrowserWheel · 按 {0} 切换默认浏览器", hotkeyDisplay);
            // Windows NotifyIcon.Text limit is 63 characters
            if (tip.Length > 63)
            {
                tip = tip.Substring(0, 63);
            }
            _notifyIcon.Text = tip;
        }

        private void RebuildTrayMenu()
        {
            _trayMenu.Items.Clear();

            TakeoverStatus status = BrowserSwitcher.GetTakeoverStatus();
            BrowserInfo active = FindActiveBrowser();

            ToolStripMenuItem headerItem = new ToolStripMenuItem(
                active != null
                    ? ("当前默认浏览器：" + active.Name)
                    : "当前默认浏览器：未选择");
            headerItem.Enabled = false;
            headerItem.Font = new Font(_trayMenu.Font, FontStyle.Bold);
            _trayMenu.Items.Add(headerItem);

            string statusText;
            if (status.IsFullyTakenOver)
            {
                statusText = "系统接管状态：HTTP & HTTPS 均已生效（点击查看向导）";
            }
            else if (status.IsPartiallyTakenOver)
            {
                string missing = !status.HttpTakenOver ? "HTTP" : "HTTPS";
                statusText = "⚠ " + missing + " 链接尚未接管（点击一键补全）";
            }
            else
            {
                statusText = "⚠ 尚未接管 Windows 默认浏览器（点击一键设置）";
            }
            ToolStripMenuItem statusItem = new ToolStripMenuItem(statusText);
            statusItem.ForeColor = status.IsFullyTakenOver ? Color.FromArgb(16, 130, 88) : Color.FromArgb(196, 110, 0);
            statusItem.Click += delegate { ShowSetupGuide(); };
            _trayMenu.Items.Add(statusItem);

            ToolStripMenuItem openWheelNow = new ToolStripMenuItem(
                string.Format("立即呼出环形切换菜单 ({0})", _config.GetActiveHotkeysSummary()));
            openWheelNow.Click += delegate { ShowRadialMenuSticky(); };
            _trayMenu.Items.Add(openWheelNow);

            _trayMenu.Items.Add(new ToolStripSeparator());

            // Browser quick-switch list
            if (_browsers.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("未检测到已安装浏览器");
                empty.Enabled = false;
                _trayMenu.Items.Add(empty);
            }
            else
            {
                for (int i = 0; i < _browsers.Count; i++)
                {
                    BrowserInfo browser = _browsers[i];
                    bool isCurrent = string.Equals(browser.Id, _config.ActiveBrowserId, StringComparison.OrdinalIgnoreCase);
                    ToolStripMenuItem item = new ToolStripMenuItem(browser.Name);
                    item.Checked = isCurrent;
                    if (browser.IconBitmap != null)
                    {
                        item.Image = browser.IconBitmap;
                        item.ImageScaling = ToolStripItemImageScaling.SizeToFit;
                    }
                    BrowserInfo captured = browser;
                    item.Click += delegate { ApplyBrowserSelection(captured); };
                    _trayMenu.Items.Add(item);
                }
            }

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem refreshItem = new ToolStripMenuItem("重新扫描已安装浏览器");
            refreshItem.Click += delegate { RefreshBrowsers(true); };
            _trayMenu.Items.Add(refreshItem);

            ToolStripMenuItem addCustomItem = new ToolStripMenuItem("添加自定义/便携浏览器...");
            addCustomItem.Click += delegate { AddCustomBrowser(); };
            _trayMenu.Items.Add(addCustomItem);

            if (_config.CustomBrowsers.Count > 0)
            {
                ToolStripMenuItem clearCustom = new ToolStripMenuItem("清空自定义浏览器列表");
                clearCustom.Click += delegate
                {
                    _config.CustomBrowsers.Clear();
                    _config.Save(null);
                    RefreshBrowsers(true);
                };
                _trayMenu.Items.Add(clearCustom);
            }

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem hotkeySettingsItem = new ToolStripMenuItem(
                string.Format("快捷键与按键诊断设置 ({0})...", _config.GetActiveHotkeysSummary()));
            hotkeySettingsItem.Click += delegate { ShowHotkeySettings(); };
            _trayMenu.Items.Add(hotkeySettingsItem);

            ToolStripMenuItem resetHookItem = new ToolStripMenuItem("重置/修复全局快捷键钩子");
            resetHookItem.Click += delegate
            {
                bool ok = _hookManager.Reinstall();
                _notifyIcon.ShowBalloonTip(
                    2200,
                    ok ? "BrowserWheel 快捷键已重置" : "BrowserWheel 快捷键重置异常",
                    ok
                        ? string.Format("已重新挂载底层钩子与系统热键：{0}", _config.GetActiveHotkeysSummary())
                        : "底层键盘钩子安装失败，请打开「快捷键与按键诊断设置」查看状态。",
                    ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
            };
            _trayMenu.Items.Add(resetHookItem);

            ToolStripMenuItem desktopShortcutItem = new ToolStripMenuItem("在桌面创建快捷方式 (BrowserWheel.lnk)");
            desktopShortcutItem.Checked = DesktopShortcutManager.Exists();
            desktopShortcutItem.Click += delegate
            {
                if (DesktopShortcutManager.Exists())
                {
                    DesktopShortcutManager.Remove();
                    _notifyIcon.ShowBalloonTip(2000, "BrowserWheel", "已移除桌面快捷方式。", ToolTipIcon.Info);
                }
                else
                {
                    bool created = DesktopShortcutManager.CreateOrUpdate(_exePath);
                    _notifyIcon.ShowBalloonTip(
                        2400,
                        "BrowserWheel",
                        created ? "已创建桌面快捷方式，双击桌面图标可直接呼出环形菜单。" : "创建桌面快捷方式失败。",
                        created ? ToolTipIcon.Info : ToolTipIcon.Warning);
                }
            };
            _trayMenu.Items.Add(desktopShortcutItem);

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem autoStartItem = new ToolStripMenuItem("开机自动启动");
            autoStartItem.Checked = _config.AutoStart;
            autoStartItem.Click += delegate
            {
                _config.AutoStart = !_config.AutoStart;
                AutoStartManager.SetEnabled(_config.AutoStart, _exePath);
                _config.Save(null);
            };
            _trayMenu.Items.Add(autoStartItem);

            ToolStripMenuItem toastItem = new ToolStripMenuItem("切换后显示底部提示浮窗");
            toastItem.Checked = _config.ShowSwitchToast;
            toastItem.Click += delegate
            {
                _config.ShowSwitchToast = !_config.ShowSwitchToast;
                _config.Save(null);
            };
            _trayMenu.Items.Add(toastItem);

            ToolStripMenuItem hideIeItem = new ToolStripMenuItem("隐藏旧版 Internet Explorer");
            hideIeItem.Checked = _config.HideInternetExplorer;
            hideIeItem.Click += delegate
            {
                _config.HideInternetExplorer = !_config.HideInternetExplorer;
                _config.Save(null);
                RefreshBrowsers(true);
            };
            _trayMenu.Items.Add(hideIeItem);

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem openDefaultSettings = new ToolStripMenuItem("打开 Windows 默认应用设置");
            openDefaultSettings.Click += delegate { BrowserSwitcher.OpenDefaultAppsSettingsForBrowserWheel(); };
            _trayMenu.Items.Add(openDefaultSettings);

            ToolStripMenuItem cleanupItem = new ToolStripMenuItem("卸载清理注册项并退出...");
            cleanupItem.Click += delegate { UninstallAndExit(); };
            _trayMenu.Items.Add(cleanupItem);

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出 BrowserWheel");
            exitItem.Click += delegate { ExitThread(); };
            _trayMenu.Items.Add(exitItem);
        }

        private void ShowSetupGuide()
        {
            if (_guideForm != null && !_guideForm.IsDisposed)
            {
                _guideForm.Activate();
                return;
            }
            _guideForm = new SetupGuideForm(
                delegate { return _browsers; },
                delegate { return _config.GetActiveHotkeysSummary(); },
                delegate { ShowHotkeySettings(); });
            _guideForm.FormClosed += delegate { _guideForm = null; };
            _guideForm.Show();
        }

        private void ShowHotkeySettings()
        {
            if (_hotkeySettingsForm != null && !_hotkeySettingsForm.IsDisposed)
            {
                _hotkeySettingsForm.Activate();
                return;
            }
            _hotkeySettingsForm = new HotkeySettingsForm(
                _config,
                _hookManager,
                _exePath,
                delegate
                {
                    _hookManager.UpdateBindings(_config.PrimaryHotkey, _config.SecondaryHotkey);
                    UpdateTrayVisuals();
                },
                delegate { ShowRadialMenuSticky(); });
            _hotkeySettingsForm.FormClosed += delegate { _hotkeySettingsForm = null; };
            _hotkeySettingsForm.Show();
        }

        private void AddCustomBrowser()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择浏览器可执行文件 (.exe)";
                ofd.Filter = "应用程序 (*.exe)|*.exe";
                ofd.CheckFileExists = true;
                if (ofd.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(ofd.FileName))
                {
                    string exe = BrowserDetector.NormalizePath(ofd.FileName);
                    string name = Path.GetFileNameWithoutExtension(exe);
                    try
                    {
                        System.Diagnostics.FileVersionInfo fvi = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
                        if (!string.IsNullOrEmpty(fvi.ProductName))
                        {
                            name = fvi.ProductName.Trim();
                        }
                    }
                    catch { }

                    bool exists = false;
                    for (int i = 0; i < _config.CustomBrowsers.Count; i++)
                    {
                        if (string.Equals(
                            BrowserDetector.NormalizePath(_config.CustomBrowsers[i].ExecutablePath),
                            exe,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        CustomBrowserEntry entry = new CustomBrowserEntry();
                        entry.Name = name;
                        entry.ExecutablePath = exe;
                        _config.CustomBrowsers.Add(entry);
                        _config.Save(null);
                        RefreshBrowsers(false);
                    }
                }
            }
        }

        private void UninstallAndExit()
        {
            DialogResult res = MessageBox.Show(
                "将移除 BrowserWheel 的开机自启项与默认浏览器注册项，并打开 Windows 默认应用设置以便您重新指定其他浏览器。是否继续？",
                "卸载清理 BrowserWheel",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes)
            {
                return;
            }

            AutoStartManager.SetEnabled(false, _exePath);
            DesktopShortcutManager.Remove();
            BrowserSwitcher.UnregisterBrowserHandler();
            BrowserSwitcher.OpenDefaultAppsSettingsRoot();
            ExitThread();
        }

        protected override void ExitThreadCore()
        {
            Cleanup();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Cleanup();
            }
            base.Dispose(disposing);
        }

        private void Cleanup()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
            SystemEvents.SessionSwitch -= OnSystemSessionSwitch;

            if (_hotkeySettingsForm != null && !_hotkeySettingsForm.IsDisposed)
            {
                _hotkeySettingsForm.Close();
                _hotkeySettingsForm.Dispose();
            }
            if (_hookManager != null)
            {
                _hookManager.Dispose();
            }
            if (_guideForm != null && !_guideForm.IsDisposed)
            {
                _guideForm.Close();
                _guideForm.Dispose();
            }
            if (_radialForm != null && !_radialForm.IsDisposed)
            {
                _radialForm.HideMenu();
                _radialForm.Dispose();
            }
            if (_toastForm != null && !_toastForm.IsDisposed)
            {
                _toastForm.Dispose();
            }
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            if (_trayMenu != null)
            {
                _trayMenu.Dispose();
            }
            if (_browsers != null)
            {
                for (int i = 0; i < _browsers.Count; i++)
                {
                    _browsers[i].Dispose();
                }
                _browsers.Clear();
            }
            if (_fallbackTrayIcon != null)
            {
                _fallbackTrayIcon.Dispose();
            }
        }
    }
}
