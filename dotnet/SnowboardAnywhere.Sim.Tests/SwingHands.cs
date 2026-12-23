using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    enum On { Groomer, Ice, Powder, Moguls }

    /// <summary>a patch that is one kind of snow everywhere (SnowConditions' own numbers for it)</summary>
    sealed class OneSnow : ISnowPatch
    {
        readonly SnowFeel _feel;
        public OneSnow(SnowFeel feel) => _feel = feel;
        public void Apply(double x, double y, SnowState snow, SurfaceInfo surface) => _feel.BlendInto(snow, 1);
        public double Bank(double x, double y) => 0;
    }

    /// <summary>
    /// A rider going straight down a 15 degree slope with a player's hands on a pad, through the game's own mapping: each
    /// finger and the thumb go no faster than a hand does, and the triggers and stick read in frames.
    /// </summary>
    sealed class SwingHands
    {
        /// <summary>the thumb's and a finger's fastest (full throws a second)</summary>
        public const double Thumb = 12, Finger = 12, Slope = 15;
        public readonly Rider R;
        public readonly RideMapping Map = new RideMapping();
        public readonly List<FallReason> Falls = new List<FallReason>();
        public readonly List<string> Tricks = new List<string>();
        public double T, Heading0;
        /// <summary>what the hands are after: the triggers' travel and the stick, y forward</summary>
        public double L2, R2, X, Y;
        public RideSnapshot Now;
        /// <summary>the travels are the hands' own already, not eased here</summary>
        public bool Raw;
        public Action<SwingHands> Each;

        public SwingHands(double v, SnowTriggers how, On on = On.Groomer, PressMode press = PressMode.On, double seed = 1,
            double slope = Slope, IGround ground = null)
        {
            bool moguls = on == On.Moguls;
            var g = ground ?? (moguls ? new MogulPlane(slope, 0.5, MogulShape.Default) : (IGround)new PlaneGround(slope));
            R = new Rider(g, null) { SnowTriggers = how, PressMode = press };
            Heading0 = moguls ? Math.PI : 0;
            R.Surface.Groomed = on == On.Powder || moguls ? 0 : 1;
            if (on == On.Ice) R.SnowPatch = new OneSnow(new SnowFeel(0.5, 0.04, 0, 1, 0.4, 0.004));
            if (on == On.Powder) R.SnowWorld.newSnow = 1;
            R.Reset(0, 0, Heading0, seed);
            R.Z = g.groundHeight(0, 0);
            R.Vx = 0; R.Vy = moguls ? -v : v; R.Vz = -Math.Tan(slope * D) * v;
            R.Speed = v;
            R.Fell += Falls.Add;
            R.TrickLanded += Tricks.Add;
        }

        /// <summary>R1 (+1), L1 (-1) or neither held</summary>
        public void Press(double end) { Now.PressNose = end > 0 ? 1 : 0; Now.PressTail = end < 0 ? 1 : 0; }

        /// <summary>set off `degrees` to the right of straight down, at `v` along it</summary>
        public SwingHands Across(double degrees, double v)
        {
            double a = Heading0 + degrees * D;
            R.Heading = R.BoardYaw = R.TravelYaw = a;
            R.Vx = v * Math.Sin(a); R.Vy = v * Math.Cos(a); R.Vz *= Math.Cos(degrees * D); R.Speed = v;
            return this;
        }

        static float Ease(float now, double want, double rate) =>
            (float)(now + Math.Max(-rate * DT, Math.Min(rate * DT, want - now)));

        public void Step()
        {
            Each?.Invoke(this);
            Now.AcrossLeft = Now.Brake = Raw ? (float)L2 : Ease(Now.AcrossLeft, L2, Finger);
            Now.AcrossRight = Now.Tuck = Raw ? (float)R2 : Ease(Now.AcrossRight, R2, Finger);
            Now.StickX = Raw ? (float)X : Ease(Now.StickX, X, Thumb);
            Now.StickY = Raw ? (float)Y : Ease(Now.StickY, Y, Thumb);
            R.LastHit = "";
            R.Update(DT, Map.Map(Now, R));
            T += DT;
        }

        public SwingHands Ride(double seconds, Action<SwingHands> each = null)
        {
            if (each != null) Each = each;
            for (int n = (int)Math.Round(seconds / DT); n > 0; n--) Step();
            return this;
        }

        /// <summary>the board off his travel, and his travel off the way he started (degrees, + right)</summary>
        public double Off => R.Speed > 0.5 ? angle(R.BoardYaw - Math.Atan2(R.Vx, R.Vy)) : angle(R.BoardYaw - R.TravelYaw);
        public double Turned => angle(Math.Atan2(R.Vx, R.Vy) - Heading0);
    }
}
