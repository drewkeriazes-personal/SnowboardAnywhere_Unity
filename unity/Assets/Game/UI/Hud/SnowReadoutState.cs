using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// What the snow readout shows, apart from how it is drawn (<see cref="SnowReadout"/>): the snow under the board, how deep it
    /// lies loose in whole inches or centimetres, what it is doing to him, the slope and the altitude. In the air the last snow and
    /// slope stay. Plain C#.
    /// </summary>
    public sealed class SnowReadoutState
    {
        /// <summary>how far the depth moves off the number shown before it changes (past half, so it never flickers between two)</summary>
        const double Sticky = 0.6;
        /// <summary>how fast the depth eases to the snow's (per second): the snow swings over each bump and track</summary>
        const double Ease = 3;

        readonly Conditions _doing = new Conditions(namesSnow: false);
        /// <summary>how often the altitude's number may change (s): down a run each foot would be a blur</summary>
        const double AltitudeEvery = 0.2;
        double _now, _eased = double.NaN, _slope = double.NaN, _pendingFor, _altitudeIn;
        SnowKind? _kind;

        /// <summary>the kind of snow, in capitals, "" before he has touched any</summary>
        public string Name { get; private set; } = "";
        /// <summary>bumps and what the snow is doing ("floating"), "" for nothing to say</summary>
        public string Doing { get; private set; } = "";
        public int Depth { get; private set; }
        /// <summary>the ground under him, whole degrees</summary>
        public int Slope { get; private set; }
        /// <summary>whole feet or metres, as <see cref="Units.Height"/> writes them, unit and all</summary>
        public string Altitude { get; private set; } = "";
        public bool Metric { get; private set; }
        public string Unit => Metric ? "cm" : "in";

        public void Update(double dt, Rider r, bool metric)
        {
            _now += dt;
            if ((_altitudeIn -= dt) <= 0 || metric != Metric)
            {
                _altitudeIn = AltitudeEvery;
                Altitude = Units.Height(r.Z, metric);
            }
            if (!r.OnGround && !r.IsOnFoot) return;
            NameSnow(dt, r.Snow.kind);
            double depth = r.Snow.depth;
            if (depth >= 0) _eased = Toward(_eased, depth, dt);
            if (r.SlopeDeg >= 0) _slope = Toward(_slope, r.SlopeDeg, dt);
            if (Math.Abs(_slope - Slope) > Sticky) Slope = (int)Math.Round(_slope);
            if (double.IsNaN(_eased)) return;
            double shown = _eased * (metric ? 100 : 39.3701);
            if (metric != Metric || Math.Abs(shown - Depth) > Sticky) Depth = (int)Math.Round(shown);
            Metric = metric;
            Doing = r.IsOnFoot || r.Unstrapped ? "" : _doing.conditionsText(r, metric, _now);
        }

        static double Toward(double shown, double now, double dt) =>
            double.IsNaN(shown) ? now : shown + (now - shown) * (1 - Math.Exp(-Ease * dt));

        /// <summary>another kind has to hold as long as the other snow words do before it is named</summary>
        void NameSnow(double dt, SnowKind kind)
        {
            _pendingFor = kind == _kind ? 0 : _pendingFor + dt;
            if (kind == _kind || _kind != null && _pendingFor < Conditions.HOLD) return;
            _kind = kind;
            _pendingFor = 0;
            Name = kind.ToString().ToUpperInvariant();
        }

        /// <summary>a new session: the next snow shows at once</summary>
        public void Clear()
        {
            _doing.reset();
            _eased = _slope = double.NaN;
            _altitudeIn = 0;
            _kind = null;
            _pendingFor = 0;
            Name = Doing = "";
        }
    }
}
