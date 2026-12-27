// Win32 plumbing: system cursor swapping, mouse hook, volume watcher.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace CatCursor
{
    static class Win
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int Size, Flags; public IntPtr Cursor; public POINT Pos; }
        [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { [MarshalAs(UnmanagedType.Bool)] public bool Icon; public int HotX, HotY; public IntPtr Mask, Color; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int Size; public RECT Mon, Work; public int Flags; }
        [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFO { public int Size, W, H; public short Planes, Bits; public int Comp, ImgSize, XP, YP, Used, Imp, C0; }
        [StructLayout(LayoutKind.Sequential)] public struct MSLL { public POINT Pt; public uint Data, Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr H; public uint M; public IntPtr W, L; public uint T; public POINT P; }
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("Magnification.dll")] public static extern bool MagInitialize();
        [DllImport("Magnification.dll")] public static extern bool MagUninitialize();
        [DllImport("Magnification.dll")] public static extern bool MagShowSystemCursor(bool show);
        [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] public static extern IntPtr LoadCursor(IntPtr h, IntPtr id);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetSystemCursor(IntPtr h, uint id);
        [DllImport("user32.dll")] public static extern IntPtr CopyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CreateIconIndirect(ref ICONINFO ii);
        [DllImport("user32.dll")] public static extern bool GetIconInfo(IntPtr h, out ICONINFO ii);
        [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);
        [StructLayout(LayoutKind.Sequential)] public unsafe struct LAYERINFO { public int Size; public IntPtr DstDc; public POINT* Dst; public SIZE* Extent; public IntPtr SrcDc; public POINT* Src; public int Key; public BLEND* Blend; public int Flags; public RECT* Dirty; }
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindowIndirect(IntPtr h, ref LAYERINFO i);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, uint step, IntPtr brush, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
        [DllImport("user32.dll")] public static extern bool GetWindowBand(IntPtr h, out uint band);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr OpenInputDesktop(uint f, bool inherit, uint access);
        [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
        [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr h);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint use, out IntPtr bits, IntPtr sec, uint off);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bpp, byte[] bits);
        [DllImport("gdi32.dll")] public static extern int GetBitmapBits(IntPtr h, int n, byte[] to);
        [DllImport("gdi32.dll")] public static extern bool GdiFlush();
        [DllImport("winmm.dll")] public static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] public static extern int timeEndPeriod(int ms);
    }

    /// <summary>Swaps the real Windows cursors in memory only. Nothing is written to the registry, so a sign-out also undoes it.</summary>
    class SystemCursors : IDisposable
    {
        public enum Look { Native, Hidden, Cat }
        const int MarkX = 7, MarkY = 3, Blank = 32;   // a hotspot no real cursor uses, so we can recognise our own blank one
        static readonly uint[] Ids = { 32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651, 32631, 32671, 32672 };
        static readonly CursorKind[] Kinds = { CursorKind.Arrow, CursorKind.IBeam, CursorKind.Wait, CursorKind.Cross, CursorKind.Up, CursorKind.SizeNWSE, CursorKind.SizeNESW, CursorKind.SizeWE, CursorKind.SizeNS, CursorKind.SizeAll, CursorKind.No, CursorKind.Hand, CursorKind.AppStarting, CursorKind.Help, CursorKind.Pen, CursorKind.Pin, CursorKind.Person };
        readonly Dictionary<IntPtr, CursorKind> known = new Dictionary<IntPtr, CursorKind>();
        IntPtr blank; readonly IntPtr[] still = new IntPtr[2]; public Look Current = Look.Native;

        public static void Restore() { Win.SystemParametersInfo(0x57, 0, IntPtr.Zero, 0); }   // SPI_SETCURSORS: reload the user's own scheme

        public SystemCursors()
        {
            byte[] and = new byte[Blank * Blank / 8 * 2]; for (int i = 0; i < and.Length / 2; i++) and[i] = 255;   // AND mask all 1, XOR mask all 0
            Win.ICONINFO ii = new Win.ICONINFO(); ii.HotX = MarkX; ii.HotY = MarkY; ii.Mask = Win.CreateBitmap(Blank, Blank * 2, 1, 1, and); blank = Win.CreateIconIndirect(ref ii); Win.DeleteObject(ii.Mask);
            if (blank == IntPtr.Zero) throw new InvalidOperationException("Could not create the blank cursor.");
        }
        /// <param name="which">0 for the arrow, 1 for the link hand.</param>
        public void SetCat(int which, Bitmap b, int hotX, int hotY)
        {
            if (still[which] != IntPtr.Zero) Win.DestroyIcon(still[which]);
            IntPtr h = b.GetHicon(); Win.ICONINFO ii; Win.GetIconInfo(h, out ii); ii.Icon = false; ii.HotX = hotX; ii.HotY = hotY; still[which] = Win.CreateIconIndirect(ref ii);
            Win.DeleteObject(ii.Mask); Win.DeleteObject(ii.Color); Win.DestroyIcon(h);
        }
        public void Set(Look l, bool force)
        {
            if (l == Current && !force) return;
            if (l != Look.Hidden || Current == Look.Cat) Restore();
            if (l == Look.Hidden) foreach (uint id in Ids) Win.SetSystemCursor(Win.CopyIcon(blank), id);
            if (l == Look.Cat) for (int i = 0; i < 2; i++) if (still[i] != IntPtr.Zero) Win.SetSystemCursor(Win.CopyIcon(still[i]), i == 0 ? 32512u : 32649u);
            Current = l; Refresh();
        }
        void Refresh() { known.Clear(); for (int i = 0; i < Ids.Length; i++) { IntPtr h = Win.LoadCursor(IntPtr.Zero, (IntPtr)Ids[i]); if (h != IntPtr.Zero) known[h] = Kinds[i]; } }

        /// <summary>What Windows is currently showing under the pointer.</summary>
        public CursorKind Kind()
        {
            Win.CURSORINFO ci = new Win.CURSORINFO(); ci.Size = Marshal.SizeOf(ci);
            if (!Win.GetCursorInfo(ref ci)) return CursorKind.Hidden;
            if (ci.Flags != 1 || ci.Cursor == IntPtr.Zero) return CursorKind.Hidden;   // typing, video, games, touch
            CursorKind k; if (known.TryGetValue(ci.Cursor, out k)) return k;
            // Zoom pointers are no part of Windows: every browser brings its own, so they are recognised by their picture.
            // An app may hold a private copy of a cursor taken while ours was blank: treat that as the plain arrow.
            k = CursorKind.Custom; Win.ICONINFO ii;
            if (Win.GetIconInfo(ci.Cursor, out ii)) { if (ii.HotX == MarkX && ii.HotY == MarkY && ii.Color == IntPtr.Zero) k = CursorKind.Arrow; else if (ii.Color == IntPtr.Zero && ii.Mask != IntPtr.Zero) k = Magnifier(ii); if (ii.Mask != IntPtr.Zero) Win.DeleteObject(ii.Mask); if (ii.Color != IntPtr.Zero) Win.DeleteObject(ii.Color); }
            if (k == CursorKind.Custom && Invisible(ci.Cursor)) k = CursorKind.Hidden;
            if (known.Count > 400) Refresh(); known[ci.Cursor] = k; return k;
        }
        // The magnifying glass of Chrome, Edge, Firefox and everything built on them (one picture, 32 x 32, lens in the top left corner), a bit per pixel.
        static readonly ushort[] Glass = { 0x0F00, 0x3FC0, 0x7FE0, 0x7FE0, 0xFFF0, 0xFFF0, 0xFFF0, 0xFFF0, 0x7FE0, 0x7FE0, 0x3FF0, 0x0F38, 0x001C, 0x000E, 0x0007, 0x0002 };
        /// <summary>Tells a black and white zoom pointer from any other, at whatever size Windows has scaled it to.</summary>
        static CursorKind Magnifier(Win.ICONINFO ii)
        {
            using (Bitmap b = Image.FromHbitmap(ii.Mask))   // two pictures on top of each other: what is see-through, then black or white
            {
                int n = b.Width, off = 0; if (b.Height != n * 2 || n < 24 || Math.Abs(ii.HotX * 32f / n - 6) > 1 || Math.Abs(ii.HotY * 32f / n - 6) > 1) return CursorKind.Custom;
                Func<int, int, int, bool> lit = (x, y, half) => b.GetPixel((2 * x + 1) * n / 64, (2 * y + 1) * n / 64 + half * n).R > 127;
                for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++) if (lit(x, y, 0) == (x < 16 && y < 16 && (Glass[y] >> (15 - x) & 1) == 1) && ++off > 14) return CursorKind.Custom;
                if (lit(6, 6, 1) || !lit(3, 3, 1)) return CursorKind.Custom; return lit(6, 4, 1) ? CursorKind.ZoomOut : CursorKind.ZoomIn;   // only the plus has an upright
            }
        }

        /// <summary>Some apps hide the pointer by showing an empty one.</summary>
        static bool Invisible(IntPtr cursor)
        {
            Win.ICONINFO ii; if (!Win.GetIconInfo(cursor, out ii)) return false; bool nothing = false;
            if (ii.Color != IntPtr.Zero) { byte[] c = new byte[256 * 256 * 4]; int n = Win.GetBitmapBits(ii.Color, c.Length, c); nothing = n > 0 && Array.TrueForAll(c, v => v == 0); Win.DeleteObject(ii.Color); }   // not one pixel with colour or opacity
            if (ii.Mask != IntPtr.Zero) Win.DeleteObject(ii.Mask); if (nothing) return true;
            const int S = 128, Grey = unchecked((int)0xFF808080);   // on mid grey anything shows, inverted pixels too
            using (Bitmap b = new Bitmap(S, S, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(b)) { g.Clear(Color.FromArgb(Grey)); IntPtr dc = g.GetHdc(); bool ok = Win.DrawIconEx(dc, 0, 0, cursor, 0, 0, 0, IntPtr.Zero, 3); g.ReleaseHdc(dc); if (!ok) return false; }
                int[] px = new int[S * S]; BitmapData d = b.LockBits(new Rectangle(0, 0, S, S), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); Marshal.Copy(d.Scan0, px, 0, px.Length); b.UnlockBits(d);
                foreach (int p in px) if ((p & 0xFFFFFF) != (Grey & 0xFFFFFF)) return false; return true;
            }
        }

        bool covered, ready;
        /// <summary>
        /// Hides a pointer that belongs to an app, which swapping the Windows ones cannot do, while he draws it himself. Windows still tells us
        /// what it is, and brings it back by itself should this program die. Always called from one thread. False if it can't be done here.
        /// </summary>
        public bool Cover(bool on)
        {
            if (on == covered) return true;
            try
            {
                if (!ready && !(ready = Win.MagInitialize())) return false; if (on) return covered = Win.MagShowSystemCursor(false);
                Win.MagShowSystemCursor(true); Win.MagShowSystemCursor(false); Win.MagShowSystemCursor(true); covered = false; return true;   // shown just once, it may stay away until the mouse moves
            }
            catch (DllNotFoundException) { return false; } catch (EntryPointNotFoundException) { return false; }
        }
        public void Dispose() { Cover(false); if (ready) Win.MagUninitialize(); ready = false; Restore(); if (blank != IntPtr.Zero) Win.DestroyIcon(blank); blank = IntPtr.Zero; for (int i = 0; i < 2; i++) { if (still[i] != IntPtr.Zero) Win.DestroyIcon(still[i]); still[i] = IntPtr.Zero; } }
    }

    struct InputEvent { public Ev Kind; public float Value; public bool Flag; }

    /// <summary>Watches the mouse from its own thread so drawing can never make the pointer stutter. It only observes; it never blocks input.</summary>
    class MouseWatcher
    {
        public readonly ConcurrentQueue<InputEvent> Events = new ConcurrentQueue<InputEvent>(); public readonly AutoResetEvent Signal = new AutoResetEvent(false);
        public int X, Y; public volatile int LastTick; uint thread; IntPtr hook; Win.HookProc proc;
        public void Start() { Thread t = new Thread(Run); t.IsBackground = true; t.Priority = ThreadPriority.Highest; t.Start(); }
        /// <summary>Windows silently drops hooks after a long stall, so this can reinstall it.</summary>
        public void Rehook() { if (thread != 0) Win.PostThreadMessage(thread, 0x8001, IntPtr.Zero, IntPtr.Zero); }
        void Run()
        {
            proc = Hook; thread = Win.GetCurrentThreadId(); hook = Win.SetWindowsHookEx(14, proc, Win.GetModuleHandle(null), 0); Win.MSG m;
            while (Win.GetMessage(out m, IntPtr.Zero, 0, 0) > 0) if (m.M == 0x8001) { Win.UnhookWindowsHookEx(hook); hook = Win.SetWindowsHookEx(14, proc, Win.GetModuleHandle(null), 0); }
        }
        void Push(Ev e, float v, bool ctrl = false) { InputEvent i; i.Kind = e; i.Value = v; i.Flag = ctrl; Events.Enqueue(i); }
        IntPtr Hook(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                Win.MSLL d = (Win.MSLL)Marshal.PtrToStructure(l, typeof(Win.MSLL)); LastTick = Environment.TickCount;
                switch ((int)w)
                {
                    case 0x200: X = d.Pt.X; Y = d.Pt.Y; break;
                    case 0x201: Push(Ev.LeftDown, 0); break; case 0x202: Push(Ev.LeftUp, 0); break;
                    case 0x204: Push(Ev.RightDown, 0); break; case 0x205: Push(Ev.RightUp, 0); break;
                    case 0x207: Push(Ev.MiddleDown, 0); break; case 0x208: Push(Ev.MiddleUp, 0); break;
                    case 0x20A: Push(Ev.Scroll, Math.Max(-3, Math.Min(3, (short)(d.Data >> 16) / 120f)), Win.GetAsyncKeyState(0x11) < 0); break;
                }
                Signal.Set();
            }
            return Win.CallNextHookEx(hook, code, w, l);
        }
    }

    /// <summary>Follows the default output's master volume, however it is changed: keys, tray slider or an app.</summary>
    class VolumeWatcher
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumerator { [PreserveSig] int NotUsed(); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume
        {
            [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int C(); [PreserveSig] int D(); [PreserveSig] int E();
            [PreserveSig] int GetMasterVolumeLevel(out float v); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            [PreserveSig] int F(); [PreserveSig] int G(); [PreserveSig] int H(); [PreserveSig] int I(); [PreserveSig] int J();
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        readonly MouseWatcher sink; public float Level = .5f; public bool Muted, Ready;
        public VolumeWatcher(MouseWatcher s) { sink = s; }
        public void Start() { Thread t = new Thread(Run); t.IsBackground = true; t.SetApartmentState(ApartmentState.MTA); t.Start(); }
        static IVolume Open()
        {
            try
            {
                IEnumerator e = (IEnumerator)new Enumerator(); IDevice d; if (e.GetDefaultAudioEndpoint(0, 1, out d) != 0 || d == null) return null;
                Guid id = typeof(IVolume).GUID; object o; return d.Activate(ref id, 23, IntPtr.Zero, out o) == 0 ? (IVolume)o : null;
            }
            catch (COMException) { return null; }
        }
        void Run()
        {
            IVolume v = null; bool quiet = true;
            for (int n = 0; ; n++)
            {
                if (v == null || n % 40 == 39) { IVolume nv = Open(); if (v != null) Marshal.ReleaseComObject(v); quiet |= v == null; v = nv; }   // follows headphones being plugged in
                float l = 0; bool m = false;
                if (v != null && v.GetMasterVolumeLevelScalar(out l) == 0 && v.GetMute(out m) == 0)
                {
                    bool changed = Math.Abs(l - Level) > .004f || m != Muted; Level = l; Muted = m;
                    if (changed && !quiet) { InputEvent i; i.Kind = Ev.Volume; i.Value = l; i.Flag = m; sink.Events.Enqueue(i); sink.Signal.Set(); }
                    quiet = false; Ready = true;
                }
                else v = null;
                Thread.Sleep(v == null ? 1000 : 80);
            }
        }
    }
}
