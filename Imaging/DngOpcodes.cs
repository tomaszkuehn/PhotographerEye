using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using ImgViewer.Services;

namespace ImgViewer.Imaging;

/// <summary>
/// The lens corrections a DNG carries as opcodes, which LibRaw reads but does not apply: gain maps (lens shading,
/// mostly phones and drones), radial vignetting and rectilinear warp (distortion and lateral chromatic aberration).
/// Applied to LibRaw's demosaiced output in camera colour (OutputColor = Raw): the gains per camera channel, then the
/// camera-to-sRGB matrix, then the warp. The opcodes' coordinates are those of the unrotated sensor image, relative to
/// its size, so the same mapping serves the full and the half-size decode.
/// </summary>
public sealed class DngOpcodes
{
    private readonly List<GainMap> _gains = new();
    private readonly List<Vignette> _vignettes = new();
    private Warp? _warp;
    private readonly int[] _cfa = new int[4]; // colour (0 R, 1 G, 2 B) of the 2x2 CFA positions, row-major
    private bool _hasCfa;

    /// <summary>The DNG's profile tone curve (linear in, linear out), or null.</summary>
    public double[]? ToneCurve { get; private set; }

    public double BaselineExposure { get; private set; }

    public bool HasLensOps => _gains.Count > 0 || _vignettes.Count > 0 || _warp is not null;

    public string Describe() =>
        $"gainmaps={_gains.Count} vignette={_vignettes.Count} warp={(_warp is null ? "no" : $"{_warp.Planes.Length}pl")} " +
        $"curve={(ToneCurve is null ? "no" : $"{ToneCurve.Length / 2}pt")} baseExp={BaselineExposure:0.00}";

    private sealed class GainMap
    {
        public int Top, Left, Bottom, Right, Plane, Planes, RowPitch, ColPitch, PointsV, PointsH, MapPlanes;
        public double SpacingV, SpacingH, OriginV, OriginH;
        public float[] Gains = Array.Empty<float>();
        public bool Stage2;
        public int Channel = -1; // stage-2 CFA map: the colour it scales; -1 all
    }

    private sealed class Vignette
    {
        public double K0, K1, K2, K3, K4, Cx, Cy;
    }

    private sealed class Warp
    {
        public double[][] Planes = Array.Empty<double[]>(); // kr0..kr3, kt0, kt1
        public double Cx, Cy;
    }

    // ---------------- reading ----------------

    public static DngOpcodes? Read(string path)
    {
        if (!path.EndsWith(".dng", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var fs = File.OpenRead(path);
            var t = new Tiff(fs);
            if (!t.Valid) return null;
            var res = new DngOpcodes();
            var ifd0 = t.ReadIfd(t.FirstIfd);
            if (ifd0 is null) return null;

            if (ifd0.TryGetValue(50940, out var curve)) res.ToneCurve = t.Doubles(curve);
            if (ifd0.TryGetValue(50730, out var be)) { var v = t.Doubles(be); if (v.Length > 0) res.BaselineExposure = v[0]; }

            // the raw image: IFD0 or one of its SubIFDs with NewSubfileType 0 and a CFA / linear raw photometric
            Dictionary<int, Tiff.Entry>? raw = IsRawIfd(t, ifd0) ? ifd0 : null;
            if (raw is null && ifd0.TryGetValue(330, out var subs))
            {
                foreach (long off in t.Longs(subs))
                {
                    var sub = t.ReadIfd(off);
                    if (sub is not null && IsRawIfd(t, sub)) { raw = sub; break; }
                }
            }
            if (raw is null) return res;

            if (raw.TryGetValue(33422, out var cfaTag) && raw.TryGetValue(33421, out var dimTag))
            {
                var dim = t.Longs(dimTag);
                var pat = t.Bytes(cfaTag);
                if (dim.Length == 2 && dim[0] == 2 && dim[1] == 2 && pat.Length == 4)
                {
                    for (int i = 0; i < 4; i++) res._cfa[i] = pat[i] <= 2 ? pat[i] : 1;
                    res._hasCfa = true;
                }
            }
            if (raw.TryGetValue(51009, out var ol2)) res.ParseList(t.Bytes(ol2), stage2: true);
            if (raw.TryGetValue(51022, out var ol3)) res.ParseList(t.Bytes(ol3), stage2: false);
            return res;
        }
        catch (Exception ex)
        {
            Debug.Log($"DNG OPCODES: {Path.GetFileName(path)} read failed: {ex.Message}");
            return null;
        }
    }

    private static bool IsRawIfd(Tiff t, Dictionary<int, Tiff.Entry> ifd)
    {
        long sub = ifd.TryGetValue(254, out var s) ? t.Longs(s)[0] : 0;
        long ph = ifd.TryGetValue(262, out var p) ? t.Longs(p)[0] : 0;
        return sub == 0 && (ph == 32803 || ph == 34892);
    }

    private void ParseList(byte[] d, bool stage2)
    {
        var r = new BeReader(d);
        if (d.Length < 4) return;
        uint count = r.U32();
        for (uint i = 0; i < count && r.Left >= 16; i++)
        {
            uint id = r.U32();
            r.U32(); // version
            uint flags = r.U32();
            int size = (int)r.U32();
            if (size < 0 || size > r.Left) return;
            var body = new BeReader(d, r.Pos, size);
            r.Skip(size);
            bool parsed = id switch
            {
                9 => ParseGainMap(body, stage2),
                3 when !stage2 => ParseVignette(body),
                1 when !stage2 => ParseWarp(body),
                _ => false,
            };
            if (!parsed)
                Debug.Log($"DNG OPCODES: list{(stage2 ? 2 : 3)} opcode {id} not applied (flags {flags})");
        }
    }

    private bool ParseGainMap(BeReader b, bool stage2)
    {
        var g = new GainMap
        {
            Top = (int)b.U32(), Left = (int)b.U32(), Bottom = (int)b.U32(), Right = (int)b.U32(),
            Plane = (int)b.U32(), Planes = (int)b.U32(), RowPitch = (int)b.U32(), ColPitch = (int)b.U32(),
            PointsV = (int)b.U32(), PointsH = (int)b.U32(),
            SpacingV = b.F64(), SpacingH = b.F64(), OriginV = b.F64(), OriginH = b.F64(),
            MapPlanes = (int)b.U32(), Stage2 = stage2,
        };
        long n = (long)g.PointsV * g.PointsH * g.MapPlanes;
        if (g.PointsV < 1 || g.PointsH < 1 || g.MapPlanes < 1 || n > 4_000_000 || n * 4 > b.Left) return false;
        g.Gains = new float[n];
        for (long i = 0; i < n; i++) g.Gains[i] = b.F32();
        if (stage2)
        {
            if (g.RowPitch == 2 && g.ColPitch == 2 && _hasCfa)
                g.Channel = _cfa[(g.Top & 1) * 2 + (g.Left & 1)];
            else if (g.RowPitch == 1 && g.ColPitch == 1)
                g.Channel = g.Planes >= 3 ? -1 : g.Plane; // linear raw: plane = colour
            else
                return false;
        }
        _gains.Add(g);
        return true;
    }

    private bool ParseVignette(BeReader b)
    {
        _vignettes.Add(new Vignette { K0 = b.F64(), K1 = b.F64(), K2 = b.F64(), K3 = b.F64(), K4 = b.F64(), Cx = b.F64(), Cy = b.F64() });
        return true;
    }

    private bool ParseWarp(BeReader b)
    {
        int planes = (int)b.U32();
        if (planes is < 1 or > 4) return false;
        var w = new Warp { Planes = new double[planes][] };
        for (int p = 0; p < planes; p++)
            w.Planes[p] = new[] { b.F64(), b.F64(), b.F64(), b.F64(), b.F64(), b.F64() };
        w.Cx = b.F64();
        w.Cy = b.F64();
        _warp = w;
        return true;
    }

    // ---------------- applying ----------------

    /// <summary>
    /// Turns LibRaw's camera-colour output (already oriented by LibRaw's flip) into corrected linear sRGB:
    /// gains per channel, camera-to-sRGB matrix (3x3 of LibRaw's rgb_cam), then the warp.
    /// </summary>
    public Raw16Image Apply(Raw16Image cam, float[,] rgbCam, int flip, bool corrections = true)
    {
        int w = cam.W, h = cam.H;
        bool swap = flip is 5 or 6;
        int wu = swap ? h : w, hu = swap ? w : h; // unrotated (sensor) size
        var R = cam.R; var G = cam.G; var B = cam.B;
        float m00 = rgbCam[0, 0], m01 = rgbCam[0, 1], m02 = rgbCam[0, 2];
        float m10 = rgbCam[1, 0], m11 = rgbCam[1, 1], m12 = rgbCam[1, 2];
        float m20 = rgbCam[2, 0], m21 = rgbCam[2, 1], m22 = rgbCam[2, 2];
        bool anyGain = corrections && (_gains.Count > 0 || _vignettes.Count > 0);

        // gains vary slowly: evaluate them on a coarse grid in output space and interpolate
        const int Step = 16;
        int gw = (w + Step - 1) / Step + 1, gh = (h + Step - 1) / Step + 1;
        float[]? grid = null;
        if (anyGain)
        {
            grid = new float[gw * gh * 3];
            Parallel.For(0, gh, gy =>
            {
                Span<double> g3 = stackalloc double[3];
                for (int gx = 0; gx < gw; gx++)
                {
                    double xo = Math.Min(gx * Step, w - 1), yo = Math.Min(gy * Step, h - 1);
                    ToSensor(xo, yo, w, h, flip, out double xu, out double yu);
                    GainAt(xu / wu, yu / hu, wu, hu, g3);
                    int o = (gy * gw + gx) * 3;
                    grid[o] = (float)g3[0]; grid[o + 1] = (float)g3[1]; grid[o + 2] = (float)g3[2];
                }
            });
        }

        Parallel.For(0, h, y =>
        {
            int gy = y / Step;
            float fy = (y - gy * Step) / (float)Step;
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                int i = row + x;
                float r = R[i], g = G[i], b = B[i];
                if (grid is not null)
                {
                    int gx = x / Step;
                    float fx = (x - gx * Step) / (float)Step;
                    int o00 = (gy * gw + gx) * 3, o01 = o00 + 3, o10 = o00 + gw * 3, o11 = o10 + 3;
                    float w00 = (1 - fx) * (1 - fy), w01 = fx * (1 - fy), w10 = (1 - fx) * fy, w11 = fx * fy;
                    r *= grid[o00] * w00 + grid[o01] * w01 + grid[o10] * w10 + grid[o11] * w11;
                    g *= grid[o00 + 1] * w00 + grid[o01 + 1] * w01 + grid[o10 + 1] * w10 + grid[o11 + 1] * w11;
                    b *= grid[o00 + 2] * w00 + grid[o01 + 2] * w01 + grid[o10 + 2] * w10 + grid[o11 + 2] * w11;
                    // a channel pushed past the sensor's white by the gain is clipped there, as the DNG pipeline does
                    if (r > 65535f) r = 65535f;
                    if (g > 65535f) g = 65535f;
                    if (b > 65535f) b = 65535f;
                }
                R[i] = Clip(m00 * r + m01 * g + m02 * b);
                G[i] = Clip(m10 * r + m11 * g + m12 * b);
                B[i] = Clip(m20 * r + m21 * g + m22 * b);
            }
        });

        if (corrections && _warp is not null) ApplyWarp(cam, flip, wu, hu);
        return cam;
    }

    private static ushort Clip(float v) => v <= 0f ? (ushort)0 : v >= 65535f ? (ushort)65535 : (ushort)(v + 0.5f);

    /// <summary>Gain per camera channel at a relative sensor position (stage 2 and stage 3 maps, vignetting).</summary>
    private void GainAt(double u, double v, int wu, int hu, Span<double> g3)
    {
        g3[0] = g3[1] = g3[2] = 1.0;
        Span<double> gSum = stackalloc double[3];
        Span<int> gCnt = stackalloc int[3];
        foreach (var m in _gains)
        {
            // the map's area, in relative coordinates
            if (v * hu < m.Top - 1 || v * hu >= m.Bottom + 1 || u * wu < m.Left - 1 || u * wu >= m.Right + 1) continue;
            if (m.Stage2)
            {
                double gv = Sample(m, u, v, 0);
                if (m.Channel < 0) { g3[0] *= gv; g3[1] *= gv; g3[2] *= gv; }
                else { gSum[m.Channel] += gv; gCnt[m.Channel]++; }
            }
            else
            {
                for (int p = 0; p < m.Planes && m.Plane + p < 3; p++)
                    g3[m.Plane + p] *= Sample(m, u, v, m.MapPlanes == 1 ? 0 : Math.Min(p, m.MapPlanes - 1));
            }
        }
        // the two green CFA positions have a map each: their mean scales the demosaiced green
        for (int c = 0; c < 3; c++)
            if (gCnt[c] > 0) g3[c] *= gSum[c] / gCnt[c];

        foreach (var vg in _vignettes)
        {
            double cx = vg.Cx * wu, cy = vg.Cy * hu;
            double dx = Math.Max(cx, wu - cx), dy = Math.Max(cy, hu - cy);
            double maxD2 = dx * dx + dy * dy;
            double px = u * wu - cx, py = v * hu - cy;
            double r2 = (px * px + py * py) / maxD2;
            double r4 = r2 * r2;
            double gain = 1.0 + vg.K0 * r2 + vg.K1 * r4 + vg.K2 * r4 * r2 + vg.K3 * r4 * r4 + vg.K4 * r4 * r4 * r2;
            g3[0] *= gain; g3[1] *= gain; g3[2] *= gain;
        }
    }

    private static double Sample(GainMap m, double u, double v, int plane)
    {
        double fr = m.SpacingV > 0 ? (v - m.OriginV) / m.SpacingV : 0;
        double fc = m.SpacingH > 0 ? (u - m.OriginH) / m.SpacingH : 0;
        fr = Math.Clamp(fr, 0, m.PointsV - 1);
        fc = Math.Clamp(fc, 0, m.PointsH - 1);
        int r0 = (int)fr, c0 = (int)fc;
        int r1 = Math.Min(r0 + 1, m.PointsV - 1), c1 = Math.Min(c0 + 1, m.PointsH - 1);
        double tr = fr - r0, tc = fc - c0;
        int mp = m.MapPlanes;
        double a = m.Gains[(r0 * m.PointsH + c0) * mp + plane], b = m.Gains[(r0 * m.PointsH + c1) * mp + plane];
        double c = m.Gains[(r1 * m.PointsH + c0) * mp + plane], d = m.Gains[(r1 * m.PointsH + c1) * mp + plane];
        return (a * (1 - tc) + b * tc) * (1 - tr) + (c * (1 - tc) + d * tc) * tr;
    }

    /// <summary>Output (LibRaw-oriented) pixel to sensor pixel. LibRaw flip: 0 none, 3 180°, 5 90° CCW, 6 90° CW.</summary>
    private static void ToSensor(double xo, double yo, int w, int h, int flip, out double xu, out double yu)
    {
        switch (flip)
        {
            case 3: xu = w - 1 - xo; yu = h - 1 - yo; break;
            case 6: xu = yo; yu = w - 1 - xo; break;
            case 5: xu = h - 1 - yo; yu = xo; break;
            default: xu = xo; yu = yo; break;
        }
    }

    private static void FromSensor(double xu, double yu, int w, int h, int flip, out double xo, out double yo)
    {
        switch (flip)
        {
            case 3: xo = w - 1 - xu; yo = h - 1 - yu; break;
            case 6: xo = w - 1 - yu; yo = xu; break;
            case 5: xo = yu; yo = h - 1 - xu; break;
            default: xo = xu; yo = yu; break;
        }
    }

    /// <summary>WarpRectilinear: each output pixel takes the source at the distorted position (bilinear), per plane.</summary>
    private void ApplyWarp(Raw16Image img, int flip, int wu, int hu)
    {
        var wp = _warp!;
        int w = img.W, h = img.H;
        double cx = wp.Cx * wu, cy = wp.Cy * hu;
        double dx = Math.Max(cx, wu - cx), dy = Math.Max(cy, hu - cy);
        double m = Math.Sqrt(dx * dx + dy * dy);
        var planes = new[] { img.R, img.G, img.B };
        var tmp = new ushort[planes[0].Length];
        for (int p = 0; p < 3; p++)
        {
            var k = wp.Planes[Math.Min(p, wp.Planes.Length - 1)];
            var src = planes[p];
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    ToSensor(x, y, w, h, flip, out double xu, out double yu);
                    double nx = (xu - cx) / m, ny = (yu - cy) / m;
                    double r2 = nx * nx + ny * ny;
                    double f = k[0] + r2 * (k[1] + r2 * (k[2] + r2 * k[3]));
                    double sx = f * nx + 2 * k[4] * nx * ny + k[5] * (r2 + 2 * nx * nx);
                    double sy = f * ny + k[4] * (r2 + 2 * ny * ny) + 2 * k[5] * nx * ny;
                    FromSensor(cx + m * sx, cy + m * sy, w, h, flip, out double xs, out double ys);
                    tmp[y * w + x] = Bilinear(src, w, h, xs, ys);
                }
            });
            Array.Copy(tmp, src, tmp.Length);
        }
    }

    private static ushort Bilinear(ushort[] s, int w, int h, double x, double y)
    {
        x = Math.Clamp(x, 0, w - 1);
        y = Math.Clamp(y, 0, h - 1);
        int x0 = (int)x, y0 = (int)y;
        int x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1);
        double tx = x - x0, ty = y - y0;
        double a = s[y0 * w + x0], b = s[y0 * w + x1], c = s[y1 * w + x0], d = s[y1 * w + x1];
        double v = (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;
        return (ushort)(v + 0.5);
    }

    // ---------------- TIFF / opcode readers ----------------

    private sealed class BeReader
    {
        private readonly byte[] _d;
        private readonly int _end;
        public int Pos;
        public BeReader(byte[] d, int start = 0, int len = -1) { _d = d; Pos = start; _end = len < 0 ? d.Length : start + len; }
        public int Left => _end - Pos;
        public void Skip(int n) => Pos += n;
        public uint U32() { if (Left < 4) throw new EndOfStreamException(); uint v = (uint)(_d[Pos] << 24 | _d[Pos + 1] << 16 | _d[Pos + 2] << 8 | _d[Pos + 3]); Pos += 4; return v; }
        public float F32() => BitConverter.Int32BitsToSingle((int)U32());
        public double F64() { ulong hi = U32(), lo = U32(); return BitConverter.Int64BitsToDouble((long)(hi << 32 | lo)); }
    }

    private sealed class Tiff
    {
        public readonly struct Entry
        {
            public Entry(int type, long count, long valueOffset, byte[] inline) { Type = type; Count = count; ValueOffset = valueOffset; Inline = inline; }
            public int Type { get; }
            public long Count { get; }
            public long ValueOffset { get; }
            public byte[] Inline { get; }
        }

        private readonly Stream _s;
        private readonly bool _le;
        public bool Valid { get; }
        public long FirstIfd { get; }

        public Tiff(Stream s)
        {
            _s = s;
            var h = ReadAt(0, 8);
            if (h.Length < 8) return;
            if (h[0] == 'I' && h[1] == 'I') _le = true;
            else if (h[0] == 'M' && h[1] == 'M') _le = false;
            else return;
            if (U16(h, 2) != 42) return;
            FirstIfd = U32(h, 4);
            Valid = true;
        }

        private static int TypeSize(int t) => t switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 or 11 or 13 => 4, 5 or 10 or 12 => 8, _ => 1 };

        public Dictionary<int, Entry>? ReadIfd(long off)
        {
            if (off <= 0 || off >= _s.Length) return null;
            var cnt = ReadAt(off, 2);
            int n = U16(cnt, 0);
            if (n <= 0 || n > 1000) return null;
            var d = ReadAt(off + 2, n * 12);
            var res = new Dictionary<int, Entry>();
            for (int i = 0; i < n; i++)
            {
                int o = i * 12;
                int tag = U16(d, o), type = U16(d, o + 2);
                long count = U32(d, o + 4);
                long bytes = count * TypeSize(type);
                var inline = new byte[4];
                Array.Copy(d, o + 8, inline, 0, 4);
                res[tag] = new Entry(type, count, bytes <= 4 ? -1 : U32(d, o + 8), inline);
            }
            return res;
        }

        public byte[] Bytes(Entry e)
        {
            long bytes = e.Count * TypeSize(e.Type);
            if (bytes > 64L * 1024 * 1024) return Array.Empty<byte>();
            return e.ValueOffset < 0 ? e.Inline[..(int)bytes] : ReadAt(e.ValueOffset, (int)bytes);
        }

        public long[] Longs(Entry e)
        {
            var b = Bytes(e);
            var r = new long[e.Count];
            for (int i = 0; i < e.Count; i++)
                r[i] = e.Type switch { 3 => U16(b, i * 2), 4 or 13 => U32(b, i * 4), 1 or 7 => b[i], _ => 0 };
            return r;
        }

        public double[] Doubles(Entry e)
        {
            var b = Bytes(e);
            var r = new double[e.Count];
            for (int i = 0; i < e.Count; i++)
            {
                r[i] = e.Type switch
                {
                    11 => BitConverter.Int32BitsToSingle((int)U32(b, i * 4)),
                    12 => BitConverter.Int64BitsToDouble((long)((ulong)U32(b, i * 8 + (_le ? 4 : 0)) << 32 | U32(b, i * 8 + (_le ? 0 : 4)))),
                    5 => (double)U32(b, i * 8) / Math.Max(1u, U32(b, i * 8 + 4)),
                    10 => (double)(int)U32(b, i * 8) / ((int)U32(b, i * 8 + 4) is var dn && dn != 0 ? dn : 1),
                    3 => U16(b, i * 2),
                    4 => U32(b, i * 4),
                    _ => 0,
                };
            }
            return r;
        }

        private byte[] ReadAt(long off, int len)
        {
            if (off < 0 || off >= _s.Length) return Array.Empty<byte>();
            len = (int)Math.Min(len, _s.Length - off);
            var buf = new byte[len];
            _s.Seek(off, SeekOrigin.Begin);
            int got = 0;
            while (got < len) { int n = _s.Read(buf, got, len - got); if (n <= 0) break; got += n; }
            return buf;
        }

        private int U16(byte[] b, int o) => _le ? b[o] | b[o + 1] << 8 : b[o] << 8 | b[o + 1];
        private uint U32(byte[] b, int o) => _le
            ? (uint)(b[o] | b[o + 1] << 8 | b[o + 2] << 16 | b[o + 3] << 24)
            : (uint)(b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3]);
    }
}
