// A tiny software rasteriser. It only does what the cat needs (overlapping round shapes, flat colours and straight
// gradients, anti-aliased), which makes it many times cheaper than GDI+. GDI+ is still available for the odd effect.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace CatCursor
{
    /// <summary>A gradient, worked out once and reused for every frame.</summary>
    class Ramp
    {
        public readonly uint[] C = new uint[256];
        public Ramp(Color[] c, float[] pos)
        {
            for (int i = 0; i < 256; i++)
            {
                float t = i / 255f; int k = 0; while (k < c.Length - 2 && t > pos[k + 1]) k++;
                float f = Math.Max(0, Math.Min(1, (t - pos[k]) / Math.Max(1e-5f, pos[k + 1] - pos[k]))); Color a = c[k], b = c[k + 1];
                C[i] = (uint)Color.FromArgb((int)(a.A + (b.A - a.A) * f + .5f), (int)(a.R + (b.R - a.R) * f + .5f), (int)(a.G + (b.G - a.G) * f + .5f), (int)(a.B + (b.B - a.B) * f + .5f)).ToArgb();
            }
        }
    }

    /// <summary>Bends a gradient so one colour runs into the next in soft tongues that follow the lie of the fur.</summary>
    struct Flow
    {
        public PointF At;       // a point on the body that the pattern sticks to
        public float DX, DY;    // which way the hair lies on screen
        public float Reach;     // how far the tongues run, as a share of the gradient
        public float Size;      // width of one repeat of the pattern, in cat units
        public float Sway, Curl;
        public static readonly float[] Wave = Make();
        static float[] Make()
        {   // broad locks of uneven length: rounded where they part, narrower at the tip
            float[] w = new float[256]; float[] at = { .10f, .29f, .43f, .64f, .84f }, len = { 1, .55f, .85f, .62f, .95f }, wide = { .115f, .08f, .09f, .115f, .1f };
            for (int i = 0; i < 256; i++)
            {
                float m = 0;
                for (int k = 0; k < 5; k++) { float d = Math.Abs(i / 256f - at[k]); d = Math.Min(d, 1 - d) / wide[k]; if (d < 1) m += len[k] * (float)Math.Pow(.5 + .5 * Math.Cos(d * Math.PI), 1.25); }
                w[i] = Math.Min(1, m);
            }
            return w;
        }
    }

    unsafe class Canvas : IDisposable
    {
        const int Sub = 4;   // sub-scanlines per pixel row; coverage along a row is exact
        public readonly int W, H; public readonly Bitmap Bmp; readonly Graphics gfx; readonly uint* px; readonly GCHandle pin;
        public float Scale = 1, OX, OY;
        /// <summary>Everything drawn since the last Clear.</summary>
        public int L, T, R, B;

        // edges are bucketed per sub-scanline as short sorted linked lists of crossings
        readonly int[] head, acc; int[] next = new int[8192]; float[] cross = new float[8192]; sbyte[] dir = new sbyte[8192]; int used = 1, rowMin = int.MaxValue, rowMax = -1;
        readonly byte[] mask; int mL, mT, mR, mB; float fx, fy, lx, ly; bool open;

        public Canvas(int w, int h) : this(w, h, IntPtr.Zero) { }
        /// <param name="bits">Existing 32-bit top-down pixels to draw into, or zero to allocate.</param>
        public Canvas(int w, int h, IntPtr bits)
        {
            W = w; H = h; if (bits == IntPtr.Zero) { pin = GCHandle.Alloc(new int[w * h], GCHandleType.Pinned); bits = pin.AddrOfPinnedObject(); }
            px = (uint*)bits; Bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits); gfx = Graphics.FromImage(Bmp); head = new int[h * Sub]; acc = new int[w + 4]; mask = new byte[w * h]; ResetBounds();
        }
        public void Dispose() { gfx.Dispose(); Bmp.Dispose(); if (pin.IsAllocated) pin.Free(); }
        void ResetBounds() { L = W; T = H; R = 0; B = 0; }
        /// <summary>Wipes only what was drawn last time.</summary>
        public void Clear()
        {
            for (int y = T; y < B; y++) { uint* p = px + y * W; for (int x = L; x < R; x++) p[x] = 0; }
            ResetBounds();
        }
        /// <summary>Makes everything drawn so far partly see-through.</summary>
        public void Fade(float solid)
        {
            uint a = (uint)(Math.Max(0, Math.Min(1, solid)) * 256);
            for (int y = T; y < B; y++) { uint* p = px + y * W; for (int x = L; x < R; x++) { uint c = p[x]; if (c != 0) p[x] = ((c & 0xFF00FF) * a >> 8 & 0xFF00FF) | ((c >> 8 & 0xFF00FF) * a & 0xFF00FF00); } }
        }
        void Grow(int l, int t, int r, int b) { if (l < L) L = Math.Max(0, l); if (t < T) T = Math.Max(0, t); if (r > R) R = Math.Min(W, r); if (b > B) B = Math.Min(H, b); }

        /// <summary>GDI+ for effects that are rarely on screen. (x, y, rx, ry) bounds what will be drawn, in cat units.</summary>
        public Graphics Gdi(float x, float y, float rx, float ry)
        {
            Grow((int)(OX + (x - rx) * Scale) - 2, (int)(OY + (y - ry) * Scale) - 2, (int)(OX + (x + rx) * Scale) + 3, (int)(OY + (y + ry) * Scale) + 3);
            gfx.SmoothingMode = SmoothingMode.AntiAlias; gfx.PixelOffsetMode = PixelOffsetMode.HighQuality; gfx.ResetTransform(); gfx.TranslateTransform(OX, OY); gfx.ScaleTransform(Scale, Scale); return gfx;
        }

        // ---------- building a shape (all pieces must wind the same way) ----------
        public void Begin()
        {
            for (int r = rowMin; r <= rowMax; r++) head[r] = 0; rowMin = int.MaxValue; rowMax = -1; used = 1; open = false;
        }
        public void Move(float x, float y) { Close(); fx = lx = OX + x * Scale; fy = ly = (OY + y * Scale) * Sub; open = true; }
        public void Line(float x, float y) { x = OX + x * Scale; y = (OY + y * Scale) * Sub; Edge(lx, ly, x, y); lx = x; ly = y; }
        public void Close() { if (open) Edge(lx, ly, fx, fy); open = false; }
        public void Poly(PointF[] p) { Move(p[0].X, p[0].Y); for (int i = 1; i < p.Length; i++) Line(p[i].X, p[i].Y); Close(); }

        void Edge(float x0, float y0, float x1, float y1)
        {
            sbyte d = 1; if (y0 > y1) { float t = x0; x0 = x1; x1 = t; t = y0; y0 = y1; y1 = t; d = -1; }
            int a = (int)Math.Ceiling(y0 - .5f), b = (int)Math.Ceiling(y1 - .5f) - 1; if (a < 0) a = 0; if (b >= H * Sub) b = H * Sub - 1; if (a > b) return;
            if (a < rowMin) rowMin = a; if (b > rowMax) rowMax = b;
            if (used + b - a + 1 >= next.Length) { int n = Math.Max(next.Length * 2, used + b - a + 2); Array.Resize(ref next, n); Array.Resize(ref cross, n); Array.Resize(ref dir, n); }
            float slope = (x1 - x0) / (y1 - y0), x = x0 + (a + .5f - y0) * slope;
            fixed (int* hd = head, nx = next) fixed (float* cr = cross) fixed (sbyte* dr = dir)
                for (int r = a; r <= b; r++, x += slope)
                {
                    int prev = 0, c = hd[r]; while (c != 0 && cr[c] < x) { prev = c; c = nx[c]; }
                    int k = used++; cr[k] = x; dr[k] = d; nx[k] = c; if (prev == 0) hd[r] = k; else nx[prev] = k;
                }
        }

        static void Arc(Canvas c, float x, float y, float r, float dx, float dy, double angle, int n, bool first)
        {
            float cs = (float)Math.Cos(angle / n), sn = (float)Math.Sin(angle / n); dx *= r; dy *= r;
            for (int i = 0; i <= n; i++) { if (first && i == 0) c.Move(x + dx, y + dy); else c.Line(x + dx, y + dy); float t = dx * cs - dy * sn; dy = dx * sn + dy * cs; dx = t; }
        }
        /// <summary>Just enough corners that an arc stays within a third of a pixel of a true circle.</summary>
        int Steps(float r, double angle) { return Math.Max(2, (int)Math.Ceiling(2.1 * Math.Sqrt(r * Scale) * angle / Math.PI)); }

        /// <summary>The outline of two balls and everything between them.</summary>
        public void Capsule(float ax, float ay, float ra, float bx, float by, float rb)
        {
            float dx = bx - ax, dy = by - ay, d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (d <= Math.Abs(ra - rb) + .01f) { if (ra < rb) { ax = bx; ay = by; ra = rb; } Arc(this, ax, ay, ra, 1, 0, 2 * Math.PI, 2 * Steps(ra, Math.PI), true); Close(); return; }
            dx /= d; dy /= d; float c = (ra - rb) / d, s = (float)Math.Sqrt(Math.Max(0, 1 - c * c)); double off = Math.Acos(c);
            Arc(this, ax, ay, ra, dx * c - dy * s, dx * s + dy * c, 2 * Math.PI - 2 * off, Steps(ra, 2 * Math.PI - 2 * off), true);
            Arc(this, bx, by, rb, dx * c + dy * s, -dx * s + dy * c, 2 * off, Steps(rb, 2 * off), false); Close();
        }
        public void Ellipse(float x, float y, float rx, float ry)
        {
            int n = 2 * Steps(Math.Max(rx, ry), Math.PI); float cs = (float)Math.Cos(2 * Math.PI / n), sn = (float)Math.Sin(2 * Math.PI / n), dx = 1, dy = 0;
            for (int i = 0; i < n; i++) { if (i == 0) Move(x + rx, y); else Line(x + dx * rx, y + dy * ry); float t = dx * cs - dy * sn; dy = dx * sn + dy * cs; dx = t; }
            Close();
        }
        public void Stroke(PointF[] p, int n, float w) { for (int i = 1; i < n; i++) Capsule(p[i - 1].X, p[i - 1].Y, w / 2, p[i].X, p[i].Y, w / 2); }

        // ---------- filling it ----------
        public void Fill(Color c) { Paint((uint)c.ToArgb(), null, 0, 0, 0, false, false); }
        public void Fill(Ramp r, PointF a, PointF b, bool masked)
        {
            float dx = (b.X - a.X) * Scale, dy = (b.Y - a.Y) * Scale, q = dx * dx + dy * dy; if (q < 1) { dx = 0; dy = q = 1; } q = 255 / q; dx *= q; dy *= q;
            Paint(0, r, dx, dy, -((OX + a.X * Scale) * dx + (OY + a.Y * Scale) * dy), masked, false);
        }
        public void Fill(Ramp r, PointF a, PointF b, Flow f)
        {
            float l = (float)Math.Sqrt(f.DX * f.DX + f.DY * f.DY) + 1e-4f, k = 256 / (f.Size * Scale); flow = true; flowX = -f.DY / l * k; flowY = f.DX / l * k;
            flow0 = -((OX + f.At.X * Scale) * flowX + (OY + f.At.Y * Scale) * flowY) + f.Sway * 256 + 256 * 64; reach = f.Reach * 255; curl = f.Curl * 256; curlY = OY + f.At.Y * Scale; Fill(r, a, b, false); flow = false;
        }
        bool flow; float flowX, flowY, flow0, reach, curl, curlY;
        public void Fill(Color c, bool masked) { Paint((uint)c.ToArgb(), null, 0, 0, 0, masked, false); }
        public void ClearMask() { for (int y = mT; y < mB; y++) Array.Clear(mask, y * W + mL, mR - mL); mL = W; mT = H; mR = mB = 0; }
        /// <summary>Adds the shape to the stencil used by masked fills.</summary>
        public void AddMask() { Paint(0, null, 0, 0, 0, false, true); }

        void Paint(uint solid, Ramp ramp, float gx, float gy, float g0, bool masked, bool toMask)
        {
            Close(); if (rowMax < 0) return; int y0 = rowMin / Sub, y1 = rowMax / Sub, wf = W << 8;
            fixed (int* hd = head, nx = next, ac = acc) fixed (float* cr = cross) fixed (sbyte* dr = dir) fixed (byte* ms = mask) fixed (uint* lut = ramp == null ? null : ramp.C) fixed (float* wv = Flow.Wave)
                for (int y = y0; y <= y1; y++)
                {
                    int lo = W, hi = 0, end = Math.Min(rowMax, y * Sub + Sub - 1);
                    for (int r = Math.Max(rowMin, y * Sub); r <= end; r++)
                    {
                        int wind = 0; float start = 0;
                        for (int c = hd[r]; c != 0; c = nx[c])
                        {
                            if (wind == 0) start = cr[c]; wind += dr[c]; if (wind != 0) continue;
                            int a = (int)(start * 256), b = (int)(cr[c] * 256); if (a < 0) a = 0; if (b > wf) b = wf; if (b <= a) continue;
                            int ia = a >> 8, ib = b >> 8; if (ia < lo) lo = ia; if (ib >= hi) hi = ib + 1;
                            if (ia == ib) { ac[ia] += b - a; ac[ia + 1] -= b - a; }
                            else { int ca = 256 - (a & 255), cb = b & 255; ac[ia] += ca; ac[ia + 1] += 256 - ca; ac[ib] += cb - 256; ac[ib + 1] -= cb; }
                        }
                    }
                    if (hi <= lo) continue; int stop = Math.Min(hi, W), sum = 0; uint* row = px + y * W; byte* mrow = ms + y * W;
                    if (toMask)
                    {
                        for (int x = lo; x < stop; x++) { sum += ac[x]; ac[x] = 0; int v = sum >> 2; if (v > mrow[x]) mrow[x] = (byte)(v > 255 ? 255 : v); }
                        if (lo < mL) mL = lo; if (stop > mR) mR = stop; if (y < mT) mT = y; if (y >= mB) mB = y + 1;
                    }
                    else
                    {
                        if (lo < L) L = lo; if (stop > R) R = stop; if (y < T) T = y; if (y >= B) B = y + 1;
                        uint s = solid; float t = gx * (lo + .5f) + gy * (y + .5f) + g0; bool flat = lut == null || (gx == 0 && !flow); float w = flow ? flowX * (lo + .5f) + flowY * (y + .5f) + flow0 + curl * (float)Math.Sin((y - curlY) / Scale * .16f) : 0;
                        if (flat && lut != null) s = lut[t <= 0 ? 0 : t >= 255 ? 255 : (int)t];
                        bool run = flat && !masked && s >= 0xFF000000;   // solid interiors need no blending
                        for (int x = lo; x < stop; x++, t += gx, w += flowX)
                        {
                            sum += ac[x]; ac[x] = 0;
                            if (run && sum == 256 * Sub) { row[x] = s; while (x + 1 < stop && ac[x + 1] == 0) row[++x] = s; continue; }
                            int cov = sum >> 2; if (masked) cov = cov * mrow[x] >> 8; if (cov <= 0) continue;
                            if (!flat)
                            {
                                float q = t; if (flow) { int i = (int)w; float e = wv[i & 255]; q -= reach * (e + (wv[(i + 1) & 255] - e) * (w - i)); }
                                s = lut[q <= 0 ? 0 : q >= 255 ? 255 : (int)q];
                            }
                            uint al = s >> 24; al += al >> 7; al = al * (uint)cov >> 8; if (al >= 256) { row[x] = s; continue; }
                            uint inv = 256 - al, d = row[x], o = s | 0xFF000000;
                            row[x] = (((o & 0xFF00FF) * al + (d & 0xFF00FF) * inv) >> 8 & 0xFF00FF) | (((o >> 8) & 0xFF00FF) * al + ((d >> 8) & 0xFF00FF) * inv & 0xFF00FF00);
                        }
                    }
                    ac[stop] = 0; ac[stop + 1] = 0;
                }
        }
        /// <summary>Copies the pixels out as RGBA for the web page.</summary>
        public void CopyRgba(byte[] to, int at)
        {
            fixed (byte* q = &to[at])
            {
                uint* o = (uint*)q;
                for (int i = 0; i < W * H; i++)
                {
                    uint p = px[i], a = p >> 24; if (a == 0) { o[i] = 0; continue; }
                    uint r = p >> 16 & 255, g = p >> 8 & 255, b = p & 255; if (a < 255) { r = Math.Min(255, r * 255 / a); g = Math.Min(255, g * 255 / a); b = Math.Min(255, b * 255 / a); }
                    o[i] = a << 24 | b << 16 | g << 8 | r;
                }
            }
        }
    }
}
