using System;
using System.Globalization;
using System.IO;
using System.Text;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// `-inputLog &lt;folder&gt;`: the hands on the controls and what the board did, every sim step, to a file on this machine and nowhere
    /// else, for tuning from how a player really rides (tools/input_log.py reads it). A line of JSON names the columns and their
    /// scales, then each step is one little-endian 16-bit number a column. It stops at <see cref="MaxFile"/>, and does not start in a
    /// folder that holds <see cref="MaxFolder"/>; it never deletes one.
    /// </summary>
    public sealed class InputLog : IDisposable
    {
        public const long MaxFile = 64L << 20, MaxFolder = 512L << 20;
        /// <summary>
        /// each column's name and what its number is divided by. The sticks are raw; in version 1 they are past the Input System's
        /// own dead zone
        /// </summary>
        static readonly (string name, int scale)[] Columns =
        {
            ("stickX", 1000), ("stickY", 1000), ("left", 1000), ("right", 1000), ("buttons", 1), ("speed", 100), ("board", 10), ("travel", 10),
            ("slope", 100), ("powder", 1000), ("grip", 1000), ("state", 1), ("brake", 100), ("fall", 1), ("mode", 1), ("spare", 1),
        };
        const string Buttons = "jump,grab,squat,pressNose,pressTail,skate,tuck,brake,left,right,acrossKey";
        const string States = "snow,air,rail,down,foot";

        readonly Rider _r;
        readonly Func<RideSnapshot> _hands;
        readonly Action<string> _warn;
        readonly byte[] _row = new byte[2 * Columns.Length];
        readonly long _most;
        Stream _to;
        long _written;
        int _fell, _at;

        /// <summary>logs `r` as `hands` drive it into a stream it closes; `most` bytes at the most</summary>
        public InputLog(Rider r, Func<RideSnapshot> hands, Stream to, Action<string> warn = null, long most = MaxFile)
        {
            _r = r; _hands = hands; _to = to; _warn = warn; _most = most;
            var head = Encoding.ASCII.GetBytes(Header(r));
            to.Write(head, 0, head.Length);
            _written = head.Length;
            r.OnStep += Step;
            r.Fell += Fell;
        }

        /// <summary>a new file in `folder`, or null (and why) where there can be none</summary>
        public static InputLog Open(Rider r, Func<RideSnapshot> hands, string folder, Action<string> warn)
        {
            try
            {
                var dir = Directory.CreateDirectory(folder);
                long held = 0;
                foreach (var f in dir.GetFiles("ride-*.sbalog")) held += f.Length;
                if (held >= MaxFolder) { warn($"-inputLog: {folder} is full ({held >> 20} MB); move or delete some to log again"); return null; }
                string name = "ride-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".sbalog";
                return new InputLog(r, hands, new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 14), warn);
            }
            catch (Exception e) when (Disk(e)) { warn("-inputLog: " + e.Message); return null; }
        }

        static bool Disk(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException;

        static string Header(Rider r)
        {
            var b = new StringBuilder("{\"format\":\"sba-input\",\"version\":2,\"hz\":120,\"columns\":[");
            for (int i = 0; i < Columns.Length; i++) b.Append(i > 0 ? "," : "").Append($"[\"{Columns[i].name}\",{Columns[i].scale}]");
            return b.Append($"],\"buttons\":\"{Buttons}\",\"states\":\"{States}\",\"falls\":\"{string.Join(",", Enum.GetNames(typeof(FallReason)))}\"}}\n").ToString();
        }

        void Fell(FallReason why) => _fell = 1 + (int)why;

        void Step()
        {
            if (_to == null) return;
            var s = _hands();
            _at = 0;
            Put(s.StickX); Put(s.StickY); Put(s.AcrossLeft); Put(s.AcrossRight); Put(Held(s));
            double speed = Geom2D.Length(_r.Vx, _r.Vy), travel = speed > 0.5 ? Math.Atan2(_r.Vx, _r.Vy) : _r.Heading;
            Put(speed); Put(RiderMath.Wrap(_r.BoardYaw - travel) * 180 / Math.PI); Put(RiderMath.Wrap(travel) * 180 / Math.PI);
            Put(_r.SlopeDeg); Put(_r.Snow.powder); Put(_r.Snow.grip); Put(State()); Put(_r.BrakeAcc); Put(_fell); Put((int)_r.SnowTriggers); Put(0);
            _fell = 0;
            try { _to.Write(_row, 0, _row.Length); }
            catch (Exception e) when (Disk(e)) { Stop("-inputLog stopped: " + e.Message); return; }
            _written += _row.Length;
            if (_written + _row.Length > _most) Stop($"-inputLog stopped at {_written >> 20} MB");
        }

        int State() => _r.IsOnFoot ? 4 : _r.Crashed > 0 ? 3 : _r.Grinding ? 2 : _r.OnGround ? 0 : 1;

        static int Held(in RideSnapshot s)
        {
            int bits = 0, at = 0;
            void Bit(bool on) { if (on) bits |= 1 << at; at++; }
            Bit(s.Jump > 0.5f); Bit(s.Grab > 0.5f); Bit(s.Squat > 0.5f); Bit(s.PressNose > 0.5f); Bit(s.PressTail > 0.5f); Bit(s.Skate > 0.5f);
            Bit(s.Tuck > 0.5f); Bit(s.Brake > 0.5f); Bit(s.Left > 0.5f); Bit(s.Right > 0.5f); Bit(s.AcrossKey);
            return bits;
        }

        void Put(double value)
        {
            double v = Math.Round(value * Columns[_at].scale);
            short n = double.IsNaN(v) ? (short)0 : (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, v));
            _row[2 * _at] = (byte)n; _row[2 * _at + 1] = (byte)(n >> 8);
            _at++;
        }

        void Stop(string why)
        {
            Dispose();
            _warn?.Invoke(why);
        }

        public void Dispose()
        {
            if (_to == null) return;
            _r.OnStep -= Step; _r.Fell -= Fell;
            var to = _to;
            _to = null;
            // a full disk can refuse the last of the buffer
            try { to.Dispose(); } catch (IOException) { }
        }
    }
}
