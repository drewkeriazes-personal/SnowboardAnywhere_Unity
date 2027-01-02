using System;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// Where the HUD's passing words go, so none lies on another (panel px): the messages over the speed's dial, the song's name in
    /// the bottom left corner over the height's lines. Hud.uss has the messages' bottom (`#toast`) and the corners' own sizes
    /// </summary>
    public static class HudSpots
    {
        /// <summary>the HUD's margin, a line of its bottom left text, and what is left free between two things</summary>
        public const float Margin = 16, LineHigh = 30, Gap = 8;
        /// <summary>half the dial, and what the minimap takes from the right edge at most</summary>
        public const float DialHalf = 120, MapFromRight = 16 + 224;
        /// <summary>a message's bottom, over the dial, and the song's while the replay's bar is up</summary>
        public const float MessageBottom = RideGaugeState.Top + 10, OverBar = 110;
        /// <summary>what the snow's readout takes of the bottom left corner: the height's text and the song stand over it</summary>
        public const float SnowHigh = 76;
        const float MessageMost = 600, MessageLeast = 240, SongMost = 340;

        /// <summary>the widest a message in a panel `wide` gets, clear of the minimap; a longer one takes more lines, upward</summary>
        public static float MessageWide(float wide) =>
            Math.Max(MessageLeast, Math.Min(MessageMost, wide - 2 * (MapFromRight + Gap)));

        /// <summary>the widest a song's name gets, clear of a message; a longer one is cut</summary>
        public static float SongWide(float wide) =>
            Math.Max(0, Math.Min(SongMost, (wide - MessageWide(wide)) / 2 - Margin - Gap));

        /// <summary>the song's bottom over `lines` lines of the height's text</summary>
        public static float SongBottom(int lines, bool replayBar, bool snow = false) =>
            Math.Max(replayBar ? OverBar : 0, Margin + (snow ? SnowHigh : 0) + (lines > 0 ? lines * LineHigh + Gap : 0));
    }
}
