// Scripted clips, all played through the real Brain + renderer. Used by the localhost demo and by "--preview file.png".
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;

namespace CatCursor
{
    class Sim
    {
        public Brain B = new Brain(7); public float X = 500, Y = 500, Yaw = 2.2f; public CursorKind K = CursorKind.Arrow;
        /// <summary>Runs time forward while the pointer travels along the current heading.</summary>
        public void Run(float secs, float speed, float unused)
        {
            int n = Math.Max(1, (int)Math.Round(secs * 120)); float h = secs / n;
            for (int i = 0; i < n; i++) { X += speed * h * (float)Math.Cos(Yaw); Y += speed * h * (float)Math.Sin(Yaw) * Cam.SinP; B.Update(h, X, Y, 500, 500, 500, 500, K); }
        }
        public void E(Ev e) { B.OnEvent(e, 0, false); }
    }

    class Clip
    {
        public string Id, Name; public float Secs, Vx; public int Frames, At; public bool Real;   // Real: shows the actual pointer with him behind it
        public Action<Sim> Setup; public Action<Sim, int> Each;

        public static readonly List<Clip> All = Build();
        static Clip C(string id, string name, float secs, int frames, int at, float vx, Action<Sim> setup, Action<Sim, int> each)
        {
            Clip c = new Clip(); c.Id = id; c.Name = name; c.Secs = secs; c.Frames = frames; c.At = at; c.Vx = vx; c.Setup = setup; c.Each = each; return c;
        }
        static List<Clip> Build()
        {
            List<Clip> l = new List<Clip>(); Action<Sim> rest = s => s.Run(1, 0, 0); Func<Idle, float, Action<Sim>> idle = (i, t) => s => { s.B.Only = i; s.Run(1.5f + t, 0, 0); };   // t seconds into that act
            l.Add(C("left", "Left click", .6f, 18, 4, 0, rest, (s, i) => { if (i == 0) s.E(Ev.LeftDown); if (i == 7) s.E(Ev.LeftUp); }));
            l.Add(C("right", "Right click", 1.2f, 24, 4, 0, rest, (s, i) => { if (i == 0) s.E(Ev.RightDown); if (i == 5) s.E(Ev.RightUp); }));
            l.Add(C("middle", "Middle click", 1.1f, 24, 5, 0, rest, (s, i) => { if (i == 0) s.E(Ev.MiddleDown); }));
            l.Add(C("drag", "Drag", 1.2f, 24, 14, 260, s => { s.Run(1, 0, 0); s.E(Ev.LeftDown); s.Run(.5f, 260, 0); }, null));
            l.Add(C("scrollup", "Scroll up", .8f, 16, 9, 0, rest, (s, i) => { if (i % 2 == 0) s.B.OnEvent(Ev.Scroll, 1, false); }));
            l.Add(C("scrolldown", "Scroll down", .8f, 16, 9, 0, rest, (s, i) => { if (i % 2 == 0) s.B.OnEvent(Ev.Scroll, -1, false); }));
            l.Add(C("volup", "Volume up", 1.6f, 24, 14, 0, s => { s.B.InitVolume(.3f, false); s.Run(1, 0, 0); }, (s, i) => { if (i < 18 && i % 2 == 0) s.B.OnEvent(Ev.Volume, .32f + i * .03f, false); }));
            l.Add(C("voldown", "Volume down", 1.6f, 24, 14, 0, s => { s.B.InitVolume(.8f, false); s.Run(1, 0, 0); }, (s, i) => { if (i < 18 && i % 2 == 0) s.B.OnEvent(Ev.Volume, .78f - i * .03f, false); }));
            l.Add(C("mute", "Mute", 1.4f, 20, 12, 0, rest, (s, i) => { if (i == 0) s.B.OnEvent(Ev.Volume, .5f, true); }));
            l.Add(C("walk", "Walk", 1 / Brain.Cadence(60), 24, 9, 60, s => s.Run(1.5f, 60, 0), null));
            l.Add(C("run", "Run", 1 / Brain.Cadence(1700), 12, 4, 1700, s => s.Run(1.5f, 1700, 0), null));
            l.Add(C("idle", "Stand", 1, 20, 10, 0, s => s.Run(.4f, 0, 0), null));
            l.Add(C("sit", "Purr", 3, 30, 15, 0, idle(Idle.Purr, 2), null));
            l.Add(C("groom", "Wash a paw", 2.51f, 30, 15, 0, idle(Idle.Wash, 2), null));
            l.Add(C("ball", "Roll the ball", 2 * (float)Math.PI / Brain.BallRate, 32, 8, 0, idle(Idle.Ball, 2), null));
            l.Add(C("loaf", "Loaf", 6.98f, 42, 0, 0, idle(Idle.Loaf, 3), null));
            l.Add(C("sploot", "Sploot", 6.98f, 42, 0, 0, idle(Idle.Sploot, 3), null));
            l.Add(C("knead", "Knead", 2 * (float)Math.PI / Brain.KneadRate, 30, 8, 0, idle(Idle.Knead, 2), null));
            l.Add(C("watch", "Look around", 10.47f, 48, 6, 0, idle(Idle.Watch, 2), null));
            l.Add(C("yawn", "Stretch and yawn", Brain.YawnSecs, 30, 15, 0, idle(Idle.Yawn, 0), null));
            l.Add(C("sleep", "Sleep", 3.7f, 30, 15, 0, idle(Idle.Nap, 4.5f), null));
            l.Add(C("wake", "Wake up", 1, 20, 4, 0, idle(Idle.Nap, 10.5f), (s, i) => { if (i == 0) s.Run(.02f, 60, 0); }));
            // every pointer Windows can ask for by hovering; the pen, up arrow, pin and person only come up in special apps
            Action<string, string, CursorKind> over = (id, name, k) => { Clip c = C(id, name, 1, 20, 10, 0, s => { s.K = k; s.Run(1, 0, 0); }, null); c.Real = true; l.Add(c); };
            over("text", "Over text", CursorKind.IBeam); over("link", "Over a link", CursorKind.Hand); over("working", "Working", CursorKind.AppStarting); over("busy", "Loading", CursorKind.Wait);
            over("help", "Help", CursorKind.Help); over("precise", "Precise", CursorKind.Cross); over("no", "Not allowed", CursorKind.No); over("move", "Move something", CursorKind.SizeAll);
            over("resize", "Resize", CursorKind.SizeNWSE); over("widen", "Widen", CursorKind.SizeWE);
            Action<string, string, CursorKind> zoom = (id, name, k) => { Clip c = C(id, name, 1.8f, 36, 14, 0, s => { s.K = k; s.Run(1, 0, 0); s.E(Ev.LeftUp); }, (s, i) => { if (i == 8) s.E(Ev.LeftDown); if (i == 11) s.E(Ev.LeftUp); }); c.Real = true; l.Add(c); };
            zoom("zoomin", "Zoom in", CursorKind.ZoomIn); zoom("zoomout", "Zoom out", CursorKind.ZoomOut);
            return l;
        }
        public static Clip Find(string id) { foreach (Clip c in All) if (c.Id == id) return c; return All[0]; }

        /// <summary>Plays the clip facing the given way (radians) and hands over each finished frame.</summary>
        public void Play(float yaw, Style look, Action<int, Scene> frame)
        {
            Sim s = new Sim(); if (look == null) look = new Style(); look.Nap = 1.5f; look.Tip = Real ? "arrow" : "dot"; look.See = "off"; s.B.Scene.Wear(look);   // the scripts are timed for this nap, and here he is the subject, not the pointer
            s.Yaw = yaw; s.B.LockYaw = yaw; Setup(s);
            for (int i = 0; i < Frames; i++) { if (Each != null) Each(s, i); s.Run(Secs / Frames, Vx, 0); frame(i, s.B.Scene); }
        }
    }

    static class Preview
    {
        /// <summary>Draws one frame with the cat's middle, not the pointer, in the centre.</summary>
        public static void Centred(Canvas g, Scene sc, float yaw, int w, int h, float scale, bool bones)
        {
            if (sc.Kind == CursorKind.ZoomIn || sc.Kind == CursorKind.ZoomOut) { sc.Bones = bones; new CatRenderer().Draw(g, sc, w * .37f, h * .43f, scale * .95f); return; }   // he stands beside his glass
            bool real = sc.Tip == "arrow"; float mid = real ? 46 : 38, up = real ? 9 * scale : 0; if (real) scale *= .88f; sc.Bones = bones; new CatRenderer().Draw(g, sc, w / 2f + mid * scale * (float)Math.Cos(yaw), h * .665f - up + mid * scale * Cam.SinP * (float)Math.Sin(yaw), scale);
        }
        /// <summary>Frames of one clip in a grid, 6 per row. only >= 0 renders just that frame.</summary>
        public static Bitmap Sheet(Clip clip, int w, int h, float scale, float yaw, bool bones, int only, Style look)
        {
            const int cols = 6; Bitmap sheet = only >= 0 ? new Bitmap(w, h, PixelFormat.Format32bppPArgb) : new Bitmap(w * cols, h * ((clip.Frames + cols - 1) / cols), PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(sheet)) using (Canvas c = new Canvas(w, h))
                clip.Play(yaw, look, (i, sc) =>
                {
                    if (only >= 0 && i != only) return; int k = only >= 0 ? 0 : i;
                    c.Clear(); Centred(c, sc, yaw, w, h, scale, bones); g.DrawImage(c.Bmp, (k % cols) * w, (k / cols) * h, w, h);
                });
            return sheet;
        }
        /// <summary>The same sheet as PNG, asked for as "id=walk&amp;yaw=2.3&amp;w=240", optionally with bones, only and look.</summary>
        public static byte[] Png(string query)
        {
            Dictionary<string, string> q = new Dictionary<string, string>(); foreach (string s in query.Split('&')) { int i = s.IndexOf('='); if (i > 0) q[s.Substring(0, i)] = Uri.UnescapeDataString(s.Substring(i + 1)); }
            Func<string, float, float> num = (k, d) => { float f; string s; return q.TryGetValue(k, out s) && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f) ? f : d; };
            string id, look; q.TryGetValue("id", out id); int w = (int)Math.Max(60, Math.Min(600, num("w", 600)));
            using (Bitmap b = Sheet(Clip.Find(id), w, w * 5 / 6, 2.85f * w / 600, num("yaw", 2.3f), num("bones", 0) == 1, (int)num("only", -1), q.TryGetValue("look", out look) ? Style.Parse(look) : null)) using (MemoryStream m = new MemoryStream()) { b.Save(m, ImageFormat.Png); return m.ToArray(); }
        }
        public static string ClipsJson()
        {
            StringBuilder s = new StringBuilder("[");
            foreach (Clip c in Clip.All) s.AppendFormat(CultureInfo.InvariantCulture, "{0}{{\"id\":\"{1}\",\"name\":\"{2}\",\"frames\":{3},\"secs\":{4},\"at\":{5}}}", s.Length > 1 ? "," : "", c.Id, c.Name, c.Frames, c.Secs, c.At);
            return s.Append("]").ToString();
        }
        public static void Save(string file)
        {
            const int cols = 8, W = 245, H = 235; int n = 8 + Clip.All.Count, rows = (n + cols - 1) / cols;
            using (Bitmap sheet = new Bitmap(cols * W, rows * H)) using (Graphics g = Graphics.FromImage(sheet)) using (Font f = new Font("Segoe UI", 11))
            {
                g.Clear(Color.FromArgb(233, 233, 233));
                for (int i = 0; i < n; i++)
                {   // first row: all eight headings, then every clip
                    Clip c = i < 8 ? Clip.Find("walk") : Clip.All[i - 8]; float yaw = i < 8 ? (float)(i * Math.PI / 4) : i % 2 == 0 ? 2.3f : 1.0f; int x = (i % cols) * W, y = (i / cols) * H;
                    using (Bitmap b = Sheet(c, W, H, 1.5f, yaw, false, c.At, null)) g.DrawImage(b, x, y, W, H);
                    g.DrawString(i < 8 ? i * 45 + "°" : c.Name, f, Brushes.DimGray, x + 6, y + 4);
                }
                sheet.Save(file, ImageFormat.Png);
            }
        }
    }
}
