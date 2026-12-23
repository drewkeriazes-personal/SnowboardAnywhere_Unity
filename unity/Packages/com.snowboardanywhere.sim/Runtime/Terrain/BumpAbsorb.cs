using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Port of game/src/world/BumpAbsorb.ts. On a mogul field the legs soak up the bumps: the physics rides every bump, but
    /// the body and the chase camera follow the drawn board's height over the snow under the bumps, low-passed, so the
    /// knees flex through the field instead of the whole rider bouncing. Also where the board is drawn: the mesh draws the
    /// bumps on its 1 m triangles, so on the snow the drawn board moves by that difference. Visual only, never fed back.
    /// </summary>
    public sealed class BumpAbsorb
    {
        /// <summary>low-pass time of the height the body follows (s): a 5 m bump at 12 m/s keeps about a fifth of its height</summary>
        const double AbsorbTau = 0.3;
        /// <summary>knee travel (m): how far the hips drop under a crest and rise over a trough from the stance</summary>
        const double AbsorbDown = 0.42, AbsorbUp = 0.15;
        /// <summary>the hips this much lower on a full field (m), so there is travel both ways</summary>
        const double AbsorbStance = 0.12;
        /// <summary>the mogul amplitude that counts as a full field (m)</summary>
        internal const double FullField = 0.4;
        /// <summary>how fast the absorb comes in and goes out at a field's edge (s)</summary>
        const double FieldTau = 0.3;
        /// <summary>how fast the drawn board's offset comes in on landing and goes out on take-off (s)</summary>
        const double ContactTau = 0.08;
        /// <summary>how fast the camera's height rate follows its offset (s)</summary>
        const double RateTau = 0.05;
        /// <summary>a jump in the board's height over the snow past this (m, a teleport) restarts the low-pass</summary>
        const double Snap = 5;

        /// <summary>the hips' offset from the riding pose (m, + up): the stance drop plus the knee travel</summary>
        public double Hips { get; private set; }
        /// <summary>where the drawn board sits relative to the physics height (m): the mesh's bump minus the exact one</summary>
        public double BoardOff { get; private set; }
        /// <summary>the smoothed rider height the camera follows (m, pack z); NaN before the first update</summary>
        public double Z { get; private set; } = double.NaN;
        /// <summary>the rate of <see cref="Z"/> (m/s)</summary>
        public double Vz { get; private set; }
        /// <summary>0..1: riding a bump field, eased in and out</summary>
        public double Weight { get; private set; }

        /// <summary>the low-passed height of the drawn board over the snow under the bumps (m)</summary>
        double _hs = double.NaN;
        double _contact, _off, _offV;
        IBumpGround _ground;
        double _atX = double.NaN, _atY = double.NaN;

        /// <summary>true if the last update was for a rider at (x, y), so a reader knows the values are this frame's</summary>
        public bool Current(double x, double y) => x == _atX && y == _atY;

        public void Reset()
        {
            _atX = _atY = double.NaN;
            _hs = double.NaN;
            Z = double.NaN;
            Vz = Hips = BoardOff = Weight = 0;
            _contact = _off = _offV = 0;
        }

        /// <summary>one frame on <paramref name="ground"/>; null (no moguls to read) or dt 0 (a placement) resets it</summary>
        public void Update(IBumpGround ground, Rider r, double dt)
        {
            if (ground == null || dt <= 0) { Reset(); return; }
            _atX = r.X; _atY = r.Y;
            if (ground != _ground) { _ground = ground; _hs = double.NaN; }
            bool alive = !r.IsOnFoot && r.Crashed <= 0;
            _contact += ((r.OnGround && alive ? 1 : 0) - _contact) * (1 - Math.Exp(-dt / ContactTau));
            double amp = ground.MogulAmp(r.X, r.Y);
            double field = alive ? Math.Min(1, amp / FullField) : 0;
            Weight += (field - Weight) * (1 - Math.Exp(-dt / FieldTau));
            double bump = 0, err = 0;
            if (amp > 0.005)
            {
                bump = ground.BumpAt(r.X, r.Y);
                err = ground.BumpError(r.X, r.Y);
            }
            BoardOff = _contact * err;
            // on the snow the board's height over the snow under the bumps is the bump, in the air the air too; the body
            // rides its low-pass, so the knees bend over a crest, reach into a trough and soak up a landing
            double hb = r.Z + BoardOff - (ground.TerrainHeight(r.X, r.Y) - bump);
            if (double.IsNaN(_hs) || Math.Abs(_hs - hb) > Snap) _hs = hb;
            _hs += (hb - _hs) * (1 - Math.Exp(-dt / AbsorbTau));
            double knees = Math.Max(-AbsorbDown, Math.Min(AbsorbUp, _hs - hb));
            _hs = hb + knees;
            Hips = Weight * (knees - AbsorbStance);
            // the camera follows the drawn board plus the knee travel; its rate is the rider's plus the offset's, so off
            // the fields it is exactly the rider's
            double o = BoardOff + Weight * knees;
            _offV = double.IsNaN(Z) ? 0 : _offV + ((o - _off) / dt - _offV) * (1 - Math.Exp(-dt / RateTau));
            _off = o;
            Z = r.Z + o;
            Vz = r.Vz + _offV;
        }
    }
}
