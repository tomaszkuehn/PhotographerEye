using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImgViewer.Imaging;
using ImgViewer.Plugins;
using ImgViewer.Services;

namespace ImgViewer;

/// <summary>
/// Masks with values of their own for the main Adjustments panel (STANDARD / DETAIL sliders): the Adjustments mask
/// (<see cref="Key"/>) or the mask of any filter. The panel has two sets of values: the whole-photo
/// ones (everywhere) and the mask's own (<see cref="MaskSpec.Adjust"/>, added to the whole-photo ones inside the mask).
/// Stored in <see cref="PluginEditState.Masks"/> under <see cref="Key"/>, so undo, history and .eye files keep it.
/// The photo is rendered with the whole-photo values and with the combined values, and the two are blended by the
/// mask, which is computed on the whole-photo render (Display stage, sRGB). R/G/B curves stay whole-photo.
/// </summary>
public static class AdjustMask
{
    public const string Key = BuiltInFilters.CoreId + ":adjustments";
    public const string Label = "Adjustments";

    public static MaskSpec? For(PluginEditState state) => For(state, Key);

    /// <summary>The (resolved) mask stored under <paramref name="key"/>: the Adjustments mask or a filter's mask.</summary>
    public static MaskSpec? For(PluginEditState state, string key) =>
        state.Masks.TryGetValue(key, out var m) && !string.IsNullOrEmpty(m.Kind) ? state.Resolve(m) : null;

    /// <summary>The mask's own slider values (stored on the Adjustments mask itself, also when it is a link), or null.</summary>
    public static Dictionary<string, double>? Values(PluginEditState state) => Values(state, Key);

    /// <summary>Own slider values of the mask stored under <paramref name="key"/> (on the mask itself, also when it is a link), or null.</summary>
    public static Dictionary<string, double>? Values(PluginEditState state, string key) =>
        state.Masks.TryGetValue(key, out var m) && m.Adjust is { Count: > 0 } a ? a : null;

    /// <summary>Whole-photo value plus the mask's value of one slider, clamped to the slider range.</summary>
    public static double Combine(CoreParam p, double global, Dictionary<string, double>? local) =>
        local is not null && local.TryGetValue(p.Key, out var l) ? Math.Clamp(global + l, p.Min, p.Max) : global;

    private static float[]? Render(MaskSpec spec, PluginImage img, PluginRenderJob job, int fullW, int fullH)
    {
        var ctx = new RenderContext
        {
            Stage = FilterStage.Display,
            Space = PluginColorSpace.Srgb,
            IsPreview = job.IsPreview,
            Scale = job.Scale,
            FullWidth = fullW > 0 ? fullW : img.Width,
            FullHeight = fullH > 0 ? fullH : img.Height,
            Meta = job.Meta,
            Cancel = job.Cancel
        };
        try
        {
            return MaskRender.Render(spec, img, ctx, job.Registry);
        }
        catch (OperationCanceledException) when (job.Cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            job.Report.Errors.Add($"{Label}: mask failed ({ex.Message})");
            return null;
        }
    }

    /// <summary>
    /// onto + mask * (full - neutral), <paramref name="onto"/> = <paramref name="neutral"/> by default; several masks add
    /// their changes onto the result of the previous ones. The mask is computed on <paramref name="neutral"/>.
    /// <paramref name="neutralImg"/> is <paramref name="neutral"/> converted once for all masks of the photo (the mask
    /// is computed on it), so a render with several masked areas converts it only once.
    /// </summary>
    public static Raw16Image Blend16(Raw16Image full, Raw16Image neutral, MaskSpec spec, PluginRenderJob job, int fullW, int fullH,
        Raw16Image? onto = null, PluginImage? neutralImg = null)
    {
        if (full.W != neutral.W || full.H != neutral.H) return onto ?? full;
        var o = onto is not null && onto.W == neutral.W && onto.H == neutral.H ? onto : neutral;
        var m = Render(spec, neutralImg ?? PluginPipeline.FromRaw16(neutral), job, fullW, fullH);
        if (m is null) return onto ?? full;
        int w = full.W;
        var dst = new Raw16Image(w, full.H);
        Parallel.For(0, full.H, y =>
        {
            for (int i = y * w, e = i + w; i < e; i++)
            {
                float a = Math.Clamp(m[i], 0f, 1f);
                dst.R[i] = Mix(o.R[i], neutral.R[i], full.R[i], a);
                dst.G[i] = Mix(o.G[i], neutral.G[i], full.G[i], a);
                dst.B[i] = Mix(o.B[i], neutral.B[i], full.B[i], a);
            }
        });
        return dst;
    }

    /// <summary>8-bit variant of <see cref="Blend16"/> (BGRA, alpha from <paramref name="full"/>). <paramref name="neutralImg"/>
    /// with <paramref name="neutralBgra"/>/<paramref name="neutralStride"/> is the neutral converted once for all masks.</summary>
    public static BitmapSource Blend8(BitmapSource full, BitmapSource neutral, MaskSpec spec, PluginRenderJob job, int fullW, int fullH,
        BitmapSource? onto = null, PluginImage? neutralImg = null, byte[]? neutralBgra = null, int neutralStride = 0)
    {
        if (full.PixelWidth != neutral.PixelWidth || full.PixelHeight != neutral.PixelHeight) return onto ?? full;
        PluginImage img;
        byte[] nb;
        int ns;
        if (neutralImg is not null && neutralBgra is not null)
        {
            img = neutralImg;
            nb = neutralBgra;
            ns = neutralStride;
        }
        else
        {
            img = PluginPipeline.FromBitmap(neutral, out nb, out ns);
        }
        var m = Render(spec, img, job, fullW, fullH);
        if (m is null) return onto ?? full;
        int w = full.PixelWidth, h = full.PixelHeight, stride = w * 4;
        var fb = Bgra(full);
        var ob = onto is not null && onto.PixelWidth == w && onto.PixelHeight == h ? Bgra(onto) : null;
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                float a = Math.Clamp(m[y * w + x], 0f, 1f);
                int o = y * stride + x * 4, on = y * ns + x * 4;
                for (int c = 0; c < 3; c++)
                    fb[o + c] = (byte)Math.Clamp((int)((ob is null ? nb[on + c] : ob[o + c]) + (fb[o + c] - nb[on + c]) * a + 0.5f), 0, 255);
            }
        });
        var bmp = BitmapSource.Create(w, h, full.DpiX, full.DpiY, PixelFormats.Bgra32, null, fb, stride);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>A rendered mask: <see cref="M"/> is null with <see cref="Whole"/> (it covers everything); Failed = not usable.</summary>
    public readonly record struct Rendered(float[]? M, bool Whole, bool Failed, int X, int Y, int W, int H)
    {
        /// <summary>No pixel is inside the mask.</summary>
        public bool Empty => !Whole && (W <= 0 || H <= 0);
    }

    private static readonly object MaskCacheLock = new();
    private static readonly List<(string Key, float[] M, int X, int Y, int W, int H)> MaskCache = new();
    private const int MaskCacheEntries = 8;
    private const int MaskCacheMaxPixels = 9_000_000;
    private const long MaskCacheBudget = 16_000_000; // pixels of all kept masks together (4 bytes each)

    /// <summary>Drops the kept geometric masks (low memory).</summary>
    public static void ClearMaskCache()
    {
        lock (MaskCacheLock) MaskCache.Clear();
    }

    /// <summary>Diagnostics for tests: geometric masks reused instead of rendered again.</summary>
    public static int MaskCacheHits { get; private set; }

    /// <summary>
    /// The mask of <paramref name="spec"/> on the whole-photo render with the rectangle that holds all its non-zero
    /// pixels. Geometric masks (radial, linear, brush) depend only on the shape and the size, so the last few are kept
    /// while the sliders move.
    /// </summary>
    public static Rendered RenderMask(MaskSpec spec, Func<PluginImage> neutral, int w, int h, PluginRenderJob job, int fullW, int fullH)
    {
        string? key = null;
        if (MaskRender.IsGeometric(spec.Kind) && (long)w * h <= MaskCacheMaxPixels)
        {
            key = w + "x" + h + "|" + System.Text.Json.JsonSerializer.Serialize(PluginEditState.ShapeOnly(spec));
            lock (MaskCacheLock)
            {
                for (int i = 0; i < MaskCache.Count; i++)
                {
                    var c = MaskCache[i];
                    if (c.Key != key) continue;
                    if (i > 0) { MaskCache.RemoveAt(i); MaskCache.Insert(0, c); }
                    MaskCacheHits++;
                    return new Rendered(c.M, false, false, c.X, c.Y, c.W, c.H);
                }
            }
        }
        float[]? m;
        var ctx = new RenderContext
        {
            Stage = FilterStage.Display,
            Space = PluginColorSpace.Srgb,
            IsPreview = job.IsPreview,
            Scale = job.Scale,
            FullWidth = fullW > 0 ? fullW : w,
            FullHeight = fullH > 0 ? fullH : h,
            Meta = job.Meta,
            Cancel = job.Cancel
        };
        try
        {
            m = MaskRender.Render(spec, neutral(), ctx, job.Registry);
        }
        catch (OperationCanceledException) when (job.Cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            job.Report.Errors.Add($"{Label}: mask failed ({ex.Message})");
            return new Rendered(null, false, true, 0, 0, 0, 0);
        }
        if (m is null) return new Rendered(null, true, false, 0, 0, w, h);
        if (m.Length < w * h) return new Rendered(null, false, true, 0, 0, 0, 0);

        // rows and columns that hold a non-zero pixel
        var rowAny = new bool[h];
        var colMin = new int[h];
        var colMax = new int[h];
        Parallel.For(0, h, y =>
        {
            int row = y * w, lo = -1, hi = -1;
            for (int x = 0; x < w; x++)
                if (m[row + x] > 0f) { if (lo < 0) lo = x; hi = x; }
            rowAny[y] = lo >= 0;
            colMin[y] = lo;
            colMax[y] = hi;
        });
        int x0 = int.MaxValue, x1 = -1, y0 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
        {
            if (!rowAny[y]) continue;
            if (y0 < 0) y0 = y;
            y1 = y;
            if (colMin[y] < x0) x0 = colMin[y];
            if (colMax[y] > x1) x1 = colMax[y];
        }
        var r = y0 < 0 ? new Rendered(m, false, false, 0, 0, 0, 0) : new Rendered(m, false, false, x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        if (key is not null)
        {
            lock (MaskCacheLock)
            {
                MaskCache.RemoveAll(c => c.Key == key);
                MaskCache.Insert(0, (key, m, r.X, r.Y, r.W, r.H));
                long sum = 0;
                for (int i = 0; i < MaskCache.Count; i++)
                {
                    sum += MaskCache[i].M.Length;
                    if (i > 0 && (i >= MaskCacheEntries || sum > MaskCacheBudget))
                    {
                        MaskCache.RemoveRange(i, MaskCache.Count - i);
                        break;
                    }
                }
            }
        }
        return r;
    }

    /// <summary>
    /// dst += mask * (masked - neutral) inside the mask rectangle, in place. <paramref name="masked"/> holds the
    /// rectangle (<paramref name="mx"/>, <paramref name="my"/>, its own size) of the photo rendered with the mask's values:
    /// the whole photo or only the part around the mask.
    /// </summary>
    public static void AddInto16(Raw16Image dst, Raw16Image masked, int mx, int my, Raw16Image neutral, Rendered mask)
    {
        int w = dst.W;
        if (neutral.W != w || neutral.H != dst.H || mask.Empty || mask.Failed) return;
        int x0 = mask.Whole ? 0 : mask.X, y0 = mask.Whole ? 0 : mask.Y;
        int x1 = mask.Whole ? w : mask.X + mask.W, y1 = mask.Whole ? dst.H : mask.Y + mask.H;
        x0 = Math.Max(x0, mx); y0 = Math.Max(y0, my);
        x1 = Math.Min(x1, mx + masked.W); y1 = Math.Min(y1, my + masked.H);
        if (x1 <= x0 || y1 <= y0) return;
        var m = mask.M;
        Parallel.For(y0, y1, y =>
        {
            int row = y * w, srow = (y - my) * masked.W - mx;
            for (int x = x0; x < x1; x++)
            {
                int i = row + x, j = srow + x;
                float a = m is null ? 1f : Math.Clamp(m[i], 0f, 1f);
                if (a <= 0f) continue;
                dst.R[i] = Mix(dst.R[i], neutral.R[i], masked.R[j], a);
                dst.G[i] = Mix(dst.G[i], neutral.G[i], masked.G[j], a);
                dst.B[i] = Mix(dst.B[i], neutral.B[i], masked.B[j], a);
            }
        });
    }

    /// <summary>8-bit counterpart of <see cref="AddInto16"/> on BGRA buffers (stride = width * 4; alpha untouched).</summary>
    public static void AddInto8(byte[] dst, int w, int h, byte[] masked, int mx, int my, int mw, int mh, byte[] neutral, Rendered mask)
    {
        if (mask.Empty || mask.Failed) return;
        int x0 = mask.Whole ? 0 : mask.X, y0 = mask.Whole ? 0 : mask.Y;
        int x1 = mask.Whole ? w : mask.X + mask.W, y1 = mask.Whole ? h : mask.Y + mask.H;
        x0 = Math.Max(x0, mx); y0 = Math.Max(y0, my);
        x1 = Math.Min(x1, mx + mw); y1 = Math.Min(y1, my + mh);
        if (x1 <= x0 || y1 <= y0) return;
        var m = mask.M;
        Parallel.For(y0, y1, y =>
        {
            for (int x = x0; x < x1; x++)
            {
                float a = m is null ? 1f : Math.Clamp(m[y * w + x], 0f, 1f);
                if (a <= 0f) continue;
                int o = (y * w + x) * 4, j = ((y - my) * mw + (x - mx)) * 4;
                for (int c = 0; c < 3; c++)
                    dst[o + c] = (byte)Math.Clamp((int)(dst[o + c] + (masked[j + c] - neutral[o + c]) * a + 0.5f), 0, 255);
            }
        });
    }

    private static ushort Mix(ushort o, ushort n, ushort f, float a) => (ushort)Math.Clamp((int)(o + (f - n) * a + 0.5f), 0, 65535);

    public static byte[] Bgra(BitmapSource src)
    {
        BitmapSource s = src;
        if (s.Format != PixelFormats.Bgra32)
        {
            var c = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            c.Freeze();
            s = c;
        }
        var buf = new byte[s.PixelWidth * 4 * s.PixelHeight];
        s.CopyPixels(buf, s.PixelWidth * 4, 0);
        return buf;
    }
}
