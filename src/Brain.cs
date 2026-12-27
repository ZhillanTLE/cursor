// Decides what the cat is doing: input events + time -> spring-animated 3D pose and heading.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace CatCursor
{
    enum CursorKind { Arrow, IBeam, Wait, AppStarting, Cross, Hand, No, Help, SizeNS, SizeWE, SizeNWSE, SizeNESW, SizeAll, Pen, Up, Pin, Person, ZoomIn, ZoomOut, Custom, Hidden }
    enum Ev { LeftDown, LeftUp, RightDown, RightUp, MiddleDown, MiddleUp, Scroll, Volume }

    /// <summary>What he does while the mouse is left alone. Slow and small on purpose: he sits where you are reading.</summary>
    enum Idle { None, Nap, Loaf, Sploot, Knead, Watch, Wash, Purr, Ball, Yawn }

    class Brain
    {
        public readonly Scene Scene = new Scene();
        /// <summary>When set, he holds this heading (radians) instead of following the mouse. Used by the frame viewer.</summary>
        public float? LockYaw;
        /// <summary>When set, this is all he does while idle. Used by the frame viewer.</summary>
        public Idle Only = Idle.None;
        /// <summary>True while Windows shows a spinner, which needs a steady frame rate to turn smoothly.</summary>
        public bool Waiting { get { return Scene.Kind == CursorKind.Wait || Scene.Kind == CursorKind.AppStarting; } }
        /// <summary>True over something that zooms, and for a moment after Ctrl and scroll.</summary>
        bool Zooming { get { return Scene.Kind == CursorKind.ZoomIn || Scene.Kind == CursorKind.ZoomOut; } }
        public Idle Showing { get { return show; } }
        /// <summary>True once he has settled in a pose where only his breath and tail tip move, so a few frames a second will do.</summary>
        public bool Settled { get { return now - showFrom > 1.5f && (show == Idle.Nap || show == Idle.Loaf || show == Idle.Sploot); } }
        /// <summary>True while anything quick is on screen and we want the full frame rate.</summary>
        public bool Busy { get { return now - lastInput < 2.6f || (show == Idle.None ? Scene.Particles.Count > 0 : now - showFrom < 1) || Scene.VolAlpha > .02f || Math.Abs(yawVel) > .2f; } }

        readonly float[] cur = new float[P.N], vel = new float[P.N], tgt = new float[P.N];
        readonly Random rng;
        float now = 10, lastInput = 10, px, py, vx, vy, speed, move, phase, stride, moved = -9, yaw = 2.2f, yawVel, yawWant = 2.2f, accX, accY;
        bool first = true, left, right, reach, dragging, asleep;   // reach: his other paw is on the floor for a right click
        float leftX, leftY, tLeft = -9, tLeftUp = -9, tRight = -9, tRightUp = -9, tMiddle = -9, tScroll = -9, tVol = -9, tWake = -9, tNote, tZed, tChevron, tPurr;
        float scrollDir = 1, scrollSpin, volDir = 1, blinkAt = 12, lookAt, lookX, lookY, pupil = Pupils.Normal, twitchAt = 13; int twitchEar;

        public Brain() : this(Environment.TickCount) { }
        public Brain(int seed) { rng = new Random(seed); }

        static float Clamp(float v, float a, float b) { return v < a ? a : v > b ? b : v; }
        static float Sin(double a) { return (float)Math.Sin(a); }
        static float Cos(double a) { return (float)Math.Cos(a); }
        static float Wrap(float a) { while (a > Math.PI) a -= (float)(2 * Math.PI); while (a < -Math.PI) a += (float)(2 * Math.PI); return a; }
        float Rnd(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

        static void Spring(ref float x, ref float v, float to, float w, float z, float dt) { for (int i = 0; i < 3; i++) { v += (w * w * (to - x) - 2 * z * w * v) * dt / 3; x += v * dt / 3; } }

        void Emit(Fx k, float x, float y, float vx0, float vy0, float rot, float size, float life)
        {
            if (Scene.Particles.Count > 40 || (!Scene.Style.Effects && k != Fx.Ripple && k != Fx.Chevron)) return;   // those two answer what you did, the rest is decoration
            Particle p = new Particle(); p.Kind = k; p.X = x; p.Y = y; p.VX = vx0; p.VY = vy0; p.Rot = rot; p.Size = size; p.Life = life; Scene.Particles.Add(p);
        }
        /// <summary>Seconds after the last movement before he settles down.</summary>
        float Rest { get { return Scene.Style.Nap > 0 ? Scene.Style.Nap : 1e9f; } }
        public const float KneadRate = 2.5f, BallRate = 1.6f, YawnSecs = 3.6f;
        const float Late = 90;   // left alone this long, he mostly sleeps
        static readonly Idle[] Calm = { Idle.Nap, Idle.Nap, Idle.Loaf, Idle.Loaf, Idle.Sploot, Idle.Sploot, Idle.Watch, Idle.Watch, Idle.Knead, Idle.Wash, Idle.Purr };   // twice is twice as likely
        Idle show, last; float showFrom, showTill;

        /// <summary>Draws the next thing to do, never the same one twice running.</summary>
        void Next(float idle)
        {
            bool opening = show == Idle.None; Idle n = last;
            if (Only != Idle.None) n = Only;
            else if (idle > Rest + Late && last != Idle.Nap) n = Idle.Nap;
            else if (!opening && last == Idle.Nap && rng.Next(3) == 0) n = Idle.Yawn;
            else if (!opening && last != Idle.Ball && idle < Rest + Late && rng.Next(10) == 0) n = Idle.Ball;   // the liveliest one: rare, and never first
            else while (n == last) n = Calm[rng.Next(Calm.Length)];
            show = last = n; showFrom = now; showTill = now + (Only != Idle.None ? 1e9f : Secs(n) * (n == Idle.Nap && idle > Rest + Late ? 4 : 1));
        }
        float Secs(Idle i)
        {
            switch (i)
            {
                case Idle.Nap: return Rnd(15, 25);
                case Idle.Loaf: case Idle.Sploot: return Rnd(12, 20);
                case Idle.Watch: return Rnd(10, 16);
                case Idle.Knead: return Rnd(8, 12);
                case Idle.Ball: return 2 * (float)Math.PI / BallRate * 2;
                case Idle.Yawn: return YawnSecs;
                default: return Rnd(5, 7);
            }
        }
        void Wake()
        {
            if (asleep && now - showFrom > 8.7f) { tWake = now; PointF h = Scene.HeadTop; Emit(Fx.Exclaim, h.X, h.Y - 34, 0, -8, 0, 1, .7f); }
            if (show == Idle.Nap) foreach (Particle q in Scene.Particles) if (q.Kind == Fx.Zed) q.Life = Math.Min(q.Life, q.Age + .12f);
            asleep = false; lastInput = now;
        }
        public void InitVolume(float level, bool muted) { Scene.VolLevel = level; Scene.VolMuted = muted; }

        public void OnEvent(Ev e, float value, bool flag)
        {
            Wake(); PointF h = Scene.HeadTop;
            switch (e)
            {
                case Ev.LeftDown:
                    left = true; tLeft = now; leftX = px; leftY = py; if (Zooming) { Zoom(Scene.Kind == CursorKind.ZoomIn); break; } Emit(Fx.Ripple, 0, 0, 0, 0, 0, 30, .5f);
                    for (int i = 0; i < 6; i++)
                    {   // sparks fan out on the side away from his body, as in the reference
                        double a = yaw + (i - 2.5) * .5; float c = Cos(a), s = Sin(a) * Cam.SinP;
                        Emit(Fx.Spark, c * 13, s * 13, c * 44, s * 44, (float)(Math.Atan2(s, c) * 180 / Math.PI), .9f, .3f);
                    }
                    break;
                case Ev.LeftUp: left = false; dragging = false; tLeftUp = now; break;
                case Ev.RightDown: right = true; tRight = now; Emit(Fx.Ripple, 0, 0, 0, 0, 0, 30, .5f); Emit(Fx.Heart, h.X - 9, h.Y - 4, -7, -24, -12, 1, 1); Emit(Fx.Heart, h.X + 12, h.Y - 10, 8, -18, 14, .7f, .85f); break;
                case Ev.RightUp: right = false; tRightUp = now; break;
                case Ev.MiddleDown:
                    tMiddle = now; PointF m = Scene.Screen(-44, 22, 0);
                    for (int i = 0; i < 9; i++) Emit(Fx.Puff, m.X + Rnd(-18, 18), m.Y + Rnd(-14, 14), Rnd(-55, 55), Rnd(-55, 10), Rnd(0, 360), Rnd(.7f, 1.1f), Rnd(.5f, .9f));
                    break;
                case Ev.Scroll: if (flag) { zoomIn = value > 0; zoomTill = now + .8f; Zoom(zoomIn); break; } scrollDir = value > 0 ? 1 : -1; scrollSpin = Clamp(scrollSpin + value * 420, -1500, 1500); tScroll = now; break;
                case Ev.Volume:
                    if (Math.Abs(value - Scene.VolLevel) > .001f) volDir = value > Scene.VolLevel ? 1 : -1;
                    Scene.VolLevel = value; Scene.VolMuted = flag; tVol = now; break;
            }
        }

        /// <summary>One step closer or further away: he pops along with it, and little signs fly out of his glass or are sucked into it.</summary>
        void Zoom(bool closer)
        {
            growV = closer ? 4.2f : -4; bigV = closer ? 5 : 1.5f; Emit(Fx.Ripple, 0, 0, 0, 0, closer ? 0 : 180, 36, .5f);
            for (int i = 0; i < 5; i++) { float a = yaw + (i - 2) * .62f, c = Cos(a), s = Sin(a) * .8f, r = closer ? 18 : 47, v = closer ? 62 : -66; Emit(closer ? Fx.Plus : Fx.Minus, c * r, s * r, c * v, s * v, 0, i % 2 == 0 ? 1 : .75f, .45f); }
        }
        float zoomTill = -9, lensV, sideV, side, growV, bigV, held; bool zoomIn;
        /// <summary>His magnifying glass, and how big he looks through it: closer for zoom in, a kitten at the wrong end of it for zoom out.</summary>
        void Lens(float dt, bool peer)
        {
            Scene s = Scene; bool on = Zooming, into = s.Kind == CursorKind.ZoomIn; if (on && s.Lens < .05f) { side = into ? 0 : 1; sideV = 0; s.Lens = .45f; }   // never a moment without a pointer
            Spring(ref s.Lens, ref lensV, on ? 1 : 0, on ? 17 : 24, on ? .5f : 1, dt); if (!on && s.Lens < .03f) s.Lens = lensV = 0;
            if (on) Spring(ref side, ref sideV, into ? 0 : 1, 13, .62f, dt); s.Turn = side * (float)Math.PI;
            Spring(ref s.Zoom, ref growV, !peer ? 1 : into ? 1.12f : .76f, 13, .42f, dt); Spring(ref s.Big, ref bigV, !peer ? 1 : into ? 1.24f : 1.16f, 13, .42f, dt); s.Zoom = Clamp(s.Zoom, .5f, 1.27f); s.Big = Clamp(s.Big, .8f, 1.5f);
            held += ((peer ? 1 : 0) - held) * (1 - (float)Math.Exp(-dt * 14)); PointF a = s.Screen(s.Pose[P.FR], s.Pose[P.FR + 1], s.Pose[P.FR + 2]), b = s.Screen(s.Pose[P.FL], s.Pose[P.FL + 1], s.Pose[P.FL + 2]);
            inLeft += ((Holder == P.FL ? 1 : 0) - inLeft) * (1 - (float)Math.Exp(-dt * 16)); PointF p = new PointF(a.X + (b.X - a.X) * inLeft, a.Y + (b.Y - a.Y) * inLeft);   // passed from paw to paw
            float real = 1 / s.Style.Size, rest = 19 * real; s.Grip = new PointF(rest + (p.X - rest) * held, rest + (p.Y - rest) * held); // put down, it lies there like any other pointer
        }
        /// <summary>On the move he trots along behind his glass.</summary>
        void Peer(bool into, bool tap)
        {
            Set(P.ChF, -23, P.ChU, 20, P.RuF, -56, P.RuU, 28, P.HdF, -10, P.HdU, 29, P.HdPitch, -8, P.HdRoll, 9, P.EarL, -8, P.EarR, -8, P.Eye, 1.1f, P.Pupil, Pupils.Big, P.TailE, 44, P.TailEc, 34, P.TailW, 30, P.FR, 3, P.FR + 1, 12, P.FR + 2, 4, P.LookX, 0, P.LookY, .5f);
            if (tap) { tgt[P.ChU] -= 5; tgt[P.HdU] -= 6; tgt[P.FR + 1] -= 4; }
        }
        /// <summary>The paw round the handle. Standing up, it is the far one, reaching across his chest.</summary>
        int Holder { get { return appraise && hand > 0 ? P.FL : P.FR; } }
        float inLeft;
        bool appraise; float hand = 1, aside, low;   // hand: 1 has the glass on his right, -1 on his left
        /// <summary>
        /// Once it stops he stands up like a jeweller: glass held out beside his face, one eyebrow up, not impressed at all. The glass stays
        /// on the pointer, so everything is worked out from there: he stands next to it, his eyes level with it, his paw round the handle.
        /// </summary>
        void Appraise(bool into, bool tap, float gapR, float gapB)
        {
            Scene s = Scene; float real = 1 / s.Style.Size, z = Math.Max(.5f, s.Zoom), sn = Sin(yaw), cs = Cos(yaw); hand = gapR < 95 ? -1 : 1;
            Set(P.ChF, -25, P.ChU, 33, P.RuF, -29, P.RuU, 17, P.RuR, 16, P.Arch, 0, P.HdF, -21, P.HdU, 53, P.HdYaw, hand * 13, P.HdPitch, 10, P.HdRoll, hand * -9, P.EarL, hand > 0 ? 16 : -6, P.EarR, hand > 0 ? -6 : 16,
                P.Eye, into ? 1 : .85f, P.Pupil, Pupils.Max, P.LookX, hand, P.LookY, .1f, P.TailE, 4, P.TailEc, 40, P.TailY, hand * 62, P.TailYc, 30, P.TailL, 46, P.TailW, 14);
            Paws(-14, 20, 9, -14, 20, -9, -17, PawU, 10, -17, PawU, -10);
            aside = hand * (18 * real + 9 + 19 * z * s.Big) / z; low = (2 + .788f * 53) / Cam.SinP + 21; low = Math.Min(low, Math.Max(0, (gapB - 8) / z / Cam.SinP + 17));
            int p = Holder; if (sn > .45f)
            {
                float f = -8, x = 3 * hand * real / z, y = 27 * real / z, side = (f * cs + aside - x) / sn; tgt[p] = f; tgt[p + 2] = Clamp(side, -40, 40); tgt[p + 1] = Clamp(((f * sn + side * cs + low) * Cam.SinP - y) / Cam.CosP, 8, 60);
            }
            if (tap) { tgt[P.HdF] += 5; tgt[P.HdRoll] -= hand * 6; }
        }

        /// <param name="x">Pointer position in cat units.</param>
        /// <param name="gapL">Room between the pointer and each edge of the screen, in cat units.</param>
        public void Update(float dt, float x, float y, float gapL, float gapT, float gapR, float gapB, CursorKind kind)
        {
            dt = Clamp(dt, .0005f, .1f); now += dt; Scene.Time = now; if (now < zoomTill) kind = zoomIn ? CursorKind.ZoomIn : CursorKind.ZoomOut; Scene.Kind = kind;
            if (first) { px = x; py = y; if (LockYaw != null) yaw = yawWant = LockYaw.Value; }
            float dx = x - px, dz = (y - py) / Cam.SinP; px = x; py = y;     // movement across the floor
            float f = 1 - (float)Math.Exp(-dt * 16); vx += (dx / dt - vx) * f; vy += (dz / dt - vy) * f; speed = (float)Math.Sqrt(vx * vx + vy * vy);
            float step = (float)Math.Sqrt(dx * dx + dz * dz); if (step > 0) moved = now;
            if (step * step > 400 * dt * dt) Wake();
            move += (Clamp((speed - 35) / 260, 0, 1) - move) * (1 - (float)Math.Exp(-dt * 12));
            if (left && !dragging && Math.Abs(x - leftX) + Math.Abs(y - leftY) > 7) dragging = true;
            reach = !dragging && (now - tRight < .13f || (right && now - tRight < 3 && move < .2f));
            float idle = now - lastInput; if (Zooming) idle = Math.Max(0, idle - 4); bool waiting = Waiting; if (waiting) idle = Math.Min(idle, 1);
            if (waiting || idle < Rest) show = Idle.None; else if (show == Idle.None || now > showTill) Next(idle);
            float shown = now - showFrom; asleep = show == Idle.Nap && shown > .7f;
            float turn = Heading(dt, dx, dz, idle, gapL, gapT, gapR, gapB);

            // ---- pick a target pose ----
            float w = 17, z = .72f; bool ball = false; float ballF = 11, ballU = 0; bool atViewer = false;
            Stand(); bool tap = left || now - tLeft < .13f, press = tap || reach, volOn = now - tVol < 1.7f;
            peer = Zooming && !dragging && !reach && !volOn && show == Idle.None; if (peer) press = false; appraise = peer && move < (appraise ? .3f : .12f);
            if (dragging) { Drag(); w = 22; }
            else if (appraise) { Appraise(kind == CursorKind.ZoomIn, tap, gapR, gapB); w = tap ? 30 : 14; z = .62f; }
            else if (peer) { Peer(kind == CursorKind.ZoomIn, tap); w = tap ? 34 : 15; z = .6f; }
            else if (press) { Press(tap, reach); w = 48; z = .8f; }
            else if (show != Idle.None && !volOn) { ball = IdleShow(shown, ref ballF, ref ballU); w = shown > 1 && (show == Idle.Wash || show == Idle.Ball) ? 14 : 7; z = 1; }   // eases into everything
            if (!dragging && !press && !peer && now - tLeftUp < .16f) { tgt[P.FR] = -6; tgt[P.FR + 1] = 17; tgt[P.HdU] += 3; w = 34; }
            if (!dragging && !press && !peer && now - tRightUp < .16f) { tgt[P.FL] = -6; tgt[P.FL + 1] = 17; tgt[P.HdU] += 3; w = 34; }
            if (idle > .8f && !peer && show != Idle.Nap && show != Idle.Ball && show != Idle.Watch && show != Idle.Sploot && move < .2f) atViewer = true;
            if (now - tScroll < .55f && !dragging && !press && !peer)
            {   // scroll: paddle the ball
                ball = true; w = 30; float k = Sin(now * 24) * 4, c = Cos(now * 24) * 3;
                Set(P.FR, 3 + k, P.FR + 1, 14 + c, P.FR + 2, 4, P.FL, 3 - k, P.FL + 1, 14 - c, P.FL + 2, -4, P.ChU, 24, P.HdU, tgt[P.HdU] - 5, P.HdPitch, scrollDir > 0 ? 24 : -20, P.LookY, -scrollDir, P.Pupil, Pupils.Big, P.EarL, -6, P.EarR, -6);
                if (now - tChevron > .16f) { tChevron = now; Emit(Fx.Chevron, (Cos(yaw) > 0 ? 30 : -30), scrollDir > 0 ? 4 : -8, 0, -scrollDir * 48, scrollDir > 0 ? 0 : 180, .85f, .42f); }
            }
            if (waiting) { ball = true; Set(P.FR, 2 + Sin(now * 9) * 4, P.FR + 1, 14, P.FR + 2, 2, P.HdPitch, -16); scrollSpin = -420; }
            if (volOn && !left) { atViewer = true; Volume(ref w); }
            if (kind == CursorKind.No && show != Idle.Nap) { Set(P.EarL, 34, P.EarR, 34, P.Eye, .55f, P.HdYaw, Sin(now * 13) * 26); w = 30; }
            if (kind == CursorKind.Hand && !press && !dragging) { tgt[P.Pupil] = Pupils.Big; tgt[P.EarL] -= 6; tgt[P.EarR] -= 6; if (move < .2f && show == Idle.None) tgt[P.FR + 1] = 12; tgt[P.TailEc] += 20; }
            if (kind == CursorKind.Help) tgt[P.HdRoll] = 16;
            if (now - tWake < .4f) { tgt[P.Fluff] = 1.4f; tgt[P.Eye] = 1.12f; tgt[P.Pupil] = Pupils.Medium; w = 40; }
            // the head leads every turn, and glances back at you when there is something to say
            if (kind != CursorKind.No && !asleep)
            {
                float toYou = Wrap((float)Math.PI / 2 - yaw), lead = turn * .7f + (Math.Abs(toYou) < 1.9f ? toYou * .22f : 0); if (atViewer) lead = Wrap((float)Math.PI / 2 - yaw) * .82f;
                tgt[P.HdYaw] = Clamp(tgt[P.HdYaw] + lead * 57.3f, -82, 82); if (atViewer) tgt[P.HdPitch] = Math.Max(tgt[P.HdPitch], 8);
            }
            // no headroom at the top of the screen: duck, and tuck in underneath the pointer
            float duck = appraise ? 0 : Clamp((60 - gapT) / 45, 0, 1); if (press || dragging) duck *= .85f;
            if (duck > 0)
            {
                tgt[P.HdU] = Math.Min(tgt[P.HdU], 40.5f - 14.5f * duck); tgt[P.ChU] = Math.Min(tgt[P.ChU], 27.5f - 8.5f * duck); tgt[P.RuU] = Math.Min(tgt[P.RuU], 27.5f - 6.5f * duck); tgt[P.HdPitch] += 10 * duck;
                tgt[P.TailE] = Math.Min(tgt[P.TailE], 48 - 40 * duck); tgt[P.TailEc] = Math.Min(tgt[P.TailEc], 42 - 30 * duck);
            }
            Scene.Down += ((appraise ? low : duck * 74) - Scene.Down) * (1 - (float)Math.Exp(-dt * 16)); Scene.Aside += ((appraise ? aside : 0) - Scene.Aside) * (1 - (float)Math.Exp(-dt * 16));
            Scene.Brow += ((appraise ? hand : 0) - Scene.Brow) * (1 - (float)Math.Exp(-dt * (appraise ? 7 : 16)));   // the eyebrow comes last
            Blink(idle);

            if (first) { Array.Copy(tgt, cur, P.N); first = false; }
            for (int s = 0; s < 3; s++)
                for (int i = 0; i < P.N; i++)
                {
                    float ww = i == P.Eye || i == P.Wink ? 48 : w, zz = i == P.Eye || i == P.Fluff || i == P.Pupil ? 1 : z, h = dt / 3; if (dt > .04f) ww = Math.Min(ww, 24);
                    vel[i] += (ww * ww * (tgt[i] - cur[i]) - 2 * zz * ww * vel[i]) * h; cur[i] += vel[i] * h;
                }
            bool still = press || show != Idle.None || ball || appraise; Compose(dt, press, step, still); Lens(dt, peer); Effects(dt, ball, ballF, ballU, idle);
        }

        /// <summary>Turns towards where the pointer travels; the body always swings round behind it.</summary>
        float Heading(float dt, float dx, float dz, float idle, float gl, float gt, float gr, float gb)
        {
            float k = (float)Math.Exp(-dt * 5); accX = accX * k + dx; accZ = accZ * k + dz;
            if (LockYaw != null) yawWant = LockYaw.Value;
            else if (appraise) yawWant = 1.57f;
            else
            {
                if (accX * accX + accZ * accZ > 13 * 13 && !((left || reach) && !dragging)) yawWant = (float)Math.Atan2(accZ, accX);
                else if (idle > Rest && !left && !reach) yawWant = Cos(yaw) < 0 ? 2.2f : .94f;    // settle in a three-quarter view, face to you
                // keep his body on the screen: swing it to the inside of any edge we are close to
                // straight up would put his head on top of whatever you are pointing at, so veer to one side
                if (Sin(yawWant) < 0 && Math.Abs(Cos(yawWant)) < .55f) yawWant = (Cos(yawWant) < 0 || (Cos(yawWant) < .1f && Cos(yaw) < 0)) ? -2.15f : -.99f;
                float far = Scene.Tip == "arrow" ? 22 : 0, ix = gl < 58 + far ? 1 : gr < 58 + far ? -1 : 0, iz = gb < 24 + far ? -1 : 0;
                if (gt < 60 && !left && !reach) { float side = Math.Abs(Cos(yawWant)) > .1f ? Cos(yawWant) : Cos(yaw); if (ix != 0) side = -ix; yawWant = side < 0 ? 2.95f : .19f; }   // side-on, tucked in below (see duck)
                else if ((ix != 0 || iz != 0) && !left && !reach)
                {
                    float hx = Cos(yawWant), hz = Sin(yawWant); if (ix != 0 && -hx * ix < .5f) hx = -ix * .8f; if (iz != 0 && -hz * iz < .5f) hz = -iz * .8f; yawWant = (float)Math.Atan2(hz, hx);
                }
            }
            float diff = Wrap(yawWant - yaw); float ww = idle > Rest ? 5.5f : 15;
            for (int i = 0; i < 2; i++) { yawVel += (ww * ww * Wrap(yawWant - yaw) - 1.9f * ww * yawVel) * dt / 2; yaw += yawVel * dt / 2; }
            yaw = Wrap(yaw); Scene.Yaw = yaw; return diff;
        }
        float accZ { get { return accY; } set { accY = value; } }

        void Set(params float[] kv) { for (int i = 0; i < kv.Length; i += 2) tgt[(int)kv[i]] = kv[i + 1]; }
        void Paws(float frF, float frU, float frS, float flF, float flU, float flS, float hrF, float hrU, float hrS, float hlF, float hlU, float hlS)
        {
            float[] a = { frF, frU, frS, flF, flU, flS, hrF, hrU, hrS, hlF, hlU, hlS }; Array.Copy(a, 0, tgt, P.FR, 12);
        }

        const float PawU = 4.8f;
        void Stand()
        {
            Set(P.ChF, -20, P.ChU, 27.5f, P.ChS, 0, P.RuF, -55, P.RuU, 27.5f, P.RuS, 0, P.ChR, 12, P.RuR, 13.4f, P.Arch, -.5f, P.HdF, -9, P.HdU, 40.5f, P.HdS, 0, P.HdYaw, 0, P.HdPitch, 6, P.HdRoll, 0,
                P.EarL, 0, P.EarR, 0, P.Eye, 1, P.Pupil, pupil, P.Happy, 0, P.Wink, 0, P.Mouth, 0, P.Tongue, 0, P.LookX, lookX, P.LookY, lookY,
                P.TailE, 34, P.TailEc, 44, P.TailY, 0, P.TailYc, 0, P.TailL, 47, P.TailW, 24, P.Fluff, 1);
            Paws(-17, PawU, 6.2f, -17, PawU, -6.2f, -56, PawU, 8.2f, -56, PawU, -8.2f);   // straight under shoulders and hips; Gait() moves them
        }
        void Press(bool one, bool other)
        {   // reference 2: nose down, bum up, tail like an exclamation mark
            Set(P.ChF, -25, P.ChU, 18, P.RuF, -57, P.RuU, 28, P.HdF, -13, P.HdU, 22, P.HdPitch, -26, P.TailE, 60, P.TailEc, 24, P.TailW, 8, P.LookX, 0, P.LookY, 1, P.Pupil, Pupils.Big, P.EarL, 10, P.EarR, 10);
            if (one) { tgt[P.FR] = -3; tgt[P.FR + 1] = 4; tgt[P.FR + 2] = 1; }
            if (other) { tgt[P.FL] = -3; tgt[P.FL + 1] = 4; tgt[P.FL + 2] = -1; }
            float side = (one ? 1 : 0) - (other ? 1 : 0); tgt[P.HdS] -= side * 6; tgt[P.ChS] -= side * 2.5f; tgt[P.HdRoll] += side * 11;   // lean away from the paw that reaches, so you can see which one it is
        }
        void Drag()
        {   // reference 3: long stretch, paws clamped on whatever is being dragged
            float tug = Clamp(speed * .015f, 0, 9);
            Set(P.ChF, -35 - tug * .5f, P.ChU, 15, P.ChR, 13.5f, P.RuF, -71 - tug, P.RuU, 27, P.Arch, -3, P.HdF, -22 - tug * .2f, P.HdU, 23, P.HdPitch, -6, P.TailE, 66, P.TailEc, 34, P.TailW, 20, P.EarL, 16, P.EarR, 16, P.LookY, .6f, P.Pupil, Pupils.Big);
            Paws(-4, 4.6f, 5, -5, 4.6f, -5.5f, -69 - tug, 5, 11.5f, -73 - tug, 5, -11.5f);
        }
        void Sit()
        {
            Set(P.ChF, -24, P.ChU, 25, P.RuF, -43, P.RuU, 17.5f, P.RuR, 19.5f, P.Arch, 1, P.HdF, -14, P.HdU, 43, P.TailE, -14, P.TailEc, 22, P.TailY, -30, P.TailYc, -75, P.TailL, 54, P.TailW, 14);
            Paws(-8, 5, 6, -9, 5, -6, -25, 5, 16, -25, 5, -16);
        }

        /// <summary>Pose for the current idle act, t seconds in. Returns true when the ball is out.</summary>
        bool IdleShow(float t, ref float bf, ref float bu)
        {
            if (show == Idle.Nap)
            {   // curled into a doughnut, tail over his feet
                Set(P.ChF, -30, P.ChU, 13.5f, P.ChS, -9, P.RuF, -42, P.RuU, 15.5f, P.RuS, 15, P.ChR, 15, P.RuR, 18, P.Arch, 0, P.HdF, -15, P.HdU, 14, P.HdS, -10, P.HdYaw, 12, P.HdPitch, 2, P.HdRoll, 10,
                    P.TailE, -8, P.TailEc, 0, P.TailY, -138, P.TailYc, -125, P.TailL, 66, P.TailW, 3, P.EarL, 10, P.EarR, 10, P.Eye, Clamp(1 - t / .6f, 0, 1));
                Paws(-7, 5, 3, -14, 5, -9, -25, 5, 17, -30, 5, 8); return false;
            }
            Set(P.Pupil, Pupils.Medium);   // the restless pupils belong to the standing cat
            if (show == Idle.Loaf)
            {   // paws tucked away, eyes nearly shut
                Set(P.ChF, -26, P.ChU, 16, P.RuF, -46, P.RuU, 16.5f, P.ChR, 15, P.RuR, 18.5f, P.Arch, 1, P.HdF, -14, P.HdU, 30, P.Eye, Drowsy(t, .78f), P.LookX, 0, P.LookY, .3f);
                TailRound(); Paws(-17, 5, 5, -17, 5, -5, -38, 5, 11, -38, 5, -11); return false;
            }
            if (show == Idle.Sploot)
            {   // flat out, chin on the floor, back legs trailing
                Set(P.ChF, -30, P.ChU, 13, P.RuF, -62, P.RuU, 14, P.ChR, 14, P.RuR, 17, P.Arch, -1, P.HdF, -15, P.HdU, 17, P.HdPitch, 2, P.HdRoll, 5, P.EarL, 8, P.EarR, 8, P.Eye, Drowsy(t, .78f), P.LookX, 0, P.LookY, .2f,
                    P.TailE, -4, P.TailEc, 4, P.TailY, 14, P.TailYc, 30, P.TailL, 50, P.TailW, 8);
                Paws(-4, 5, 9, -6, 5, -9, -82, 5, 12, -80, 5, -13); return false;
            }
            if (show == Idle.Knead)
            {   // makes biscuits, one slow paw after the other
                float k = Sin(t * KneadRate); Set(P.ChF, -26, P.ChU, 18, P.ChS, k * .8f, P.RuF, -48, P.RuU, 16.5f, P.ChR, 14, P.RuR, 18.5f, P.HdF, -15, P.HdU, 31, P.HdRoll, k * 2, P.Happy, 1);
                TailRound(); Paws(-6 + 2 * k, 5 + 3.5f * Math.Max(0, k), 5.5f, -6 - 2 * k, 5 + 3.5f * Math.Max(0, -k), -5.5f, -38, 5, 13, -38, 5, -13); return false;
            }
            Sit();
            if (show == Idle.Watch)
            {   // sits and lets his eyes wander over the screen
                float a = Sin(t * .6f); TailRound(); Set(P.HdYaw, a * 32, P.HdRoll, a * 4, P.LookX, a * .7f, P.LookY, .1f); return false;
            }
            if (show == Idle.Wash)
            {   // wash that paw
                float k = t * 5; Set(P.FR, 1 + Sin(k) * 1.2f, P.FR + 1, 32 + Cos(k) * 2.2f, P.FR + 2, 4, P.HdF, -14, P.HdU, 40 + Sin(k) * 1.2f, P.HdRoll, 12, P.HdYaw, 10, P.HdPitch, -14, P.Eye, .1f, P.Tongue, .55f + .45f * Sin(k)); return false;
            }
            if (show == Idle.Ball)
            {   // roll the blue ball about
                float k = t * BallRate, sw = Sin(k); bf = 14 + 9 * (.5f - .5f * Cos(k)); bu = 0; scrollSpin = -sw * 260;
                Stand(); Set(P.ChF, -24, P.ChU, 18, P.RuU, 27, P.HdF, -12, P.HdU, 27, P.HdPitch, -10, P.FR, 1 + 7 * Math.Max(0, sw), P.FR + 1, 5 + 7 * Math.Max(0, -sw), P.FR + 2, 2, P.Pupil, Pupils.Big, P.TailW, 18, P.EarL, -6, P.EarR, -6); return true;
            }
            if (show == Idle.Yawn)
            {   // big stretch and yawn
                Drag(); float y = Sin(Clamp(t / YawnSecs, 0, 1) * Math.PI); Set(P.Mouth, 1.15f * y, P.Eye, 1 - 1.1f * y, P.HdRoll, 8 * y, P.HdPitch, 22 * y, P.HdU, 23 + 8 * y, P.EarL, 24 * y, P.EarR, 24 * y, P.TailW, 10); return false;
            }
            Set(P.HdRoll, 12, P.Happy, 1);
            return false;
        }
        /// <summary>Half-open eyes that now and then close for a slow second.</summary>
        static float Drowsy(float t, float open) { return open * Clamp(2.2f - 2.6f * Sin(t * .9f), 0, 1); }
        void TailRound() { Set(P.TailE, -10, P.TailEc, 0, P.TailY, -105, P.TailYc, -115, P.TailL, 60, P.TailW, 4); }

        void Volume(ref float w)
        {
            w = 26; float lv = Scene.VolLevel;
            if (Scene.VolMuted || lv < .005f) Set(P.EarL, 62, P.EarR, 62, P.Eye, 0, P.HdPitch, -6, P.Fluff, .94f);
            else if (volDir > 0)
            {   // sing louder the louder it is
                Set(P.Mouth, (.45f + .6f * lv) * (.7f + .3f * Sin(now * 18)), P.Happy, 1, P.HdRoll, Sin(now * 9) * 7, P.HdPitch, 20, P.Fluff, 1 + .22f * lv, P.TailW, 45);
                if (now - tNote > .3f - .14f * lv) { tNote = now; PointF h = Scene.HeadTop; float sd = rng.Next(2) == 0 ? -1 : 1; Emit(Fx.Note, h.X + sd * 20, h.Y + 6, sd * Rnd(6, 20), Rnd(-36, -22), Rnd(-16, 16), .75f + .45f * lv, .9f); }
            }
            else Set(P.EarL, 30, P.EarR, 30, P.Eye, .6f, P.HdU, tgt[P.HdU] - 5, P.TailW, 10, P.TailE, 20);
        }

        void Blink(float idle)
        {
            if (now > blinkAt) { if (now < blinkAt + .1f) tgt[P.Eye] = 0; else blinkAt = now + (rng.Next(5) == 0 ? .16f : Rnd(1.8f, 5)); }
            if (now > twitchAt) { if (now < twitchAt + .12f) tgt[twitchEar] += 26; else { twitchAt = now + Rnd(2.5f, 7); twitchEar = rng.Next(2) == 0 ? P.EarL : P.EarR; } }
            if (now > lookAt) { if (idle < 1.2f) { lookX = 0; lookY = .4f; pupil = Pupils.Normal; lookAt = now + .3f; } else { lookX = Rnd(-1, 1); lookY = Rnd(-.6f, .8f); pupil = rng.Next(5) == 0 ? Pupils.Max : Rnd(Pupils.Medium, Pupils.Big); lookAt = now + Rnd(.9f, 2.6f); } }
            if (twitchEar == 0) twitchEar = P.EarL;
        }

        /// <summary>Layers gait, breathing, turning and the somersault on top of the sprung pose.</summary>
        void Compose(float dt, bool press, float step, bool still)
        {
            float[] o = Scene.Pose; Array.Copy(cur, o, P.N); o[P.TailW] *= Scene.Style.Tail;
            float br = Sin(now * (asleep ? 1.7 : 2.7)), am = asleep ? 1 : .5f; o[P.ChR] += br * am * .6f; o[P.RuR] += br * am * .6f; o[P.HdU] += br * am;
            float run = Run(speed), tau = 2 * (float)Math.PI; Gait(o, dt, step + Math.Abs(yawVel) * dt * 26, run, still);
            float m = stride * (now - moved < .15f || Math.Abs(yawVel) > .5f ? 1 : 0); sway += (m - sway) * (1 - (float)Math.Exp(-dt * 10));
            float roll = Sin(phase * tau + .6f), nod = Sin(phase * 2 * tau) * Scene.Style.Bounce; o[P.RuS] += roll * 1.5f * sway; o[P.ChS] -= roll * 1.1f * sway;   // hips and shoulders roll over the planted paws
            o[P.ChU] += nod * .9f * sway; o[P.RuU] -= nod * .9f * sway; o[P.HdU] += nod * .7f * sway; o[P.HdF] += Sin(phase * 2 * tau + 1) * .8f * sway;
            if (run > 0) { float k = Sin(phase * tau) * run * sway; o[P.Arch] += k * 5; o[P.ChU] += k * 2.5f; o[P.RuU] -= k * 2.5f; }
            // spine bends into the turn, haunches swing wide
            float bend = Clamp(yawVel * 1.1f, -9, 9); if (!asleep) { o[P.RuS] -= bend; o[P.HR + 2] -= bend; o[P.HL + 2] -= bend; o[P.HdS] += bend * .3f; }
            for (int q = P.FR; q <= P.HL; q += 3) o[q + 1] = Math.Max(o[q + 1], 4.4f);
            Scene.TailPhase += dt * (asleep ? 1 : 2.1f + (now - tRight < 1 ? 9 : 0) + move * 5 + (dragging ? 4 : 0));
            Scene.TailBend += (-Clamp(speed * .022f, 0, 38) * (press || dragging || asleep ? 0 : 1) - Scene.TailBend) * (1 - (float)Math.Exp(-dt * 9));   // streams out behind when running

            // middle click: somersault, land, squash
            float u = (now - tMiddle) / .62f; Scene.Flip = 0; Scene.Jump = 0;
            if (u >= 0 && u < 1) { float e = u * u * (3 - 2 * u); Scene.Flip = tau * e; Scene.Jump = 34 * Sin(u * Math.PI); o[P.Fluff] += .2f; o[P.Eye] = 1.1f; }
            else if (u >= 1 && u < 1.5f) { float q = Sin((u - 1) * 2 * Math.PI) * 5; o[P.HdU] -= q * 1.5f; o[P.ChU] -= q; o[P.RuU] -= q; }
            u = now - tWake; if (u < .35f) Scene.Jump += 12 * Sin(u / .35 * Math.PI);

            bool glyph = Scene.Kind == CursorKind.IBeam || (Scene.Kind >= CursorKind.SizeNS && Scene.Kind <= CursorKind.SizeAll) || Scene.Kind == CursorKind.Cross || Scene.Kind == CursorKind.No;
            float back = glyph && !dragging ? 13 : Math.Min(13, Scene.Down * .5f);
            if (Scene.Tip == "arrow")
            {   // stay a step behind the arrow, and one more where he comes from the side its tail points to; pounce up to it, not over it
                float side = Math.Max(0, -Cos(yaw) * .5f - Sin(yaw) * .85f); back = (press ? 12 : 22) + side * 18 / Scene.Style.Size;
            }
            if (Zooming) back = ((Scene.Kind == CursorKind.ZoomIn ? 15 : 10) + 20 / Scene.Style.Size) / Scene.Zoom;   // just behind his glass, whatever size he is
            if (appraise) back = 0;
            Scene.Back += (back - Scene.Back) * (1 - (float)Math.Exp(-dt * 18));
        }
        float sway; bool peer;   // peer: he is looking through his magnifying glass
        static float Run(float speed) { return Clamp((speed - 750) / 700, 0, 1); }
        /// <summary>Ground covered by one full cycle of four steps.</summary>
        static float Reach(float speed) { return 27 + 15 * Run(speed); }
        /// <summary>Step cycles per second. Follows the distance exactly until his legs can't go any faster.</summary>
        public static float Cadence(float speed) { return Math.Min(speed / Reach(speed), 2.9f + 1.5f * Run(speed)); }

        static readonly int[] Order = { P.HL, P.FL, P.HR, P.FR };   // the way cats really walk
        /// <summary>
        /// Walks by distance, not by time: a quarter cycle is one paw. A planted paw stays where it is on the floor while the
        /// body passes over it, then swings forward. When the pointer stops he finishes the step he is in and holds the stride.
        /// </summary>
        void Gait(float[] o, float dt, float dist, float run, bool still)
        {
            bool going = now - moved < .09f || Math.Abs(yawVel) > .5f; float rate = Math.Min(dist / dt / Reach(speed), 2.9f + 1.5f * run);
            if (going) phase += rate * dt;
            float q = phase * 4, left = (float)Math.Ceiling(q - .02f) - q;                      // a paw is in the air: put it down
            if (left > .02f && run < .05f) phase += Math.Min(left / 4, Math.Max(0, 2.2f - (going ? rate * 4 : 0)) * dt);
            float want = still ? 0 : dragging ? .6f : now - moved < .7f ? 1 : .5f; stride += (want - stride) * (1 - (float)Math.Exp(-dt * (want > stride ? 22 : 7)));
            float air = .25f + .2f * run, a = Reach(speed) * (1 - air) / 2 * stride;
            for (int i = 0; i < 4; i++)
            {
                if ((dragging && i % 2 == 1) || (peer && Order[i] == Holder)) continue;   // front paws are holding on
                float lag = i * .25f + run * (i == 1 ? .2f : i == 2 ? -.4f : i == 3 ? -.15f : 0), u = phase - lag; u -= (float)Math.Floor(u); int p = Order[i];
                if (u < air) { u /= air; o[p] += a * (2 * u * u * (3 - 2 * u) - 1); o[p + 1] += Sin(u * Math.PI) * (8 + 3 * run) * Scene.Style.Bounce * Math.Min(1, stride * 1.2f); }
                else o[p] += a * (1 - 2 * (u - air) / (1 - air));
            }
        }

        void Effects(float dt, bool ball, float bf, float bu, float idle)
        {
            Scene s = Scene; bool see = s.Style.See == "always" || (s.Style.See == "text" && (s.Kind == CursorKind.IBeam || s.Kind == CursorKind.Cross || s.Kind == CursorKind.Pen));
            s.Solid += ((see ? .3f : 1) - s.Solid) * (1 - (float)Math.Exp(-dt * 12)); if (!see && s.Solid > .985f) s.Solid = 1;
            if (ball && s.BallAlpha < .05f) { s.BallF = bf; s.BallU = bu; }
            float k = 1 - (float)Math.Exp(-dt * 14); s.BallAlpha += ((ball ? 1 : 0) - s.BallAlpha) * k; if (!ball && s.BallAlpha < .02f) s.BallAlpha = 0;
            if (ball) { s.BallF += (bf - s.BallF) * k; s.BallU += (bu - s.BallU) * k; }
            s.BallRot = (s.BallRot + scrollSpin * dt) % 360; scrollSpin *= (float)Math.Exp(-dt * 3);
            s.VolAlpha += ((now - tVol < 1.7f ? 1 : 0) - s.VolAlpha) * (1 - (float)Math.Exp(-dt * 15));
            if (asleep && now - tZed > 1.25f) { tZed = now; PointF h = s.HeadTop; Emit(Fx.Zed, h.X, h.Y - 2, -7, -15, -10, .7f, 2.3f); }
            if (show == Idle.Purr && now - tPurr > 2.2f) { tPurr = now; PointF h = s.HeadTop; Emit(Fx.Heart, h.X + 3, h.Y - 8, 4, -16, 8, .65f, 1.1f); }
            for (int i = s.Particles.Count - 1; i >= 0; i--)
            {
                Particle p = s.Particles[i]; p.Age += dt; p.X += p.VX * dt; p.Y += p.VY * dt;
                if (p.Kind == Fx.Spark || p.Kind == Fx.Puff) { float d = (float)Math.Exp(-dt * 5); p.VX *= d; p.VY *= d; }
                if (p.Kind == Fx.Puff) p.VY += 60 * dt; if (p.Kind == Fx.Zed) { p.Size += dt * .25f; p.X += Sin(p.Age * 4) * dt * 6; }
                if (p.Age > p.Life) s.Particles.RemoveAt(i);
            }
        }
    }
}
