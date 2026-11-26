using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace BrowserWheel
{
    public static class RadialGeometry
    {
        public static double GetSweepDegrees(int count)
        {
            if (count <= 0) return 360.0;
            return 360.0 / count;
        }

        public static double GetSectorStartDegrees(int index, int count)
        {
            if (count <= 0) return 0.0;
            double sweep = 360.0 / count;
            if (count == 2)
            {
                // Left half [90, 270) centered at 180 deg; Right half [-90, 90) centered at 0 deg
                return (index == 0) ? 90.0 : -90.0;
            }
            // Sector 0 centered at -90 deg (12 o'clock / Top)
            return -90.0 - sweep * 0.5 + index * sweep;
        }

        public static double GetSectorCenterDegrees(int index, int count)
        {
            if (count <= 0) return -90.0;
            double sweep = 360.0 / count;
            return GetSectorStartDegrees(index, count) + sweep * 0.5;
        }

        public static int HitTestSector(double dx, double dy, double innerDeadzoneRadius, int count)
        {
            if (count <= 0)
            {
                return -1;
            }

            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < innerDeadzoneRadius)
            {
                return -1;
            }

            if (count == 1)
            {
                return 0;
            }

            double angleDeg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            double sweep = 360.0 / count;
            double firstStart = (count == 2) ? 90.0 : (-90.0 - sweep * 0.5);
            double rel = (angleDeg - firstStart) % 360.0;
            if (rel < 0.0)
            {
                rel += 360.0;
            }

            int idx = (int)Math.Floor(rel / sweep);
            if (idx < 0) idx = 0;
            if (idx >= count) idx = count - 1;
            return idx;
        }
    }

    public sealed class RadialMenuForm : Form
    {
        private readonly Timer _animTimer;
        private List<BrowserInfo> _browsers;
        private string _activeBrowserId;
        private float[] _hoverAnim;

        private int _hoveredIndex;
        private double _pointerAngleDeg;
        private bool _hasPointerDirection;

        private float _dpiScale;
        private int _canvasSize;
        private float _innerRadius;
        private float _outerRadius;
        private float _iconOrbitRadius;
        private float _baseIconSize;

        private int _screenCenterX;
        private int _screenCenterY;
        private float _openProgress;
        private bool _isOpen;

        private Bitmap _backBuffer;

        public event EventHandler<BrowserInfo> BrowserSelectedByClick;
        public event EventHandler CancelledByRightClick;
        public event EventHandler<bool> HoverSelectionStateChanged;
        public event EventHandler FailsafeReleased;

        public bool IsMenuOpen
        {
            get { return _isOpen; }
        }

        public BrowserInfo HoveredBrowser
        {
            get
            {
                if (_browsers != null && _hoveredIndex >= 0 && _hoveredIndex < _browsers.Count)
                {
                    return _browsers[_hoveredIndex];
                }
                return null;
            }
        }

        public RadialMenuForm()
        {
            _browsers = new List<BrowserInfo>();
            _hoverAnim = new float[0];
            _hoveredIndex = -1;
            _dpiScale = 1.0f;
            _activeBrowserId = string.Empty;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = false;
            Width = 10;
            Height = 10;

            _animTimer = new Timer();
            _animTimer.Interval = 16; // ~60 FPS smooth interpolation
            _animTimer.Tick += OnAnimationTick;

            // Force handle creation early so ShowMenu is instantaneous (<2ms)
            IntPtr h = Handle;
            if (h == IntPtr.Zero)
            {
                throw new InvalidOperationException("Failed to create RadialMenuForm handle.");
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
                            | NativeMethods.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)NativeMethods.MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!_isOpen)
            {
                return;
            }

            if (e.Button == MouseButtons.Right)
            {
                EventHandler cancel = CancelledByRightClick;
                if (cancel != null)
                {
                    cancel(this, EventArgs.Empty);
                }
            }
            else if (e.Button == MouseButtons.Left)
            {
                BrowserInfo hovered = HoveredBrowser;
                if (hovered != null)
                {
                    EventHandler<BrowserInfo> handler = BrowserSelectedByClick;
                    if (handler != null)
                    {
                        handler(this, hovered);
                    }
                }
            }
        }

        public void ShowAtCursor(List<BrowserInfo> browsers, string activeBrowserId)
        {
            _browsers = browsers ?? new List<BrowserInfo>();
            _activeBrowserId = activeBrowserId ?? string.Empty;
            _hoverAnim = new float[_browsers.Count];
            _hoveredIndex = -1;
            _hasPointerDirection = false;
            _openProgress = 0.08f;

            NativeMethods.POINT cursor;
            NativeMethods.GetCursorPos(out cursor);

            _dpiScale = NativeMethods.GetDpiScaleForPoint(cursor.X, cursor.Y);
            ComputeGeometry(_browsers.Count, _dpiScale);

            // Center the radial ring around the cursor, gently clamping to current monitor work area
            NativeMethods.RECT work = NativeMethods.GetWorkAreaForPoint(cursor.X, cursor.Y);
            int half = _canvasSize / 2;
            int cx = cursor.X;
            int cy = cursor.Y;
            if (cx - half < work.Left) cx = work.Left + half;
            if (cx + half > work.Right) cx = work.Right - half;
            if (cy - half < work.Top) cy = work.Top + half;
            if (cy + half > work.Bottom) cy = work.Bottom - half;

            _screenCenterX = cx;
            _screenCenterY = cy;

            EnsureBackBuffer(_canvasSize);

            _isOpen = true;
            NotifyHoverState(false);

            // Suppress Windows Alt-menu-bar activation in the foreground window
            NativeMethods.SendAltMaskKey();

            UpdateHoverFromCursor();
            RenderAndPresent();

            NativeMethods.SetWindowPos(
                Handle,
                NativeMethods.HWND_TOPMOST,
                _screenCenterX - half,
                _screenCenterY - half,
                _canvasSize,
                _canvasSize,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

            _animTimer.Start();
        }

        public BrowserInfo HideAndTakeSelection()
        {
            BrowserInfo selected = HoveredBrowser;
            HideMenu();
            return selected;
        }

        public void HideMenu()
        {
            if (!_isOpen)
            {
                return;
            }
            _isOpen = false;
            _animTimer.Stop();
            _hoveredIndex = -1;
            NotifyHoverState(false);
            NativeMethods.ShowWindow(Handle, NativeMethods.SW_HIDE);
        }

        private void ComputeGeometry(int count, float scale)
        {
            float extraOuter = 0.0f;
            if (count > 6)
            {
                extraOuter = Math.Min(34.0f, (count - 6) * 6.5f);
            }

            _innerRadius = 46.0f * scale;
            _outerRadius = (132.0f + extraOuter) * scale;
            _iconOrbitRadius = (_innerRadius + _outerRadius) * 0.50f;

            if (count <= 5) _baseIconSize = 44.0f * scale;
            else if (count <= 8) _baseIconSize = 38.0f * scale;
            else _baseIconSize = 32.0f * scale;

            // Leave generous margin for enlarged hover icon glow + soft drop shadow
            int margin = (int)Math.Ceiling(42.0f * scale);
            _canvasSize = (int)Math.Ceiling(_outerRadius * 2.0f) + margin * 2;
            if ((_canvasSize & 1) != 0)
            {
                _canvasSize++;
            }
        }

        private void EnsureBackBuffer(int size)
        {
            if (_backBuffer != null && _backBuffer.Width == size && _backBuffer.Height == size)
            {
                return;
            }
            if (_backBuffer != null)
            {
                _backBuffer.Dispose();
                _backBuffer = null;
            }
            _backBuffer = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        }

        private void OnAnimationTick(object sender, EventArgs e)
        {
            if (!_isOpen)
            {
                _animTimer.Stop();
                return;
            }

            // Failsafe: if Alt key was somehow released outside our hook (e.g., UAC / lock screen), finish cleanly
            if (!NativeMethods.IsKeyPressedAsync(NativeMethods.VK_MENU))
            {
                EventHandler handler = FailsafeReleased;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
                else
                {
                    HideMenu();
                }
                return;
            }

            // Smooth spring-like open transition
            if (_openProgress < 1.0f)
            {
                _openProgress += (1.0f - _openProgress) * 0.34f;
                if (_openProgress > 0.992f)
                {
                    _openProgress = 1.0f;
                }
            }

            UpdateHoverFromCursor();

            // Smoothly interpolate each browser's icon enlargement progress (0 -> 1)
            for (int i = 0; i < _hoverAnim.Length; i++)
            {
                float target = (i == _hoveredIndex) ? 1.0f : 0.0f;
                float diff = target - _hoverAnim[i];
                if (Math.Abs(diff) < 0.005f)
                {
                    _hoverAnim[i] = target;
                }
                else
                {
                    _hoverAnim[i] += diff * 0.30f;
                }
            }

            RenderAndPresent();
        }

        private void UpdateHoverFromCursor()
        {
            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt))
            {
                return;
            }

            double dx = pt.X - _screenCenterX;
            double dy = pt.Y - _screenCenterY;
            double dist = Math.Sqrt(dx * dx + dy * dy);

            if (dist >= 12.0 * _dpiScale)
            {
                _pointerAngleDeg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                _hasPointerDirection = true;
            }
            else
            {
                _hasPointerDirection = false;
            }

            int newHover = RadialGeometry.HitTestSector(dx, dy, _innerRadius, _browsers.Count);
            if (newHover != _hoveredIndex)
            {
                _hoveredIndex = newHover;
                NotifyHoverState(_hoveredIndex >= 0);
            }
        }

        private void NotifyHoverState(bool hovering)
        {
            EventHandler<bool> handler = HoverSelectionStateChanged;
            if (handler != null)
            {
                handler(this, hovering);
            }
        }

        private void RenderAndPresent()
        {
            if (_backBuffer == null)
            {
                return;
            }

            using (Graphics g = Graphics.FromImage(_backBuffer))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                float cx = _canvasSize * 0.5f;
                float cy = _canvasSize * 0.5f;

                // Subtle zoom-in easing when opening (0.88 -> 1.0)
                float zoom = 0.88f + 0.12f * _openProgress;
                float innerR = _innerRadius * zoom;
                float outerR = _outerRadius * zoom;
                float orbitR = _iconOrbitRadius * zoom;

                DrawAmbientShadow(g, cx, cy, outerR);
                DrawBaseRing(g, cx, cy, innerR, outerR);
                DrawSectorsAndIcons(g, cx, cy, innerR, outerR, orbitR, zoom);
                DrawCenterHub(g, cx, cy, innerR);
            }

            byte alpha = (byte)Math.Max(15, Math.Min(255, (int)Math.Round(255.0f * _openProgress)));
            PresentLayeredBitmap(_backBuffer, alpha);
        }

        private void DrawAmbientShadow(Graphics g, float cx, float cy, float outerR)
        {
            float shadowOffset = 4.0f * _dpiScale;
            for (int layer = 10; layer >= 1; layer--)
            {
                float spread = layer * 1.85f * _dpiScale;
                int a = (12 - layer);
                if (a <= 0) continue;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a, 0, 0, 0)))
                {
                    float r = outerR + spread;
                    g.FillEllipse(b, cx - r, cy - r + shadowOffset, r * 2.0f, r * 2.0f);
                }
            }
        }

        private void DrawBaseRing(Graphics g, float cx, float cy, float innerR, float outerR)
        {
            using (GraphicsPath donut = new GraphicsPath())
            {
                donut.AddEllipse(cx - outerR, cy - outerR, outerR * 2.0f, outerR * 2.0f);
                donut.AddEllipse(cx - innerR, cy - innerR, innerR * 2.0f, innerR * 2.0f);

                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new PointF(cx - outerR, cy - outerR),
                    new PointF(cx + outerR, cy + outerR),
                    Color.FromArgb(232, 26, 31, 44),
                    Color.FromArgb(236, 17, 20, 30)))
                {
                    g.FillPath(bg, donut);
                }
            }

            // Crisp translucent outer & inner borders
            using (Pen outerRim = new Pen(Color.FromArgb(58, 255, 255, 255), 1.4f * _dpiScale))
            {
                g.DrawEllipse(outerRim, cx - outerR, cy - outerR, outerR * 2.0f, outerR * 2.0f);
            }
            using (Pen innerRim = new Pen(Color.FromArgb(38, 255, 255, 255), 1.1f * _dpiScale))
            {
                g.DrawEllipse(innerRim, cx - innerR, cy - innerR, innerR * 2.0f, innerR * 2.0f);
            }
        }

        private void DrawSectorsAndIcons(
            Graphics g,
            float cx,
            float cy,
            float innerR,
            float outerR,
            float orbitR,
            float zoom)
        {
            int count = _browsers.Count;
            if (count == 0)
            {
                return;
            }

            double sweepDeg = RadialGeometry.GetSweepDegrees(count);

            // 1. Draw sector highlights and radial divider lines
            for (int i = 0; i < count; i++)
            {
                float anim = _hoverAnim[i];
                double startDeg = RadialGeometry.GetSectorStartDegrees(i, count);

                if (anim > 0.01f)
                {
                    if (count == 1)
                    {
                        using (GraphicsPath fullRing = new GraphicsPath())
                        {
                            fullRing.AddEllipse(cx - outerR, cy - outerR, outerR * 2.0f, outerR * 2.0f);
                            fullRing.AddEllipse(cx - innerR, cy - innerR, innerR * 2.0f, innerR * 2.0f);
                            using (SolidBrush fill = new SolidBrush(Color.FromArgb((int)(96 * anim), 64, 158, 255)))
                            {
                                g.FillPath(fill, fullRing);
                            }
                        }
                        using (Pen accent = new Pen(Color.FromArgb((int)(235 * anim), 86, 182, 255), 3.4f * _dpiScale))
                        {
                            g.DrawEllipse(accent, cx - outerR + 1.2f * _dpiScale, cy - outerR + 1.2f * _dpiScale,
                                (outerR - 1.2f * _dpiScale) * 2.0f, (outerR - 1.2f * _dpiScale) * 2.0f);
                        }
                    }
                    else
                    {
                        float expandedOuter = outerR + 4.5f * _dpiScale * anim;
                        using (GraphicsPath sectorPath = CreateSectorPath(cx, cy, innerR + 1.0f, expandedOuter, (float)startDeg, (float)sweepDeg))
                        {
                            using (SolidBrush fill = new SolidBrush(Color.FromArgb((int)(105 * anim), 58, 152, 255)))
                            {
                                g.FillPath(fill, sectorPath);
                            }
                            using (Pen sectorEdge = new Pen(Color.FromArgb((int)(95 * anim), 135, 206, 255), 1.2f * _dpiScale))
                            {
                                g.DrawPath(sectorEdge, sectorPath);
                            }
                        }

                        // Bright outer arc accent indicator
                        float arcR = expandedOuter - 1.5f * _dpiScale;
                        using (Pen arcPen = new Pen(Color.FromArgb((int)(245 * anim), 90, 192, 255), 3.4f * _dpiScale))
                        {
                            arcPen.StartCap = LineCap.Round;
                            arcPen.EndCap = LineCap.Round;
                            g.DrawArc(arcPen, cx - arcR, cy - arcR, arcR * 2.0f, arcR * 2.0f,
                                (float)startDeg + 1.5f, (float)sweepDeg - 3.0f);
                        }
                    }
                }

                // Subtle divider lines between sectors
                if (count >= 2)
                {
                    double rad = startDeg * Math.PI / 180.0;
                    float x1 = cx + (float)(Math.Cos(rad) * (innerR + 2.0f * _dpiScale));
                    float y1 = cy + (float)(Math.Sin(rad) * (innerR + 2.0f * _dpiScale));
                    float x2 = cx + (float)(Math.Cos(rad) * (outerR - 2.0f * _dpiScale));
                    float y2 = cy + (float)(Math.Sin(rad) * (outerR - 2.0f * _dpiScale));
                    using (Pen divPen = new Pen(Color.FromArgb(28, 255, 255, 255), 1.0f * _dpiScale))
                    {
                        g.DrawLine(divPen, x1, y1, x2, y2);
                    }
                }
            }

            // 2. Draw non-hovered browser icons first, then hovered icon on top so enlarged icon never clips beneath neighbors
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    bool isHovered = (i == _hoveredIndex);
                    if ((pass == 0 && isHovered) || (pass == 1 && !isHovered))
                    {
                        continue;
                    }

                    BrowserInfo browser = _browsers[i];
                    float anim = _hoverAnim[i];
                    double centerDeg = RadialGeometry.GetSectorCenterDegrees(i, count);
                    double rad = centerDeg * Math.PI / 180.0;

                    // Enlarged icon gently glides outward for tactile focus
                    float radialDist = orbitR + 6.0f * _dpiScale * anim;
                    float ix = cx + (float)(Math.Cos(rad) * radialDist);
                    float iy = cy + (float)(Math.Sin(rad) * radialDist);

                    // Core Requirement #2: smooth icon enlargement (1.0x -> 1.56x) when hovering its sector
                    float scaleFactor = 1.0f + 0.56f * anim;
                    float iconSize = _baseIconSize * zoom * scaleFactor;

                    // Luminous soft halo behind enlarged hovered icon
                    if (anim > 0.02f)
                    {
                        float glowR = iconSize * 0.72f;
                        using (GraphicsPath glowPath = new GraphicsPath())
                        {
                            glowPath.AddEllipse(ix - glowR, iy - glowR, glowR * 2.0f, glowR * 2.0f);
                            using (PathGradientBrush pgb = new PathGradientBrush(glowPath))
                            {
                                pgb.CenterColor = Color.FromArgb((int)(110 * anim), 110, 200, 255);
                                pgb.SurroundColors = new Color[] { Color.FromArgb(0, 60, 150, 255) };
                                g.FillPath(pgb, glowPath);
                            }
                        }
                    }

                    // Draw browser icon bitmap
                    if (browser.IconBitmap != null)
                    {
                        RectangleF iconRect = new RectangleF(ix - iconSize * 0.5f, iy - iconSize * 0.5f, iconSize, iconSize);
                        g.DrawImage(browser.IconBitmap, iconRect);
                    }

                    // Active default browser emerald badge near inner edge of sector
                    bool isActiveDefault = string.Equals(browser.Id, _activeBrowserId, StringComparison.OrdinalIgnoreCase);
                    if (isActiveDefault)
                    {
                        float badgeOrbit = innerR + 10.5f * _dpiScale;
                        float bx = cx + (float)(Math.Cos(rad) * badgeOrbit);
                        float by = cy + (float)(Math.Sin(rad) * badgeOrbit);
                        float br = (4.2f + 1.0f * anim) * _dpiScale;
                        using (SolidBrush ringBg = new SolidBrush(Color.FromArgb(240, 15, 22, 32)))
                        using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(255, 52, 211, 153)))
                        {
                            g.FillEllipse(ringBg, bx - br - 2.0f * _dpiScale, by - br - 2.0f * _dpiScale,
                                (br + 2.0f * _dpiScale) * 2.0f, (br + 2.0f * _dpiScale) * 2.0f);
                            g.FillEllipse(dotBrush, bx - br, by - br, br * 2.0f, br * 2.0f);
                        }
                    }
                }
            }
        }

        private void DrawCenterHub(Graphics g, float cx, float cy, float innerR)
        {
            float hubR = innerR - 2.5f * _dpiScale;
            if (hubR < 10.0f) return;

            using (SolidBrush hubFill = new SolidBrush(Color.FromArgb(242, 16, 20, 30)))
            {
                g.FillEllipse(hubFill, cx - hubR, cy - hubR, hubR * 2.0f, hubR * 2.0f);
            }

            Color borderCol = (_hoveredIndex >= 0)
                ? Color.FromArgb(190, 90, 192, 255)
                : Color.FromArgb(55, 255, 255, 255);
            using (Pen hubBorder = new Pen(borderCol, 1.5f * _dpiScale))
            {
                g.DrawEllipse(hubBorder, cx - hubR, cy - hubR, hubR * 2.0f, hubR * 2.0f);
            }

            // Subtle directional pointer notch on hub rim facing cursor angle
            if (_hasPointerDirection && _hoveredIndex >= 0)
            {
                double rad = _pointerAngleDeg * Math.PI / 180.0;
                float tipR = hubR + 5.0f * _dpiScale;
                float baseR = hubR - 1.0f * _dpiScale;
                double spread = 0.17; // radians

                PointF[] tri = new PointF[]
                {
                    new PointF(cx + (float)(Math.Cos(rad) * tipR), cy + (float)(Math.Sin(rad) * tipR)),
                    new PointF(cx + (float)(Math.Cos(rad - spread) * baseR), cy + (float)(Math.Sin(rad - spread) * baseR)),
                    new PointF(cx + (float)(Math.Cos(rad + spread) * baseR), cy + (float)(Math.Sin(rad + spread) * baseR))
                };
                using (SolidBrush triBrush = new SolidBrush(Color.FromArgb(240, 90, 192, 255)))
                {
                    g.FillPolygon(triBrush, tri);
                }
            }

            // Center label text
            string title;
            string subtitle;
            Color subtitleColor;

            BrowserInfo hovered = HoveredBrowser;
            if (_browsers.Count == 0)
            {
                title = "未发现";
                subtitle = "无浏览器";
                subtitleColor = Color.FromArgb(200, 248, 113, 113);
            }
            else if (hovered != null)
            {
                title = hovered.ShortName;
                bool alreadyActive = string.Equals(hovered.Id, _activeBrowserId, StringComparison.OrdinalIgnoreCase);
                subtitle = alreadyActive ? "当前默认" : "松开切换";
                subtitleColor = alreadyActive
                    ? Color.FromArgb(235, 52, 211, 153)
                    : Color.FromArgb(235, 110, 200, 255);
            }
            else
            {
                BrowserInfo active = FindActiveBrowser();
                title = active != null ? active.ShortName : "默认浏览器";
                subtitle = "移动选择";
                subtitleColor = Color.FromArgb(175, 196, 208, 226);
            }

            float textBoxW = hubR * 1.82f;
            using (Font titleFont = new Font("Microsoft YaHei UI", 12.0f * _dpiScale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font subFont = new Font("Microsoft YaHei UI", 9.8f * _dpiScale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush titleBrush = new SolidBrush(Color.FromArgb(248, 248, 252, 255)))
            using (SolidBrush subBrush = new SolidBrush(subtitleColor))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;

                RectangleF titleRect = new RectangleF(cx - textBoxW * 0.5f, cy - 18.0f * _dpiScale, textBoxW, 20.0f * _dpiScale);
                RectangleF subRect = new RectangleF(cx - textBoxW * 0.5f, cy + 4.0f * _dpiScale, textBoxW, 16.0f * _dpiScale);
                g.DrawString(title, titleFont, titleBrush, titleRect, sf);
                g.DrawString(subtitle, subFont, subBrush, subRect, sf);
            }
        }

        private BrowserInfo FindActiveBrowser()
        {
            for (int i = 0; i < _browsers.Count; i++)
            {
                if (string.Equals(_browsers[i].Id, _activeBrowserId, StringComparison.OrdinalIgnoreCase))
                {
                    return _browsers[i];
                }
            }
            return null;
        }

        private static GraphicsPath CreateSectorPath(
            float cx,
            float cy,
            float innerR,
            float outerR,
            float startDeg,
            float sweepDeg)
        {
            GraphicsPath path = new GraphicsPath();
            RectangleF outerRect = new RectangleF(cx - outerR, cy - outerR, outerR * 2.0f, outerR * 2.0f);
            RectangleF innerRect = new RectangleF(cx - innerR, cy - innerR, innerR * 2.0f, innerR * 2.0f);
            path.AddArc(outerRect, startDeg, sweepDeg);
            path.AddArc(innerRect, startDeg + sweepDeg, -sweepDeg);
            path.CloseFigure();
            return path;
        }

        private void PresentLayeredBitmap(Bitmap bitmap, byte opacity)
        {
            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr memDc = NativeMethods.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;

            try
            {
                hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                oldBitmap = NativeMethods.SelectObject(memDc, hBitmap);

                NativeMethods.SIZE size = new NativeMethods.SIZE(bitmap.Width, bitmap.Height);
                NativeMethods.POINT ptSrc = new NativeMethods.POINT(0, 0);
                NativeMethods.POINT ptDst = new NativeMethods.POINT(
                    _screenCenterX - bitmap.Width / 2,
                    _screenCenterY - bitmap.Height / 2);

                NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION();
                blend.BlendOp = NativeMethods.AC_SRC_OVER;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = opacity;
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
                if (oldBitmap != IntPtr.Zero)
                {
                    NativeMethods.SelectObject(memDc, oldBitmap);
                }
                if (hBitmap != IntPtr.Zero)
                {
                    NativeMethods.DeleteObject(hBitmap);
                }
                NativeMethods.DeleteDC(memDc);
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animTimer.Stop();
                _animTimer.Dispose();
                if (_backBuffer != null)
                {
                    _backBuffer.Dispose();
                    _backBuffer = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
