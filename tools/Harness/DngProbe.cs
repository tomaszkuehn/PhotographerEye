using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImgViewer.Imaging;


/// <summary>
/// --dngprobe &lt;raw&gt; &lt;outdir&gt;: saves the app's neutral render and the camera's embedded preview, and prints the
/// brightness and colour of rings from the centre to the corners for both (vignetting / lens shading check).
/// </summary>
internal static class DngProbe
{
    public static void Run(string path, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string name = Path.GetFileNameWithoutExtension(path);
        var ours = RawDecoder.Decode(path, halfSize: false);
        Save(ours, Path.Combine(outDir, name + "_ours.png"));
        Console.WriteLine($"{name}: ours {ours.PixelWidth}x{ours.PixelHeight}");
        Rings("ours", ours);
        var prev = RawDecoder.TryDecodePreview(path);
        if (prev is not null)
        {
            Save(prev, Path.Combine(outDir, name + "_preview.png"));
            Console.WriteLine($"{name}: preview {prev.PixelWidth}x{prev.PixelHeight}");
            Rings("preview", prev);
        }
    }

    private static void Save(BitmapSource bmp, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(file);
        enc.Save(fs);
    }

    /// <summary>Mean sRGB value (0-255) and R/G, B/G ratios in 5 rings of the normalised radius, relative to the centre ring.</summary>
    private static void Rings(string label, BitmapSource src)
    {
        var bmp = src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = bmp.PixelWidth, h = bmp.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        bmp.CopyPixels(px, stride, 0);
        const int rings = 5;
        var sr = new double[rings]; var sg = new double[rings]; var sb = new double[rings]; var cnt = new long[rings];
        double cx = (w - 1) / 2.0, cy = (h - 1) / 2.0, rmax = Math.Sqrt(cx * cx + cy * cy);
        for (int y = 0; y < h; y += 2)
            for (int x = 0; x < w; x += 2)
            {
                double r = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / rmax;
                int k = Math.Min(rings - 1, (int)(r * rings));
                int o = y * stride + x * 4;
                sb[k] += px[o]; sg[k] += px[o + 1]; sr[k] += px[o + 2]; cnt[k]++;
            }
        Console.Write($"  {label,-8}");
        for (int k = 0; k < rings; k++)
        {
            double r = sr[k] / cnt[k], g = sg[k] / cnt[k], b = sb[k] / cnt[k];
            Console.Write($" | r{k}: L={(r + g + b) / 3,5:0.0} R/G={r / g:0.000} B/G={b / g:0.000}");
        }
        Console.WriteLine();
    }
}
