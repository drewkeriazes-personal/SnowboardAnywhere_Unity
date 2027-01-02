using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.RideSounds
{
    /// <summary>A few seconds of riding that shows one sound off</summary>
    sealed class Clip
    {
        public string Name;
        public double Seconds;
        /// <summary>sets the ride at a time into the clip</summary>
        public Action<ScriptedRide, double> Ride;
        public GroomedSound Groomed;

        const double Cruise = 14;

        static void Snow(ScriptedRide r, string kind)
        {
            r.snow.groomed = kind == "groomed" ? 1 : 0;
            r.snow.powder = kind == "powder" ? 1 : 0;
            r.snow.ice = kind == "ice" ? 1 : 0;
            r.snow.chop = kind == "chop" ? 1 : 0;
        }

        /// <summary>turns: an edge rolled on, held and rolled off, then the other one</summary>
        static void Turns(ScriptedRide r, double t, double each)
        {
            double turn = Math.Sin(Math.PI * t / each);
            r.edgeAngle = Math.Sign(turn) * Math.Min(0.85, 1.6 * Math.Abs(turn));
            r.lateralG = 1.4 * r.edgeAngle;
        }

        static Clip Glide(string name, string snow, GroomedSound groomed = GroomedSound.Corduroy) => new Clip
        {
            Name = name, Seconds = 5, Groomed = groomed,
            Ride = (r, t) => { Snow(r, snow); r.speed = Cruise; },
        };

        /// <summary>a second on the snow, in the air, and down with this shock</summary>
        static Clip Landing(string name, string snow, double shock, double air) => new Clip
        {
            Name = name, Seconds = 1 + air + 1.6,
            Ride = (r, t) =>
            {
                Snow(r, snow);
                r.speed = 12;
                r.onGround = t < 1 || t >= 1 + air;
                r.airTime = r.onGround ? 0 : t - 1;
                r.vz = t < 1.05 ? 4 : -4;
                r.landingShock = t < 1 + air ? 0 : Math.Max(0, shock - 3 * (t - 1 - air));
            },
        };

        static Clip Brake(string name, string snow) => new Clip
        {
            Name = name, Seconds = 3.5,
            Ride = (r, t) =>
            {
                Snow(r, snow);
                r.speed = t < 0.8 ? 16 : Math.Max(0, 16 - 7 * (t - 0.8));
                r.scrape = t < 0.8 ? 0 : Math.Min(1, (t - 0.8) / 0.2) * Math.Min(1, r.speed / 3);
            },
        };

        /// <summary>on a chair, over four towers</summary>
        static Clip Chair(string name) => new Clip
        {
            Name = name, Seconds = 10,
            Ride = (r, t) =>
            {
                r.onLift = true;
                r.onGround = false;
                r.speed = 5;
                r.chairPassed = t >= 1 && (t - 1) % 2.5 < 1 / 60.0 - 1e-6;
            },
        };

        /// <summary>slides up to the chair, sits, rides, and steps off at 5 s</summary>
        static Clip OnAndOff(string name) => new Clip
        {
            Name = name, Seconds = 8,
            Ride = (r, t) =>
            {
                Snow(r, "groomed");
                r.onLift = t >= 1.5 && t < 5;
                r.onGround = !r.onLift;
                r.speed = r.onLift ? 5 : 2;
            },
        };

        /// <summary>a nose press that goes: fine for a second, then nearer and nearer to over the front</summary>
        static Clip Press(string name, string snow) => new Clip
        {
            Name = name, Seconds = 4,
            Ride = (r, t) => { Snow(r, snow); r.speed = 10; r.tipping = t < 3.2 ? Math.Max(0, (t - 1) / 2.2) : 0; },
        };

        static Clip Turning(string name, string snow, double seconds) => new Clip
        {
            Name = name, Seconds = seconds,
            Ride = (r, t) => { Snow(r, snow); r.speed = 16; Turns(r, t, 1.6); },
        };

        public static readonly List<Clip> All = new List<Clip>
        {
            Glide("powder", "powder"),
            Turning("powder-turns", "powder", 6.4),
            Glide("groomed-a-hush", "groomed", GroomedSound.Hush),
            Glide("groomed-b-carpet", "groomed", GroomedSound.Carpet),
            Glide("groomed-c-corduroy", "groomed"),
            Turning("carve", "groomed", 6.4),
            Glide("ice", "ice"),
            Turning("ice-turns", "ice", 6.4),
            Glide("chop", "chop"),
            Brake("brake", "groomed"),
            Brake("brake-ice", "ice"),
            Landing("landing-powder-small", "powder", 0.15, 0.5),
            Landing("landing-powder-big", "powder", 0.85, 1.4),
            Landing("landing-groomed-small", "groomed", 0.15, 0.5),
            Landing("landing-groomed-medium", "groomed", 0.45, 0.9),
            Landing("landing-groomed-big", "groomed", 0.85, 1.4),
            Landing("landing-ice-small", "ice", 0.15, 0.5),
            Landing("landing-ice-big", "ice", 0.85, 1.4),
            Press("press-lost", "groomed"),
            Press("press-lost-powder", "powder"),
            Press("press-lost-ice", "ice"),
            Chair("lift-chair"),
            OnAndOff("lift-on-off"),
        };
    }

    /// <summary>the ride's numbers, set by a clip</summary>
    sealed class ScriptedRide : IRideSounds
    {
        public double speed { get; set; }
        public bool onGround { get; set; } = true;
        public bool onLift { get; set; }
        public bool chairPassed { get; set; }
        public bool tuck => false;
        public double treeThump => 0;
        public double listenerCanopy => 0;
        public double edgeAngle { get; set; }
        public double toeSign => 1;
        public double hardCarve => 0;
        public double lateralG { get; set; }
        public double skid => 0;
        public double scrape { get; set; }
        public double landingShock { get; set; }
        public double slopeDeg => 18;
        public double airTime { get; set; }
        public double vz { get; set; }
        public double crashed => 0;
        public string lastHit => "";
        public SurfaceInfo surface { get; } = new SurfaceInfo();
        public SnowState snow { get; } = new SnowState();
        public bool unstrapped => false;
        public bool onFoot => false;
        public double exertion => 0;
        public StrapState strapState => StrapState.None;
        public SkateState skate => SkateState.None;
        public double skateUnclip => Tuning.SkateUnclip;
        public Discipline discipline => Discipline.Board;
        public bool pressing => false;
        public double pressBalance => 0;
        public double tipping { get; set; }
        public JibType? grind => null;
    }
}
