// The desktop cat: a click-through overlay that replaces the Windows mouse cursor.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CatCursor
{
    static class Program
    {
        const string MutexName = "Local\\CatCursor.Running", QuitName = "Local\\CatCursor.Quit", PausedName = "Local\\CatCursor.Paused";   // the app opens the last one to switch him on and off
        [STAThread]
        static int Main(string[] a)
        {
            string cmd = a.Length > 0 ? a[0] : "";
            if (cmd == "--restore") { SystemCursors.Restore(); return 0; }
            if (cmd == "--quit") { EventWaitHandle q; if (EventWaitHandle.TryOpenExisting(QuitName, out q)) { q.Set(); q.Dispose(); } return 0; }
            if (cmd == "--stop") return Stop();
            if (cmd == "--render") { Render(); return 0; }
            if (cmd == "--watchdog") { Watch(int.Parse(a[1])); return 0; }
            bool mine; using (Mutex m = new Mutex(true, MutexName, out mine)) using (EventWaitHandle quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName)) using (EventWaitHandle off = new EventWaitHandle(cmd == "--paused", EventResetMode.ManualReset, PausedName))
            {
                if (!mine) return 0;
                string exe = Application.ExecutablePath;
                // Even if this process is killed outright, the watchdog hands the normal cursor back.
                ProcessStartInfo si = new ProcessStartInfo(exe, "--watchdog " + Process.GetCurrentProcess().Id); si.UseShellExecute = false; Process.Start(si).Dispose();
                AppDomain.CurrentDomain.UnhandledException += (s, e) => SystemCursors.Restore(); AppDomain.CurrentDomain.ProcessExit += (s, e) => SystemCursors.Restore();
                try { using (Overlay o = new Overlay(quit, off)) o.Run(); }
                catch (Exception e) { SystemCursors.Restore(); try { File.WriteAllText(Path.Combine(Style.Dir, "crash.txt"), e.ToString()); } catch (IOException) { } return 1; }
            }
            return 0;
        }
        /// <summary>For the installer: ends every copy started from this file so it can be replaced. Returns 1 if he was out, 2 if he was out but switched off.</summary>
        static int Stop()
        {
            int was = 0; EventWaitHandle q, off; if (EventWaitHandle.TryOpenExisting(QuitName, out q)) { was = 1; if (EventWaitHandle.TryOpenExisting(PausedName, out off)) { if (off.WaitOne(0)) was = 2; off.Dispose(); } q.Set(); q.Dispose(); }
            Stopwatch t = Stopwatch.StartNew(); bool any = true;
            while (any)
            {
                any = false;
                foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Application.ExecutablePath))) using (p)
                    try { if (p.Id == Process.GetCurrentProcess().Id || !string.Equals(p.MainModule.FileName, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) continue; any = true; if (t.ElapsedMilliseconds > 4000) p.Kill(); }
                    catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }   // it ended while we looked
                if (any) Thread.Sleep(40); if (t.ElapsedMilliseconds > 8000) break;
            }
            if (was > 0) SystemCursors.Restore(); return was;
        }
        /// <summary>Draws animation sheets for the app window: one request per line in, a length and a PNG out. Ends when the app closes the pipe.</summary>
        static void Render()
        {
            using (StreamReader i = new StreamReader(Console.OpenStandardInput())) using (Stream o = Console.OpenStandardOutput())
            {
                string l; while ((l = i.ReadLine()) != null)
                {
                    byte[] b; try { b = l == "clips" ? System.Text.Encoding.UTF8.GetBytes(Preview.ClipsJson()) : Preview.Png(l); } catch (Exception) { b = new byte[0]; }
                    o.Write(BitConverter.GetBytes(b.Length), 0, 4); o.Write(b, 0, b.Length); o.Flush();
                }
            }
        }
        static void Watch(int pid)
        {
            try { using (Process p = Process.GetProcessById(pid)) p.WaitForExit(); } catch (ArgumentException) { }
            Mutex m; if (Mutex.TryOpenExisting(MutexName, out m)) { m.Dispose(); return; }   // already restarted
            SystemCursors.Restore();
        }
    }

    static class Settings
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool Startup
        {
            get { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("CatCursor") != null; }
            set { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) if (value) k.SetValue("CatCursor", "\"" + Application.ExecutablePath + "\""); else k.DeleteValue("CatCursor", false); }
        }
    }

    class Overlay : Form
    {
        const int UnitsW = CatRenderer.UnitsW, UnitsH = CatRenderer.UnitsH, OrgX = CatRenderer.OrgX, OrgY = CatRenderer.OrgY;
        readonly EventWaitHandle quit, off; Style set = Style.Load() ?? new Style(); DateTime stamp = Style.Stamp; readonly SystemCursors cursors = new SystemCursors(); readonly MouseWatcher mouse = new MouseWatcher(); readonly VolumeWatcher volume;
        readonly Brain brain = new Brain(); readonly CatRenderer cat = new CatRenderer(); readonly NotifyIcon tray = new NotifyIcon();
        IntPtr dc, dib, old; Canvas canvas; int w, h; Win.RECT was; float scale; bool done, paused, shown, refresh, locked, fine;
        IntPtr monitor; Win.RECT area; UserPreferenceChangedEventHandler prefs; SessionSwitchEventHandler session; EventHandler display;

        public Overlay(EventWaitHandle q, EventWaitHandle p)
        {
            quit = q; off = p; volume = new VolumeWatcher(mouse); FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Cat cursor"; CreateHandle();
        }
        protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.Style = unchecked((int)0x80000000); p.ExStyle = 0x80000 | 0x20 | 0x80 | 0x8 | 0x08000000; return p; } }   // layered, click-through, tool, topmost, no-activate
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312) TogglePause(); if (m.Msg == 0x11 || m.Msg == 0x16) { if (m.Msg == 0x16 && m.WParam != IntPtr.Zero) done = true; }
            base.WndProc(ref m);
        }
        void TogglePause() { if (paused) off.Reset(); else off.Set(); ReadPause(); }
        void ReadPause() { paused = off.WaitOne(0); pauseItem.Checked = paused; }

        // The app that installs and updates him. When only this file was copied somewhere, there is none.
        static readonly string App = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "cat-cursor.exe");
        double updateAt = 60;
        static void OpenApp(string arg) { try { ProcessStartInfo i = new ProcessStartInfo(App, arg); i.UseShellExecute = false; Process.Start(i).Dispose(); } catch (System.ComponentModel.Win32Exception) { } }
        ToolStripMenuItem pauseItem;

        void BuildTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip(); if (File.Exists(App)) { ToolStripMenuItem open = new ToolStripMenuItem("Open Cat Cursor", null, (s, e) => OpenApp("")); open.Font = new Font(open.Font, FontStyle.Bold); menu.Items.Add(open); tray.DoubleClick += (s, e) => OpenApp(""); }
            pauseItem = new ToolStripMenuItem("Use the normal cursor", null, (s, e) => TogglePause()); pauseItem.ShortcutKeyDisplayString = "Ctrl+Alt+Shift+C"; menu.Items.Add(pauseItem);
            ToolStripMenuItem size = new ToolStripMenuItem("Size"); string[] n = { "Extra small", "Small", "Medium", "Large", "Majestic" }; float[] v = { .375f, .75f, 1, 1.4f, 1.9f };
            for (int i = 0; i < n.Length; i++) { float f = v[i]; ToolStripMenuItem it = new ToolStripMenuItem(n[i]); menu.Opening += (s, e) => it.Checked = Math.Abs(set.Size - f) < .01f; it.Click += (s, e) => { set.Size = f; set.Save(); monitor = IntPtr.Zero; }; size.DropDownItems.Add(it); }
            menu.Items.Add(size);
            edges = new ToolStripMenuItem("Outline colour");
            for (int i = 0; i < Edge.Names.Length; i++) { string code = Edge.Codes[i]; ToolStripMenuItem it = new ToolStripMenuItem(Edge.Names[i], Swatch(code), (s, e) => SetOutline(code, true)); it.Tag = code; edges.DropDownItems.Add(it); }
            edges.DropDownItems.Add(new ToolStripSeparator()); edges.DropDownItems.Add(new ToolStripMenuItem("Custom...", null, (s, e) => PickOutline())); SetOutline(set.Outline, false); menu.Items.Add(edges);
            menu.Items.Add(Choice(menu, "Pointer tip", new string[] { "Arrow", "Dot", "None" }, new string[] { "arrow", "dot", "none" }, () => set.Tip, x => set.Tip = x));
            menu.Items.Add(Choice(menu, "Fades", new string[] { "Never", "Over text", "Always" }, new string[] { "off", "text", "always" }, () => set.See, x => set.See = x));
            ToolStripMenuItem run = new ToolStripMenuItem("Start with Windows"); menu.Opening += (s, e) => run.Checked = Settings.Startup; run.Click += (s, e) => { Settings.Startup = !Settings.Startup; }; menu.Items.Add(run);
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("Quit", null, (s, e) => done = true);
            using (Canvas g = new Canvas(64, 64))
            {
                Sim s = new Sim(); s.Yaw = 1.57f; s.B.LockYaw = s.Yaw; s.B.Scene.Style = new Style(); s.B.Scene.Tip = "none"; s.B.Scene.Style.See = "off"; s.B.Scene.Outline = set.OutlineColor; s.Run(1, 0, 0); PointF p = s.B.Scene.Screen(-9, 52, 0); const float k = 1.35f; cat.Draw(g, s.B.Scene, 32 - p.X * k, 36 - p.Y * k, k);
                IntPtr hi = g.Bmp.GetHicon(); tray.Icon = Icon.FromHandle(hi);
            }
            tray.Text = "Cat cursor"; tray.ContextMenuStrip = menu; tray.Visible = true;
        }

        ToolStripMenuItem Choice(ContextMenuStrip menu, string name, string[] labels, string[] values, Func<string> get, Action<string> put)
        {
            ToolStripMenuItem top = new ToolStripMenuItem(name);
            for (int i = 0; i < values.Length; i++) { string v = values[i]; ToolStripMenuItem it = new ToolStripMenuItem(labels[i]); menu.Opening += (s, e) => it.Checked = get() == v; it.Click += (s, e) => { put(v); set.Save(); BuildStill(); refresh = true; }; top.DropDownItems.Add(it); }
            return top;
        }

        ToolStripMenuItem edges; volatile bool picking;
        static Bitmap Swatch(string code)
        {
            Color c; Edge.TryParse(code, out c); Bitmap b = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(b)) using (SolidBrush f = new SolidBrush(c)) using (Pen p = new Pen(Color.FromArgb(120, 120, 120)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.FillEllipse(f, 2, 2, 12, 12); g.DrawEllipse(p, 2, 2, 12, 12); if (c.A == 0) g.DrawLine(p, 4, 12, 12, 4);
            }
            return b;
        }
        void SetOutline(string code, bool save)
        {
            set.Outline = code; bool preset = false; ToolStripMenuItem custom = null;
            foreach (ToolStripItem o in edges.DropDownItems)
            {
                ToolStripMenuItem it = o as ToolStripMenuItem; if (it == null) continue;
                if (it.Tag == null) custom = it; else { it.Checked = (string)it.Tag == code; preset |= it.Checked; }
            }
            custom.Checked = !preset; custom.Image = preset ? null : Swatch(code); if (save) { set.Save(); BuildStill(); refresh = true; }
        }
        /// <summary>The colour picker gets its own thread, because he and the pointer would freeze while it is open.</summary>
        void PickOutline()
        {
            if (picking) return; picking = true; Color now = set.OutlineColor; if (now.A == 0) now = Color.White;
            Thread t = new Thread(() =>
            {
                try
                {
                    using (ColorDialog d = new ColorDialog())
                    {
                        d.FullOpen = true; d.Color = now;
                        if (d.ShowDialog() == DialogResult.OK) { string code = Edge.Code(d.Color); BeginInvoke((Action)(() => SetOutline(code, true))); }
                    }
                }
                catch (InvalidOperationException) { }   // he was quit while the picker was open
                finally { picking = false; }
            });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
        }

        /// <summary>A still of the same cat, used as a true cursor where no overlay may appear (Start menu, search...).</summary>
        void BuildStill()
        {
            const int S = 128; float k = Math.Min(scale, S / (set.Tip == "arrow" ? 118 + 25 / set.Size : 128));   // room below for the arrow
            for (int i = 0; i < 2; i++) using (Canvas g = new Canvas(S, S))
            {
                Sim s = new Sim(); s.K = i == 0 ? CursorKind.Arrow : CursorKind.Hand; s.Yaw = 2.2f; s.B.LockYaw = 2.2f; s.B.Scene.Wear(set); s.Run(1.2f, 0, 0); int hx = (int)(Math.Max(14, 8 / set.Size) * k), hy = (int)(118 * k); cat.Draw(g, s.B.Scene, hx, hy, k); cursors.SetCat(i, g.Bmp, hx, hy);
            }
        }

        void Surface()
        {
            FreeCanvas(); w = (int)(UnitsW * scale); h = (int)(UnitsH * scale); Win.BITMAPINFO bi = new Win.BITMAPINFO(); bi.Size = 40; bi.W = w; bi.H = -h; bi.Planes = 1; bi.Bits = 32; IntPtr bits;
            dc = Win.CreateCompatibleDC(IntPtr.Zero); dib = Win.CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0); if (dib == IntPtr.Zero) throw new OutOfMemoryException("Could not create the drawing surface.");
            old = Win.SelectObject(dc, dib); canvas = new Canvas(w, h, bits); was.L = was.T = 0; was.R = w; was.B = h;
        }
        void FreeCanvas() { if (dc == IntPtr.Zero) return; canvas.Dispose(); Win.SelectObject(dc, old); Win.DeleteObject(dib); Win.DeleteDC(dc); dc = IntPtr.Zero; }

        void OnMonitor(Win.POINT p)
        {
            IntPtr m = Win.MonitorFromPoint(p, 2); if (m == monitor) return; monitor = m;
            Win.MONITORINFO mi = new Win.MONITORINFO(); mi.Size = Marshal.SizeOf(mi); Win.GetMonitorInfo(m, ref mi); area = mi.Mon; uint dx, dy; if (Win.GetDpiForMonitor(m, 0, out dx, out dy) != 0) dx = 96;
            float s = set.Size * dx / 96f; if (Math.Abs(s - scale) > .001f || canvas == null) { scale = s; Surface(); BuildStill(); refresh = true; }
        }
        /// <summary>Picks up changes made on the app page while he is running.</summary>
        void Restyle()
        {
            DateTime at = Style.Stamp; if (at == stamp) return; Style s = Style.Load(); if (s == null) return;
            stamp = at; set = s; SetOutline(set.Outline, false); monitor = IntPtr.Zero; BuildStill(); refresh = true;
        }
        static bool OtherDesktop()
        {   // the lock screen and UAC prompts run on a desktop we cannot draw on
            IntPtr d = Win.OpenInputDesktop(0, false, 1); if (d == IntPtr.Zero) return true; Win.CloseDesktop(d); return false;
        }
        static bool AboveUs(Win.POINT p)
        {
            IntPtr hw = Win.GetAncestor(Win.WindowFromPoint(p), 2); uint band; return hw != IntPtr.Zero && Win.GetWindowBand(hw, out band) && band > 1;
        }
        /// <summary>Games mostly: a window over the whole screen, taskbar included, with a pointer of its own.</summary>
        bool Fullscreen(Win.POINT p)
        {
            Win.RECT r; return Win.GetWindowRect(Win.GetAncestor(Win.WindowFromPoint(p), 2), out r) && r.L == area.L && r.T == area.T && r.R == area.R && r.B == area.B;
        }
        void Timer(bool on) { if (on == fine) return; fine = on; if (on) Win.timeBeginPeriod(1); else Win.timeEndPeriod(1); }

        public void Run()
        {
            Win.POINT p; Win.GetCursorPos(out p); mouse.X = p.X; mouse.Y = p.Y; OnMonitor(p); BuildTray(); mouse.Start(); volume.Start(); Win.RegisterHotKey(Handle, 1, 0x4007, 0x43);   // Ctrl+Alt+Shift+C
            prefs = (s, e) => refresh = true; session = (s, e) => { if (e.Reason == SessionSwitchReason.SessionLock) locked = true; if (e.Reason == SessionSwitchReason.SessionUnlock) { locked = false; refresh = true; } }; display = (s, e) => { monitor = IntPtr.Zero; refresh = true; };
            SystemEvents.UserPreferenceChanged += prefs; SystemEvents.SessionSwitch += session; SystemEvents.DisplaySettingsChanged += display;
            Stopwatch sw = Stopwatch.StartNew(); double last = 0, slow = -1, look = -1, frame = 0, nextMove = 0, lift = 0; int lx = p.X, ly = p.Y, clicked = 0; bool vol = false, blocked = false, above = false, alone = false; CursorKind kind = CursorKind.Arrow;
            WaitHandle[] waits = { mouse.Signal, quit };
            while (!done)
            {
                double now = sw.Elapsed.TotalSeconds; if (WaitHandle.WaitAny(waits, Ms(frame - now)) == 1) break; now = sw.Elapsed.TotalSeconds;
                // Gaming mice report 1000 times a second; the screen can't show that, so gather moves into 6 ms steps.
                if (now < nextMove && now < frame) { if (quit.WaitOne(Ms(Math.Min(nextMove, frame) - now))) break; now = sw.Elapsed.TotalSeconds; }
                bool due = now >= frame; if (due) Application.DoEvents();

                // The hook reports a move just before Windows applies it, which shaves a frame of lag; otherwise trust GetCursorPos.
                p = Pointer(); OnMonitor(p); Keep(ref p); bool moved = p.X != lx || p.Y != ly; lx = p.X; ly = p.Y;
                if (now - slow > .25)
                {
                    slow = now; Restyle(); if (off.WaitOne(0) != paused) ReadPause(); blocked = locked || OtherDesktop(); if (!vol && volume.Ready) { brain.InitVolume(volume.Level, volume.Muted); vol = true; }
                    // every hour, preferably while the mouse is resting: let the app look for an update and install it
                    if (now > updateAt && (brain.Settled || paused || now > updateAt + 1200)) { updateAt = now + 3600; if (File.Exists(App)) OpenApp("--update"); }
                    if (moved && Environment.TickCount - mouse.LastTick > 3000) { mouse.Rehook(); mouse.LastTick = Environment.TickCount; }
                }
                if (due || (moved && now - look > .012)) { look = now; above = !blocked && AboveUs(p); CursorKind k = blocked ? CursorKind.Hidden : cursors.Kind(); if (k != kind) { kind = k; due = true; } alone = kind == CursorKind.Custom && Fullscreen(p); }
                SystemCursors.Look want = paused || blocked ? SystemCursors.Look.Native : above ? SystemCursors.Look.Cat : SystemCursors.Look.Hidden; cursors.Set(want, refresh); refresh = false;
                bool show = want == SystemCursors.Look.Hidden && kind != CursorKind.Hidden && !alone;   // beside an app's own pointer he only keeps it company
                if (!cursors.Cover(show && (kind == CursorKind.ZoomIn || kind == CursorKind.ZoomOut))) show = false;   // the app keeps its own magnifying glass

                InputEvent e; while (mouse.Events.TryDequeue(out e)) { brain.OnEvent(e.Kind, e.Value, e.Flag); frame = Math.Min(frame, now); due = true; clicked = 20; }
                if (due)
                {
                    float u = 1 / scale; brain.Scene.Wear(set);
                    brain.Update((float)(now - last), p.X * u, p.Y * u, (p.X - area.L) * u, (p.Y - area.T) * u, (area.R - p.X) * u, (area.B - p.Y) * u, kind); last = now;
                    bool busy = show && brain.Busy; frame = now + (busy ? 1 / 60.0 : !show ? .2 : brain.Waiting ? 1 / 30.0 : brain.Settled ? 1 / 12.0 : 1 / 20.0); Timer(busy);
                    if (show) { canvas.Clear(); cat.Draw(canvas, brain.Scene, OrgX * scale, OrgY * scale, scale); p = Pointer(); Keep(ref p); Present(p); }
                }
                else if (moved && !brain.Busy) frame = now;   // woke up: go straight to full speed
                if (show != shown) { Win.ShowWindow(Handle, show ? 8 : 0); shown = show; frame = 0; }
                if (!show) continue;
                bool raise = now >= lift || (due && clicked-- > 0);   // menus and tooltips open above us, so step back on top
                if (raise) lift = now + .15; if (raise || (moved && !due)) Win.SetWindowPos(Handle, (IntPtr)(-1), p.X - (int)(OrgX * scale), p.Y - (int)(OrgY * scale), 0, 0, 0x1u | 0x10 | 0x200 | (raise ? 0u : 0x4u));
                if (moved) nextMove = now + .006;
            }
        }
        static int Ms(double s) { return (int)Math.Ceiling(Math.Max(0, Math.Min(.25, s)) * 1000); }
        Win.POINT Pointer() { Win.POINT p; p.X = mouse.X; p.Y = mouse.Y; if (Environment.TickCount - mouse.LastTick > 25) Win.GetCursorPos(out p); return p; }
        void Keep(ref Win.POINT p) { p.X = Math.Max(area.L, Math.Min(area.R - 1, p.X)); p.Y = Math.Max(area.T, Math.Min(area.B - 1, p.Y)); }

        /// <summary>Hands Windows the new frame, but only the rectangle that changed.</summary>
        unsafe void Present(Win.POINT p)
        {
            Win.RECT d; d.L = Math.Min(was.L, canvas.L); d.T = Math.Min(was.T, canvas.T); d.R = Math.Max(was.R, canvas.R); d.B = Math.Max(was.B, canvas.B);
            was.L = canvas.L; was.T = canvas.T; was.R = canvas.R; was.B = canvas.B;
            Win.POINT dst, src; dst.X = p.X - (int)(OrgX * scale); dst.Y = p.Y - (int)(OrgY * scale); src.X = src.Y = 0; Win.SIZE sz; sz.W = w; sz.H = h; Win.BLEND bl; bl.Op = 0; bl.Flags = 0; bl.Alpha = 255; bl.Format = 1;
            Win.LAYERINFO i = new Win.LAYERINFO(); i.Size = sizeof(Win.LAYERINFO); i.Dst = &dst; i.Extent = &sz; i.SrcDc = dc; i.Src = &src; i.Blend = &bl; i.Flags = 2; i.Dirty = &d;
            if (!Win.UpdateLayeredWindowIndirect(Handle, ref i)) was = new Win.RECT { R = w, B = h };
        }
        protected override void Dispose(bool d)
        {
            cursors.Dispose(); if (d) { tray.Visible = false; tray.Dispose(); SystemEvents.UserPreferenceChanged -= prefs; SystemEvents.SessionSwitch -= session; SystemEvents.DisplaySettingsChanged -= display; Timer(false); FreeCanvas(); }
            base.Dispose(d);
        }
    }
}
