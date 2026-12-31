using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The ride scene while the gear room is open: it stands still, unlit and silent behind it.</summary>
    public sealed partial class RideScene
    {
        /// <summary>
        /// A frame of <see cref="RideView.Room"/>: nothing moves and nothing streams (the room has its own camera). The
        /// effects go silent and the music plays low, as behind the pause menu, and the sun is off: URP lights every
        /// camera with it, whatever its layers.
        /// </summary>
        void RoomFrame(float dt)
        {
            SoundFrame(RideView.Room, dt);
            _vfx.PuffsHeld = true;
            Sky.Sun.enabled = false;
        }

        /// <summary>the room is shut: the sun back on for the frame about to be drawn, its ambient with it</summary>
        public void LeaveRoom()
        {
            Sky.Sun.enabled = true;
            Sky.Apply();
        }

        /// <summary>the lens worn now, Auto picked for the weather and the sun drawn</summary>
        string WornLens => Lenses.Resolve(_lens.Setting, _lens.Weather, _lens.SunHeight);

        /// <summary>the goggles as the ride wears them now: what Auto picks from, and the lens itself</summary>
        public void WearLens(GoggleLens lens)
        {
            (lens.Setting, lens.Strength, lens.Weather, lens.SunHeight) = (_lens.Setting, _lens.Strength, _lens.Weather, _lens.SunHeight);
        }

        /// <summary>
        /// your gear on any rider: the outfit's colours and pieces and the goggles in the lens worn, read from the settings
        /// here since an outfit being tried on brings its lens before anything is applied
        /// </summary>
        public void Dress(RiderView view, Settings s)
        {
            _lens.Setting = Look().Lens;
            var o = s.obj("outfit");
            string C(string k) => o != null && o.TryGetValue(k, out var v) ? v as string : null;
            view.SetOutfit(C("jacket"), C("pants"), C("helmet"), C("board"), C("gloves"));
            view.SetLook(RiderLook.FromOutfit(o));
            view.SetLens(WornLens);
        }
    }
}
