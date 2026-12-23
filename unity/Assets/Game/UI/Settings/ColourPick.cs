using System;
using System.Globalization;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// An sRGB colour as hue (degrees from red), saturation and value (0..1), and the "#rrggbb" text the settings keep.
    /// Never linear: the material that wears the colour converts it, once. Plain C#, no UnityEngine.
    /// </summary>
    public readonly struct Hsv
    {
        public double Hue { get; }
        public double Sat { get; }
        public double Val { get; }

        public Hsv(double hue, double sat, double val)
        {
            Hue = (hue % 360 + 360) % 360;
            Sat = Math.Clamp(sat, 0, 1);
            Val = Math.Clamp(val, 0, 1);
        }

        /// <summary>"#rrggbb" in lower case from what a player types: with or without the #, three digits or six</summary>
        public static bool TryHex(string text, out string hex)
        {
            hex = null;
            string t = text?.Trim().TrimStart('#').ToLowerInvariant() ?? "";
            if (t.Length == 3) t = $"{t[0]}{t[0]}{t[1]}{t[1]}{t[2]}{t[2]}";
            if (t.Length != 6) return false;
            foreach (char c in t)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            hex = "#" + t;
            return true;
        }

        /// <summary>from a hex <see cref="TryHex"/> gave; grey has hue 0</summary>
        public static Hsv Of(string hex)
        {
            double Part(int at) => int.Parse(hex.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            double r = Part(1), g = Part(3), b = Part(5);
            double max = Math.Max(r, Math.Max(g, b)), span = max - Math.Min(r, Math.Min(g, b));
            double hue = span == 0 ? 0 : max == r ? (g - b) / span : max == g ? 2 + (b - r) / span : 4 + (r - g) / span;
            return new Hsv(hue * 60, max == 0 ? 0 : span / max, max);
        }

        public (double r, double g, double b) Rgb
        {
            get
            {
                var (h, s, v) = (Hue, Sat, Val);
                double Part(double from)
                {
                    double k = (from + h / 60) % 6;
                    return v * (1 - s * Math.Clamp(Math.Min(k, 4 - k), 0, 1));
                }
                return (Part(5), Part(3), Part(1));
            }
        }

        public string Hex
        {
            get
            {
                static int Byte(double part) => (int)Math.Round(part * 255);
                var (r, g, b) = Rgb;
                return $"#{Byte(r):x2}{Byte(g):x2}{Byte(b):x2}";
            }
        }
    }

    /// <summary>
    /// A colour being picked: the marker on the wheel (hue round it from red at the top, clockwise; saturation out from the
    /// middle), the brightness beside it, and the colour it was, to put back. Hue and saturation are kept through grey and
    /// black, where the hex holds neither. Plain C#, no UnityEngine.
    /// </summary>
    public sealed class ColourPick
    {
        public const double HueStep = 5, Step = 0.04;
        /// <summary>a full stick crosses the wheel's radius, and a trigger the bar, in about a second</summary>
        const double StickSpeed = 1.1, BrightSpeed = 0.7;
        const double StickDead = 0.2, StickCurve = 1.6;
        /// <summary>under this a colour is black to the eye, so the first move on the wheel lights it to see by</summary>
        const double Unlit = 0.15, Lit = 0.7;

        /// <summary>what was worn when the picking began, as it was saved</summary>
        public string Old { get; }
        public string Hex { get; private set; }
        public Hsv Colour { get; private set; }
        bool _dark;

        public ColourPick(string old)
        {
            Old = old;
            if (!Set(old)) Set("#ffffff");
            _dark = Colour.Val < Unlit;
        }

        /// <summary>a typed or picked hex; false, and nothing changed, when it is not one</summary>
        public bool Set(string text)
        {
            if (!Hsv.TryHex(text, out var hex)) return false;
            var c = Hsv.Of(hex);
            Colour = new Hsv(c.Sat == 0 ? Colour.Hue : c.Hue, c.Val == 0 ? Colour.Sat : c.Sat, c.Val);
            Hex = hex;
            _dark = false;
            return true;
        }

        void To(double hue, double sat, double val)
        {
            Colour = new Hsv(hue, sat, val);
            Hex = Colour.Hex;
        }

        void Wheel(double hue, double sat)
        {
            To(hue, sat, _dark ? Lit : Colour.Val);
            _dark = false;
        }

        /// <summary>the marker, on a disc of radius 1 with y up</summary>
        public (double x, double y) Marker
        {
            get
            {
                double a = Colour.Hue * Math.PI / 180;
                return (Math.Sin(a) * Colour.Sat, Math.Cos(a) * Colour.Sat);
            }
        }

        /// <summary>the marker to a point of the disc; outside it, to the rim that way</summary>
        public void Point(double x, double y)
        {
            double far = Math.Sqrt(x * x + y * y);
            if (double.IsNaN(far)) return;
            Wheel(far < 1e-6 ? Colour.Hue : Math.Atan2(x, y) * 180 / Math.PI, far);
        }

        /// <summary>the left stick (y up) held for <paramref name="dt"/> s; false inside its dead zone</summary>
        public bool Push(double x, double y, double dt)
        {
            double far = Math.Sqrt(x * x + y * y);
            if (!(far > StickDead)) return false;
            double by = Math.Pow(Math.Min(1, (far - StickDead) / (1 - StickDead)), StickCurve) * StickSpeed * dt / far;
            var (mx, my) = Marker;
            Point(mx + x * by, my + y * by);
            return true;
        }

        public void StepHue(int d) => Wheel(Colour.Hue + d * HueStep, Colour.Sat);
        public void StepSat(int d) => Wheel(Colour.Hue, Colour.Sat + d * Step);
        public void StepBright(int d) => Bright(Colour.Val + d * Step);
        /// <summary>a trigger held for <paramref name="dt"/> s: darker (-1) or brighter (1)</summary>
        public void Brighten(int d, double dt) => Bright(Colour.Val + d * BrightSpeed * dt);

        public void Bright(double val)
        {
            if (double.IsNaN(val)) return;
            _dark = false;
            To(Colour.Hue, Colour.Sat, val);
        }
    }
}
