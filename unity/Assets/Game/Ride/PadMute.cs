using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// Controller buttons held through a menu press, ignored until they are let go, so the Cross that pressed Resume,
    /// RIDE, a drop in or a lift pick is not also a jump. Port of TS Controls.padMute and readPad's padMuted
    /// (game/src/sim/Controls.ts). Only buttons: keys and the sticks are never muted. <see cref="RideControls"/> keeps
    /// one over the Input System's button controls; the rule is engine-free so it is tested without Unity.
    /// </summary>
    public sealed class PadMute<TButton> where TButton : class
    {
        /// <summary>travel a button must pass to be muted, and fall under to be let go (TS padMute and readPad)</summary>
        public const float Touched = 0.05f;

        readonly List<TButton> _muted = new List<TButton>();

        /// <summary>some button is muted (otherwise the ride reads its actions as they are)</summary>
        public bool Any => _muted.Count > 0;

        /// <summary>a button held now (<paramref name="travel"/> past <see cref="Touched"/>) reads as up until let go</summary>
        public void Mute(TButton button, float travel)
        {
            if (travel > Touched && !_muted.Contains(button)) _muted.Add(button);
        }

        public bool Muted(TButton button) => _muted.Contains(button);

        /// <summary>once a frame, before the reads: a muted button under <see cref="Touched"/> is live again</summary>
        public void Release(Func<TButton, float> travel)
        {
            for (int i = _muted.Count - 1; i >= 0; i--)
                if (travel(_muted[i]) < Touched) _muted.RemoveAt(i);
        }
    }
}
