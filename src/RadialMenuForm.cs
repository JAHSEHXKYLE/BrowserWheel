using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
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

        /// <summary>
        /// Builds a G1-tangent-continuous rounded annular sector path with uniform parallel pixel gap
        /// between adjacent sectors and smooth circular fillets at all 4 corners (inner + outer).
        /// </summary>
        public static GraphicsPath CreateRoundedSectorPath(
            float cx,
            float cy,
            float innerR,
            float outerR,
            float startDeg,
            float sweepDeg,
            float gapPx,
            float cornerRadius)
        {
            GraphicsPath path = new GraphicsPath();
            if (sweepDeg >= 359.0f)
            {
                path.AddEllipse(cx - outerR, cy - outerR, outerR * 2.0f, outerR * 2.0f);
                path.AddEllipse(cx - innerR, cy - innerR, innerR * 2.0f, innerR * 2.0f);
                return path;
            }

            double theta0 = startDeg * Math.PI / 180.0;
            double sweepRad = sweepDeg * Math.PI / 180.0;
            double theta1 = theta0 + sweepRad;
            double halfGap = Math.Max(0.5, gapPx * 0.5);

            // Clamp halfGap & cornerRadius so inner arc always has clean positive span even with many browsers
            double maxInnerHalfChord = (innerR + 1.0) * Math.Sin(Math.Min(Math.PI * 0.44, sweepRad * 0.42));
            if (halfGap > maxInnerHalfChord * 0.40)
            {
                halfGap = Math.Max(0.5, maxInnerHalfChord * 0.40);
            }

            double r = Math.Max(1.0, cornerRadius);
            double maxRadialR = (outerR - innerR) * 0.36;
            if (r > maxRadialR) r = maxRadialR;

            // Ensure 2 * asin((halfGap + r) / (innerR + r)) <= sweepRad * 0.84
            double maxSin = Math.Sin(Math.Min(Math.PI * 0.45, sweepRad * 0.42));
            if (maxSin < 0.999)
            {
                double maxRForInner = (innerR * maxSin - halfGap) / (1.0 - maxSin);
                if (maxRForInner < r)
                {
                    r = Math.Max(1.0, maxRForInner);
                }
            }

            double ratioOut = ClampUnit((halfGap + r) / Math.Max(1.0, outerR - r));
            double ratioIn = ClampUnit((halfGap + r) / Math.Max(1.0, innerR + r));
            double dOut = Math.Asin(ratioOut);
            double dIn = Math.Asin(ratioIn);

            double alphaOS = theta0 + dOut;
            double alphaOE = theta1 - dOut;
            double alphaIE = theta1 - dIn;
            double alphaIS = theta0 + dIn;

            // Fallback to sharp-cornered sector if geometry is extreme
            if (alphaOE <= alphaOS + 0.005 || alphaIE <= alphaIS + 0.005)
            {
                double fallbackGapDeg = (gapPx / Math.Max(1.0, (innerR + outerR) * 0.5)) * 180.0 / Math.PI;
                float sDeg = startDeg + (float)(fallbackGapDeg * 0.5);
                float swDeg = Math.Max(1.0f, sweepDeg - (float)fallbackGapDeg);
                path.AddArc(cx - outerR, cy - outerR, outerR * 2.0f, outerR * 2.0f, sDeg, swDeg);
                path.AddArc(cx - innerR, cy - innerR, innerR * 2.0f, innerR * 2.0f, sDeg + swDeg, -swDeg);
                path.CloseFigure();
                return path;
            }

            // 4 fillet circle centers
            float cosX = cx + (float)((outerR - r) * Math.Cos(alphaOS));
            float cosY = cy + (float)((outerR - r) * Math.Sin(alphaOS));

            float coeX = cx + (float)((outerR - r) * Math.Cos(alphaOE));
            float coeY = cy + (float)((outerR - r) * Math.Sin(alphaOE));

            float cieX = cx + (float)((innerR + r) * Math.Cos(alphaIE));
            float cieY = cy + (float)((innerR + r) * Math.Sin(alphaIE));

            float cisX = cx + (float)((innerR + r) * Math.Cos(alphaIS));
            float cisY = cy + (float)((innerR + r) * Math.Sin(alphaIS));

            float rf = (float)r;
            float rd = rf * 2.0f;

            float degTheta0 = startDeg;
            float degTheta1 = startDeg + sweepDeg;
            float degAlphaOS = (float)(alphaOS * 180.0 / Math.PI);
            float degAlphaOE = (float)(alphaOE * 180.0 / Math.PI);
            float degAlphaIE = (float)(alphaIE * 180.0 / Math.PI);
            float degAlphaIS = (float)(alphaIS * 180.0 / Math.PI);

            // 1. Outer-Start fillet: from start-wall normal (theta0 - 90) clockwise to alphaOS
            float osStart = degTheta0 - 90.0f;
            float osSweep = NormalizePositiveSweep(osStart, degAlphaOS);
            path.AddArc(cosX - rf, cosY - rf, rd, rd, osStart, osSweep);

            // 2. Outer arc: from alphaOS clockwise to alphaOE
            float outerSweep = degAlphaOE - degAlphaOS;
            path.AddArc(cx - outerR, cy - outerR, outerR * 2.0f, outerR * 2.0f, degAlphaOS, outerSweep);

            // 3. Outer-End fillet: from alphaOE clockwise to end-wall normal (theta1 + 90)
            float oeEnd = degTheta1 + 90.0f;
            float oeSweep = NormalizePositiveSweep(degAlphaOE, oeEnd);
            path.AddArc(coeX - rf, coeY - rf, rd, rd, degAlphaOE, oeSweep);

            // 4. Inner-End fillet (connects via straight end wall automatically):
            //    from end-wall normal (theta1 + 90) clockwise to inward normal (alphaIE + 180)
            float ieStart = degTheta1 + 90.0f;
            float ieEnd = degAlphaIE + 180.0f;
            float ieSweep = NormalizePositiveSweep(ieStart, ieEnd);
            path.AddArc(cieX - rf, cieY - rf, rd, rd, ieStart, ieSweep);

            // 5. Inner arc: from alphaIE counter-clockwise back to alphaIS
            float innerSweep = degAlphaIS - degAlphaIE; // negative
            path.AddArc(cx - innerR, cy - innerR, innerR * 2.0f, innerR * 2.0f, degAlphaIE, innerSweep);

            // 6. Inner-Start fillet: from inward normal (alphaIS + 180) clockwise to start-wall normal (theta0 - 90)
            float isStart = degAlphaIS + 180.0f;
            float isEnd = degTheta0 - 90.0f;
            float isSweep = NormalizePositiveSweep(isStart, isEnd);
            path.AddArc(cisX - rf, cisY - rf, rd, rd, isStart, isSweep);

            // 7. Closes straight start wall cleanly back to Outer-Start fillet tangent
            path.CloseFigure();
            return path;
        }

        private static double ClampUnit(double value)
        {
            if (value < 0.0) return 0.0;
            if (value > 0.995) return 0.995;
            return value;
        }

        private static float NormalizePositiveSweep(float fromDeg, float toDeg)
        {
            float delta = (toDeg - fromDeg) % 360.0f;
            if (delta < 0.0f)
            {
                delta += 360.0f;
            }
            return delta;
        }
    }

    internal static class FrostedGlassBackdrop
    {
        /// <summary>
        /// Captures the live screen rectangle behind the radial menu and produces a silky
        /// Gaussian-like frosted glass blur bitmap in ~2ms using 3-pass separable box blur.
        /// </summary>
        public static Bitmap CaptureBlurredRegion(int screenLeft, int screenTop, int width, int height, float dpiScale)
        {
            if (width <= 0 || height <= 0)
            {
                return null;
            }

            Bitmap raw = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            try
            {
                using (Graphics g = Graphics.FromImage(raw))
                {
                    IntPtr dstDc = g.GetHdc();
                    try
                    {
                        NativeMethods.BitBlt(dstDc, 0, 0, width, height, screenDc, screenLeft, screenTop, NativeMethods.SRCCOPY);
                    }
                    finally
                    {
                        g.ReleaseHdc(dstDc);
                    }
                }
            }
            catch
            {
                raw.Dispose();
                return null;
            }
            finally
            {
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }

            try
            {
                return CreateBlurredCopy(raw, dpiScale);
            }
            finally
            {
                raw.Dispose();
            }
        }

        /// <summary>
        /// Applies a fast 2x-downscaled 3-pass separable box blur (equivalent to a smooth Gaussian
        /// frosted acrylic blur) and returns a full-size 32bpp blurred backdrop bitmap.
        /// </summary>
        public static Bitmap CreateBlurredCopy(Bitmap source, float dpiScale)
        {
            if (source == null) return null;

            int smallW = Math.Max(8, source.Width / 2);
            int smallH = Math.Max(8, source.Height / 2);
            int radius = Math.Max(4, (int)Math.Round(7.0f * dpiScale));

            using (Bitmap small = new Bitmap(smallW, smallH, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(source, new Rectangle(0, 0, smallW, smallH));
                }

                ApplyFastBoxBlur(small, radius, 3);

                Bitmap result = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(result))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(
                            small,
                            new Rectangle(0, 0, source.Width, source.Height),
                            0, 0, smallW, smallH,
                            GraphicsUnit.Pixel,
                            ia);
                    }
                }
                return result;
            }
        }

        private static void ApplyFastBoxBlur(Bitmap bmp, int radius, int passes)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            if (w <= 2 || h <= 2 || radius <= 0) return;

            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                int byteCount = stride * h;
                byte[] src = new byte[byteCount];
                byte[] tmp = new byte[byteCount];
                Marshal.Copy(data.Scan0, src, 0, byteCount);

                int div = radius * 2 + 1;
                for (int pass = 0; pass < passes; pass++)
                {
                    // Horizontal pass: src -> tmp
                    for (int y = 0; y < h; y++)
                    {
                        int rowOffset = y * stride;
                        int sumB = 0;
                        int sumG = 0;
                        int sumR = 0;

                        for (int k = -radius; k <= radius; k++)
                        {
                            int sx = k < 0 ? 0 : (k >= w ? w - 1 : k);
                            int idx = rowOffset + sx * 4;
                            sumB += src[idx];
                            sumG += src[idx + 1];
                            sumR += src[idx + 2];
                        }

                        for (int x = 0; x < w; x++)
                        {
                            int outIdx = rowOffset + x * 4;
                            tmp[outIdx] = (byte)(sumB / div);
                            tmp[outIdx + 1] = (byte)(sumG / div);
                            tmp[outIdx + 2] = (byte)(sumR / div);
                            tmp[outIdx + 3] = 255;

                            int remX = x - radius;
                            if (remX < 0) remX = 0;
                            int addX = x + radius + 1;
                            if (addX >= w) addX = w - 1;

                            int remIdx = rowOffset + remX * 4;
                            int addIdx = rowOffset + addX * 4;
                            sumB += src[addIdx] - src[remIdx];
                            sumG += src[addIdx + 1] - src[remIdx + 1];
                            sumR += src[addIdx + 2] - src[remIdx + 2];
                        }
                    }

                    // Vertical pass: tmp -> src
                    for (int x = 0; x < w; x++)
                    {
                        int colOffset = x * 4;
                        int sumB = 0;
                        int sumG = 0;
                        int sumR = 0;

                        for (int k = -radius; k <= radius; k++)
                        {
                            int sy = k < 0 ? 0 : (k >= h ? h - 1 : k);
                            int idx = sy * stride + colOffset;
                            sumB += tmp[idx];
                            sumG += tmp[idx + 1];
                            sumR += tmp[idx + 2];
                        }

                        for (int y = 0; y < h; y++)
                        {
                            int outIdx = y * stride + colOffset;
                            src[outIdx] = (byte)(sumB / div);
                            src[outIdx + 1] = (byte)(sumG / div);
                            src[outIdx + 2] = (byte)(sumR / div);
                            src[outIdx + 3] = 255;

                            int remY = y - radius;
                            if (remY < 0) remY = 0;
                            int addY = y + radius + 1;
                            if (addY >= h) addY = h - 1;

                            int remIdx = remY * stride + colOffset;
                            int addIdx = addY * stride + colOffset;
                            sumB += tmp[addIdx] - tmp[remIdx];
                            sumG += tmp[addIdx + 1] - tmp[remIdx + 1];
                            sumR += tmp[addIdx + 2] - tmp[remIdx + 2];
                        }
                    }
                }

                Marshal.Copy(src, 0, data.Scan0, byteCount);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
    }

    internal sealed class MipLevel
    {
        public readonly int Size;
        public readonly byte[] Bgra;

        public MipLevel(Bitmap bmp)
        {
            Size = bmp.Width;
            Bgra = new byte[Size * Size * 4];
            Rectangle rect = new Rectangle(0, 0, Size, Size);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                int rowBytes = Size * 4;
                for (int y = 0; y < Size; y++)
                {
                    IntPtr rowPtr = new IntPtr(data.Scan0.ToInt64() + y * stride);
                    Marshal.Copy(rowPtr, Bgra, y * rowBytes, rowBytes);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
    }

    /// <summary>
    /// GPU-style mipmapped trilinear sub-pixel icon blitter operating directly on 32bpp premultiplied ARGB
    /// buffers. Completely eliminates GDI+ DrawImage horizontal scanline quantization wobble during scaling.
    /// </summary>
    internal sealed class SubpixelIconSprite
    {
        public readonly int BaseVisibleSize;
        public readonly int PadPx;
        private readonly MipLevel[] _mips; // 0: full (152px), 1: half (76px), 2: quarter (38px)

        public SubpixelIconSprite(Bitmap sourceIcon, int padPx)
        {
            PadPx = padPx;
            BaseVisibleSize = sourceIcon.Width;
            int fullSize = sourceIcon.Width + padPx * 2;
            int halfSize = Math.Max(16, fullSize / 2);
            int quarterSize = Math.Max(8, halfSize / 2);

            _mips = new MipLevel[3];
            using (Bitmap mip0 = new Bitmap(fullSize, fullSize, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(mip0))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(sourceIcon, padPx, padPx, sourceIcon.Width, sourceIcon.Height);
                }
                _mips[0] = new MipLevel(mip0);

                using (Bitmap mip1 = DownsampleHalf(mip0, halfSize))
                {
                    _mips[1] = new MipLevel(mip1);
                    using (Bitmap mip2 = DownsampleHalf(mip1, quarterSize))
                    {
                        _mips[2] = new MipLevel(mip2);
                    }
                }
            }
        }

        private static Bitmap DownsampleHalf(Bitmap src, int targetSize)
        {
            Bitmap dst = new Bitmap(targetSize, targetSize, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src, 0, 0, targetSize, targetSize);
            }
            return dst;
        }

        public void BlitCentered(Bitmap destPArgb, double cx, double cy, double targetVisibleSize)
        {
            if (destPArgb == null || targetVisibleSize <= 0.5) return;

            double scale = targetVisibleSize / BaseVisibleSize;
            double totalDstSpan = _mips[0].Size * scale;
            double halfDstSpan = totalDstSpan * 0.5;

            int minX = Math.Max(0, (int)Math.Floor(cx - halfDstSpan) - 1);
            int maxX = Math.Min(destPArgb.Width - 1, (int)Math.Ceiling(cx + halfDstSpan) + 1);
            int minY = Math.Max(0, (int)Math.Floor(cy - halfDstSpan) - 1);
            int maxY = Math.Min(destPArgb.Height - 1, (int)Math.Ceiling(cy + halfDstSpan) + 1);
            if (minX > maxX || minY > maxY) return;

            // Choose continuous trilinear mip LOD from scale
            double lod = -Math.Log(scale) / Math.Log(2.0);
            if (lod < 0.0) lod = 0.0;
            if (lod > _mips.Length - 1) lod = _mips.Length - 1;

            int level0 = (int)Math.Floor(lod);
            int level1 = Math.Min(_mips.Length - 1, level0 + 1);
            double mipBlend = lod - level0;

            MipLevel m0 = _mips[level0];
            MipLevel m1 = _mips[level1];
            double invScale0 = (double)m0.Size / totalDstSpan;
            double invScale1 = (double)m1.Size / totalDstSpan;
            double center0 = m0.Size * 0.5 - 0.5;
            double center1 = m1.Size * 0.5 - 0.5;

            int regionW = maxX - minX + 1;
            int regionH = maxY - minY + 1;
            Rectangle lockRect = new Rectangle(minX, minY, regionW, regionH);
            BitmapData dstData = destPArgb.LockBits(lockRect, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                int stride = Math.Abs(dstData.Stride);
                int byteLen = stride * regionH;
                byte[] dstBuf = new byte[byteLen];
                Marshal.Copy(dstData.Scan0, dstBuf, 0, byteLen);

                bool useTrilinear = (level0 != level1) && (mipBlend > 0.001);
                double invMipBlend = 1.0 - mipBlend;

                for (int y = minY; y <= maxY; y++)
                {
                    double dy = (y + 0.5) - cy;
                    double v0 = center0 + dy * invScale0;
                    double v1 = center1 + dy * invScale1;
                    int rowOff = (y - minY) * stride;

                    for (int x = minX; x <= maxX; x++)
                    {
                        double dx = (x + 0.5) - cx;
                        double u0 = center0 + dx * invScale0;

                        double sb, sg, sr, sa;
                        SampleBilinear(m0, u0, v0, out sb, out sg, out sr, out sa);

                        if (useTrilinear)
                        {
                            double u1 = center1 + dx * invScale1;
                            double sb1, sg1, sr1, sa1;
                            SampleBilinear(m1, u1, v1, out sb1, out sg1, out sr1, out sa1);
                            sb = sb * invMipBlend + sb1 * mipBlend;
                            sg = sg * invMipBlend + sg1 * mipBlend;
                            sr = sr * invMipBlend + sr1 * mipBlend;
                            sa = sa * invMipBlend + sa1 * mipBlend;
                        }

                        if (sa <= 0.15) continue;

                        int pOff = rowOff + (x - minX) * 4;
                        double invSa = 1.0 - (sa / 255.0);
                        if (invSa < 0.0) invSa = 0.0;

                        double outB = sb + dstBuf[pOff] * invSa;
                        double outG = sg + dstBuf[pOff + 1] * invSa;
                        double outR = sr + dstBuf[pOff + 2] * invSa;
                        double outA = sa + dstBuf[pOff + 3] * invSa;

                        dstBuf[pOff] = ClampByte(outB);
                        dstBuf[pOff + 1] = ClampByte(outG);
                        dstBuf[pOff + 2] = ClampByte(outR);
                        dstBuf[pOff + 3] = ClampByte(outA);
                    }
                }

                Marshal.Copy(dstBuf, 0, dstData.Scan0, byteLen);
            }
            finally
            {
                destPArgb.UnlockBits(dstData);
            }
        }

        private static void SampleBilinear(MipLevel mip, double u, double v, out double b, out double g, out double r, out double a)
        {
            int size = mip.Size;
            if (u <= -1.0 || v <= -1.0 || u >= size || v >= size)
            {
                b = 0.0; g = 0.0; r = 0.0; a = 0.0;
                return;
            }

            int x0 = (int)Math.Floor(u);
            int y0 = (int)Math.Floor(v);
            double fx = u - x0;
            double fy = v - y0;
            double fx1 = 1.0 - fx;
            double fy1 = 1.0 - fy;

            int x1 = x0 + 1;
            int y1 = y0 + 1;

            double w00 = fx1 * fy1;
            double w10 = fx * fy1;
            double w01 = fx1 * fy;
            double w11 = fx * fy;

            b = 0.0; g = 0.0; r = 0.0; a = 0.0;
            byte[] data = mip.Bgra;

            if (x0 >= 0 && x0 < size && y0 >= 0 && y0 < size)
            {
                int i = (y0 * size + x0) * 4;
                b += data[i] * w00; g += data[i + 1] * w00; r += data[i + 2] * w00; a += data[i + 3] * w00;
            }
            if (x1 >= 0 && x1 < size && y0 >= 0 && y0 < size)
            {
                int i = (y0 * size + x1) * 4;
                b += data[i] * w10; g += data[i + 1] * w10; r += data[i + 2] * w10; a += data[i + 3] * w10;
            }
            if (x0 >= 0 && x0 < size && y1 >= 0 && y1 < size)
            {
                int i = (y1 * size + x0) * 4;
                b += data[i] * w01; g += data[i + 1] * w01; r += data[i + 2] * w01; a += data[i + 3] * w01;
            }
            if (x1 >= 0 && x1 < size && y1 >= 0 && y1 < size)
            {
                int i = (y1 * size + x1) * 4;
                b += data[i] * w11; g += data[i + 1] * w11; r += data[i + 2] * w11; a += data[i + 3] * w11;
            }
        }

        private static byte ClampByte(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)(v + 0.5);
        }
    }

    public sealed class RadialMenuForm : Form
    {
        private readonly Timer _animTimer;
        private readonly Timer _singleClickTimer;
        private readonly Stopwatch _frameWatch;
        private readonly Stopwatch _openWatch;
        private List<BrowserInfo> _browsers;
        private List<SubpixelIconSprite> _iconSprites;
        private Bitmap[] _cachedIconSources;
        private string _activeBrowserId;
        private HotkeyBinding _activeBinding;
        private float[] _hoverAnim;

        private int _hoveredIndex;
        private int _pendingClickIndex;
        private BrowserInfo _pendingClickBrowser;
        private double _pointerAngleDeg;
        private bool _hasPointerDirection;
        private bool _stickyMode;
        private bool _everHoveredSector;
        private bool _prevLeftDown;
        private bool _prevRightDown;
        private bool _prevEscDown;

        private float _dpiScale;
        private int _canvasSize;
        private float _innerRadius;
        private float _outerRadius;
        private float _iconOrbitRadius;
        private float _baseIconSize;
        private float _sectorGapPx;
        private float _sectorCornerRadius;

        private int _screenCenterX;
        private int _screenCenterY;
        private float _openProgress;
        private bool _isOpen;
        private bool _highResTimerActive;

        private Bitmap _backBuffer;
        private Bitmap _blurredBackdrop;

        private const int IconPadPx = 12;
        private const int QuickTapStickyThresholdMs = 260;

        public event EventHandler<BrowserInfo> BrowserSelectedByClick;
        public event EventHandler<BrowserInfo> BrowserDoubleClicked;
        public event EventHandler CancelledByRightClick;
        public event EventHandler<bool> HoverSelectionStateChanged;
        public event EventHandler<bool> StickyModeChanged;
        public event EventHandler FailsafeReleased;

        public bool IsMenuOpen
        {
            get { return _isOpen; }
        }

        public bool IsStickyMode
        {
            get { return _stickyMode; }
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
            _iconSprites = new List<SubpixelIconSprite>();
            _cachedIconSources = new Bitmap[0];
            _hoverAnim = new float[0];
            _hoveredIndex = -1;
            _pendingClickIndex = -1;
            _dpiScale = 1.0f;
            _activeBrowserId = string.Empty;
            _frameWatch = new Stopwatch();
            _openWatch = new Stopwatch();

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = false;
            Width = 10;
            Height = 10;

            _animTimer = new Timer();
            _animTimer.Interval = 10; // ~100 Hz smooth polling paired with timeBeginPeriod(1) while open
            _animTimer.Tick += OnAnimationTick;

            int dblMs = SystemInformation.DoubleClickTime;
            if (dblMs < 240) dblMs = 240;
            if (dblMs > 360) dblMs = 360;
            _singleClickTimer = new Timer();
            _singleClickTimer.Interval = dblMs;
            _singleClickTimer.Tick += OnSingleClickTimerTick;

            // Force handle creation early so ShowAtCursor is instantaneous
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

            UpdateHoverFromCursor();

            if (e.Button == MouseButtons.Right)
            {
                CancelPendingClick();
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
                    HandleSectorLeftClick(_hoveredIndex, hovered, e.Clicks >= 2);
                }
                else
                {
                    CancelPendingClick();
                    if (_stickyMode)
                    {
                        EventHandler cancel = CancelledByRightClick;
                        if (cancel != null)
                        {
                            cancel(this, EventArgs.Empty);
                        }
                    }
                }
            }
        }

        internal void HandleSectorLeftClick(int sectorIndex, BrowserInfo browser, bool systemReportedDoubleClick)
        {
            if (!_isOpen || browser == null || sectorIndex < 0)
            {
                return;
            }

            bool isSecondClickOnSameSector =
                (_singleClickTimer.Enabled && _pendingClickIndex == sectorIndex) ||
                systemReportedDoubleClick;

            if (isSecondClickOnSameSector)
            {
                CancelPendingClick();
                EventHandler<BrowserInfo> dblHandler = BrowserDoubleClicked;
                if (dblHandler != null)
                {
                    dblHandler(this, browser);
                }
                return;
            }

            // Defer single-click switch briefly so a follow-up click within DoubleClickTime launches the browser
            _singleClickTimer.Stop();
            _pendingClickIndex = sectorIndex;
            _pendingClickBrowser = browser;
            _singleClickTimer.Start();
            RenderAndPresent();
        }

        private void OnSingleClickTimerTick(object sender, EventArgs e)
        {
            _singleClickTimer.Stop();
            BrowserInfo chosen = _pendingClickBrowser;
            _pendingClickIndex = -1;
            _pendingClickBrowser = null;

            if (!_isOpen || chosen == null)
            {
                return;
            }

            EventHandler<BrowserInfo> handler = BrowserSelectedByClick;
            if (handler != null)
            {
                handler(this, chosen);
            }
        }

        private void CancelPendingClick()
        {
            _singleClickTimer.Stop();
            _pendingClickIndex = -1;
            _pendingClickBrowser = null;
        }

        public void ShowAtCursor(List<BrowserInfo> browsers, string activeBrowserId)
        {
            ShowAtCursor(browsers, activeBrowserId, null, false);
        }

        public void ShowAtCursor(List<BrowserInfo> browsers, string activeBrowserId, HotkeyBinding activeBinding, bool stickyMode)
        {
            _browsers = browsers ?? new List<BrowserInfo>();
            RebuildPaddedIconCache();
            _activeBrowserId = activeBrowserId ?? string.Empty;
            _activeBinding = activeBinding;
            _stickyMode = stickyMode || (activeBinding != null && !activeBinding.HasAnyModifier);
            _everHoveredSector = false;
            CancelPendingClick();
            _hoverAnim = new float[_browsers.Count];
            _hoveredIndex = -1;
            _hasPointerDirection = false;
            _openProgress = 0.35f;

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

            // Capture real desktop pixels behind the menu BEFORE showing window for authentic frosted glass blur
            DisposeBlurredBackdrop();
            _blurredBackdrop = FrostedGlassBackdrop.CaptureBlurredRegion(
                _screenCenterX - half,
                _screenCenterY - half,
                _canvasSize,
                _canvasSize,
                _dpiScale);

            _isOpen = true;
            _openWatch.Restart();
            _prevLeftDown = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_LBUTTON);
            _prevRightDown = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_RBUTTON);
            _prevEscDown = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_ESCAPE);

            NotifyHoverState(false);
            NotifyStickyState(_stickyMode);

            // Suppress Windows Alt-menu-bar activation in the foreground window (safe now because ShowAtCursor runs via BeginInvoke)
            if (!_stickyMode && (_activeBinding == null || _activeBinding.Alt))
            {
                NativeMethods.SendAltMaskKey();
            }

            EnableHighResTimer(true);
            _frameWatch.Restart();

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

        public bool TryEnterStickyModeIfQuickTap()
        {
            if (!_isOpen)
            {
                return false;
            }
            if (_stickyMode)
            {
                return true;
            }
            if (!_everHoveredSector && _hoveredIndex < 0 && _openWatch.ElapsedMilliseconds <= QuickTapStickyThresholdMs)
            {
                _stickyMode = true;
                NotifyStickyState(true);
                RenderAndPresent();
                return true;
            }
            return false;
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
            _stickyMode = false;
            _everHoveredSector = false;
            _activeBinding = null;
            CancelPendingClick();
            _animTimer.Stop();
            _frameWatch.Stop();
            _openWatch.Stop();
            EnableHighResTimer(false);
            _hoveredIndex = -1;
            NotifyHoverState(false);
            NotifyStickyState(false);
            NativeMethods.ShowWindow(Handle, NativeMethods.SW_HIDE);
            DisposeBlurredBackdrop();
        }

        private void EnableHighResTimer(bool enable)
        {
            try
            {
                if (enable && !_highResTimerActive)
                {
                    NativeMethods.timeBeginPeriod(1);
                    _highResTimerActive = true;
                }
                else if (!enable && _highResTimerActive)
                {
                    NativeMethods.timeEndPeriod(1);
                    _highResTimerActive = false;
                }
            }
            catch
            {
            }
        }

        private void RebuildPaddedIconCache()
        {
            bool cacheValid = _cachedIconSources != null &&
                              _cachedIconSources.Length == _browsers.Count &&
                              _iconSprites.Count == _browsers.Count;
            if (cacheValid)
            {
                for (int i = 0; i < _browsers.Count; i++)
                {
                    if (!object.ReferenceEquals(_cachedIconSources[i], _browsers[i].IconBitmap))
                    {
                        cacheValid = false;
                        break;
                    }
                }
            }
            if (cacheValid)
            {
                return;
            }

            DisposePaddedIcons();
            _cachedIconSources = new Bitmap[_browsers.Count];
            for (int i = 0; i < _browsers.Count; i++)
            {
                Bitmap src = _browsers[i].IconBitmap;
                _cachedIconSources[i] = src;
                if (src == null)
                {
                    _iconSprites.Add(null);
                    continue;
                }
                _iconSprites.Add(new SubpixelIconSprite(src, IconPadPx));
            }
        }

        private void DisposePaddedIcons()
        {
            _iconSprites.Clear();
            _cachedIconSources = new Bitmap[0];
        }

        private void DisposeBlurredBackdrop()
        {
            if (_blurredBackdrop != null)
            {
                _blurredBackdrop.Dispose();
                _blurredBackdrop = null;
            }
        }

        private void ComputeGeometry(int count, float scale)
        {
            float extraOuter = 0.0f;
            if (count > 6)
            {
                extraOuter = Math.Min(36.0f, (count - 6) * 7.0f);
            }

            _innerRadius = 50.0f * scale;
            _outerRadius = (138.0f + extraOuter) * scale;
            _iconOrbitRadius = (_innerRadius + _outerRadius) * 0.50f;
            _sectorGapPx = (count <= 6 ? 8.5f : 6.5f) * scale;
            _sectorCornerRadius = (count <= 6 ? 15.0f : 11.0f) * scale;

            if (count <= 5) _baseIconSize = 44.0f * scale;
            else if (count <= 8) _baseIconSize = 38.0f * scale;
            else _baseIconSize = 32.0f * scale;

            // Leave generous margin for soft ambient shadow + hovered lift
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

            // Esc always dismisses the menu cleanly (even when an elevated window has focus)
            bool escNow = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_ESCAPE);
            if (escNow && !_prevEscDown)
            {
                _prevEscDown = escNow;
                EventHandler cancel = CancelledByRightClick;
                if (cancel != null)
                {
                    cancel(this, EventArgs.Empty);
                }
                else
                {
                    HideMenu();
                }
                return;
            }
            _prevEscDown = escNow;

            if (_stickyMode)
            {
                // Dismiss sticky menu when user clicks anywhere outside the radial ring
                bool leftNow = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_LBUTTON);
                bool rightNow = NativeMethods.IsKeyPressedAsync(NativeMethods.VK_RBUTTON);
                bool clickedNow = (leftNow && !_prevLeftDown) || (rightNow && !_prevRightDown);
                _prevLeftDown = leftNow;
                _prevRightDown = rightNow;

                if (clickedNow)
                {
                    NativeMethods.POINT pt;
                    if (NativeMethods.GetCursorPos(out pt))
                    {
                        double dx = pt.X - _screenCenterX;
                        double dy = pt.Y - _screenCenterY;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist > _outerRadius + 16.0f * _dpiScale)
                        {
                            EventHandler cancel = CancelledByRightClick;
                            if (cancel != null)
                            {
                                cancel(this, EventArgs.Empty);
                            }
                            else
                            {
                                HideMenu();
                            }
                            return;
                        }
                    }
                }
            }
            else if (!AreRequiredModifiersHeld(_activeBinding))
            {
                // Failsafe: if modifier was released outside our hook (e.g., elevated window / WM_HOTKEY / UAC)
                if (!TryEnterStickyModeIfQuickTap())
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
            }

            // True elapsed frame delta in seconds for butter-smooth frame-rate-independent easing
            double dt = _frameWatch.Elapsed.TotalSeconds;
            _frameWatch.Restart();
            if (dt < 0.001) dt = 0.001;
            if (dt > 0.05) dt = 0.05;

            bool needsRedraw = false;

            if (_openProgress < 1.0f)
            {
                float openFactor = (float)(1.0 - Math.Exp(-24.0 * dt));
                _openProgress += (1.0f - _openProgress) * openFactor;
                if (_openProgress > 0.996f)
                {
                    _openProgress = 1.0f;
                }
                needsRedraw = true;
            }

            int prevHover = _hoveredIndex;
            double prevAngle = _pointerAngleDeg;
            UpdateHoverFromCursor();
            if (_hoveredIndex != prevHover || Math.Abs(_pointerAngleDeg - prevAngle) > 0.25)
            {
                needsRedraw = true;
            }

            // Smooth critically-damped exponential interpolation (zero stutter, zero overshoot wobble)
            float hoverFactor = (float)(1.0 - Math.Exp(-19.0 * dt));
            for (int i = 0; i < _hoverAnim.Length; i++)
            {
                float target = (i == _hoveredIndex) ? 1.0f : 0.0f;
                float diff = target - _hoverAnim[i];
                if (Math.Abs(diff) < 0.0015f)
                {
                    if (_hoverAnim[i] != target)
                    {
                        _hoverAnim[i] = target;
                        needsRedraw = true;
                    }
                }
                else
                {
                    _hoverAnim[i] += diff * hoverFactor;
                    needsRedraw = true;
                }
            }

            if (needsRedraw)
            {
                RenderAndPresent();
            }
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
            if (newHover >= 0)
            {
                _everHoveredSector = true;
            }
            if (newHover != _hoveredIndex)
            {
                _hoveredIndex = newHover;
                NotifyHoverState(_hoveredIndex >= 0);
            }
        }

        private static bool AreRequiredModifiersHeld(HotkeyBinding binding)
        {
            if (binding == null)
            {
                return NativeMethods.IsKeyPressedAsync(NativeMethods.VK_MENU);
            }
            if (binding.Alt && !NativeMethods.IsKeyPressedAsync(NativeMethods.VK_MENU))
            {
                return false;
            }
            if (binding.Ctrl && !NativeMethods.IsKeyPressedAsync(NativeMethods.VK_CONTROL))
            {
                return false;
            }
            if (binding.Shift && !NativeMethods.IsKeyPressedAsync(NativeMethods.VK_SHIFT))
            {
                return false;
            }
            if (binding.Win &&
                !NativeMethods.IsKeyPressedAsync(NativeMethods.VK_LWIN) &&
                !NativeMethods.IsKeyPressedAsync(NativeMethods.VK_RWIN))
            {
                return false;
            }
            return true;
        }

        private void NotifyHoverState(bool hovering)
        {
            EventHandler<bool> handler = HoverSelectionStateChanged;
            if (handler != null)
            {
                handler(this, hovering);
            }
        }

        private void NotifyStickyState(bool sticky)
        {
            EventHandler<bool> handler = StickyModeChanged;
            if (handler != null)
            {
                handler(this, sticky);
            }
        }

        private void RenderAndPresent()
        {
            if (_backBuffer == null)
            {
                return;
            }

            float cx = _canvasSize * 0.5f;
            float cy = _canvasSize * 0.5f;

            // Subtle opening ease (0.90 -> 1.0)
            float zoom = 0.90f + 0.10f * _openProgress;
            float innerR = _innerRadius * zoom;
            float outerR = _outerRadius * zoom;
            float orbitR = _iconOrbitRadius * zoom;

            // Pass 1: GDI+ renders all rounded light-gray frosted glass blocks, shadows, halos & center hub
            using (Graphics g = Graphics.FromImage(_backBuffer))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                DrawFrostedSectorsAndHalos(g, cx, cy, innerR, outerR, orbitR, zoom);
                DrawFrostedCenterHub(g, cx, cy, innerR);
            }

            // Pass 2: True GPU-style sub-pixel trilinear icon blitting directly onto _backBuffer (ZERO wobble!)
            BlitBrowserIconsSubpixel(cx, cy, orbitR, zoom);

            // Pass 3: Active default browser emerald indicator dots crisp on top
            using (Graphics g = Graphics.FromImage(_backBuffer))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawActiveBrowserBadges(g, cx, cy, innerR);
            }

            byte alpha = (byte)Math.Max(18, Math.Min(255, (int)Math.Round(255.0f * _openProgress)));
            PresentLayeredBitmap(_backBuffer, alpha);
        }

        private void DrawFrostedSectorsAndHalos(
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

            // 1. Draw each rounded light-gray frosted glass sector block (non-hovered first, hovered on top)
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    bool isHovered = (i == _hoveredIndex);
                    if ((pass == 0 && isHovered) || (pass == 1 && !isHovered))
                    {
                        continue;
                    }

                    float anim = _hoverAnim[i];
                    float smoothAnim = anim * anim * (3.0f - 2.0f * anim);
                    double startDeg = RadialGeometry.GetSectorStartDegrees(i, count);

                    // Slight outward breathing expansion on hovered rounded card
                    float cardOuterR = outerR + 3.5f * _dpiScale * smoothAnim;
                    float cardInnerR = innerR + 3.0f * _dpiScale;

                    using (GraphicsPath sectorPath = RadialGeometry.CreateRoundedSectorPath(
                        cx, cy, cardInnerR, cardOuterR,
                        (float)startDeg, (float)sweepDeg,
                        _sectorGapPx * zoom,
                        _sectorCornerRadius * zoom))
                    {
                        // Soft elevation drop shadow beneath each individual rounded block
                        DrawPathSoftShadow(g, sectorPath, smoothAnim);

                        // Clipped frosted glass fill: real blurred backdrop + cool light-gray acrylic tint + specular sheen
                        GraphicsState clipState = g.Save();
                        try
                        {
                            g.SetClip(sectorPath, CombineMode.Replace);

                            if (_blurredBackdrop != null)
                            {
                                g.DrawImage(_blurredBackdrop, 0, 0, _canvasSize, _canvasSize);
                            }

                            // Distinct light-gray frosted glass (浅灰毛玻璃) -> brightens to luminous frosted pearl on hover
                            int topAlpha = (int)Math.Round(182 + 38 * smoothAnim);
                            int botAlpha = (int)Math.Round(172 + 42 * smoothAnim);
                            Color tintTop = Color.FromArgb(
                                topAlpha,
                                (int)Math.Round(226 + 22 * smoothAnim),
                                (int)Math.Round(230 + 20 * smoothAnim),
                                (int)Math.Round(236 + 17 * smoothAnim));
                            Color tintBot = Color.FromArgb(
                                botAlpha,
                                (int)Math.Round(202 + 34 * smoothAnim),
                                (int)Math.Round(208 + 32 * smoothAnim),
                                (int)Math.Round(217 + 29 * smoothAnim));

                            using (LinearGradientBrush glassWash = new LinearGradientBrush(
                                new PointF(cx - cardOuterR, cy - cardOuterR),
                                new PointF(cx + cardOuterR, cy + cardOuterR),
                                tintTop,
                                tintBot))
                            {
                                g.FillPath(glassWash, sectorPath);
                            }

                            // Subtle cool sky-blue luminous highlight wash on hovered block
                            if (smoothAnim > 0.01f)
                            {
                                using (SolidBrush hoverTint = new SolidBrush(Color.FromArgb((int)(24 * smoothAnim), 59, 130, 246)))
                                {
                                    g.FillPath(hoverTint, sectorPath);
                                }
                            }

                            // Top-left frosted glass specular highlight sheen
                            using (LinearGradientBrush sheen = new LinearGradientBrush(
                                new PointF(cx, cy - cardOuterR),
                                new PointF(cx, cy + cardOuterR),
                                Color.FromArgb((int)(88 + 34 * smoothAnim), 255, 255, 255),
                                Color.FromArgb(0, 255, 255, 255)))
                            {
                                g.FillPath(sheen, sectorPath);
                            }
                        }
                        finally
                        {
                            g.Restore(clipState);
                        }

                        // Crisp glass edge strokes: inner bright white specular rim + clean neutral/accent outer contour
                        Color outerBorderColor = smoothAnim > 0.01f
                            ? BlendColor(Color.FromArgb(115, 134, 146, 164), Color.FromArgb(225, 59, 130, 246), smoothAnim)
                            : Color.FromArgb(115, 134, 146, 164);
                        float borderWidth = (1.15f + 1.0f * smoothAnim) * _dpiScale;

                        using (Pen whiteRim = new Pen(Color.FromArgb((int)(185 + 55 * smoothAnim), 255, 255, 255), 2.1f * _dpiScale))
                        {
                            whiteRim.LineJoin = LineJoin.Round;
                            g.DrawPath(whiteRim, sectorPath);
                        }
                        using (Pen contour = new Pen(outerBorderColor, borderWidth))
                        {
                            contour.LineJoin = LineJoin.Round;
                            g.DrawPath(contour, sectorPath);
                        }
                    }
                }
            }

            // 2. Soft luminous glow halo behind hovered browser icon
            for (int i = 0; i < count; i++)
            {
                float anim = _hoverAnim[i];
                if (anim <= 0.02f) continue;
                float smoothAnim = anim * anim * (3.0f - 2.0f * anim);
                double centerDeg = RadialGeometry.GetSectorCenterDegrees(i, count);
                double rad = centerDeg * Math.PI / 180.0;
                float ix = cx + (float)(Math.Cos(rad) * orbitR);
                float iy = cy + (float)(Math.Sin(rad) * orbitR);
                float targetIconPx = _baseIconSize * zoom * (1.0f + 0.48f * smoothAnim);

                float glowR = targetIconPx * 0.72f;
                using (GraphicsPath glowPath = new GraphicsPath())
                {
                    glowPath.AddEllipse(ix - glowR, iy - glowR, glowR * 2.0f, glowR * 2.0f);
                    using (PathGradientBrush pgb = new PathGradientBrush(glowPath))
                    {
                        pgb.CenterColor = Color.FromArgb((int)(72 * smoothAnim), 59, 130, 246);
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, 59, 130, 246) };
                        g.FillPath(pgb, glowPath);
                    }
                }
            }
        }

        private void BlitBrowserIconsSubpixel(float cx, float cy, float orbitR, float zoom)
        {
            int count = _browsers.Count;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    bool isHovered = (i == _hoveredIndex);
                    if ((pass == 0 && isHovered) || (pass == 1 && !isHovered))
                    {
                        continue;
                    }

                    SubpixelIconSprite sprite = (i < _iconSprites.Count) ? _iconSprites[i] : null;
                    if (sprite == null) continue;

                    float anim = _hoverAnim[i];
                    float smoothAnim = anim * anim * (3.0f - 2.0f * anim);
                    double centerDeg = RadialGeometry.GetSectorCenterDegrees(i, count);
                    double rad = centerDeg * Math.PI / 180.0;

                    double ix = cx + Math.Cos(rad) * orbitR;
                    double iy = cy + Math.Sin(rad) * orbitR;
                    double targetIconPx = _baseIconSize * zoom * (1.0 + 0.48 * smoothAnim);

                    sprite.BlitCentered(_backBuffer, ix, iy, targetIconPx);
                }
            }
        }

        private void DrawActiveBrowserBadges(Graphics g, float cx, float cy, float innerR)
        {
            int count = _browsers.Count;
            for (int i = 0; i < count; i++)
            {
                BrowserInfo browser = _browsers[i];
                bool isActiveDefault = string.Equals(browser.Id, _activeBrowserId, StringComparison.OrdinalIgnoreCase);
                if (!isActiveDefault) continue;

                float anim = _hoverAnim[i];
                float smoothAnim = anim * anim * (3.0f - 2.0f * anim);
                double centerDeg = RadialGeometry.GetSectorCenterDegrees(i, count);
                double rad = centerDeg * Math.PI / 180.0;

                float badgeOrbit = innerR + 12.5f * _dpiScale;
                float bx = cx + (float)(Math.Cos(rad) * badgeOrbit);
                float by = cy + (float)(Math.Sin(rad) * badgeOrbit);
                float br = (4.0f + 0.8f * smoothAnim) * _dpiScale;
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(255, 16, 185, 129)))
                {
                    g.FillEllipse(halo, bx - br - 2.0f * _dpiScale, by - br - 2.0f * _dpiScale,
                        (br + 2.0f * _dpiScale) * 2.0f, (br + 2.0f * _dpiScale) * 2.0f);
                    g.FillEllipse(dot, bx - br, by - br, br * 2.0f, br * 2.0f);
                }
            }
        }

        private void DrawFrostedCenterHub(Graphics g, float cx, float cy, float innerR)
        {
            float hubR = innerR - 4.5f * _dpiScale;
            if (hubR < 10.0f) return;

            using (GraphicsPath hubPath = new GraphicsPath())
            {
                hubPath.AddEllipse(cx - hubR, cy - hubR, hubR * 2.0f, hubR * 2.0f);

                DrawPathSoftShadow(g, hubPath, _hoveredIndex >= 0 ? 0.5f : 0.2f);

                GraphicsState clipState = g.Save();
                try
                {
                    g.SetClip(hubPath, CombineMode.Replace);
                    if (_blurredBackdrop != null)
                    {
                        g.DrawImage(_blurredBackdrop, 0, 0, _canvasSize, _canvasSize);
                    }

                    using (LinearGradientBrush hubBg = new LinearGradientBrush(
                        new PointF(cx - hubR, cy - hubR),
                        new PointF(cx + hubR, cy + hubR),
                        Color.FromArgb(228, 246, 248, 252),
                        Color.FromArgb(220, 226, 231, 239)))
                    {
                        g.FillPath(hubBg, hubPath);
                    }
                }
                finally
                {
                    g.Restore(clipState);
                }

                using (Pen whiteRim = new Pen(Color.FromArgb(220, 255, 255, 255), 2.0f * _dpiScale))
                {
                    g.DrawPath(whiteRim, hubPath);
                }

                Color borderCol = (_hoveredIndex >= 0)
                    ? Color.FromArgb(215, 59, 130, 246)
                    : Color.FromArgb(115, 138, 150, 168);
                using (Pen hubBorder = new Pen(borderCol, 1.4f * _dpiScale))
                {
                    g.DrawPath(hubBorder, hubPath);
                }
            }

            // Directional pointer chevron on hub rim pointing cleanly toward hovered angle
            if (_hasPointerDirection && _hoveredIndex >= 0)
            {
                double rad = _pointerAngleDeg * Math.PI / 180.0;
                float tipR = hubR + 5.5f * _dpiScale;
                float baseR = hubR - 0.8f * _dpiScale;
                double spread = 0.16;

                PointF[] tri = new PointF[]
                {
                    new PointF(cx + (float)(Math.Cos(rad) * tipR), cy + (float)(Math.Sin(rad) * tipR)),
                    new PointF(cx + (float)(Math.Cos(rad - spread) * baseR), cy + (float)(Math.Sin(rad - spread) * baseR)),
                    new PointF(cx + (float)(Math.Cos(rad + spread) * baseR), cy + (float)(Math.Sin(rad + spread) * baseR))
                };
                using (SolidBrush triBrush = new SolidBrush(Color.FromArgb(235, 59, 130, 246)))
                {
                    g.FillPolygon(triBrush, tri);
                }
            }

            // Center label text (high-contrast charcoal slate on light frosted glass)
            string title;
            string subtitle;
            Color subtitleColor;

            BrowserInfo hovered = HoveredBrowser;
            if (_browsers.Count == 0)
            {
                title = "未发现";
                subtitle = "无浏览器";
                subtitleColor = Color.FromArgb(220, 220, 38, 38);
            }
            else if (hovered != null)
            {
                title = hovered.ShortName;
                bool alreadyActive = string.Equals(hovered.Id, _activeBrowserId, StringComparison.OrdinalIgnoreCase);
                bool waitingSecondClick = _singleClickTimer.Enabled && _pendingClickIndex == _hoveredIndex;
                if (waitingSecondClick)
                {
                    subtitle = "再点打开";
                    subtitleColor = Color.FromArgb(245, 5, 150, 105);
                }
                else if (alreadyActive)
                {
                    subtitle = "双击打开";
                    subtitleColor = Color.FromArgb(245, 5, 150, 105);
                }
                else
                {
                    subtitle = _stickyMode ? "点选·双击开" : "松开·双击开";
                    subtitleColor = Color.FromArgb(245, 37, 99, 235);
                }
            }
            else
            {
                BrowserInfo active = FindActiveBrowser();
                title = active != null ? active.ShortName : "默认浏览器";
                subtitle = _stickyMode ? "点击选择" : "移动选择";
                subtitleColor = Color.FromArgb(210, 100, 116, 139);
            }

            float textBoxW = hubR * 1.84f;
            using (Font titleFont = new Font("Microsoft YaHei UI", 12.2f * _dpiScale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font subFont = new Font("Microsoft YaHei UI", 10.0f * _dpiScale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush titleBrush = new SolidBrush(Color.FromArgb(250, 24, 32, 48)))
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

        private void DrawPathSoftShadow(Graphics g, GraphicsPath path, float elevation)
        {
            float baseOffsetY = (3.0f + 2.5f * elevation) * _dpiScale;
            GraphicsState st = g.Save();
            try
            {
                g.TranslateTransform(0.0f, baseOffsetY);
                for (int layer = 6; layer >= 1; layer--)
                {
                    float width = layer * 2.2f * _dpiScale;
                    int alpha = (int)Math.Round((8 - layer) * (2.6f + 1.2f * elevation));
                    if (alpha <= 0) continue;
                    using (Pen sp = new Pen(Color.FromArgb(alpha, 15, 23, 42), width))
                    {
                        sp.LineJoin = LineJoin.Round;
                        g.DrawPath(sp, path);
                    }
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        private static Color BlendColor(Color a, Color b, float t)
        {
            if (t <= 0.0f) return a;
            if (t >= 1.0f) return b;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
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
                _singleClickTimer.Stop();
                _singleClickTimer.Dispose();
                _animTimer.Stop();
                _animTimer.Dispose();
                EnableHighResTimer(false);
                DisposePaddedIcons();
                DisposeBlurredBackdrop();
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
