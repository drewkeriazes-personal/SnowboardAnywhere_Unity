using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Trees;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The wind over the canopy, the flakes that drift on it and the forest's sounds that hear it, stepped once an unpaused frame
    /// </summary>
    public sealed partial class RideScene
    {
        /// <summary>the wind over the trees, on the ride's clock in every weather</summary>
        readonly WindClock _wind = new WindClock();
        /// <summary>null with -noforestsound, so the A/B carries none of their cost</summary>
        ForestSounds _forest;
        /// <summary>the rider's 1 m canopy eased like the light's, for a pack with no canopy grid</summary>
        readonly CanopyFollow _riderCanopy = new CanopyFollow();

        void BuildForest()
        {
            _wind.ForcedSpeed = _options.WindSpeed;
            _vfx.Snow.Clock = _wind; // the flakes drift on the gust the trees sound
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
        void ForestFrame(double dt)
        {
            _wind.Advance(dt);
            if (_forest == null) return;
            var r = Session.Rider;
            double near = _riderCanopy.Update(r.Surface.Canopy, dt, r.X, r.Y);
            double stand = ForestMix.Stand(Trees.Canopy, near);
            _forest.Step(dt, stand, _wind.Speed(_cover), _wind.Gust, Trees.snowLoad);
        }
    }
}
