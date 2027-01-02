using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// What the snow readout shows, apart from how it is drawn (<see cref="SnowReadout"/>): the snow under the board, how deep it
    /// lies loose in whole inches or centimetres, and what it is doing to him. In the air the last snow stays. Plain C#.
    /// </summary>
    public sealed class SnowReadoutState
    {
        /// <summary>how far the depth moves off the number shown before it changes (past half, so it never flickers between two)</summary>
        const double Sticky = 0.6;
        /// <summary>how fast the depth eases to the snow's (per second): the snow swings over each bump and track</summary>
        const double Ease = 3;

        readonly Conditions _doing = new Conditions(namesSnow: false);
        double _now, _eased = double.NaN, _pendingFor;
        SnowKind? _kind;

        /// <summary>the kind of snow, in capitals, "" before he has touched any</summary>
        public string Name { get; private set; } = "";
        /// <summary>bumps and what the snow is doing ("floating"), "" for nothing to say</summary>
        public string Doing { get; private set; } = "";
        public int Depth { get; private set; }
        public bool Metric { get; private set; }
        public string Unit => Metric ? "cm" : "in";

        public void Update(double dt, Rider r, bool metric)
        {
            _now += dt;
            if (!r.OnGround && !r.IsOnFoot) return;
            NameSnow(dt, r.Snow.kind);
            double depth = r.Snow.depth;
            if (depth >= 0) _eased = double.IsNaN(_eased) ? depth : _eased + (depth - _eased) * (1 - Math.Exp(-Ease * dt));
            if (double.IsNaN(_eased)) return;
            double shown = _eased * (metric ? 100 : 39.3701);
            if (metric != Metric || Math.Abs(shown - Depth) > Sticky) Depth = (int)Math.Round(shown);
            Metric = metric;
            Doing = r.IsOnFoot || r.Unstrapped ? "" : _doing.conditionsText(r, metric, _now);
        }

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
            _eased = double.NaN;
            _kind = null;
            _pendingFor = 0;
            Name = Doing = "";
        }
    }
}
