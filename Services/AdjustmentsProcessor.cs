using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ImgViewer.Imaging;

public sealed record HistogramData(int[] Lum, int[] R, int[] G, int[] B);

public enum MonoMode
{
    None = 0,
    Documentary = 1,
    TriX = 2
}

public static class AdjustmentsProcessor
{
    private static readonly float[] MonoDocX = { 0.00f, 0.05f, 0.15f, 0.30f, 0.50f, 0.70f, 0.85f, 0.95f, 1.00f };
    private static readonly float[] MonoDocY = { 0.013f, 0.045f, 0.105f, 0.275f, 0.520f, 0.765f, 0.905f, 0.978f, 1.000f };
    private static readonly float[] MonoTriXx = { 0.00f, 0.03f, 0.12f, 0.30f, 0.50f, 0.70f, 0.85f, 0.94f, 1.00f };
    private static readonly float[] MonoTriXy = { 0.008f, 0.032f, 0.098f, 0.300f, 0.545f, 0.800f, 0.930f, 0.985f, 1.000f };

    public static bool IsNeutral(double shadowLift, double gamma) =>
        Math.Abs(shadowLift) <= 0.0001 && Math.Abs(gamma - 1.0) < 0.0005;

    public static WriteableBitmap? Apply(BitmapSource source, double shadowLift, double gamma) =>
        Apply(source, shadowLift, gamma, null, out _);

    public static WriteableBitmap? Apply(BitmapSource source, double shadowLift, double gamma, out HistogramData? histogram)
        => Apply(source, shadowLift, gamma, null, out histogram);

    public static WriteableBitmap? Apply(BitmapSource source, double shadowLift, double gamma, ManualStretchMap? manual, out HistogramData? histogram, MonoMode mono = MonoMode.None, int grainSeed = 0, PhotoAdjustments? extra = null)
    {
        BitmapSource baseSource = EnsureBgra(source);
        int w = baseSource.PixelWidth;
        int h = baseSource.PixelHeight;
        if (w <= 0 || h <= 0)
        {
            histogram = null;
            return null;
        }

        int stride = w * 4;
        var buffer = new byte[(long)stride * h];
        bool nr = extra is not null && !extra.IsDefault && NoiseReduction.Active(extra.Denoise, extra.ColorNoise);
        if (!nr || !TryReuseDenoise8(source, extra!.Denoise, extra.ColorNoise, buffer))
        {
            baseSource.CopyPixels(buffer, stride, 0);
            if (nr)
            {
                NoiseReduction.Apply8(buffer, w, h, extra!.Denoise, extra.ColorNoise);
                StoreDenoise8(source, extra.Denoise, extra.ColorNoise, buffer);
            }
        }

        bool shadow = Math.Abs(shadowLift) > 0.0001;
        bool hasGamma = Math.Abs(gamma - 1.0) >= 0.0005;

        if (extra is not null && !extra.IsDefault)
        {
            PhotoOps.ApplyColorPoints(buffer, extra);
            if (shadow || Math.Abs(extra.Highlights) > 0.0005) PhotoOps.ApplyShadowsHighlights(buffer, w, h, extra.Highlights, shadow ? shadowLift : 0.0);
            if (Math.Abs(extra.Clarity) > 0.0005) PhotoOps.ApplyClarity(buffer, w, h, extra.Clarity);
            if (extra.Sharpen > 0.0005) PhotoOps.ApplySharpen(buffer, w, h, extra.Sharpen);
            PhotoOps.ApplyTone(buffer, extra, manual);
        }
        else if (shadow || (manual is { HasEffect: true }))
        {
            if (shadow) PhotoOps.ApplyShadowsHighlights(buffer, w, h, 0.0, shadowLift);
            if (manual is { HasEffect: true }) PhotoOps.ApplyTone(buffer, new PhotoAdjustments(), manual);
        }

        if (hasGamma) ApplyGamma(buffer, gamma);
        if (extra?.Curves is { HasEffect: true } curves) curves.Apply8(buffer);
        switch (mono)
        {
            case MonoMode.Documentary:
                ApplyMonoCore(buffer, 0.325f, 0.605f, 0.070f, MonoDocX, MonoDocY);
                break;
            case MonoMode.TriX:
                ApplyMonoCore(buffer, 0.345f, 0.600f, 0.055f, MonoTriXx, MonoTriXy);
                ApplyGrain(buffer, w, grainSeed);
                break;
        }

        histogram = ComputeFromBuffer(buffer, w);

        var result = new WriteableBitmap(w, h, 96, 96, baseSource.Format, null);
        result.WritePixels(new Int32Rect(0, 0, w, h), buffer, stride, 0);
        result.Freeze();
        return result;
    }

    private static readonly object Nr8Lock = new();
    private static readonly List<(BitmapSource Src, double Luma, double Color, byte[] Out)> Nr8 = new();
    private const int Nr8Entries = 3; // whole photo plus masks with their own strength
    private const long Nr8MaxPixels = 30_000_000;

    /// <summary>Diagnostics for tests: 8-bit denoise results reused from the cache.</summary>
    public static int Denoise8Reuse { get; private set; }

    /// <summary>
    /// The 8-bit noise reduction is the first step and depends only on the source bitmap and its two strengths, so
    /// its result is kept (last few) and later slider moves (tone, colour, detail) do not denoise again.
    /// </summary>
    private static bool TryReuseDenoise8(BitmapSource src, double luma, double color, byte[] dst)
    {
        lock (Nr8Lock)
        {
            for (int i = 0; i < Nr8.Count; i++)
            {
                var c = Nr8[i];
                if (!ReferenceEquals(c.Src, src) || c.Luma != luma || c.Color != color || c.Out.Length != dst.Length) continue;
                Buffer.BlockCopy(c.Out, 0, dst, 0, dst.Length);
                if (i > 0) { Nr8.RemoveAt(i); Nr8.Insert(0, c); }
                Denoise8Reuse++;
                return true;
            }
        }
        return false;
    }

    private static void StoreDenoise8(BitmapSource src, double luma, double color, byte[] buffer)
    {
        if (!src.IsFrozen || buffer.Length / 4 > Nr8MaxPixels) return;
        var copy = (byte[])buffer.Clone();
        lock (Nr8Lock)
        {
            Nr8.RemoveAll(c => !ReferenceEquals(c.Src, src)); // another photo or preview size: drop the old results
            Nr8.Insert(0, (src, luma, color, copy));
            while (Nr8.Count > Nr8Entries) Nr8.RemoveAt(Nr8.Count - 1);
        }
    }

    /// <summary>
    /// Area-averaged BGRA copy whose longer side is <paramref name="targetLong"/> (the bitmap itself when that is not
    /// smaller). The live preview of 8-bit photos only needs as many pixels as the screen shows.
    /// </summary>
    public static BitmapSource Downscale(BitmapSource source, int targetLong)
    {
        int sw = source.PixelWidth, sh = source.PixelHeight;
        int srcLong = Math.Max(sw, sh);
        if (targetLong <= 0 || targetLong >= srcLong) return source;
        var src = ToBgraBuffer(source, out int stride);
        double f = srcLong / (double)targetLong;
        int dw = Math.Max(1, (int)Math.Round(sw / f));
        int dh = Math.Max(1, (int)Math.Round(sh / f));
        var dst = new byte[dw * dh * 4];
        Parallel.For(0, dh, y =>
        {
            int y0 = (int)((long)y * sh / dh);
            int y1 = Math.Max(y0 + 1, (int)((long)(y + 1) * sh / dh));
            for (int x = 0; x < dw; x++)
            {
                int x0 = (int)((long)x * sw / dw);
                int x1 = Math.Max(x0 + 1, (int)((long)(x + 1) * sw / dw));
                int ab = 0, ag = 0, ar = 0, aa = 0;
                for (int yy = y0; yy < y1; yy++)
                {
                    int p = yy * stride + x0 * 4;
                    for (int xx = x0; xx < x1; xx++, p += 4)
                    {
                        ab += src[p];
                        ag += src[p + 1];
                        ar += src[p + 2];
                        aa += src[p + 3];
                    }
                }
                int n = (y1 - y0) * (x1 - x0), o = (y * dw + x) * 4;
                dst[o] = (byte)((ab + n / 2) / n);
                dst[o + 1] = (byte)((ag + n / 2) / n);
                dst[o + 2] = (byte)((ar + n / 2) / n);
                dst[o + 3] = (byte)((aa + n / 2) / n);
            }
        });
        var bmp = BitmapSource.Create(dw, dh, 96, 96, PixelFormats.Bgra32, null, dst, dw * 4);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Drops the kept denoise results (photo closed).</summary>
    public static void ClearDenoiseCache()
    {
        lock (Nr8Lock) Nr8.Clear();
    }

    public static byte[]? ComputeAutoStretch(BitmapSource source)
    {
        BitmapSource baseSource = EnsureBgra(source);
        int w = baseSource.PixelWidth;
        int h = baseSource.PixelHeight;
        if (w <= 0 || h <= 0) return null;
        int stride = w * 4;
        var buffer = new byte[(long)stride * h];
        baseSource.CopyPixels(buffer, stride, 0);
        return ComputeStretchFromBuffer(buffer);
    }

    private static BitmapSource EnsureBgra(BitmapSource source)
    {
        if (source.Format == PixelFormats.Bgr32 || source.Format == PixelFormats.Bgra32) return source;
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        converted.Freeze();
        return converted;
    }

    public static byte[] ToBgraBuffer(BitmapSource source, out int stride)
    {
        var bgra = EnsureBgra(source);
        int w = bgra.PixelWidth;
        int h = bgra.PixelHeight;
        stride = w * 4;
        var buffer = new byte[(long)stride * h];
        bgra.CopyPixels(buffer, stride, 0);
        return buffer;
    }

    public static BitmapSource FromBgraBuffer(byte[] buffer, int width, int height, int stride)
    {
        var fmt = GetBgraFormat(buffer, width, height, stride);
        var src = BitmapSource.Create(width, height, 96.0, 96.0, fmt, null, (Array)buffer, stride);
        src.Freeze();
        return src;
    }

    private static PixelFormat GetBgraFormat(byte[] buffer, int width, int height, int stride)
    {
        for (int y = 0; y < height; y++)
        {
            int row = y * stride;
            for (int x = 0; x < width; x++)
            {
                if (buffer[row + x * 4 + 3] < 255) return PixelFormats.Bgra32;
            }
        }
        return PixelFormats.Bgr32;
    }

    private static unsafe byte[]? ComputeStretchFromBuffer(byte[] buffer)
    {
        Span<int> hl = stackalloc int[256];
        fixed (byte* p = buffer)
        {
            byte* end = p + buffer.Length;
            for (byte* q = p; q < end; q += 4)
            {
                hl[(int)(0.2126f * q[2] + 0.7152f * q[1] + 0.0722f * q[0] + 0.5f)]++;
            }
        }

        long n = buffer.Length / 4;
        long loT = (long)(n * 0.005);
        if (loT < 1) loT = 1;
        long hiT = n - loT;

        long cum = 0;
        byte loV = 0;
        for (int v = 0; v < 256; v++)
        {
            cum += hl[v];
            if (cum >= loT)
            {
                loV = (byte)v;
                break;
            }
        }
        cum = 0;
        byte hiV = 255;
        for (int v = 0; v < 256; v++)
        {
            cum += hl[v];
            if (cum > hiT)
            {
                hiV = (byte)(v - 1);
                break;
            }
        }

        if (!(hiV > loV && hiV - loV >= 16 && (loV > 0 || 255.0f / (hiV - loV) > 1.01f)))
            return null;
        return new byte[] { loV, hiV };
    }

    public static HistogramData? ComputeHistogram(BitmapSource source)
    {
        BitmapSource src = EnsureBgra(source);
        int w = src.PixelWidth;
        int h = src.PixelHeight;
        if (w <= 0 || h <= 0) return null;
        int stride = w * 4;
        var buffer = new byte[(long)stride * h];
        src.CopyPixels(buffer, stride, 0);
        return ComputeFromBuffer(buffer, w);
    }

    private static HistogramData ComputeFromBuffer(byte[] buffer, int w)
    {
        var lum = new int[256];
        var r = new int[256];
        var g = new int[256];
        var b = new int[256];
        var gate = new object();
        PhotoOps.ForPixels(buffer.Length / 4, (s0, e0) =>
        {
            int[] ll = new int[256], lr = new int[256], lg = new int[256], lb = new int[256];
            for (int q = s0 * 4, end = e0 * 4; q < end; q += 4)
            {
                lb[buffer[q]]++;
                lg[buffer[q + 1]]++;
                lr[buffer[q + 2]]++;
                ll[(int)((0.2126 * buffer[q + 2] + 0.7152 * buffer[q + 1] + 0.0722 * buffer[q]) + 0.5)]++;
            }
            lock (gate)
                for (int i = 0; i < 256; i++) { lum[i] += ll[i]; r[i] += lr[i]; g[i] += lg[i]; b[i] += lb[i]; }
        });
        return new HistogramData(lum, r, g, b);
    }

    private static unsafe void ApplyMonoCore(byte[] buffer, float wr, float wg, float wb, float[] ax, float[] ay)
    {
        var lut = new byte[256];
        int seg = 0;
        for (int i = 0; i < 256; i++)
        {
            float x = i / 255.0f;
            while (seg + 2 < ax.Length && x > ax[seg + 1]) seg++;
            float t = (x - ax[seg]) / (ax[seg + 1] - ax[seg]);
            if (t < 0.0f) t = 0.0f;
            else if (t > 1.0f) t = 1.0f;
            float v = ay[seg] + t * (ay[seg + 1] - ay[seg]);
            lut[i] = (byte)Math.Clamp(Math.Round(v * 255.0f), 0, 255);
        }

        PhotoOps.ForPixels(buffer.Length / 4, (s0, e0) =>
        {
            for (int q = s0 * 4, end = e0 * 4; q < end; q += 4)
            {
                float g = wr * buffer[q + 2] + wg * buffer[q + 1] + wb * buffer[q];
                int gi = (int)(g + 0.5f);
                if (gi < 0) gi = 0;
                else if (gi > 255) gi = 255;
                byte o = lut[gi];
                buffer[q] = o;
                buffer[q + 1] = o;
                buffer[q + 2] = o;
            }
        });
    }

    private static unsafe void ApplyGrain(byte[] buffer, int w, int seed)
    {
        int pixels = buffer.Length / 4;
        if (w <= 0 || pixels == 0) return;

        PhotoOps.ForPixels(pixels, (s0, e0) =>
        {
            for (int i = s0, q = s0 * 4; i < e0; i++, q += 4)
            {
                uint n = (uint)i * 1597334677u ^ (uint)seed;
                n = (n ^ (n >> 13)) * 1274126177u;
                n ^= n >> 16;
                uint n2 = (n ^ (n >> 11)) * 2654434677u;
                n2 ^= n2 >> 15;
                float t = ((n & 0xFFFF) / 65535.0f) - ((n2 & 0xFFFF) / 65535.0f);
                int gray = (buffer[q] + buffer[q + 1] + buffer[q + 2]) / 3;
                float fg = gray / 255.0f;
                float weight = 4.0f * fg * (1.0f - fg);
                int v = gray + (int)MathF.Round(t * 17.5f * weight);
                if (v < 0) v = 0;
                else if (v > 255) v = 255;
                byte o = (byte)v;
                buffer[q] = o;
                buffer[q + 1] = o;
                buffer[q + 2] = o;
            }
        });
    }

    private static unsafe void ApplyGamma(byte[] buffer, double gamma)
    {
        var lut = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            double v = Math.Pow(i / 255.0, 1.0 / Math.Max(gamma, 0.05));
            lut[i] = (byte)Math.Clamp(v * 255.0 + 0.5, 0, 255);
        }

        PhotoOps.ForPixels(buffer.Length / 4, (s0, e0) =>
        {
            for (int q = s0 * 4, end = e0 * 4; q < end; q += 4)
            {
                buffer[q] = lut[buffer[q]];
                buffer[q + 1] = lut[buffer[q + 1]];
                buffer[q + 2] = lut[buffer[q + 2]];
            }
        });
    }
}