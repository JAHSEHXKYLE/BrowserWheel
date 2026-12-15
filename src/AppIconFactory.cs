using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace BrowserWheel
{
    internal static class AppIconFactory
    {
        public static Bitmap RenderAppLogoBitmap(int size)
        {
            if (size <= 0)
            {
                size = 64;
            }

            // Render at >= 2x supersampled resolution for razor-sharp anti-aliasing across 16px–256px
            int renderSize = size < 128 ? Math.Max(size * 2, 128) : (size <= 256 ? size * 2 : size);
            bool simplifyMicroDetails = (size <= 24);

            using (Bitmap hiRes = RenderLogoHiRes(renderSize, simplifyMicroDetails))
            {
                if (renderSize == size)
                {
                    return (Bitmap)hiRes.Clone();
                }

                Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(dst))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(
                            hiRes,
                            new Rectangle(0, 0, size, size),
                            0, 0, renderSize, renderSize,
                            GraphicsUnit.Pixel,
                            ia);
                    }
                }
                return dst;
            }
        }

        private static Bitmap RenderLogoHiRes(int s, bool compactMode)
        {
            Bitmap bmp = new Bitmap(s, s, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float pad = s * (compactMode ? 0.040f : 0.055f);
                float outer = s - pad * 2.0f;
                float squircleR = outer * 0.245f;
                RectangleF cardRect = new RectangleF(pad, pad, outer, outer);

                // 1. Soft grounded drop shadow beneath the Fluent squircle container
                if (!compactMode)
                {
                    for (int layer = 4; layer >= 1; layer--)
                    {
                        float spread = layer * s * 0.0065f;
                        float offsetY = layer * s * 0.0080f;
                        RectangleF sr = new RectangleF(
                            cardRect.X - spread * 0.5f,
                            cardRect.Y + offsetY,
                            cardRect.Width + spread,
                            cardRect.Height + spread * 0.4f);
                        using (GraphicsPath sp = CreateRoundedRectPath(sr, squircleR + spread * 0.5f))
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(20 - layer * 3, 6, 10, 20)))
                        {
                            g.FillPath(sb, sp);
                        }
                    }
                }

                // 2. Deep midnight-indigo Fluent glass squircle body
                using (GraphicsPath cardPath = CreateRoundedRectPath(cardRect, squircleR))
                {
                    using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                        new PointF(cardRect.Left - 2.0f, cardRect.Top - 2.0f),
                        new PointF(cardRect.Right + 2.0f, cardRect.Bottom + 2.0f),
                        Color.FromArgb(255, 28, 41, 70),
                        Color.FromArgb(255, 10, 15, 29)))
                    {
                        bgBrush.WrapMode = WrapMode.TileFlipXY;
                        g.FillPath(bgBrush, cardPath);
                    }

                    GraphicsState clipState = g.Save();
                    try
                    {
                        g.SetClip(cardPath, CombineMode.Replace);

                        // Subtle ambient sky-blue radial aura behind the wheel
                        float auraR = outer * 0.56f;
                        float cx0 = s * 0.5f;
                        float cy0 = s * 0.46f;
                        using (GraphicsPath auraPath = new GraphicsPath())
                        {
                            auraPath.AddEllipse(cx0 - auraR, cy0 - auraR, auraR * 2.0f, auraR * 2.0f);
                            using (PathGradientBrush pgb = new PathGradientBrush(auraPath))
                            {
                                pgb.CenterColor = Color.FromArgb(62, 56, 189, 248);
                                pgb.SurroundColors = new Color[] { Color.FromArgb(0, 56, 189, 248) };
                                g.FillPath(pgb, auraPath);
                            }
                        }

                        // Smooth glass specular sheen across container (3-stop ColorBlend avoids any mid-card band)
                        using (LinearGradientBrush topSheen = new LinearGradientBrush(
                            new PointF(cardRect.Left, cardRect.Top - 2.0f),
                            new PointF(cardRect.Left, cardRect.Bottom + 2.0f),
                            Color.FromArgb(26, 255, 255, 255),
                            Color.FromArgb(0, 255, 255, 255)))
                        {
                            ColorBlend cb = new ColorBlend(3);
                            cb.Colors = new Color[]
                            {
                                Color.FromArgb(26, 255, 255, 255),
                                Color.FromArgb(6, 255, 255, 255),
                                Color.FromArgb(0, 255, 255, 255)
                            };
                            cb.Positions = new float[] { 0.0f, 0.48f, 1.0f };
                            topSheen.InterpolationColors = cb;
                            topSheen.WrapMode = WrapMode.TileFlipXY;
                            g.FillPath(topSheen, cardPath);
                        }
                    }
                    finally
                    {
                        g.Restore(clipState);
                    }

                    // Crisp glass border rim
                    using (LinearGradientBrush rimBrush = new LinearGradientBrush(
                        new PointF(cardRect.Left - 2.0f, cardRect.Top - 2.0f),
                        new PointF(cardRect.Right + 2.0f, cardRect.Bottom + 2.0f),
                        Color.FromArgb(110, 255, 255, 255),
                        Color.FromArgb(30, 148, 163, 184)))
                    using (Pen rimPen = new Pen(rimBrush, Math.Max(1.5f, s * 0.014f)))
                    {
                        rimBrush.WrapMode = WrapMode.TileFlipXY;
                        rimPen.LineJoin = LineJoin.Round;
                        g.DrawPath(rimPen, cardPath);
                    }
                }

                // 3. Signature 4-Petal Rounded Radial Wheel (directly echoing BrowserWheel's UI)
                float cx = s * 0.5f;
                float cy = s * 0.506f; // Balanced optical center with subtle top-petal lift
                float innerR = s * (compactMode ? 0.168f : 0.178f);
                float baseOuterR = s * (compactMode ? 0.378f : 0.362f);
                float activeOuterR = s * (compactMode ? 0.400f : 0.390f);
                float gapPx = s * (compactMode ? 0.050f : 0.044f);
                float cornerR = s * (compactMode ? 0.046f : 0.052f);

                // Top (0: Active Luminous Azure), Right (1: Emerald Mint), Bottom (2: Indigo Violet), Left (3: Solar Amber)
                Color[] gradStart = new Color[]
                {
                    Color.FromArgb(255, 76, 209, 255),  // Top active bright cyan-sky
                    Color.FromArgb(255, 52, 211, 153),  // Right emerald
                    Color.FromArgb(255, 167, 139, 250), // Bottom lavender-violet
                    Color.FromArgb(255, 251, 191, 36)   // Left solar amber
                };
                Color[] gradEnd = new Color[]
                {
                    Color.FromArgb(255, 37, 99, 235),   // Top active deep royal blue
                    Color.FromArgb(255, 13, 148, 136),  // Right teal
                    Color.FromArgb(255, 99, 102, 241),  // Bottom indigo
                    Color.FromArgb(255, 249, 115, 22)   // Left tangerine coral
                };

                // Soft bloom halo behind the lifted active Top petal
                float topGlowR = s * 0.25f;
                using (GraphicsPath glowPath = new GraphicsPath())
                {
                    glowPath.AddEllipse(cx - topGlowR, (cy - activeOuterR * 0.72f) - topGlowR * 0.65f, topGlowR * 2.0f, topGlowR * 1.3f);
                    using (PathGradientBrush pgb = new PathGradientBrush(glowPath))
                    {
                        pgb.CenterColor = Color.FromArgb(92, 56, 189, 248);
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, 56, 189, 248) };
                        g.FillPath(pgb, glowPath);
                    }
                }

                // Draw non-active petals first, then active Top petal on top
                int[] drawOrder = new int[] { 1, 2, 3, 0 };
                for (int k = 0; k < drawOrder.Length; k++)
                {
                    int i = drawOrder[k];
                    bool isActive = (i == 0);
                    float startDeg = -135.0f + i * 90.0f;
                    float sweepDeg = 90.0f;
                    float petalInnerR = isActive ? (innerR + s * 0.008f) : (innerR + s * 0.012f);
                    float petalOuterR = isActive ? activeOuterR : baseOuterR;

                    using (GraphicsPath petal = RadialGeometry.CreateRoundedSectorPath(
                        cx, cy, petalInnerR, petalOuterR,
                        startDeg, sweepDeg,
                        gapPx, cornerR))
                    {
                        // Subtle shadow under each petal for layered floating feel
                        if (!compactMode)
                        {
                            GraphicsState st = g.Save();
                            try
                            {
                                g.TranslateTransform(0.0f, s * 0.014f);
                                using (SolidBrush sh = new SolidBrush(Color.FromArgb(isActive ? 78 : 55, 4, 8, 18)))
                                {
                                    g.FillPath(sh, petal);
                                }
                            }
                            finally
                            {
                                g.Restore(st);
                            }
                        }

                        // Vibrant multi-tone directional gradient fill (padded bounds prevent GDI+ wrap seam)
                        RectangleF pb = petal.GetBounds();
                        using (LinearGradientBrush fill = new LinearGradientBrush(
                            new PointF(pb.Left - 2.0f, pb.Top - 2.0f),
                            new PointF(pb.Right + 2.0f, pb.Bottom + 2.0f),
                            gradStart[i],
                            gradEnd[i]))
                        {
                            fill.WrapMode = WrapMode.TileFlipXY;
                            g.FillPath(fill, petal);
                        }

                        // Glass top specular highlight inside each petal
                        GraphicsState clipP = g.Save();
                        try
                        {
                            g.SetClip(petal, CombineMode.Replace);
                            using (LinearGradientBrush sheen = new LinearGradientBrush(
                                new PointF(pb.Left, pb.Top - 2.0f),
                                new PointF(pb.Left, pb.Bottom + 2.0f),
                                Color.FromArgb(isActive ? 88 : 48, 255, 255, 255),
                                Color.FromArgb(0, 255, 255, 255)))
                            {
                                sheen.WrapMode = WrapMode.TileFlipXY;
                                g.FillRectangle(sheen, pb);
                            }
                        }
                        finally
                        {
                            g.Restore(clipP);
                        }

                        // Crisp luminous petal contour
                        using (Pen edgePen = new Pen(
                            Color.FromArgb(isActive ? 190 : 75, 255, 255, 255),
                            Math.Max(1.2f, s * (isActive ? 0.011f : 0.007f))))
                        {
                            edgePen.LineJoin = LineJoin.Round;
                            g.DrawPath(edgePen, petal);
                        }
                    }
                }

                // 4. Center Pearl-Glass Compass Hub with Directional Pointer Chevron aiming at active Top petal
                float hubR = innerR - s * (compactMode ? 0.014f : 0.020f);

                // Soft shadow beneath center hub
                if (!compactMode)
                {
                    using (SolidBrush hubShadow = new SolidBrush(Color.FromArgb(95, 5, 9, 20)))
                    {
                        float shOff = s * 0.014f;
                        g.FillEllipse(hubShadow, cx - hubR, cy - hubR + shOff, hubR * 2.0f, hubR * 2.0f);
                    }
                }

                // Directional pointer chevron on top edge of center hub pointing to active Top petal
                float tipY = cy - hubR - s * (compactMode ? 0.044f : 0.036f);
                float baseY = cy - hubR + s * 0.016f;
                float halfTriW = hubR * (compactMode ? 0.42f : 0.36f);
                PointF[] chevron = new PointF[]
                {
                    new PointF(cx, tipY),
                    new PointF(cx - halfTriW, baseY),
                    new PointF(cx + halfTriW, baseY)
                };
                using (LinearGradientBrush chevBrush = new LinearGradientBrush(
                    new PointF(cx, tipY),
                    new PointF(cx, baseY),
                    Color.FromArgb(255, 125, 226, 255),
                    Color.FromArgb(255, 56, 189, 248)))
                {
                    g.FillPolygon(chevBrush, chevron);
                }

                // Luminous pearl-white center hub body
                using (GraphicsPath hubPath = new GraphicsPath())
                {
                    hubPath.AddEllipse(cx - hubR, cy - hubR, hubR * 2.0f, hubR * 2.0f);
                    using (LinearGradientBrush hubFill = new LinearGradientBrush(
                        new PointF(cx - hubR - 2.0f, cy - hubR - 2.0f),
                        new PointF(cx + hubR + 2.0f, cy + hubR + 2.0f),
                        Color.FromArgb(255, 255, 255, 255),
                        Color.FromArgb(255, 218, 230, 248)))
                    {
                        hubFill.WrapMode = WrapMode.TileFlipXY;
                        g.FillPath(hubFill, hubPath);
                    }

                    using (Pen hubRim = new Pen(Color.FromArgb(225, 56, 189, 248), Math.Max(1.4f, s * 0.012f)))
                    {
                        g.DrawPath(hubRim, hubPath);
                    }
                }

                // Sculpted upward navigation / selector arrow inside the center hub (reads as radial browser switcher, never an eyeball)
                float arrowH = hubR * (compactMode ? 1.12f : 1.04f);
                float arrowW = hubR * (compactMode ? 0.96f : 0.88f);
                float aTopY = cy - arrowH * 0.56f;
                float aBotY = cy + arrowH * 0.46f;
                float aNotchY = cy + arrowH * 0.16f;

                PointF[] arrowPts = new PointF[]
                {
                    new PointF(cx, aTopY),
                    new PointF(cx + arrowW * 0.5f, aBotY),
                    new PointF(cx, aNotchY),
                    new PointF(cx - arrowW * 0.5f, aBotY)
                };

                using (GraphicsPath arrowPath = new GraphicsPath())
                {
                    arrowPath.AddPolygon(arrowPts);
                    using (LinearGradientBrush arrowBrush = new LinearGradientBrush(
                        new PointF(cx - arrowW, aTopY - 2.0f),
                        new PointF(cx + arrowW, aBotY + 2.0f),
                        Color.FromArgb(255, 56, 189, 248),
                        Color.FromArgb(255, 29, 78, 216)))
                    {
                        arrowBrush.WrapMode = WrapMode.TileFlipXY;
                        g.FillPath(arrowBrush, arrowPath);
                    }

                    // Crisp two-tone facet shading on the right half of the arrow for 3D compass polish
                    if (!compactMode)
                    {
                        PointF[] rightFacet = new PointF[]
                        {
                            new PointF(cx, aTopY),
                            new PointF(cx + arrowW * 0.5f, aBotY),
                            new PointF(cx, aNotchY)
                        };
                        using (SolidBrush facetShade = new SolidBrush(Color.FromArgb(46, 15, 23, 42)))
                        {
                            g.FillPolygon(facetShade, rightFacet);
                        }
                    }

                    using (Pen arrowJoin = new Pen(Color.FromArgb(220, 37, 99, 235), Math.Max(0.8f, s * 0.004f)))
                    {
                        arrowJoin.LineJoin = LineJoin.Round;
                        g.DrawPath(arrowJoin, arrowPath);
                    }
                }
            }
            return bmp;
        }

        public static Icon CreateDefaultTrayIcon()
        {
            using (Bitmap bmp = RenderAppLogoBitmap(32))
            {
                return CreateIconFromBitmap(bmp);
            }
        }

        public static Icon CreateIconFromBitmap(Bitmap source)
        {
            if (source == null)
            {
                return SystemIcons.Application;
            }

            IntPtr hIcon = source.GetHicon();
            try
            {
                using (Icon temp = Icon.FromHandle(hIcon))
                {
                    return (Icon)temp.Clone();
                }
            }
            finally
            {
                NativeMethods.DestroyIcon(hIcon);
            }
        }

        public static Icon CreateBrowserTrayIcon(Bitmap browserBitmap)
        {
            if (browserBitmap == null)
            {
                return CreateDefaultTrayIcon();
            }

            using (Bitmap canvas = new Bitmap(32, 32, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                // Draw browser icon nicely filling tray slot
                g.DrawImage(browserBitmap, new Rectangle(1, 1, 30, 30));

                // Draw refined wheel indicator badge in bottom-right corner
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(245, 15, 23, 42)))
                using (Pen whiteRim = new Pen(Color.FromArgb(215, 255, 255, 255), 1.0f))
                using (LinearGradientBrush dot = new LinearGradientBrush(
                    new Point(20, 20),
                    new Point(31, 31),
                    Color.FromArgb(255, 56, 189, 248),
                    Color.FromArgb(255, 37, 99, 235)))
                {
                    g.FillEllipse(bg, 19.5f, 19.5f, 11.5f, 11.5f);
                    g.FillEllipse(dot, 21.5f, 21.5f, 7.5f, 7.5f);
                    g.DrawEllipse(whiteRim, 19.8f, 19.8f, 11.0f, 11.0f);
                }

                return CreateIconFromBitmap(canvas);
            }
        }

        public static Bitmap CreateFallbackBrowserBitmap(string browserName, int size)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                int hash = string.IsNullOrEmpty(browserName) ? 0 : Math.Abs(browserName.GetHashCode());
                Color[] palette = new Color[]
                {
                    Color.FromArgb(255, 59, 130, 246),
                    Color.FromArgb(255, 16, 185, 129),
                    Color.FromArgb(255, 245, 158, 11),
                    Color.FromArgb(255, 236, 72, 153),
                    Color.FromArgb(255, 139, 92, 246),
                    Color.FromArgb(255, 6, 182, 212)
                };
                Color accent = palette[hash % palette.Length];

                float pad = size * 0.08f;
                float diam = size - pad * 2.0f;
                using (SolidBrush brush = new SolidBrush(accent))
                {
                    g.FillEllipse(brush, pad, pad, diam, diam);
                }

                string letter = "?";
                if (!string.IsNullOrEmpty(browserName))
                {
                    string trimmed = browserName.Trim();
                    if (trimmed.Length > 0)
                    {
                        letter = trimmed.Substring(0, 1).ToUpperInvariant();
                    }
                }

                using (Font font = new Font("Segoe UI", size * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush textBrush = new SolidBrush(Color.White))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(letter, font, textBrush, new RectangleF(0, 0, size, size), sf);
                }
            }
            return bmp;
        }

        public static void SaveMultiSizeIco(string outputPath)
        {
            int[] sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
            byte[][] pngChunks = new byte[sizes.Length][];

            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap bmp = RenderAppLogoBitmap(sizes[i]))
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    pngChunks[i] = ms.ToArray();
                }
            }

            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (FileStream fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                // ICONDIR
                bw.Write((ushort)0); // reserved
                bw.Write((ushort)1); // type = 1 (icon)
                bw.Write((ushort)sizes.Length);

                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int s = sizes[i];
                    bw.Write((byte)(s >= 256 ? 0 : s)); // width
                    bw.Write((byte)(s >= 256 ? 0 : s)); // height
                    bw.Write((byte)0);                  // color count
                    bw.Write((byte)0);                  // reserved
                    bw.Write((ushort)1);                // planes
                    bw.Write((ushort)32);               // bit count
                    bw.Write((uint)pngChunks[i].Length);
                    bw.Write((uint)offset);
                    offset += pngChunks[i].Length;
                }

                for (int i = 0; i < sizes.Length; i++)
                {
                    bw.Write(pngChunks[i]);
                }
            }
        }

        private static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
        {
            float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) * 0.5f);
            float d = r * 2.0f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(rect.Left, rect.Top, d, d, 180.0f, 90.0f);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270.0f, 90.0f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0.0f, 90.0f);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90.0f, 90.0f);
            path.CloseFigure();
            return path;
        }
    }
}
