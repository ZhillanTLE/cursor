// Draws the cat: a small 3D skeleton of round, tapered limbs seen by a tilted top-down camera and
// flattened into a clean die-cut sticker. Units are "cat units"; the pointer is the origin.
//   cat space:   F forward, U up, S to the cat's right     (front paws rest just behind F = 0)
//   world space: X right,   Y up, Z towards the viewer
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace CatCursor
{
    /// <summary>Indexes into the pose vector. Every value is spring-animated by the Brain.</summary>
    static class P
    {
        public const int ChF = 0, ChU = 1, ChS = 2, RuF = 3, RuU = 4, RuS = 5, ChR = 6, RuR = 7, Arch = 8,
            HdF = 9, HdU = 10, HdS = 11, HdYaw = 12, HdPitch = 13, HdRoll = 14, EarL = 15, EarR = 16,
            Eye = 17, Pupil = 18, Happy = 19, Wink = 20, Mouth = 21, Tongue = 22, LookX = 23, LookY = 24,
            // paws: front right, front left, hind right, hind left; three values (F, U, S) each
            FR = 25, FL = 28, HR = 31, HL = 34,
            TailE = 37, TailEc = 38, TailY = 39, TailYc = 40, TailL = 41, TailW = 42, Fluff = 43, N = 44;
    }

    /// <summary>Pupil sizes. Only Max gets sparkles.</summary>
    static class Pupils { public const float Medium = .82f, Normal = .95f, Big = 1.12f, SparkleFrom = 1.26f, Max = 1.36f; }

    struct V3
    {
        public float A, B, C;   // F,U,S or X,Y,Z
        public V3(float a, float b, float c) { A = a; B = b; C = c; }
        public static V3 operator +(V3 p, V3 q) { return new V3(p.A + q.A, p.B + q.B, p.C + q.C); }
        public static V3 operator -(V3 p, V3 q) { return new V3(p.A - q.A, p.B - q.B, p.C - q.C); }
        public static V3 operator *(V3 p, float k) { return new V3(p.A * k, p.B * k, p.C * k); }
        public float Len { get { return (float)Math.Sqrt(A * A + B * B + C * C); } }
        public V3 Unit { get { float l = Len; return l < 1e-5f ? new V3(0, 1, 0) : this * (1 / l); } }
        public static V3 Mix(V3 p, V3 q, float t) { return p + (q - p) * t; }
    }

    /// <summary>Orthographic camera looking down at the floor.</summary>
    static class Cam
    {
        public const float SinP = 0.616f, CosP = 0.788f;   // 38 degrees
        public static PointF Project(V3 w) { return new PointF(w.A, w.C * SinP - w.B * CosP); }
        public static float Near(V3 w) { return w.C * CosP + w.B * SinP; }   // bigger = closer to the viewer
    }

    enum Fx { Heart, Note, Zed, Spark, Ripple, Chevron, Exclaim, Puff, Plus, Minus }

    class Particle
    {
        public Fx Kind;
        public float X, Y, VX, VY, Rot, Size, Age, Life;
    }

    /// <summary>Colours for his sticker outline, written "#rrggbb" or "none".</summary>
    static class Edge
    {
        public const string Default = "#fafaf6";
        public static readonly string[] Names = { "White", "Cream", "Black", "Pink", "Blue", "None" }, Codes = { Default, "#f3dcb4", "#1e1612", "#f58fb0", "#5fb0d6", "none" };
        public static bool TryParse(string s, out Color c)
        {
            int v; c = Color.Transparent; if (s == "none") return true;
            if (s == null || s.Length != 7 || s[0] != '#' || !int.TryParse(s.Substring(1), System.Globalization.NumberStyles.AllowHexSpecifier, null, out v)) return false;
            c = Color.FromArgb(255, Color.FromArgb(v)); return true;
        }
        public static string Code(Color c) { return "#" + (c.ToArgb() & 0xFFFFFF).ToString("x6"); }
    }

    /// <summary>One frame's worth of things to draw.</summary>
    class Scene
    {
        public float[] Pose = new float[P.N];
        public Style Style = new Style();
        public float Time, Yaw = 2.2f, Flip, Jump, Back, Down, TailPhase, TailBend;
        public List<Particle> Particles = new List<Particle>();
        public float BallAlpha, BallF, BallU, BallRot;
        public float VolAlpha, VolLevel; public bool VolMuted, Bones;
        /// <summary>His magnifying glass. Lens: 0 is put away. Turn: 0 shows plus, half a turn shows minus. Grip: end of the handle on screen.</summary>
        public float Lens, Turn; public PointF Grip;
        /// <summary>How big he is around the pointer, and his head on top of that.</summary>
        public float Zoom = 1, Big = 1;
        /// <summary>Aside: steps out of the way of the pointer. Brow: one eyebrow up, 1 his right, -1 his left.</summary>
        public float Aside, Brow;
        public string Tip = "arrow"; public float Solid = 1;   // Solid: 1 is his normal self, less lets the page show through him
        public CursorKind Kind = CursorKind.Arrow;
        public Color Outline = Color.FromArgb(250, 250, 246);

        /// <summary>Puts on everything chosen in the sidebar or the tray.</summary>
        public void Wear(Style s) { Style = s; Tip = s.Tip; Outline = s.OutlineColor; }

        float atYaw = float.NaN, cosY, sinY, atFlip, cosF = 1, sinF;

        /// <summary>Cat space to world space, including the somersault. Pass dir = true for directions.</summary>
        public V3 World(V3 p, bool dir)
        {
            float f = p.A, u = p.B, s = p.C;
            if (Flip != 0)
            {
                if (Flip != atFlip) { atFlip = Flip; cosF = (float)Math.Cos(Flip); sinF = (float)Math.Sin(Flip); }
                float cf = dir ? 0 : (Pose[P.ChF] + Pose[P.RuF]) / 2, cu = dir ? 0 : 24, c = cosF, n = sinF;
                float df = f - cf, du = u - cu; f = cf + df * c - du * n; u = cu + df * n + du * c;
            }
            if (!dir) { u += Jump; f -= Back; }
            if (Yaw != atYaw) { atYaw = Yaw; cosY = (float)Math.Cos(Yaw); sinY = (float)Math.Sin(Yaw); }
            float cy = cosY, sy = sinY;
            return new V3(f * cy - s * sy + (dir ? 0 : Aside), u, f * sy + s * cy + (dir ? 0 : Down));
        }
        public PointF Screen(float f, float u, float s) { PointF p = Cam.Project(World(new V3(f, u, s), false)); return new PointF(p.X * Zoom, p.Y * Zoom); }
        public PointF HeadTop { get { return Screen(Pose[P.HdF], Pose[P.HdU] + 19, Pose[P.HdS]); } }
    }

    class CatRenderer
    {
        /// <summary>Canvas that holds every pose in every direction, and where the pointer sits in it (cat units).</summary>
        public const int UnitsW = 500, UnitsH = 406, OrgX = 250, OrgY = 226;

        // Colours of everything around him. His own are in Style.cs.
        static readonly Color Deep = Color.FromArgb(178, 82, 22);
        static readonly Color Ginger = Color.FromArgb(230, 134, 48);
        static readonly Color White = Color.FromArgb(255, 250, 241);
        static readonly Color Sticker = Color.FromArgb(250, 250, 246);
        static readonly Color Ink = Color.FromArgb(38, 22, 14);

        static PointF V(float x, float y) { return new PointF(x, y); }
        static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        static float Clamp(float v, float a, float b) { return v < a ? a : v > b ? b : v; }
        static float Sin(double a) { return (float)Math.Sin(a); }
        static float Cos(double a) { return (float)Math.Cos(a); }
        const float Rad = (float)(Math.PI / 180);
        static Color Mix(Color a, Color b, float t) { return Color.FromArgb((int)Lerp(a.R, b.R, t), (int)Lerp(a.G, b.G, t), (int)Lerp(a.B, b.B, t)); }
        static Color A(Color c, float a) { return Color.FromArgb((int)(Clamp(a, 0, 1) * 255), c); }
        static void Ell(Graphics g, Color c, float x, float y, float rx, float ry)
        {
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, x - rx, y - ry, rx * 2, ry * 2);
        }
        /// <summary>How the fur lies on a part: where it is anchored, its direction on screen, how far colours run, and lock size.</summary>
        static Flow Lie(Scene s, PointF at, float dx, float dy, float reach, float size)
        {
            Flow f = new Flow(); f.At = at; f.DX = dx; f.DY = dy; f.Reach = reach; f.Size = size; f.Sway = .022f * Sin(s.Time * 1.5 + size); f.Curl = .05f; return f;
        }
        static V3 Catmull(V3[] p, float t)
        {
            int n = p.Length - 1; float f = Clamp(t, 0, 1) * n; int i = Math.Min((int)f, n - 1); f -= i;
            V3 a = p[Math.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Math.Min(n, i + 2)]; float f2 = f * f, f3 = f2 * f;
            return (b * 2 + (c - a) * f + (a * 2 - b * 5 + c * 4 - d) * f2 + (b * 3 - a - c * 3 + d) * f3) * .5f;
        }
        static float Sample(float[] r, float t)
        {
            int n = r.Length - 1; float f = Clamp(t, 0, 1) * n; int i = Math.Min((int)f, n - 1); f -= i; f = f * f * (3 - 2 * f); return Lerp(r[i], r[i + 1], f);
        }

        // ---------- solids ----------
        /// <summary>A body part: a set of tapered round segments, already projected to the screen.</summary>
        class Part
        {
            public struct Seg { public PointF A, B; public float Ra, Rb; }
            public List<Seg> Segs = new List<Seg>(16); public float Depth; public Action<Canvas> Paint;
            public float Line; public PointF LineFrom, LineTo;

            public void Add(Scene s, V3 a, float ra, V3 b, float rb)
            {
                Seg g; g.A = Cam.Project(s.World(a, false)); g.B = Cam.Project(s.World(b, false)); g.Ra = ra; g.Rb = rb; Segs.Add(g);
            }
            public void Strand(Scene s, V3[] sp, float[] r, int n)
            {
                for (int i = 0; i < n; i++) { float t = i / (float)n, u = (i + 1) / (float)n; Add(s, Catmull(sp, t), Sample(r, t), Catmull(sp, u), Sample(r, u)); }
            }
            /// <summary>Outline of the part, optionally inflated. A ball is a circle from any angle, so this is exact.</summary>
            public void Outline(Canvas c, float grow)
            {
                foreach (Seg q in Segs) { float ra = q.Ra + grow, rb = q.Rb + grow; if (ra < .05f && rb < .05f) continue; c.Capsule(q.A.X, q.A.Y, Math.Max(ra, .05f), q.B.X, q.B.Y, Math.Max(rb, .05f)); }
            }
            public float Bottom() { float m = -999; foreach (Seg q in Segs) m = Math.Max(m, Math.Max(q.A.Y + q.Ra, q.B.Y + q.Rb)); return m; }
            public float Top() { float m = 999; foreach (Seg q in Segs) m = Math.Min(m, Math.Min(q.A.Y - q.Ra, q.B.Y - q.Rb)); return m; }
        }

        /// <summary>Paints markings on the surface of a ball, wrapped around it and hidden round the back.</summary>
        const float HeadK = .8f;   // small head on a big body, like the real one. Head details are written at size 1.
        class Ball
        {
            readonly Scene s; readonly V3 c; readonly float r, cy, sy, cp, sp, cr, sr; readonly PointF mid;
            public Ball(Scene s, V3 centre, float r, float yaw, float pitch, float roll)
            {
                this.s = s; c = centre; this.r = r; cy = Cos(yaw * Rad); sy = Sin(yaw * Rad); cp = Cos(pitch * Rad); sp = Sin(pitch * Rad); cr = Cos(roll * Rad); sr = Sin(roll * Rad); mid = Cam.Project(s.World(c, false));
            }
            /// <summary>Offset in head axes (forward, up, right) to cat space.</summary>
            public V3 Dir(V3 d)
            {
                float u = d.B * cr - d.C * sr, q = d.B * sr + d.C * cr, f = d.A * cp - u * sp; u = d.A * sp + u * cp; return new V3(f * cy - q * sy, u, f * sy + q * cy);
            }
            public V3 At(V3 offset) { return c + Dir(offset) * (HeadK * s.Big); }
            public PointF Pt(float y, float p, out float facing)
            {
                V3 n = s.World(Dir(new V3(Cos(p * Rad) * Cos(y * Rad), Sin(p * Rad), Cos(p * Rad) * Sin(y * Rad))), true);
                facing = Cam.Near(n); PointF o = Cam.Project(n);
                if (facing < 0) { float l = (float)Math.Sqrt(o.X * o.X + o.Y * o.Y); o = V(o.X / l, o.Y / l); }
                return V(mid.X + o.X * r, mid.Y + o.Y * r);
            }
            static readonly PointF[] Unit24 = MakeUnit(); [ThreadStatic] static PointF[] discBuf; static PointF[] disc { get { return discBuf ?? (discBuf = new PointF[24]); } }
            static PointF[] MakeUnit() { PointF[] u = new PointF[24]; for (int i = 0; i < 24; i++) u[i] = V(Cos(i * Math.PI / 12), Sin(i * Math.PI / 12)); return u; }
            public void Disc(Canvas g, Color col, float y, float p, float ry, float rp)
            {
                PointF[] v = disc; float f, best = -1;
                for (int i = 0; i < 24; i++) { v[i] = Pt(y + ry * Unit24[i].X, p + rp * Unit24[i].Y, out f); best = Math.Max(best, f); }
                if (best <= .02f) return; g.Begin(); g.Poly(v); g.Fill(col);
            }
            /// <summary>A curved stroke through (yaw, pitch) points.</summary>
            public void Stroke(Canvas g, Color col, float w, float y0, float p0, float y1, float p1, float y2, float p2)
            {
                List<PointF> v = new List<PointF>(); float f;
                for (int i = 0; i <= 8; i++) { float t = i / 8f, k = 1 - t; PointF q = Pt(k * k * y0 + 2 * k * t * y1 + t * t * y2, k * k * p0 + 2 * k * t * p1 + t * t * p2, out f); if (f > .06f) v.Add(q); }
                if (v.Count < 2) return; g.Begin(); g.Stroke(v.ToArray(), v.Count, w); g.Fill(col);
            }
        }

        // ---------- the cat ----------
        void DrawCat(Canvas g, Scene s)
        {
            float[] v = s.Pose; Skin skin = s.Style.Skin; float hk = HeadK * s.Big, fl = v[P.Fluff] * s.Style.Fluff, chR = v[P.ChR] * s.Style.Belly, ruR = v[P.RuR] * s.Style.Belly;
            V3 ch = new V3(v[P.ChF], v[P.ChU], v[P.ChS]), ru = new V3(v[P.RuF], v[P.RuU], v[P.RuS]), hd = new V3(v[P.HdF], v[P.HdU], v[P.HdS]);
            V3 mid = V3.Mix(ch, ru, .5f) + new V3(0, v[P.Arch], 0); V3[] spine = { ch, mid, ru }; float[] brad = { chR, (chR + ruR) * .52f, ruR };
            List<Part> parts = new List<Part>(); List<V3[]> bones = new List<V3[]>();

            // Body: egg-shaped trunk plus a thick neck so the head flows straight into it. It is two halves, because
            // facing away his rump can be nearer to us than his head while his neck and chest never are.
            float headNear = Cam.Near(s.World(hd, false)); bool headUp = hd.B > Math.Max(ch.B, ru.B) + 6;
            Part fore = new Part(), rear = new Part(); const int bn = 6;
            for (int i = 0; i < bn; i++) { float t = i / (float)bn, u = (i + 1f) / bn; (i < bn / 2 ? fore : rear).Add(s, Catmull(spine, t), Sample(brad, t), Catmull(spine, u), Sample(brad, u)); }
            fore.Add(s, ch, chR * .92f, V3.Mix(ch, hd, .62f), 11);
            V3 back = (ru - ch).Unit;
            for (int i = -1; i <= 1; i += 2)   // fluffy hips; kept above the legs, or from behind they read as extra ones
                rear.Add(s, ru + new V3(back.A * 2, 1, i * 5), 9.5f, ru + new V3(back.A * 5 * fl, -1, i * 11 * fl), 4);
            Pelt pelt = new Pelt(s, spine, brad, back);
            for (int i = 0; i < 16; i++)   // locks that break the outline: swept back along his sides, hanging off his belly
            {
                int row = i / 4; float sd = i % 2 == 0 ? 1 : -1, a = i % 4 < 2 ? 48 : 100, t = .06f + row * .27f + (i % 4 < 2 ? .1f : 0), r = Sample(brad, Math.Min(t, 1)), sway = 2.5f * Sin(s.Time * 1.6 + i * 1.3); V3 n;
                V3 root = pelt.At(t, a * sd, .62f, out n), tip = pelt.At(t + pelt.Unit * 12, (a + 12 + sway) * sd, (a > 90 ? 1.3f : 1.12f) * (.8f + .2f * fl), out n); tip.B = Math.Max(tip.B, Math.Max(2.5f, root.B - r * .5f));
                (t < .5f ? fore : rear).Add(s, root, r * .42f, tip, .8f);
            }
            fore.Depth = Math.Min(Cam.Near(s.World(ch, false)), headNear - .2f); rear.Depth = Cam.Near(s.World(ru, false)); if (headUp) rear.Depth = Math.Min(rear.Depth, headNear - .1f);
            float top = Math.Min(fore.Top(), rear.Top()), bot = Math.Max(fore.Bottom(), rear.Bottom());
            if (fore.Depth < headNear && headNear < rear.Depth) rear.Line = .38f;   // keep his rump readable against his head
            PointF tb = Cam.Project(s.World(back, true)), mid2 = Cam.Project(s.World(mid, false));
            fore.Paint = rear.Paint = gr => gr.Fill(skin.Coat, V(0, top - 1), V(0, bot + 1), Lie(s, mid2, tb.X * .8f, 1 + tb.Y * .5f, .26f, 46));   // both halves share one gradient, so there is no seam
            parts.Add(fore); parts.Add(rear);

            // chest ruff: the lion bit. Tucks away when the head goes down.
            float rk = Clamp((hd.B - ch.B - 4) / 12, 0, 1) * (.75f + .25f * fl);
            if (rk > .15f)
            {
                Part ruff = new Part(); V3 rf = V3.Mix(ch, hd, .3f) + new V3(7, 0, 0);
                ruff.Add(s, rf + new V3(0, 4, 0), 11 * rk, rf + new V3(4, -5, 0), 9.5f * rk);
                for (int i = -2; i <= 2; i++) ruff.Add(s, rf + new V3(3.5f, -3, i * 3.4f), 5.5f * rk, rf + new V3(5.5f - Math.Abs(i), -4 - (i == 0 ? 14 : i % 2 != 0 ? 10.5f : 6) * rk, i * 5.4f + Sin(s.Time * 1.6 + i)), .8f);
                // over the chest when seen from the front, never over the head
                ruff.Depth = s.World(new V3(1, 0, 0), true).C > -.25f ? Math.Min(Math.Max(fore.Depth, headUp ? rear.Depth : fore.Depth) + .05f, headNear - .05f) : fore.Depth - 6; float rt = ruff.Top(), rb = ruff.Bottom();
                PointF rc = Cam.Project(s.World(rf, false)); ruff.Paint = gr => gr.Fill(skin.Ruff, V(0, rt), V(0, rb), Lie(s, rc, 0, 1, .22f, 30));
                parts.Add(ruff);
            }

            // legs
            int[] paws = { P.FR, P.FL, P.HR, P.HL };
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2; float sd = i % 2 == 0 ? 1 : -1; int q = paws[i]; V3 paw = new V3(v[q], v[q + 1], v[q + 2]);
                V3 hip = front ? ch + new V3(1, -5, sd * 6) : ru + new V3(0, -4, sd * 7.5f);
                V3 knee = V3.Mix(hip, paw, .5f) + new V3(front ? 1 : 4.5f, front ? 0 : 1, sd * .5f), hock = V3.Mix(knee, paw, front ? .6f : .55f) + new V3(front ? -.8f : -4.5f, 0, 0), toe = paw + new V3(3, -.3f, 0);
                bool across = front && paw.C * sd < -9; if (across) { hip = hip + new V3(1, -5, sd * 3); knee = V3.Mix(hip, paw, .42f) + new V3(9, -7, 0); hock = V3.Mix(knee, paw, .55f) + new V3(2, -2, 0); }   // reaching over to his other side, elbow low
                Part leg = new Part(); leg.Strand(s, new V3[] { hip, knee, hock, paw }, front ? new float[] { 7.2f, 5.8f, 4.7f, 4.6f } : new float[] { 10, 7.6f, 4.8f, 4.7f }, 6); leg.Add(s, paw, 5, toe, 4.8f);
                leg.Depth = Cam.Near(s.World(hip, false)) + (front ? 1 : 0); if (front && paw.B > 24 && Math.Abs(paw.C) < 12 && s.World(new V3(1, 0, 0), true).C > -.2f) leg.Depth = 900; else if (across) leg.Depth = headNear - .01f; else if (front) leg.Depth = Math.Min(leg.Depth, headNear - .02f);   // washing: paw goes in front of the face
                PointF a = Cam.Project(s.World(hip, false)), b2 = Cam.Project(s.World(toe, false)), b0 = V(b2.X, b2.Y + 4.8f), a0 = V(a.X - (b0.X - a.X) * .6f, a.Y - (b0.Y - a.Y) * .6f);
                bool far = Cam.Near(s.World(new V3(0, 0, sd), true)) < -.25f;   // legs on the other side sit in his own shade
                if (far && leg.Depth < 900) leg.Depth = Math.Min(leg.Depth, (front ? fore : rear).Depth - .05f);   // and behind his body
                leg.Line = .4f; leg.LineFrom = a; leg.LineTo = b0;
                leg.Paint = gr => gr.Fill(far ? skin.FarLeg : skin.Leg, a0, b0, Lie(s, a, b0.X - a.X, b0.Y - a.Y, .13f, front ? 40 : 50));
                parts.Add(leg); bones.Add(new V3[] { hip, knee, paw });
            }

            // tail: a big plume, white at the end
            const int tn = 7; V3[] tail = new V3[tn]; tail[0] = ru + new V3(back.A, back.B * .3f + .25f, back.C) * (ruR * .75f); float seg = v[P.TailL] / (tn - 1);
            for (int i = 1; i < tn; i++)
            {
                float u = i / (float)(tn - 1), e = (v[P.TailE] + v[P.TailEc] * u + s.TailBend * u) * Rad, y = (180 + v[P.TailY] + v[P.TailYc] * u + v[P.TailW] * u * Sin(s.TailPhase - u * 2.4)) * Rad;
                tail[i] = tail[i - 1] + new V3(Cos(e) * Cos(y), Sin(e), Cos(e) * Sin(y)) * seg; tail[i].B = Math.Max(tail[i].B, 5);
            }
            Part plume = new Part(); float[] trad = { 5.5f, 7.6f * fl, 9.8f * fl, 10 * fl, 6.6f * fl, 1.2f }; plume.Strand(s, tail, trad, 9);
            for (int i = 0; i < 10; i++)   // brush of tufts, opening up towards the tip
            {
                float t = .26f + .064f * i, open = 2.4f + 3.6f * t + 1.6f * Sin(s.Time * 1.9 + i * 1.1); V3 c = Catmull(tail, t), d = (Catmull(tail, t + .04f) - Catmull(tail, t - .04f)).Unit; float r = Sample(trad, t), sd = i % 2 == 0 ? 1 : -1;
                PointF pd = Cam.Project(s.World(d, true)), n = V(-pd.Y * sd, pd.X * sd), pc = Cam.Project(s.World(c, false));
                Part.Seg q; q.A = V(pc.X + n.X * r * .35f, pc.Y + n.Y * r * .35f); q.Ra = r * .62f; q.B = V(pc.X + n.X * (r + open * fl) + pd.X * 11, pc.Y + n.Y * (r + open * fl) + pd.Y * 11); q.Rb = .7f; plume.Segs.Add(q);
            }
            plume.Depth = Cam.Near(s.World(Catmull(tail, .35f), false)); plume.Line = .3f; plume.LineFrom = Cam.Project(s.World(tail[0], false)); plume.LineTo = Cam.Project(s.World(tail[2], false));
            PointF t0 = Cam.Project(s.World(tail[0], false)), t1 = Cam.Project(s.World(tail[tn - 1], false)), tm = Cam.Project(s.World(tail[4], false));
            if (Math.Abs(t1.X - t0.X) + Math.Abs(t1.Y - t0.Y) < Math.Abs(tm.X - t0.X) + Math.Abs(tm.Y - t0.Y)) t1 = tm;   // curled round: aim the gradient at the far end
            PointF p0 = V(t0.X * 2 - t1.X, t0.Y * 2 - t1.Y), p1 = V(t1.X * 1.15f - t0.X * .15f, t1.Y * 1.15f - t0.Y * .15f); plume.Paint = gr => gr.Fill(skin.Plume, p0, p1, Lie(s, t0, t1.X - t0.X, t1.Y - t0.Y, .11f, 60));
            parts.Add(plume);

            // head
            Ball face = new Ball(s, hd, 16.5f * hk, v[P.HdYaw], v[P.HdPitch], v[P.HdRoll]); Part head = new Part();
            head.Add(s, face.At(new V3(0, 0, -2.6f)), 16.2f * hk, face.At(new V3(0, 0, 2.6f)), 16.2f * hk); head.Add(s, face.At(new V3(2, -4, -6)), 12.8f * hk, face.At(new V3(2, -4, 6)), 12.8f * hk);
            V3[] tips = new V3[2];
            for (int i = 0; i < 2; i++)
            {
                float sd = i == 0 ? -1 : 1, fold = v[i == 0 ? P.EarL : P.EarR] * Rad; V3 root = EarRoot(sd);
                V3 up = new V3(-.18f - .5f * Sin(fold), Cos(fold), sd * (.36f + Sin(fold))).Unit; tips[i] = root + up * 15.5f;
                head.Add(s, face.At(root), 8 * hk, face.At(tips[i]), 1.7f * hk);
                for (int k = 0; k < 2; k++) head.Add(s, face.At(new V3(0, -4 - k * 4.5f, sd * 11)), 5 * hk, face.At(new V3(-2.5f, -8.5f - k * 6, sd * (22 - k * 4) * (.8f + .2f * fl))), .7f);   // cheek ruffs
            }
            head.Depth = headNear; head.Line = .56f; head.LineFrom = V(0, 0); head.LineTo = V(0, 0);
            float ht = head.Top(), hb = head.Bottom(); PointF hc = Cam.Project(s.World(hd, false));
            head.Paint = gr => { gr.Fill(skin.Head, V(0, ht), V(0, hb), Lie(s, hc, 0, 1, .2f, 38)); PaintFace(gr, s, face, tips); };
            parts.Add(head);
            bones.Add(new V3[] { hd, ch, mid, ru, tail[0] }); bones.Add(tail);

            parts.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            if (s.Outline.A > 0) foreach (Part p in parts) { g.Begin(); p.Outline(g, 2.7f); g.Fill(s.Outline); }   // die-cut border
            g.ClearMask(); foreach (Part p in parts) { g.Begin(); p.Outline(g, -.7f); g.AddMask(); }
            foreach (Part p in parts)
            {
                if (p.Line > 0)   // one thin contour where a part overlaps the rest, fading out where it joins
                {
                    g.Begin(); p.Outline(g, .95f); if (p.LineFrom != p.LineTo) g.Fill(skin.Line, p.LineFrom, p.LineTo, true); else g.Fill(A(skin.Deep, p.Line), true);
                }
                g.Begin(); p.Outline(g, 0); p.Paint(g);
            }
            if (s.Bones) DrawBones(g.Gdi(0, 0, 130, 130), s, bones);
        }

        /// <summary>The coat as a surface: t runs from chest (0) to rump (1) and on round the back, a is degrees away from the spine.</summary>
        class Pelt
        {
            readonly Scene s; readonly V3[] spine; readonly float[] rad; readonly V3 back; public readonly float Unit;
            public Pelt(Scene s, V3[] spine, float[] rad, V3 back) { this.s = s; this.spine = spine; this.rad = rad; this.back = back; Unit = 1 / Math.Max(24, (spine[2] - spine[0]).Len); }
            public V3 At(float t, float a, float k, out V3 n)
            {
                float u = Clamp(t, 0, 1), over = Clamp((t - 1) / Unit / rad[2], 0, 1.5f); V3 d = back;
                V3 up = new V3(d.B * -Math.Sign(d.A), Math.Abs(d.A) + Math.Abs(d.C), 0).Unit, side = new V3(-d.C, 0, d.A).Unit; if (side.C < 0) side = side * -1;
                n = up * Cos(a * Rad) + side * Sin(a * Rad); if (over > 0) n = n * Cos(over) + d * Sin(over);
                return Catmull(spine, u) + n * (Sample(rad, u) * k);
            }
        }
        static V3 EarRoot(float sd) { return new V3(-1, 9.3f, sd * 9.8f); }

        static void PaintFace(Canvas g, Scene s, Ball f, V3[] tips)
        {
            float[] v = s.Pose; Skin skin = s.Style.Skin;
            for (int i = 0; i < 2; i++)   // inner ear, only seen from the front
            {
                float sd = i == 0 ? -1 : 1; V3 n = s.World(f.Dir(new V3(1, .1f, sd * .25f)), true); if (Cam.Near(n) < .05f) continue;
                V3 root = EarRoot(sd), a = root + new V3(5.2f, 3.5f, -4), b = root + new V3(4.4f, 2.5f, 4.2f), c = V3.Mix(root, tips[i], .8f) + new V3(1.6f, 0, 0);
                g.Begin(); g.Poly(new PointF[] { Cam.Project(s.World(f.At(a), false)), Cam.Project(s.World(f.At(c), false)), Cam.Project(s.World(f.At(b), false)) }); g.Fill(skin.Ear);
            }
            for (int i = -1; i <= 1; i++) f.Stroke(g, A(skin.Deep, .5f), 1.9f, i * 26, i == 0 ? 62 : 54, i * 20, 46, i * 13, i == 0 ? 27 : 33);   // tabby M
            f.Disc(g, A(skin.Cream, .4f), 0, -21, 38, 24); f.Disc(g, A(skin.Cream, .65f), 0, -23, 32, 20); f.Disc(g, skin.White, 0, -25, 26, 16);
            f.Disc(g, A(skin.Cream, .8f), 0, 2, 4.2f, 16);
            float open = v[P.Mouth];
            if (open > .08f) { f.Disc(g, Color.FromArgb(120, 36, 34), 0, -26 - open * 4, 9, 9 * open); f.Disc(g, Color.FromArgb(240, 128, 126), 0, -28 - open * 7, 6.5f, 4 * open); }
            if (v[P.Tongue] > .1f) f.Disc(g, Color.FromArgb(240, 128, 126), 2, -25, 5, 6 * v[P.Tongue]);
            f.Disc(g, skin.Nose, 0, -12.5f, 5.2f, 3.6f);

            float brow = Math.Abs(s.Brow);
            if (brow > .1f && v[P.Mouth] < .08f) f.Stroke(g, A(Ink, brow), 1.7f, -8, -25, 0, -20, 8, -25);   // corners down
            for (int sd = -1; sd <= 1; sd += 2)
            {
                bool up = sd * s.Brow > 0;
                if (brow > .1f) { if (up) f.Stroke(g, A(Ink, brow), 2.6f, sd * 9, 25 + 5 * brow, sd * 24, 30 + 19 * brow, sd * 42, 23 + 5 * brow); else f.Stroke(g, A(Ink, brow), 2.6f, sd * 8, 19, sd * 24, 23, sd * 41, 22); }
                float y = sd * 25.5f, p = 5, e = (up ? 1 + .15f * brow : 1 - .38f * brow) * v[P.Eye] * (sd > 0 ? 1 - Clamp(v[P.Wink], 0, 1) : 1); bool happy = v[P.Happy] > .5f || (sd > 0 && v[P.Wink] > .5f);
                if (happy) { f.Stroke(g, skin.Closed, 2, y - 13, p - 4, y, p + 14, y + 13, p - 4); continue; }
                if (e < .22f) { f.Stroke(g, skin.Closed, 2, y - 13, p + 1, y, p - 9, y + 13, p + 1); continue; }
                e = Math.Min(e, 1.12f); float r = 16.5f;   // a gold ring around a big dark pupil
                f.Disc(g, Ink, y, p, r, r * e); f.Disc(g, s.Style.Eye, y, p, r - 2.4f, (r - 2.4f) * e);
                float size = Clamp(v[P.Pupil], Pupils.Medium, Pupils.Max), k = 9.6f * size, room = Math.Min(1.9f, 14.1f - k), px = y + v[P.LookX] * room, pp = p - v[P.LookY] * room * e;
                f.Disc(g, Ink, px, pp, k, k * e);
                float shine = Clamp((size - Pupils.SparkleFrom) / (Pupils.Max - .02f - Pupils.SparkleFrom), 0, 1);   // sparkles belong to the very biggest pupils only
                shine *= 1 - Math.Min(1, brow * 1.05f);   // no twinkle while he is judging
                if (shine > 0) { f.Disc(g, A(Color.White, .97f * shine), px - 4.4f, pp + 5 * e, 3.9f, 3.9f * e); f.Disc(g, A(Color.White, .9f * shine), px + 4.6f, pp - 4.6f * e, 1.9f, 1.9f * e); }
            }
        }

        static void DrawBones(Graphics g, Scene s, List<V3[]> bones)
        {
            Color line = Color.FromArgb(18, 66, 79);
            using (Pen o = new Pen(A(Color.White, .9f), 3)) using (Pen k = new Pen(line, 1.4f))
                foreach (V3[] c in bones)
                {
                    PointF[] p = Array.ConvertAll(c, q => Cam.Project(s.World(q, false))); g.DrawLines(o, p); g.DrawLines(k, p);
                    foreach (PointF q in p) { Ell(g, Color.White, q.X, q.Y, 2.1f, 2.1f); Ell(g, line, q.X, q.Y, 1.25f, 1.25f); }
                }
        }

        /// <summary>The skeleton again, squashed onto the floor away from the light.</summary>
        static void DrawShadow(Canvas g, Scene s)
        {
            float[] v = s.Pose; List<V3> b = new List<V3>(); List<float> r = new List<float>();
            Action<float, float, float, float> add = (f, u, q, rr) => { b.Add(s.World(new V3(f, u, q), false)); r.Add(rr); };
            add(v[P.HdF], v[P.HdU], v[P.HdS], 11);
            for (int i = 0; i <= 3; i++) { float t = i / 3f; add(Lerp(v[P.ChF], v[P.RuF], t), Lerp(v[P.ChU], v[P.RuU], t), Lerp(v[P.ChS], v[P.RuS], t), Lerp(v[P.ChR], v[P.RuR], t) * s.Style.Belly); }
            foreach (int q in new int[] { P.FR, P.FL, P.HR, P.HL }) add(v[q], v[q + 1] - 3, v[q + 2], 5.5f);
            for (int layer = 0; layer < 7; layer++)
            {
                g.Begin();
                for (int i = 0; i < b.Count; i++) { float q = Math.Max(1, r[i] + 5 - layer * 1.9f); g.Ellipse(b[i].A + b[i].B * .34f, b[i].C * Cam.SinP + b[i].B * .06f + 1, q, q * Cam.SinP); }
                g.Fill(Color.FromArgb(10, 25, 20, 20));
            }
        }

        public void Draw(Canvas c, Scene s, float cx, float cy, float scale)
        {
            c.OX = cx; c.OY = cy; c.Scale = scale * s.Zoom; DrawShadow(c, s); c.Scale = scale;
            foreach (Particle p in s.Particles) if (p.Kind == Fx.Ripple) DrawParticle(c.Gdi(p.X, p.Y, p.Size + 4, p.Size * .42f + 4), p, s.Style.Skin);
            float real = 1 / s.Style.Size, ballF = s.BallF - (s.Tip == "arrow" ? s.Back + (s.Kind == CursorKind.Wait ? 12 * real : 0) : 0);   // real: the pointer keeps its size however big he is
            PointF ball = Cam.Project(new V3(Cos(s.Yaw) * ballF, s.BallU + 7, Sin(s.Yaw) * ballF)); bool ballFront = Math.Sin(s.Yaw) > -.2;
            if (s.BallAlpha > .02f && !ballFront) DrawBall(c.Gdi(ball.X, ball.Y, 11, 11), s.Outline, ball.X, ball.Y, 7, s.BallRot, s.BallAlpha);
            bool held = s.Lens > 0 && s.Solid > .99f; if (held) DrawHandle(c, s, real);   // his paw closes over it
            c.Scale = scale * s.Zoom; DrawCat(c, s); c.Scale = scale;
            if (s.BallAlpha > .02f && ballFront) DrawBall(c.Gdi(ball.X, ball.Y, 11, 11), s.Outline, ball.X, ball.Y, 7, s.BallRot, s.BallAlpha);
            foreach (Particle p in s.Particles) if (p.Kind != Fx.Ripple) DrawParticle(c.Gdi(p.X, p.Y, 15 * p.Size, 15 * p.Size), p, s.Style.Skin);
            if (s.Solid < .99f) c.Fade(s.Solid); if (s.Lens > 0) { if (!held) DrawHandle(c, s, real); DrawLens(c, s, real * Math.Min(1.3f, s.Lens)); }
            bool full = s.Tip == "arrow"; float k = full ? real : 1; if (full && s.Kind == CursorKind.Hand) DrawHand(c, real); else if (full && s.Kind != CursorKind.Wait && s.Kind != CursorKind.Custom && !Glyph(s.Kind)) DrawArrow(c, real);
            if (s.Kind != CursorKind.Arrow) { Graphics g = c.Gdi(5 * k, 5 * k, 25 * k, 25 * k); if (full) g.ScaleTransform(k, k); DrawHotspot(g, s); }
            if (s.Tip == "dot" && s.Kind != CursorKind.Custom && !Glyph(s.Kind)) { c.Begin(); c.Ellipse(0, 0, 2.5f, 2.5f); c.Fill(Sticker); c.Begin(); c.Ellipse(0, 0, 1.4f, 1.4f); c.Fill(Ink); }
            if (s.VolAlpha > .02f) DrawVolume(c, s);
        }
        // The pointer itself: tip at 0,0 and the size Windows draws its own, dark with a light edge so it stands out on him and on any page.
        static readonly PointF[] Arrow = { V(0, 0), V(0, 18.5f), V(4.3f, 14.6f), V(7.2f, 21.2f), V(10.4f, 19.8f), V(7.5f, 13.3f), V(13.3f, 12.9f), V(0, 0) };
        static void DrawArrow(Canvas c, float k)
        {
            PointF[] p = new PointF[Arrow.Length]; for (int i = 0; i < p.Length; i++) p[i] = V(Arrow[i].X * k, Arrow[i].Y * k);
            c.Begin(); for (int i = 0; i < p.Length - 1; i++) c.Capsule(p[i].X + .6f * k, p[i].Y + 1.2f * k, 2.2f * k, p[i + 1].X + .6f * k, p[i + 1].Y + 1.2f * k, 2.2f * k); c.Fill(Color.FromArgb(60, 25, 20, 20));
            c.Begin(); c.Stroke(p, p.Length, 3.2f * k); c.Fill(Color.White); c.Begin(); c.Poly(p); c.Fill(Ink);
        }
        // The link hand, fingertip at 0,0: x, y, radius of both ends of each rounded piece (finger, three knuckles, palm, thumb).
        static readonly float[] HandParts = { 0,2.2f,2.2f,0,13,2.2f,  4.2f,8.9f,2.1f,4.2f,14,2.1f,  8.2f,9.8f,2,8.2f,14,2,  11.9f,11,1.8f,11.9f,15,1.8f,  1.2f,15,3.4f,10.2f,15.2f,3.5f,  2.6f,18,3.6f,9,18,3.7f,  -4.6f,12.2f,1.8f,1,17.5f,2.6f };
        static void HandShape(Canvas c, float k, float grow, float dx, float dy)
        {
            float[] h = HandParts; c.Begin(); for (int i = 0; i < h.Length; i += 6) c.Capsule((h[i] + dx) * k, (h[i + 1] + dy) * k, (h[i + 2] + grow) * k, (h[i + 3] + dx) * k, (h[i + 4] + dy) * k, (h[i + 5] + grow) * k);
        }
        static void DrawHand(Canvas c, float k)
        {
            HandShape(c, k, 2, .6f, 1.2f); c.Fill(Color.FromArgb(60, 25, 20, 20)); HandShape(c, k, 1.5f, 0, 0); c.Fill(Color.White); HandShape(c, k, 0, 0, 0); c.Fill(Ink);
            c.Begin(); for (int i = 0; i < 3; i++) { float x = 2.1f + i * 4; c.Capsule(x * k, (9.5f + i) * k, .4f * k, x * k, 14.2f * k, .4f * k); } c.Fill(Color.White);
        }
        const float LensR = 13;
        static void DrawHandle(Canvas c, Scene s, float k)
        {
            float x = s.Grip.X, y = s.Grip.Y, l = (float)Math.Sqrt(x * x + y * y) + .01f, on = Math.Min(1, s.Lens), a = (LensR + 1) * k * on, n = Math.Max(l, (LensR + 13) * k) * on; x /= l; y /= l;
            c.Begin(); c.Capsule(x * a, y * a, 4.4f * k, x * n, y * n, 5.4f * k); c.Fill(Sticker); c.Begin(); c.Capsule(x * a, y * a, 2.8f * k, x * n, y * n, 3.8f * k); c.Fill(Ink);
            float m = a + (n - a) * .3f; c.Begin(); c.Capsule(x * m, y * m, 1.9f * k, x * n, y * n, 2.5f * k); c.Fill(Deep);
        }
        static readonly Color Ice = Color.FromArgb(196, 238, 250), Sky = Color.FromArgb(104, 200, 236), Sea = Color.FromArgb(38, 142, 204), Navy = Color.FromArgb(18, 92, 158);
        /// <summary>
        /// The zoom pointer: a diamond under his glass, and the gleam on it is the plus or the minus. Its middle is the exact click point.
        /// </summary>
        static void DrawLens(Canvas c, Scene s, float k)
        {
            float cos = Cos(s.Turn), w = Math.Abs(cos), r = LensR * k; bool plus = cos > 0;   // turned over like a coin, so the glass gets narrow halfway
            Action<Color, float, float, float, float> oval = (col, x, y, rx, ry) => { c.Begin(); c.Ellipse(x, y, rx, ry); c.Fill(col); };
            oval(Color.FromArgb(60, 25, 20, 20), .6f * k, 1.4f * k, r * w + 3 * k, r + 3 * k); oval(Sticker, 0, 0, r * w + 3 * k, r + 3 * k); oval(Ink, 0, 0, r * w + 1.6f * k, r + 1.6f * k); if (w < .1f) return;
            oval(Color.FromArgb(240, 248, 250), 0, 0, r * w, r); float g = k * (plus ? 1 : .86f) * Clamp(s.Zoom / (plus ? 1.12f : .76f), .82f, 1.12f);   // closer: a bigger stone
            Action<Color, float[]> facet = (col, p) => { PointF[] v = new PointF[p.Length / 2]; for (int i = 0; i < v.Length; i++) v[i] = V(p[i * 2] * g * w, p[i * 2 + 1] * g); c.Begin(); c.Poly(v); c.Fill(col); };
            facet(Navy, new float[] { -7.2f, -8.6f, 7.2f, -8.6f, 12.2f, -2.6f, 0, 11.6f, -12.2f, -2.6f }); facet(Sky, new float[] { -6.7f, -7.6f, 6.7f, -7.6f, 10.8f, -2.6f, -10.8f, -2.6f });
            facet(Ice, new float[] { -6.7f, -7.6f, -2, -7.6f, -5.4f, -2.6f, -10.8f, -2.6f }); facet(Sea, new float[] { 2, -7.6f, 6.7f, -7.6f, 10.8f, -2.6f, 5.4f, -2.6f });
            facet(Sky, new float[] { -10.8f, -2.2f, -5.4f, -2.2f, 0, 10.2f }); facet(Sea, new float[] { -5.4f, -2.2f, 5.4f, -2.2f, 0, 10.2f }); facet(Navy, new float[] { 5.4f, -2.2f, 10.8f, -2.2f, 0, 10.2f });
            float b = 4.6f * k;
            for (int i = 0; i < 2; i++) { float t = (i == 0 ? 2.5f : 1.4f) * k, tw = t * (.4f + .6f * w); c.Begin(); c.Capsule(-b * w, 0, t, b * w, 0, t); if (plus) c.Capsule(0, -b, tw, 0, b, tw); c.Fill(i == 0 ? Ink : Color.White); }
            PointF[] a = new PointF[6]; for (int i = 0; i < 6; i++) { double d = (200 + i * 11) * Rad; a[i] = V(Cos(d) * (r - 1.9f * k) * w, Sin(d) * (r - 1.9f * k)); } c.Begin(); c.Stroke(a, 6, 1.7f * k); c.Fill(Color.FromArgb(230, 255, 255, 255));   // light on the glass
        }
        static bool Glyph(CursorKind k) { return k == CursorKind.IBeam || k == CursorKind.Cross || k == CursorKind.No || k == CursorKind.Pen || k == CursorKind.Up || k == CursorKind.ZoomIn || k == CursorKind.ZoomOut || (k >= CursorKind.SizeNS && k <= CursorKind.SizeAll); }

        // The marbled blue ball from the photo.
        static void DrawBall(Graphics g, Color edge, float x, float y, float r, float rot, float a)
        {
            Ell(g, Color.FromArgb((int)(a * 35), 30, 20, 15), x + 1, y + r, r * .95f, 2);
            if (edge.A > 0) Ell(g, A(edge, a), x, y, r + 1.8f, r + 1.8f); Ell(g, A(Color.FromArgb(92, 178, 200), a), x, y, r, r);
            GraphicsState st = g.Save();
            using (GraphicsPath c = new GraphicsPath())
            {
                c.AddEllipse(x - r, y - r, r * 2, r * 2); g.SetClip(c, CombineMode.Intersect);
                g.TranslateTransform(x, y); g.RotateTransform(rot);
                using (Pen p = new Pen(A(White, a * .95f), 2.4f)) { g.DrawBezier(p, -r, -2, -3, -r, 2, 5, r, -1); g.DrawBezier(p, -r, 5, -2, 1, 2, r + 3, r, 4); }
                using (Pen p = new Pen(A(Color.FromArgb(40, 118, 150), a), 1.6f)) { g.DrawBezier(p, -4, -r, 1, -4, 3, -1, r, -5); g.DrawBezier(p, -r, 1, -2, 0, 0, 3, 3, r); }
            }
            g.Restore(st); Ell(g, A(Color.White, a * .7f), x - 2.6f, y - 3, 1.7f, 1.3f);
        }

        static void DrawParticle(Graphics g, Particle p, Skin skin)
        {
            float t = p.Age / p.Life; if (t < 0 || t > 1) return; float a = t < .15f && p.Kind != Fx.Spark && p.Kind != Fx.Ripple ? t / .15f : Clamp((1 - t) * 1.8f, 0, 1);
            GraphicsState st = g.Save(); g.TranslateTransform(p.X, p.Y);
            if (p.Kind == Fx.Ripple)
            {
                float r = Math.Max(.01f, p.Size * (p.Rot != 0 ? (1 - t) * (1 - t) : 1 - (1 - t) * (1 - t)));   // turned round, it closes in on the pointer; GDI+ throws on a ring next to nothing wide
                Ell(g, Color.FromArgb((int)(a * 26), 60, 50, 45), 0, 0, r, r * .42f);
                using (Pen w = new Pen(A(Color.White, a * .75f), 1.6f)) g.DrawEllipse(w, -r, -r * .42f, r * 2, r * .84f);
                using (Pen w = new Pen(A(Deep, a * .3f), .7f)) g.DrawEllipse(w, -r - 1, -r * .42f - 1, r * 2 + 2, r * .84f + 2);
                g.Restore(st); return;
            }
            g.RotateTransform(p.Rot); g.ScaleTransform(p.Size, p.Size);
            using (GraphicsPath gp = new GraphicsPath(FillMode.Winding))
            {
                Color fill = Ink;
                switch (p.Kind)
                {
                    case Fx.Spark: { float l = 6 * (1 - t * .5f); gp.AddLine(0, 0, l, 0); using (Pen o = new Pen(A(Sticker, a), 4.6f)) using (Pen k = new Pen(A(Ink, a), 2.3f)) { o.StartCap = o.EndCap = k.StartCap = k.EndCap = LineCap.Round; g.DrawPath(o, gp); g.DrawPath(k, gp); } g.Restore(st); return; }
                    case Fx.Chevron: { gp.AddLines(new PointF[] { V(-5, 2.5f), V(0, -2.5f), V(5, 2.5f) }); using (Pen o = new Pen(A(Sticker, a), 5)) using (Pen k = new Pen(A(Ginger, a), 2.6f)) { o.LineJoin = k.LineJoin = LineJoin.Round; o.StartCap = o.EndCap = k.StartCap = k.EndCap = LineCap.Round; g.DrawPath(o, gp); g.DrawPath(k, gp); } g.Restore(st); return; }
                    case Fx.Plus: case Fx.Minus: { gp.AddLine(-4, 0, 4, 0); if (p.Kind == Fx.Plus) { gp.StartFigure(); gp.AddLine(0, -4, 0, 4); } using (Pen o = new Pen(A(Sticker, a), 5.4f)) using (Pen k = new Pen(A(Ginger, a), 2.8f)) { o.StartCap = o.EndCap = k.StartCap = k.EndCap = LineCap.Round; g.DrawPath(o, gp); g.DrawPath(k, gp); } g.Restore(st); return; }
                    case Fx.Heart: gp.AddBezier(0, 6, -11, -1, -5.5f, -9, 0, -3.4f); gp.AddBezier(0, -3.4f, 5.5f, -9, 11, -1, 0, 6); fill = Color.FromArgb(236, 92, 96); break;
                    case Fx.Note: gp.AddEllipse(-5, 2, 6, 4.6f); gp.AddRectangle(new RectangleF(-.6f, -8, 1.6f, 12)); gp.AddBezier(1, -8, 2, -4, 6, -5, 5, -.5f); gp.AddBezier(5, -.5f, 5, -3, 2, -3, 1, -4); break;
                    case Fx.Zed: gp.AddPolygon(new PointF[] { V(-4, -4.5f), V(4, -4.5f), V(4, -2.4f), V(-.9f, 2.4f), V(4, 2.4f), V(4, 4.5f), V(-4, 4.5f), V(-4, 2.4f), V(.9f, -2.4f), V(-4, -2.4f) }); fill = Color.FromArgb(110, 130, 190); break;
                    case Fx.Exclaim: gp.AddPolygon(new PointF[] { V(-2, -9), V(2, -9), V(1.1f, 1), V(-1.1f, 1) }); gp.AddEllipse(-1.7f, 3, 3.4f, 3.4f); fill = Deep; break;
                    case Fx.Puff: gp.AddBezier(-4, 0, -1, -3, 2, -2, 5, 1); gp.AddBezier(5, 1, 1, 0, -1, 0, -4, 0); fill = skin.Honey; break;
                }
                using (Pen o = new Pen(A(Sticker, a), 3.2f)) { o.LineJoin = LineJoin.Round; g.DrawPath(o, gp); }
                using (SolidBrush b = new SolidBrush(A(fill, a))) g.FillPath(b, gp);
            }
            g.Restore(st);
        }

        static void Solid(Graphics g, GraphicsPath p, Color c)
        {
            using (Pen o = new Pen(Sticker, 3.2f)) { o.LineJoin = LineJoin.Round; g.DrawPath(o, p); } using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }
        /// <summary>The busy ring: one turn a second.</summary>
        static void Spinner(Graphics g, float x, float y, float r, float w, float time)
        {
            float at = time % 1 * 360; using (Pen o = new Pen(Sticker, w + 2.8f)) using (Pen k = new Pen(Color.FromArgb(222, 208, 192), w)) using (Pen a = new Pen(Ginger, w))
            { a.StartCap = a.EndCap = LineCap.Round; g.DrawEllipse(o, x - r, y - r, r * 2, r * 2); g.DrawEllipse(k, x - r, y - r, r * 2, r * 2); g.DrawArc(a, x - r, y - r, r * 2, r * 2, at, 110); }
        }

        static void TwoTone(Graphics g, GraphicsPath p, float w)
        {
            using (Pen o = new Pen(Sticker, w + 2.6f)) using (Pen k = new Pen(Ink, w))
            {
                o.LineJoin = k.LineJoin = LineJoin.Round; o.StartCap = o.EndCap = k.StartCap = k.EndCap = LineCap.Round;
                g.DrawPath(o, p); g.DrawPath(k, p);
            }
        }

        /// <summary>Shows exactly where the click lands, plus the meaning of the cursor it replaces.</summary>
        static void DrawHotspot(Graphics g, Scene s)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                switch (s.Kind)
                {
                    case CursorKind.IBeam:
                        p.AddLine(0, -9, 0, 9); p.StartFigure(); p.AddLine(-3, -10, 3, -10); p.StartFigure(); p.AddLine(-3, 10, 3, 10); TwoTone(g, p, 1.5f); return;
                    case CursorKind.Cross:
                        p.AddLine(0, -9, 0, 9); p.StartFigure(); p.AddLine(-9, 0, 9, 0); TwoTone(g, p, 1.4f); return;
                    case CursorKind.SizeNS: case CursorKind.SizeWE: case CursorKind.SizeNWSE: case CursorKind.SizeNESW: case CursorKind.SizeAll:
                        {
                            float r = s.Kind == CursorKind.SizeNS ? 90 : s.Kind == CursorKind.SizeNWSE ? 45 : s.Kind == CursorKind.SizeNESW ? -45 : 0;
                            for (int i = 0; i < (s.Kind == CursorKind.SizeAll ? 2 : 1); i++)
                            {
                                p.StartFigure(); p.AddLine(-10, 0, 10, 0); p.StartFigure(); p.AddLines(new PointF[] { V(-6.5f, -3.5f), V(-10, 0), V(-6.5f, 3.5f) });
                                p.StartFigure(); p.AddLines(new PointF[] { V(6.5f, -3.5f), V(10, 0), V(6.5f, 3.5f) });
                                if (s.Kind == CursorKind.SizeAll) using (Matrix m = new Matrix()) { m.Rotate(90); p.Transform(m); }
                            }
                            using (Matrix m = new Matrix()) { m.Rotate(r); p.Transform(m); }
                            TwoTone(g, p, 1.7f); return;
                        }
                    case CursorKind.Up:
                        p.AddLine(0, 0, 0, 18); p.StartFigure(); p.AddLines(new PointF[] { V(-4.8f, 5), V(0, 0), V(4.8f, 5) }); TwoTone(g, p, 1.9f); return;
                    case CursorKind.Pen:
                        p.AddPolygon(new PointF[] { V(0, 0), V(1.6f, 5.6f), V(13, 17), V(17, 13), V(5.6f, 1.6f) }); Solid(g, p, Ink);
                        using (Pen l = new Pen(Color.White, 1)) g.DrawLine(l, 2.6f, 6, 6, 2.6f); return;
                    case CursorKind.Help:
                        if (s.Tip != "arrow") return; using (StringFormat f = new StringFormat(StringFormat.GenericTypographic)) lock (Font) p.AddString("?", Font, 0, 17, new PointF(14, -3), f); Solid(g, p, Ink); return;
                    case CursorKind.Pin:
                        if (s.Tip != "arrow") return; p.AddArc(14, -1, 10, 10, 150, 240); p.AddLine(23.3f, 6.5f, 19, 14); p.CloseFigure(); Solid(g, p, Ink); Ell(g, Color.White, 19, 4, 1.8f, 1.8f); return;
                    case CursorKind.Person:
                        if (s.Tip != "arrow") return; p.AddEllipse(16, -1, 6, 6); p.AddArc(13.5f, 6, 11, 11, 180, 180); p.CloseFigure(); Solid(g, p, Ink); return;
                    case CursorKind.Wait: if (s.Tip == "arrow") Spinner(g, 0, 0, 9, 3.4f, s.Time); return;
                    case CursorKind.AppStarting: if (s.Tip == "arrow") Spinner(g, 18.5f, 4.5f, 5.4f, 2.6f, s.Time); return;
                    case CursorKind.No:
                        using (Pen o = new Pen(Sticker, 5)) using (Pen k = new Pen(Color.FromArgb(214, 62, 50), 2.4f))
                        { g.DrawEllipse(o, -7, -7, 14, 14); g.DrawEllipse(k, -7, -7, 14, 14); g.DrawLine(k, -4.7f, -4.7f, 4.7f, 4.7f); }
                        return;
                }
            }
            if (s.Kind == CursorKind.Hand && s.Tip != "arrow")
                using (Pen o = new Pen(Sticker, 3.6f)) using (Pen k = new Pen(Ginger, 1.7f))
                { float r = 4.6f + Sin(s.Time * 5) * .5f; g.DrawEllipse(o, -r, -r, r * 2, r * 2); g.DrawEllipse(k, -r, -r, r * 2, r * 2); }
        }

        static GraphicsPath Pill(float x, float y, float w, float h)
        {
            GraphicsPath p = new GraphicsPath(); p.AddArc(x, y, h, h, 90, 180); p.AddArc(x + w - h, y, h, h, 270, 180); p.CloseFigure(); return p;
        }
        static readonly FontFamily Font = PickFont();
        static FontFamily PickFont() { try { return new FontFamily("Segoe UI Semibold"); } catch { return FontFamily.GenericSansSerif; } }

        static void DrawVolume(Canvas c, Scene s)
        {
            float a = Clamp(s.VolAlpha, 0, 1), w = 86, h = 17, x = Clamp(-Cos(s.Yaw) * 36, -80, 80) - w / 2, y = (s.Tip == "arrow" ? Math.Max(15, 25 / s.Style.Size) : 15) + Math.Max(0, -Sin(s.Yaw)) * 48 + s.Down * Cam.SinP;
            float grow = Math.Max(1, .75f / s.Style.Size); Graphics g = c.Gdi(x + w / 2, y + h / 2 * grow, (w / 2 + 3) * grow, (h / 2 + 3) * grow);
            if (grow > 1) { g.TranslateTransform(x + w / 2, y); g.ScaleTransform(grow, grow); g.TranslateTransform(-x - w / 2, -y); }   // never too small to read
            using (GraphicsPath sh = Pill(x - .5f, y + 1, w + 1, h + 1)) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(a * 45), 40, 25, 15))) g.FillPath(b, sh);
            using (GraphicsPath p = Pill(x, y, w, h)) using (SolidBrush b = new SolidBrush(A(Sticker, a))) g.FillPath(b, p);
            float bx = x + 9, bw = 46, by = y + h / 2 - 2.8f; Color on = s.VolMuted ? Color.FromArgb(170, 162, 154) : Ginger;
            using (GraphicsPath p = Pill(bx, by, bw, 5.6f)) using (SolidBrush b = new SolidBrush(A(Color.FromArgb(232, 222, 208), a))) g.FillPath(b, p);
            float fw = 5.6f + (bw - 5.6f) * Clamp(s.VolLevel, 0, 1);
            using (GraphicsPath p = Pill(bx, by, fw, 5.6f)) using (SolidBrush b = new SolidBrush(A(on, a))) g.FillPath(b, p);
            // paw-print slider knob
            float kx = bx + fw - 2.8f, ky = by + 3.6f; Color kc = A(s.VolMuted ? Color.FromArgb(120, 112, 106) : Deep, a);
            Ell(g, A(Sticker, a), kx, ky - 1, 5.6f, 5.4f); Ell(g, kc, kx, ky + .5f, 2.6f, 2.1f);
            Ell(g, kc, kx - 2.7f, ky - 2, 1, 1.2f); Ell(g, kc, kx - .9f, ky - 3.3f, 1, 1.3f); Ell(g, kc, kx + .9f, ky - 3.3f, 1, 1.3f); Ell(g, kc, kx + 2.7f, ky - 2, 1, 1.2f);
            using (GraphicsPath t = new GraphicsPath()) using (SolidBrush b = new SolidBrush(A(Ink, a))) using (StringFormat f = new StringFormat())
            {
                f.Alignment = StringAlignment.Center; f.LineAlignment = StringAlignment.Center;
                lock (Font) t.AddString(s.VolMuted ? "mute" : ((int)Math.Round(s.VolLevel * 100)).ToString(), Font, 0, 9, new RectangleF(x + 58, y - 1, 27, h + 1), f); g.FillPath(b, t);
            }
        }
    }
}
