using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The main menu's hold on its shot's conditions: while it is up the scene draws the shot's weather, sun and snow,
    /// so the live view matches the still whatever the player saved. Nothing is saved, and a condition picked in the
    /// menu's Settings ends the hold. The new snow cover the hold replaced comes back when it ends. Port of
    /// holdShotConditions and the CONDITION_FIELDS check in game/src/session/Session.ts.
    /// </summary>
    public sealed class ShotHold
    {
        /// <summary>the conditions drawn over the settings, or null</summary>
        public ShotConditions Held { get; private set; }
        double _coverBefore;

        /// <summary>hold `c`; the new snow cover to draw now, or null when a hold was already on (it keeps its first cover)</summary>
        public double? Hold(ShotConditions c, double cover)
        {
            if (Held != null) return null;
            Held = c;
            _coverBefore = cover;
            return SceneLook.NewSnowCover(c.NewSnow);
        }

        /// <summary>hand the player's conditions back; the cover to draw, or null when nothing was held</summary>
        public double? Release()
        {
            if (Held == null) return null;
            Held = null;
            return _coverBefore;
        }

        /// <summary>
        /// A setting changed: a condition field or a reset ends the hold. The cover to draw again, or null to keep the one
        /// drawn (also after a New snow pick, which sets its own).
        /// </summary>
        public double? Picked(string what)
        {
            if (Held == null || !(what == "reset" || ShotConditions.IsField(what))) return null;
            Held = null;
            return what == "newSnow" ? (double?)null : _coverBefore;
        }
    }
}
