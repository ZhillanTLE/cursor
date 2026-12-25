// Local server for the app page. The page only shows pixels: every frame comes from the same Brain + CatRenderer the desktop cursor uses.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CatCursor
{
    static class Demo
    {
        const int Port = 4747, Head = 20;   // each frame starts with five ints: width, height, hot spot x and y, current idle act
        static readonly string Origin = "http://localhost:" + Port;
        static string web;
        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);

        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--preview") { Preview.Save(args[1]); return 0; }
            web = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "web");
            timeBeginPeriod(1);
            HttpListener l = new HttpListener(); l.Prefixes.Add(Origin + "/"); l.Start();
            Console.WriteLine("Cat demo: " + Origin);
            while (true) { HttpListenerContext c = l.GetContext(); Task.Run(() => Handle(c)); }
        }

        static async Task Handle(HttpListenerContext c)
        {
            try
            {
                string path = c.Request.Url.AbsolutePath;
                if (c.Request.IsWebSocketRequest)
                {
                    if (c.Request.Headers["Origin"] != Origin) { c.Response.StatusCode = 403; c.Response.Close(); return; }
                    WebSocketContext w = await c.AcceptWebSocketAsync(null); await Live(w.WebSocket); return;
                }
                if (path == "/look") { Send(c, "text/plain", Encoding.UTF8.GetBytes((Style.Load() ?? new Style()).ToString())); return; }
                if (path == "/clips") { Send(c, "application/json", Encoding.UTF8.GetBytes(ClipsJson())); return; }
                if (path == "/sheet")
                {
                    var q = c.Request.QueryString;
                    int fw = q["w"] == null ? 600 : Math.Max(60, Math.Min(600, (int)F(q["w"])));
                    using (Bitmap b = Preview.Sheet(Clip.Find(q["id"]), fw, fw * 5 / 6, 2.85f * fw / 600, F(q["yaw"]), q["bones"] == "1", q["only"] == null ? -1 : (int)F(q["only"]), q["look"] == null ? null : Style.Parse(q["look"]))) using (MemoryStream m = new MemoryStream())
                    { b.Save(m, ImageFormat.Png); Send(c, "image/png", m.ToArray()); }
                    return;
                }
                if (path == "/") { Send(c, "text/html; charset=utf-8", File.ReadAllBytes(Path.Combine(web, "index.html"))); return; }
                c.Response.StatusCode = 404; c.Response.Close();
            }
            catch (Exception e) { Console.WriteLine(e.GetType().Name + ": " + e.Message); try { c.Response.Abort(); } catch { } }
        }
        static void Send(HttpListenerContext c, string type, byte[] b)
        {
            c.Response.ContentType = type; c.Response.Headers["Cache-Control"] = "no-store"; c.Response.ContentLength64 = b.Length; c.Response.OutputStream.Write(b, 0, b.Length); c.Response.Close();
        }
        static string ClipsJson()
        {
            StringBuilder s = new StringBuilder("[");
            foreach (Clip c in Clip.All) s.AppendFormat(CultureInfo.InvariantCulture, "{0}{{\"id\":\"{1}\",\"name\":\"{2}\",\"frames\":{3},\"secs\":{4},\"at\":{5}}}", s.Length > 1 ? "," : "", c.Id, c.Name, c.Frames, c.Secs, c.At);
            return s.Append("]").ToString();
        }

        static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

        /// <summary>Client sends pointer state and events, we send back finished frames, one per acknowledgement.</summary>
        static async Task Live(WebSocket ws)
        {
            ConcurrentQueue<string> q = new ConcurrentQueue<string>(); int credit = 3; bool visible = true;
            Task reader = Task.Run(async () =>
            {
                byte[] buf = new byte[4096];
                try
                {
                    while (ws.State == WebSocketState.Open)
                    {
                        WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
                        if (r.MessageType == WebSocketMessageType.Close) { ws.Abort(); break; }
                        string m = Encoding.ASCII.GetString(buf, 0, r.Count); if (m == "a") Interlocked.Increment(ref credit); else q.Enqueue(m);
                    }
                }
                catch (WebSocketException) { }
            });
            Brain b = new Brain(); CatRenderer cr = new CatRenderer(); Stopwatch sw = Stopwatch.StartNew(); double last = 0;
            float x = 500, y = 500, gl = 500, gt = 500, gr = 500, gb = 500, scale = 1.4f; CursorKind kind = CursorKind.Arrow; bool started = false;
            byte[] outb = null; Canvas g = null; int w = 0, h = 0;
            try
            {
                while (ws.State == WebSocketState.Open)
                {
                    string m;
                    while (q.TryDequeue(out m))
                    {
                        string[] a = m.Split(' ');
                        if (a[0] == "m") { x = F(a[1]); y = F(a[2]); gl = F(a[3]); gt = F(a[4]); gr = F(a[5]); gb = F(a[6]); Enum.TryParse(a[7], out kind); started = true; }
                        else if (a[0] == "e") { Ev e; if (Enum.TryParse(a[1], out e)) b.OnEvent(e, F(a[2]), a[3] == "1"); }
                        else if (a[0] == "s") scale = Math.Max(.4f, Math.Min(5, F(a[1])));
                        else if (a[0] == "l") { b.Scene.Wear(Style.Parse(a[1])); }
                        else if (a[0] == "w") try { b.Scene.Style.Save(); } catch (IOException e) { Console.WriteLine("Could not save: " + e.Message); }
                        else if (a[0] == "v") visible = a[1] == "1";
                        else if (a[0] == "i") b.InitVolume(F(a[1]), false);
                    }
                    if (!started || !visible || Volatile.Read(ref credit) <= 0) { await Task.Delay(4); continue; }
                    double t = sw.Elapsed.TotalSeconds; if (t - last < 1 / 75.0) { await Task.Delay(1); continue; }
                    b.Update((float)(t - last), x, y, gl, gt, gr, gb, kind); last = t;
                    int nw = (int)(CatRenderer.UnitsW * scale), nh = (int)(CatRenderer.UnitsH * scale);
                    if (nw != w || nh != h) { if (g != null) g.Dispose(); w = nw; h = nh; g = new Canvas(w, h); outb = new byte[Head + w * h * 4]; }
                    g.Clear(); int cx = (int)(CatRenderer.OrgX * scale), cy = (int)(CatRenderer.OrgY * scale); cr.Draw(g, b.Scene, cx, cy, scale); g.CopyRgba(outb, Head);
                    Buffer.BlockCopy(new int[] { w, h, cx, cy, (int)b.Showing }, 0, outb, 0, Head); Interlocked.Decrement(ref credit);
                    await ws.SendAsync(new ArraySegment<byte>(outb), WebSocketMessageType.Binary, true, CancellationToken.None);
                }
            }
            catch (WebSocketException) { }
            finally { if (g != null) g.Dispose(); ws.Dispose(); }
        }
    }
}
