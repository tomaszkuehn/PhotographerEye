using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImgViewer;
using ImgViewer.Imaging;
using ImgViewer.Plugins;
using ImgViewer.Services;

internal static partial class Program
{
    /// <summary>
    /// Tools together with masks: several tools in one mask, following the picked mask, values left in masks, text
    /// parameters, inverted links, the Output stage, and Shadows of a mask's own.
    /// </summary>
    private static void TestMaskTools()
    {
        const int W = 200, H = 100;
        const double Tol = 0.01;

        static FilterDescriptor AddTo(string id, int ch, FilterStage stage = FilterStage.Display) => new()
        {
            Id = id, Stage = stage,
            Params = new[] { new ParamDef { Id = "a", Kind = ParamKind.Slider, Min = 0, Max = 100, Default = 0 } },
            IsIdentity = p => p.Get("a") == 0,
            Render = (img, p, c) =>
            {
                var pl = ch == 0 ? img.R : img.G;
                for (int i = 0; i < pl.Length; i++) pl[i] += (float)(p.Get("a") / 200);
            }
        };
        static PluginRegistry Reg(string id, params FilterDescriptor[] fs)
        {
            var lp = new LoadedPlugin { Id = id, Name = id, Api = 2, Enabled = true, Entry = new PluginFileEntry(id + ".dll", id + ".dll", "loaded") };
            foreach (var d in fs)
                lp.Filters.Add(new Registered<FilterDescriptor> { PluginId = id, PluginName = id, FullId = id + ":" + d.Id, LocalId = d.Id, D = d, Owner = lp, Index = lp.Filters.Count });
            return new PluginRegistry(new[] { lp });
        }
        static MaskSpec Disk(double x) => new() { Kind = MaskRender.Radial, P = new[] { x, 0.5, 0.1, 0.2, 0.0 } };
        static MaskSpec Link(string key, bool invert = false) => new() { Kind = MaskRender.Link, Ref = key, Invert = invert };
        static Raw16Image Grey(int w)
        {
            var r = new Raw16Image(w, H);
            Array.Fill(r.R, (ushort)16384); Array.Fill(r.G, (ushort)16384); Array.Fill(r.B, (ushort)16384);
            return r;
        }
        Raw16Image Run(PluginRegistry rg, PluginEditState s, FilterStage stage = FilterStage.Display, GeoState? geo = null, int w = W)
        {
            var job = new PluginRenderJob { Registry = rg, State = s, Meta = new ImageMeta { Width = W, Height = H } };
            if (geo is { } g) job.OutputGeo = (g, W, H);
            return PluginPipeline.ApplyRaw16(Grey(w), stage, job, W, H);
        }
        // change of one channel at a place (0 = untouched)
        static double At(Raw16Image o, double x, int ch = 0)
        {
            if (o is null) return 0;
            int i = o.H / 2 * o.W + (int)(x * o.W);
            return ((ch == 0 ? o.R[i] : ch == 1 ? o.G[i] : o.B[i]) - 16384) / 65535.0;
        }
        static bool Eq(double a, double b) => Math.Abs(a - b) < Tol;

        var reg = Reg("t", AddTo("r", 0), AddTo("g", 1));
        var fr = reg.FindFilter("t:r");
        var fg = reg.FindFilter("t:g");
        var a = fr.D.Params[0];
        PluginEditState State(params (string, MaskSpec)[] extra)
        {
            var s = new PluginEditState();
            s.Masks["mask:1"] = Disk(0.25);
            s.Masks["mask:2"] = Disk(0.75);
            foreach (var (k, m) in extra) s.Masks[k] = m;
            return s;
        }
        void Pick(PluginEditState s, string key) { foreach (var f in reg.Filters) s.MoveToolMaskTo(f, key); }
        Dictionary<string, double> OwnR(double v) => new() { ["t:r/a"] = v };

        // 1. two tools in one mask, another mask picked
        {
            var s = State(("t:r", Link("mask:1")), ("t:g", Link("mask:1")));
            s.SetValue(fr, a, 50); s.SetValue(fg, a, 40);
            Pick(s, "mask:2");
            var o = Run(reg, s);
            Check(Eq(At(o, .25), .25) && Eq(At(o, .25, 1), .2) && At(o, .75) == 0 && At(o, .75, 1) == 0, "mask tools: both tools stay in the mask that was left");
            Pick(s, "mask:1");
            o = Run(reg, s);
            Check(s.GetValue(fr, a) == 50 && s.GetValue(fg, a) == 40 && Eq(At(o, .25), .25) && Eq(At(o, .25, 1), .2), "mask tools: both come back with their values");
        }
        // 2. the picked mask holds values of another tool only
        {
            var s = State(("t:g", Link("mask:1")));
            s.Masks["mask:2"] = s.Masks["mask:2"] with { Plugin = OwnR(10) };
            s.SetValue(fg, a, 50);
            s.MoveToolMaskTo(fg, "mask:2");
            var o = Run(reg, s);
            Check(s.GetValue(fg, a) == 0 && At(o, .75, 1) == 0 && Eq(At(o, .75), .05) && Eq(At(o, .25, 1), .25), "mask tools: another tool's values in the mask do not count as this tool's");
        }
        // 3. text parameters belong to the mask
        {
            var core = PluginRegistry.Empty.FindFilter("core:lut") is not null ? PluginRegistry.Empty : new PluginRegistry(Array.Empty<LoadedPlugin>());
            var lut = core.FindFilter("core:lut");
            var file = lut.D.Params.First(p => p.IsText);
            var s = State(("core:lut", Link("mask:1")));
            s.SetText(lut, file, "builtin:warm");
            double m1 = At(Run(core, s), .25), b1 = At(Run(core, s), .25, 2);
            s.MoveToolMaskTo(lut, "mask:2");
            var o = Run(core, s);
            Check((Math.Abs(m1) > 0.003 || Math.Abs(b1) > 0.003) && Eq(At(o, .25), m1) && Eq(At(o, .25, 2), b1) && At(o, .75) == 0 && At(o, .75, 2) == 0,
                "mask tools: the LUT stays in the first mask, the second starts without one");
            s.SetText(lut, file, "builtin:cool");
            var o2 = Run(core, s);
            Check(Eq(At(o2, .25), m1) && Eq(At(o2, .25, 2), b1) && (At(o2, .75) != 0 || At(o2, .75, 2) != 0), "mask tools: each mask has its own LUT");
            var back = new PluginEditState();
            var sv = s.Save();
            var eye = new EyeState { PluginValues = sv.Values, PluginActive = sv.Active, PluginText = sv.Text, PluginOrder = sv.Order, PluginMasks = sv.Masks };
            back.Load(System.Text.Json.JsonSerializer.Deserialize<EyeState>(System.Text.Json.JsonSerializer.Serialize(eye)), core);
            Check(back.ContentEquals(s), "mask tools: own text values survive .eye");
        }
        // 4 / 5. a set left in the mask the tool is linked to never shadows the sliders
        {
            var s = State(("t:r", Link("mask:1")));
            s.Masks["mask:1"] = s.Masks["mask:1"] with { Plugin = OwnR(10) };
            s.SetValue(fr, a, 100);
            Check(Eq(At(Run(reg, s), .25), .5), "mask tools: the slider works in the linked mask despite old values in it");
            s = State();
            s.Masks["mask:1"] = s.Masks["mask:1"] with { Plugin = OwnR(10) };
            s.SetValue(fr, a, 100);
            Check(s.LinkToolTo(fr, "mask:1") && !s.HasOwn("t:r", "mask:1") && s.GetValue(fr, a) == 100, "mask tools: linking a tool that is on replaces the old values");
            s = State();
            s.Masks["mask:1"] = s.Masks["mask:1"] with { Plugin = OwnR(10) };
            Check(s.LinkToolTo(fr, "mask:1") && !s.HasOwn("t:r", "mask:1") && s.GetValue(fr, a) == 10, "mask tools: linking a tool that is off takes the old values over");
            Check(!s.LinkToolTo(fr, "mask:9") && s.Masks["t:r"].Ref == "mask:1", "mask tools: no link to a missing mask");
        }
        // 6. reset clears the tool in every mask, other tools stay
        {
            var s = State(("t:r", Link("mask:1")), ("t:g", Link("mask:1")));
            s.SetValue(fr, a, 50); s.SetValue(fg, a, 50);
            Pick(s, "mask:2");
            s.ResetFilter(fr, true);
            var o = Run(reg, s);
            Check(At(o, .25) == 0 && !s.IsFilterOn(fr) && Eq(At(o, .25, 1), .25), "mask tools: reset clears the tool in every mask, not the other tool");
        }
        // 7. inverted link
        {
            var s = State(("t:r", Link("mask:1", true)));
            s.SetValue(fr, a, 50);
            var o = Run(reg, s);
            Check(At(o, .25) == 0 && Eq(At(o, .5), .25), "mask tools: inverted link acts outside");
            Pick(s, "mask:2");
            o = Run(reg, s);
            Check(At(o, .25) == 0 && Eq(At(o, .5), .25), "mask tools: the inverted side stays after another mask is picked");
            Pick(s, "mask:1");
            Check(s.Masks["t:r"].Invert && s.GetValue(fr, a) == 50, "mask tools: the inversion comes back with the mask");
        }
        // 8. Output stage: the own set follows crop like the tool's mask does
        {
            var oreg = Reg("o", AddTo("r", 0, FilterStage.Output));
            var f = oreg.FindFilter("o:r");
            var s = State();
            s.Masks["mask:1"] = s.Masks["mask:1"] with { Plugin = new() { ["o:r/a"] = 50 } };
            var o = Run(oreg, s, FilterStage.Output, GeoState.Default with { CropX = 0, CropY = 0, CropW = .5, CropH = 1 }, 100);
            Check(Eq(At(o, .5), .25) && At(o, .2) == 0, "mask tools: own values of an Output tool sit on the cropped mask");
        }
        // 9. a copy of a mask has its shape only
        {
            var s = State(("t:g", Link("mask:1")));
            s.Masks["mask:1"] = s.Masks["mask:1"] with { Plugin = OwnR(50), Adjust = new() { ["Exposure"] = 1 } };
            s.MakeOwnCopy("t:g");
            var m = s.Masks["t:g"];
            Check(m.Kind == MaskRender.Radial && m.Ref is null && m.Plugin is null && m.Adjust is null && s.Masks["mask:1"].Plugin is not null, "mask tools: an unlinked copy takes the shape, not the values");
        }
        // 10. a switch without parameters stays in its mask
        {
            var neg = new FilterDescriptor { Id = "n", Placement = FilterPlacement.Toolbar, Stage = FilterStage.Display, Render = (img, p, c) => { for (int i = 0; i < img.R.Length; i++) img.R[i] = 1 - img.R[i]; } };
            var nreg = Reg("n", neg);
            var s = State(("n:n", Link("mask:1")));
            s.Active.Add("n:n");
            s.MoveToolMaskTo(nreg.FindFilter("n:n"), "mask:2");
            var o = Run(nreg, s);
            Check(At(o, .25) > .3 && At(o, .75) == 0, "mask tools: Negative stays in its mask");
        }
        // 11. STANDARD / DETAIL values on a tool's link stay on their area
        {
            var s = State(("t:r", Link("mask:1") with { Adjust = new() { ["Exposure"] = 1 } }));
            s.SetValue(fr, a, 50);
            s.MoveToolMaskTo(fr, "mask:2");
            Check(s.Masks["mask:1"].Adjust?["Exposure"] == 1 && s.Masks["t:r"].Adjust is null && s.Masks["mask:2"].Adjust is null, "mask tools: the link's adjustments stay on the mask they were made for");
        }
        // 12. a luminance mask looks at the photo before the tool
        {
            var s = new PluginEditState();
            s.SetValue(fr, a, 100);
            s.Masks["mask:1"] = new MaskSpec { Kind = MaskRender.Luma, P = new[] { .32, 1, .01 }, Plugin = OwnR(0) };
            Check(Eq(At(Run(reg, s), .5), .5), "mask tools: a luminance mask is computed before the tool changes the photo");
        }
        // 13. the stage cache sees own sets
        {
            var s = State();
            s.SetValue(fr, a, 50);
            s.Masks["mask:1"] = s.Masks["mask:1"] with { Plugin = OwnR(10) };
            string k1 = s.StageKey(reg, FilterStage.Display);
            s.Masks["mask:1"] = s.Masks["mask:1"] with { Plugin = OwnR(90) };
            string k2 = s.StageKey(reg, FilterStage.Display);
            s.Masks["mask:1"] = Disk(.6) with { Plugin = OwnR(90) };
            Check(k1 != k2 && k2 != s.StageKey(reg, FilterStage.Display), "mask tools: the stage key changes with own values and their mask");
        }
        // 14. Shadows of a mask's own, 16-bit and 8-bit
        {
            var s = State();
            var dark = new Raw16Image(W, H);
            Array.Fill(dark.R, (ushort)1500); Array.Fill(dark.G, (ushort)1500); Array.Fill(dark.B, (ushort)1500);
            var px = new byte[W * H * 4];
            for (int i = 0; i < px.Length; i++) px[i] = (byte)(i % 4 == 3 ? 255 : 40);
            var bmp = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, px, W * 4);
            bmp.Freeze();
            var mw = typeof(MainWindow);
            var c16 = mw.GetMethod("Correct16", BindingFlags.NonPublic | BindingFlags.Static);
            var c8 = mw.GetMethod("Correct8", BindingFlags.NonPublic | BindingFlags.Static);
            var ex = PhotoAdjustments.FromUi(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            Raw16Image R16(double? own, double whole, StageCache cache)
            {
                ex.ShadowLift = own;
                var job = new PluginRenderJob { Registry = PluginRegistry.Empty, State = s, AdjustMaskExtras = new List<(string, PhotoAdjustments)> { ("mask:1", ex) } };
                return (Raw16Image)c16.Invoke(null, new object[] { dark, 0.0, null, whole, 1.0, null, MonoMode.None, 0, null, job, W, H, System.Threading.CancellationToken.None, null, null, cache });
            }
            int[] R8(double? own, double whole)
            {
                ex.ShadowLift = own;
                var job = new PluginRenderJob { Registry = PluginRegistry.Empty, State = s, AdjustMaskExtras = new List<(string, PhotoAdjustments)> { ("mask:1", ex) } };
                var o = (BitmapSource)c8.Invoke(null, new object[] { bmp, null, whole, 1.0, null, MonoMode.None, 0, job, W, H, null, null, null });
                var b = AdjustMask.Bgra(o);
                return new[] { (int)b[(H / 2 * W + W / 4) * 4], b[(H / 2 * W + W * 3 / 4) * 4] };
            }
            int In(Raw16Image o) => o.G[H / 2 * W + W / 4];
            int Out(Raw16Image o) => o.G[H / 2 * W + W * 3 / 4];
            var cache = new StageCache();
            var flat = R16(null, 0, cache);
            var lifted = R16(0.8, 0, cache);
            Check(In(lifted) > In(flat) * 1.1 && Math.Abs(Out(lifted) - Out(flat)) <= 1, $"mask shadows 16-bit: lifted only inside ({In(flat)} -> {In(lifted)}, outside {Out(flat)} -> {Out(lifted)})");
            var undone = R16(0, 0.8, cache);
            Check(Out(undone) > In(undone) * 1.1, $"mask shadows 16-bit: 0 inside against a lifted photo ({In(undone)} / {Out(undone)})");
            var b0 = R8(null, 0);
            var b1 = R8(0.8, 0);
            Check(b1[0] > b0[0] + 3 && b1[1] == b0[1], $"mask shadows 8-bit: lifted only inside ({b0[0]} -> {b1[0]}, outside {b0[1]} -> {b1[1]})");
        }
    }
}
