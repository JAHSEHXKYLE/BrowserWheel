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
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float pad = size * 0.06f;
                float outerDiam = size - pad * 2.0f;
                float cx = size * 0.5f;
                float cy = size * 0.5f;
                float outerR = outerDiam * 0.5f;
                float innerR = outerR * 0.42f;

                // Soft dark glass circular base
                using (GraphicsPath bgPath = new GraphicsPath())
                {
                    bgPath.AddEllipse(pad, pad, outerDiam, outerDiam);
                    using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                        new PointF(0, 0),
                        new PointF(size, size),
                        Color.FromArgb(255, 28, 36, 54),
                        Color.FromArgb(255, 14, 18, 28)))
                    {
                        g.FillPath(bgBrush, bgPath);
                    }
                }

                // 4 vibrant radial wheel segments (representing multi-browser wheel)
                Color[] segColors = new Color[]
                {
                    Color.FromArgb(255, 66, 165, 255),  // Sky blue
                    Color.FromArgb(255, 52, 211, 153),  // Emerald
                    Color.FromArgb(255, 251, 191, 36),  // Amber
                    Color.FromArgb(255, 244, 114, 182)  // Rose
                };

                float ringOuter = outerR * 0.86f;
                float ringInner = outerR * 0.50f;
                float gapDeg = 10.0f;
                float sweepDeg = 90.0f - gapDeg;

                for (int i = 0; i < 4; i++)
                {
                    float startDeg = -135.0f + i * 90.0f + gapDeg * 0.5f;
                    using (GraphicsPath seg = CreateArcSectorPath(cx, cy, ringInner, ringOuter, startDeg, sweepDeg))
                    using (SolidBrush segBrush = new SolidBrush(segColors[i]))
                    {
                        g.FillPath(segBrush, seg);
                    }
                }

                // Center pointer hub
                using (SolidBrush hubBrush = new SolidBrush(Color.FromArgb(255, 245, 248, 255)))
                {
                    float dotR = innerR * 0.52f;
                    g.FillEllipse(hubBrush, cx - dotR, cy - dotR, dotR * 2.0f, dotR * 2.0f);
                }

                // Outer crisp rim
                using (Pen rimPen = new Pen(Color.FromArgb(140, 255, 255, 255), Math.Max(1.0f, size * 0.03f)))
                {
                    g.DrawEllipse(rimPen, pad + 0.5f, pad + 0.5f, outerDiam - 1.0f, outerDiam - 1.0f);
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
                g.Clear(Color.Transparent);

                // Draw browser icon nicely filling tray slot
                g.DrawImage(browserBitmap, new Rectangle(1, 1, 30, 30));

                // Draw tiny subtle wheel indicator dot in bottom-right corner
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, 16, 20, 30)))
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(255, 66, 165, 255)))
                {
                    g.FillEllipse(bg, 20, 20, 11, 11);
                    g.FillEllipse(dot, 22, 22, 7, 7);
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

        private static GraphicsPath CreateArcSectorPath(float cx, float cy, float innerR, float outerR, float startDeg, float sweepDeg)
        {
            GraphicsPath path = new GraphicsPath();
            RectangleF outerRect = new RectangleF(cx - outerR, cy - outerR, outerR * 2.0f, outerR * 2.0f);
            RectangleF innerRect = new RectangleF(cx - innerR, cy - innerR, innerR * 2.0f, innerR * 2.0f);
            path.AddArc(outerRect, startDeg, sweepDeg);
            path.AddArc(innerRect, startDeg + sweepDeg, -sweepDeg);
            path.CloseFigure();
            return path;
        }
    }
}
