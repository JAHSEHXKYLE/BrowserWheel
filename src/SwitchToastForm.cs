using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace BrowserWheel
{
    /// <summary>
    /// Sleek non-activating light-gray frosted glass HUD pill confirming the newly switched default browser.
    /// </summary>
    public sealed class SwitchToastForm : Form
    {
        private readonly Timer _timer;
        private Bitmap _canvas;
        private int _posX;
        private int _posY;
        private int _elapsedMs;
        private const int HoldMs = 1150;
        private const int FadeMs = 280;

        public SwitchToastForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Width = 10;
            Height = 10;

            _timer = new Timer();
            _timer.Interval = 16;
            _timer.Tick += OnTick;

            IntPtr h = Handle;
            if (h == IntPtr.Zero)
            {
                throw new InvalidOperationException("Failed to create SwitchToastForm handle.");
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED
                            | NativeMethods.WS_EX_TOPMOST
                            | NativeMethods.WS_EX_TOOLWINDOW
                            | NativeMethods.WS_EX_NOACTIVATE
                            | NativeMethods.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        public void ShowSwitchNotice(BrowserInfo browser, TakeoverStatus status)
        {
            ShowSwitchNotice(browser, status, false);
        }

        public void ShowSwitchNotice(BrowserInfo browser, TakeoverStatus status, bool launchedBrowser)
        {
            if (browser == null)
            {
                return;
            }

            NativeMethods.POINT cursor;
            NativeMethods.GetCursorPos(out cursor);
            float scale = NativeMethods.GetDpiScaleForPoint(cursor.X, cursor.Y);
            NativeMethods.RECT work = NativeMethods.GetWorkAreaForPoint(cursor.X, cursor.Y);

            bool isSystemTakeoverActive = status.IsFullyTakenOver;
            string primary = launchedBrowser
                ? ("已切换并打开：" + browser.Name)
                : ("默认浏览器已切换：" + browser.Name);
            string secondary;
            if (launchedBrowser)
            {
                secondary = status.IsFullyTakenOver
                    ? "已设为全局默认并正在启动浏览器窗口"
                    : "正在启动浏览器窗口（可在托盘向导完成系统协议接管）";
            }
            else if (status.IsFullyTakenOver)
            {
                secondary = "HTTP 与 HTTPS 链接将立即使用此浏览器打开";
            }
            else if (status.IsPartiallyTakenOver)
            {
                string missing = !status.HttpTakenOver ? "HTTP" : "HTTPS";
                secondary = "提示：" + missing + " 链接尚未接管，请在托盘向导中设为默认";
            }
            else
            {
                secondary = "提示：请在托盘菜单中一键完成 Windows 默认接管";
            }

            int padX = (int)Math.Round(16.0f * scale);
            int padY = (int)Math.Round(12.0f * scale);
            int iconSize = (int)Math.Round(30.0f * scale);
            int gap = (int)Math.Round(12.0f * scale);
            int shadowMargin = (int)Math.Round(12.0f * scale);

            int width;
            int height;
            using (Bitmap probe = new Bitmap(1, 1))
            using (Graphics pg = Graphics.FromImage(probe))
            using (Font f1 = new Font("Microsoft YaHei UI", 12.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font f2 = new Font("Microsoft YaHei UI", 10.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF s1 = pg.MeasureString(primary, f1);
                SizeF s2 = pg.MeasureString(secondary, f2);
                int textW = (int)Math.Ceiling(Math.Max(s1.Width, s2.Width));
                width = Math.Min((int)(460 * scale), padX * 2 + iconSize + gap + textW + shadowMargin * 2 + 8);
                height = padY * 2 + (int)Math.Ceiling(s1.Height + s2.Height + 2 * scale) + shadowMargin * 2;
            }

            // Place smoothly at bottom-center of the current monitor's work area
            _posX = work.Left + (work.Right - work.Left - width) / 2;
            _posY = work.Bottom - height - (int)(36 * scale);

            // Capture live blurred background behind toast for matching frosted glass appearance
            Bitmap backdrop = FrostedGlassBackdrop.CaptureBlurredRegion(_posX, _posY, width, height, scale);

            if (_canvas != null)
            {
                _canvas.Dispose();
            }
            _canvas = new Bitmap(width, height, PixelFormat.Format32bppPArgb);

            try
            {
                using (Graphics g = Graphics.FromImage(_canvas))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    RectangleF card = new RectangleF(
                        shadowMargin,
                        shadowMargin,
                        width - shadowMargin * 2,
                        height - shadowMargin * 2);
                    float radius = Math.Min(card.Height * 0.45f, 16.0f * scale);

                    // Soft elevation shadow
                    for (int i = 5; i >= 1; i--)
                    {
                        RectangleF sr = new RectangleF(card.X - i * 1.2f, card.Y + i * 1.8f, card.Width + i * 2.4f, card.Height + i * 1.4f);
                        using (GraphicsPath sp = CreateRoundedRect(sr, radius + i))
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(16 - i * 2, 15, 23, 42)))
                        {
                            g.FillPath(sb, sp);
                        }
                    }

                    // Light-gray frosted glass pill body
                    using (GraphicsPath cp = CreateRoundedRect(card, radius))
                    {
                        GraphicsState clipState = g.Save();
                        try
                        {
                            g.SetClip(cp, CombineMode.Replace);
                            if (backdrop != null)
                            {
                                g.DrawImage(backdrop, 0, 0, width, height);
                            }

                            using (LinearGradientBrush bg = new LinearGradientBrush(
                                new PointF(card.Left, card.Top),
                                new PointF(card.Right, card.Bottom),
                                Color.FromArgb(228, 246, 248, 252),
                                Color.FromArgb(218, 224, 229, 238)))
                            {
                                g.FillPath(bg, cp);
                            }
                        }
                        finally
                        {
                            g.Restore(clipState);
                        }

                        using (Pen whiteRim = new Pen(Color.FromArgb(215, 255, 255, 255), 2.0f * scale))
                        {
                            g.DrawPath(whiteRim, cp);
                        }

                        Color borderCol = isSystemTakeoverActive
                            ? Color.FromArgb(145, 16, 185, 129)
                            : Color.FromArgb(165, 217, 119, 6);
                        using (Pen bp = new Pen(borderCol, 1.25f * scale))
                        {
                            g.DrawPath(bp, cp);
                        }
                    }

                    // Browser icon
                    float iconX = card.Left + padX;
                    float iconY = card.Top + (card.Height - iconSize) * 0.5f;
                    if (browser.IconBitmap != null)
                    {
                        g.DrawImage(browser.IconBitmap, new RectangleF(iconX, iconY, iconSize, iconSize));
                    }

                    // Text
                    float textX = iconX + iconSize + gap;
                    float textW = card.Right - padX - textX;
                    using (Font f1 = new Font("Microsoft YaHei UI", 12.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (Font f2 = new Font("Microsoft YaHei UI", 10.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush b1 = new SolidBrush(Color.FromArgb(250, 24, 32, 48)))
                    using (SolidBrush b2 = new SolidBrush(isSystemTakeoverActive
                        ? Color.FromArgb(235, 5, 150, 105)
                        : Color.FromArgb(235, 180, 83, 9)))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Trimming = StringTrimming.EllipsisCharacter;
                        sf.FormatFlags = StringFormatFlags.NoWrap;
                        g.DrawString(primary, f1, b1, new RectangleF(textX, card.Top + padY - 1 * scale, textW, 20 * scale), sf);
                        g.DrawString(secondary, f2, b2, new RectangleF(textX, card.Top + padY + 18 * scale, textW, 18 * scale), sf);
                    }
                }
            }
            finally
            {
                if (backdrop != null)
                {
                    backdrop.Dispose();
                }
            }

            _elapsedMs = 0;

            Present(255);
            NativeMethods.SetWindowPos(
                Handle,
                NativeMethods.HWND_TOPMOST,
                _posX,
                _posY,
                width,
                height,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

            _timer.Stop();
            _timer.Start();
        }

        private void OnTick(object sender, EventArgs e)
        {
            _elapsedMs += _timer.Interval;
            if (_elapsedMs < HoldMs)
            {
                return;
            }

            int fadeElapsed = _elapsedMs - HoldMs;
            if (fadeElapsed >= FadeMs)
            {
                _timer.Stop();
                NativeMethods.ShowWindow(Handle, NativeMethods.SW_HIDE);
                return;
            }

            float ratio = 1.0f - (float)fadeElapsed / FadeMs;
            byte alpha = (byte)Math.Max(0, Math.Min(255, (int)(255.0f * ratio)));
            Present(alpha);
        }

        private void Present(byte alpha)
        {
            if (_canvas == null) return;
            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr memDc = NativeMethods.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = _canvas.GetHbitmap(Color.FromArgb(0));
                oldBitmap = NativeMethods.SelectObject(memDc, hBitmap);

                NativeMethods.SIZE size = new NativeMethods.SIZE(_canvas.Width, _canvas.Height);
                NativeMethods.POINT ptSrc = new NativeMethods.POINT(0, 0);
                NativeMethods.POINT ptDst = new NativeMethods.POINT(_posX, _posY);
                NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION();
                blend.BlendOp = NativeMethods.AC_SRC_OVER;
                blend.SourceConstantAlpha = alpha;
                blend.AlphaFormat = NativeMethods.AC_SRC_ALPHA;

                NativeMethods.UpdateLayeredWindow(
                    Handle,
                    screenDc,
                    ref ptDst,
                    ref size,
                    memDc,
                    ref ptSrc,
                    0,
                    ref blend,
                    NativeMethods.ULW_ALPHA);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero) NativeMethods.SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) NativeMethods.DeleteObject(hBitmap);
                NativeMethods.DeleteDC(memDc);
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2.0f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
                if (_canvas != null)
                {
                    _canvas.Dispose();
                    _canvas = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
