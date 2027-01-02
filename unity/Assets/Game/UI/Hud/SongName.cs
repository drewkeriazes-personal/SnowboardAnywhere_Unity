using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The name of the song that starts, one quiet line for a few seconds, cut with an ellipsis. On a ride it stands in the bottom
    /// left corner (<see cref="HudSpots"/>), over the menus and the map at the bottom middle. The looks are in Hud.uss (`#song`)
    /// </summary>
    public sealed class SongName
    {
        public readonly Label el = SpeedReadout.Words("song");
        bool _on, _riding;
        float _wide = -1, _bottom = -1;

        public SongName() => el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Hud"));

        /// <summary>
        /// `name` while it shows, else null; `lines` of the height's text and the `snow` readout under it on a ride; `wide`: the panel
        /// </summary>
        public void Update(string name, bool riding, bool replayBar, int lines, bool snow, float wide)
        {
            if (_on != (name != null)) el.EnableInClassList("show", _on = !_on);
            if (name == null) return; // it fades out where it was
            SpeedReadout.Set(el, name);
            if (_riding != riding) el.EnableInClassList("riding", _riding = riding);
            float most = riding ? HudSpots.SongWide(wide) : HudSpots.MessageWide(wide);
            float bottom = riding ? HudSpots.SongBottom(lines, replayBar, snow) : 48;
            if (float.IsNaN(most) || most == _wide && bottom == _bottom) return;
            el.style.maxWidth = _wide = most;
            el.style.bottom = _bottom = bottom;
        }
    }
}
