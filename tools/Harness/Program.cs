using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImgViewer.Controls;
using ImgViewer.Imaging;
using ImgViewer.Plugins;
using ImgViewer.Services;
using ImgViewer;
using LibHeifSharp;
using Sdcb.LibRaw;

internal static partial class Program
{
    private static int _fails;

    /// <summary>
    /// The harness must not freeze the machine: it runs below normal priority (child processes such as dcraw_emu
    /// inherit it) and on at most cores - 2 logical processors (affinity), so the desktop always keeps free cores
    /// even while the image loops (Parallel.For) run flat out. PE_HARNESS_CPUS overrides the count.
    /// </summary>
    private static void LimitLoad()
    {
        try
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            self.PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
            int all = Math.Min(Environment.ProcessorCount, 63);
            int use = Math.Max(1, all - 2);
            if (int.TryParse(Environment.GetEnvironmentVariable("PE_HARNESS_CPUS"), out int n) && n > 0) use = Math.Min(n, all);
            if (use < all) self.ProcessorAffinity = (IntPtr)((1L << use) - 1);
        }
        catch
        {
            // a locked-down machine: run unlimited
        }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        LimitLoad();
        if (args.Length > 2 && args[0] == "--auto-color")
        {
            AutoColorProbe(args[1], args[2]);
            return;
        }
        if (args.Length > 1 && args[0] == "--auto-probe")
        {
            AutoEnhanceProbe(args[1], args.Length > 2 ? args[2] : null);
            return;
        }
        if (args.Length > 0 && args[0] == "--shadows")
        {
            TestShadowColor();
            return;
        }
        if (args.Length > 1 && args[0] == "--shprobe")
        {
            ShadowProbe(args[1], args.Length > 2 ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 1.0);
            return;
        }
        if (args.Length > 0 && args[0] == "--speed")
        {
            TestRenderSpeed();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--masktools")
        {
            TestMaskTools();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--adjmask")
        {
            TestAdjustMask();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--prevcache")
        {
            TestRenderedCache();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--stagecache")
        {
            TestStageCache();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--gpudisplay")
        {
            TestGpuDisplay();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--gpustress")
        {
            TestGpuStress();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--preview")
        {
            TestPreview();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--history")
        {
            TestHistoryCoalesce();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--curves")
        {
            TestChannelCurves();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--ai")
        {
            TestAiAssistant();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--coreparams")
        {
            TestCoreParams();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--tools")
        {
            TestPointerTools();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--registrations")
        {
            TestRegistrations();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--manifests")
        {
            TestManifests();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--upgrades")
        {
            TestPluginUpgrades();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--pluginapi")
        {
            TestPluginApi();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--histplugin")
        {
            TestHistoryPlugin();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--eyeauto")
        {
            TestEyeAutoSave();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--bwprofiles")
        {
            TestBwProfiles();
            TestBwClassic();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--transnoise")
        {
            TestTransNoise();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--heal")
        {
            TestHeal();
            TestPointMarkers();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--colorbalance")
        {
            TestColorBalance();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 1 && args[0] == "--automodes")
        {
            AutoModeProbe(args[1], args.Length > 2 ? args[2] : null);
            return;
        }
        if (args.Length > 0 && args[0] == "--auto")
        {
            TestAutoEnhance();
            Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
            return;
        }
        if (args.Length > 0 && args[0] == "--sdcb-corr")
        {
            SdcbCorr(args[1]);
            return;
        }
        if (args.Length > 2 && args[0] == "--dngprobe")
        {
            DngProbe.Run(args[1], args[2]);
            return;
        }
        if (args.Length > 0 && args[0] == "--probe")
        {
            ProbeDecode(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] == "--nr-raw")
        {
            NoiseReductionRawProbe(args[1], args[2], args.Length > 3 ? double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0.0);
            return;
        }
        if (args.Length > 0 && args[0] == "--sh-raw")
        {
            ShadowsHighlightsRawProbe(args[1], args[2]);
            return;
        }
        if (args.Length > 0 && args[0] == "--sh")
        {
            ShadowsHighlightsProbe(args[1], args[2], double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture));
            return;
        }
        if (args.Length > 0 && args[0] == "--hl-probe")
        {
            HighlightProbe(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] == "--lin-probe")
        {
            LinearProbe(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] == "--domain-probe")
        {
            DomainProbe(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] == "--heif-diag")
        {
            TestHeif();
            return;
        }
        if (args.Length > 0 && args[0] == "--heif-probe")
        {
            HeifProbe();
            return;
        }
        if (args.Length > 0 && (args[0] == "--raw22" || args[0] == "--rawhe"))
        {
            bool he = args[0] == "--rawhe";
            var fb = RawDecoder.DecodeViaLibRaw22(args[1], halfSize: args.Length > 2 && args[2] == "half", heTool: he);
            if (fb is null) { Console.WriteLine($"{args[0]} FAIL"); Environment.ExitCode = 1; return; }
            var disp = Adjust16.RenderNeutral(fb.Value.Raw, fb.Value.Curve).ToDisplay(dither: false);
            var enc = new JpegBitmapEncoder { QualityLevel = 90 };
            enc.Frames.Add(BitmapFrame.Create(disp));
            using (var fs = File.Create(args.Length > 3 ? args[3] : Path.ChangeExtension(args[1], ".fallback.jpg")))
            {
                enc.Save(fs);
            }
            double mean = 0;
            for (int i = 0; i < fb.Value.Raw.R.Length; i++) mean += fb.Value.Raw.R[i] + fb.Value.Raw.G[i] + fb.Value.Raw.B[i];
            mean /= 3.0 * fb.Value.Raw.R.Length;
            Console.WriteLine($"{args[0]} OK {fb.Value.Raw.W}x{fb.Value.Raw.H} mean={mean:0.0}");
            return;
        }
        if (args.Length > 0 && args[0] == "--ppm2jpg")
        {
            var fs = File.OpenRead(args[1]);
            var br = new BinaryReader(fs);
            var magic = new string(new[] { (char)br.Read(), (char)br.Read() });
            var f = new int[3];
            int fi = 0;
            while (fi < 3)
            {
                int ch = br.Read();
                if (ch == 35) { while (br.Read() != 10) { } continue; }
                if (ch == 10 || ch == 13 || ch == 32 || ch == 9) continue;
                var num = "";
                while (ch >= 48 && ch <= 57) { num += (char)ch; ch = br.Read(); }
                f[fi++] = int.Parse(num);
                if (fi < 3) br.BaseStream.Seek(-1, SeekOrigin.Current);
            }
            int pwidth = f[0], pheight = f[1];
            var data = br.ReadBytes(pwidth * pheight * 3);
            br.Close(); fs.Close();
            var bmp = BitmapSource.Create(pwidth, pheight, 96, 96, PixelFormats.Rgb24, null, data, pwidth * 3);
            var enc2 = new JpegBitmapEncoder { QualityLevel = 88 };
            enc2.Frames.Add(BitmapFrame.Create(bmp));
            using (var outp = File.Create(args[2])) enc2.Save(outp);
            Console.WriteLine($"ppm2jpg {args[1]} -> {args[2]} {pwidth}x{pheight}");
            return;
        }
        if (args.Length > 0 && args[0] == "--sonyfit")
        {
            SonyFitProbe(args[1], args.Length > 2 ? args[2] : "");
            return;
        }
        if (args.Length > 0 && args[0] == "--dump")
        {
            DumpPreview(args[1], args[2], args.Length > 3 ? double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0.0);
            return;
        }
        if (args.Length > 0 && args[0] == "--meta")
        {
            MetaProbe(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] == "--region")
        {
            RegionProbe(args[1], double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture), double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture), double.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture));
            return;
        }
        if (args.Length > 0 && args[0] == "--magenta")
        {
            MagentaProbe(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] == "--modescan")
        {
            ModeScan(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] == "--dumpmode")
        {
            DumpMode(args[1], args[2], int.Parse(args[3]), args.Length > 4 ? float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 0.75f);
            return;
        }
        if (args.Length > 0 && args[0] == "--raworient")
        {
            RawOrientProbe(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] == "--exif6")
        {
            MakeExifJpegBySplice(args[1], args[2], 6);
            Console.WriteLine($"OK {args[2]}");
            return;
        }
        if (args.Length > 0)
        {
            DiagStretch(args);
            return;
        }
        Environment.SetEnvironmentVariable("PHOTOGRAPHEREYE_APPDATA", Path.Combine(Path.GetTempPath(), "pe-harness-appdata"));
        TestCentering();
        TestDpiNormalization();
        TestShadows();
        TestShadowsHighlightsLocal();
        TestGamma();
        TestHistogram();
        TestAutoStretch();
        TestManualStretch();
        TestStretchScene();
        TestKnotsSliders();
        TestMono();
        TestTriX();
        TestCrossImageSwitch();
        TestRaw();
        TestRaw16();
        TestGpu();
        TestSliders();
        TestLightroom();
        TestPhotoExtras();
        TestExifRotation();
        TestEyeFile();
        TestPhotoGeo();
        TestChromaNoise();
        TestColorSpeckle();
        TestNoiseReductionDetail();
        TestPluginSamples();
        TestAutoEnhance();
        TestColorBalance();
        TestHeal();
        TestTransNoise();
        TestBwProfiles();
        TestBwClassic();
        TestEyeAutoSave();
        TestHistoryPlugin();
        TestPluginApi();
        TestPluginUpgrades();
        TestManifests();
        TestRegistrations();
        TestPointerTools();
        TestCoreParams();
        TestAiAssistant();
        TestPointMarkers();
        TestChannelCurves();
        TestShadowColor();
        TestHistoryCoalesce();
        TestPreview();
        TestGpuDisplay();
        TestStageCache();
        TestRenderedCache();
        TestAdjustMask();
        TestMaskTools();
        TestRenderSpeed();
        TestPhotoMeta();
        TestRawPreview();
        TestHeif();

        Console.WriteLine(_fails == 0 ? "ALL OK" : $"FAILURES: {_fails}");
        Environment.ExitCode = _fails;
    }

    private static void Check(bool ok, string name)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
        if (!ok) _fails++;
    }

    private static BitmapSource MakeSource(int w, int h, double dpiX = 96, double dpiY = 96)
    {
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            for (int x = 0; x < w; x++)
            {
                buf[row + x * 4 + 0] = (byte)x;
                buf[row + x * 4 + 1] = (byte)y;
                buf[row + x * 4 + 2] = 128;
                buf[row + x * 4 + 3] = 255;
            }
        }
        var bmp = BitmapSource.Create(w, h, dpiX, dpiY, PixelFormats.Bgra32, null, buf, stride);
        bmp.Freeze();
        return bmp;
    }

    private static ImageViewer MakeViewer(Size viewport, BitmapSource src, Size native)
    {
        var viewer = new ImageViewer();
        viewer.Measure(viewport);
        viewer.Arrange(new Rect(new Point(0, 0), viewport));
        viewer.SetSource(src, native);
        return viewer;
    }

    private static void TestCentering()
    {
        var src = MakeSource(1500, 1000);
        var native = new Size(3000, 2000);
        var vp = new Size(800, 533);
        var v = MakeViewer(vp, src, native);

        double ox0 = v.TestOffsetX;
        double oy0 = v.TestOffsetY;
        double dw = v.TestDisplayedWidth;
        double dh = v.TestDisplayedHeight;
        Check(Math.Abs(ox0 - (800 - dw) / 2) < 0.6 && Math.Abs(oy0 - (533 - dh) / 2) < 0.6,
              $"fit centered (ox={ox0:R} oy={oy0:R} disp={dw:0.#}x{dh:0.#})");

        v.PanForTest(60, 40);
        Check(Math.Abs(v.TestOffsetX - ox0) < 0.01 && Math.Abs(v.TestOffsetY - oy0) < 0.01,
              "pan blocked when image smaller");

        v.SetZoom(2.0);
        double ox1 = v.TestOffsetX;
        double oy1 = v.TestOffsetY;
        dw = v.TestDisplayedWidth;
        dh = v.TestDisplayedHeight;
        Check(dw > 800 && ox1 <= 0.01 && ox1 >= 800 - dw - 0.01 && oy1 <= 0.01 && oy1 >= 533 - dh - 0.01,
              $"zoom clamped, no blank edges (ox={ox1:R} oy={oy1:R} disp={dw:0.#}x{dh:0.#})");

        v.PanForTest(120, -70);
        Check(Math.Abs(v.TestOffsetX - Math.Clamp(ox1 + 120, 800 - dw, 0)) < 0.01
              && Math.Abs(v.TestOffsetY - Math.Clamp(oy1 - 70, 533 - dh, 0)) < 0.01,
              "pan works when image bigger");

        v.Measure(new Size(1000, 667));
        v.Arrange(new Rect(new Point(0, 0), new Size(1000, 667)));
        ox1 = v.TestOffsetX;
        oy1 = v.TestOffsetY;
        Check(ox1 <= 0.01 && ox1 >= 1000 - dw - 0.01 && oy1 <= 0.01 && oy1 >= 667 - dh - 0.01,
              "resize: still clamped");

        v.SetZoom(0.2);
        ox1 = v.TestOffsetX;
        oy1 = v.TestOffsetY;
        dw = v.TestDisplayedWidth;
        dh = v.TestDisplayedHeight;
        Check(dw <= 1000 && Math.Abs(ox1 - (1000 - dw) / 2) < 0.6 && Math.Abs(oy1 - (667 - dh) / 2) < 0.6,
              $"zoom-out below viewport recenters (ox={ox1:R} oy={oy1:R} disp={dw:0.#}x{dh:0.#})");

        Check(Math.Abs(v.Zoom - 0.2) < 0.01, $"zoom value roundtrip ({v.Zoom:0.###})");
    }

    private static void TestDpiNormalization()
    {
        string dir = Path.Combine(Path.GetTempPath(), "opencode");
        Directory.CreateDirectory(dir);

        foreach (double dpi in new[] { 72.0, 350.0 })
        {
            string path = Path.Combine(dir, $"dpi_{(int)dpi}.png");
            var src = MakeSource(120, 80, dpi, dpi);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            using (var fs = File.Create(path))
            {
                enc.Save(fs);
            }

            var info = ImageLoader.GetInfo(path);
            var loaded = ImageLoader.LoadScaled(path, info, 4096, 4096);
            Check(Math.Abs(loaded.DpiX - 96) < 0.01 && Math.Abs(loaded.DpiY - 96) < 0.01
                  && loaded.PixelWidth == 120 && loaded.PixelHeight == 80,
                  $"dpi {dpi} -> 96 (got {loaded.DpiX:0.#}, {loaded.PixelWidth}x{loaded.PixelHeight})");
        }
    }

    private static void TestShadows()
    {
        var src = MakeFlat(255, 240, 240, 240, 120, 120, 120, 10, 10, 10);
        var out1 = AdjustmentsProcessor.Apply(src, 1.0, 1.0);
        var out0 = AdjustmentsProcessor.Apply(src, 0.0, 1.0);
        Check(out1 is not null && out0 is not null, "shadows apply");

        var p = ReadPixels(out1!);
        var q0 = ReadPixels(out0!);
        Check(diff(p.dark, q0.dark) >= 6, $"dark lifted from near-black ({p.dark.g} vs {q0.dark.g})");
        Check(Math.Abs(p.mid.g - q0.mid.g) <= 4, $"EV shadow mask spares midtones ({q0.mid.g} -> {p.mid.g})");
        Check(Math.Abs(p.bright.g - q0.bright.g) <= 2, $"bright untouched ({p.bright.g} vs {q0.bright.g})");
        Check(p.dark.r == p.dark.g && p.dark.g == p.dark.b, "shadow lift keeps grays neutral");

        var outN = AdjustmentsProcessor.Apply(src, -1.0, 1.0);
        var pN = ReadPixels(outN!);
        Check(pN.bright.g == q0.bright.g, "darkened bright not above base");
        Check(diff(pN.dark, q0.dark) >= 6, $"dark darkened heavily ({pN.dark.g} vs {q0.dark.g})");
        Check(Math.Abs(pN.mid.g - q0.mid.g) <= 4, $"EV shadow mask spares midtones on darken ({q0.mid.g} -> {pN.mid.g})");
        Check(Math.Abs(pN.bright.g - q0.bright.g) <= 2, "bright untouched on darken");
        Check(p.dark.g > q0.dark.g && p.bright.g == q0.bright.g, "shadow lift lightens only darks");
    }

    private static void TestShadowsHighlightsLocal()
    {
        // Bright striped region (lin 0.6 / 0.8) next to a dark textured one (lin 0.008 / 0.016).
        static Raw16Image Scene(int w, int h)
        {
            var img = new Raw16Image(w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool hi = ((x / 2) & 1) == 0;
                    double v = x < w / 2 ? (hi ? 0.8 : 0.6) : (hi ? 0.016 : 0.008);
                    ushort u = (ushort)(v * 65535.0);
                    int i = y * w + x;
                    img.R[i] = u; img.G[i] = u; img.B[i] = u;
                }
            return img;
        }
        static double Contrast(Raw16Image img, int x)
        {
            int i = img.H / 2 * img.W + x;
            int a = img.G[i], b = img.G[i + 2];
            return Math.Abs(a - b) / (double)Math.Max(a + b, 1);
        }

        var scene = Scene(400, 200);
        var neutral = Adjust16.Apply(scene, 0.0, 1.0, null, out _);
        var hlDown = Adjust16.Apply(scene, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Highlights = -1.0 });
        int bx = 100, dx = 300;
        double c0 = Contrast(neutral, bx), c1 = Contrast(hlDown, bx);
        Check(hlDown.G[100 * 400 + bx] < neutral.G[100 * 400 + bx], "SH: highlights -100 darkens bright region");
        Check(c1 >= 0.8 * c0, $"SH: highlights -100 keeps relative local contrast in bright region ({c0:0.###} -> {c1:0.###})");
        Check(Math.Abs(hlDown.G[100 * 400 + dx] - neutral.G[100 * 400 + dx]) <= 64, "SH: highlights -100 leaves dark region alone");

        var shUp = Adjust16.Apply(scene, 1.0, 1.0, null, out _);
        double s0 = Contrast(neutral, dx), s1 = Contrast(shUp, dx);
        Check(shUp.G[100 * 400 + dx] > neutral.G[100 * 400 + dx], "SH: shadows +100 lifts dark region");
        // Reference: a global exposure push reaching the same dark level (tone curve/encode shape included).
        Raw16Image? best = null;
        int bestErr = int.MaxValue;
        for (double ev = 0.2; ev <= 3.0; ev += 0.05)
        {
            var e = Adjust16.Apply(scene, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Exposure = ev });
            int err = Math.Abs(e.G[100 * 400 + dx] - shUp.G[100 * 400 + dx]);
            if (err < bestErr) { bestErr = err; best = e; }
        }
        double sE = Contrast(best!, dx);
        Check(s1 >= 0.85 * sE, $"SH: shadows +100 keeps dark texture like an exposure push ({s0:0.###} -> {s1:0.###}, exposure ref {sE:0.###})");
        Check(Math.Abs(shUp.G[100 * 400 + bx] - neutral.G[100 * 400 + bx]) <= 64, "SH: shadows +100 leaves bright region alone");

        // Highlights +100 on a gray ramp 0.3..1.0: monotonic, no clipped plateau.
        int rw = 701;
        var ramp = new Raw16Image(rw, 4);
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < rw; x++)
            {
                ushort u = (ushort)((0.3 + 0.7 * x / (rw - 1.0)) * 65535.0);
                int i = y * rw + x;
                ramp.R[i] = u; ramp.G[i] = u; ramp.B[i] = u;
            }
        var rampN = Adjust16.Apply(ramp, 0.0, 1.0, null, out _);
        var rampUp = Adjust16.Apply(ramp, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Highlights = 1.0 });
        bool mono = true;
        for (int x = 10; x < rw; x += 10)
            if (rampUp.G[2 * rw + x] <= rampUp.G[2 * rw + x - 10]) { mono = false; break; }
        Check(mono, "SH: highlights +100 keeps ramp strictly increasing (no clipped plateau)");
        Check(rampUp.G[2 * rw + 350] > rampN.G[2 * rw + 350], $"SH: highlights +100 brightens upper tones ({rampN.G[2 * rw + 350]} -> {rampUp.G[2 * rw + 350]})");

        // 8-bit path: same local behavior.
        var src8 = MakeStripes8(240, 200, 120);
        var n8 = ReadRow(AdjustmentsProcessor.Apply(src8, 0.0, 1.0, null, out _, extra: null)!, 60, 60);
        var h8a = ReadRow(AdjustmentsProcessor.Apply(src8, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Highlights = -1.0 })!, 60, 60);
        var h8b = ReadRow(AdjustmentsProcessor.Apply(src8, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Highlights = -1.0 })!, 60, 62);
        var n8b = ReadRow(AdjustmentsProcessor.Apply(src8, 0.0, 1.0, null, out _, extra: null)!, 60, 62);
        Check(h8a.g < n8.g, $"SH: 8-bit highlights -100 darkens ({n8.g} -> {h8a.g})");
        double r8n = Math.Abs(n8.g - n8b.g) / (double)(n8.g + n8b.g), r8h = Math.Abs(h8a.g - h8b.g) / (double)(h8a.g + h8b.g);
        Check(r8h >= 0.8 * r8n, $"SH: 8-bit highlights -100 keeps relative stripe contrast ({r8n:0.###} -> {r8h:0.###})");

        if (Adjust16.GpuAvailable)
        {
            var big = Scene(2400, 1800);
            var cpu = Adjust16.Apply(big, 0.6, 1.0, null, out _, extra: new PhotoAdjustments { Highlights = -0.8 });
            var gpu = Adjust16.TryApplyGpu(big, 0.6, 1.0, null, out _, extra: new PhotoAdjustments { Highlights = -0.8 });
            Check(gpu is not null, "SH: gpu shadows/highlights runs");
            if (gpu is not null)
            {
                int max = 0;
                for (int i = 0; i < cpu.G.Length; i += 13) max = Math.Max(max, Math.Abs(cpu.G[i] - gpu.G[i]));
                Check(max <= 128, $"SH: gpu matches cpu (max diff {max})");
            }
        }
    }

    private static BitmapSource MakeStripes8(int w, int h, int x0)
    {
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                byte v = x < x0 ? (((x / 2) & 1) == 0 ? (byte)250 : (byte)215) : (byte)20;
                int o = y * stride + x * 4;
                buf[o] = v; buf[o + 1] = v; buf[o + 2] = v; buf[o + 3] = 255;
            }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static void TestGamma()
    {
        var src = MakeFlat(255, 240, 240, 240, 120, 120, 120, 10, 10, 10);
        var out1 = AdjustmentsProcessor.Apply(src, 0.0, 1.4);
        var out0 = AdjustmentsProcessor.Apply(src, 0.0, 1.0);
        Check(diff(ReadPixels(out1!).mid, ReadPixels(out0!).mid) > 8, "gamma brightens midtones");
        Check(Math.Abs(ReadPixels(out1!).bright.g - 240) <= 5, "gamma keeps near-white (?5 lvl)");
    }

    private static int diff((byte b, byte g, byte r) a, (byte b, byte g, byte r) c) => Math.Abs(a.g - c.g);

    private static void TestHistogram()
    {
        foreach (var v in new[] { 10, 120, 240 })
        {
            var src = MakeFlat(64, v, v, v, v, v, v, v, v, v);
            var hist = AdjustmentsProcessor.ComputeHistogram(src);
            Check(hist is not null, $"histogram compute {v}");
            Check(ArgMax(hist!.Lum) == v, $"lum peak=={v} (got {ArgMax(hist.Lum)})");
            Check(hist.R[v] == 192 && hist.G[v] == 192 && hist.B[v] == 192, $"per-channel bin {v}");
        }

        var flat = MakeFlat(64, 240, 240, 240, 120, 120, 120, 10, 20, 30);
        var hist2 = AdjustmentsProcessor.Apply(flat, 0.0, 1.0, out var h2);
        Check(hist2 is not null && h2 is not null, "apply histogram out");
        Check(h2!.Lum[19] == 64 && h2.Lum[120] == 64 && h2.Lum[240] == 64, "apply-out lum bins distinct");
    }

    private static void TestAutoStretch()
    {
        var ramp = MakeRampSource();
        var without = AdjustmentsProcessor.Apply(ramp, 0.0, 1.0);
        var w0 = ReadRow(without!, 0);
        var w2 = ReadRow(without!, 2);
        Check(w0.g == 64 && w2.g == 191, "neutral leaves narrow range intact");

        var st = AdjustmentsProcessor.ComputeAutoStretch(ramp);
        Check(st is not null && st.Length == 2 && st[0] == 64 && st[1] == 190,
              $"auto-stretch bounds lo=64 hi=190 (got {Fmt(st)})");

        var full = MakeFlat(255, 255, 255, 255, 120, 120, 120, 0, 0, 0);
        Check(AdjustmentsProcessor.ComputeAutoStretch(full) is null, "full range -> no stretch");

        var flatS = MakeFlat(64, 128, 128, 128, 128, 128, 128, 128, 128, 128);
        Check(AdjustmentsProcessor.ComputeAutoStretch(flatS) is null, "flat image -> no stretch");

        var wb = MakeWbSource();
        Check(AdjustmentsProcessor.ComputeAutoStretch(wb) is not null, "wb fixture triggers stretch");

        var lifted = AdjustmentsProcessor.Apply(ramp, 0.5, 1.0);
        var l0 = ReadRow(lifted!, 0);
        var l2 = ReadRow(lifted!, 2);
        Check(Math.Abs(l0.g - 64) <= 40, $"shadow lift raises tone, no full global stretch ({l0.g})");
        Check(Math.Abs(l2.g - 191) <= 2, $"shadow lift leaves bright rows intact ({l2.g})");

        var wbOut = AdjustmentsProcessor.Apply(wb, 0.45, 1.0);
        int Spread(int row, int col)
        {
            var px = ReadRow(wbOut!, row, col);
            return Math.Max(Math.Abs(px.r - px.g), Math.Max(Math.Abs(px.g - px.b), Math.Abs(px.r - px.b)));
        }
        Check(Spread(0, 25) <= 1 && Spread(0, 50) <= 1 && Spread(0, 75) <= 1 && Spread(1, 50) <= 1,
              $"neutral grays stay neutral under shadows ({Spread(0, 25)},{Spread(0, 50)},{Spread(0, 75)},{Spread(1, 50)})");
    }

    private static double EncodeSrgbH(double lin) =>
        lin <= 0.0031308 ? lin * 12.92 : 1.055 * Math.Pow(lin, 1.0 / 2.4) - 0.055;

    private static void TestManualStretch()
    {
        var map = new ManualStretchMap();
        Check(!map.HasEffect && map.Count == 0, "manual map starts neutral");
        Check(Near(map.Map(-2.0), -2.0) && Near(map.Map(1.5), 1.5), "neutral map is identity in EV");

        double evIn = PhotoOps.DisplayFractionToEv(0.5, 1.0);
        double evOut = PhotoOps.DisplayFractionToEv(0.7, 1.0);
        map.Upsert(evIn, evOut);
        Check(Near(map.Map(evIn), evOut), "knot EV output honored");
        Check(Near(map.Inverse(evOut), evIn), "inverse maps knot back in EV");
        Check(Near(map.Map(PhotoOps.ToneEvMin), PhotoOps.ToneEvMin), "EV low endpoint anchored");
        Check(Near(map.Map(PhotoOps.ToneEvMax), PhotoOps.ToneEvMax), "EV high endpoint anchored");
        Check(map.Map(-6.0) > -6.0 && map.Map(-6.0) < 1.0, "below-knot stretch lifts shadows moderately");

        bool monotonic = true;
        double prev = map.Map(PhotoOps.ToneEvMin - 1.0);
        for (int i = 1; i <= 512; i++)
        {
            double ev = PhotoOps.ToneEvMin + (PhotoOps.ToneEvMax - PhotoOps.ToneEvMin) * i / 512.0;
            double v = map.Map(ev);
            if (v < prev - 1e-9) monotonic = false;
            prev = v;
        }
        Check(monotonic, "manual EV map monotonic");

        var src = MakeRampSource();
        var plain = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _);
        Check(plain is not null, "apply with null manual");
        var stretched = AdjustmentsProcessor.Apply(src, 0.0, 1.0, map, out _);
        Check(stretched is not null, "apply with manual map");
        var r0 = ReadRow(stretched!, 0);
        var r1 = ReadRow(stretched!, 1);
        var r2 = ReadRow(stretched!, 2);
        double Expected(int c)
        {
            double lum = Math.Pow(c / 255.0, 2.2);
            double ev = Math.Log2(Math.Max(lum, 1e-10) / PhotoOps.ToneGrey);
            double eo = map.Map(ev);
            double oLin = PhotoOps.ToneGrey * Math.Pow(2.0, Math.Min(eo, PhotoOps.ToneEvMax));
            return Math.Pow(Math.Max(oLin, 0.0), 1.0 / 2.2) * 255.0;
        }
        Check(Math.Abs(r0.g - Expected(64)) <= 1.5 && Math.Abs(r1.g - Expected(128)) <= 1.5 && Math.Abs(r2.g - Expected(191)) <= 1.5,
              $"8-bit manual EV map applied through tone LUT ({r0.g}/{Expected(64):0}, {r1.g}/{Expected(128):0}, {r2.g}/{Expected(191):0})");
        Check(Math.Abs(r1.g - Expected(128)) < Math.Abs(r1.g - 128), "8-bit knot actually moves midtone");
        Check(r0.r == r0.g && r0.g == r0.b && r2.r == r2.g && r2.g == r2.b, "manual map preserves gray");

        var clone = map.Clone();
        clone.Upsert(-5.0, -6.0);
        Check(map.Count == 1 && clone.Count == 2, "clone isolation");
        Check(Near(map.Map(evIn), evOut), "clone edit does not leak into original");

        var empty = new ManualStretchMap();
        Check(!empty.HasEffect, "empty map has no effect");

        var neutral = new ManualStretchMap();
        Check(SamePixels(
            AdjustmentsProcessor.Apply(src, 0.0, 1.0, neutral, out _)!,
            AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _)!),
              "empty manual map applies as identity");
    }

    private static void TestStretchScene()
    {
        var map = new ManualStretchMap();
        map.Upsert(0.0, 1.0);

        Raw16Image FlatRaw(double v)
        {
            var img = new Raw16Image(32, 32);
            ushort u = (ushort)Math.Round(v * 65535.0);
            for (int i = 0; i < img.G.Length; i++) img.R[i] = img.G[i] = img.B[i] = u;
            return img;
        }
        double MeanG(Raw16Image img) { double s = 0; for (int i = 0; i < img.G.Length; i++) s += img.G[i]; return s / img.G.Length / 65535.0; }

        var baseOnly = Adjust16.Apply(FlatRaw(0.18), 0.0, 1.0, null, out _);
        var stretchOnly = Adjust16.Apply(FlatRaw(0.18), 0.0, 1.0, map, out _);
        Check(MeanG(stretchOnly) > MeanG(baseOnly) + 0.05, $"scene EV knot brightens 0.18 EV-0 scene ({MeanG(baseOnly):0.000} -> {MeanG(stretchOnly):0.000})");

        var withExp = Adjust16.Apply(FlatRaw(0.18), 0.0, 1.0, map, out _,
            extra: new PhotoAdjustments { Exposure = 1.0 });
        var sceneShift = Adjust16.Apply(FlatRaw(0.36), 0.0, 1.0, map, out _);
        Check(Math.Abs(MeanG(withExp) - MeanG(sceneShift)) < 0.01,
              $"stretch pinned to scene: exposure +1EV == scene at +1EV ({MeanG(withExp):0.000} vs {MeanG(sceneShift):0.000})");

        var noExpStretch = Adjust16.Apply(FlatRaw(0.18), 0.0, 1.0, map, out _);
        var expAfterStretch = Adjust16.Apply(FlatRaw(0.18), 0.0, 1.0, map, out _,
            extra: new PhotoAdjustments { Exposure = 1.0 });
        Check(MeanG(expAfterStretch) > MeanG(noExpStretch), "slider still acts under the curve, not duplicated by it");

        double evPick = PhotoOps.DisplayFractionToEv(0.3, 1.0);
        Check(evPick < 0, $"pick conversion: display 0.3 maps to negative EV ({evPick:0.##})");
        Check(Math.Abs(PhotoOps.EvToDisplayFraction(evPick, 1.0) - 0.3) < 0.005, "display<->EV conversion roundtrip");

        var hist = Adjust16.Apply(FlatRaw(0.18), 0.0, 1.0, map, out var histData).G;
        Check(histData is not null, "stretch path emits histogram");
    }

    private static void TestKnotsSliders()
    {
        var m = new ManualStretchMap();
        m.Upsert(-2.0, -1.0);
        var s = PhotoOps.KnotsToSliders(m.Knots);
        Check(Math.Abs(s.Exposure) < 0.001, $"shadow knot leaves exposure at 0 (got {s.Exposure:0.###})");
        Check(s.Shadows > 90 && s.Shadows <= 100, $"shadow knot hits Shadows slider cap (got {s.Shadows:0.#})");
        Check(Math.Abs(s.Highlights) < 5 && Math.Abs(s.Whites) < 5, $"shadow knot does not leak to Highlights/Whites (hl={s.Highlights:0.#} wh={s.Whites:0.#})");
        Check(Math.Abs(s.Blacks) < 5, $"shadow knot (In=-2) outside Blacks bucket (bl={s.Blacks:0.#})");

        var m2 = new ManualStretchMap();
        m2.Upsert(-0.5, 0.5);
        var s2 = PhotoOps.KnotsToSliders(m2.Knots);
        Check(Math.Abs(s2.Exposure - 1.0) < 0.05, $"midtone knot -> Exposure +1EV (got {s2.Exposure:0.###})");

        var m3 = new ManualStretchMap();
        m3.Upsert(2.5, 3.2);
        var s3 = PhotoOps.KnotsToSliders(m3.Knots);
        Check(s3.Whites > 30 && s3.Whites < 60, $"bright knot -> Whites ~44 (got {s3.Whites:0.#})");

        var m4 = new ManualStretchMap();
        m4.Upsert(-3.0, -2.0);
        var s4 = PhotoOps.KnotsToSliders(m4.Knots);
        Check(s4.Blacks > 70 && s4.Blacks < 95, $"deep-shadow knot -> Blacks ~83 (got {s4.Blacks:0.#})");

        var m5 = new ManualStretchMap();
        m5.Upsert(1.5, 2.5);
        var s5 = PhotoOps.KnotsToSliders(m5.Knots);
        Check(s5.Highlights > 50 && s5.Highlights < 85, $"highlight knot -> Highlights ~81 (got {s5.Highlights:0.#})");
    }

    private static bool SamePixels(WriteableBitmap a, WriteableBitmap b)
    {
        if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight) return false;
        int n = a.PixelWidth * a.PixelHeight * 4;
        var ba = new byte[n];
        var bb = new byte[n];
        a.CopyPixels(ba, a.PixelWidth * 4, 0);
        b.CopyPixels(bb, b.PixelWidth * 4, 0);
        for (int i = 0; i < n; i++)
            if (ba[i] != bb[i]) return false;
        return true;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 0.001;

    private static void TestTriX()
    {
        var src = MakeFlat(255, 255, 255, 255, 128, 128, 128, 0, 0, 0);
        var a1 = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _, MonoMode.TriX, 777);
        var a2 = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _, MonoMode.TriX, 777);
        var b = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _, MonoMode.TriX, 911);
        Check(a1 is not null && SamePixels(a1, a2), "trix grain deterministic (same seed)");
        Check(!SamePixels(a1, b), "trix grain differs (different seed)");

        var m = ReadPixels(a1!);
        Check(m.dark.b == m.dark.g && m.dark.g == m.dark.r, "trix channels collapsed");
        Check(m.dark.g <= 8 && m.dark.g >= 1, "trix black toe deep");
        Check(m.bright.g >= 250, "trix white shoulder holds");

        var doc = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _, MonoMode.Documentary, 777);
        float trixMid = RowMean(a1!, 1);
        float docMid = RowMean(doc!, 1);
        Check(trixMid > docMid + 3.0f, $"trix midtone punchier (trix {trixMid:0.##} vs doc {docMid:0.##})");

        var ramp = MakeRampSource();
        var rm = AdjustmentsProcessor.Apply(ramp, 0.0, 1.0, null, out _, MonoMode.TriX, 5);
        int r0 = ReadRow(rm!, 0).g, r1 = ReadRow(rm!, 1).g, r2 = ReadRow(rm!, 2).g;
        Check(r0 < r1 && r1 < r2, "trix monotonic on ramp");

        float midNoise = RowMean(a1!, 1);
        Check(Math.Abs(midNoise - 140) < 12, $"grain mean near trix curve mid ({midNoise:0.#})");
    }

    private static void TestRaw()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imgviewer_rawtest"));
        foreach (var f in new[] { "sample1.rw2", "sample1.nef" })
        {
            string src = Path.Combine(Path.GetTempPath(), "opencode", "rawsamples", f);
            if (!File.Exists(src))
            {
                Check(false, $"raw sample present: {f}");
                continue;
            }
            Check(ImageLoader.IsRaw(src), $"raw extension detected ({f})");

            var info = ImageLoader.GetInfo(src);
            Check(info.Width > 0 && info.Height > 0, $"raw info dims {f}: {info.Width}x{info.Height}");
            Check(info.RotatedQuarter is false, $"raw orientation baked ({f})");

            var half = ImageLoader.LoadScaled(src, info, info.Width, info.Height);
            Check(half is not null, $"raw full load ok ({f})");
            if (half is null) continue;

            var buf = new byte[half.PixelWidth * 4];
            half.CopyPixels(new Int32Rect(0, half.PixelHeight / 2, half.PixelWidth, 1), buf, half.PixelWidth * 4, 0);
            double bMean = 0, gMean = 0, rMean = 0;
            for (int i = 0; i < half.PixelWidth; i++)
            {
                bMean += buf[i * 4];
                gMean += buf[i * 4 + 1];
                rMean += buf[i * 4 + 2];
            }
            bMean /= half.PixelWidth; gMean /= half.PixelWidth; rMean /= half.PixelWidth;
            Check(bMean > 5 && gMean > 5 && rMean > 5 && bMean < 250, $"raw midrow channels sane ({f}) B={bMean:0.#} G={gMean:0.#} R={rMean:0.#}");
            Check(bMean != gMean || gMean != rMean, $"raw color not collapsed ({f})");

            var processed = AdjustmentsProcessor.Apply(half, -10.0, 1.2, null, out _, MonoMode.None, 1);
            Check(processed is not null, $"raw adjustments pipeline ({f})");

            Debug.Log($"RAW TEST {f}: info={info.Width}x{info.Height} full={half.PixelWidth}x{half.PixelHeight}");
        }
    }

    private static void TestGpu()
    {
        string name = Adjust16.GpuDeviceName;
        if (name is null)
        {
            Console.WriteLine("gpu: brak sprzÄ™towego GPU, test pominiÄ™ty");
            return;
        }
        Console.WriteLine($"gpu: {name}");

        string src = Path.Combine(Path.GetTempPath(), "opencode", "rawsamples", "sample1.rw2");
        if (!File.Exists(src))
        {
            Check(false, "gpu sample present: sample1.rw2");
            return;
        }

        var base16 = RawDecoder.Decode16(src, halfSize: false);
        var extra = new PhotoAdjustments
        {
            Contrast = 0.25,
            Saturation = 1.2,
            Temperature = 0.15,
            Clarity = 0.45,
            Sharpen = 0.4,
            Highlights = -0.3,
            Dehaze = 0.2,
            Denoise = 0.4
        };

        var swCpu = System.Diagnostics.Stopwatch.StartNew();
        var cpu = Adjust16.Apply(base16, 0.3, 1.15, null, out var histCpu, mono: MonoMode.TriX, grainSeed: 555, extra: extra);
        swCpu.Stop();

        var swGpu = System.Diagnostics.Stopwatch.StartNew();
        var gpu = Adjust16.TryApplyGpu(base16, 0.3, 1.15, null, out var histGpu, mono: MonoMode.TriX, grainSeed: 555, extra: extra);
        swGpu.Stop();

        Check(gpu is not null, "gpu pipeline returns image");
        if (gpu is null) return;

        Check(gpu.W == cpu.W && gpu.H == cpu.H, $"gpu dims match ({gpu.W}x{gpu.H})");

        long sum = 0;
        int max = 0;
        long cnt = 0;
        for (int i = 0; i < cpu.G.Length; i += 7)
        {
            int dr = Math.Abs(cpu.R[i] - gpu.R[i]);
            int dg = Math.Abs(cpu.G[i] - gpu.G[i]);
            int db = Math.Abs(cpu.B[i] - gpu.B[i]);
            int d = Math.Max(dr, Math.Max(dg, db));
            sum += dr + dg + db;
            if (d > max) max = d;
            cnt++;
        }
        double mean = sum / (double)(cnt * 3);
        Check(mean < 8.0, $"gpu vs cpu mean abs diff ({mean:0.##}, max {max})");
        Console.WriteLine($"gpu: cpu={swCpu.ElapsedMilliseconds}ms gpu={swGpu.ElapsedMilliseconds}ms meanDiff={mean:0.###} maxDiff={max}");

        var stretchGpu = new ManualStretchMap();
        stretchGpu.Upsert(0.0, 0.8);
        stretchGpu.Upsert(-2.5, -2.2);
        var cpu2 = Adjust16.Apply(base16, 0.3, 1.15, stretchGpu, out _, extra: extra);
        var gpu2 = Adjust16.TryApplyGpu(base16, 0.3, 1.15, stretchGpu, out _, extra: extra);
        Check(gpu2 is not null, "gpu stretch parity run");
        if (gpu2 is not null)
        {
            long sum2 = 0;
            int max2 = 0;
            long cnt2 = 0;
            for (int i = 0; i < cpu2.G.Length; i += 7)
            {
                int d = Math.Max(Math.Abs(cpu2.R[i] - gpu2.R[i]),
                    Math.Max(Math.Abs(cpu2.G[i] - gpu2.G[i]), Math.Abs(cpu2.B[i] - gpu2.B[i])));
                sum2 += d;
                if (d > max2) max2 = d;
                cnt2++;
            }
            double mean2 = sum2 / (double)cnt2;
            Check(mean2 < 8.0, $"gpu vs cpu stretch mean abs diff ({mean2:0.##}, max {max2})");
        }

        var gpuNoop = Adjust16.TryApplyGpu(base16, 0.0, 1.0, null, out _, extra: new PhotoAdjustments());
        Check(gpuNoop is null, "gpu pomija brak operacji (neutralny obsÅ‚uguje CPU)");

        var cam = new CameraToneCurve(new[]
        {
            new double[] { 0.011, 0.028 }, new double[] { 0.046, 0.09 }, new double[] { 0.18, 0.44 },
            new double[] { 0.203, 0.494 }, new double[] { 0.27, 0.6 }, new double[] { 0.526, 0.803 }
        });
        var cpuCam = Adjust16.Apply(base16, 0.3, 1.15, null, out _, extra: extra, cameraTone: cam);
        var gpuCam = Adjust16.TryApplyGpu(base16, 0.3, 1.15, null, out _, extra: extra, cameraTone: cam);
        Check(gpuCam is not null, "gpu camera tone run");
        if (gpuCam is not null && cpuCam is not null)
        {
            long sum3 = 0;
            int max3 = 0;
            long cnt3 = 0;
            for (int i = 0; i < cpuCam.G.Length; i += 7)
            {
                int d = Math.Max(Math.Abs(cpuCam.R[i] - gpuCam.R[i]),
                    Math.Max(Math.Abs(cpuCam.G[i] - gpuCam.G[i]), Math.Abs(cpuCam.B[i] - gpuCam.B[i])));
                sum3 += d;
                if (d > max3) max3 = d;
                cnt3++;
            }
            double mean3 = sum3 / (double)cnt3;
            Check(mean3 < 8.0, $"gpu vs cpu camera tone mean abs diff ({mean3:0.##}, max {max3})");
        }
        var neutralCamRef = Adjust16.RenderNeutral(MakeFlat(0.18), cam);
        var neutralCamPlain = Adjust16.RenderNeutral(MakeFlat(0.18));
        Check(CameraMean(neutralCamRef) > CameraMean(neutralCamPlain) + 0.05, $"camera tone neutral brighter at grey ({CameraMean(neutralCamRef):0.####} vs {CameraMean(neutralCamPlain):0.####})");
        var curveGain = Adjust16.Apply(LinearRender.ApplyGain(MakeFlat(0.18), 1.0, 0.0), 0.0, 1.0, null, out _, cameraTone: cam);
        Check(CameraMean(curveGain) > CameraMean(neutralCamRef), $"camera tone exposure responds ({CameraMean(curveGain):0.####} > {CameraMean(neutralCamRef):0.####})");

        bool prevEnabled = Adjust16.GpuEnabled;
        Adjust16.GpuEnabled = false;
        var disabled = Adjust16.TryApplyGpu(base16, 0.3, 1.15, null, out _, mono: MonoMode.TriX, extra: extra);
        Adjust16.GpuEnabled = prevEnabled;
        Check(disabled is null, "gpu wyÅ‚Ä…czony -> fallback CPU");
        Console.WriteLine($"gpu status: {Adjust16.GpuStatus}");

        var ramp = new Raw16Image(2048, 2048);
        for (int x = 0; x < 2048; x++)
        {
            double lin = 0.002 + 0.898 * x / 2047.0;
            ushort u = (ushort)Math.Clamp(Math.Round(lin * 65535.0), 0, 65535);
            for (int y = 0; y < 2048; y++) { ramp.R[y * 2048 + x] = u; ramp.G[y * 2048 + x] = u; ramp.B[y * 2048 + x] = u; }
        }
        var rampNeutral = Adjust16.RenderNeutral(ramp, cam);
        var rampDh = Adjust16.Apply(ramp, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Dehaze = 0.2 }, cameraTone: cam);
        var rampDhNeg = Adjust16.Apply(ramp, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Dehaze = -0.2 }, cameraTone: cam);
        int row = 1024;
        double midNeutral = 0, midDh = 0, midDhNeg = 0;
        for (int x = 768; x < 1280; x++)
        {
            midNeutral += rampNeutral.G[row * 2048 + x] / 65535.0;
            midDh += rampDh.G[row * 2048 + x] / 65535.0;
            midDhNeg += rampDhNeg.G[row * 2048 + x] / 65535.0;
        }
        midNeutral /= 512; midDh /= 512; midDhNeg /= 512;
        Check(Math.Abs(midDh - midNeutral) < 0.09, $"camera dehaze +20 moderate at midtone ({midDh:0.###} vs {midNeutral:0.###})");
        Check(Math.Abs(midDhNeg - midNeutral) < 0.09, $"camera dehaze -20 moderate at midtone ({midDhNeg:0.###} vs {midNeutral:0.###})");
        var jpegLutPos = PhotoOps.BuildChannelLuts(new PhotoAdjustments { Dehaze = 0.2 });
        var jpegLutNeg = PhotoOps.BuildChannelLuts(new PhotoAdjustments { Dehaze = -0.2 });
        double sumG = 0, sumN = 0; long cntG = 0;
        for (int x = 0; x < 2048; x++)
        {
            byte n8 = (byte)Math.Clamp(Math.Round(rampNeutral.G[row * 2048 + x] / 257.0), 0, 255);
            double jPos = jpegLutPos.G[n8] / 255.0;
            double jNeg = jpegLutNeg.G[n8] / 255.0;
            sumG += Math.Abs(rampDh.G[row * 2048 + x] / 65535.0 - jPos);
            sumN += Math.Abs(rampDhNeg.G[row * 2048 + x] / 65535.0 - jNeg);
            cntG++;
        }
        double mA = sumG / cntG, mB = sumN / cntG;
        Check(mA < 0.025, $"camera dehaze +20 matches JPEG-path response (mean {mA:0.###})");
        Check(mB < 0.025, $"camera dehaze -20 matches JPEG-path response (mean {mB:0.###})");
        var rampDhGpu = Adjust16.TryApplyGpu(ramp, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Dehaze = 0.2 }, cameraTone: cam);
        Check(rampDhGpu is not null, "gpu camera dehaze run");
        if (rampDhGpu is not null)
        {
            long s4 = 0; long c4 = 0;
            for (int i = 0; i < rampDh.R.Length; i += 3)
            {
                s4 += Math.Max(Math.Abs(rampDh.R[i] - rampDhGpu.R[i]),
                    Math.Max(Math.Abs(rampDh.G[i] - rampDhGpu.G[i]), Math.Abs(rampDh.B[i] - rampDhGpu.B[i])));
                c4++;
            }
            double m4 = s4 / (double)c4;
            Check(m4 < 8.0, $"gpu vs cpu camera dehaze mean abs diff ({m4:0.##})");
        }

        static Raw16Image MakeFlat(double v)
        {
            var img = new Raw16Image(8, 8);
            ushort u = (ushort)Math.Clamp(v * 65535.0, 0, 65535);
            for (int i = 0; i < img.R.Length; i++) { img.R[i] = u; img.G[i] = u; img.B[i] = u; }
            return img;
        }

        static double CameraMean(Raw16Image img) { double s = 0; for (int i = 0; i < img.G.Length; i++) s += img.G[i]; return s / img.G.Length / 65535.0; }
    }

    private static void TestLightroom()
    {
        var sceneLut = PhotoOps.GetToneLut(0, 0, 0, true);
        Check(sceneLut.Length == PhotoOps.ToneEvN, "LC: neutral tone map is the Reinhard base curve (4096 entries)");
        Check(Math.Abs(PhotoOps.ToneLutEv(0.0, sceneLut) - 0.189) < 0.01, "LC: neutral tone map keeps grey near grey");
        var dispLut = PhotoOps.GetToneLut(0, 0, 0, false);
        Check(Math.Abs(PhotoOps.ToneLutEv(0.0, dispLut) - 0.18) < 0.005, "LC: neutral display LUT is identity at grey");

        var scene = PhotoOps.BuildToneLutScene(0, 0, 0);
        Check(Math.Abs(PhotoOps.ToneLutEv(Math.Log2(0.18 / 0.18), scene) - 0.18) < 0.02, "LC: grey 0.18 -> around 0.18 (Reinhard)");
        Check(PhotoOps.ToneLutEv(Math.Log2(1.0 / 0.18), scene) < 0.9, "LC: Reinhard rolloff keeps highlights below white");
        Check(PhotoOps.ToneLutEv(Math.Log2(0.3 / 0.18), scene) > 0.2 && PhotoOps.ToneLutEv(Math.Log2(0.3 / 0.18), scene) < 0.35, "LC: scene tone map lifts grey area moderately");

        var c60 = PhotoOps.BuildToneLutScene(0.6, 0, 0);
        Check(PhotoOps.ToneLutEv(2.0, c60) > PhotoOps.ToneLutEv(2.0, scene), "LC: contrast raises bright EVs");
        Check(PhotoOps.ToneLutEv(-3.0, c60) < PhotoOps.ToneLutEv(-3.0, scene), "LC: contrast lowers dark EVs");

        var w100 = PhotoOps.BuildToneLutScene(0, 1.0, 0);
        Check(PhotoOps.ToneLutEv(Math.Log2(0.9 / 0.18), w100) >= 0.999, "LC: whites +100 lets brights through to white (clip)");
        var wN = PhotoOps.BuildToneLutScene(0, -1.0, 0);
        Check(PhotoOps.ToneLutEv(Math.Log2(0.9 / 0.18), wN) < 0.7, "LC: whites -100 protects highlights");

        var bN = PhotoOps.BuildToneLutScene(0, 0, -1.0);
        Check(PhotoOps.ToneLutEv(-10.0, bN) < 0.01, "LC: blacks -100 crushes black to zero (soft knee)");
        var bP = PhotoOps.BuildToneLutScene(0, 0, 1.0);
        Check(PhotoOps.ToneLutEv(-10.0, bP) > 0.025 && PhotoOps.ToneLutEv(-10.0, bP) < 0.06, "LC: blacks +100 raises the black point (matte)");
        Check(Math.Abs(PhotoOps.ToneLutEv(0.0, bN) - 0.18) < 0.03, "LC: blacks -100 spares grey (gentle soft-knee)");

        var disp = PhotoOps.BuildToneLutDisplay(1.0, 0, 0);
        double lin05 = Math.Pow(0.5, 2.2);
        Check(PhotoOps.ToneLutEv(Math.Log2(lin05 / 0.18), disp) > lin05, "LC: display contrast + expands (S-curve gamma 2.2)");
        double lin10 = Math.Pow(0.10, 2.2);
        Check(PhotoOps.ToneLutEv(Math.Log2(lin10 / 0.18), disp) < lin05 * 0.28, "LC: display contrast + darkens shadows");
        Check(Math.Abs(PhotoOps.ToneLutEv(Math.Log2(1e-8), disp)) < 1e-4, "LC: display contrast holds black");

        var a = PhotoAdjustments.FromUi(0.0, 100, 0, -100, 0, 150, -100, 100, -100, -100, 0, 0);
        Check(Math.Abs(a.Contrast - 1.0) < 1e-9 && Math.Abs(a.Saturation - 0.0) < 1e-9 &&
              Math.Abs(a.Sharpen - 1.5) < 1e-9 && Math.Abs(a.Highlights - (-1.0)) < 1e-9 &&
              Math.Abs(a.Whites - 1.0) < 1e-9 && Math.Abs(a.Blacks - (-1.0)) < 1e-9 &&
              Math.Abs(a.Dehaze - (-1.0)) < 1e-9, "LC: FromUi maps ranges -100..100/0..150");
        Check(a.IsDefault == false, "LC: FromUi non-default settings");
        {
            bool mono = true; double prev = -1;
            for (int i = 0; i <= 100; i++) { double v = PhotoAdjustments.DehazeCurve(i); if (v <= prev) mono = false; prev = v; }
            Check(Math.Abs(PhotoAdjustments.DehazeCurve(4) - 1) < 1e-9 && Math.Abs(PhotoAdjustments.DehazeCurve(8) - 2) < 1e-9 &&
                  Math.Abs(PhotoAdjustments.DehazeCurve(6) - 1.5) < 1e-9 && Math.Abs(PhotoAdjustments.DehazeCurve(100) - 100) < 1e-9 &&
                  Math.Abs(PhotoAdjustments.DehazeCurve(-4) + 1) < 1e-9 && Math.Abs(PhotoAdjustments.DehazeCurve(-100) + 100) < 1e-9 && mono,
                  $"Dehaze curve: 4->1, 8->2, 100->100, symmetric, monotonic (50->{PhotoAdjustments.DehazeCurve(50):0.0})");
        }

        var satUi = PhotoAdjustments.FromUi(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Check(satUi.IsDefault, "LC: all sliders at 0 => neutral");

        var (gR, gG, gB) = PhotoOps.WbGains(1.0, 0.0);
        var (cR, cG, cB) = PhotoOps.WbGains(-1.0, 0.0);
        Check(Math.Abs(Math.Log(gR / gB) + Math.Log(cR / cB)) < 1e-9, "LC: temp symmetric R/B");
        Check(gR / gB > 7.0 && cB / cR > 7.0, $"LC: temp range wide (R/B x{gR / gB:0.0} at +100, B/R x{cB / cR:0.0} at -100)");
        var (nR, nG, nB) = PhotoOps.WbGains(0.0, 0.0);
        Check(Math.Abs(nR - 1) < 1e-12 && Math.Abs(nG - 1) < 1e-12 && Math.Abs(nB - 1) < 1e-12, "LC: wb 0/0 is identity");
        bool lumaKept = true;
        foreach (var (t, u) in new[] { (1.0, 0.0), (-1.0, 0.0), (0.4, -0.7), (-0.3, 1.0) })
        {
            var (a1, a2, a3) = PhotoOps.WbGains(t, u);
            lumaKept &= Math.Abs(0.2126 * a1 + 0.7152 * a2 + 0.0722 * a3 - 1.0) < 1e-9;
        }
        Check(lumaKept, "LC: wb gains keep luminance");
        var (fine1, _, fineB) = PhotoOps.WbGains(0.01, 0.0);
        Check(Math.Log(fine1 / fineB) < 0.01, $"LC: temp step near 0 is fine ({Math.Log(fine1 / fineB):0.0000} per unit)");
        var (mR, mG, mB) = PhotoOps.WbGains(0.0, 1.0);
        Check(mG < mR && mG < mB && Math.Abs(mR - mB) < 1e-9, "LC: tint + is magenta (green down)");

        var flat = MakeFlat(255, 240, 240, 240, 120, 120, 120, 10, 10, 10);
        var baseP = ReadPixels(AdjustmentsProcessor.Apply(flat, 0.0, 1.0)!);

        var lifted = ReadPixels(AdjustmentsProcessor.Apply(flat, 1.0, 1.0)!);
        Check(lifted.dark.g - baseP.dark.g >= 6, $"LC: shadows +100 lifts darkest area ({baseP.dark.g} -> {lifted.dark.g})");
        Check(Math.Abs(lifted.mid.g - baseP.mid.g) <= 4, $"LC: shadows +100 spares midtones (EV mask) ({baseP.mid.g} -> {lifted.mid.g})");
        Check(lifted.bright.g == baseP.bright.g, "LC: shadows +100 leaves highlights untouched");

        var darkened = ReadPixels(AdjustmentsProcessor.Apply(flat, -1.0, 1.0)!);
        Check(baseP.dark.g - darkened.dark.g >= 6, $"LC: shadows -100 darkens shadows ({baseP.dark.g} -> {darkened.dark.g})");
        Check(Math.Abs(darkened.mid.g - baseP.mid.g) <= 4, "LC: shadows -100 spares midtones");
        Check(darkened.bright.g == baseP.bright.g, "LC: shadows -100 leaves highlights untouched");

        var matte = ReadPixels(AdjustmentsProcessor.Apply(flat, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Blacks = 100.0 })!);
        Check(matte.dark.g >= baseP.dark.g && Math.Abs(matte.mid.g - baseP.mid.g) < 12 && Math.Abs(matte.bright.g - baseP.bright.g) < 10,
              $"LC: blacks +100 (display) lifts black without touching mid/bright ({baseP.dark.g} -> {matte.dark.g}, mid {baseP.mid.g}->{matte.mid.g}, bright {baseP.bright.g}->{matte.bright.g})");

        var crushed = ReadPixels(AdjustmentsProcessor.Apply(flat, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Blacks = -100.0 })!);
        Check(crushed.dark.g < baseP.dark.g, $"LC: blacks -100 crushes black ({baseP.dark.g} -> {crushed.dark.g})");
        Check(Math.Abs(crushed.mid.g - baseP.mid.g) < 12, $"LC: blacks -100 spares midtones ({baseP.mid.g} -> {crushed.mid.g})");

        var hazeAdd = AdjustmentsProcessor.Apply(flat, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Dehaze = -1.0 });
        Check(LumMean(hazeAdd!) > LumMean(AdjustmentsProcessor.Apply(flat, 0.0, 1.0)!),
              "LC: dehaze -100 adds haze veil");

        var hlRec = ReadPixels(AdjustmentsProcessor.Apply(flat, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Highlights = -1.0 })!);
        Check(Math.Abs(hlRec.mid.g - baseP.mid.g) < (baseP.bright.g - hlRec.bright.g) / 2,
              $"LC: highlights -100 darkens highlights more than midtones (mid {baseP.mid.g}->{hlRec.mid.g}, bright {baseP.bright.g}->{hlRec.bright.g})");
        Check(hlRec.bright.g < baseP.bright.g - 50, $"LC: highlights -100 recovers highlights ({baseP.bright.g} -> {hlRec.bright.g})");
        var hlBoost = ReadPixels(AdjustmentsProcessor.Apply(flat, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Highlights = 1.0 })!);
        Check(hlBoost.bright.g > baseP.bright.g + 2, $"LC: highlights +100 brightens highlights ({baseP.bright.g} -> {hlBoost.bright.g})");

        var exposed = ReadPixels(AdjustmentsProcessor.Apply(flat, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Exposure = -2.0 })!);
        Check(exposed.dark.g < baseP.dark.g && exposed.bright.g < baseP.bright.g,
              $"LC: exposure -2 EV dims whole image (dark {baseP.dark.g}->{exposed.dark.g}, bright {baseP.bright.g}->{exposed.bright.g})");
        var exposedUp = ReadPixels(AdjustmentsProcessor.Apply(flat, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Exposure = 2.0 })!);
        Check(exposedUp.dark.g > baseP.dark.g && exposedUp.mid.g > baseP.mid.g,
              $"LC: exposure +2 EV brightens (dark {baseP.dark.g}->{exposedUp.dark.g}, mid {baseP.mid.g}->{exposedUp.mid.g})");

        var contrasted = ReadPixels(AdjustmentsProcessor.Apply(flat, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Contrast = 1.0 })!);
        Check(contrasted.dark.g < baseP.dark.g && contrasted.bright.g > baseP.bright.g * 0.96,
              $"LC: contrast +100 stretches range edges (dark {baseP.dark.g}->{contrasted.dark.g}, bright {baseP.bright.g}->{contrasted.bright.g})");

        var whitish = ReadPixels(AdjustmentsProcessor.Apply(flat, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Whites = 1.0 })!);
        Check(whitish.bright.g >= 250 && Math.Abs(whitish.mid.g - baseP.mid.g) < 30,
              $"LC: whites +100 clips highlights, moderately midtones (bright {baseP.bright.g}->{whitish.bright.g}, mid {baseP.mid.g}->{whitish.mid.g})");
    }

    private static void TestSliders()
    {
        static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

        Check(Near(PhotoshopSlider.Factor(false, false, false), 1.0), "suwak: normalny wsp. = 1");
        Check(Near(PhotoshopSlider.Factor(false, true, false), 0.1), "suwak: Alt = precyzyjnie 0,1");
        Check(Near(PhotoshopSlider.Factor(false, false, true), 0.1), "suwak: Ctrl = precyzyjnie 0,1");
        Check(Near(PhotoshopSlider.Factor(true, false, false), 10.0), "suwak: Shift = szybko 10");

        Check(Near(PhotoshopSlider.Quantum(0.05), 0.01), "suwak: kwant EV 0,01");
        Check(Near(PhotoshopSlider.Quantum(1.0), 1.0), "suwak: kwant liczb caÅ‚kowitych 1");

        Check(Near(PhotoshopSlider.Snap(0.037, -2, 2, 0.05), 0.04), "suwak: zaokrÄ…glenie EV 0,037->0,04");
        Check(Near(PhotoshopSlider.Snap(2.7, -100, 100, 1.0), 3.0), "suwak: zaokrÄ…glenie 2,7->3");
        Check(Near(PhotoshopSlider.Snap(9.9, -5, 5, 1.0), 5.0), "suwak: przyciÄ™cie do maksimum");

        // ekspozycja: peÅ‚ny tor (250 px) = peÅ‚ny zakres 4 EV, krok 0,01 EV
        Check(Near(PhotoshopSlider.Scrub(0, 250, -2, 2, 0.05, false, false, false), 2.0), "suwak: 250 px = peÅ‚ny zakres");
        Check(Near(PhotoshopSlider.Scrub(0, 100, -2, 2, 0.05, false, false, false), 1.6), "suwak: 100 px = +1,6 EV");
        Check(Near(PhotoshopSlider.Scrub(0, 100, -2, 2, 0.05, false, true, false), 0.16), "suwak: Alt 100 px = +0,16 EV (precyzja)");
        Check(Near(PhotoshopSlider.Scrub(-0.5, 50, -2, 2, 0.05, false, false, true), -0.42), "suwak: Ctrl 50 px od -0,5 = -0,42 EV");

        // kontrast: zakres 200, 25 px ~ 20 jednostek, Ctrl -> 2
        Check(Near(PhotoshopSlider.Scrub(0, 25, -100, 100, 1.0, false, false, false), 20), "suwak: kontrast 25 px = +20");
        Check(Near(PhotoshopSlider.Scrub(0, 25, -100, 100, 1.0, false, true, false), 2), "suwak: kontrast Alt 25 px = +2");
        Check(PhotoshopSlider.Scrub(0, 999, -100, 100, 1.0, false, false, false) == 100, "suwak: kontrast przyciÄ™ty do 100");

        Check(Near(PhotoshopSlider.Step(0.05, 0.25, false, false), 0.05), "suwak: krok strzaÅ‚ki EV 0,05");
        Check(Near(PhotoshopSlider.Step(0.05, 0.25, true, false), 0.25), "suwak: Shift+strzaÅ‚ka EV 0,25");
        Check(Near(PhotoshopSlider.Step(0.05, 0.25, false, true), 0.01), "suwak: Ctrl+strzaÅ‚ka EV 0,01 (precyzja)");
        Check(Near(PhotoshopSlider.Step(1.0, 10.0, true, false), 10), "suwak: Shift+strzaÅ‚ka liczb = 10");
        Check(Near(PhotoshopSlider.Step(1.0, 10.0, false, true), 1), "suwak: Ctrl+strzaÅ‚ka liczb = 1 (min. krok)");

        var slider = new Slider { Minimum = -2, Maximum = 2, SmallChange = 0.05, LargeChange = 0.25 };
        Check(!PhotoshopSlider.GetEnable(slider), "suwak: domyÅ›lnie wyÅ‚Ä…czony");
        PhotoshopSlider.SetEnable(slider, true);
        Check(PhotoshopSlider.GetEnable(slider), "suwak: wÅ‚Ä…czony po SetEnable");
        Check(slider.IsMoveToPointEnabled, "suwak: klik na torze ustawia wartoÅ›Ä‡ (Photoshop)");
        Check(slider.Focusable, "suwak: fokusowalny (strzaÅ‚ki)");
        Check(slider.ToolTip is string, "suwak: podpowiedÅº ustawiona");
        PhotoshopSlider.SetEnable(slider, false);
        Check(!PhotoshopSlider.GetEnable(slider), "suwak: wyÅ‚Ä…czony po SetEnable(false)");
    }

    private static void TestRaw16()
    {
        string tif = Path.Combine(Path.GetTempPath(), "imgviewer_harness", "raw16_probe.tif");
        string jpg = Path.Combine(Path.GetTempPath(), "imgviewer_harness", "raw16_probe.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(tif)!);

        var synth = MakeRaw16(96, 64);
        MainWindow.SaveEncoded(synth, tif, tiff16: true);
        long size = new FileInfo(tif).Length;
        Check(size == (long)96 * 64 * 6 + 198, $"raw16 TIFF payload size ({size})");
        var dec = BitmapDecoder.Create(new MemoryStream(File.ReadAllBytes(tif)), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = dec.Frames[0];
        Check(frame.Format == PixelFormats.Rgb48, $"raw16 TIFF decodes as Rgb48 ({frame.Format})");
        var back = new byte[frame.PixelWidth * frame.PixelHeight * 6];
        frame.CopyPixels(back, frame.PixelWidth * 6, 0);
        int idx = (10 * 96 + 12) * 6;
        Check(BitConverter.ToUInt16(back, idx) == synth.R[10 * 96 + 12]
              && BitConverter.ToUInt16(back, idx + 2) == synth.G[10 * 96 + 12]
              && BitConverter.ToUInt16(back, idx + 4) == synth.B[10 * 96 + 12],
              $"raw16 TIFF exact value roundtrip (px(12,10))");
        idx = 0;
        Check(BitConverter.ToUInt16(back, idx) == 65535 && BitConverter.ToUInt16(back, idx + 2) == 54321 && BitConverter.ToUInt16(back, idx + 4) == 12345,
              "raw16 TIFF px(0,0) exact");
        ushort lo = BitConverter.ToUInt16(back, 5 * 6 + 4);
        Check(lo == 525, "raw16 TIFF keeps sub-8-bit values (px(5,0).B=525 not quantized)");

        MainWindow.SaveEncoded(synth, jpg, tiff16: false);
        var jdec = BitmapDecoder.Create(new MemoryStream(File.ReadAllBytes(jpg)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Check(jdec.Frames[0].PixelWidth == 96 && jdec.Frames[0].PixelHeight == 64, "raw16 JPG quantized export decodes");

        var dispD = synth.ToDisplay(dither: true);
        var dispN = synth.ToDisplay(dither: false);
        Check(dispD.Format == PixelFormats.Bgra32 && dispD.PixelWidth == 96 && dispD.PixelHeight == 64, "raw16 display format/dims");
        var dD = new byte[96 * 4];
        dispD.CopyPixels(new Int32Rect(0, 0, 96, 1), dD, 96 * 4, 0);
        Check(dD[3] == 255, "raw16 display alpha opaque");

        string src = Path.Combine(Path.GetTempPath(), "opencode", "rawsamples", "sample1.rw2");
        if (!File.Exists(src))
        {
            Check(false, "raw16 sample present: sample1.rw2");
            return;
        }

        var b16half = RawDecoder.Decode16(src, halfSize: true);
        Check(b16half.W > 0 && b16half.H > 0 && b16half.R.Length == b16half.W * b16half.H, $"raw16 decode dims ({b16half.W}x{b16half.H})");

        var seen = new HashSet<int>();
        var rnd = new Random(7);
        for (int k = 0; k < 400000; k++)
        {
            int i = rnd.Next(b16half.G.Length);
            seen.Add(b16half.G[i]);
        }
        Check(seen.Count >= 1000, $"raw16 real precision above 8-bit (distinct G values: {seen.Count})");

            var correctedNeutral = Adjust16.Apply(b16half, 0.0, 1.0, null, out _);
            var neutralRef = Adjust16.RenderNeutral(b16half);
            bool neutralMatches = true;
            for (int k = 0; k < 1024; k++)
            {
                int i = rnd.Next(b16half.G.Length);
                if (correctedNeutral.R[i] != neutralRef.R[i] || correctedNeutral.G[i] != neutralRef.G[i] || correctedNeutral.B[i] != neutralRef.B[i]) { neutralMatches = false; break; }
            }
            Check(neutralMatches, "raw16 neutral pipeline matches base tone render");

            var grey16 = new Raw16Image(32, 32);
            for (int i = 0; i < grey16.G.Length; i++) grey16.R[i] = grey16.G[i] = grey16.B[i] = (ushort)Math.Round(0.18 * 65535.0);
            var greyOut = Adjust16.RenderNeutral(grey16);
            double greyEnc = Math.Min(greyOut.G[0] / 65535.0, Math.Min(greyOut.R[0] / 65535.0, greyOut.B[0] / 65535.0));
            Check(greyEnc > 0.42 && greyEnc < 0.50, $"LC: raw16 tone+encode maps grey 0.18 to ~0.45 display ({greyEnc:0.000})");
            var white16 = new Raw16Image(32, 32);
            for (int i = 0; i < white16.G.Length; i++) white16.R[i] = white16.G[i] = white16.B[i] = 65535;
            var whiteOut = Adjust16.RenderNeutral(white16);
            double whiteEnc = Math.Min(whiteOut.G[0] / 65535.0, Math.Min(whiteOut.R[0] / 65535.0, whiteOut.B[0] / 65535.0));
            Check(whiteEnc > 0.88 && whiteEnc < 0.99, $"LC: raw16 tone rolls off white below 1.0 ({whiteEnc:0.000})");
            Check(whiteEnc > greyEnc, "LC: raw16 tone monotone");

            Raw16Image FlatRaw(double v)
            {
                var img = new Raw16Image(32, 32);
                ushort u = (ushort)Math.Round(v * 65535.0);
                for (int i = 0; i < img.G.Length; i++) img.R[i] = img.G[i] = img.B[i] = u;
                return img;
            }
            double EncMeanG(Raw16Image img) { double s = 0; for (int i = 0; i < img.G.Length; i++) s += img.G[i]; return s / img.G.Length / 65535.0; }

            double hiBase = EncMeanG(Adjust16.RenderNeutral(FlatRaw(0.72)));
            double hiDown = EncMeanG(Adjust16.Apply(FlatRaw(0.72), 0.0, 1.0, null, out _,
                extra: new PhotoAdjustments { Highlights = -1.0 }));
            Check(hiDown < hiBase - 0.12, $"LC: raw16 highlights -100 darkens highlights ({hiBase:0.000} -> {hiDown:0.000})");
            double midBase = EncMeanG(Adjust16.RenderNeutral(FlatRaw(0.18)));
            double hiMid = EncMeanG(Adjust16.Apply(FlatRaw(0.18), 0.0, 1.0, null, out _,
                extra: new PhotoAdjustments { Highlights = -1.0 }));
            Check(Math.Abs(hiMid - midBase) < Math.Abs(hiBase - hiDown), "LC: raw16 highlights -100 mostly spares midtones");

            double shDark = EncMeanG(Adjust16.Apply(FlatRaw(0.022), 1.0, 1.0, null, out _));
            double shDarkBase = EncMeanG(Adjust16.RenderNeutral(FlatRaw(0.022)));
            Check(shDark > shDarkBase + 0.05, $"LC: raw16 shadows +100 lifts deep shadows ({shDarkBase:0.000} -> {shDark:0.000})");
            double shBright = EncMeanG(Adjust16.Apply(FlatRaw(0.72), 1.0, 1.0, null, out _));
            Check(Math.Abs(shBright - hiBase) < 0.02, "LC: raw16 shadows +100 leaves highlights untouched");

            double blBase = EncMeanG(Adjust16.Apply(FlatRaw(0.02), 0.0, 1.0, null, out _, extra: null));
            double blUp = EncMeanG(Adjust16.Apply(FlatRaw(0.02), 0.0, 1.0, null, out _,
                extra: new PhotoAdjustments { Blacks = 1.0 }));
            double blDown = EncMeanG(Adjust16.Apply(FlatRaw(0.02), 0.0, 1.0, null, out _,
                extra: new PhotoAdjustments { Blacks = -1.0 }));
            Check(blUp > blBase + 0.05, $"LC: raw16 blacks +100 lifts black point ({blBase:0.000} -> {blUp:0.000})");
            Check(blDown < blBase - 0.02, $"LC: raw16 blacks -100 crushes black ({blBase:0.000} -> {blDown:0.000})");

        double meanG = 0;
        for (int i = 0; i < b16half.G.Length; i += 997) meanG += b16half.G[i];
        meanG /= (b16half.G.Length / 997 + 1);
        var exposed = Adjust16.Apply(b16half, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Exposure = 0.5 });
        double meanG2 = 0;
        for (int i = 0; i < exposed.G.Length; i += 997) meanG2 += exposed.G[i];
        meanG2 /= (exposed.G.Length / 997 + 1);
        Check(meanG2 > meanG + 2000, $"raw16 exposure brightens 16-bit ({meanG:0.#} -> {meanG2:0.#})");

        var mono = Adjust16.Apply(b16half, 0.0, 1.0, null, out _, mono: MonoMode.Documentary);
        bool monoEqual = true;
        for (int k = 0; k < 1024; k++)
        {
            int i = rnd.Next(mono.G.Length);
            if (mono.R[i] != mono.G[i] || mono.G[i] != mono.B[i]) { monoEqual = false; break; }
        }
        Check(monoEqual, "raw16 mono sets R=G=B");

        var grainA = Adjust16.Apply(b16half, 0.0, 1.0, null, out _, mono: MonoMode.TriX, grainSeed: 777);
        var grainB = Adjust16.Apply(b16half, 0.0, 1.0, null, out _, mono: MonoMode.TriX, grainSeed: 777);
        var grainC = Adjust16.Apply(b16half, 0.0, 1.0, null, out _, mono: MonoMode.TriX, grainSeed: 911);
        bool seedStable = true;
        bool seedVaries = false;
        for (int k = 0; k < 4096; k++)
        {
            int i = rnd.Next(grainA.G.Length);
            if (grainA.R[i] != grainB.R[i]) { seedStable = false; }
            if (grainA.R[i] != grainC.R[i]) seedVaries = true;
        }
        Check(seedStable, "raw16 grain deterministic per seed");
        Check(seedVaries, "raw16 grain varies across seeds");

        var dark16 = new Raw16Image(64, 48);
        for (int i = 0; i < dark16.G.Length; i++)
        {
            dark16.R[i] = dark16.G[i] = dark16.B[i] = 1024;
        }
        var liftedDark = Adjust16.Apply(dark16, 1.0, 1.0, null, out _);
        float before = PlaneMean(dark16.G);
        float after = PlaneMean(liftedDark.G);
        Check(after - before > 800, $"raw16 shadow lift affects dark pixels ({before:0.#} -> {after:0.#})");
        Check(after - before < 20000, $"raw16 shadow lift stays region-bounded, no global stretch ({before:0.#} -> {after:0.#})");

        var b16full = RawDecoder.Decode16(src, halfSize: false);
        Check(b16full.W == b16half.W * 2 && b16full.H == b16half.H * 2, $"raw16 full res decode ({b16full.W}x{b16full.H} vs half {b16half.W}x{b16half.H})");

        string tifReal = Path.Combine(Path.GetTempPath(), "imgviewer_harness", "raw16_full.tif");
        var smallFull = new Raw16Image(64, 48);
        var rr = new Random(42);
        for (int i = 0; i < smallFull.R.Length; i++)
        {
            smallFull.R[i] = (ushort)rr.Next(0, 65536);
            smallFull.G[i] = (ushort)rr.Next(0, 65536);
            smallFull.B[i] = (ushort)rr.Next(0, 65536);
        }
        MainWindow.SaveEncoded(smallFull, tifReal, tiff16: true);
        var decReal = BitmapDecoder.Create(new MemoryStream(File.ReadAllBytes(tifReal)), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var fr = decReal.Frames[0];
        var bfr = new byte[fr.PixelWidth * fr.PixelHeight * 6];
        fr.CopyPixels(bfr, fr.PixelWidth * 6, 0);
        bool exact = true;
        for (int i = 0; i < smallFull.R.Length; i += 37)
        {
            if (BitConverter.ToUInt16(bfr, i * 6) != smallFull.R[i]
                || BitConverter.ToUInt16(bfr, i * 6 + 2) != smallFull.G[i]
                || BitConverter.ToUInt16(bfr, i * 6 + 4) != smallFull.B[i]) { exact = false; break; }
        }
        Check(exact, "raw16 TIFF export stores true 16-bit values (no x257)");

        Debug.Log($"RAW16 TEST: half={b16half.W}x{b16half.H} full={b16full.W}x{b16full.H} distinctG={seen.Count}");
    }

    private static float PlaneMean(ushort[] plane)
    {
        double s = 0;
        for (int i = 0; i < plane.Length; i += 997) s += plane[i];
        return (float)(s / (plane.Length / 997 + 1));
    }

    private static Raw16Image MakeRaw16(int w, int h)
    {
        var img = new Raw16Image(w, h);
        var rnd = new Random(1234);
        for (int i = 0; i < img.R.Length; i++)
        {
            img.R[i] = (ushort)rnd.Next(0, 65536);
            img.G[i] = (ushort)rnd.Next(0, 65536);
            img.B[i] = (ushort)rnd.Next(0, 65536);
        }
        img.R[0] = 65535; img.G[0] = 54321; img.B[0] = 12345;
        img.R[1] = 0;
        img.G[2] = 0;
        img.B[3] = 0;
        img.B[5] = 525;
        return img;
    }

    private static float LumMean(BitmapSource img)
    {
        var buf = new byte[img.PixelWidth * 4];
        double total = 0;
        for (int y = 0; y < img.PixelHeight; y += Math.Max(1, img.PixelHeight / 40))
        {
            img.CopyPixels(new Int32Rect(0, y, img.PixelWidth, 1), buf, buf.Length, 0);
            for (int x = 0; x < img.PixelWidth; x++)
            {
                total += 0.2126 * buf[x * 4 + 2] + 0.7152 * buf[x * 4 + 1] + 0.0722 * buf[x * 4];
            }
        }
        return (float)(total / (img.PixelHeight / Math.Max(1, img.PixelHeight / 40)) / img.PixelWidth);
    }

    private static void TestPhotoExtras()
    {
        var src = MakeFlat(255, 255, 255, 255, 128, 128, 128, 0, 0, 0);

        var neutral = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _, extra: new PhotoAdjustments());
        Check(neutral is not null, "photo extras neutral apply");

        var exposed = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Exposure = 2.0 });
        Check(exposed is not null && LumMean(exposed) > LumMean(src) + 30,
              $"exposure brightens ({LumMean(src):0.#} -> {LumMean(exposed ?? src):0.#})");

        var desat = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Saturation = 0.0 });
        var d = desat;
        if (d is not null)
        {
            var px = ReadPixels(d);
            Check(px.dark.r == px.dark.g && px.dark.g == px.dark.b, "saturation 0 grays out");
        }

        var contrasted = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Contrast = 1.0 });
        Check(contrasted is not null, "contrast +100 applies");
        var tempSrc = MakeFlat(255, 255, 255, 255, 128, 128, 128, 60, 60, 60);
        var cooled = AdjustmentsProcessor.Apply(tempSrc, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Temperature = -1.0 });
        var cool = ReadPixels(cooled!);
        Check(cool.dark.b > cool.dark.r, $"cool temp raises blue over red (B={cool.dark.b} R={cool.dark.r})");

        var warmed = AdjustmentsProcessor.Apply(tempSrc, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Temperature = 1.0 });
        var warm = ReadPixels(warmed!);
        Check(warm.dark.r > warm.dark.b, $"warm temp raises red over blue (R={warm.dark.r} B={warm.dark.b})");

        var dehazed = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Dehaze = 1.0 });
        Check(dehazed is not null && LumMean(dehazed) < LumMean(src), "dehaze darkens flat");

        var noisy = MakeNoisySource(160, 120, seed: 7);
        var denoised = AdjustmentsProcessor.Apply(noisy, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Denoise = 1.0 });
        Check(denoised is not null && StddevRegion(denoised!, 40, 30, 60, 40) < StddevRegion(noisy, 40, 30, 60, 40),
              $"denoise lowers local stddev ({StddevRegion(noisy, 40, 30, 60, 40):0.##} -> {StddevRegion(denoised ?? noisy, 40, 30, 60, 40):0.##})");

        var blocky = MakeBlocksSource(200, 140);
        var crisp = AdjustmentsProcessor.Apply(blocky, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Clarity = 1.0 });
        var soft = AdjustmentsProcessor.Apply(blocky, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Clarity = -1.0 });
        float baseStd = StddevRegion(blocky, 20, 20, 160, 100);
        float crispStd = StddevRegion(crisp!, 20, 20, 160, 100);
        float softStd = StddevRegion(soft!, 20, 20, 160, 100);
        Check(Math.Abs(crispStd - baseStd) > 1 || Math.Abs(softStd - baseStd) > 1,
              $"clarity changes local contrast (base={baseStd:0.##} crisp={crispStd:0.##} soft={softStd:0.##})");

        var combo = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Exposure = 0.5, Contrast = 0.3, Temperature = 0.2, Saturation = 1.2, Clarity = 0.2, Dehaze = 0.3, Denoise = 0.4 });
        Check(combo is not null, "photo extras combined apply");

        TestPhotoExtras2();
        TestSaveEncoders();
    }

    private static void TestEyeFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "imgviewer_harness");
        Directory.CreateDirectory(dir);
        string img = Path.Combine(dir, "sidecar_source.raw");
        string side = EyeFile.SidecarPath(img);
        try
        {
            Check(!EyeFile.TryLoad(img, out _), "eye missing -> load false");
            Check(!File.Exists(side), "eye no sidecar without state");

            var st = new EyeState
            {
                BaseEv = 0.8,
                ToneCurve = new[] { new double[] { 0.01, 0.012 }, new double[] { 0.18, 0.44 }, new double[] { 0.526, 0.803 } },
                ShadowLift = 25,
                Gamma = 1.4,
                Stretch = new[] { new double[] { 0.25, 0.45 }, new double[] { 0.7, 0.66 } },
                StretchEv = new[] { new[] { -1.25, 0.75 }, new[] { 1.5, 1.2 } },
                Mono = 2,
                Exposure = 0.75,
                Contrast = -30,
                Temperature = 40,
                Saturation = -15,
                Highlights = -25,
                Whites = 20,
                Blacks = -10,
                Clarity = 41,
                Sharpen = 30,
                Dehaze = 12,
                Denoise = 18,
                ColorNoise = 24,
                Rot90 = 1,
                Angle = 12.5,
                CropX = 0.125,
                CropY = 0.25,
                CropW = 0.5,
                CropH = 0.75,
                CropAspect = "3:2"
            };
            EyeFile.Save(img, st);
            Check(File.Exists(side), "eye sidecar created");
            Check(Path.GetFileName(side) == "sidecar_source.raw.eye" && Path.GetFileName(Path.GetDirectoryName(side)) == EyeFile.FolderName &&
                  string.Equals(Path.GetDirectoryName(Path.GetDirectoryName(side)), dir, StringComparison.OrdinalIgnoreCase),
                  $"eye file in the _eye_ subfolder of the photo folder ({side})");

            bool ok = EyeFile.TryLoad(img, out var st2) && st2.Version == 5 &&
                      st2.ShadowLift == 25 && st2.Gamma == 1.4 && st2.Mono == 2 &&
                      st2.Exposure == 0.75 && st2.Contrast == -30 && st2.Temperature == 40 &&
                      st2.Saturation == -15 && st2.Highlights == -25 && st2.Whites == 20 && st2.Blacks == -10 &&
                      st2.Clarity == 41 &&
                      st2.Sharpen == 30 && st2.Dehaze == 12 && st2.Denoise == 18 && st2.ColorNoise == 24 &&
                      st2.Rot90 == 1 && Math.Abs(st2.Angle - 12.5) < 1e-9 &&
                      Math.Abs(st2.CropX - 0.125) < 1e-9 && Math.Abs(st2.CropY - 0.25) < 1e-9 &&
                      Math.Abs(st2.CropW - 0.5) < 1e-9 && Math.Abs(st2.CropH - 0.75) < 1e-9 &&
                      st2.CropAspect == "3:2" &&
                      st2.Stretch is { Length: 2 } &&
                      Math.Abs(st2.Stretch[0][0] - 0.25) < 1e-9 && Math.Abs(st2.Stretch[0][1] - 0.45) < 1e-9 &&
                      Math.Abs(st2.Stretch[1][0] - 0.7) < 1e-9 && Math.Abs(st2.Stretch[1][1] - 0.66) < 1e-9 &&
                      st2.StretchEv is { Length: 2 } &&
                      Math.Abs(st2.StretchEv[0][0] - -1.25) < 1e-9 && Math.Abs(st2.StretchEv[0][1] - 0.75) < 1e-9;
            Check(ok, "eye roundtrip all parameters");

            var curveState = st.ToneCurve is { Length: 3 } ? new CameraToneCurve(st.ToneCurve) : null;
            var curveRound = curveState?.KnotPairs();
            bool curveMatch = curveRound is { Length: 3 } &&
                              Math.Abs(curveRound[1][0] - 0.18) < 2e-5 && Math.Abs(curveRound[1][1] - 0.44) < 2e-5 &&
                              Math.Abs(curveRound[2][1] - 0.803) < 2e-5;
            double evalMid = curveState is not null ? curveState.Eval(0.18) : -1;
            Check(curveMatch && Math.Abs(evalMid - 0.44) < 2e-5, "camera tone curve knots roundtrip + eval");

            double evalBelow = curveState!.Eval(0.0);
            double evalAbove = curveState.Eval(2.0);
            Check(evalBelow <= 0.0 + 1e-12 && evalAbove >= curveState.KnotPairs()[2][1] - 1e-12, "camera tone curve extension below/above");

            var camCur = new CameraToneCurve(new[]
            {
                new double[] { 0.011, 0.028 }, new double[] { 0.046, 0.09 }, new double[] { 0.18, 0.44 },
                new double[] { 0.203, 0.494 }, new double[] { 0.27, 0.6 }, new double[] { 0.526, 0.803 }
            });
            var camNeut = PhotoOps.GetToneLut(0, 0, 0, true, null, camCur);
            var camNeutRef = camCur.SceneLut;
            bool camNeutSame = true;
            for (int i = 0; i < PhotoOps.ToneEvN; i++)
                if (Math.Abs(camNeut[i] - camNeutRef[i]) > 1e-6) { camNeutSame = false; break; }
            Check(camNeutSame, "camera tone lut neutral == SceneLut");

            int evMid = (int)Math.Round((0.0 - PhotoOps.ToneEvMin) / (PhotoOps.ToneEvMax - PhotoOps.ToneEvMin) * (PhotoOps.ToneEvN - 1));
            double evStep = (PhotoOps.ToneEvMax - PhotoOps.ToneEvMin) / (PhotoOps.ToneEvN - 1);
            double lutAt(float[] l, int idx) => l[idx];
            double midN = lutAt(camNeut, evMid), hiN = lutAt(camNeut, evMid + (int)Math.Round(0.7 / evStep));
            double loN = lutAt(camNeut, evMid - (int)Math.Round(0.7 / evStep));
            var camCon = PhotoOps.GetToneLut(0.6, 0, 0, true, null, camCur);
            var camWhi = PhotoOps.GetToneLut(0, 0.6, 0, true, null, camCur);
            var camBla = PhotoOps.GetToneLut(0, 0, 0.6, true, null, camCur);
            double midC = lutAt(camCon, evMid), spanC = lutAt(camCon, evMid + (int)Math.Round(0.7 / evStep)) - lutAt(camCon, evMid - (int)Math.Round(0.7 / evStep));
            Check(Math.Abs(midC - midN) < 0.005 && spanC > (hiN - loN) * 1.15,
                $"camera tone contrast increases slope around grey ({spanC:0.####} vs {hiN - loN:0.####}, grey {midC:0.####})");
            double hiW = lutAt(camWhi, evMid + (int)Math.Round(1.0 / evStep));
            double hiW1 = lutAt(camWhi, evMid);
            Check(hiW > hiN + 0.02 && hiW1 > midN, $"camera tone whites brighten highlights ({hiW:0.####} > {hiN:0.####})");
            double loB = lutAt(camBla, evMid - (int)Math.Round(2.5 / evStep));
            Check(loB > lutAt(camNeut, evMid - (int)Math.Round(2.5 / evStep)) + 0.005, $"camera tone blacks lift shadows ({loB:0.####})");
            for (int i = 1; i < PhotoOps.ToneEvN; i++)
                if (camCon[i] < camCon[i - 1] - 1e-5 || camWhi[i] < camWhi[i - 1] - 1e-5 || camBla[i] < camBla[i - 1] - 1e-5)
                { Check(false, "camera tone knob luts stay monotone"); break; }

            var undo1 = st with { Exposure = 0 };
            var undo2 = st with { Exposure = -1.5 };
            var stateWithHist = st with { History = new List<EyeState> { undo1, undo2 }, HistoryPos = 1, BaseEv = 2.58 };
            EyeFile.Save(img, stateWithHist);
            bool histOk = EyeFile.TryLoad(img, out var histState) &&
                          histState.History is { Count: 2 } &&
                          histState.HistoryPos == 1 &&
                          histState.History[0].Exposure == 0 &&
                          histState.History[1].Exposure == -1.5 &&
                          histState.History[1].History is null && histState.History[1].HistoryPos is null &&
                          histState.Exposure == stateWithHist.Exposure &&
                          histState.BaseEv == 2.58 &&
                          histState.Version == 5;
            Check(histOk, "eye history roundtrip (2 steps, pos, nested entries naked)");

            string legacyJson = "{\n  \"Version\": 2,\n  \"ShadowLift\": 10\n}";
            File.WriteAllText(EyeFile.SidecarPath(img), legacyJson);
            bool legacyOk = EyeFile.TryLoad(img, out var legacyState) &&
                            legacyState.BaseEv == 0.0 &&
                            legacyState.ShadowLift == 10 &&
                            legacyState.History is null;
            Check(legacyOk, "eye legacy sidecar without BaseEv loads as BaseEv=0");
        }
        finally
        {
            if (File.Exists(side)) File.Delete(side);
        }
    }

    private static void TestSaveEncoders()
    {
        var blocks = MakeBlocksSource(120, 80);
        string tmp = Path.Combine(Path.GetTempPath(), "imgviewer_harness");
        Directory.CreateDirectory(tmp);

        string tif = Path.Combine(tmp, "save_eye.tif");
        MainWindow.SaveEncoded(blocks, tif, tiff16: true);
        using (var fs = File.OpenRead(tif))
        {
            var head = new byte[4];
            fs.ReadExactly(head, 0, 4);
            Check(head[0] == head[1] && (head[0] == 0x49 || head[0] == 0x4D), "TIFF magic header");
        }
        var dec = BitmapDecoder.Create(new MemoryStream(File.ReadAllBytes(tif)), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var tframe = dec.Frames[0];
        Check(tframe.Format == PixelFormats.Rgb48, $"TIFF decoded as Rgb48 ({tframe.Format})");
        var back = new byte[tframe.PixelWidth * tframe.PixelHeight * 6];
        tframe.CopyPixels(back, tframe.PixelWidth * 6, 0);
        ushort r0 = BitConverter.ToUInt16(back, 0);
        ushort g0 = BitConverter.ToUInt16(back, 2);
        ushort p2 = BitConverter.ToUInt16(back, 40 * 6);
        Check(r0 == 90 * 257 && g0 == 90 * 257 && p2 == 180 * 257,
              $"TIFF 16-bit roundtrip values (R={r0:X4}, G={g0:X4}, px40={p2:X4})");

        string jpg = Path.Combine(tmp, "save_eye.jpg");
        MainWindow.SaveEncoded(blocks, jpg, tiff16: false);
        var jd = BitmapDecoder.Create(new MemoryStream(File.ReadAllBytes(jpg)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Check(jd.Frames[0].PixelWidth == 120, "JPG 90% roundtrip decode");
    }

    private static void TestPhotoExtras2()
    {
        var split = MakeHighlightSource();
        var rec = AdjustmentsProcessor.Apply(split, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Highlights = -0.8 });
        float brightBefore = LumMeanRegion(split, 0, 0, 90, 100);
        float brightAfter = LumMeanRegion(rec!, 0, 0, 90, 100);
        float darkBefore = LumMeanRegion(split, 0, 100, 90, 100);
        float darkAfter = LumMeanRegion(rec!, 0, 100, 90, 100);
        Check(brightAfter < brightBefore - 5, $"highlights recovery darkens bright region ({brightBefore:0.#} -> {brightAfter:0.#})");
        Check(Math.Abs(darkAfter - darkBefore) < 2, $"highlights spares dark region ({darkBefore:0.#} -> {darkAfter:0.#})");

        var blocks = MakeBlocksSource(200, 140);
        var sharp = AdjustmentsProcessor.Apply(blocks, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { Sharpen = 1.0 });
        float baseStd = StddevRegion(blocks, 80, 20, 40, 100);
        float sharpStd = StddevRegion(sharp!, 80, 20, 40, 100);
        Check(sharpStd > baseStd, $"sharpen increases edge stddev ({baseStd:0.##} -> {sharpStd:0.##})");

        var chroma = MakeChromaNoiseSource(160, 120, seed: 11);
        var cnr = AdjustmentsProcessor.Apply(chroma, 0.0, 1.0, null, out _,
            extra: new PhotoAdjustments { ColorNoise = 1.0 });
        Check(cnr is not null && ChromaStddev(cnr!) < ChromaStddev(chroma),
              $"chroma NR reduces color noise ({ChromaStddev(chroma):0.###} -> {ChromaStddev(cnr ?? chroma):0.###})");

        PhotoOps.WbFromLinearSample(0.10, 0.18, 0.30, out double tWarmSample, out double uW);
        PhotoOps.WbFromLinearSample(0.30, 0.18, 0.10, out double tCoolSample, out double uC);
        PhotoOps.WbFromLinearSample(0.2, 0.2, 0.2, out double tNeutral, out double uN);
        Check(tWarmSample > 0.3, $"wb picker blue-ish sample -> warm correction ({tWarmSample:0.##})");
        Check(tCoolSample < -0.3, $"wb picker red-ish sample -> cool correction ({tCoolSample:0.##})");
        Check(Math.Abs(tNeutral) < 1e-6 && Math.Abs(uN) < 1e-6, $"wb picker neutral sample -> no change ({tNeutral:0.###})");
        // Round trip: any cast within range, picked and applied, gives an exactly neutral sample.
        bool rt = true; string worst = "";
        foreach (var (cr, cg, cb) in new[] { (1.8, 1.0, 0.45), (0.6, 1.0, 1.7), (1.0, 1.35, 1.0), (1.1, 0.8, 1.2), (2.3, 1.0, 0.35) })
        {
            double sr = 0.2 * cr, sg = 0.2 * cg, sb = 0.2 * cb;
            bool ok = PhotoOps.WbFromLinearSample(sr, sg, sb, out double tt, out double uu);
            var (k1, k2, k3) = PhotoOps.WbGains(tt, uu);
            double e1 = Math.Abs(Math.Log(sr * k1 / (sg * k2))), e2 = Math.Abs(Math.Log(sb * k3 / (sg * k2)));
            if (!ok || e1 > 1e-6 || e2 > 1e-6) { rt = false; worst = $"cast {cr}/{cg}/{cb}: ok={ok} err {e1:0.0000}/{e2:0.0000}"; }
        }
        Check(rt, "wb picker round trip neutralizes casts incl. green and strong tungsten " + worst);
        bool beyond = !PhotoOps.WbFromLinearSample(0.2 * 20, 0.2, 0.2 / 20, out double tb, out _);
        Check(beyond && tb < -0.999, $"wb picker: cast beyond range reported and clamped ({tb:0.###})");
    }

    private static BitmapSource MakeHighlightSource()
    {
        int w = 240, h = 200;
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            byte v = (byte)(y < 100 ? 235 : 60);
            for (int x = 0; x < w; x++)
            {
                buf[y * stride + x * 4 + 0] = v;
                buf[y * stride + x * 4 + 1] = v;
                buf[y * stride + x * 4 + 2] = v;
                buf[y * stride + x * 4 + 3] = 255;
            }
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static float LumMeanRegion(BitmapSource img, int x0, int y0, int w, int h)
    {
        var buf = new byte[w * 4];
        double total = 0;
        for (int y = 0; y < h; y++)
        {
            img.CopyPixels(new Int32Rect(x0, y0 + y, w, 1), buf, buf.Length, 0);
            for (int x = 0; x < w; x++)
            {
                total += 0.2126 * buf[x * 4 + 2] + 0.7152 * buf[x * 4 + 1] + 0.0722 * buf[x * 4];
            }
        }
        return (float)(total / Math.Max(1, w * h));
    }

    private static BitmapSource MakeQuadSource(int w, int h)
    {
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int o = y * stride + x * 4;
                bool top = y < h / 2;
                bool left = x < w / 2;
                if (top && left) { buf[o] = 0; buf[o + 1] = 0; buf[o + 2] = 200; }
                else if (top) { buf[o] = 200; buf[o + 1] = 0; buf[o + 2] = 0; }
                else if (left) { buf[o] = 0; buf[o + 1] = 200; buf[o + 2] = 0; }
                else { buf[o] = 220; buf[o + 1] = 200; buf[o + 2] = 200; }
                buf[o + 3] = 255;
            }
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static (byte b, byte g, byte r, byte a) Probe(BitmapSource img, int x, int y)
    {
        var buf = new byte[4];
        img.CopyPixels(new Int32Rect(x, y, 1, 1), buf, 4, 0);
        return (buf[0], buf[1], buf[2], buf[3]);
    }

    private static long BitmapDiff(BitmapSource a, BitmapSource b)
    {
        if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight) return long.MaxValue;
        int w = a.PixelWidth;
        int h = a.PixelHeight;
        var ba = new byte[(long)w * 4 * h];
        var bb = new byte[(long)w * 4 * h];
        a.CopyPixels(ba, w * 4, 0);
        b.CopyPixels(bb, w * 4, 0);
        long diff = 0;
        for (int i = 0; i < ba.Length; i++)
            diff += Math.Abs(ba[i] - bb[i]);
        return diff;
    }

    private static void TestPhotoGeo()
    {
        Check(GeoState.Default.IsDefault, "geo default is neutral");
        var quad = MakeQuadSource(101, 101);
        var fullBox = new Size(202, 202);

        var (same, sameBox) = PhotoGeo.Apply(quad, fullBox, GeoState.Default);
        Check(ReferenceEquals(same, quad) && sameBox == fullBox, "geo neutral passthrough");

        var (r1, b1) = PhotoGeo.Apply(quad, fullBox, new GeoState { Rot90 = 1 });
        Check(r1.PixelWidth == 101 && r1.PixelHeight == 101, "rot90 dims swapped");
        Check(Math.Abs(b1.Width - 202) < 1e-6 && Math.Abs(b1.Height - 202) < 1e-6, "rot90 native box swapped");
        var tl = Probe(r1, 0, 0);
        var tr = Probe(r1, 100, 0);
        var bl = Probe(r1, 0, 100);
        Check(tl.g == 200 && tl.r == 0 && tl.b == 0, "rot90 CW: source bottom-left -> top-left");
        Check(tr.r == 200 && tr.g == 0 && tr.b == 0, "rot90 CW: source top-left -> top-right");
        Check(bl.r == 200 && bl.g == 200 && bl.b == 220, "rot90 CW: source bottom-right -> bottom-left");

        var (r4, _) = PhotoGeo.Apply(quad, fullBox, new GeoState { Rot90 = 4 });
        Check(BitmapDiff(r4, quad) == 0, "rot 360 is identity");

        var (c1, b2) = PhotoGeo.Apply(quad, fullBox, new GeoState { CropX = 0, CropY = 0, CropW = 0.5, CropH = 0.5 });
        Check(c1.PixelWidth == 51 && c1.PixelHeight == 51, "crop dims on 0.5 fraction");
        Check(Math.Abs(b2.Width - 101) < 1e-6 && Math.Abs(b2.Height - 101) < 1e-6, "crop scales native box");
        var cc = Probe(c1, 25, 25);
        Check(cc.r == 200 && cc.g == 0 && cc.b == 0, "crop keeps top-left quadrant");

        var rect = GeoState.RotateCropFractions(0.5, 0.0, 0.5, 1.0, 1);
        Check(Math.Abs(rect.X) < 1e-9 && Math.Abs(rect.Y - 0.5) < 1e-9 &&
              Math.Abs(rect.W - 1.0) < 1e-9 && Math.Abs(rect.H - 0.5) < 1e-9, "quarter-turn crop rect preserved");
        var two = PhotoGeo.Apply(PhotoGeo.Apply(quad, fullBox, new GeoState { CropX = 0.5, CropY = 0, CropW = 0.5, CropH = 1 }).Src, new Size(101, 202),
            new GeoState { Rot90 = 1 });
        var one = PhotoGeo.Apply(quad, fullBox, new GeoState { CropX = 0.5, CropY = 0, CropW = 0.5, CropH = 1 }.WithRotation(1));
        Check(BitmapDiff(two.Src, one.Src) == 0, "crop-then-rotate equals rotate state");

        double inset = PhotoGeo.InsetScale(100, 50, 45);
        Check(Math.Abs(inset - 0.47140) < 1e-4, "inset scale formula at 45 degrees");

        var (f30, fBox) = PhotoGeo.Apply(quad, fullBox, new GeoState { Angle = 30 });
        double t30 = PhotoGeo.InsetScale(101, 101, 30);
        Check(f30.PixelWidth == (int)Math.Round(101 * t30) && f30.PixelHeight == f30.PixelWidth, "free rotate dims = inset");
        Check(Math.Abs(fBox.Width - 202 * t30) < 1e-6, "free rotate scales native box");

        var halves = MakeHalvesSource(201, 201);
        var rot25 = PhotoGeo.RotateFree(halves, 25);
        var rightPx = Probe(rot25, (int)(0.75 * rot25.PixelWidth), rot25.PixelHeight / 2);
        var leftPx = Probe(rot25, (int)(0.25 * rot25.PixelWidth), rot25.PixelHeight / 2);
        Check(rightPx.r > 150 && rightPx.g < 50, "CW rotate: top content moves right");
        Check(leftPx.b > 150 && leftPx.r < 50, "CW rotate: bottom content moves left");

        var block = MakeCenterBlockSource(201, 201, 40);
        var rot18 = PhotoGeo.RotateFree(block, 18);
        var mid = Probe(rot18, rot18.PixelWidth / 2, rot18.PixelHeight / 2);
        Check(Math.Abs(mid.r - 30) <= 3 && Math.Abs(mid.g - 150) <= 3 && Math.Abs(mid.b - 220) <= 3, "rotate keeps center block unblended");

        var img = new Raw16Image(61, 61);
        for (int y = 0; y < 61; y++)
            for (int x = 0; x < 61; x++)
            {
                int i = y * 61 + x;
                img.R[i] = (ushort)(y * 61 + x);
                img.G[i] = (ushort)(y * 61 + x + 20000);
                img.B[i] = (ushort)(y * 61 + x + 40000);
            }
        var c16 = PhotoGeo.Apply(img, new GeoState { CropX = 0.3, CropY = 0.3, CropW = 0.4, CropH = 0.4 });
        Check(c16.W == 25 && c16.H == 25, "raw16 crop dims");
        Check(c16.R[0] == 18 * 61 + 18 && c16.R[c16.R.Length - 1] == 42 * 61 + 42, "raw16 crop region values");

        var small = new Raw16Image(3, 5);
        for (int i = 0; i < small.R.Length; i++) small.R[i] = (ushort)(i + 1);
        var rot = PhotoGeo.Apply(small, new GeoState { Rot90 = 1 });
        Check(rot.W == 5 && rot.H == 3, "raw16 rot dims");
        bool mapOk = true;
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 5; x++)
                if (rot.R[y * 5 + x] != small.R[(5 - 1 - x) * 3 + y]) mapOk = false;
        Check(mapOk, "raw16 rot90 CW pixel mapping");

        var block16 = new Raw16Image(201, 201);
        for (int i = 0; i < block16.R.Length; i++)
        {
            int y = i / 201;
            int x = i % 201;
            bool inside = Math.Abs(x - 100) <= 20 && Math.Abs(y - 100) <= 20;
            block16.R[i] = inside ? (ushort)30 : (ushort)10;
            block16.G[i] = inside ? (ushort)150 : (ushort)10;
            block16.B[i] = inside ? (ushort)220 : (ushort)10;
        }
        var rot16free = PhotoGeo.Apply(block16, new GeoState { Angle = 18 });
        int ci = rot16free.H / 2 * rot16free.W + rot16free.W / 2;
        Check(Math.Abs(rot16free.R[ci] - 30) <= 3 && Math.Abs(rot16free.G[ci] - 150) <= 3 && Math.Abs(rot16free.B[ci] - 220) <= 3, "raw16 rotate keeps center block");
    }

    private static BitmapSource MakeHalvesSource(int w, int h)
    {
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int o = y * stride + x * 4;
                if (y < h / 2) buf[o + 2] = 200;
                else buf[o] = 200;
                buf[o + 3] = 255;
            }
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static BitmapSource MakeCenterBlockSource(int w, int h, int half)
    {
        int stride = w * 4;
        var buf = new byte[stride * h];
        int cx = w / 2;
        int cy = h / 2;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int o = y * stride + x * 4;
                if (Math.Abs(x - cx) <= half && Math.Abs(y - cy) <= half)
                {
                    buf[o] = 220;
                    buf[o + 1] = 150;
                    buf[o + 2] = 30;
                }
                else
                {
                    buf[o] = 10;
                    buf[o + 1] = 10;
                    buf[o + 2] = 10;
                }
                buf[o + 3] = 255;
            }
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    // Single-slider NR must remove noise in flat areas while keeping edges and texture that sit
    // well above the noise floor, and must leave a clean image essentially untouched.
    private static void TestNoiseReductionDetail()
    {
        const int w = 256, h = 256;
        float Clean(int x, int y)
        {
            if (y >= 128) return x < 128 ? 60f : 180f;
            if (x < 128) return 110f;
            return ((x / 4) & 1) == 0 ? 70f : 150f;
        }
        BitmapSource Make(double sigma, int seed)
        {
            var rnd = new Random(seed);
            var buf = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int o = (y * w + x) * 4;
                    float c = Clean(x, y);
                    for (int k = 0; k < 3; k++)
                    {
                        double g = Math.Sqrt(-2.0 * Math.Log(1.0 - rnd.NextDouble())) * Math.Cos(2.0 * Math.PI * rnd.NextDouble());
                        buf[o + k] = (byte)Math.Clamp((int)Math.Round(c + sigma * g), 0, 255);
                    }
                    buf[o + 3] = 255;
                }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, w * 4);
            bmp.Freeze();
            return bmp;
        }
        byte[] Px(BitmapSource b)
        {
            var p = new byte[w * h * 4];
            b.CopyPixels(p, w * 4, 0);
            return p;
        }
        double G(byte[] p, int x, int y) => p[(y * w + x) * 4 + 1];
        double Stripe(byte[] p)
        {
            double on = 0, off = 0;
            int n = 0;
            for (int y = 20; y < 108; y++)
                for (int x = 140; x < 244; x++)
                {
                    if (((x / 4) & 1) == 0) on += G(p, x, y); else off += G(p, x, y);
                    n++;
                }
            return (off - on) / (n / 2.0);
        }
        double Edge(byte[] p)
        {
            double s = 0;
            for (int y = 140; y < 244; y++) s += (G(p, 128, y) + G(p, 129, y)) - (G(p, 126, y) + G(p, 127, y));
            return s / 2.0 / 104.0;
        }
        double Flat(byte[] p)
        {
            double m = 0, m2 = 0;
            int n = 0;
            for (int y = 20; y < 108; y++)
                for (int x = 20; x < 108; x++) { double v = G(p, x, y); m += v; m2 += v * v; n++; }
            m /= n;
            return Math.Sqrt(Math.Max(m2 / n - m * m, 0));
        }
        double ChromaFlat(byte[] p)
        {
            double s = 0;
            int n = 0;
            for (int y = 20; y < 108; y++)
                for (int x = 20; x < 108; x++)
                {
                    int o = (y * w + x) * 4;
                    s += Math.Abs(p[o + 2] - p[o + 1]) + Math.Abs(p[o] - p[o + 1]);
                    n++;
                }
            return s / n;
        }

        var noisy = Make(8.0, 21);
        var clean = Make(0.0, 21);
        var pn = Px(noisy);
        var pc = Px(clean);
        var outN = Px(AdjustmentsProcessor.Apply(noisy, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Denoise = 1.0, ColorNoise = 1.0 })!);
        var outMid = Px(AdjustmentsProcessor.Apply(noisy, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Denoise = 0.5, ColorNoise = 0.5 })!);
        double f0 = Flat(pn), f1 = Flat(outN), fm = Flat(outMid);
        Check(f1 < f0 * 0.4, $"NR 100 removes flat-area noise ({f0:0.##} -> {f1:0.##})");
        Check(fm < f0 && fm > f1, $"NR 50 sits between (flat {f0:0.##} -> {fm:0.##} -> {f1:0.##})");
        double c0 = ChromaFlat(pn), c1 = ChromaFlat(outMid);
        Check(c1 < c0 * 0.35, $"NR 50 already removes most color noise ({c0:0.##} -> {c1:0.##})");
        double e0 = Edge(pc), e1 = Edge(outN);
        Check(e1 > e0 * 0.9, $"NR 100 keeps edge contrast ({e0:0.#} -> {e1:0.#})");
        double s0 = Stripe(pc), s1 = Stripe(outN);
        Check(s1 > s0 * 0.85, $"NR 100 keeps fine texture (stripes {s0:0.#} -> {s1:0.#})");

        var outClean = Px(AdjustmentsProcessor.Apply(clean, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Denoise = 1.0, ColorNoise = 1.0 })!);
        double diff = 0;
        for (int i = 0; i < pc.Length; i += 4) diff += Math.Abs(outClean[i + 1] - pc[i + 1]);
        diff /= w * h;
        Check(diff < 1.5, $"NR 100 leaves a clean image almost untouched (mean diff {diff:0.##})");

        // Extended range (sliders up to 200): up to 100 nothing changes, past it the plan grows and one coarser scale joins.
        var p100 = NoiseReduction.Plan(1.0, 1.0);
        var p200 = NoiseReduction.Plan(2.0, 2.0);
        var p150 = NoiseReduction.Plan(1.5, 1.5);
        Check(p100.YK.Length == NoiseReduction.LumaScales && p100.CK.Length == NoiseReduction.ChromaScales &&
              p100.YK.All(k => k == 3f) && p100.CK.All(k => k == 6f) && Math.Abs(p100.KeepY - 0.12f) < 1e-6f,
              "NR plan at 100 is the same as before the extended range");
        Check(p200.YK.Length == NoiseReduction.LumaScales + 1 && p200.CK.Length == NoiseReduction.ChromaScales + 1 &&
              p200.Ky == 4.5f && p200.YK.All(k => k == 4.5f) && p200.CK.All(k => k == p200.Kc) && p200.KeepY == 0f && p150.YK[^1] > 0f && p150.YK[^1] < p200.YK[^1] &&
              NoiseReduction.Plan(3.0, 3.0).Ky == 4.5f, "NR plan past 100: stronger threshold, no kept grain, extra scale ramps in, clamped at 200");
        var p101 = NoiseReduction.Plan(1.01, 1.01);
        Check(p101.YK[^1] < 0.1f && p101.CK[^1] < 0.2f, "NR plan just past 100: the extra scale starts near 0 (no jump)");
        var out200 = Px(AdjustmentsProcessor.Apply(noisy, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Denoise = 2.0, ColorNoise = 2.0 })!);
        double f2 = Flat(out200), e2 = Edge(out200);
        Check(f2 < f1 * 0.8, $"NR 200 removes more flat-area noise than 100 ({f1:0.##} -> {f2:0.##})");
        Check(e2 > e0 * 0.75, $"NR 200 keeps most edge contrast ({e0:0.#} -> {e2:0.#}; the strongest setting trades some for smoothness)");

        // RAW16: photon-like noise (sigma ~ sqrt(signal)) in a dark and a bright patch, CPU vs GPU.
        int rw = 2400, rh = 1800;
        var raw = new Raw16Image(rw, rh);
        var rnd = new Random(5);
        for (int y = 0; y < rh; y++)
            for (int x = 0; x < rw; x++)
            {
                int i = y * rw + x;
                double v = x < rw / 2 ? 0.03 : 0.4;
                if (y > rh / 2 && ((x / 6) & 1) == 0) v *= 1.6;
                for (int c = 0; c < 3; c++)
                {
                    double g = Math.Sqrt(-2.0 * Math.Log(1.0 - rnd.NextDouble())) * Math.Cos(2.0 * Math.PI * rnd.NextDouble());
                    ushort u = (ushort)Math.Clamp(Math.Round((v + 0.012 * Math.Sqrt(v) * g) * 65535.0), 0, 65535);
                    if (c == 0) raw.R[i] = u; else if (c == 1) raw.G[i] = u; else raw.B[i] = u;
                }
            }
        double Sd16(Raw16Image img, int x0, int y0)
        {
            double m = 0, m2 = 0;
            int n = 0;
            for (int y = y0; y < y0 + 200; y++)
                for (int x = x0; x < x0 + 200; x++) { double v = img.G[y * img.W + x]; m += v; m2 += v * v; n++; }
            m /= n;
            return Math.Sqrt(Math.Max(m2 / n - m * m, 0)) / Math.Max(m, 1);
        }
        var n16 = Adjust16.Apply(raw, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Exposure = 0.0001 });
        var d16 = Adjust16.Apply(raw, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Denoise = 1.0, ColorNoise = 1.0 });
        double dark0 = Sd16(n16, 200, 300), dark1 = Sd16(d16, 200, 300);
        double bright0 = Sd16(n16, 1500, 300), bright1 = Sd16(d16, 1500, 300);
        Check(dark1 < dark0 * 0.5 && bright1 < bright0 * 0.5,
              $"NR RAW16 removes noise in dark and bright areas (dark {dark0:0.####} -> {dark1:0.####}, bright {bright0:0.####} -> {bright1:0.####})");
        var g16 = Adjust16.TryApplyGpu(raw, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { Denoise = 1.0, ColorNoise = 1.0 });
        Check(g16 is not null, "NR RAW16 gpu run");
        if (g16 is not null)
        {
            long sum = 0;
            int max = 0;
            for (int i = 0; i < d16.G.Length; i += 7)
            {
                int dd = Math.Abs(d16.G[i] - g16.G[i]);
                sum += dd;
                if (dd > max) max = dd;
            }
            double mean = sum / (double)((d16.G.Length + 6) / 7);
            Check(mean < 4.0 && max < 256, $"NR RAW16 gpu matches cpu (mean {mean:0.##}, max {max})");
        }
        var strong = new PhotoAdjustments { Denoise = 1.8, ColorNoise = 1.7 };
        var d16s = Adjust16.Apply(raw, 0.0, 1.0, null, out _, extra: strong);
        double dark2 = Sd16(d16s, 200, 300);
        Check(dark2 < dark1, $"NR RAW16 180 removes more dark-area noise than 100 ({dark1:0.####} -> {dark2:0.####})");
        var g16s = Adjust16.TryApplyGpu(raw, 0.0, 1.0, null, out _, extra: strong);
        if (g16s is not null)
        {
            long sum = 0;
            int max = 0;
            for (int i = 0; i < d16s.G.Length; i += 7)
            {
                int dd = Math.Abs(d16s.G[i] - g16s.G[i]);
                sum += dd;
                if (dd > max) max = dd;
            }
            double mean = sum / (double)((d16s.G.Length + 6) / 7);
            Check(mean < 4.0 && max < 256, $"NR RAW16 180 gpu matches cpu (mean {mean:0.##}, max {max})");
        }
    }

    // Colored speckles (isolated pixels and 2x2 clusters far off the noise distribution, as in
    // demosaiced shadows) must go with the color slider, while luminance stays as it was.
    private static void TestColorSpeckle()
    {
        const int w = 240, h = 240;
        var rnd = new Random(3);
        var buf = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            int o = i * 4;
            for (int k = 0; k < 3; k++)
            {
                double g = Math.Sqrt(-2.0 * Math.Log(1.0 - rnd.NextDouble())) * Math.Cos(2.0 * Math.PI * rnd.NextDouble());
                buf[o + k] = (byte)Math.Clamp((int)Math.Round(90 + 3 * g), 0, 255);
            }
            buf[o + 3] = 255;
        }
        var spots = new List<int>();
        for (int y = 6; y < h - 6; y += 12)
            for (int x = 6; x < w - 6; x += 12)
            {
                int size = ((x / 12 + y / 12) & 1) == 0 ? 1 : 2;
                int ch = rnd.Next(3);
                for (int dy = 0; dy < size; dy++)
                    for (int dx = 0; dx < size; dx++)
                    {
                        int o = ((y + dy) * w + x + dx) * 4;
                        buf[o + ch] = (byte)Math.Min(255, buf[o + ch] + 70);
                        buf[o + (ch + 1) % 3] = (byte)Math.Max(0, buf[o + (ch + 1) % 3] - 35);
                        spots.Add((y + dy) * w + x + dx);
                    }
            }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, w * 4);
        src.Freeze();
        double Chroma(byte[] p)
        {
            double s = 0;
            foreach (int i in spots)
            {
                int o = i * 4;
                double m = (p[o] + p[o + 1] + p[o + 2]) / 3.0;
                s += Math.Abs(p[o] - m) + Math.Abs(p[o + 1] - m) + Math.Abs(p[o + 2] - m);
            }
            return s / spots.Count;
        }
        double Luma(byte[] p)
        {
            double s = 0;
            for (int i = 0; i < w * h; i++) s += 0.25 * p[i * 4] + 0.5 * p[i * 4 + 1] + 0.25 * p[i * 4 + 2];
            return s / (w * h);
        }
        byte[] Run(PhotoAdjustments a)
        {
            var r = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _, extra: a)!;
            var p = new byte[w * h * 4];
            r.CopyPixels(p, w * 4, 0);
            return p;
        }
        double c0 = Chroma(buf);
        var lumaOnly = Run(new PhotoAdjustments { Denoise = 1.0 });
        var color = Run(new PhotoAdjustments { ColorNoise = 1.0 });
        Check(Chroma(lumaOnly) > c0 * 0.6, $"luma NR alone leaves color speckles to the color slider ({c0:0.#} -> {Chroma(lumaOnly):0.#})");
        Check(Chroma(color) < c0 * 0.2, $"color NR 100 removes color speckles ({c0:0.#} -> {Chroma(color):0.#})");
        Check(Math.Abs(Luma(color) - Luma(buf)) < 0.5, $"color NR keeps luminance ({Luma(buf):0.##} vs {Luma(color):0.##})");
    }

    private static void TestChromaNoise()
    {
        var jBase = MakeChromaNoiseSource(320, 240, seed: 7);
        double j0 = ChromaStddev(jBase);
        foreach (var (v, min) in new[] { (0.3, 0.20), (0.6, 0.55), (1.0, 0.75) })
        {
            var after = AdjustmentsProcessor.Apply(jBase, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { ColorNoise = v });
            double red = 1.0 - ChromaStddev(after) / j0;
            Check(red >= min, $"chroma NR JPEG {v * 100:##} reduces color noise ({red:P0})");
        }

        int w = 2048, h = 2048;
        var raw = new Raw16Image(w, h);
        uint rng = 1234567u;
        for (int i = 0; i < raw.R.Length; i++)
        {
            ushort baseV = (ushort)Math.Round(0.18 * 65535.0);
            for (int c = 0; c < 3; c++)
            {
                rng = rng * 1664525u + 1013904223u;
                int d = (int)((rng >> 8) % 12000) - 6000;
                ushort val = (ushort)Math.Clamp(baseV + d, 0, 65535);
                if (c == 0) raw.R[i] = val;
                else if (c == 1) raw.G[i] = val;
                else raw.B[i] = val;
            }
        }
        double ChromaMean16(Raw16Image img)
        {
            double s = 0;
            long n = 0;
            for (int i = 0; i < img.R.Length; i++)
            {
                double lum = 0.2126 * img.R[i] + 0.7152 * img.G[i] + 0.0722 * img.B[i];
                s += Math.Abs(img.R[i] - lum) + Math.Abs(img.G[i] - lum) + Math.Abs(img.B[i] - lum);
                n += 3;
            }
            return s / n / 65535.0;
        }
        double LumaMean16(Raw16Image img)
        {
            double s = 0;
            long n = 0;
            for (int i = 0; i < img.R.Length; i++)
            {
                s += 0.2126 * img.R[i] + 0.7152 * img.G[i] + 0.0722 * img.B[i];
                n++;
            }
            return s / n / 65535.0;
        }
        var neutral16 = Adjust16.Apply(raw, 0.0, 1.0, null, out _, extra: new PhotoAdjustments());
        double c0 = ChromaMean16(neutral16);
        foreach (var (v, min) in new[] { (0.3, 0.2), (0.6, 0.55), (1.0, 0.75) })
        {
            var cn = Adjust16.Apply(raw, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { ColorNoise = v });
            double red = 1.0 - ChromaMean16(cn) / c0;
            Check(red >= min, $"chroma NR RAW16 {v * 100:##} reduces color noise ({red:P0})");
        }
        var cn1 = Adjust16.Apply(raw, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { ColorNoise = 1.0 });
        Check(Math.Abs(LumaMean16(cn1) - LumaMean16(neutral16)) < 0.01,
              $"chroma NR RAW16 max keeps luma ({LumaMean16(cn1):0.####} vs {LumaMean16(neutral16):0.####})");

        var gpuCn = Adjust16.TryApplyGpu(raw, 0.0, 1.0, null, out _, extra: new PhotoAdjustments { ColorNoise = 1.0 });
        Check(gpuCn is not null, "chroma NR gpu run");
        if (gpuCn is not null)
        {
            long s5 = 0;
            long c5 = 0;
            for (int i = 0; i < cn1.R.Length; i += 3)
            {
                s5 += Math.Max(Math.Abs(cn1.R[i] - gpuCn.R[i]),
                    Math.Max(Math.Abs(cn1.G[i] - gpuCn.G[i]), Math.Abs(cn1.B[i] - gpuCn.B[i])));
                c5++;
            }
            double m5 = s5 / (double)c5;
            Check(m5 < 8.0, $"chroma NR gpu vs cpu mean abs diff ({m5:0.##})");
        }
    }

    private static void TestPhotoMeta()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imgviewer_metatest"));

        var wb = new WriteableBitmap(16, 16, 96, 96, PixelFormats.Rgb24, null);
        var md = new BitmapMetadata("jpg");
        md.SetQuery("/app1/ifd/{ushort=271}", "TestCam");
        md.SetQuery("/app1/ifd/{ushort=272}", "TestModel 100");
        md.SetQuery("/app1/ifd/{ushort=306}", "2026:01:02 03:04:05");
        md.SetQuery("/app1/ifd/exif/{ushort=33434}", 1uL | (60uL << 32));
        md.SetQuery("/app1/ifd/exif/{ushort=33437}", 40uL | (10uL << 32));
        md.SetQuery("/app1/ifd/exif/{ushort=37386}", 50uL | (10uL << 32));
        md.SetQuery("/app1/ifd/exif/{ushort=34855}", (ushort)400);
        string jpg = Path.Combine(dir.FullName, "exif.jpg");
        var enc = new JpegBitmapEncoder { QualityLevel = 90 };
        enc.Frames.Add(BitmapFrame.Create(wb, null, md, null));
        using (var fs = File.Create(jpg)) enc.Save(fs);

        var m = PhotoMetaReader.Get(jpg);
        Check(m is not null, "jpeg exif meta found");
        if (m is not null)
        {
            Check(m.Camera != null && m.Camera.Contains("TestModel"), $"jpeg meta camera ({m.Camera})");
            Check(m.DateText == "2026-01-02 03:04", $"jpeg meta date ({m.DateText})");
            Check(m.ShutterText == "1/60 s", $"jpeg meta shutter ({m.ShutterText})");
            Check(m.ApertureText == "f/4", $"jpeg meta aperture ({m.ApertureText})");
            Check(m.FocalText == "5 mm", $"jpeg meta focal ({m.FocalText})");
            Check(m.IsoText == "ISO 400", $"jpeg meta iso ({m.IsoText})");
            Console.WriteLine("jpeg meta: " + m.Summary);
        }

        string plain = Path.Combine(dir.FullName, "plain.jpg");
        var enc2 = new JpegBitmapEncoder { QualityLevel = 90 };
        enc2.Frames.Add(BitmapFrame.Create(wb));
        using (var fs = File.Create(plain)) enc2.Save(fs);
        Check(PhotoMetaReader.Get(plain) is null, "plain jpeg has no meta");
        Check(PhotoMetaReader.Get(Path.Combine(dir.FullName, "nope.png")) is null, "missing file has no meta");

        foreach (var f in new[] { @"D:\temp\test-raw\DSC01670.ARW", @"D:\temp\test-raw\1150886458.nef", @"D:\temp\test-raw\P1018567.RW2" })
        {
            if (!File.Exists(f)) { Check(false, $"meta raw sample present: {f}"); continue; }
            var r = PhotoMetaReader.Get(f);
            Check(r is not null, $"raw meta found ({Path.GetFileName(f)})");
            if (r is null) continue;
            Check(r.Camera != null && r.Camera.Length > 1, $"raw meta camera ({Path.GetFileName(f)}: {r.Camera})");
            Check(r.DateText != null && r.DateText[0] == '2', $"raw meta date ({Path.GetFileName(f)}: {r.DateText})");
            Check(r.ShutterText != null && r.ShutterText.EndsWith(" s"), $"raw meta shutter ({Path.GetFileName(f)}: {r.ShutterText})");
            Check(r.ApertureText == null || (r.ApertureText.StartsWith("f/") && r.ApertureText.Length > 2), $"raw meta aperture ({Path.GetFileName(f)}: {r.ApertureText})");
            Check(r.FocalText == null || (r.FocalText.EndsWith(" mm") && double.Parse(r.FocalText.Split(' ')[0]) > 0), $"raw meta focal ({Path.GetFileName(f)}: {r.FocalText})");
            Check(r.IsoText == null || (r.IsoText.StartsWith("ISO ") && int.Parse(r.IsoText.Substring(4)) > 0), $"raw meta iso ({Path.GetFileName(f)}: {r.IsoText})");
            Console.WriteLine($"{Path.GetFileName(f)} meta: {r.Summary}");
        }
    }

    private static unsafe void HeifProbe()
    {
        string dir = Path.Combine(Path.GetTempPath(), "opencode", "heifprobe");
        Directory.CreateDirectory(dir);
        string heic = Path.Combine(dir, "probe.heic");

        int w = 64, h = 128;
        using (var ctx = new HeifContext())
        {
            using var img = new HeifImage(w, h, HeifColorspace.Rgb, HeifChroma.InterleavedRgb24);
            img.AddPlane(HeifChannel.Interleaved, w, h, 8);
            var plane = img.GetPlane(HeifChannel.Interleaved);
            byte* dst = (byte*)plane.Scan0.ToPointer();
            int stride = plane.Stride;
            for (int y = 0; y < h; y++)
            {
                byte* row = dst + (long)y * stride;
                for (int x = 0; x < w; x++)
                {
                    row[x * 3 + 0] = (byte)(x * 4);
                    row[x * 3 + 1] = (byte)(y * 2);
                    row[x * 3 + 2] = 128;
                }
            }
            var descriptors = ctx.GetEncoderDescriptors(HeifCompressionFormat.Hevc);
            Console.WriteLine($"encoders: {descriptors.Count}");
            var enc = ctx.GetEncoder(descriptors[0]);
            enc.SetLossyQuality(85);
            var handle = ctx.EncodeImageAndReturnHandle(img, enc, new HeifEncodingOptions());
            ctx.SetPrimaryImage(handle);
            ctx.WriteToFile(heic);
            Console.WriteLine($"encoded: {heic} {new FileInfo(heic).Length} B");
        }

        using (var ctx = new HeifContext(heic))
        {
            using var handle = ctx.GetPrimaryImageHandle();
            Console.WriteLine($"handle dims {handle.Width}x{handle.Height}");
            byte[] exif = null;
            try { exif = handle.GetExifMetadata(); } catch (Exception ex) { Console.WriteLine("exif absent: " + ex.GetType().Name); }
            Console.WriteLine($"exif: {(exif is null ? "null" : exif.Length + " B")}");
            if (exif is not null) PrintHex(exif, 24);
            using var dec = handle.Decode(HeifColorspace.Rgb, HeifChroma.InterleavedRgb24, new HeifDecodingOptions());
            Console.WriteLine($"decoded dims {dec.Width}x{dec.Height}");
            var pl = dec.GetPlane(HeifChannel.Interleaved);
            Console.WriteLine($"plane {pl.Width}x{pl.Height} stride={pl.Stride} scan0Type={pl.Scan0.GetType().Name}");
            byte* s = (byte*)pl.Scan0.ToPointer();
            int ps = pl.Stride;
            for (int i = 0; i < 3; i++)
            {
                int[] px = { 1, 60, 63 }, py = { 1, 64, 127 };
                byte* p2 = s + (long)py[i] * ps + px[i] * 3;
                Console.WriteLine($"px({px[i]},{py[i]})=({p2[0]},{p2[1]},{p2[2]}) expect={(byte)(px[i] * 4)},{(byte)(py[i] * 2)},{128}");
            }
        }

        var info = ImgViewer.Imaging.HeifDecoder.GetInfo(heic);
        Console.WriteLine($"GetInfo {info.Width}x{info.Height} orient={info.Orientation}");
        var bmp = ImgViewer.Imaging.HeifDecoder.LoadScaled(heic, info, info.Width, info.Height);
        Console.WriteLine($"LoadScaled {bmp.PixelWidth}x{bmp.PixelHeight} fmt={bmp.Format}");
        var colorBuf = new byte[3];
        int stride2 = bmp.PixelWidth * 3;
        int[] sx = { 1, 60, 63 }, xy = { 1, 64, 127 };
        for (int i = 0; i < 3; i++)
        {
            bmp.CopyPixels(new Int32Rect(sx[i], xy[i], 1, 1), colorBuf, 3, 0);
            Console.WriteLine($"dec px({sx[i]},{xy[i]})=({colorBuf[0]},{colorBuf[1]},{colorBuf[2]}) expect={(byte)(sx[i] * 4)},{(byte)(xy[i] * 2)},{128}");
        }
    }

    private static void DumpBoxes(string path, string label)
    {
        byte[] p = File.ReadAllBytes(path);
        int q = 0;
        while (q + 8 <= p.Length)
        {
            int sz = (int)ReadHeifU32(p, q);
            string ty = HeifBoxType(p, q);
            Console.WriteLine($"[{label}] top box @{q}: {ty} size={sz}");
            if (ty == "meta")
            {
                int e = q + sz;
                int c = q + 12;
                while (c + 8 <= e)
                {
                    int cs = (int)ReadHeifU32(p, c);
                    string cy = HeifBoxType(p, c);
                    Console.WriteLine($"[{label}]    meta child @{c}: {cy} size={cs}");
                    if (cy == "iprp")
                    {
                        int ce = c + cs;
                        int cc = c + 8;
                        while (cc + 8 <= ce)
                        {
                            int ccs = (int)ReadHeifU32(p, cc);
                            string ccy = HeifBoxType(p, cc);
                            Console.WriteLine($"[{label}]        iprp child @{cc}: {ccy} size={ccs}");
                            if (ccs < 8) break;
                            cc += ccs;
                        }
                    }
                    if (cs < 8) break;
                    c += cs;
                }
            }
            if (sz < 8) break;
            q += sz;
        }
    }

    private static string PrintHexS(byte[] b, int n)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Math.Min(n, b.Length); i++) sb.Append(b[i].ToString("X2")).Append(' ');
        return sb.ToString();
    }

    private static void PrintHex(byte[] b, int n)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Math.Min(n, b.Length); i++) sb.Append(b[i].ToString("X2")).Append(' ');
        Console.WriteLine(sb.ToString());
    }

    private static void TestRawPreview()
    {
        string arw = @"D:\temp\test-raw\DSC01670.ARW";
        Check(File.Exists(arw), "preview arw sample present");
        if (!File.Exists(arw)) return;

        var full16 = RawDecoder.Decode16(arw, halfSize: false);
        Check(RawDecoder.TryGetInfoHeader(arw, out var hdr), "preview header info");
        Check(hdr.Width == full16.W && hdr.Height == full16.H, $"preview header dims ({hdr.Width}x{hdr.Height} vs {full16.W}x{full16.H})");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var p1 = RawDecoder.TryDecodePreview(arw);
        sw.Stop();
        Check(p1 is not null, "preview decoded");
        Check(sw.ElapsedMilliseconds < 1000, $"preview cold < 1000 ms ({sw.ElapsedMilliseconds})");
        if (p1 is not null)
        {
            Check(p1.PixelWidth > 1000 && p1.PixelHeight > 700, $"preview size ({p1.PixelWidth}x{p1.PixelHeight})");
            double ar1 = p1.PixelWidth / (double)p1.PixelHeight;
            double ar2 = full16.W / (double)full16.H;
            Check(Math.Abs(ar1 - ar2) < 0.03, $"preview aspect ({ar1:0.000} vs {ar2:0.000})");
            var hist = AdjustmentsProcessor.ComputeHistogram(p1);
            if (hist is not null)
            {
                double mean = 0, wsum = 0;
                for (int i = 0; i < 256; i++) { mean += i * hist.Lum[i]; wsum += hist.Lum[i]; }
                mean = wsum > 0 ? mean / wsum : 0;
                Check(mean > 30 && mean < 220, $"preview brightness ({mean:0.#})");
            }
        }

        var p2 = RawDecoder.TryDecodePreview(arw);
        Check(ReferenceEquals(p1, p2), "preview cached hit");

        foreach (var f in new[] { @"D:\temp\test-raw\1150886458.nef", @"D:\temp\test-raw\P1018567.RW2" })
        {
            var p = RawDecoder.TryDecodePreview(f);
            Check(p is not null && p.PixelWidth > 500, $"preview ({Path.GetFileName(f)}) ({p?.PixelWidth}x{p?.PixelHeight})");
        }

        string nef8 = @"D:\temp\test-raw\6365669250.nef";
        Check(RawDecoder.ReadExifOrientation(arw) == 1, "arw exif orientation 1");
        Check(RawDecoder.ReadExifOrientation(nef8) == 8, "nef8 exif orientation 8");
        var full8 = RawDecoder.Decode16(nef8, halfSize: false);
        RawDecoder.TryGetInfoHeader(nef8, out var hdr8);
        Check(hdr8.Width == full8.W && hdr8.Height == full8.H, $"nef8 header dims display ({hdr8.Width}x{hdr8.Height} vs {full8.W}x{full8.H})");
        var p8 = RawDecoder.TryDecodePreview(nef8);
        if (p8 is not null)
        {
            Check(p8.PixelHeight > p8.PixelWidth, $"nef8 preview portrait ({p8.PixelWidth}x{p8.PixelHeight})");
            double a8 = full8.W / (double)full8.H;
            double a8p = p8.PixelWidth / (double)p8.PixelHeight;
            Check(Math.Abs(a8 - a8p) < 0.03, $"nef8 preview aspect ({a8p:0.000} vs {a8:0.000})");
        }
        var al8 = RawDecoder.AlignToPreview(hdr8, RawDecoder.TryDecodePreview(nef8));
        Check(al8.Width == full8.W && al8.Height == full8.H, $"nef8 aligned dims ({al8.Width}x{al8.Height} vs {full8.W}x{full8.H})");

        string nefBe = @"D:\temp\test-raw\DSC_1007.NEF";
        if (File.Exists(nefBe))
        {
            Check(RawDecoder.ReadExifOrientation(nefBe) == 8, "nef-be exif orientation 8");
            RawDecoder.TryGetInfoHeader(nefBe, out var hdrBe);
            var fullBe = RawDecoder.Decode16(nefBe, halfSize: false);
            Check(hdrBe.Width == fullBe.W && hdrBe.Height == fullBe.H, $"nef-be header dims ({hdrBe.Width}x{hdrBe.Height} vs {fullBe.W}x{fullBe.H})");
        }
        else Check(false, "nef-be sample present");

        Console.WriteLine("raw preview: " + (p1 is null ? "FAIL" : $"{p1.PixelWidth}x{p1.PixelHeight}"));
    }

    private static void TestHeif()
    {
        string dir = Path.Combine(Path.GetTempPath(), "imgviewer_heiftest", DateTime.Now.ToString("yyyyMMddHHmmss"));
        Directory.CreateDirectory(dir);

        Check(HeifDecoder.IsHeif("a.heic") && HeifDecoder.IsHeif("b.HEIF") && HeifDecoder.IsHeif("c.hif") && HeifDecoder.IsHeif("d.avif"), "heif ext detect");
        Check(!HeifDecoder.IsHeif("a.jpg") && !HeifDecoder.IsHeif("b.png"), "non-heif rejected");

        var quad = (Func<int, int, (byte, byte, byte)>)((x, y) => x < 64 ? ((byte)200, (byte)30, (byte)30) : ((byte)30, (byte)60, (byte)200));

        string flat = Path.Combine(dir, "flat.heic");
        EncodeHeic(flat, 128, 64, quad, null);
        var info = HeifDecoder.GetInfo(flat);
        Check(info.Width == 128 && info.Height == 64, $"heif info dims ({info.Width}x{info.Height})");
        Check(info.Orientation == 1, $"heif info orient ({info.Orientation})");
        var bmp = HeifDecoder.LoadScaled(flat, info, info.Width, info.Height);
        Check(bmp.PixelWidth == 128 && bmp.PixelHeight == 64, $"heif decode dims ({bmp.PixelWidth}x{bmp.PixelHeight})");
        double err = CompareToBuffer(bmp, MakeRefBuffer(quad, 128, 64));
        Check(err < 8.0, $"heif colors match ({err:0.##})");
        bmp = HeifDecoder.LoadScaled(flat, info, info.Width, info.Height);
        Check(ReferenceEquals(bmp, HeifDecoder.LoadScaled(flat, info, info.Width, info.Height)), "heif cache hit");
        var half = HeifDecoder.LoadScaled(flat, info, 64, 32);
        Check(half.PixelWidth == 64 && half.PixelHeight == 32, $"heif scaled dims ({half.PixelWidth}x{half.PixelHeight})");
        Check(PhotoMetaReader.Get(flat) is null, "heif without exif has no meta");

        var quadP = (Func<int, int, (byte, byte, byte)>)((x, y) => y < 80 ? ((byte)10, (byte)180, (byte)10) : ((byte)180, (byte)170, (byte)20));
        string portrait = Path.Combine(dir, "portrait.heic");
        EncodeHeic(portrait, 96, 160, quadP, BuildExifTiff(6, "TestPhone", "Ultra 15", "2025:06:01 08:30:00", 14, 5, 52, 10, 1, 125, 400));
        var infoP = HeifDecoder.GetInfo(portrait);
        Check(infoP.Width == 160 && infoP.Height == 96, $"heif exif-orient info dims ({infoP.Width}x{infoP.Height})");
        Check(infoP.Orientation == 6, $"heif exif-orient orient ({infoP.Orientation})");
        var bmpP = HeifDecoder.LoadScaled(portrait, infoP, infoP.Width, infoP.Height);
        Check(bmpP.PixelWidth == 160 && bmpP.PixelHeight == 96, $"heif exif-orient decode dims ({bmpP.PixelWidth}x{bmpP.PixelHeight})");
        var bufP = MakeRefBuffer(quadP, 96, 160);
        double errP = CompareToBuffer(bmpP, RotateBufferCW(bufP, 96, 160));
        Check(errP < 8.0, $"heif exif-orient rotated colors ({errP:0.##})");
        var metaP = PhotoMetaReader.Get(portrait);
        Check(metaP is not null, "heif exif meta found");
        if (metaP is not null)
        {
            Check(metaP.Camera == "TestPhone Ultra 15", $"heif meta camera ({metaP.Camera})");
            Check(metaP.DateText == "2025-06-01 08:30", $"heif meta date ({metaP.DateText})");
            Check(metaP.IsoText == "ISO 400", $"heif meta iso ({metaP.IsoText})");
            Check(metaP.ApertureText == "f/2.8", $"heif meta aperture ({metaP.ApertureText})");
            Check(metaP.FocalText == "5.2 mm", $"heif meta focal ({metaP.FocalText})");
            Check(metaP.ShutterText == "1/125 s", $"heif meta shutter ({metaP.ShutterText})");
            Console.WriteLine("heif meta: " + metaP.Summary);
        }

        var quadL = (Func<int, int, (byte, byte, byte)>)((x, y) => x < 128 ? ((byte)200, (byte)30, (byte)30) : ((byte)30, (byte)60, (byte)200));
        string rot = Path.Combine(dir, "container-rot.heic");
        EncodeHeic(rot, 256, 128, quadL, BuildExifTiff(6, "Container", "RotTest", "2025:01:01 00:00:00", 14, 5, 240, 10, 1, 60, 200));
        byte[] patched = PatchInsertIrot(File.ReadAllBytes(rot), 1);
        string rotPatched = Path.Combine(dir, "container-rot-patched.heic");
        File.WriteAllBytes(rotPatched, patched);
        DumpBoxes(rot, "orig");
        DumpBoxes(rotPatched, "patch1");
        var infoR = HeifDecoder.GetInfo(rotPatched);
        Check(infoR.Width == 128 && infoR.Height == 256, $"heif irot info dims ({infoR.Width}x{infoR.Height})");
        var bmpR = HeifDecoder.LoadScaled(rotPatched, infoR, infoR.Width, infoR.Height);
        Check(bmpR.PixelWidth == 128 && bmpR.PixelHeight == 256, $"heif irot decode dims ({bmpR.PixelWidth}x{bmpR.PixelHeight})");
        var bufL = MakeRefBuffer(quadL, 256, 128);
        double errR = CompareToBuffer(bmpR, RotateBufferCCW(bufL, 256, 128));
        Check(errR < 10.0, $"heif irot container-only rotation ({errR:0.##})");
        var metaR = PhotoMetaReader.Get(rotPatched);
        Check(metaR is not null && metaR.Camera == "Container RotTest", $"heif irot meta from exif ({metaR?.Camera})");

        string hif = Path.Combine(dir, "alias.hif");
        File.Copy(flat, hif, true);
        var infoH = HeifDecoder.GetInfo(hif);
        Check(infoH.Width == 128 && infoH.Height == 64, $"heif .hif info dims ({infoH.Width}x{infoH.Height})");

        string bad = Path.Combine(dir, "broken.heic");
        File.WriteAllBytes(bad, new byte[] { 0, 0, 1, 5 });
        bool threw = false;
        try { HeifDecoder.GetInfo(bad); }
        catch (Exception) { threw = true; }
        Check(threw, "corrupt heif fails with exception");

        var listed = ImageFolder.List(dir);
        Check(listed.Count(f => f.EndsWith(".heic", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".hif", StringComparison.OrdinalIgnoreCase)) == 6,
            $"folder lists heif files ({listed.Count})");

        Console.WriteLine("heif: " + (info.Width) + "x" + (info.Height) + " ok");
    }

    private static void EncodeHeic(string path, int w, int h, Func<int, int, (byte, byte, byte)> pattern, byte[]? exif, int quality = 90)
    {
        using var ctx = new HeifContext();
        using var img = new HeifImage(w, h, HeifColorspace.Rgb, HeifChroma.InterleavedRgb24);
        img.AddPlane(HeifChannel.Interleaved, w, h, 8);
        var plane = img.GetPlane(HeifChannel.Interleaved);
        unsafe
        {
            byte* dst = (byte*)plane.Scan0.ToPointer();
            int stride = plane.Stride;
            for (int y = 0; y < h; y++)
            {
                byte* row = dst + (long)y * stride;
                for (int x = 0; x < w; x++)
                {
                    var (r, g, b) = pattern(x, y);
                    row[x * 3 + 0] = r;
                    row[x * 3 + 1] = g;
                    row[x * 3 + 2] = b;
                }
            }
        }
        var descriptors = ctx.GetEncoderDescriptors(HeifCompressionFormat.Hevc);
        if (descriptors.Count == 0) throw new InvalidOperationException("no hevc encoder");
        var enc = ctx.GetEncoder(descriptors[0]);
        enc.SetLossyQuality(quality);
        var handle = ctx.EncodeImageAndReturnHandle(img, enc, new HeifEncodingOptions());
        ctx.SetPrimaryImage(handle);
        if (exif is not null) ctx.AddExifMetadata(handle, exif);
        ctx.WriteToFile(path);
    }

    private static byte[] MakeRefBuffer(Func<int, int, (byte, byte, byte)> pattern, int w, int h)
    {
        var buf = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                var (r, g, b) = pattern(x, y);
                buf[(y * w + x) * 3 + 0] = r;
                buf[(y * w + x) * 3 + 1] = g;
                buf[(y * w + x) * 3 + 2] = b;
            }
        }
        return buf;
    }

    private static double CompareToBuffer(BitmapSource bmp, byte[] refBuf)
    {
        int w = bmp.PixelWidth, h = bmp.PixelHeight;
        var buf = new byte[w * h * 3];
        bmp.CopyPixels(buf, w * 3, 0);
        long acc = 0;
        long n = 0;
        for (int i = 0; i < w * h; i++)
        {
            int o = i * 3;
            acc += Math.Abs(buf[o] - refBuf[o]) + Math.Abs(buf[o + 1] - refBuf[o + 1]) + Math.Abs(buf[o + 2] - refBuf[o + 2]);
            n += 3;
        }
        return n > 0 ? acc / (double)n : 999;
    }

    private static byte[] RotateBufferCW(byte[] src, int w, int h)
    {
        var dst = new byte[h * w * 3];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int di = (x * h + (h - 1 - y)) * 3;
                dst[di + 0] = src[(y * w + x) * 3 + 0];
                dst[di + 1] = src[(y * w + x) * 3 + 1];
                dst[di + 2] = src[(y * w + x) * 3 + 2];
            }
        }
        return dst;
    }

    private static byte[] RotateBufferCCW(byte[] src, int w, int h)
    {
        var dst = new byte[h * w * 3];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int di = ((w - 1 - x) * h + y) * 3;
                dst[di + 0] = src[(y * w + x) * 3 + 0];
                dst[di + 1] = src[(y * w + x) * 3 + 1];
                dst[di + 2] = src[(y * w + x) * 3 + 2];
            }
        }
        return dst;
    }

    private static byte[] BuildExifTiff(int orientation, string make, string model, string date,
        int apertureNum, int apertureDen, int focalNum, int focalDen, int shutterNum, int shutterDen, int iso)
    {
        var outb = new List<byte>();
        var heap = new List<byte>();
        byte[] makeB = Encoding.ASCII.GetBytes(make);
        byte[] modelB = Encoding.ASCII.GetBytes(model);
        byte[] dateB = Encoding.ASCII.GetBytes(date);

        int Put(byte[] b)
        {
            int o = heap.Count;
            heap.AddRange(b);
            heap.Add(0);
            return o;
        }
        int hMake = Put(Encoding.ASCII.GetBytes(make));
        int hModel = Put(Encoding.ASCII.GetBytes(model));
        int hDate = Put(Encoding.ASCII.GetBytes(date));
        int hShutter = heap.Count; heap.AddRange(new byte[8]);
        int hAperture = heap.Count; heap.AddRange(new byte[8]);
        int hFocal = heap.Count; heap.AddRange(new byte[8]);
        if ((heap.Count & 1) != 0) heap.Add(0);
        int baseOff = 140;

        void W(byte[] bytes) => outb.AddRange(bytes);
        void U16(int v) => W(new[] { (byte)v, (byte)(v >> 8) });
        void U32(int v) => W(new[] { (byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24) });
        void Entry(int baseTag, ushort type, int count, int valueOff)
        {
            U16(baseTag);
            U16(type);
            U32(count);
            U32(valueOff);
        }

        W(new byte[] { 0x49, 0x49, 42, 0 });
        U32(8);

        U16(4);
        Entry(271, 2, makeB.Length + 1, baseOff + hMake);
        Entry(272, 2, modelB.Length + 1, baseOff + hModel);
        Entry(274, 3, 1, orientation);
        Entry(34665, 4, 1, 62);
        U32(0);

        U16(6);
        Entry(306, 2, dateB.Length + 1, baseOff + hDate);
        Entry(33434, 5, 1, baseOff + hShutter);
        Entry(33437, 5, 1, baseOff + hAperture);
        Entry(37386, 5, 1, baseOff + hFocal);
        Entry(34855, 3, 1, iso);
        Entry(36867, 2, dateB.Length + 1, baseOff + hDate);
        U32(0);

        var all = new List<byte>(outb);
        all.AddRange(heap);
        int heapStart = outb.Count;
        all[heapStart + hShutter + 0] = (byte)shutterNum; all[heapStart + hShutter + 1] = (byte)(shutterNum >> 8); all[heapStart + hShutter + 2] = (byte)(shutterNum >> 16); all[heapStart + hShutter + 3] = (byte)(shutterNum >> 24);
        all[heapStart + hShutter + 4] = (byte)shutterDen; all[heapStart + hShutter + 5] = (byte)(shutterDen >> 8); all[heapStart + hShutter + 6] = (byte)(shutterDen >> 16); all[heapStart + hShutter + 7] = (byte)(shutterDen >> 24);
        all[heapStart + hAperture + 0] = (byte)apertureNum; all[heapStart + hAperture + 1] = (byte)(apertureNum >> 8); all[heapStart + hAperture + 2] = (byte)(apertureNum >> 16); all[heapStart + hAperture + 3] = (byte)(apertureNum >> 24);
        all[heapStart + hAperture + 4] = (byte)apertureDen; all[heapStart + hAperture + 5] = (byte)(apertureDen >> 8); all[heapStart + hAperture + 6] = (byte)(apertureDen >> 16); all[heapStart + hAperture + 7] = (byte)(apertureDen >> 24);
        all[heapStart + hFocal + 0] = (byte)focalNum; all[heapStart + hFocal + 1] = (byte)(focalNum >> 8); all[heapStart + hFocal + 2] = (byte)(focalNum >> 16); all[heapStart + hFocal + 3] = (byte)(focalNum >> 24);
        all[heapStart + hFocal + 4] = (byte)focalDen; all[heapStart + hFocal + 5] = (byte)(focalDen >> 8); all[heapStart + hFocal + 6] = (byte)(focalDen >> 16); all[heapStart + hFocal + 7] = (byte)(focalDen >> 24);
        return all.ToArray();
    }

    private static byte[] PatchInsertIrot(byte[] src, int angleCode)
    {
        int meta = FindHeifTopBox(src, "meta");
        if (meta < 0) throw new InvalidDataException("no meta box");
        int metaLen = (int)ReadHeifU32(src, meta);
        if (metaLen > src.Length) throw new InvalidDataException("bad meta size");
        int metaEnd = meta + metaLen;

        int pitm = FindHeifChild(src, meta + 12, metaEnd, "pitm");
        if (pitm < 0) throw new InvalidDataException("no pitm");
        int itemId = ReadHeifU16(src, pitm + 12);
        if (src[pitm + 8] != 0) itemId = (int)ReadHeifU32(src, pitm + 12);

        int iprp = FindHeifChild(src, meta + 12, metaEnd, "iprp");
        if (iprp < 0) throw new InvalidDataException("no iprp");
        int iprpEnd = iprp + (int)ReadHeifU32(src, iprp);
        int ipco = FindHeifChild(src, iprp + 8, iprpEnd, "ipco");
        int ipma = FindHeifChild(src, iprp + 8, iprpEnd, "ipma");
        if (ipco < 0 || ipma < 0) throw new InvalidDataException("no ipco/ipma");
        int ipcoEnd = ipco + (int)ReadHeifU32(src, ipco);
        int ipmaEnd = ipma + (int)ReadHeifU32(src, ipma);

        int version = src[ipma + 8];
        bool bigIds = version != 0;
        bool bigCounts = (src[ipma + 9] & 1) != 0;
        if (bigCounts) throw new InvalidDataException("u16 assoc counts unsupported in patch");

        int p = ipma + 12;
        int count = (int)ReadHeifU32(src, p);
        p += 4;
        int insPos = -1;
        int cntPos = -1;
        for (int i = 0; i < count; i++)
        {
            int id = bigIds ? (int)ReadHeifU32(src, p) : ReadHeifU16(src, p);
            p += bigIds ? 4 : 2;
            int n = src[p];
            cntPos = p;
            p++;
            if (id == itemId) insPos = p + n;
            p += n;
        }
        if (insPos < 0) throw new InvalidDataException("primary item not in ipma");

        int propIdx = 0;
        {
            int q = ipco + 8;
            while (q + 8 <= ipcoEnd)
            {
                int sz = (int)ReadHeifU32(src, q);
                if (sz < 8 || q + sz > ipcoEnd) break;
                propIdx++;
                q += sz;
            }
        }
        propIdx++;

        byte[] irot = { 0, 0, 0, 9, (byte)'i', (byte)'r', (byte)'o', (byte)'t', (byte)angleCode };
        int irotLen = irot.Length;
        int delta = irotLen + 1;
        var list = new List<byte>(src);

        void BumpSize(int pos, int amount)
        {
            int v = (int)ReadHeifU32(list.ToArray(), pos) + amount;
            list[pos + 0] = (byte)(v >> 24); list[pos + 1] = (byte)(v >> 16); list[pos + 2] = (byte)(v >> 8); list[pos + 3] = (byte)v;
        }

        BumpSize(ipco, irotLen);
        BumpSize(ipma, 1);
        BumpSize(iprp, delta);
        BumpSize(meta, delta);

        list.InsertRange(ipcoEnd, irot);
        if (insPos > ipcoEnd) insPos += irotLen;
        if (cntPos > ipcoEnd) cntPos += irotLen;
        list.Insert(insPos, (byte)propIdx);
        list[cntPos]++;

        PatchIlocExtents(list, meta + 12, metaEnd + delta, delta);

        return list.ToArray();
    }

    private static void PatchIlocExtents(List<byte> d, int start, int end, int delta)
    {
        int iloc = start;
        while (iloc + 8 <= end)
        {
            int sz = (int)ReadHeifU32(d.ToArray(), iloc);
            string ty = HeifBoxType(d.ToArray(), iloc);
            if (sz < 8 || iloc + sz > end) return;
            if (ty == "iloc")
            {
                byte v = d[iloc + 8];
                byte b1 = d[iloc + 12];
                byte b2 = d[iloc + 13];
                int offSz, lenSz, baseSz, idxSz;
                if (v == 0) { offSz = b1 >> 4; lenSz = b1 & 15; baseSz = b2 >> 4; idxSz = 0; }
                else { offSz = b1 >> 4; lenSz = b1 & 15; baseSz = b2 >> 4; idxSz = v >= 2 ? b2 & 15 : 0; }
                if (Environment.GetEnvironmentVariable("HEIF_DIAG") is not null)
                    Console.WriteLine($"iloc v={v} offSz={offSz} lenSz={lenSz} baseSz={baseSz} idxSz={idxSz}");
                int construction = 0;
                int p = iloc + 14;
                int itemCnt = ReadHeifU16(d.ToArray(), p);
                p += 2;
                for (int i = 0; i < itemCnt; i++)
                {
                    if (v == 2) p += 4;
                    else p += 2;
                    if (v >= 1)
                    {
                        construction = d[p + 1];
                        p += 2;
                    }
                    p += 2;
                    if (baseSz > 0)
                    {
                        long val = ReadHeifN(d, p, baseSz);
                        if (Environment.GetEnvironmentVariable("HEIF_DIAG") is not null)
                            Console.WriteLine($"  item @{p} base {val} -> {val + delta}");
                        WriteHeifN(d, p, baseSz, val + delta);
                    }
                    p += baseSz;
                    int extCnt = ReadHeifU16(d.ToArray(), p);
                    p += 2;
                    for (int k = 0; k < extCnt; k++)
                    {
                        if (baseSz == 0 && offSz > 0)
                        {
                            long val = ReadHeifN(d, p, offSz);
                            WriteHeifN(d, p, offSz, val + delta);
                        }
                        p += idxSz + offSz + lenSz;
                    }
                }
                return;
            }
            iloc += sz;
        }
    }

    private static long ReadHeifN(List<byte> d, int o, int n)
    {
        long v = 0;
        for (int i = 0; i < n; i++) v = v << 8 | d[o + i];
        return v;
    }

    private static void WriteHeifN(List<byte> d, int o, int n, long v)
    {
        for (int i = n - 1; i >= 0; i--) { d[o + i] = (byte)v; v >>= 8; }
    }

    private static int ReadHeifU16(List<byte> d, int o) => d[o] << 8 | d[o + 1];
    private static int ReadHeifU16(byte[] d, int o) => d[o] << 8 | d[o + 1];
    private static uint ReadHeifU32(byte[] d, int o) => (uint)(d[o] << 24 | d[o + 1] << 16 | d[o + 2] << 8 | d[o + 3]);
    private static uint ReadHeifU32(List<byte> d, int o) => (uint)(d[o] << 24 | d[o + 1] << 16 | d[o + 2] << 8 | d[o + 3]);

    private static string HeifBoxType(byte[] d, int p) => $"{(char)d[p + 4]}{(char)d[p + 5]}{(char)d[p + 6]}{(char)d[p + 7]}";
    private static string HeifBoxType(List<byte> d, int p) => $"{(char)d[p + 4]}{(char)d[p + 5]}{(char)d[p + 6]}{(char)d[p + 7]}";

    private static int FindHeifTopBox(byte[] d, string type)
    {
        int p = 0;
        while (p + 8 <= d.Length)
        {
            int sz = (int)ReadHeifU32(d, p);
            if (sz == 0) sz = d.Length - p;
            if (sz < 8 || p + sz > d.Length) return -1;
            if (HeifBoxType(d, p) == type) return p;
            p += sz;
        }
        return -1;
    }

    private static int FindHeifChild(byte[] d, int start, int end, string type)
    {
        int p = start;
        while (p + 8 <= end)
        {
            int sz = (int)ReadHeifU32(d, p);
            if (sz < 8 || p + sz > end) return -1;
            if (HeifBoxType(d, p) == type) return p;
            p += sz;
        }
        return -1;
    }

    private static BitmapSource MakeChromaNoiseSource(int w, int h, int seed)
    {
        int stride = w * 4;
        var buf = new byte[stride * h];
        uint s = (uint)seed;
        for (int i = 0; i < buf.Length; i += 4)
        {
            s = s * 1664525u + 1013904223u;
            int d = (int)(((s >> 16) & 0xFF) % 60) - 30;
            buf[i + 0] = (byte)Math.Clamp(128 + d, 0, 255);
            s = s * 1664525u + 1013904223u;
            d = (int)(((s >> 16) & 0xFF) % 60) - 30;
            buf[i + 1] = (byte)Math.Clamp(128 + d, 0, 255);
            s = s * 1664525u + 1013904223u;
            d = (int)(((s >> 16) & 0xFF) % 60) - 30;
            buf[i + 2] = (byte)Math.Clamp(128 + d, 0, 255);
            buf[i + 3] = 255;
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static float ChromaStddev(BitmapSource img)
    {
        var buf = new byte[img.PixelWidth * img.PixelHeight * 4];
        int w = img.PixelWidth, h = img.PixelHeight;
        img.CopyPixels(buf, w * 4, 0);
        double sum = 0, sum2 = 0;
        long n = 0;
        for (int i = 0; i < buf.Length - 1; i += 4)
        {
            double d = (double)buf[i + 2] - buf[i + 1];
            sum += d;
            sum2 += d * d;
            n++;
        }
        double mean = sum / n;
        return (float)Math.Sqrt(Math.Max(0, sum2 / n - mean * mean));
    }

    private static BitmapSource MakeNoisySource(int w, int h, int seed)
    {
        int stride = w * 4;
        var buf = new byte[stride * h];
        uint s = (uint)seed;
        for (int i = 0; i < buf.Length; i += 4)
        {
            s = s * 1664525u + 1013904223u;
            byte v = (byte)((s >> 16) & 0xFF);
            buf[i] = v; buf[i + 1] = v; buf[i + 2] = v; buf[i + 3] = 255;
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static BitmapSource MakeBlocksSource(int w, int h)
    {
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int v = (x / 40 + y / 40) % 2 == 0 ? 90 : 180;
                buf[y * stride + x * 4 + 0] = (byte)v;
                buf[y * stride + x * 4 + 1] = (byte)v;
                buf[y * stride + x * 4 + 2] = (byte)v;
                buf[y * stride + x * 4 + 3] = 255;
            }
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static float StddevRegion(BitmapSource img, int x0, int y0, int w, int h)
    {
        var buf = new byte[w * h * 4];
        img.CopyPixels(new Int32Rect(x0, y0, w, h), buf, w * 4, 0);
        double mean = 0;
        for (int i = 0; i < buf.Length; i += 4)
        {
            mean += 0.2126 * buf[i + 2] + 0.7152 * buf[i + 1] + 0.0722 * buf[i];
        }
        mean /= w * h;
        double var = 0;
        for (int i = 0; i < buf.Length; i += 4)
        {
            double lum = 0.2126 * buf[i + 2] + 0.7152 * buf[i + 1] + 0.0722 * buf[i];
            var += (lum - mean) * (lum - mean);
        }
        return (float)Math.Sqrt(var / (w * h));
    }

    private static float RowMean(WriteableBitmap bmp, int row)
    {
        int w = bmp.PixelWidth;
        var buf = new byte[w * 4];
        bmp.CopyPixels(new Int32Rect(0, row, w, 1), buf, w * 4, 0);
        long s = 0;
        for (int x = 0; x < w; x++) s += buf[x * 4 + 1];
        return s / (float)w;
    }

    private static void TestMono()
    {
        var src = MakeFlat(255, 255, 255, 255, 128, 128, 128, 0, 0, 0);
        var mono = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _, mono: MonoMode.Documentary);
        Check(mono is not null, "mono apply");
        var m = ReadPixels(mono!);
        Check(m.bright.b == m.bright.g && m.bright.g == m.bright.r && m.dark.b == m.dark.g && m.dark.g == m.dark.r,
              "mono collapses channels");

        var color = AdjustmentsProcessor.Apply(src, 0.0, 1.0, null, out _, mono: MonoMode.None);
        var c = ReadPixels(color!);
        Check(c.bright.b == 255, "no-mono keeps color");

        Check(m.bright.g >= 250, "mono white stays white");
        Check(m.dark.g <= 8 && m.dark.g >= 1, "mono black toe lifted slightly (m.bright)");
        Check(m.mid.g is >= 125 and <= 140, "mono mid gently lifted");

        var warm = MakeFlat(255, 240, 60, 10, 240, 60, 10, 240, 60, 10);
        var cool = MakeFlat(255, 10, 60, 240, 10, 60, 240, 10, 60, 240);
        var mw = ReadPixels(AdjustmentsProcessor.Apply(warm, 0.0, 1.0, null, out _, mono: MonoMode.Documentary)!);
        var mc = ReadPixels(AdjustmentsProcessor.Apply(cool, 0.0, 1.0, null, out _, mono: MonoMode.Documentary)!);
        Check(mw.bright.g - mc.bright.g > 40, $"red-light documentary tone (warm {mw.bright.g} vs cool {mc.bright.g})");

        bool monoIn = false, monoOut = false;
        var ramp = MakeRampSource();
        var rm = AdjustmentsProcessor.Apply(ramp, 0.0, 1.0, null, out _, mono: MonoMode.Documentary);
        var rc = AdjustmentsProcessor.Apply(ramp, 0.0, 1.0, null, out _, mono: MonoMode.None);
        int a0 = ReadRow(rm!, 0).g, a1 = ReadRow(rm!, 1).g, a2 = ReadRow(rm!, 2).g;
        int b0 = ReadRow(rc!, 0).g, b1 = ReadRow(rc!, 1).g, b2 = ReadRow(rc!, 2).g;
        monoIn = a0 < a1 && a1 < a2;
        monoOut = a1 - b1 >= 4;
        Check(monoIn, "mono S-curve monotonic on ramp");
        Check(monoOut, $"mono S-curve adds mid contrast ({a1} vs {b1})");
    }

    private static BitmapSource MakeWbSource()
    {
        const int w = 100, h = 6;
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int x = 0; x < w; x++)
        {
            int vn = 30 + x * 170 / (w - 1);
            for (int row = 0; row < 3; row++)
            {
                buf[row * stride + x * 4 + 0] = (byte)vn;
                buf[row * stride + x * 4 + 1] = (byte)vn;
                buf[row * stride + x * 4 + 2] = (byte)vn;
                buf[row * stride + x * 4 + 3] = 255;
            }
            int v = x * 255 / (w - 1);
            for (int row = 3; row < 6; row++)
            {
                buf[row * stride + x * 4 + 0] = (byte)v;
                buf[row * stride + x * 4 + 1] = (byte)(v / 2);
                buf[row * stride + x * 4 + 2] = (byte)(v / 4);
                buf[row * stride + x * 4 + 3] = 255;
            }
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static void RawOrientProbe(string path)
    {
        int orient = RawDecoder.ReadExifOrientation(path);
        RawDecoder.TryGetInfoHeader(path, out var hdr);
        var full = RawDecoder.Decode16(path, halfSize: false);
        var prev = RawDecoder.TryDecodePreview(path);
        Console.WriteLine($"file={path}");
        Console.WriteLine($"  exif-orient={orient}");
        Console.WriteLine($"  header={hdr.Width}x{hdr.Height} orient={hdr.Orientation}");
        Console.WriteLine($"  full16={full.W}x{full.H}");
        if (prev is not null)
        {
            Console.WriteLine($"  preview={prev.PixelWidth}x{prev.PixelHeight}");
            var al = RawDecoder.AlignToPreview(hdr, prev);
            Console.WriteLine($"  aligned={al.Width}x{al.Height} orient={al.Orientation}");
        }
        else Console.WriteLine("  preview=null");
    }

    private static void MakeExifJpegBySplice(string src, string dst, ushort orientation)
    {
        byte[] jpg = File.ReadAllBytes(src);
        if (jpg[0] != 0xFF || jpg[1] != 0xD8) throw new InvalidDataException("not a jpeg");

        // TIFF (little endian) IFD0 z jednym tagiem: Orientation (0x0112) SHORT, count 1, value
        var tiff = new byte[]
        {
            (byte)'I', (byte)'I', 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00,
            0x01, 0x00,
            0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, (byte)orientation, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00
        };
        var head = new byte[] { (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0x00, 0x00 };
        var payload = new byte[head.Length + tiff.Length];
        head.CopyTo(payload, 0);
        tiff.CopyTo(payload, head.Length);

        int app1Len = payload.Length + 2;
        var app1 = new byte[2 + 2 + payload.Length];
        app1[0] = 0xFF; app1[1] = 0xE1;
        app1[2] = (byte)(app1Len >> 8); app1[3] = (byte)(app1Len & 0xFF);
        payload.CopyTo(app1, 4);

        var outb = new byte[2 + app1.Length + (jpg.Length - 2)];
        outb[0] = 0xFF; outb[1] = 0xD8;
        app1.CopyTo(outb, 2);
        Array.Copy(jpg, 2, outb, 2 + app1.Length, jpg.Length - 2);
        File.WriteAllBytes(dst, outb);
    }

    private static void ProbeDecode(string path)
    {
        try
        {
            var info = ImageLoader.GetInfo(path);
            Console.WriteLine($"{Path.GetFileName(path)}: info={info.Width}x{info.Height} orient={info.Orientation}");
            try
            {
                var img = ImageLoader.LoadScaled(path, info, 1000, 800);
                Console.WriteLine($"  load ok: {img?.PixelWidth}x{img?.PixelHeight}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  LoadScaled FAIL: [{ex.GetType().Name}] {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{Path.GetFileName(path)}: GetInfo FAIL [{ex.GetType().Name}] {ex.Message}");
        }
    }

    private static void MagentaProbe(string path)
    {
        var raw = RawDecoder.Decode16(path, false);
        int n = raw.R.Length;
        long over2k = 0, over4k = 0, over8k = 0;
        double mr = 0, mg = 0, mb = 0;
        long mn = 0;
        for (int i = 0; i < n; i++)
        {
            int r = raw.R[i], g = raw.G[i], b = raw.B[i];
            int score = Math.Min(r, b) - g;
            if (score > 2000) over2k++;
            if (score > 4000) { over4k++; mr += r; mg += g; mb += b; mn++; }
            if (score > 8000) over8k++;
        }
        Console.WriteLine($"== magenta {Path.GetFileName(path)} n={n} ==");
        Console.WriteLine($"  score>2000: {over2k} ({100.0 * over2k / n:0.00}%)  >4000: {over4k}  >8000: {over8k}");
        if (mn > 0) Console.WriteLine($"  mean of >4000: R={mr / mn:0} G={mg / mn:0} B={mb / mn:0}");
    }

    private static void ModeScan(string path)
    {
        Console.WriteLine($"== modescan {Path.GetFileName(path)} ==");
        foreach (int mode in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 })
        {
            ushort[]? data = null;
            int w = 0, h = 0;
            try
            {
                using var r = RawContext.OpenFile(path);
                r.Unpack();
                r.DcrawProcess(p =>
                {
                    p.HalfSize = false;
                    p.UseCameraWb = true;
                    p.OutputBps = 16;
                    p.OutputTiff = false;
                    p.HighlightMode = mode;
                    p.NoAutoBright = true;
                });
                using var img = r.MakeDcrawMemoryImage();
                data = img.AsSpan<ushort>().ToArray();
                w = img.Width;
                h = img.Height;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  mode {mode}: ERROR {ex.GetType().Name}");
                continue;
            }
            var raw = Raw16Image.FromInterleaved(data, w, h);
            long over4k = 0, over2k = 0;
            int n = raw.R.Length;
            for (int i = 0; i < n; i++)
            {
                int score = Math.Min(raw.R[i], raw.B[i]) - raw.G[i];
                if (score > 2000) over2k++;
                if (score > 4000) over4k++;
            }
            Console.WriteLine($"  mode {mode}: magenta>2000={100.0 * over2k / n:0.00}%  >4000={100.0 * over4k / n:0.00}%");
        }
    }

    private static void RegionProbe(string path, double x0f, double y0f, double x1f, double y1f)
    {        var raw = RawDecoder.Decode16(path, false);
        int x0 = (int)(raw.W * x0f), x1 = (int)(raw.W * x1f);
        int y0 = (int)(raw.H * y0f), y1 = (int)(raw.H * y1f);
        double sR = 0, sG = 0, sB = 0, lR = 0, lG = 0, lB = 0;
        long n = 0, cR = 0, cG = 0, cB = 0;
        for (int y = y0; y < y1; y++)
        {
            int row = y * raw.W;
            for (int x = x0; x < x1; x++)
            {
                ushort r = raw.R[row + x], g = raw.G[row + x], b = raw.B[row + x];
                sR += r; sG += g; sB += b;
                if (r >= 65535) cR++;
                if (g >= 65535) cG++;
                if (b >= 65535) cB++;
                lR += r / 65535.0; lG += g / 65535.0; lB += b / 65535.0;
                n++;
            }
        }
        Console.WriteLine($"== region {Path.GetFileName(path)} x[{x0f},{x1f}] y[{y0f},{y1f}] n={n} ==");
        Console.WriteLine($"  mean enc R={sR / n:0} G={sG / n:0} B={sB / n:0}");
        Console.WriteLine($"  clipped R={100.0 * cR / n:0.0}% G={100.0 * cG / n:0.0}% B={100.0 * cB / n:0.0}%");
    }

    private static void MetaProbe(string path)
    {
        using var r = RawContext.OpenFile(path);
        r.Unpack();
        Console.WriteLine($"== meta {Path.GetFileName(path)} ==");
        Console.WriteLine($"  colorMaximum={r.ColorMaximum} adjustMaxThr={r.AdjustMaximumThreshold} gamma={r.Gamma} outColor={r.OutputColorSpace}");
        Console.WriteLine($"  cameraMul=[{string.Join(", ", r.CameraMultipler)}]");
        Console.WriteLine($"  preMul=[{string.Join(", ", r.PreMultipler)}]");
        Console.WriteLine($"  userMul=[{string.Join(", ", r.UserMultiplier)}]");
        Console.WriteLine($"  raw={r.RawWidth}x{r.RawHeight} out={r.Width}x{r.Height}");
    }

    private static void DumpMode(string path, string outPath, int mode, float adjustMaxThr)
    {
        using var r = RawContext.OpenFile(path);
        r.Unpack();
        r.AdjustMaximumThreshold = adjustMaxThr;
        r.DcrawProcess(p =>
        {
            p.HalfSize = false;
            p.UseCameraWb = true;
            p.OutputBps = 16;
            p.OutputTiff = false;
            p.HighlightMode = mode;
            p.NoAutoBright = true;
            p.Gamma = new double[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 };
        });
        using var img = r.MakeDcrawMemoryImage();
        var raw16 = Raw16Image.FromInterleaved(img.AsSpan<ushort>().ToArray(), img.Width, img.Height);
        var disp = Adjust16.RenderNeutral(raw16).ToDisplay(dither: false);
        var enc = new JpegBitmapEncoder { QualityLevel = 90 };
        enc.Frames.Add(BitmapFrame.Create(disp));
        using (var fs = File.Create(outPath)) enc.Save(fs);
        Console.WriteLine($"dumped mode={mode} thr={adjustMaxThr} linear -> {outPath}");
    }

    private static void SonyFitProbe(string path, string outDir)
    {
        var raw = RawDecoder.Decode16(path, halfSize: true);
        double ev = RawDecoder.GetBaseEv(path);
        var curve = RawDecoder.GetCameraTone(path);
        Console.WriteLine($"== sonyfit: {Path.GetFileName(path)} baseEv={ev:0.00} curve={(curve is null ? "null" : $"{curve.KnotCount} knots")} ==");
        if (curve is not null)
        {
            var pairs = curve.KnotPairs();
            for (int i = 0; i < pairs.Length; i++)
                Console.WriteLine($"  knot {i,2}: {pairs[i][0]:0.00000} -> {pairs[i][1]:0.00000}");
            float[] lut = curve.SceneLut;
            Console.WriteLine($"  sceneLut: len={lut.Length} min={lut[0] * 1e9:0.0}e-9 grey0.18->{curve.Eval(0.18):0.0000} max={lut[lut.Length - 1]:0.0000}");
        }

        if (outDir.Length > 0 && curve is not null)
        {
            Directory.CreateDirectory(outDir);
            using var rThumb = Sdcb.LibRaw.RawContext.OpenFile(path);
            rThumb.Unpack(); rThumb.UnpackThumbnail(0);
            using (var t = rThumb.MakeDcrawMemoryThumbnail())
            {
                if (t.ImageType == Sdcb.LibRaw.ProcessedImageType.Jpeg)
                {
                    var jb = new byte[t.DataSize];
                    t.AsSpan<byte>().CopyTo(jb);
                    string p0 = Path.Combine(outDir, "camera_jpeg.jpg");
                    File.WriteAllBytes(p0, jb);
                    Console.WriteLine($"  camera jpeg {t.Width}x{t.Height} -> {p0}");
                }
            }
            var half = RawDecoder.Decode16(path, halfSize: true);
            var neutral = Adjust16.RenderNeutral(half, curve);
            var dispNeutral = neutral.ToDisplay(dither: false);
            string p1 = Path.Combine(outDir, "curve_neutral.jpg");
            var encJ = new JpegBitmapEncoder { QualityLevel = 93 };
            encJ.Frames.Add(BitmapFrame.Create(dispNeutral));
            using (var fs = File.Create(p1)) encJ.Save(fs);
            Console.WriteLine($"  dumped neutral(curve) -> {p1}");

            var render = LinearRender.ApplyGain(half, 0.4, 0.0);
            var adjusted = Adjust16.Apply(render, 0.0, 1.0, null, out _, cameraTone: curve);
            var dispAdj = adjusted.ToDisplay(dither: false);
            string p2 = Path.Combine(outDir, "curve_exp04.jpg");
            var encJ2 = new JpegBitmapEncoder { QualityLevel = 93 };
            encJ2.Frames.Add(BitmapFrame.Create(dispAdj));
            using (var fs = File.Create(p2)) encJ2.Save(fs);
            Console.WriteLine($"  dumped neutral+0.4EV -> {p2}");

            var adjDown = Adjust16.Apply(LinearRender.ApplyGain(half, -0.6, 0.0), 0.0, 1.0, null, out _, cameraTone: curve);
            var dispDown = adjDown.ToDisplay(dither: false);
            string p3 = Path.Combine(outDir, "curve_expm06.jpg");
            var encJ3 = new JpegBitmapEncoder { QualityLevel = 93 };
            encJ3.Frames.Add(BitmapFrame.Create(dispDown));
            using (var fs = File.Create(p3)) encJ3.Save(fs);
            Console.WriteLine($"  dumped neutral-0.6EV -> {p3}");
        }
    }

    private static void DumpPreview(string path, string outPath, double extraEv)
    {
        var raw = RawDecoder.Decode16(path, false);
        double ev = RawDecoder.GetBaseEv(path);
        var curve = RawDecoder.GetCameraTone(path);
        var render = LinearRender.ApplyGain(raw, (curve is null ? ev : 0.0) + extraEv, 0.0);
        var adjusted = Adjust16.Apply(render, 0.0, 1.0, null, out _, cameraTone: curve);
        var disp = adjusted.ToDisplay(dither: false);
        var enc = new JpegBitmapEncoder { QualityLevel = 90 };
        enc.Frames.Add(BitmapFrame.Create(disp));
        using (var fs = File.Create(outPath)) enc.Save(fs);
        Console.WriteLine($"dumped {Path.GetFileName(path)} baseEv={ev:0.00} extraEv={extraEv:0.0} curve={(curve is null ? "no" : $"yes {curve.KnotCount}k")} -> {outPath}");
    }

    private static void SdcbCorr(string path)
    {
        try
        {
            using var r = RawContext.OpenFile(path);
            r.Unpack();
            r.DcrawProcess(p => { p.UseCameraWb = true; p.OutputBps = 16; p.OutputTiff = false; p.HighlightMode = 2; p.NoAutoBright = true; });
            using var img = r.MakeDcrawMemoryImage();
            int w = img.Width, h = img.Height;
            var raw16 = Raw16Image.FromInterleaved(img.AsSpan<ushort>().ToArray(), w, h);
            Console.WriteLine($"Sdcb {w}x{h}");
            double sR = 0, sG = 0, sB = 0, sRR = 0, sGG = 0, sBB = 0, sRG = 0, sGB = 0; long n = 0;
            for (int i = 0; i < raw16.R.Length; i += 197)
            {
                double rr = raw16.R[i], g = raw16.G[i], b = raw16.B[i];
                sR += rr; sG += g; sB += b; sRR += rr * rr; sGG += g * g; sBB += b * b; sRG += rr * g; sGB += g * b; n++;
            }
            double n2 = n;
            double cRG = (sRG - sR * sG / n2) / Math.Sqrt(Math.Max(1.0, sRR - sR * sR / n2) * (sGG - sG * sG / n2));
            double cGB = (sGB - sG * sB / n2) / Math.Sqrt(Math.Max(1.0, sGG - sG * sG / n2) * (sBB - sB * sB / n2));
            Console.WriteLine($"corr RG={cRG:0.000} GB={cGB:0.000} garbage={(Math.Abs(cRG) < 0.3 || Math.Abs(cGB) < 0.3)}");
            double mr = 0, mg = 0, mb = 0; long m = 0;
            for (int i = 0; i < raw16.R.Length; i += 197) { mr += raw16.R[i]; mg += raw16.G[i]; mb += raw16.B[i]; m++; }
            Console.WriteLine($"meanR={mr / m:0} G={mg / m:0} B={mb / m:0}");
        }
        catch (Exception ex) { Console.WriteLine($"Sdcb EX [{ex.GetType().Name}] {ex.Message}"); }
    }

    private static void LinearProbe(string path)
    {
        var raw = RawDecoder.Decode16(path, false);
        double ev = RawDecoder.GetBaseEv(path);
        Console.WriteLine($"== linear probe: {Path.GetFileName(path)} baseEv={ev:0.00} ==");

        var def = LinearRender.ApplyGain(raw, ev, 0.0);
        int n = def.R.Length;
        long baseClip = 0;
        for (int i = 0; i < n; i++)
            if (def.R[i] >= 65535 || def.G[i] >= 65535 || def.B[i] >= 65535) baseClip++;
        Console.WriteLine($"  default: clipped(any)={baseClip} of {n} ({100.0 * baseClip / n:0.00}%)");

        foreach (double u in new[] { 0.0, -0.5, -1.0, -1.5, -2.0 })
        {
            var r = LinearRender.ApplyGain(raw, ev + u, 0.0);
            long clip = 0;
            double encSum = 0;
            for (int i = 0; i < n; i++)
            {
                encSum += r.R[i] + r.G[i] + r.B[i];
                if (r.R[i] >= 65535 || r.G[i] >= 65535 || r.B[i] >= 65535) clip++;
            }
            Console.WriteLine($"    userEv={u,4:0.0}  clipAny={clip,8}  mean/px={encSum / (3.0 * n):0.0}");
        }

        var low = LinearRender.ApplyGain(raw, ev - 2.0, 0.0);
        var histR = new long[65536];
        long cnt = 0;
        for (int i = 0; i < n; i++)
            if (def.R[i] >= 65535) { histR[low.R[i]]++; cnt++; }
        int distinct = 0;
        for (int v = 0; v < 65536; v++) if (histR[v] > 0) distinct++;
        Console.WriteLine($"  default-clipped R pixels n={cnt} -> after -2EV distinct={distinct} (gradient recovered)");
    }

    private static void DomainProbe(string path)
    {
        var raw = RawDecoder.Decode16(path, halfSize: true);
        var g = raw.G;
        long n = g.Length;
        var hist = new long[256];
        double s = 0;
        for (int i = 0; i < n; i++) { hist[g[i] >> 8]++; s += g[i]; }
        Console.WriteLine($"== domain probe: {Path.GetFileName(path)} meanG={s / n:0.0} ({s / n / 65535.0:0.000})");
        double acc = 0;
        double? p1 = null, p10 = null, p50 = null, p90 = null, p99 = null;
        for (int v = 0; v < 256; v++)
        {
            double t = (v + 0.5) / 256.0;
            acc += hist[v];
            p1 ??= acc >= n * 0.01 ? t : null;
            p10 ??= acc >= n * 0.10 ? t : null;
            p50 ??= acc >= n * 0.50 ? t : null;
            p90 ??= acc >= n * 0.90 ? t : null;
            p99 ??= acc >= n * 0.99 ? t : null;
        }
        Console.WriteLine($"   p1={p1:0.000} p10={p10:0.000} p50={p50:0.000} p90={p90:0.000} p99={p99:0.000}");
        long clip = 0;
        for (int i = 0; i < n; i++) if (g[i] >= 65000) clip++;
        Console.WriteLine($"   clippedG={clip} ({100.0 * clip / n:0.00}%)");
    }

    private static void NoiseReductionRawProbe(string dir, string outDir, double pushEv)
    {
        Directory.CreateDirectory(outDir);
        foreach (var path in Directory.GetFiles(dir).Where(RawDecoder.IsRaw).OrderBy(p => p))
        {
            var base16 = RawDecoder.Decode16(path, halfSize: false);
            double baseEv = RawDecoder.GetBaseEv(path);
            var curve = RawDecoder.GetCameraTone(path);
            var rendered = LinearRender.ApplyGain(base16, baseEv + pushEv, 0.0);
            string name = Path.GetFileNameWithoutExtension(path);
            Console.WriteLine($"== {Path.GetFileName(path)} {base16.W}x{base16.H} push={pushEv:+0.#;-0.#;0} EV");
            // Measured luma noise per wavelet scale and brightness band (sqrt domain, x1000), before
            // and after NR 100 (the "after" pass uses a negligible amount just to measure).
            var den = Copy16(rendered);
            var before = NoiseReduction.Apply16(den.R, den.G, den.B, den.W, den.H, 1.0, 1.0, new System.Threading.Tasks.ParallelOptions())!;
            var after = NoiseReduction.Apply16(den.R, den.G, den.B, den.W, den.H, 0.001, 0.0, new System.Threading.Tasks.ParallelOptions())!;
            Console.WriteLine("   band         " + string.Join(" ", Enumerable.Range(0, NoiseReduction.Bins).Select(b => $"{b,5}")));
            for (int sc = 0; sc < before.Length; sc++)
            {
                Console.WriteLine($"   s{sc} before   " + string.Join(" ", before[sc].Select(v => $"{v * 1000,5:0.00}")));
                Console.WriteLine($"   s{sc} after    " + string.Join(" ", after[sc].Select(v => $"{v * 1000,5:0.00}")));
            }
            // 100% crop around the darkest-but-not-black 600x400 tile (where noise shows most).
            int cw = 600, ch = 400, bx = 0, by = 0;
            double best = double.MaxValue;
            for (int ty = 0; ty + ch <= rendered.H; ty += ch / 2)
                for (int tx = 0; tx + cw <= rendered.W; tx += cw / 2)
                {
                    double m = 0;
                    for (int y = ty; y < ty + ch; y += 8)
                        for (int x = tx; x < tx + cw; x += 8) m += rendered.G[y * rendered.W + x];
                    m /= (ch / 8) * (cw / 8);
                    double score = Math.Abs(Math.Log((m + 1) / (0.015 * 65535)));
                    if (score < best) { best = score; bx = tx; by = ty; }
                }
            // Second crop: the most textured mid-tone tile (relative gradient), to see detail loss.
            int tbx = 0, tby = 0;
            double bestTex = -1;
            for (int ty = 0; ty + ch <= rendered.H; ty += ch / 2)
                for (int tx = 0; tx + cw <= rendered.W; tx += cw / 2)
                {
                    double m = 0, g = 0;
                    for (int y = ty + 1; y < ty + ch; y += 4)
                        for (int x = tx + 1; x < tx + cw; x += 4)
                        {
                            int i = y * rendered.W + x;
                            m += rendered.G[i];
                            g += Math.Abs(rendered.G[i] - rendered.G[i - 1]) + Math.Abs(rendered.G[i] - rendered.G[i - rendered.W]);
                        }
                    double mean = m / ((ch / 4) * (cw / 4)) / 65535.0;
                    if (mean < 0.05 || mean > 0.5) continue;
                    double tex = g / Math.Max(m, 1);
                    if (tex > bestTex) { bestTex = tex; tbx = tx; tby = ty; }
                }
            foreach (var amount in new[] { 0.0, 0.5, 1.0 })
            {
                var extra = new PhotoAdjustments { Denoise = amount, ColorNoise = amount };
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var cpu = Adjust16.Apply(rendered, 0.0, 1.0, null, out _, extra: extra, cameraTone: curve);
                long tCpu = sw.ElapsedMilliseconds;
                string gpuInfo = "";
                if (amount > 0)
                {
                    sw.Restart();
                    var gpu = Adjust16.TryApplyGpu(rendered, 0.0, 1.0, null, out _, extra: extra, cameraTone: curve);
                    long tGpu = sw.ElapsedMilliseconds;
                    if (gpu is not null)
                    {
                        double s = 0;
                        int max = 0;
                        long n = 0;
                        for (int i = 0; i < cpu.G.Length; i += 11) { int d = Math.Abs(cpu.G[i] - gpu.G[i]); s += d; n++; if (d > max) max = d; }
                        gpuInfo = $" gpu={tGpu} ms gpu-cpu mean={s / n:0.##} max={max}";
                    }
                }
                Console.WriteLine($"   NR {amount * 100,3:0}: cpu={tCpu} ms{gpuInfo}");
                SaveCrop(cpu, bx, by, $"{name}_nr{amount * 100:0}.png");
                SaveCrop(cpu, tbx, tby, $"{name}_tex_nr{amount * 100:0}.png");
            }

            void SaveCrop(Raw16Image img, int x0, int y0, string file)
            {
                var crop = new Raw16Image(cw, ch);
                for (int y = 0; y < ch; y++)
                {
                    Array.Copy(img.R, (y0 + y) * img.W + x0, crop.R, y * cw, cw);
                    Array.Copy(img.G, (y0 + y) * img.W + x0, crop.G, y * cw, cw);
                    Array.Copy(img.B, (y0 + y) * img.W + x0, crop.B, y * cw, cw);
                }
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(crop.ToDisplay(false)));
                using var fs = File.Create(Path.Combine(outDir, file));
                enc.Save(fs);
            }
        }

        static Raw16Image Copy16(Raw16Image img)
        {
            var c = new Raw16Image(img.W, img.H);
            Array.Copy(img.R, c.R, c.R.Length);
            Array.Copy(img.G, c.G, c.G.Length);
            Array.Copy(img.B, c.B, c.B.Length);
            return c;
        }
    }

    private static void ShadowsHighlightsRawProbe(string dir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var cases = new (string Name, double Hl, double Sh)[] { ("hl-100", -1.0, 0.0), ("hl+100", 1.0, 0.0), ("sh+100", 0.0, 1.0), ("sh-100", 0.0, -1.0), ("hl-100_sh+100", -1.0, 1.0) };
        foreach (var path in Directory.GetFiles(dir).Where(RawDecoder.IsRaw).OrderBy(p => p))
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var base16 = RawDecoder.Decode16(path, halfSize: false);
            double baseEv = RawDecoder.GetBaseEv(path);
            var curve = RawDecoder.GetCameraTone(path);
            var rendered = LinearRender.ApplyGain(base16, baseEv, 0.0);
            Console.WriteLine($"== {Path.GetFileName(path)} {base16.W}x{base16.H} baseEv={baseEv:0.##} curve={(curve is null ? "none" : "yes")} decode={sw.ElapsedMilliseconds} ms");
            var neutral = Adjust16.Apply(rendered, 0.0, 1.0, null, out _, cameraTone: curve);
            Stats(neutral, neutral, out double clip0, out _, out _);
            Console.WriteLine($"   neutral: clipped={clip0:0.###}%");
            Save(neutral, "neutral");
            foreach (var c in cases)
            {
                var extra = new PhotoAdjustments { Highlights = c.Hl };
                sw.Restart();
                var cpu = Adjust16.Apply(rendered, c.Sh, 1.0, null, out _, extra: extra, cameraTone: curve);
                long tCpu = sw.ElapsedMilliseconds;
                sw.Restart();
                var gpu = Adjust16.TryApplyGpu(rendered, c.Sh, 1.0, null, out _, extra: extra, cameraTone: curve);
                long tGpu = sw.ElapsedMilliseconds;
                int maxD = 0; double sumD = 0; long nD = 0;
                if (gpu is not null)
                    for (int i = 0; i < cpu.G.Length; i += 11) { int d = Math.Abs(cpu.G[i] - gpu.G[i]); sumD += d; nD++; if (d > maxD) maxD = d; }
                Stats(cpu, neutral, out double clip, out double hiTex, out double loTex);
                Console.WriteLine($"   {c.Name,-14} clipped={clip:0.###}%  texture bright={hiTex:0.##}x dark={loTex:0.##}x  cpu={tCpu} ms gpu={(gpu is null ? "n/a" : tGpu + " ms")}  gpu-cpu mean={(nD > 0 ? sumD / nD : double.NaN):0.##} max={maxD}");
                if (c.Name == "hl-100_sh+100" || c.Name == "hl+100") Save(cpu, c.Name);
            }

            void Save(Raw16Image img, string tag)
            {
                var bmp = img.ToDisplay(false);
                double k = 1600.0 / Math.Max(bmp.PixelWidth, bmp.PixelHeight);
                var small = new TransformedBitmap(bmp, new ScaleTransform(k, k));
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(small));
                using var fs = File.Create(Path.Combine(outDir, $"{Path.GetFileNameWithoutExtension(path)}_{tag}.png"));
                enc.Save(fs);
            }
        }

        // clip: % pixels with any channel at white; texture: relative local gradient vs neutral in
        // neutral-bright (lum > 0.7) and neutral-dark (lum < 0.15) areas (1.0 = unchanged detail).
        static void Stats(Raw16Image img, Raw16Image refImg, out double clipPct, out double hiTex, out double loTex)
        {
            long clipped = 0, n = 0;
            double hiA = 0, hiB = 0, loA = 0, loB = 0;
            int w = img.W;
            for (int y = 1; y < img.H; y += 3)
                for (int x = 1; x < w; x += 3)
                {
                    int i = y * w + x;
                    n++;
                    if (img.R[i] >= 65280 || img.G[i] >= 65280 || img.B[i] >= 65280) clipped++;
                    double l0 = refImg.G[i] / 65535.0;
                    double g0 = (Math.Abs(refImg.G[i] - refImg.G[i - 1]) + Math.Abs(refImg.G[i] - refImg.G[i - w])) / (refImg.G[i] + 1.0);
                    double g1 = (Math.Abs(img.G[i] - img.G[i - 1]) + Math.Abs(img.G[i] - img.G[i - w])) / (img.G[i] + 1.0);
                    if (l0 > 0.7 && l0 < 0.99) { hiA += g0; hiB += g1; }
                    else if (l0 < 0.15 && l0 > 0.01) { loA += g0; loB += g1; }
                }
            clipPct = 100.0 * clipped / Math.Max(n, 1);
            hiTex = hiA > 0 ? hiB / hiA : double.NaN;
            loTex = loA > 0 ? loB / loA : double.NaN;
        }
    }

    private static void ShadowsHighlightsProbe(string path, string dest, double highlights, double shadows)
    {
        var src = new BitmapImage();
        src.BeginInit();
        src.UriSource = new Uri(Path.GetFullPath(path));
        src.CacheOption = BitmapCacheOption.OnLoad;
        src.DecodePixelWidth = 1600;
        src.EndInit();
        src.Freeze();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var outBmp = AdjustmentsProcessor.Apply(src, shadows / 100.0, 1.0, null, out _, extra: new PhotoAdjustments { Highlights = highlights / 100.0 });
        Console.WriteLine($"sh probe: {src.PixelWidth}x{src.PixelHeight} hl={highlights} sh={shadows} {sw.ElapsedMilliseconds} ms -> {dest}");
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(outBmp!));
        using var fs = File.Create(dest);
        enc.Save(fs);
    }

    private static void HighlightProbe(string path)
    {
        Console.WriteLine($"== highlight probe: {Path.GetFileName(path)} ==");

        ushort[] Decode(int mode, bool noAutoBright)
        {
            using var r = RawContext.OpenFile(path);
            r.Unpack();
            r.DcrawProcess(p =>
            {
                p.HalfSize = false;
                p.UseCameraWb = true;
                p.OutputBps = 16;
                p.OutputTiff = false;
                p.HighlightMode = mode;
                p.NoAutoBright = noAutoBright;
            });
            using var img = r.MakeDcrawMemoryImage();
            return img.AsSpan<ushort>().ToArray();
        }

        var b = Decode(0, true);
        int n = b.Length / 3;
        long baseClipR = 0, baseClipG = 0, baseClipB = 0;
        for (int i = 0; i < n; i++)
        {
            if (b[i * 3] >= 65535) baseClipR++;
            if (b[i * 3 + 1] >= 65535) baseClipG++;
            if (b[i * 3 + 2] >= 65535) baseClipB++;
        }
        Console.WriteLine($"  base hl=0 noAutoBright: clipped R={baseClipR} G={baseClipG} B={baseClipB} of {n}");

        double EncMean(ushort[] a) { double s = 0; foreach (var v in a) s += v; return s / a.Length; }
        double LinMean(ushort[] a) { double s = 0; foreach (var v in a) { double cc = v / 65535.0; s += cc <= 0.04045 ? cc / 12.92 : Math.Pow((cc + 0.055) / 1.055, 2.4); } return s / a.Length; }
        Console.WriteLine("  --- default brightness (encMean / linMean / linear pct) ---");
        foreach (var cfg in new[] { (0, false, "hl0 autoBright (current)"), (5, false, "hl5 autoBright"), (5, true, "hl5 noAuto"), (0, true, "hl0 noAuto") })
        {
            var d = Decode(cfg.Item1, cfg.Item2);
            var lin = new double[d.Length / 3];
            for (int i = 0; i < lin.Length; i++)
            {
                double r = d[i * 3] / 65535.0, g = d[i * 3 + 1] / 65535.0, bl = d[i * 3 + 2] / 65535.0;
                double lr = r <= 0.04045 ? r / 12.92 : Math.Pow((r + 0.055) / 1.055, 2.4);
                double lg = g <= 0.04045 ? g / 12.92 : Math.Pow((g + 0.055) / 1.055, 2.4);
                double lb = bl <= 0.04045 ? bl / 12.92 : Math.Pow((bl + 0.055) / 1.055, 2.4);
                lin[i] = 0.2126 * lr + 0.7152 * lg + 0.0722 * lb;
            }
            Array.Sort(lin);
            double P(double p) => lin[Math.Min(lin.Length - 1, (int)(lin.Length * p))];
            Console.WriteLine($"    {cfg.Item3,-25} encMean={EncMean(d):0.0} linMean={LinMean(d):0.00000} p10={P(0.10):0.0000} p50={P(0.50):0.0000} p90={P(0.90):0.0000} p99={P(0.99):0.0000} p99.99={P(0.9999):0.0000}");
        }

        foreach (int mode in new[] { 1, 2, 3, 5, 6 })
        {
            var m = Decode(mode, true);
            for (int c = 0; c < 3; c++)
            {
                var baseClip = c == 0 ? baseClipR : c == 1 ? baseClipG : baseClipB;
                if (baseClip == 0) continue;
                var hist = new long[65536];
                long sumMode = 0, cnt = 0, sumBase = 0;
                int min = 65535, max = 0;
                for (int i = 0; i < n; i++)
                {
                    int bi = b[i * 3 + c];
                    if (bi < 65535) continue;
                    int mi = m[i * 3 + c];
                    hist[mi]++;
                    sumMode += mi; cnt++;
                    sumBase += bi;
                    if (mi < min) min = mi;
                    if (mi > max) max = mi;
                }
                int distinct = 0;
                for (int v = 0; v < 65536; v++) if (hist[v] > 0) distinct++;
                double meanMode = cnt > 0 ? (double)sumMode / cnt : 0;
                Console.WriteLine($"  hl={mode} ch={c}: base-clipped n={cnt} -> distinct={distinct} min={min} max={max} mean={meanMode:0.0} (base mean {((double)sumBase / Math.Max(1, cnt)):0.0})");
            }
            long sum0 = 0, sum1 = 0;
            for (int i = 0; i < b.Length; i++) { sum0 += b[i]; sum1 += m[i]; }
            Console.WriteLine($"  hl={mode} overall mean ratio = {(double)sum1 / sum0:0.0000}");
        }

        Console.WriteLine("  --- recovery + brightness compensation (mode 5) ---");
        foreach (double br in new[] { 1.0, 1.2, 1.4, 1.5048, 1.6 })
        {
            using var r = RawContext.OpenFile(path);
            r.Unpack();
            r.DcrawProcess(p =>
            {
                p.HalfSize = false;
                p.UseCameraWb = true;
                p.OutputBps = 16;
                p.OutputTiff = false;
                p.HighlightMode = 5;
                p.NoAutoBright = true;
                p.Brightness = (float)br;
            });
            using var img = r.MakeDcrawMemoryImage();
            var m = img.AsSpan<ushort>().ToArray();
            long sum0 = 0, sum1 = 0, clipR = 0, clipG = 0, clipB = 0;
            for (int i = 0; i < b.Length; i++) { sum0 += b[i]; sum1 += m[i]; }
            for (int i = 0; i < n; i++)
            {
                if (m[i * 3] >= 65535) clipR++;
                if (m[i * 3 + 1] >= 65535) clipG++;
                if (m[i * 3 + 2] >= 65535) clipB++;
            }
            var histR = new long[65536];
            long cnt = 0;
            for (int i = 0; i < n; i++) if (b[i * 3] >= 65535) { histR[m[i * 3]]++; cnt++; }
            int distinct = 0;
            for (int v = 0; v < 65536; v++) if (histR[v] > 0) distinct++;
            Console.WriteLine($"  bright={br:0.0000}: ratio={((double)sum1 / sum0):0.0000} clipR={clipR} clipG={clipG} clipB={clipB} baseClipR-recovered distinct={distinct}/{cnt}");
        }
    }

    private static void DiagStretch(string[] paths)
    {
        foreach (var path in paths)
        {
            var info = ImageLoader.GetInfo(path);
            var img = ImageLoader.LoadScaled(path, info, 4096, 4096);
            int w = img.PixelWidth, h = img.PixelHeight;
            int stride = w * 4;
            var buf = new byte[(long)stride * h];
            img.CopyPixels(buf, stride, 0);

            long n = (long)w * h;
            Console.WriteLine($"{Path.GetFileName(path)}  {w}x{h}  n={n}");
            string[] names = { "B", "G", "R" };
            for (int c = 0; c < 3; c++)
            {
                var hist = new long[256];
                for (long i = c; i < buf.Length; i += 4) hist[buf[i]]++;
                long cum = 0; int minV = -1, maxV = -1;
                for (int v = 0; v < 256; v++) if (hist[v] > 0) { if (minV < 0) minV = v; maxV = v; }
                var sb = new System.Text.StringBuilder();
                foreach (double p in new[] { 0.001, 0.005, 0.01, 0.02 })
                {
                    long t = (long)(n * p); if (t < 1) t = 1;
                    long lo = t, hi = n - t; cum = 0; int loV = 0, hiV = 255;
                    for (int v = 0; v < 256; v++) { cum += hist[v]; if (cum >= lo) { loV = v; break; } }
                    cum = 0;
                    for (int v = 0; v < 256; v++) { cum += hist[v]; if (cum > hi) { hiV = v - 1; break; } }
                    sb.Append($"  p{p * 100:0.##}%=[{loV},{hiV}]");
                }
                Console.WriteLine($"  {names[c]} min={minV} max={maxV}{sb}");
            }
            var st = AdjustmentsProcessor.ComputeAutoStretch(img);
            Console.WriteLine(st is null
                ? "  ComputeAutoStretch: NULL (no stretch)"
                : $"  ComputeAutoStretch (lum): [{st[0]},{st[1]}]");

            var proc = AdjustmentsProcessor.Apply(img, 0.5, 1.0, out var histOut);
            if (proc is not null)
            {
                int pw = proc.PixelWidth;
                int ps = pw * 4;
                var pbuf = new byte[(long)ps * proc.PixelHeight];
                proc.CopyPixels(pbuf, ps, 0);
                var hOut = new int[3][];
                for (int c = 0; c < 3; c++) hOut[c] = c == 0 ? histOut!.B : c == 1 ? histOut!.G : histOut!.R;
                Console.Write("  shadows 50% output p0.5%:");
                for (int c = 2; c >= 0; c--)
                {
                    var hd = hOut[c];
                    long cum = 0; int loV = 0, hiV = 255;
                    long t = (long)((long)pw * proc.PixelHeight * 0.005); if (t < 1) t = 1;
                    for (int v = 0; v < 256; v++) { cum += hd[v]; if (cum >= t) { loV = v; break; } }
                    cum = 0;
                    for (int v = 0; v < 256; v++) { cum += hd[v]; if (cum > (long)pw * proc.PixelHeight - t) { hiV = v - 1; break; } }
                    Console.Write($" {names[c]}=[{loV},{hiV}]");
                }
                Console.WriteLine();
            }
        }
    }

    private static (byte b, byte g, byte r) ReadRow(WriteableBitmap bmp, int row, int col = 0)
    {
        var buf = new byte[4];
        bmp.CopyPixels(new Int32Rect(col, row, 1, 1), buf, 4, 0);
        return (buf[0], buf[1], buf[2]);
    }

    private static string Fmt(byte[]? st) =>
        st is null ? "null" : string.Join(",", st);

    private static void TestExifRotation()
    {
        string dir = Path.Combine(Path.GetTempPath(), "opencode");
        Directory.CreateDirectory(dir);
        string baseJpg = Path.Combine(dir, "exif_base.jpg");
        if (!File.Exists(baseJpg))
        {
            var bmp = MakeGraySource(403, 302);
            var enc = new JpegBitmapEncoder { QualityLevel = 90 };
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(baseJpg);
            enc.Save(fs);
        }
        string jpg = Path.Combine(dir, "exif_rot6.jpg");
        MakeExifJpegBySplice(baseJpg, jpg, 6);

        var info = ImageLoader.GetInfo(jpg);
        Check(info.Orientation == 6 && info.RotatedQuarter, $"exif orientation parsed (orient={info.Orientation})");
        Check(info.Width < info.Height, $"exif display portrait ({info.Width}x{info.Height})");

        try
        {
            var img = ImageLoader.LoadScaled(jpg, info, 300, 400);
            Check(img is not null && img.PixelHeight > img.PixelWidth,
                  $"exif decode+rotate portrait ({img?.PixelWidth}x{img?.PixelHeight})");
            Check(Math.Abs(img!.DpiX - 96) < 0.01, $"exif result dpi 96 ({img.DpiX:0.#})");
            img.CopyPixels(new Int32Rect(0, 0, 1, 1), new byte[4], 4, 0);
            Check(true, "exif result fully materialized (CopyPixels)");
        }
        catch (Exception ex)
        {
            Check(false, $"exif load threw: [{ex.GetType().Name}] {ex.Message}");
        }
    }

    private static BitmapSource MakeGraySource(int w, int h)
    {
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int i = 0; i < buf.Length; i += 4)
        {
            buf[i] = 128;
            buf[i + 1] = 128;
            buf[i + 2] = 128;
            buf[i + 3] = 255;
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static void TestCrossImageSwitch()
    {
        var vp = new Size(800, 533);
        var land = MakeGraySource(380, 285);
        var landNative = new Size(4000, 3000);
        var port = MakeGraySource(285, 380);
        var portNative = new Size(3000, 4000);
        var portHi = MakeGraySource(570, 760);

        var v = MakeViewer(vp, land, landNative);
        v.SetZoom(2.0);
        double zoomA = v.Zoom;
        double wA = v.TestDisplayedWidth, hA = v.TestDisplayedHeight;

        v.SetSource(port, portNative);
        double wB = v.TestDisplayedWidth, hB = v.TestDisplayedHeight;
        Check(Math.Abs(wB / hB - 0.75) < 0.01,
              $"portrait aspect correct after zoomed switch (w/h={wB / hB:0.####})");
        Check(Math.Abs(v.Zoom - zoomA) < 0.005, $"zoom preserved across switch ({zoomA:0.####} -> {v.Zoom:0.####})");

        v.SetSource(portHi, portNative);
        double wC = v.TestDisplayedWidth, hC = v.TestDisplayedHeight;
        Check(Math.Abs(wC - wB) < 0.5 && Math.Abs(hC - hB) < 0.5,
              $"higher-res redecode keeps displayed size ({wB:0.#}x{hB:0.#} -> {wC:0.#}x{hC:0.#})");
        Check(Math.Abs(wC / hC - 0.75) < 0.01, $"redecode aspect kept (w/h={wC / hC:0.####})");

        v.SetSource(land, landNative);
        double wD = v.TestDisplayedWidth, hD = v.TestDisplayedHeight;
        Check(Math.Abs(wD / hD - wA / hA) < 0.01 && Math.Abs(wD - wA) < 0.5 && Math.Abs(hD - hA) < 0.5,
              $"switch back restores landscape aspect (was {wA:0.#}x{hA:0.#}, now {wD:0.#}x{hD:0.#})");
    }

    private static BitmapSource MakeRampSource()
    {
        const int w = 100, h = 100;
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            byte v = y switch
            {
                0 => (byte)64,
                1 => (byte)128,
                2 => (byte)191,
                _ => (byte)Math.Min(190, 65 + (y - 3) * 126 / 97)
            };
            for (int x = 0; x < w; x++)
            {
                buf[y * stride + x * 4 + 0] = v;
                buf[y * stride + x * 4 + 1] = v;
                buf[y * stride + x * 4 + 2] = v;
                buf[y * stride + x * 4 + 3] = 255;
            }
        }
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static int ArgMax(int[] arr)
    {
        int idx = 0;
        int best = -1;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] > best)
            {
                best = arr[i];
                idx = i;
            }
        }
        return idx;
    }

    private static BitmapSource MakeFlat(int w, int br, int bg, int bb, int mr, int mg, int mb, int dr, int dg, int db)
    {
        var pixels = new (int r, int g, int b)[] { (br, bg, bb), (mr, mg, mb), (dr, dg, db) };
        int stride = w * 4;
        var buf = new byte[stride * 3];
        for (int row = 0; row < 3; row++)
        {
            for (int x = 0; x < w; x++)
            {
                buf[row * stride + x * 4 + 0] = (byte)pixels[row].b;
                buf[row * stride + x * 4 + 1] = (byte)pixels[row].g;
                buf[row * stride + x * 4 + 2] = (byte)pixels[row].r;
                buf[row * stride + x * 4 + 3] = 255;
            }
        }
        var src = BitmapSource.Create(w, 3, 96, 96, PixelFormats.Bgra32, null, buf, stride);
        src.Freeze();
        return src;
    }

    private static ((byte b, byte g, byte r) dark, (byte b, byte g, byte r) mid, (byte b, byte g, byte r) bright)
        ReadPixels(WriteableBitmap bmp)
    {
        int w = bmp.PixelWidth;
        var buf = new byte[w * 3 * 4];
        bmp.CopyPixels(buf, w * 4, 0);
        (byte, byte, byte) px(int row)
        {
            int o = row * w * 4;
            return (buf[o], buf[o + 1], buf[o + 2]);
        }
        return (px(2), px(1), px(0));
    }
}


