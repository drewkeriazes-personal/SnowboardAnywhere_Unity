using System;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The wind over the canopy, the flakes that drift on it and the forest's sounds that hear it (stepped once an unpaused
    /// frame), and the trees near the rider letting go of their snow on its gusts
    /// </summary>
    public sealed partial class RideScene
    {
        /// <summary>the wind over the trees, on the ride's clock in every weather</summary>
        readonly WindClock _wind = new WindClock();
        /// <summary>null with -noforestsound, so the A/B carries none of their cost</summary>
        ForestSounds _forest;
        /// <summary>the rider's 1 m canopy eased like the light's, for a pack with no canopy grid</summary>
        readonly CanopyFollow _riderCanopy = new CanopyFollow();
        /// <summary>the stand at the rider last frame, 0 open .. 1 closed</summary>
        double _stand;
        /// <summary>
        /// the wind clock's time less the replay clock's, kept from the last live frame so a replay reads the swell the ride had
        /// </summary>
        double _windOffset;
        /// <summary>the storm's load on the trees and the midday warmth that drops it (set with the day's snow)</summary>
        double _treeStorm, _treeWarmth;

        /// <summary>
        /// the replay clock in a live ride: the recording's time (RideFlow sets it); null drops no snow off the trees by itself
        /// </summary>
        public Func<double> RecordingClock { get; set; }

        /// <summary>the ride's spray, which the locals on the run throw their snow into</summary>
        public Spray Spray => _vfx.Spray;

        void BuildForest()
        {
            Session.Trees.Cut = LiftCut.Of(Session.Pack, ShippedContract.Value).Clear; // solid where the forest draws them
            _wind.ForcedSpeed = _options.WindSpeed;
            _vfx.Snow.Clock = _wind; // the flakes drift on the gust the trees sound
            _vfx.Stand = Session.Pack.CanopyAt; // no snow blows off a ridge the trees stand on
            _vfx.Rock = SnowVfx.RockOf(Session.Ground);
            ApplyForestSound();
        }

        /// <summary>
        /// -noforestsound, live: the forest on the rider's own sounds (the shelf and the tail) and the forest's own sounds (ear
        /// wind, sough, creaks), built or dropped; the wind clock still runs for the flakes
        /// </summary>
        void ApplyForestSound()
        {
            bool on = !_options.NoForestSound;
            _sounds.Audio.Forest = on;
            if (on == (_forest != null)) return;
            if (on)
            {
                _forest = Child<ForestSounds>("Forest sounds");
                return;
            }
            Destroy(_forest.GetComponent<AudioSource>().clip);
            Destroy(_forest.gameObject);
            _forest = null;
        }

        /// <summary>the stand at the listener (ForestMix.Stand), from the 10 m canopy the light is at and the eased 1 m canopy</summary>
        void ForestFrame(RideView view, double dt)
        {
            _wind.Advance(dt);
            var r = Session.Rider;
            double near = _riderCanopy.Update(r.Surface.Canopy, dt, r.X, r.Y);
            _stand = ForestMix.Stand(Trees.Canopy, near); // the tree unloads read it, with or without the forest sounds
            // still air on the menu and the map: their camera is not in these trees
            double wind = view == RideView.Menu || view == RideView.Held ? 0 : _wind.Speed(_cover);
            _forest?.Step(dt, _stand, wind, _wind.Gust, Trees.snowLoad);
        }

        /// <summary>how often a loaded tree lets go, times the default: Settings > Snow falling off trees, -unload over it</summary>
        public double TreeSnowRate => FlagOptions.TreeSnowRate(_settings, _options);

        /// <summary>
        /// After the frame's tree snow: a tree near the rider may let go of its snow (TreeUnload), rolled on the replay
        /// clock <paramref name="clock"/>, with its thump in the ride sounds, which also hear the boughs he is in.
        /// Live frames keep the wind clock's offset from it.
        /// </summary>
        void UnloadFrame(in BrushRider r, double clock, bool live)
        {
            if (_sounds != null) _sounds.Audio.Boughs = _shed.Touching;
            if (double.IsNaN(clock) || _cam == null) return;
            if (live) _windOffset = _wind.Time - clock;
            var cam = _cam.transform;
            var (cx, cy, cz) = WorldFrame.ToPack(cam.position);
            var (fx, fy, _) = WorldFrame.DirToPack(cam.forward);
            double fl = Math.Sqrt(fx * fx + fy * fy);
            var (east, north) = WindClock.Drift(clock + _windOffset);
            double wind = _wind.Speed(_cover), drift = Math.Sqrt(east * east + north * north);
            var f = new TreeUnload.Frame
            {
                Clock = clock, Stand = _stand, Storm = _treeStorm, Warmth = _treeWarmth, Rate = TreeSnowRate,
                Gust = TreeUnload.GustOf(_wind.SwellSpeed(clock + _windOffset)),
                WindEast = drift > 0 ? east / drift * wind : 0, WindNorth = drift > 0 ? north / drift * wind : 0,
                RiderX = r.X, RiderY = r.Y, RiderZ = r.Z, CameraX = cx, CameraY = cy, CameraZ = cz,
                ViewEast = fl > 1e-6 ? fx / fl : 0, ViewNorth = fl > 1e-6 ? fy / fl : 0,
            };
            if (_shed.Unload(f, out var e)) _sounds?.TreeUnload(e.Distance, e.Thump, e.Bomb);
        }
    }
}
