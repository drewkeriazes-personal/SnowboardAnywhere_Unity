using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>One line for every fall: why, how the last landing was judged, and where, so a report can be read from the log.</summary>
    public sealed class FallLog
    {
        readonly Rider _r;
        readonly Action<string> _write;
        Landing? _landing;
        int _landed;

        public FallLog(Rider r, Action<string> write)
        {
            _r = r; _write = write;
            r.Landed += l => { _landing = l; _landed = r.Steps; };
            r.Fell += why => _write(Text(why));
        }

        string Text(FallReason why)
        {
            // the crash has cut his speed already, not turned it
            double off = Math.Abs(RiderMath.Wrap(_r.Heading - Math.Atan2(_r.Vx, _r.Vy))) / Tuning.D2R;
            int ago = _r.Steps - _landed;
            string text = F($"fall: {why}, ");
            // a slam falls inside its own landing; a restart sets the steps back
            if (_landing is Landing l && ago >= 0 && ago * Tuning.Step < 2)
                text += F($"{ago * Tuning.Step:F2} s after a {l.Quality} landing ({l.Fault}, impact {l.Impact:F1} m/s, board {l.Off:F0} deg off, ")
                    + F($"flip {l.Flip:F0}, spin {l.Spin:F0}, air {l.Air:F2} s{(l.Grab ? ", grabbing" : "")})");
            else text += F($"riding, board {off:F0} deg off, flip {_r.Flip / Tuning.D2R:F0}");
            text += F($"; at ({_r.X:F1}, {_r.Y:F1}, {_r.Z:F1}), {Geom2D.Length(_r.Vx, _r.Vy, _r.Vz):F1} m/s left");
            var p = PipeRide.Around(_r, out double u, out double over);
            if (p == null) return text;
            p.Section(_r.X, _r.Y, _r.Z, out double down, out double across, out _);
            double wall = Math.Abs(p.At(u).Wall) / Tuning.D2R;
            return text + F($"; in the pipe {down:F0} m down, {across:F1} m across, on {wall:F0} deg of wall, {over:F1} m over it");
        }

        static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
    }
}
