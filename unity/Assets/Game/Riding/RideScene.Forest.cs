using System;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Trees;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The wind over the canopy, the flakes that drift on it and the forest's sounds that hear it, stepped once an unpaused frame
    /// </summary>
    public sealed partial class RideScene
    {
        /// <summary>the wind over the trees, on the ride's clock in every weather</summary>
        readonly WindClock _wind = new WindClock();
        /// <summary>null with -noforestsound</summary>
        ForestSounds _forest;
        /// <summary>the rider's 1 m canopy eased like the light's, for a pack with no canopy grid</summary>
        readonly CanopyFollow _riderCanopy = new CanopyFollow();

        void BuildForest()
        {
            _wind.ForcedSpeed = _options.WindSpeed;
            _vfx.Snow.Clock = _wind; // the flakes drift on the gust the trees sound
            if (!_options.NoForestSound) _forest = Child<ForestSounds>("Forest sounds");
        }

        /// <summary>the stand at the listener: the 10 m canopy the light is at, or 0.8 of the eased 1 m canopy where that is more</summary>
        void ForestFrame(double dt)
        {
            _wind.Advance(dt);
            if (_forest == null) return;
            var r = Session.Rider;
            double near = _riderCanopy.Update(r.Surface.Canopy, dt, r.X, r.Y);
            double stand = Math.Max(Trees.Canopy, 0.8 * near);
            _forest.Step(dt, stand, _wind.Speed(_cover), _wind.Gust, Trees.snowLoad);
        }
    }
}
