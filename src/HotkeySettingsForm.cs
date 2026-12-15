using System;
using System.Drawing;
using System.Windows.Forms;

namespace BrowserWheel
{
    public sealed class HotkeySettingsForm : Form
    {
        private readonly AppConfig _config;
        private readonly KeyboardHookManager _hookManager;
        private readonly string _exePath;
        private readonly Action _onSettingsApplied;
        private readonly Action _onTestMenuRequested;

        private HotkeyBinding _draftPrimary;
        private HotkeyBinding _draftSecondary;
        private int _recordingTarget; // 0 = none, 1 = primary, 2 = secondary

        private readonly Label _hookStatusLabel;
        private readonly Label _fallbackStatusLabel;
        private readonly Label _liveKeyLabel;

        private readonly TextBox _primaryBox;
        private readonly Button _primaryRecordBtn;

        private readonly CheckBox _secondaryEnableCheck;
        private readonly TextBox _secondaryBox;
        private readonly Button _secondaryRecordBtn;

        private readonly CheckBox _desktopShortcutCheck;
        private readonly Label _desktopShortcutHint;

        public HotkeySettingsForm(
            AppConfig config,
            KeyboardHookManager hookManager,
            string exePath,
            Action onSettingsApplied,
            Action onTestMenuRequested)
        {
            _config = config;
            _hookManager = hookManager;
            _exePath = exePath;
            _onSettingsApplied = onSettingsApplied;
            _onTestMenuRequested = onTestMenuRequested;

            _draftPrimary = (_config.PrimaryHotkey != null && _config.PrimaryHotkey.IsValid)
                ? _config.PrimaryHotkey.Clone()
                : HotkeyBinding.CreateDefaultPrimary();
            _draftPrimary.Enabled = true;

            _draftSecondary = (_config.SecondaryHotkey != null && _config.SecondaryHotkey.IsValid)
                ? _config.SecondaryHotkey.Clone()
                : HotkeyBinding.CreateDefaultSecondary();

            Text = "BrowserWheel - 快捷键与桌面快捷方式设置";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(560, 520);
            BackColor = Color.FromArgb(20, 24, 34);
            ForeColor = Color.FromArgb(240, 244, 250);
            Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular);
            Icon = AppIconFactory.CreateDefaultTrayIcon();

            Label titleLabel = new Label();
            titleLabel.Text = "全局快捷键设置与按键诊断";
            titleLabel.Font = new Font("Microsoft YaHei UI", 14.0f, FontStyle.Bold);
            titleLabel.ForeColor = Color.White;
            titleLabel.Location = new Point(24, 18);
            titleLabel.AutoSize = true;
            Controls.Add(titleLabel);

            Label subLabel = new Label();
            subLabel.Text = "支持长按呼出松开切换，或短按一次固定呼出点击切换；支持高权限窗口系统热键兜底";
            subLabel.Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular);
            subLabel.ForeColor = Color.FromArgb(164, 178, 200);
            subLabel.Location = new Point(24, 48);
            subLabel.Size = new Size(512, 20);
            Controls.Add(subLabel);

            // 1. Live Diagnostics Card
            Panel diagCard = new Panel();
            diagCard.Location = new Point(24, 76);
            diagCard.Size = new Size(512, 86);
            diagCard.BackColor = Color.FromArgb(30, 36, 50);
            Controls.Add(diagCard);

            _hookStatusLabel = new Label();
            _hookStatusLabel.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold);
            _hookStatusLabel.Location = new Point(14, 10);
            _hookStatusLabel.Size = new Size(484, 20);
            diagCard.Controls.Add(_hookStatusLabel);

            _fallbackStatusLabel = new Label();
            _fallbackStatusLabel.Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular);
            _fallbackStatusLabel.Location = new Point(14, 34);
            _fallbackStatusLabel.Size = new Size(484, 20);
            diagCard.Controls.Add(_fallbackStatusLabel);

            _liveKeyLabel = new Label();
            _liveKeyLabel.Text = "实时按键监测：现在按下键盘任意键（如 Alt + `）可验证当前设备按键信号";
            _liveKeyLabel.Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular);
            _liveKeyLabel.ForeColor = Color.FromArgb(148, 197, 255);
            _liveKeyLabel.Location = new Point(14, 58);
            _liveKeyLabel.Size = new Size(484, 20);
            diagCard.Controls.Add(_liveKeyLabel);

            // 2. Primary Hotkey Card
            Panel primaryCard = new Panel();
            primaryCard.Location = new Point(24, 174);
            primaryCard.Size = new Size(512, 76);
            primaryCard.BackColor = Color.FromArgb(26, 31, 44);
            Controls.Add(primaryCard);

            Label primaryTitle = new Label();
            primaryTitle.Text = "主全局呼出快捷键（跨中/英文输入法，物理扫描码匹配）";
            primaryTitle.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold);
            primaryTitle.ForeColor = Color.FromArgb(226, 232, 240);
            primaryTitle.Location = new Point(14, 10);
            primaryTitle.AutoSize = true;
            primaryCard.Controls.Add(primaryTitle);

            _primaryBox = CreateHotkeyTextBox(14, 36, 236);
            primaryCard.Controls.Add(_primaryBox);

            _primaryRecordBtn = CreateSmallButton("录制快捷键", 262, 35, 114, Color.FromArgb(37, 132, 248));
            _primaryRecordBtn.Click += delegate { ToggleRecording(1); };
            primaryCard.Controls.Add(_primaryRecordBtn);

            Button resetPrimaryBtn = CreateSmallButton("恢复 Alt + `", 386, 35, 112, Color.FromArgb(51, 61, 82));
            resetPrimaryBtn.Click += delegate
            {
                StopRecording();
                _draftPrimary = HotkeyBinding.CreateDefaultPrimary();
                RefreshControls();
            };
            primaryCard.Controls.Add(resetPrimaryBtn);

            // 3. Secondary Hotkey Card
            Panel secondaryCard = new Panel();
            secondaryCard.Location = new Point(24, 262);
            secondaryCard.Size = new Size(512, 110);
            secondaryCard.BackColor = Color.FromArgb(26, 31, 44);
            Controls.Add(secondaryCard);

            _secondaryEnableCheck = new CheckBox();
            _secondaryEnableCheck.Text = "启用备用桌面全局快捷键（可配合或替代 Alt + ` 使用）";
            _secondaryEnableCheck.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold);
            _secondaryEnableCheck.ForeColor = Color.FromArgb(226, 232, 240);
            _secondaryEnableCheck.Location = new Point(14, 10);
            _secondaryEnableCheck.AutoSize = true;
            _secondaryEnableCheck.Checked = _draftSecondary.Enabled;
            _secondaryEnableCheck.CheckedChanged += delegate
            {
                _draftSecondary.Enabled = _secondaryEnableCheck.Checked;
                RefreshControls();
            };
            secondaryCard.Controls.Add(_secondaryEnableCheck);

            _secondaryBox = CreateHotkeyTextBox(14, 38, 236);
            secondaryCard.Controls.Add(_secondaryBox);

            _secondaryRecordBtn = CreateSmallButton("录制快捷键", 262, 37, 114, Color.FromArgb(37, 132, 248));
            _secondaryRecordBtn.Click += delegate { ToggleRecording(2); };
            secondaryCard.Controls.Add(_secondaryRecordBtn);

            Label presetLabel = new Label();
            presetLabel.Text = "推荐预设：";
            presetLabel.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            presetLabel.ForeColor = Color.FromArgb(148, 163, 184);
            presetLabel.Location = new Point(14, 76);
            presetLabel.AutoSize = true;
            secondaryCard.Controls.Add(presetLabel);

            Button presetAltQ = CreateSmallButton("Alt + Q", 84, 72, 86, Color.FromArgb(46, 56, 76));
            presetAltQ.Click += delegate
            {
                StopRecording();
                _draftSecondary = HotkeyBinding.CreatePreset(true, true, false, false, false, 0x51, 0x10, true);
                _secondaryEnableCheck.Checked = true;
                RefreshControls();
            };
            secondaryCard.Controls.Add(presetAltQ);

            Button presetCtrlAltW = CreateSmallButton("Ctrl + Alt + W", 178, 72, 118, Color.FromArgb(46, 56, 76));
            presetCtrlAltW.Click += delegate
            {
                StopRecording();
                _draftSecondary = HotkeyBinding.CreatePreset(true, true, true, false, false, 0x57, 0x11, true);
                _secondaryEnableCheck.Checked = true;
                RefreshControls();
            };
            secondaryCard.Controls.Add(presetCtrlAltW);

            Button presetAltShiftTick = CreateSmallButton("Alt + Shift + `", 304, 72, 118, Color.FromArgb(46, 56, 76));
            presetAltShiftTick.Click += delegate
            {
                StopRecording();
                _draftSecondary = HotkeyBinding.CreatePreset(true, true, false, true, false, NativeMethods.VK_OEM_3, NativeMethods.SCAN_BACKTICK, true);
                _secondaryEnableCheck.Checked = true;
                RefreshControls();
            };
            secondaryCard.Controls.Add(presetAltShiftTick);

            // 4. Desktop Shortcut Card
            Panel desktopCard = new Panel();
            desktopCard.Location = new Point(24, 384);
            desktopCard.Size = new Size(512, 68);
            desktopCard.BackColor = Color.FromArgb(26, 31, 44);
            Controls.Add(desktopCard);

            _desktopShortcutCheck = new CheckBox();
            _desktopShortcutCheck.Text = "在 Windows 桌面保留快捷方式图标 (BrowserWheel.lnk)";
            _desktopShortcutCheck.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold);
            _desktopShortcutCheck.ForeColor = Color.FromArgb(226, 232, 240);
            _desktopShortcutCheck.Location = new Point(14, 12);
            _desktopShortcutCheck.AutoSize = true;
            _desktopShortcutCheck.Checked = DesktopShortcutManager.Exists();
            desktopCard.Controls.Add(_desktopShortcutCheck);

            _desktopShortcutHint = new Label();
            _desktopShortcutHint.Text = "双击桌面图标时：若程序未运行则启动，若已在托盘运行则直接在鼠标处呼出环形菜单。";
            _desktopShortcutHint.Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular);
            _desktopShortcutHint.ForeColor = Color.FromArgb(148, 163, 184);
            _desktopShortcutHint.Location = new Point(32, 38);
            _desktopShortcutHint.Size = new Size(466, 20);
            desktopCard.Controls.Add(_desktopShortcutHint);

            // 5. Footer Buttons
            Button testBtn = CreateSmallButton("测试呼出菜单", 24, 468, 114, Color.FromArgb(30, 140, 100));
            testBtn.Height = 36;
            testBtn.Click += delegate
            {
                StopRecording();
                if (_onTestMenuRequested != null)
                {
                    _onTestMenuRequested();
                }
            };
            Controls.Add(testBtn);

            Button resetHookBtn = CreateSmallButton("重置键盘钩子", 148, 468, 114, Color.FromArgb(51, 61, 82));
            resetHookBtn.Height = 36;
            resetHookBtn.Click += delegate
            {
                StopRecording();
                if (_hookManager != null)
                {
                    _hookManager.Reinstall();
                }
                RefreshDiagnostics();
            };
            Controls.Add(resetHookBtn);

            Button saveBtn = CreateSmallButton("保存并生效", 316, 468, 112, Color.FromArgb(37, 132, 248));
            saveBtn.Height = 36;
            saveBtn.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold);
            saveBtn.Click += delegate { SaveAndClose(); };
            Controls.Add(saveBtn);

            Button cancelBtn = CreateSmallButton("取消", 438, 468, 98, Color.FromArgb(46, 54, 70));
            cancelBtn.Height = 36;
            cancelBtn.Click += delegate { Close(); };
            Controls.Add(cancelBtn);

            if (_hookManager != null)
            {
                _hookManager.RawKeyObserved += OnRawKeyObserved;
                _hookManager.ObserveRawKeys = true;
            }

            RefreshControls();
            RefreshDiagnostics();
        }

        private TextBox CreateHotkeyTextBox(int x, int y, int width)
        {
            TextBox tb = new TextBox();
            tb.Location = new Point(x, y);
            tb.Size = new Size(width, 28);
            tb.ReadOnly = true;
            tb.TextAlign = HorizontalAlignment.Center;
            tb.BackColor = Color.FromArgb(16, 20, 30);
            tb.ForeColor = Color.White;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold);
            return tb;
        }

        private Button CreateSmallButton(string text, int x, int y, int width, Color backColor)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Location = new Point(x, y);
            btn.Size = new Size(width, 28);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = backColor;
            btn.ForeColor = Color.White;
            btn.Cursor = Cursors.Hand;
            btn.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular);
            return btn;
        }

        private void ToggleRecording(int target)
        {
            if (_recordingTarget == target)
            {
                StopRecording();
                return;
            }

            _recordingTarget = target;
            if (target == 2 && !_secondaryEnableCheck.Checked)
            {
                _secondaryEnableCheck.Checked = true;
            }
            if (_hookManager != null)
            {
                _hookManager.SetRecordingMode(true);
            }
            RefreshControls();
        }

        private void StopRecording()
        {
            if (_recordingTarget == 0)
            {
                return;
            }
            _recordingTarget = 0;
            if (_hookManager != null)
            {
                _hookManager.SetRecordingMode(false);
            }
            RefreshControls();
            RefreshDiagnostics();
        }

        private void OnRawKeyObserved(object sender, RawKeyEventArgs e)
        {
            if (IsDisposed || !e.IsKeyDown)
            {
                return;
            }

            string keyName = HotkeyBinding.FormatVirtualKey(e.VirtualKey, e.ScanCode);
            string mods = string.Empty;
            if (e.Ctrl) mods += "Ctrl + ";
            if (e.Alt) mods += "Alt + ";
            if (e.Shift) mods += "Shift + ";
            if (e.Win) mods += "Win + ";
            string display = KeyboardHookManager.IsModifierVirtualKey(e.VirtualKey)
                ? (mods.Length > 3 ? mods.Substring(0, mods.Length - 3) : keyName)
                : (mods + keyName);

            _liveKeyLabel.Text = string.Format(
                "实时按键监测：收到 {0}  (VK=0x{1:X2}, Scan=0x{2:X2}{3})",
                display,
                e.VirtualKey,
                e.ScanCode,
                e.IsInjected ? ", 软件注入" : string.Empty);

            RefreshDiagnostics();

            if (_recordingTarget == 0)
            {
                return;
            }

            if (e.VirtualKey == NativeMethods.VK_ESCAPE && !e.Alt && !e.Ctrl && !e.Shift && !e.Win)
            {
                StopRecording();
                return;
            }

            if (KeyboardHookManager.IsModifierVirtualKey(e.VirtualKey))
            {
                return;
            }

            bool isExtended = (e.Flags & NativeMethods.LLKHF_EXTENDED) != 0;
            HotkeyBinding captured = new HotkeyBinding();
            captured.Enabled = true;
            captured.Alt = e.Alt;
            captured.Ctrl = e.Ctrl;
            captured.Shift = e.Shift;
            captured.Win = e.Win;
            captured.VirtualKey = e.VirtualKey;
            captured.ScanCode = e.ScanCode;
            captured.MatchScanCode = !isExtended && e.ScanCode != 0;

            if (_recordingTarget == 1)
            {
                _draftPrimary = captured;
            }
            else if (_recordingTarget == 2)
            {
                _draftSecondary = captured;
                _secondaryEnableCheck.Checked = true;
            }

            if (e.Alt)
            {
                NativeMethods.SendAltMaskKey();
            }

            StopRecording();
        }

        private void RefreshControls()
        {
            _primaryBox.Text = (_recordingTarget == 1)
                ? "请按下组合键 (Esc 取消)..."
                : _draftPrimary.ToDisplayString();
            _primaryBox.BackColor = (_recordingTarget == 1)
                ? Color.FromArgb(24, 56, 108)
                : Color.FromArgb(16, 20, 30);
            _primaryRecordBtn.Text = (_recordingTarget == 1) ? "取消录制" : "录制快捷键";

            _secondaryBox.Enabled = _draftSecondary.Enabled;
            _secondaryBox.Text = (_recordingTarget == 2)
                ? "请按下组合键 (Esc 取消)..."
                : (_draftSecondary.Enabled ? _draftSecondary.ToDisplayString() : "未启用");
            _secondaryBox.BackColor = (_recordingTarget == 2)
                ? Color.FromArgb(24, 56, 108)
                : Color.FromArgb(16, 20, 30);
            _secondaryRecordBtn.Text = (_recordingTarget == 2) ? "取消录制" : "录制快捷键";
        }

        private void RefreshDiagnostics()
        {
            if (_hookManager == null)
            {
                return;
            }

            if (_hookManager.IsHookInstalled)
            {
                _hookStatusLabel.Text = string.Format(
                    "● 底层键盘钩子 (WH_KEYBOARD_LL)：运行正常（累计接收 {0} 次按键事件）",
                    _hookManager.HookEventCount);
                _hookStatusLabel.ForeColor = Color.FromArgb(52, 211, 153);
            }
            else
            {
                _hookStatusLabel.Text = "● 底层键盘钩子 (WH_KEYBOARD_LL)：未安装，请点击下方「重置键盘钩子」";
                _hookStatusLabel.ForeColor = Color.FromArgb(248, 113, 113);
            }

            string fbPrimary = _hookManager.PrimaryFallbackRegistered
                ? "主热键兜底 ✓ 已注册"
                : (_hookManager.PrimaryFallbackError == NativeMethods.ERROR_HOTKEY_ALREADY_REGISTERED
                    ? "主热键被其他软件占用（已由底层钩子接管）"
                    : "主热键兜底未注册");

            string fbSecondary = string.Empty;
            if (_config.SecondaryHotkey != null && _config.SecondaryHotkey.Enabled)
            {
                fbSecondary = _hookManager.SecondaryFallbackRegistered
                    ? "  |  备用热键兜底 ✓ 已注册"
                    : "  |  备用热键由底层钩子接管";
            }

            _fallbackStatusLabel.Text = "高权限窗口系统热键兜底 (RegisterHotKey)：" + fbPrimary + fbSecondary;
            _fallbackStatusLabel.ForeColor = _hookManager.PrimaryFallbackRegistered
                ? Color.FromArgb(186, 230, 253)
                : Color.FromArgb(251, 191, 36);
        }

        private void SaveAndClose()
        {
            StopRecording();

            _draftPrimary.Enabled = true;
            _config.PrimaryHotkey = _draftPrimary.Clone();
            _draftSecondary.Enabled = _secondaryEnableCheck.Checked;
            _config.SecondaryHotkey = _draftSecondary.Clone();
            _config.Save(null);

            if (_desktopShortcutCheck.Checked)
            {
                DesktopShortcutManager.CreateOrUpdate(_exePath);
            }
            else
            {
                DesktopShortcutManager.Remove();
            }

            if (_onSettingsApplied != null)
            {
                _onSettingsApplied();
            }

            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopRecording();
            if (_hookManager != null)
            {
                _hookManager.ObserveRawKeys = false;
                _hookManager.RawKeyObserved -= OnRawKeyObserved;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Icon != null)
            {
                Icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
