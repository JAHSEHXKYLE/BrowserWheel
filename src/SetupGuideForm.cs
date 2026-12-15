using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace BrowserWheel
{
    public sealed class SetupGuideForm : Form
    {
        private readonly Label _statusBadge;
        private readonly Label _protocolRow;
        private readonly Label _statusDesc;
        private readonly Label _browsersLabel;
        private readonly Label _subLabel;
        private readonly Label _howBody;
        private readonly Button _openSettingsBtn;
        private readonly Timer _pollTimer;
        private readonly Func<List<BrowserInfo>> _getBrowsers;
        private readonly Func<string> _getHotkeySummary;
        private readonly Action _onOpenHotkeySettings;

        public SetupGuideForm(
            Func<List<BrowserInfo>> getBrowsers,
            Func<string> getHotkeySummary,
            Action onOpenHotkeySettings)
        {
            _getBrowsers = getBrowsers;
            _getHotkeySummary = getHotkeySummary;
            _onOpenHotkeySettings = onOpenHotkeySettings;

            Text = "BrowserWheel - 全局默认浏览器环形切换";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(540, 444);
            BackColor = Color.FromArgb(20, 24, 34);
            ForeColor = Color.FromArgb(240, 244, 250);
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            Icon = AppIconFactory.CreateDefaultTrayIcon();

            Label titleLabel = new Label();
            titleLabel.Text = "BrowserWheel 快捷默认浏览器";
            titleLabel.Font = new Font("Microsoft YaHei UI", 15.0f, FontStyle.Bold);
            titleLabel.ForeColor = Color.White;
            titleLabel.Location = new Point(26, 20);
            titleLabel.AutoSize = true;
            Controls.Add(titleLabel);

            _subLabel = new Label();
            _subLabel.Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular);
            _subLabel.ForeColor = Color.FromArgb(164, 178, 200);
            _subLabel.Location = new Point(26, 52);
            _subLabel.Size = new Size(488, 22);
            Controls.Add(_subLabel);

            Panel statusCard = new Panel();
            statusCard.Location = new Point(26, 84);
            statusCard.Size = new Size(480, 112);
            statusCard.BackColor = Color.FromArgb(30, 36, 50);
            Controls.Add(statusCard);

            _statusBadge = new Label();
            _statusBadge.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            _statusBadge.Location = new Point(16, 12);
            _statusBadge.Size = new Size(448, 24);
            statusCard.Controls.Add(_statusBadge);

            _protocolRow = new Label();
            _protocolRow.Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold);
            _protocolRow.Location = new Point(16, 38);
            _protocolRow.Size = new Size(448, 22);
            statusCard.Controls.Add(_protocolRow);

            _statusDesc = new Label();
            _statusDesc.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular);
            _statusDesc.ForeColor = Color.FromArgb(196, 206, 222);
            _statusDesc.Location = new Point(16, 62);
            _statusDesc.Size = new Size(448, 42);
            statusCard.Controls.Add(_statusDesc);

            Panel howCard = new Panel();
            howCard.Location = new Point(26, 208);
            howCard.Size = new Size(480, 134);
            howCard.BackColor = Color.FromArgb(26, 31, 44);
            Controls.Add(howCard);

            Label howTitle = new Label();
            howTitle.Text = "快速使用说明";
            howTitle.Font = new Font("Microsoft YaHei UI", 9.8f, FontStyle.Bold);
            howTitle.ForeColor = Color.FromArgb(110, 196, 255);
            howTitle.Location = new Point(16, 10);
            howTitle.AutoSize = true;
            howCard.Controls.Add(howTitle);

            _howBody = new Label();
            _howBody.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular);
            _howBody.ForeColor = Color.FromArgb(212, 220, 232);
            _howBody.Location = new Point(16, 34);
            _howBody.Size = new Size(452, 60);
            howCard.Controls.Add(_howBody);

            _browsersLabel = new Label();
            _browsersLabel.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            _browsersLabel.ForeColor = Color.FromArgb(148, 163, 184);
            _browsersLabel.Location = new Point(16, 100);
            _browsersLabel.Size = new Size(452, 24);
            howCard.Controls.Add(_browsersLabel);

            _openSettingsBtn = new Button();
            _openSettingsBtn.Text = "一键打开 Windows 默认应用设置";
            _openSettingsBtn.FlatStyle = FlatStyle.Flat;
            _openSettingsBtn.FlatAppearance.BorderSize = 0;
            _openSettingsBtn.BackColor = Color.FromArgb(37, 132, 248);
            _openSettingsBtn.ForeColor = Color.White;
            _openSettingsBtn.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _openSettingsBtn.Location = new Point(26, 358);
            _openSettingsBtn.Size = new Size(230, 40);
            _openSettingsBtn.Cursor = Cursors.Hand;
            _openSettingsBtn.Click += delegate
            {
                BrowserSwitcher.OpenDefaultAppsSettingsForBrowserWheel();
            };
            Controls.Add(_openSettingsBtn);

            Button hotkeyBtn = new Button();
            hotkeyBtn.Text = "快捷键与桌面图标";
            hotkeyBtn.FlatStyle = FlatStyle.Flat;
            hotkeyBtn.FlatAppearance.BorderColor = Color.FromArgb(72, 92, 128);
            hotkeyBtn.BackColor = Color.FromArgb(38, 48, 68);
            hotkeyBtn.ForeColor = Color.FromArgb(228, 238, 255);
            hotkeyBtn.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular);
            hotkeyBtn.Location = new Point(266, 358);
            hotkeyBtn.Size = new Size(140, 40);
            hotkeyBtn.Cursor = Cursors.Hand;
            hotkeyBtn.Click += delegate
            {
                if (_onOpenHotkeySettings != null)
                {
                    _onOpenHotkeySettings();
                }
            };
            Controls.Add(hotkeyBtn);

            Button closeBtn = new Button();
            closeBtn.Text = "后台运行";
            closeBtn.FlatStyle = FlatStyle.Flat;
            closeBtn.FlatAppearance.BorderColor = Color.FromArgb(72, 82, 102);
            closeBtn.BackColor = Color.FromArgb(36, 42, 56);
            closeBtn.ForeColor = Color.FromArgb(228, 234, 244);
            closeBtn.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular);
            closeBtn.Location = new Point(416, 358);
            closeBtn.Size = new Size(98, 40);
            closeBtn.Cursor = Cursors.Hand;
            closeBtn.Click += delegate { Close(); };
            Controls.Add(closeBtn);

            _pollTimer = new Timer();
            _pollTimer.Interval = 900;
            _pollTimer.Tick += delegate { RefreshStatus(); };

            RefreshStatus();
            _pollTimer.Start();
        }

        private void RefreshStatus()
        {
            string hotkeyText = (_getHotkeySummary != null) ? _getHotkeySummary() : "Alt + `";
            _subLabel.Text = string.Format("按住或轻按 {0} 呼出环形菜单（中/英文输入法均可），也可自定义快捷键", hotkeyText);
            _howBody.Text =
                "1. 点击下方按钮，在系统设置顶部点「设为默认值」（确保 HTTP 与 HTTPS 均为 BrowserWheel）。\r\n" +
                string.Format("2. 任意界面按 {0} 呼出环形菜单：松开或单击切换默认，双击对应扇区直接打开浏览器。\r\n", hotkeyText) +
                "3. 点击下方「快捷键与桌面图标」可自定义桌面全局热键、查看实时按键诊断或创建桌面图标。";

            TakeoverStatus status = BrowserSwitcher.GetTakeoverStatus();

            string httpState = status.HttpTakenOver ? "HTTP：✓ 已接管" : "HTTP：✗ 未接管";
            string httpsState = status.HttpsTakenOver ? "HTTPS：✓ 已接管" : "HTTPS：✗ 未接管";
            _protocolRow.Text = httpState + "      |      " + httpsState;
            _protocolRow.ForeColor = status.IsFullyTakenOver
                ? Color.FromArgb(134, 239, 172)
                : Color.FromArgb(253, 224, 71);

            if (status.IsFullyTakenOver)
            {
                _statusBadge.Text = "● 已完成 HTTP & HTTPS 全局默认浏览器接管";
                _statusBadge.ForeColor = Color.FromArgb(52, 211, 153);
                _statusDesc.Text = string.Format(
                    "现在按 {0} 即可毫秒级切换全局默认浏览器，所有 http:// 与 https:// 网页链接都会自动使用您选定的浏览器打开。",
                    hotkeyText);
                _openSettingsBtn.Text = "再次打开 Windows 默认应用设置";
                _openSettingsBtn.BackColor = Color.FromArgb(30, 140, 100);
            }
            else if (status.IsPartiallyTakenOver)
            {
                string missing = !status.HttpTakenOver ? "HTTP" : "HTTPS";
                _statusBadge.Text = "● 仅部分接管：" + missing + " 链接尚未设为 BrowserWheel";
                _statusBadge.ForeColor = Color.FromArgb(251, 191, 36);
                _statusDesc.Text = "请点击下方按钮打开默认应用页，点击顶部「设为默认值」或在列表中将 " + missing + " 也改为 BrowserWheel，即可让 http:// 与 https:// 同步生效。";
                _openSettingsBtn.Text = "一键补全 " + missing + " 默认设置";
                _openSettingsBtn.BackColor = Color.FromArgb(217, 119, 6);
            }
            else
            {
                _statusBadge.Text = "● 尚需一步：将 BrowserWheel 设为 Windows 默认浏览器";
                _statusBadge.ForeColor = Color.FromArgb(251, 191, 36);
                _statusDesc.Text = "Windows 11 默认保护系统浏览器关联。点击下方按钮并在设置页点击「设为默认值」，同时接管 HTTP 与 HTTPS 协议。";
                _openSettingsBtn.Text = "一键打开 Windows 默认应用设置";
                _openSettingsBtn.BackColor = Color.FromArgb(37, 132, 248);
            }

            List<BrowserInfo> browsers = _getBrowsers != null ? _getBrowsers() : null;
            if (browsers != null && browsers.Count > 0)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("已识别 ");
                sb.Append(browsers.Count);
                sb.Append(" 个浏览器：");
                for (int i = 0; i < browsers.Count; i++)
                {
                    if (i > 0) sb.Append("、");
                    sb.Append(browsers[i].ShortName);
                }
                _browsersLabel.Text = sb.ToString();
            }
            else
            {
                _browsersLabel.Text = "暂未识别到其他浏览器，可在托盘菜单手动添加自定义浏览器。";
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _pollTimer.Stop();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _pollTimer.Stop();
                _pollTimer.Dispose();
                if (Icon != null)
                {
                    Icon.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
