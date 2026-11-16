using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImgViewer;
using ImgViewer.Imaging;
using ImgViewer.Plugins;
using ImgViewer.Services;

internal static partial class Program
{
    /// <summary>
    /// Faster renders must give the same picture: mask passes rendered only around the mask, kept passes, the 8-bit
    /// preview copy and the kept 8-bit noise reduction.
    /// </summary>
    private static void TestRenderSpeed()
    {
        const int W = 320, H = 240;
        var rnd = new Random(7);
        var raw = new Raw16Image(W, H);
        var px = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                int v = 6000 + x * 150 + y * 40;
                raw.R[i] = (ushort)Math.Clamp(v + rnd.Next(-300, 300), 0, 65535);
                raw.G[i] = (ushort)Math.Clamp(v * 3 / 4 + rnd.Next(-300, 300), 0, 65535);
                raw.B[i] = (ushort)Math.Clamp(50000 - v / 2 + rnd.Next(-300, 300), 0, 65535);
                px[i * 4] = (byte)(raw.B[i] >> 8);
                px[i * 4 + 1] = (byte)(raw.G[i] >> 8);
                px[i * 4 + 2] = (byte)(raw.R[i] >> 8);
                px[i * 4 + 3] = 255;
            }
        var bmp = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, px, W * 4);
        bmp.Freeze();

        var mw = typeof(MainWindow);
        var c16 = mw.GetMethod("Correct16", BindingFlags.NonPublic | BindingFlags.Static)!;
        var c8 = mw.GetMethod("Correct8", BindingFlags.NonPublic | BindingFlags.Static)!;
        var strip = mw.GetMethod("StripExposureTemp", BindingFlags.NonPublic | BindingFlags.Static)!;

        var whole = PhotoAdjustments.FromUi(0.3, 15, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0);
        const string fk = "sample.grade:grade";
        var state = new PluginEditState();
        state.Masks[AdjustMask.Key] = new MaskSpec { Kind = MaskRender.Radial, P = new[] { 0.3, 0.4, 0.12, 0.15, 0.3, 0 } };
        state.Masks[fk] = new MaskSpec { Kind = MaskRender.Radial, P = new[] { 0.7, 0.6, 0.1, 0.1, 0.3, 20 } };
        PhotoAdjustments In(int i, double ev, double clarity = 0) =>
            PhotoAdjustments.FromUi(0.3 + ev, 15 + (i == 1 ? 20 : 0), i == 1 ? 12 : 0, 10, clarity, 0, 0, 0, 0, 0, 0, 0);
        List<(string, PhotoAdjustments)> Extras(double ev, double clarity = 0) =>
            new() { (AdjustMask.Key, In(0, ev, clarity)), (fk, In(1, -0.6)) };

        Raw16Image Run16(List<(string, PhotoAdjustments)> ex, StageCache? cache, out bool blended)
        {
            var job = new PluginRenderJob { Registry = PluginRegistry.Empty, State = state, AdjustMaskExtras = ex };
            var args = new object?[] { raw, 0.2, whole, 0.0, 1.0, null, MonoMode.None, 0, null, job, W, H, CancellationToken.None, null, null, cache };
            var o = (Raw16Image)c16.Invoke(null, args)!;
            blended = (bool)args[14]!;
            return o;
        }

        // Reference: every pass on the whole photo, blended by the masks (the way it was before the crop).
        Raw16Image Reference16(List<(string, PhotoAdjustments)> ex)
        {
            var job = new PluginRenderJob { Registry = PluginRegistry.Empty, State = state };
            PhotoAdjustments? S(PhotoAdjustments a) => (PhotoAdjustments?)strip.Invoke(null, new object?[] { a });
            var lin = LinearRender.ApplyGain(raw, 0.2 + whole.Exposure, whole.Temperature, whole.Tint);
            var neutral = Adjust16.Apply(lin, 0, 1, null, out _, extra: S(whole));
            var res = neutral;
            foreach (var (k, mx) in ex)
            {
                var ml = LinearRender.ApplyGain(raw, 0.2 + mx.Exposure, mx.Temperature, mx.Tint);
                var masked = Adjust16.Apply(ml, 0, 1, null, out _, extra: S(mx));
                res = AdjustMask.Blend16(masked, neutral, AdjustMask.For(state, k)!, job, W, H, onto: res);
            }
            return res;
        }

        static int MaxDiff16(Raw16Image a, Raw16Image b)
        {
            int m = 0;
            for (int i = 0; i < a.R.Length; i++)
                m = Math.Max(m, Math.Max(Math.Abs(a.R[i] - b.R[i]), Math.Max(Math.Abs(a.G[i] - b.G[i]), Math.Abs(a.B[i] - b.B[i]))));
            return m;
        }

        var ex1 = Extras(0.8);
        var got = Run16(ex1, null, out bool bl);
        var want = Reference16(ex1);
        int d = MaxDiff16(got, want);
        Check(bl && got.W == W && d <= 1, $"mask crop 16-bit: part around the mask equals the whole-photo pass (max diff {d})");
        int centre = (int)(0.4 * H) * W + (int)(0.3 * W);
        Check(Math.Abs(got.R[centre] - want.R[centre]) <= 1 && got.R[0] == want.R[0], "mask crop 16-bit: inside and outside match");

        // Clarity is not per-pixel: the pass runs on the whole photo and still matches.
        var ex2 = Extras(0.8, clarity: 40);
        d = MaxDiff16(Run16(ex2, null, out _), Reference16(ex2));
        Check(d <= 1, $"mask pass with clarity renders the whole photo (max diff {d})");

        // Kept passes: the same result, and a change in one mask renders one pass only.
        var cache = new StageCache();
        var first = Run16(ex1, cache, out _);
        int missesFirst = cache.PassMisses;
        var again = Run16(ex1, cache, out _);
        Check(MaxDiff16(first, got) == 0 && MaxDiff16(again, got) == 0, "pass cache: same picture with and without it");
        Check(missesFirst == 3 && cache.PassMisses == 3 && cache.PassHits == 3, $"pass cache: an unchanged render reuses all passes (misses {cache.PassMisses}, hits {cache.PassHits})");
        var ex3 = Extras(1.1);
        var moved = Run16(ex3, cache, out _);
        Check(cache.PassMisses == 4, $"pass cache: one mask's value changed, one pass rendered (misses {cache.PassMisses})");
        Check(MaxDiff16(moved, Reference16(ex3)) <= 1, "pass cache: result after the change is right");
        Check(!ReferenceEquals(first, again), "pass cache: the kept whole-photo pass is not handed out for writing");
        cache.Clear();
        Run16(ex1, cache, out _);
        Check(cache.PassMisses == 7, "pass cache: cleared with the photo");

        // 8-bit.
        BitmapSource Run8(List<(string, PhotoAdjustments)> ex, StageCache? c)
        {
            var job = new PluginRenderJob { Registry = PluginRegistry.Empty, State = state, AdjustMaskExtras = ex };
            var args = new object?[] { bmp, whole, 0.0, 1.0, null, MonoMode.None, 0, job, W, H, null, null, c };
            return (BitmapSource)c8.Invoke(null, args)!;
        }
        BitmapSource Reference8(List<(string, PhotoAdjustments)> ex)
        {
            var job = new PluginRenderJob { Registry = PluginRegistry.Empty, State = state };
            BitmapSource neutral = AdjustmentsProcessor.Apply(bmp, 0, 1, null, out _, extra: whole)!;
            BitmapSource res = neutral;
            foreach (var (k, mx) in ex)
            {
                var masked = AdjustmentsProcessor.Apply(bmp, 0, 1, null, out _, extra: mx)!;
                res = AdjustMask.Blend8(masked, neutral, AdjustMask.For(state, k)!, job, W, H, onto: res);
            }
            return res;
        }
        static int MaxDiff8(BitmapSource a, BitmapSource b)
        {
            var x = AdjustMask.Bgra(a);
            var y = AdjustMask.Bgra(b);
            int m = x.Length == y.Length ? 0 : 999;
            for (int i = 0; i < Math.Min(x.Length, y.Length); i++) m = Math.Max(m, Math.Abs(x[i] - y[i]));
            return m;
        }
        var g8 = Run8(ex1, null);
        int d8 = MaxDiff8(g8, Reference8(ex1));
        Check(d8 <= 1, $"mask crop 8-bit: part around the mask equals the whole-photo pass (max diff {d8})");
        var cache8 = new StageCache();
        Run8(ex1, cache8);
        var g8b = Run8(ex1, cache8);
        Check(MaxDiff8(g8b, g8) == 0 && cache8.PassHits == 3, $"pass cache 8-bit: reused, same picture (hits {cache8.PassHits})");
        Run8(ex3, cache8);
        Check(cache8.PassMisses == 4, $"pass cache 8-bit: one mask changed, one pass rendered (misses {cache8.PassMisses})");

        // A mask that covers nothing changes nothing; an inverted one is not cropped and still matches.
        state.Masks[fk] = new MaskSpec { Kind = MaskRender.Brush, Strokes = new List<double[]>() };
        var exE = new List<(string, PhotoAdjustments)> { (fk, In(1, -0.6)) };
        var e16 = Run16(exE, null, out bool blE);
        Check(!blE && MaxDiff16(e16, Reference16(new())) <= 0, "empty mask: no pass, the whole-photo render stays");
        state.Masks[fk] = new MaskSpec { Kind = MaskRender.Radial, P = new[] { 0.7, 0.6, 0.1, 0.1, 0.3, 20 }, Invert = true };
        d = MaxDiff16(Run16(exE, null, out _), Reference16(exE));
        Check(d <= 1, $"inverted mask: whole-photo pass (max diff {d})");
        state.Masks[fk] = new MaskSpec { Kind = MaskRender.Radial, P = new[] { 0.7, 0.6, 0.1, 0.1, 0.3, 20 } };

        // Geometric masks are kept while only values change.
        int hits0 = AdjustMask.MaskCacheHits;
        var job0 = new PluginRenderJob { Registry = PluginRegistry.Empty, State = state };
        var img0 = PluginPipeline.FromRaw16(raw);
        var r1 = AdjustMask.RenderMask(state.Masks[fk], () => img0, W, H, job0, W, H);
        var r2 = AdjustMask.RenderMask(state.Masks[fk] with { Adjust = new Dictionary<string, double> { ["Exposure"] = 1 } }, () => throw new InvalidOperationException("rendered again"), W, H, job0, W, H);
        Check(AdjustMask.MaskCacheHits > hits0 && ReferenceEquals(r1.M, r2.M), "mask cache: the same shape is not rendered again when its values change");
        Check(r1.W > 0 && r1.W < W / 2 && r1.H < H / 2 && r1.X > W / 2, $"mask bounds: rectangle around the radial ({r1.X},{r1.Y} {r1.W}x{r1.H})");
        var r3 = AdjustMask.RenderMask(state.Masks[fk] with { P = new[] { 0.2, 0.6, 0.1, 0.1, 0.3, 20 } }, () => img0, W, H, job0, W, H);
        Check(!ReferenceEquals(r3.M, r1.M) && r3.X < W / 2, "mask cache: a moved mask is rendered again");

        // 8-bit preview copy: area average, right size.
        var small = AdjustmentsProcessor.Downscale(bmp, 160);
        var sb = AdjustMask.Bgra(small);
        int avg = (px[2] + px[6] + px[W * 4 + 2] + px[W * 4 + 6] + 2) / 4;
        Check(small.PixelWidth == 160 && small.PixelHeight == 120 && Math.Abs(sb[2] - avg) <= 1 && sb[3] == 255, $"8-bit preview copy: half size, averaged ({sb[2]} vs {avg})");
        Check(ReferenceEquals(AdjustmentsProcessor.Downscale(bmp, 4000), bmp), "8-bit preview copy: never larger than the photo");

        // 8-bit noise reduction kept between slider moves.
        AdjustmentsProcessor.ClearDenoiseCache();
        int reuse0 = AdjustmentsProcessor.Denoise8Reuse;
        var nrA = PhotoAdjustments.FromUi(0.2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 40, 30);
        var nrB = PhotoAdjustments.FromUi(0.6, 10, 0, 0, 0, 0, 0, 0, 0, 0, 40, 30);
        var n1 = AdjustmentsProcessor.Apply(bmp, 0, 1, null, out _, extra: nrA)!;
        var n2 = AdjustmentsProcessor.Apply(bmp, 0, 1, null, out _, extra: nrA)!;
        AdjustmentsProcessor.Apply(bmp, 0, 1, null, out _, extra: nrB);
        Check(AdjustmentsProcessor.Denoise8Reuse == reuse0 + 2 && MaxDiff8(n1, n2) == 0, "8-bit denoise: kept while other sliders move, same picture");
        var nrC = PhotoAdjustments.FromUi(0.2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 60, 30);
        AdjustmentsProcessor.Apply(bmp, 0, 1, null, out _, extra: nrC);
        Check(AdjustmentsProcessor.Denoise8Reuse == reuse0 + 2, "8-bit denoise: a new strength denoises again");
        AdjustmentsProcessor.ClearDenoiseCache();

        // GPU threshold: blur-based steps use the GPU already at preview size.
        Check(!Adjust16.HeavySteps(0, whole) && Adjust16.HeavySteps(0.3, whole)
              && Adjust16.HeavySteps(0, PhotoAdjustments.FromUi(0, 0, 0, 0, 30, 0, 0, 0, 0, 0, 0, 0))
              && Adjust16.HeavySteps(0, PhotoAdjustments.FromUi(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 20, 0)),
              "gpu threshold: clarity, shadows and denoise count as heavy steps, exposure and contrast do not");

        // Noise estimate: the selection gives the value a full sort would.
        var quant = typeof(NoiseReduction).GetMethod("Quantile", BindingFlags.NonPublic | BindingFlags.Static)!;
        bool qOk = true;
        var qr = new Random(11);
        foreach (int len in new[] { 1, 2, 17, 100, 4097, 50000 })
            foreach (float q in new[] { 0f, 0.2f, 0.25f, 0.5f, 0.999f })
            {
                var v = new float[len];
                for (int i = 0; i < len; i++) v[i] = len % 2 == 0 ? qr.Next(0, 9) : (float)qr.NextDouble();
                var sorted = (float[])v.Clone();
                Array.Sort(sorted);
                float exp = sorted[Math.Min((int)(q * len), len - 1)];
                if ((float)quant.Invoke(null, new object[] { v, q })! != exp) qOk = false;
            }
        Check(qOk, "noise estimate: quantile by selection equals the sorted value (also with repeated values)");

        // GPU: the source of the 16-bit path stays on the card, float work planes are allocated on first use.
        if (Adjust16.GpuAvailable)
        {
            var g1 = new Raw16Image(1001, 611); // a size no other test uses, so the work buffers are new
            var g2 = new Raw16Image(1001, 611);
            for (int i = 0; i < g1.R.Length; i++)
            {
                g1.R[i] = (ushort)(i * 7 % 60000); g1.G[i] = (ushort)(i * 3 % 50000); g1.B[i] = (ushort)(i * 5 % 40000);
                g2.R[i] = (ushort)(65000 - g1.R[i]); g2.G[i] = g1.G[i]; g2.B[i] = g1.R[i];
            }
            var shOnly = new PhotoAdjustments { Highlights = -0.5, Contrast = 0.2 };
            var clar = new PhotoAdjustments { Clarity = 0.4, Contrast = 0.2 };
            var dnz = new PhotoAdjustments { Denoise = 0.4, ColorNoise = 0.3 };
            int u0 = Adjust16.GpuApplyUploads;
            var a1 = Adjust16.TryApplyGpu(g1, 0, 1, null, out _, extra: shOnly);
            int planesA = Adjust16.GpuFloatPlanes;
            var a2 = Adjust16.TryApplyGpu(g1, 0, 1, null, out _, extra: shOnly);
            var a3 = Adjust16.TryApplyGpu(g1, 0, 1, null, out _, extra: new PhotoAdjustments { Highlights = -0.5, Contrast = 0.5 });
            Check(a1 is not null && a2 is not null && a3 is not null && Adjust16.GpuApplyUploads == u0 + 1,
                  $"gpu 16-bit path: the source is uploaded once while it stays the same ({Adjust16.GpuApplyUploads - u0} uploads for 3 renders)");
            Check(a1 is not null && a2 is not null && MaxDiff16(a1, a2) == 0 && a3 is not null && MaxDiff16(a1, a3) > 0, "gpu 16-bit path: same picture from the kept source, new settings still apply");
            var b1 = Adjust16.TryApplyGpu(g2, 0, 1, null, out _, extra: shOnly);
            var a4 = Adjust16.TryApplyGpu(g1, 0, 1, null, out _, extra: shOnly);
            Check(b1 is not null && a4 is not null && a1 is not null && Adjust16.GpuApplyUploads == u0 + 3 && MaxDiff16(a4, a1) == 0 && MaxDiff16(b1, a1) > 0,
                  "gpu 16-bit path: another buffer of the same size replaces the kept source");
            Adjust16.TryApplyGpu(g1, 0, 1, null, out _, extra: clar);
            int planesC = Adjust16.GpuFloatPlanes;
            Adjust16.TryApplyGpu(g1, 0, 1, null, out _, extra: dnz);
            int planesD = Adjust16.GpuFloatPlanes;
            Check(planesA == 0 && planesC == 3 && planesD == 7, $"gpu work planes on demand: none for highlights, 3 for clarity, 7 for denoise ({planesA}/{planesC}/{planesD})");
            var cpu = Adjust16.Apply(g1, 0, 1, null, out _, extra: clar);
            var gpuC = Adjust16.TryApplyGpu(g1, 0, 1, null, out _, extra: clar)!;
            long sum = 0;
            for (int i = 0; i < cpu.R.Length; i++) sum += Math.Abs(cpu.R[i] - gpuC.R[i]);
            Check(sum / (double)cpu.R.Length < 8.0, $"gpu at preview size: clarity matches the CPU (mean diff {sum / (double)cpu.R.Length:0.##})");
        }
        else Console.WriteLine("SKIP  gpu checks (no GPU)");
    }
}
