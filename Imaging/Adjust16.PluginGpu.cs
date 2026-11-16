using System;
using ComputeSharp;

namespace ImgViewer.Imaging;

/// <summary>GPU services exposed to plugins (IImagingServices). Callers fall back to CPU when no GPU is usable.</summary>
public static partial class Adjust16
{
    /// <summary>Repeated box blurs (one H+V pass per radius) of a float plane on the GPU. Returns false when no GPU is usable.</summary>
    public static bool TryBoxBlurGpu(float[] plane, int w, int h, int[] radii, out float[]? result)
    {
        result = null;
        if (!GpuEnabled || w <= 0 || h <= 0 || (long)w * h > int.MaxValue / 2) return false;
        if ((long)w * h < 250_000) return false;
        if (!EnsureGpu() || _gpu is null) return false;
        lock (GpuLock)
        {
            try
            {
                int n = w * h;
                // the two planes are kept (LRU by length), so repeated blur passes of a mask do not churn the driver
                var a = Small.Rw(n, 4);
                var b = Small.Rw(n, 5);
                a.CopyFrom(plane.AsSpan(0, n));
                foreach (var r in radii)
                {
                    if (r <= 0) continue;
                    float wf = 2 * r + 1;
                    _gpu.For(w, h, new BlurHFloatKernel(a, b, w, h, r, wf));
                    _gpu.For(w, h, new BlurVFloatKernel(b, a, w, h, r, wf));
                }
                var dst = new float[n];
                a.CopyTo(dst.AsSpan());
                result = dst;
                return true;
            }
            catch (Exception ex)
            {
                Debug.Log($"GPU plugin blur failed: {ex.GetType().Name} {ex.Message}; fallback CPU");
                return false;
            }
        }
    }
}
