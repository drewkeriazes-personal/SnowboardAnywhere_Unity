using System;
using System.Globalization;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The replay viewer's bar as text: play state and speed, clock, fill, keys. Port of game/src/ui/ReplayBar.ts.</summary>
    public static class ReplayBarText
    {
        // the standard mapping's buttons the viewer reads (TS sim/Pad.ts PAD)
        const int Cross = 0, Circle = 1, Square = 2, Triangle = 3, L1 = 4, R1 = 5, L2 = 6, R2 = 7, Left = 14, Right = 15;

        /// <summary>m:ss</summary>
        public static string Clock(double t)
        {
            var inv = CultureInfo.InvariantCulture;
            return $"{Math.Floor(t / 60).ToString(inv)}:{Math.Floor(t % 60).ToString("00", inv)}";
        }

        /// <summary>`landing`: what was wrong with the landing just seen, null for nothing</summary>
        public static string Head(bool playing, double speed, string landing = null) =>
            $"<b>REPLAY {(playing ? "▶" : "❚❚")} {speed.ToString(CultureInfo.InvariantCulture)}x</b>{(landing != null ? " · " + landing : "")}";

        /// <summary>`at` seconds into a recording `span` long</summary>
        public static string Time(double at, double span) => $"{Clock(at)} / {Clock(span)}";

        /// <summary>the scrub line's fill, 0..1</summary>
        public static double Fill(double at, double span) => Math.Max(0, Math.Min(1, at / span));

        public static string CameraName(ReplayCamera c) =>
            c == ReplayCamera.Trackside ? "trackside" : c == ReplayCamera.Free ? "free" : "follow";

        /// <summary>-debug: the take's marks, seconds into the recording (null: not set)</summary>
        public static string Take(double? markIn, double? markOut) =>
            $"Main menu take: I in {(markIn is double a ? Clock(a) : "-")} · O out {(markOut is double b ? Clock(b) : "-")} · L save";

        public static string Keys(IKeyLabels k, bool usingPad, ReplayCamera cam, double hour)
        {
            string c = CameraName(cam);
            if (usingPad)
                return $"{k.Pg(Cross)} play · {k.Pg(Left)}{k.Pg(Right)} scrub · {k.Pg(L1)} {k.Pg(R1)} speed · "
                    + $"{k.Pg(Triangle)} camera ({c}) · {k.Pg(Square)} hide · {k.Pg(Circle)} close"
                    + (cam == ReplayCamera.Free ? $" · {k.Stick('L')} move · {k.Stick('R')} look · {k.Pg(L2)} {k.Pg(R2)} down / up" : "");
            string h = hour.ToString("0.0", CultureInfo.InvariantCulture);
            return $"Space play · ← → scrub · ↑ ↓ speed · C camera ({c}) · - = FOV · , . time of day {h}h · "
                + "H hide · P photo · K / Esc close";
        }
    }
}
