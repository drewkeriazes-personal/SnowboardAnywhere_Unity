using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// How the snowboarder's body answers his balance, as offsets on the drawn pose: his hips and chest go where he puts his weight, as
    /// the sim moves it; once he tips his chest counters, the arm on the far side rises, his knees give. As the meter goes red the counter
    /// gives way: all of him goes over the side he falls to with his arms circling, until he saves it. Small while all is
    /// well and larger toward the end, and quiet when it is easy. Lengths in m, angles in rad, in the rig's frame, whose left arm is
    /// over the drawn board's nose. On springs solved over the frame, so it moves the same at any frame rate.
    /// Plain C#, so the dotnet tests read it.
    /// </summary>
    public sealed class BalanceBody
    {
        /// <summary>what is laid on the pose</summary>
        public struct Pose
        {
            /// <summary>the hips toward the toes and the nose, and down (m)</summary>
            public float Across, Along, Drop;
            /// <summary>the chest over the toes, and toward the nose</summary>
            public float Pitch, Roll;
            /// <summary>all of him over the toes, about the board</summary>
            public float Lean;
            /// <summary>each arm raised, and both swung forward</summary>
            public float LeftArm, RightArm, Swing;
            /// <summary>each arm's circle as he loses it: out, and forward, on top of those</summary>
            public float LeftOut, LeftFront, RightOut, RightFront;
            /// <summary>how far out he holds his arms, whatever way he tips (0 to 1)</summary>
            public float Arms;
        }

        /// <summary>the balance is followed this far behind (s) and shown this far ahead of where it is, by no more than `AheadMost`</summary>
        const float Track = 0.07f, Ahead = 0.2f, AheadMost = 0.3f;
        /// <summary>the lag of the hips and chest, and of the arms, which are lighter but swing further (s)</summary>
        const float Body = 0.09f, Limb = 0.11f;
        /// <summary>the hips' move at the end of the balance, and for a full stick (m); along the board a press moves them already</summary>
        const float HipAcross = 0.06f, HipAlong = 0.03f, HipPush = 0.1f;
        /// <summary>the chest's counter at the end of the balance, and its lean with his weight all the way over (rad)</summary>
        const float ChestAcross = 0.24f, ChestAlong = 0.27f, ChestPush = 0.2f;
        /// <summary>his weight has its own inertia in the sim, so here it only loses its edges (s)</summary>
        const float Weight = 0.02f;
        /// <summary>the far arm's rise and how much the near one drops of it; over the toes or heels both rise, the rear one less, and swing</summary>
        const float ArmRise = 0.6f, NearArm = 0.35f, ArmsAcross = 0.4f, RearArm = 0.55f, ArmSwing = 0.45f, ArmPush = 0.2f;
        /// <summary>the knees' give: standing ready, at the end of the balance, for a full stick, and in a save (m)</summary>
        const float KneesReady = 0.015f, KneesTip = 0.05f, KneesPush = 0.015f, KneesSave = 0.035f;
        /// <summary>a save: pushing back with the balance between these two, and how much more the hips and the arms do in one</summary>
        const float SaveFrom = 0.35f, SaveFull = 0.85f, SaveMore = 0.5f;
        /// <summary>going over: how near that is (<see cref="Tipping.Near"/>, 0.5 the red's start) as it begins and is all of it</summary>
        const float FallFrom = 0.35f, FallFull = 0.9f;
        /// <summary>and what it is then: the hips on over the side (m), all of him, his chest that way over a side and an end
        /// (rad)</summary>
        const float FallHip = 0.05f, FallLean = 10 * Rad, FallAcross = 0.35f, FallAlong = 0.2f;
        /// <summary>
        /// his arms going round: both up, the circle in the amber and in the red (rad), wider fore and aft than out, slow to quick
        /// (rad/s), the rear arm this far behind so it is never both at once, as a bird's
        /// </summary>
        const float ArmsUp = 0.35f, CircleAmber = 0.1f, CircleRed = 0.5f, CircleFront = 1.4f, CircleSlow = 5, CircleQuick = 11,
            CircleApart = 2.4f;
        const float Rad = (float)(Math.PI / 180), NearLag = 0.06f;
        /// <summary>his arms out for the easiest act, against 1 for the hardest</summary>
        const float ArmsReady = 0.55f;
        /// <summary>the small moves that never stop, at his hardest work: hips (m), chest and arms (rad)</summary>
        const float SwayHips = 0.012f, SwayChest = 0.04f, SwayArms = 0.12f;
        /// <summary>two rates apiece (rad/s) with no common beat, so it does not come round again</summary>
        static readonly double[] SwayA = { 4.1, 3.3, 5.3, 4.7, 3.7, 5.9, 2.9 }, SwayB = { 7.13, 6.37, 8.71, 8.23, 6.83, 9.41, 5.57 };

        readonly Follow _across = new Follow(), _along = new Follow(), _pushAcross = new Follow(), _pushAlong = new Follow();
        readonly Follow[] _out = Array.ConvertAll(new int[9], _ => new Follow());
        readonly Follow _near = new Follow();
        double _clock, _round;

        /// <summary>times all of it, for the `-lead` knob</summary>
        public float Share { get; set; } = 1;
        /// <summary>Reduce motion: half as big, and none of the small moves</summary>
        public bool Calm { get; set; }
        /// <summary>how much of the chest's lean with his weight across is held back, 0 to 1: it comes later (<see cref="BodySway"/>)</summary>
        public float ChestStays { get; set; }
        /// <summary>as of the last <see cref="Step"/></summary>
        public Pose Now { get; private set; }

        public void Reset()
        {
            _across.Snap(0); _along.Snap(0); _pushAcross.Snap(0); _pushAlong.Snap(0); _near.Snap(0);
            foreach (var f in _out) f.Snap(0);
            Now = default;
        }

        /// <summary>one frame: `facing` -1 drawn turned round on the board; not `live` (seated, down) and he settles</summary>
        public void Step(in BodyWeight w, float facing, bool live, float dt)
        {
            if (!(dt > 0)) return;
            _clock += dt;
            float work = live ? In(w.Work) : 0, face = live ? facing : 0;
            float across = Led(_across, face * In(w.Across), dt), along = Led(_along, face * In(w.Along), dt);
            _pushAcross.Spring(face * In(w.PushAcross), Weight, dt); _pushAlong.Spring(face * In(w.PushAlong), Weight, dt);
            float pushAcross = _pushAcross.x, pushAlong = _pushAlong.x;
            float tip = (float)Math.Sqrt(across * across + along * along), save = 0, goAcross = 0, goAlong = 0;
            if (tip > 1e-4f)
            {
                goAcross = across / tip; goAlong = along / tip;
                float back = -(across * pushAcross + along * pushAlong) / tip, grown = Grown(tip) / tip;
                save = Math.Max(0, back) * (float)Geom2D.SmoothStep(tip, SaveFrom, SaveFull);
                across *= grown; along *= grown;
            }
            _near.Spring(live ? Math.Max(0, In(w.Near)) : 0, NearLag, dt);
            float near = Math.Max(0, Math.Min(1, _near.x));
            float fall = (float)Geom2D.SmoothStep(near, FallFrom, FallFull) * (1 - save), counter = 1 - fall;
            _round += dt * (CircleSlow + (CircleQuick - CircleSlow) * near);
            float more = 1 + SaveMore * save, sway = Calm ? 0 : work, push = Math.Min(1, Math.Abs(pushAcross) + Math.Abs(pushAlong));
            // he raises the arm away from the tip, and from where his weight goes
            float off = along * ArmRise + pushAlong * ArmPush, both = (Math.Abs(across) * ArmsAcross + Math.Abs(pushAcross) * ArmPush / 2) * more;
            float k = Share * (Calm ? 0.5f : 1), up = ArmsUp * fall;
            float circle = Calm ? 0 : Share * (CircleAmber * Math.Min(1, 2 * near) + (CircleRed - CircleAmber) * fall);
            float Out(double at) => circle * (float)Math.Sin(_round + at);
            float Front(double at) => circle * CircleFront * (float)Math.Cos(_round + at);
            Now = new Pose
            {
                Across = k * pushAcross * HipPush * more + Eased(0, across * HipAcross + goAcross * fall * FallHip +
                    sway * SwayHips * Sway(0), Body),
                Along = k * pushAlong * HipPush * more + Eased(1, along * HipAlong + sway * SwayHips * Sway(1), Body),
                Drop = Eased(2, work * KneesReady + Grown(tip) * KneesTip + push * KneesPush + save * KneesSave, Body),
                Pitch = k * pushAcross * ChestPush * (1 - ChestStays) * more + Eased(3, -across * ChestAcross * counter + goAcross * fall * FallAcross +
                    sway * SwayChest * Sway(2), Body),
                Roll = k * pushAlong * ChestPush * more + Eased(4, -along * ChestAlong * counter + goAlong * fall * FallAlong +
                    sway * SwayChest * Sway(3), Body),
                LeftArm = Eased(5, (off < 0 ? -off : -NearArm * off) * more + both + up + sway * SwayArms * Sway(4), Limb),
                RightArm = Eased(6, (off > 0 ? off : NearArm * off) * more + both * RearArm + up + sway * SwayArms * Sway(5), Limb),
                Swing = Eased(7, -(across * ArmSwing + pushAcross * ArmPush) * more + sway * SwayArms * Sway(6), Limb),
                Lean = Eased(8, goAcross * fall * FallLean, Body),
                LeftOut = Out(0), LeftFront = Front(0), RightOut = Out(CircleApart), RightFront = Front(CircleApart),
                // the arms' own raise eases this one (RiderArms.cs)
                Arms = work > 0 ? Math.Min(1, Share) * (ArmsReady + (1 - ArmsReady) * work) : 0,
            };

            float Eased(int i, float to, float lag)
            {
                _out[i].Spring(k * to, lag, dt);
                return _out[i].x;
            }
        }

        /// <summary>the share of his most that he moves at this much of the balance: next to none near the middle, most of it late</summary>
        static float Grown(float tip)
        {
            float t = Math.Min(1, tip);
            return t * (0.3f + 0.7f * t);
        }

        static float Led(Follow f, float to, float dt)
        {
            f.Spring(to, Track, dt);
            return f.x + Math.Max(-AheadMost, Math.Min(AheadMost, f.v * (Track + Ahead)));
        }

        float Sway(int i) => (float)(0.6 * Math.Sin(SwayA[i] * _clock + i) + 0.4 * Math.Sin(SwayB[i] * _clock + 2.3 * i));

        /// <summary>a NaN from the sim stands him up rather than reaching the bones</summary>
        static float In(double v) => double.IsFinite(v) ? (float)Math.Max(-1, Math.Min(1, v)) : 0;
    }
}
