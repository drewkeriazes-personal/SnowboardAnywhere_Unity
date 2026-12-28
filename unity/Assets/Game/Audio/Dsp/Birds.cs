using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The birds: now and then one call from somewhere round the listener. A chickadee or a jay calls only from a spot with
    /// trees on it and no higher than its kind lives, a raven from anywhere, so an open bowl is nearly silent. Fewer in a storm,
    /// none at night.
    /// </summary>
    public sealed class Birds
    {
        /// <summary>s: the least time between two chances of a call, and the mean of the random rest of it</summary>
        const double Least = 8, More = 20;
        /// <summary>of the chances with trees all round, the share that is a chickadee's and a jay's; anywhere, a raven's</summary>
        const double Chickadees = 0.4, Jays = 0.2, Ravens = 0.12;
        /// <summary>the canopy score (0..1) that is a tree to sit in, and how far under the treeline the jay stays (m)</summary>
        const double Tree = 0.3, JayBelow = 300;
        /// <summary>m from the listener: how near and how far off a bird calls; a raven, at twice that, is up in the air</summary>
        const double Near = 20, Far = 70, Perch = 6, Flight = 35;
        /// <summary>how many of the calls a storm takes</summary>
        const double Sheltering = 0.85;
        /// <summary>degrees: no bird calls with the sun lower than the first, all do from the second</summary>
        const double Asleep = -3, Awake = 3;
        /// <summary>
        /// each kind's level: they are as loud as each other from 30 m, under the board's glide (tools/ride_sounds/listen_mountain.py)
        /// </summary>
        public const double ChickadeeLevel = 0.35, JayLevel = 0.2, RavenLevel = 0.12;

        readonly Func<double, double, double> _canopy;
        readonly double _treeline;
        readonly bool _west;
        readonly Func<double> _random;
        double _wait;

        /// <param name="canopy">the canopy score 0..1 at a place on the map, 0 where there is none</param>
        /// <param name="treeline">m; null for a mountain wooded to its top</param>
        /// <param name="lonLat">
        /// the pack's place: chickadee and jay are western North America's, so elsewhere, or with no place, only the raven calls
        /// </param>
        /// <param name="random">0 up to 1</param>
        public Birds(Func<double, double, double> canopy, double? treeline, double[] lonLat, Func<double> random)
        {
            _canopy = canopy;
            _treeline = treeline ?? double.PositiveInfinity;
            _west = lonLat?.Length == 2 && lonLat[0] > -150 && lonLat[0] < -103 && lonLat[1] > 32 && lonLat[1] < 62;
            _random = random;
            _wait = Gap();
        }

        double Gap() => Least - More * Math.Log(1 - _random());

        /// <summary>
        /// One frame the mountain is heard in. <paramref name="sun"/> is its height (deg), <paramref name="storm"/> 0 clear .. 1.
        /// </summary>
        public void Step(double dt, double sun, double storm, WorldSound world)
        {
            if (!(dt > 0)) return;
            _wait -= dt;
            if (_wait > 0) return;
            _wait = Gap(); // however long the frame was, one chance
            double calling = Geom2D.SmoothStep(sun, Asleep, Awake) * (1 - Sheltering * SnowShares.Unit(storm));
            if (!(_random() < calling)) return;
            double way = 2 * Math.PI * _random(), metres = Near + (Far - Near) * _random(), pick = _random();
            var off = new V3(Math.Cos(way) * metres, Math.Sin(way) * metres, 0);
            var at = world.At + off;
            if (pick >= 1 - Ravens) world.Hit(WorldSlot.Raven, at + off + new V3(0, 0, Flight), RavenLevel);
            else if (_west && pick < Chickadees + Jays && at.z <= _treeline && _canopy(at.x, at.y) >= Tree)
            {
                at += new V3(0, 0, Perch);
                if (pick < Chickadees) world.Hit(WorldSlot.Chickadee, at, ChickadeeLevel);
                else if (at.z <= _treeline - JayBelow) world.Hit(WorldSlot.Jay, at, JayLevel);
            }
        }
    }
}
