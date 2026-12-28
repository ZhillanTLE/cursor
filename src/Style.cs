// How he looks and moves: everything the sidebar and the tray can change. Saved as plain "key=value" lines.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace CatCursor
{
    /// <summary>Colours of one coat, dark to light, and the gradients made from them.</summary>
    class Skin
    {
        public readonly Color Deep, Honey, Cream, White, Closed, Ear, Nose;
        public readonly Ramp Coat, Ruff, Leg, FarLeg, Plume, Head, Line;
        Skin(int deep, int rust, int shade, int ginger, int honey, int cream, int white, int closed, int ear, int nose)
        {
            Deep = C(deep); Honey = C(honey); Cream = C(cream); White = C(white); Closed = C(closed); Ear = C(ear); Nose = C(nose); Color R = C(rust), S = C(shade), G = C(ginger), H = Honey, K = Cream, W = White;
            // Each coat is a few colour layers with soft edges; Lie() then makes those edges run with the fur.
            Coat = new Ramp(Cs(R, R, G, G, H, H, K, K), Fs(0, .12f, .3f, .44f, .6f, .68f, .86f, 1)); Ruff = new Ramp(Cs(H, K, W, W), Fs(0, .3f, .6f, 1));
            Leg = new Ramp(Cs(G, G, H, K, K), Fs(0, .5f, .66f, .84f, 1)); FarLeg = new Ramp(Cs(R, R, G, S, S), Fs(0, .5f, .68f, .88f, 1));
            Plume = new Ramp(Cs(R, G, G, H, K, W), Fs(0, .42f, .5f, .64f, .8f, .95f)); Head = new Ramp(Cs(R, G, G, H, H), Fs(0, .22f, .55f, .82f, 1));
            Line = new Ramp(Cs(Color.FromArgb(0, Deep), Color.FromArgb(0, Deep), Color.FromArgb(102, Deep), Color.FromArgb(102, Deep)), Fs(0, .2f, .6f, 1));
        }
        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static Color[] Cs(params Color[] c) { return c; }
        static float[] Fs(params float[] f) { return f; }

        // "ginger" is the real one: ginger back, honey sides, cream belly and plume, sampled by eye from the photos.
        public static readonly Dictionary<string, Skin> All = new Dictionary<string, Skin> {
            { "ginger", new Skin(0xB25216, 0xD66F22, 0xF0C492, 0xE68630, 0xF3AC5C, 0xFDE5C0, 0xFFFAF1, 0x26160E, 0xFACDB2, 0xCD6452) },
            { "black", new Skin(0x73757F, 0x17171B, 0x34343C, 0x222227, 0x2F2F36, 0x3F3F48, 0x54545F, 0xE8C27A, 0x5E4850, 0x8A6E74) },
            { "grey", new Skin(0x4A5462, 0x66717F, 0xB4BCC5, 0x808B99, 0xA2ACB7, 0xD2D8DD, 0xF3F5F6, 0x1C2026, 0xE8C6C2, 0xA8787A) },
            { "brown", new Skin(0x3E2A1E, 0x5E4330, 0xBEA286, 0x7E5E45, 0xA68365, 0xDCC4A8, 0xF7EEE0, 0x1E140E, 0xE8BFA6, 0xA4604E) },
            { "white", new Skin(0xA8968A, 0xDDD3C8, 0xDCD2C8, 0xEFE8E0, 0xF5F0EA, 0xFBF8F4, 0xFFFFFD, 0x2A2220, 0xF8CDC4, 0xD88C84) } };
        public static readonly Dictionary<string, Color> Eyes = new Dictionary<string, Color> { { "gold", C(0xFABE34) }, { "green", C(0x9CCB62) }, { "blue", C(0x72BCE4) }, { "copper", C(0xE67E3A) } };
    }

    class Style
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CatCursor");
        static string FilePath { get { return Path.Combine(Dir, "settings.txt"); } }

        public float Size = 1, Fluff = 1.35f, Belly = 1.05f, Bounce = 1, Tail = 1;
        /// <summary>Seconds after the last movement before he curls up. 0 means he stays awake.</summary>
        public float Nap = 1.5f;
        /// <summary>Tip: what marks the exact click point (arrow, dot, none). See: when he turns see-through (off, text, always).</summary>
        public string Tip = "arrow", See = "text"; public bool Effects = true; public string Coat = "ginger", Eyes = "gold", Outline = Edge.Default;
        public Skin Skin { get { return CatCursor.Skin.All[Coat]; } }
        public Color OutlineColor { get { Color c; Edge.TryParse(Outline, out c); return c; } }
        public Color Eye { get { return CatCursor.Skin.Eyes[Eyes]; } }

        /// <summary>Reads what it understands and keeps the default for the rest.</summary>
        public static Style Parse(string text)
        {
            Style s = new Style();
            foreach (string l in text.Split(new char[] { '\n', '\r', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = l.Split('='); if (kv.Length != 2) continue; string v = kv[1].Trim(); float f; bool n = float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f) && !float.IsNaN(f);
                switch (kv[0].Trim())
                {
                    case "size": if (n) s.Size = In(f, .375f, 2.5f); break;
                    case "fluff": if (n) s.Fluff = In(f, .7f, 1.35f); break;
                    case "belly": if (n) s.Belly = In(f, .8f, 1.3f); break;
                    case "bounce": if (n) s.Bounce = In(f, .3f, 2); break;
                    case "tail": if (n) s.Tail = In(f, 0, 2.5f); break;
                    case "nap": if (n) s.Nap = f <= 0 ? 0 : In(f, 1.5f, 600); break;
                    case "tip": if (v == "arrow" || v == "dot" || v == "none") s.Tip = v; break;
                    case "see": if (v == "off" || v == "text" || v == "always") s.See = v; break;
                    case "effects": s.Effects = v == "1"; break;
                    case "coat": if (CatCursor.Skin.All.ContainsKey(v)) s.Coat = v; break;
                    case "outline": { Color c; if (Edge.TryParse(v, out c)) s.Outline = v; break; }
                    case "eyes": if (CatCursor.Skin.Eyes.ContainsKey(v)) s.Eyes = v; break;
                }
            }
            return s;
        }
        static float In(float v, float a, float b) { return Math.Max(a, Math.Min(b, v)); }
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "size={0}\ntip={1}\ncoat={2}\neyes={3}\nfluff={4}\nbelly={5}\nbounce={6}\ntail={7}\nnap={8}\neffects={9}\noutline={10}\nsee={11}\n", Size, Tip, Coat, Eyes, Fluff, Belly, Bounce, Tail, Nap, Effects ? 1 : 0, Outline, See);
        }

        /// <summary>When the file last changed, so the desktop cat can follow the app page.</summary>
        public static DateTime Stamp { get { return File.GetLastWriteTimeUtc(FilePath); } }
        /// <summary>Null while another program is in the middle of writing it.</summary>
        public static Style Load()
        {
            try { return File.Exists(FilePath) ? Parse(File.ReadAllText(FilePath)) : new Style(); } catch (IOException) { return null; }
        }
        public void Save()
        {
            Directory.CreateDirectory(Dir); string t = FilePath + ".new"; File.WriteAllText(t, ToString());
            if (File.Exists(FilePath)) File.Replace(t, FilePath, null); else File.Move(t, FilePath);
        }
    }
}
