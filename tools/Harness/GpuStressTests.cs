using System;
using System.Diagnostics;
using ImgViewer.Imaging;
using ImgViewer.Services;

internal static partial class Program
{
    /// <summary>
    /// The crash of 2026-11-15: a fast shadow-slider drag re-renders on the GPU up to 50 times per second, and every
    /// render created and released a handful of small buffers (tone LUT, region maps) while size switches between the
    /// preview and a zoomed render kept rebuilding the work buffers and the resident source. The loop below runs that
    /// storm and requires the finished picture to match the CPU render, so a regression churns instead of crashing.
    /// </summary>
    private static void TestGpuStress()
    {
        if (!Adjust16.GpuAvailable)
        {
            Console.WriteLine("SKIP  gpu stress (no GPU)");
            return;
        }
        var sw = Stopwatch.StartNew();

        // phase 1: the shadow drag (the exact shape of the crash) — region maps and the tone LUT are reused
        const int W = 1536, H = 1026;
        var img = GradientImage(W, H, 11);
        var a = new PhotoAdjustments { Contrast = 0.15 };
        for (int i = 0; i < 400; i++)
        {
            double sh = i % 2 == 0 ? 0.95 : 0.61;
            _ = Adjust16.TryRenderDisplayGpu(img, 0.1, -0.3, 0.2, sh, 1.0, null, out _, extra: a);
        }
        Check(Adjust16.GpuAvailable, "gpu stress: 400 shadow renders done");
        Console.WriteLine($"      gpu stress: 400 shadow renders in {sw.ElapsedMilliseconds} ms");

        // phase 2: size jumps like zooming/going back to the preview — two sets live side by side, no rebuild storm
        var zoom = GradientImage(2304, 1539, 11);
        var aZoom = new PhotoAdjustments { Clarity = 0.3 };
        for (int i = 0; i < 60; i++)
        {
            _ = Adjust16.TryApplyGpu((i % 2 == 0 ? zoom : img).Copy(), 0.5, 1.0, null, out _, extra: i % 2 == 0 ? aZoom : a);
        }
        var gpuPrev = Adjust16.TryApplyGpu(img, 0.5, 1.0, null, out _, extra: a);
        var cpuPrev = Adjust16.Apply(img, 0.5, 1.0, null, out _, extra: a);
        Check(gpuPrev is not null && cpuPrev is not null && MaxDiff16(gpuPrev!, cpuPrev!) < 200,
            $"gpu stress: after the size jumps the preview matches the CPU (max diff {MaxDiff16(gpuPrev!, cpuPrev!)})");

        // phase 3: a colour drag — three channel LUTs are kept per content, released only past the budget
        var colors = new[]
        {
            new PhotoAdjustments { Temperature = 0.1 }, new PhotoAdjustments { Temperature = 0.2 },
            new PhotoAdjustments { Temperature = 0.3 }, new PhotoAdjustments { Temperature = 0.4 },
        };
        for (int i = 0; i < 200; i++)
        {
            var c = colors[i % colors.Length];
            _ = Adjust16.TryRenderDisplayGpu(img, 0.0, 0.0, 0.0, 0.0, 1.0, null, out _, extra: c);
        }
        var gpuCol = Adjust16.TryRenderDisplayGpu(img, 0.0, 0.0, 0.0, 0.0, 1.0, null, out _, extra: colors[3]);
        Check(gpuCol is not null, "gpu stress: 200 colour renders done");
        sw.Stop();
        Console.WriteLine($"      gpu stress: 660 renders in {sw.ElapsedMilliseconds} ms total");
    }

    private static int MaxDiff16(Raw16Image a, Raw16Image b)
    {
        int m = 0;
        for (int i = 0; i < a.R.Length; i++)
            m = Math.Max(m, Math.Max(Math.Abs(a.R[i] - b.R[i]), Math.Max(Math.Abs(a.G[i] - b.G[i]), Math.Abs(a.B[i] - b.B[i]))));
        return m;
    }

    private static Raw16Image GradientImage(int w, int h, int seed)
    {
        var img = new Raw16Image(w, h);
        var rnd = new Random(seed);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                int v = 8000 + (x + y) * 22000 / (w + h);
                img.R[i] = (ushort)Math.Clamp(v + rnd.Next(-400, 400), 0, 65535);
                img.G[i] = (ushort)Math.Clamp(v + rnd.Next(-400, 400) + 600, 0, 65535);
                img.B[i] = (ushort)Math.Clamp(v + rnd.Next(-400, 400) - 500, 0, 65535);
            }
        return img;
    }
}
