using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>what the quiet HUD reads of the ride this frame</summary>
    public struct RideMoment
    {
        /// <summary>m/s</summary>
        public double Speed;
        public bool OnFoot, OnGround, OnLift, LiftNearby;
        /// <summary>the named run ridden now, "" or null off one</summary>
        public string Run;
        public SnowKind Snow;
        /// <summary>on bumps big enough for the snow's words to name</summary>
        public bool Moguls;

        /// <summary>`snowApart`: the snow has its own readout, so a new one is no news for the line</summary>
        public static RideMoment Of(Rider r, RunStats stats, in HintState now, bool snowApart = false) => new RideMoment
        {
            Speed = r.Speed, OnFoot = now.OnFoot, OnGround = now.OnGround, OnLift = now.OnLift, LiftNearby = now.LiftNearby,
            Run = stats.active ? stats.current : "", Snow = snowApart ? default : r.Snow.kind,
            Moguls = !snowApart && r.Surface.Moguls >= Conditions.MOGUL_SHOW,
        };
    }

    /// <summary>
    /// The quiet HUD's clocks. The line (height, snow, run) shows when the run or the snow changes and while he stands still,
    /// then fades; the key hints fade once he has ridden a minute, and are back while he stands still, walks, or is on or by a
    /// lift. Plain C#, no UnityEngine.
    /// </summary>
    public sealed class QuietHud
    {
        /// <summary>how long the line stays after its news (s)</summary>
        public const double LineFor = 4;
        /// <summary>how long he rides before the hints go (s, moving on the board)</summary>
        public const double HintsFor = 60;
        /// <summary>a fade, in or out (s)</summary>
        public const double FadeFor = 0.4;
        /// <summary>
        /// standing still: under this (m/s, as <see cref="RunStats"/> has it) for this long (s), so a slow turn is no stop
        /// </summary>
        public const double StillUnder = 0.5, StillFor = 0.5;

        double _lineLeft, _ridden, _still, _snowHeld;
        string _run;
        (SnowKind kind, bool moguls)? _snow;

        /// <summary>how much of the line and of the hints shows, 0..1</summary>
        public double Line { get; private set; }
        public double Hints { get; private set; }

        public QuietHud() => Start();

        /// <summary>a new session: everything up, the minute from the start</summary>
        public void Start()
        {
            Line = Hints = 1;
            _lineLeft = LineFor;
            _ridden = _still = _snowHeld = 0;
            _run = null;
            _snow = null;
        }

        public void Update(double dt, in RideMoment m)
        {
            bool down = m.OnGround || m.OnFoot;
            _still = down && !m.OnLift && m.Speed < StillUnder ? _still + dt : 0;
            bool stopped = _still >= StillFor;
            if (!m.OnFoot && !m.OnLift && m.Speed >= StillUnder) _ridden += dt;
            bool run = NewRun(m), snow = down && !m.OnLift && NewSnow(dt, m);
            _lineLeft = run || snow || stopped ? LineFor : _lineLeft - dt;
            Line = Toward(Line, _lineLeft > 0, dt);
            Hints = Toward(Hints, _ridden < HintsFor || stopped || m.OnFoot || m.OnLift || m.LiftNearby, dt);
        }

        /// <summary>
        /// on a run he was not last on. A wide run reads as none out by its edges, so riding off and back on says nothing; a lift
        /// makes the next lap of it news again
        /// </summary>
        bool NewRun(in RideMoment m)
        {
            if (m.OnLift) _run = null;
            if (m.OnLift || string.IsNullOrEmpty(m.Run) || m.Run == _run) return false;
            _run = m.Run;
            return true;
        }

        /// <summary>
        /// another kind of snow, held as long as the line's own words hold it back. The kind and not the words, whose tags
        /// ("floating", "edges skittering") come and go every few turns
        /// </summary>
        bool NewSnow(double dt, in RideMoment m)
        {
            var now = (m.Snow, m.Moguls);
            _snow ??= now; // the line is up at the start as it is
            _snowHeld = now.Equals(_snow.Value) ? 0 : _snowHeld + dt;
            if (_snowHeld < Conditions.HOLD) return false;
            _snow = now;
            _snowHeld = 0;
            return true;
        }

        static double Toward(double share, bool up, double dt) =>
            up ? System.Math.Min(1, share + dt / FadeFor) : System.Math.Max(0, share - dt / FadeFor);
    }
}
