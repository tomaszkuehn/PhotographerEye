using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImgViewer.Services;
using Sdcb.LibRaw;

namespace ImgViewer.Imaging;

public static class RawDecoder
{
    private static readonly string[] RawExtensions =
    {
        ".rw2", ".nef", ".nrw", ".arw", ".srf", ".sr2", ".cr2", ".cr3", ".crw",
        ".orf", ".raf", ".pef", ".ptx", ".dng", ".srw", ".x3f", ".3fr", ".fff", ".iiq", ".mos", ".erf", ".kdc", ".dcr", ".mef", ".rwl"
    };

    private const int MaxCacheEntries = 3;

    private static readonly object DecodeLock = new();
    private static readonly ConcurrentDictionary<string, CacheEntry> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, PreviewEntry> PreviewCache = new(StringComparer.OrdinalIgnoreCase);
    private const int MaxPreviewEntries = 12;

    public static bool IsRaw(string path) =>
        RawExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static BitmapSource Decode(string path, bool halfSize)
    {
        lock (DecodeLock)
        {
            var entry = Fill(path, halfSize);
            return halfSize ? entry.Half! : entry.Full!;
        }
    }

    public static Raw16Image Decode16(string path, bool halfSize)
    {
        lock (DecodeLock)
        {
            var entry = Fill(path, halfSize);
            return halfSize ? entry.Half16! : entry.Full16!;
        }
    }

    public static Raw16Image? GetCached16(string path, bool full)
    {
        lock (DecodeLock)
        {
            return Cache.TryGetValue(path, out var e) ? (full ? e.Full16 : e.Half16) : null;
        }
    }

    public static double GetBaseEv(string path)
    {
        lock (DecodeLock)
        {
            return Cache.TryGetValue(path, out var e) ? e.BaseEv : 0.0;
        }
    }

    public static CameraToneCurve? GetCameraTone(string path)
    {
        lock (DecodeLock)
        {
            return Cache.TryGetValue(path, out var e) ? e.Curve : null;
        }
    }

    private static bool IsDng(string path) => Path.GetExtension(path).Equals(".dng", StringComparison.OrdinalIgnoreCase);

    private static bool IsSony(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".arw" or ".srf" or ".sr2";
    }

    private const double BaseTarget = 0.93;
    private const double BasePercent = 0.005;

    public static double ComputeBaseEv(Raw16Image img)
    {
        const int bins = 4096;
        var hist = new long[bins];
        long n = 0;
        int len = img.R.Length;
        int stride = Math.Max(1, len / 2_000_000);
        var sR = img.R;
        var sG = img.G;
        var sB = img.B;
        for (int i = 0; i < len; i += stride)
        {
            int lum = (int)((0.2126f * sR[i] + 0.7152f * sG[i] + 0.0722f * sB[i]) + 0.5f);
            hist[Math.Min(lum >> 4, bins - 1)]++;
            n++;
        }
        if (n == 0) return 0.0;
        long clip = Math.Max(1, (long)(n * BasePercent));
        long acc = 0;
        int bin = bins - 1;
        for (bin = bins - 1; bin >= 0; bin--)
        {
            acc += hist[bin];
            if (acc >= clip) break;
        }
        double p995 = (bin + 0.5) * 65535.0 / bins;
        if (p995 <= 16) return 0.0;
        double ev = Math.Log2(BaseTarget * 65535.0 / p995);
        return Math.Clamp(ev, -3.5, 5.5);
    }

    private static CacheEntry Fill(string path, bool halfSize)
    {
        var entry = Cache.GetOrAdd(path, _ => new CacheEntry());
        entry.Touch();

        bool ready = halfSize
            ? entry.Half16 is not null && entry.Half is not null
            : entry.Full16 is not null && entry.Full is not null;
        if (ready) return entry;

        var (raw16, display, ev, curve) = DecodePair(path, halfSize, !entry.CurveDone && (IsSony(path) || IsDng(path)));
        if (halfSize)
        {
            entry.Half16 = raw16;
            entry.Half = display;
        }
        else
        {
            entry.Full16 = raw16;
            entry.Full = display;
        }
        if (!entry.CurveDone)
        {
            entry.Curve = curve;
            entry.CurveDone = true;
        }
        if (!entry.BaseEvDone)
        {
            entry.BaseEv = curve is null ? ev : 0.0;
            entry.BaseEvDone = true;
            Debug.Log($"RAW BASEEV: {Path.GetFileName(path)} baseEv={entry.BaseEv:0.00} curve={(curve is null ? "no" : $"yes {curve.KnotCount}k")}");
        }
        Evict(path);
        return entry;
    }

    private static (Raw16Image Raw, BitmapSource Display, double Ev, CameraToneCurve? Curve) DecodePair(string path, bool halfSize, bool wantCurve)
    {
        if (IsJpegXsRaw(path))
        {
            var he = DecodeViaLibRaw22(path, halfSize, heTool: true);
            if (he is not null) return he.Value;
            Debug.Log("RAW HE: TicoRAW decode failed (no fallback or HE*)");
            throw HeNotSupported();
        }
        try
        {
            var s = DecodePairSdcb(path, halfSize, wantCurve);
            if (IsLikelyGarbageDecode(s.Raw))
            {
                Debug.Log("RAW SDCB: result looks like garbage (derror); trying libraw22 fallback");
                var fb = DecodeViaLibRaw22(path, halfSize, heTool: false);
                if (fb is not null) return fb.Value;
            }
            return s;
        }
        catch (Exception ex)
        {
            Debug.Log($"RAW SDCB FAIL: [{ex.GetType().Name}] {ex.Message}; trying libraw22 fallback");
            var fb = DecodeViaLibRaw22(path, halfSize, heTool: false);
            if (fb is not null) return fb.Value;
            throw;
        }
    }

    private static InvalidOperationException HeNotSupported()
    {
        return new InvalidOperationException(
            "Nikon NEF High Efficiency (HE/HE*): failed to decode. The HE variant is usually supported (TicoRAW decoder from the LibRaw fork); " +
            "the HE* variant (higher quality) is not supported. Set your camera's NEF compression to Lossless compressed " +
            "or convert files to DNG (Adobe DNG Converter).");
    }

    private static bool IsLikelyGarbageDecode(Raw16Image img)
    {
        double sR = 0, sG = 0, sB = 0, sRR = 0, sGG = 0, sBB = 0, sRG = 0, sGB = 0;
        long n = 0;
        for (int i = 0; i < img.R.Length; i += 197)
        {
            double r = img.R[i], g = img.G[i], b = img.B[i];
            sR += r; sG += g; sB += b;
            sRR += r * r; sGG += g * g; sBB += b * b;
            sRG += r * g; sGB += g * b;
            n++;
        }
        if (n < 100) return false;
        double n2 = n;
        double cRG = (sRG - sR * sG / n2) / Math.Sqrt(Math.Max(1.0, (sRR - sR * sR / n2)) * (sGG - sG * sG / n2));
        double cGB = (sGB - sG * sB / n2) / Math.Sqrt(Math.Max(1.0, (sGG - sG * sG / n2)) * (sBB - sB * sB / n2));
        return Math.Abs(cRG) < 0.3 || Math.Abs(cGB) < 0.3;
    }

    private static (Raw16Image Raw, BitmapSource Display, double Ev, CameraToneCurve? Curve) DecodePairSdcb(string path, bool halfSize, bool wantCurve)
    {
        using var r = RawContext.OpenFile(path);
        r.Unpack();
        // DNG lens corrections (gain maps, vignetting, distortion) are applied here, in camera colour, so LibRaw
        // leaves the colour conversion to us; the orientation LibRaw applies (DNG Orientation tag) is mirrored here.
        var dng = DngOpcodes.Read(path);
        bool dngCurve = wantCurve && dng?.ToneCurve is not null;
        byte[]? thumb = wantCurve && !dngCurve && IsSony(path) ? ReadThumbJpeg(r, path) : null;
        int flip = dng is { HasLensOps: true } ? LibRawFlip(ReadExifOrientation(path)) : -1;
        bool lensOps = flip >= 0;
        int sensorW = r.Width, sensorH = r.Height;
        r.DcrawProcess(p =>
        {
            p.HalfSize = halfSize;
            p.UseCameraWb = true;
            p.OutputBps = 16;
            p.OutputTiff = false;
            p.HighlightMode = 2;
            p.NoAutoBright = true;
            p.Gamma = new double[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 };
            if (lensOps) p.OutputColor = (LibRawColorSpace)0; // raw camera colour
        });
        using var img = r.MakeDcrawMemoryImage();

        if (img.ImageType != ProcessedImageType.Bitmap || img.Bits != 16 || img.Channels != 3)
            throw new InvalidOperationException($"LibRaw: unexpected output format ({img.ImageType}, {img.Bits} bit, {img.Channels} channels)");

        int w = img.Width;
        int h = img.Height;
        var raw16 = Raw16Image.FromInterleaved(img.AsSpan<ushort>().ToArray(), w, h);
        if (lensOps)
        {
            var m = new float[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    m[i, j] = r.RgbCamera[i, j];
            bool swapped = flip is 5 or 6;
            bool geometryOk = ((w >= h) == (sensorW >= sensorH)) != swapped || sensorW == sensorH;
            if (!geometryOk)
                Debug.Log($"DNG OPCODES: orientation mismatch (flip {flip}, out {w}x{h}, sensor {sensorW}x{sensorH}); colour only");
            var t0 = System.Diagnostics.Stopwatch.StartNew();
            raw16 = dng!.Apply(raw16, m, flip, geometryOk);
            Debug.Log($"DNG OPCODES: {Path.GetFileName(path)} {dng.Describe()} flip={flip} {t0.ElapsedMilliseconds} ms");
        }
        double ev = ComputeBaseEv(raw16);
        CameraToneCurve? curve = null;
        if (dngCurve)
        {
            // LibRaw's highlight mode scales by the largest white-balance multiplier: undo that so 1.0 is the DNG's white
            var mul = r.CameraMultipler;
            float mx = Math.Max(mul[0], Math.Max(mul[1], mul[2])), mn = Math.Min(mul[0], Math.Min(mul[1], mul[2]));
            double gain = mn > 0 ? mx / mn : 1.0;
            curve = DngToneCurve(dng!.ToneCurve!, gain * Math.Pow(2.0, dng.BaselineExposure), path);
        }
        else if (wantCurve && thumb is not null)
            curve = CameraToneFit.FitFromThumb(raw16, thumb, ev, Path.GetFileName(path));
        var neutralSrc = curve is null ? LinearRender.ApplyGain(raw16, ev, 0.0) : raw16;
        var display = Adjust16.RenderNeutral(neutralSrc, curve).ToDisplay(dither: true);
        Debug.Log($"RAW DECODE16: {Path.GetFileName(path)} half={halfSize} {w}x{h} 16bpp linear hl=2 baseEv={ev:0.00} curve={(curve is null ? "no" : "yes")}");
        return (raw16, display, ev, curve);
    }

    /// <summary>
    /// The DNG profile tone curve (linear in and out, spline through the points) as the base curve: input is LibRaw's
    /// linear value times <paramref name="gain"/> (to the DNG's scale and baseline exposure), output linear (as the fitted camera curves).
    /// Null for a curve that is (nearly) the identity or malformed.
    /// </summary>
    private static CameraToneCurve? DngToneCurve(double[] pts, double gain, string path)
    {
        int n = pts.Length / 2;
        if (n < 2) return null;
        var xs = new double[n];
        var ys = new double[n];
        double dev = 0;
        for (int i = 0; i < n; i++)
        {
            xs[i] = pts[2 * i];
            ys[i] = pts[2 * i + 1];
            dev = Math.Max(dev, Math.Abs(ys[i] - xs[i]));
            if (i > 0 && xs[i] <= xs[i - 1]) return null;
        }
        if (dev < 0.03 || xs[0] > 0.001 || xs[n - 1] < 0.999) return null;
        // monotone cubic (Fritsch-Carlson) through the points
        var d = new double[n];
        var sl = new double[n - 1];
        for (int i = 0; i < n - 1; i++) sl[i] = (ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]);
        d[0] = sl[0];
        d[n - 1] = sl[n - 2];
        for (int i = 1; i < n - 1; i++)
            d[i] = sl[i - 1] * sl[i] <= 0 ? 0 : 3 * (sl[i - 1] + sl[i]) / ((2 * sl[i] + sl[i - 1]) / sl[i] + (sl[i] + 2 * sl[i - 1]) / sl[i - 1]);
        const int K = 160;
        var kx = new List<double>(K);
        var ky = new List<double>(K);
        int seg = 0;
        for (int k = 1; k <= K; k++)
        {
            // denser near black, where the display encoding is steep
            double x = Math.Pow(k / (double)K, 2.2);
            while (seg < n - 2 && x > xs[seg + 1]) seg++;
            double h = xs[seg + 1] - xs[seg], t = (x - xs[seg]) / h;
            double t2 = t * t, t3 = t2 * t;
            double y = (2 * t3 - 3 * t2 + 1) * ys[seg] + (t3 - 2 * t2 + t) * h * d[seg] + (-2 * t3 + 3 * t2) * ys[seg + 1] + (t3 - t2) * h * d[seg + 1];
            y = Math.Clamp(y, 0.0, 1.0);
            kx.Add(x / gain);
            ky.Add(y);
        }
        try
        {
            var c = new CameraToneCurve(kx.ToArray(), ky.ToArray());
            Debug.Log($"RAW DNGCURVE: {Path.GetFileName(path)} {n} points, gain {gain:0.000} ({Math.Log2(gain):0.00} EV)");
            return c;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>EXIF orientation to LibRaw's flip; -1 for the mirrored ones (lens corrections are then skipped).</summary>
    private static int LibRawFlip(int orient) => orient switch
    {
        0 or 1 => 0,
        3 => 3,
        6 => 6,
        8 => 5,
        _ => -1,
    };

    private static byte[]? ReadThumbJpeg(RawContext r, string path)
    {
        try
        {
            r.UnpackThumbnail(0);
            using var t = r.MakeDcrawMemoryThumbnail();
            if (t.ImageType == ProcessedImageType.Jpeg && t.DataSize > 2048)
            {
                var bytes = new byte[t.DataSize];
                var span = t.AsSpan<byte>();
                span.CopyTo(bytes);
                return bytes;
            }
            Debug.Log($"RAW THUMB: {Path.GetFileName(path)} thumb type={t.ImageType} {t.Width}x{t.Height} size={t.DataSize} (needs jpeg)");
            return null;
        }
        catch (Exception ex)
        {
            Debug.Log($"RAW THUMB: {Path.GetFileName(path)} {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    public static (Raw16Image Raw, BitmapSource Display, double Ev, CameraToneCurve? Curve)? DecodeViaLibRaw22(string path, bool halfSize, bool heTool)
    {
        string exe = Path.Combine(AppContext.BaseDirectory, "thirdparty", heTool ? "librawhe" : "libraw22", "dcraw_emu.exe");
        if (!File.Exists(exe)) return null;

        string work = Path.Combine(Path.GetTempPath(), heTool ? "photographereye-lrhe" : "photographereye-lr22");
        Directory.CreateDirectory(work);
        string tin = Path.Combine(work, $"dec-{Guid.NewGuid():N}{Path.GetExtension(path)}");
        string tout = tin + ".ppm";
        try
        {
            File.Copy(path, tin, true);
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"-w -H 2 -W -6 -g 1 1{(halfSize ? " -h" : "")} \"{tin}\"",
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using var proc = System.Diagnostics.Process.Start(psi)!;
            string err = proc.StandardError.ReadToEnd();
            if (!proc.WaitForExit(180_000)) { try { proc.Kill(); } catch (Exception) { } }
            if (proc.ExitCode != 0) return null;
            if (err.Contains("Cannot unpack", StringComparison.Ordinal) ||
                err.Contains("Cannot open", StringComparison.Ordinal) ||
                err.Contains("data corrupted", StringComparison.Ordinal)) return null;
            if (!File.Exists(tout)) return null;

            var packed = ParseP6Rgb16(tout, out int w, out int h);
            if (packed is null) return null;
            var raw16 = Raw16Image.FromInterleaved(packed, w, h);
            double ev = ComputeBaseEv(raw16);
            var gained = LinearRender.ApplyGain(raw16, ev, 0.0);
            var display = Adjust16.RenderNeutral(gained).ToDisplay(dither: true);
            Debug.Log($"RAW DECODE{(heTool ? "HE" : "22")}: {Path.GetFileName(path)} half={halfSize} {w}x{h} 16bpp linear hl=2 baseEv={ev:0.00}");
            return (raw16, display, ev, null);
        }
        catch (Exception ex)
        {
            Debug.Log($"RAW22 FAIL: [{ex.GetType().Name}] {ex.Message}");
            return null;
        }
        finally
        {
            try { File.Delete(tin); } catch (Exception) { }
            try { File.Delete(tout); } catch (Exception) { }
        }
    }

    private static ushort[]? ParseP6Rgb16(string path, out int w, out int h)
    {
        w = h = 0;
        try
        {
            using var fs = File.OpenRead(path);
            var header = new byte[256];
            int hdrLen = fs.Read(header, 0, header.Length);
            string head = System.Text.Encoding.ASCII.GetString(header, 0, hdrLen);
            if (!head.StartsWith("P6", StringComparison.Ordinal)) return null;
            int p = 2;
            int field = 0;
            int wv = 0, hv = 0, maxv = 0;
            while (field < 3)
            {
                while (p < head.Length && (head[p] == ' ' || head[p] == '\r' || head[p] == '\n' || head[p] == '\t'))
                    p++;
                if (p < head.Length && head[p] == '#')
                {
                    while (p < head.Length && head[p] != '\n') p++;
                    continue;
                }
                int start = p;
                while (p < head.Length && head[p] >= '0' && head[p] <= '9')
                    p++;
                if (p == start) return null;
                if (head[p] != ' ' && head[p] != '\r' && head[p] != '\n' && head[p] != '\t') return null;
                int v = int.Parse(head.Substring(start, p - start), System.Globalization.CultureInfo.InvariantCulture);
                if (field == 0) wv = v;
                else if (field == 1) hv = v;
                else maxv = v;
                field++;
            }
            if (maxv != 65535 || wv <= 0 || hv <= 0 || (long)wv * hv > int.MaxValue / 6) return null;
            w = wv;
            h = hv;
            long dataStart = fs.Position - (hdrLen - p) + 1;
            fs.Seek(dataStart, SeekOrigin.Begin);

            const int readChunk = 1024 * 1024;
            var raw = new byte[(long)w * h * 6];
            int total = 0;
            var buf = new byte[readChunk];
            while (total < raw.Length)
            {
                int n = fs.Read(buf, 0, Math.Min(readChunk, raw.Length - total));
                if (n <= 0) return null;
                System.Buffer.BlockCopy(buf, 0, raw, total, n);
                total += n;
            }
            var packed = new ushort[w * h * 3];
            for (int i = 0; i < packed.Length; i++)
            {
                int o = i * 2;
                packed[i] = (ushort)((raw[o] << 8) | raw[o + 1]);
            }
            return packed;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool IsJpegXsRaw(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            var buf = new byte[4096];
            long total = fs.Length;
            long probe = 0;
            while (probe < total && probe < 64L * 1024 * 1024)
            {
                int n = fs.Read(buf, 0, buf.Length);
                if (n <= 0) break;
                for (int i = 0; i + 3 < n; i++)
                    if (buf[i] == 0xFF && buf[i + 1] == 0x10 && buf[i + 2] == 0xFF && buf[i + 3] == 0x50)
                        return true;
                if (n < buf.Length && probe + n >= total) break;
                probe += n - 3;
                fs.Seek(probe, SeekOrigin.Begin);
            }
        }
        catch (Exception) { }
        return false;
    }

    public static ImageInfo GetInfo(string path)
    {
        var full = Decode16(path, halfSize: false);
        return new ImageInfo(full.W, full.H, 1);
    }

    public static bool TryGetInfoHeader(string path, out ImageInfo info)
    {
        info = default;
        try
        {
            using var r = RawContext.OpenFile(path);
            int w = r.Width;
            int h = r.Height;
            if (w <= 0 || h <= 0)
            {
                Debug.Log($"RAW HEADER: {Path.GetFileName(path)} no dimensions from header ({w}x{h})");
                return false;
            }
            int orient = ReadExifOrientation(path);
            if (orient is 5 or 6 or 7 or 8)
            {
                (w, h) = (h, w);
                Debug.Log($"RAW ORIENT: {Path.GetFileName(path)} EXIF {orient} -> display {w}x{h}");
            }
            info = new ImageInfo(w, h, orient);
            return true;
        }
        catch (Exception ex)
        {
            Debug.Log($"RAW HEADER: {Path.GetFileName(path)} [{ex.GetType().Name}] {ex.Message}");
            return false;
        }
    }

    public static ImageInfo AlignToPreview(ImageInfo info, BitmapSource preview)
    {
        if (preview is null || info.Width <= 0 || info.Height <= 0) return info;
        double a1 = info.Width / (double)info.Height;
        double a2 = preview.PixelWidth / (double)preview.PixelHeight;
        if (Math.Abs(a1 - a2) / Math.Min(a1, a2) < 0.02) return info;
        int orient = info.RotatedQuarter ? info.Orientation : 6;
        return new ImageInfo(info.Height, info.Width, orient);
    }

    public static int ReadExifOrientation(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            int cap = (int)Math.Min(fs.Length, 1024L * 1024);
            var buf = new byte[cap];
            if (fs.Read(buf, 0, cap) < 10) return 0;
            return PhotoMetaReader.ParseTiff(buf).Orient;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    public static BitmapSource? TryDecodePreview(string path)
    {
        if (PreviewCache.TryGetValue(path, out var hit))
        {
            hit.Touch();
            return hit.Bitmap;
        }
        try
        {
            using var r = RawContext.OpenFile(path);
            var best = BuildPreview(r, path);
            var bmp = best.Bmp;
            if (bmp is null) return null;
            if (!best.Oriented)
            {
                var rot = Rotated(bmp, ReadExifOrientation(path));
                if (rot is not null) bmp = rot;
            }
            PreviewCache[path] = new PreviewEntry(bmp);
            EvictPreviews(path);
            return bmp;
        }
        catch (Exception ex)
        {
            Debug.Log($"RAW PREVIEW: {Path.GetFileName(path)} [{ex.GetType().Name}] {ex.Message}");
            return null;
        }
    }

    private static BitmapSource? Rotated(BitmapSource bmp, int orient)
    {
        double deg = orient switch
        {
            3 or 4 => 180.0,
            6 => 90.0,
            5 or 8 => 270.0,
            _ => 0.0
        };
        if (deg <= 0) return bmp;
        return ImageLoader.ApplyRotation(bmp, deg);
    }

    private static (BitmapSource? Bmp, bool Oriented) BuildPreview(RawContext r, string path)
    {
        BitmapSource? best = null;
        bool bestOriented = false;
        for (int i = 0; i < 4; i++)
        {
            try
            {
                r.UnpackThumbnail(i);
            }
            catch (Exception)
            {
                break;
            }
            using var t = r.MakeDcrawMemoryThumbnail();
            var (cand, oriented) = ThumbnailToBitmap(t, path);
            if (cand is not null && (best is null || (long)cand.PixelWidth * cand.PixelHeight > (long)best.PixelWidth * best.PixelHeight))
            {
                best = cand;
                bestOriented = oriented;
            }
        }
        return (best, bestOriented);
    }

    private static (BitmapSource? Bmp, bool Oriented) ThumbnailToBitmap(ProcessedImage t, string path)
    {
        if (t.ImageType == ProcessedImageType.Jpeg && t.DataSize > 2048)
        {
            var bytes = new byte[t.DataSize];
            t.AsSpan<byte>().CopyTo(bytes);
            using var fs = new MemoryStream(bytes);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var frame = dec.Frames[0];
            int orient = 1;
            if (frame.Metadata is BitmapMetadata md)
            {
                try
                {
                    orient = Convert.ToInt32(md.GetQuery("/app1/ifd/{ushort=274}") ?? 1);
                }
                catch (Exception)
                {
                    orient = 1;
                }
            }
            frame.Freeze();
            var rot = Rotated(frame, orient);
            return (ImageLoader.MaterializeFrozen(rot ?? (BitmapSource)frame), true);
        }
        if (t.ImageType == ProcessedImageType.Bitmap && t.Bits == 8 && t.Channels == 3 && t.Width > 0 && t.Height > 0)
        {
            int stride = (t.Width * 3 + 3) / 4 * 4;
            var buffer = new byte[(long)stride * t.Height];
            var src = t.AsSpan<byte>();
            for (int y = 0; y < t.Height; y++)
            {
                src.Slice(y * t.Width * 3, t.Width * 3).CopyTo(buffer.AsSpan(y * stride, t.Width * 3));
            }
            var bmp = BitmapSource.Create(t.Width, t.Height, 96, 96, PixelFormats.Rgb24, null, buffer, stride);
            bmp.Freeze();
            return (bmp, false);
        }
        Debug.Log($"RAW PREVIEW: {Path.GetFileName(path)} thumb type={t.ImageType} {t.Width}x{t.Height} size={t.DataSize}");
        return (null, false);
    }

    private static void EvictPreviews(string keepPath)
    {
        var entries = PreviewCache.ToList();
        if (entries.Count <= MaxPreviewEntries) return;
        foreach (var e in entries.OrderBy(p => p.Value.LastUse).Take(entries.Count - MaxPreviewEntries))
        {
            if (!string.Equals(e.Key, keepPath, StringComparison.OrdinalIgnoreCase))
                PreviewCache.TryRemove(e.Key, out _);
        }
    }

    private sealed class PreviewEntry
    {
        public BitmapSource Bitmap;
        public long LastUse;
        public PreviewEntry(BitmapSource bmp) { Bitmap = bmp; LastUse = Environment.TickCount64; }
        public void Touch() => LastUse = Environment.TickCount64;
    }

    public static BitmapSource LoadScaled(string path, ImageInfo info, int maxWidth, int maxHeight)
    {
        double scale = Math.Min(1.0, Math.Min((double)maxWidth / info.Width, (double)maxHeight / info.Height));
        if (scale < 0.02) scale = 0.02;

        int dw = Math.Min(info.Width, Math.Max(1, (int)Math.Round(info.Width * scale)));
        int dh = Math.Min(info.Height, Math.Max(1, (int)Math.Round(info.Height * scale)));

        var source = Decode(path, halfSize: false);
        if (source.PixelWidth == dw && source.PixelHeight == dh) return source;
        return Resize(source, dw, dh);
    }

    private static BitmapSource Resize(BitmapSource source, int dw, int dh)
    {
        if (dw >= source.PixelWidth && dh >= source.PixelHeight) return source;

        var t = new System.Windows.Media.ScaleTransform(dw / (double)source.PixelWidth, dh / (double)source.PixelHeight);
        t.Freeze();
        var tb = new TransformedBitmap();
        tb.BeginInit();
        tb.Source = source;
        tb.Transform = t;
        tb.EndInit();
        tb.Freeze();
        return tb;
    }

    private static void Evict(string keepPath)
    {
        var entries = Cache.ToList();
        if (entries.Count <= MaxCacheEntries) return;
        foreach (var e in entries.OrderBy(p => p.Value.LastUse).Take(entries.Count - MaxCacheEntries))
        {
            if (!string.Equals(e.Key, keepPath, StringComparison.OrdinalIgnoreCase))
                Cache.TryRemove(e.Key, out _);
        }
    }

    private sealed class CacheEntry
    {
        public Raw16Image? Half16;
        public Raw16Image? Full16;
        public BitmapSource? Half;
        public BitmapSource? Full;
        public double BaseEv;
        public bool BaseEvDone;
        public CameraToneCurve? Curve;
        public bool CurveDone;
        public long LastUse;
        public void Touch() => LastUse = Environment.TickCount64;
    }
}