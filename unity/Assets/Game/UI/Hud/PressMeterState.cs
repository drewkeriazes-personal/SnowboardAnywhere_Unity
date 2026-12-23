using System;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// What the press balance meter shows, apart from how it is drawn (<see cref="PressMeter"/> paints it): shown while a
    /// press is held, the needle at the balance clamped a little past the arc so a runaway reads as one, and each end
    /// growing as the needle nears it. The needle and ends change only while pressing, so after a press ends they stay
    /// where it was lost while the meter fades. Port of the update in game/src/ui/PressMeter.ts.
    /// </summary>
    public sealed class PressMeterState
    {
        /// <summary>the needle stops this far out (balance units; the arc ends at 1)</summary>
        public const double Clamp = 1.1;
        /// <summary>an end starts to grow once the needle is past this</summary>
        const double GrowFrom = 0.5;

        /// <summary>half the green middle of a balance running at its usual speed, and where the amber turns red</summary>
        public const double GreenHalf = 0.3, AmberTo = 0.7;

        double _nearTop, _nearBottom;

        /// <summary>shown (a press is held); false while the meter fades out</summary>
        public bool Visible { get; private set; }
        /// <summary>the needle's balance as drawn, -<see cref="Clamp"/> .. <see cref="Clamp"/>, + toward the top</summary>
        public double Needle { get; private set; }
        /// <summary>half the green middle now: narrower the faster the balance runs</summary>
        public double Green { get; private set; } = GreenHalf;
        double _loaded;

        /// <summary>the cross (the end that slams) is at the top: the loaded end is the top</summary>
        public bool CrossAtTop => Cross(0);

        /// <summary>the top (0) or bottom (1) end carries the cross; neither does with no loaded end (a rail's balance)</summary>
        public bool Cross(int end) => end == 0 ? _loaded > 0 : _loaded < 0;

        /// <summary>the top (0) or bottom (1) end's growth: 0 until the needle is past 0.5 toward it, 1 at 1, 1.2 at the clamp</summary>
        public double Near(int end) => end == 0 ? _nearTop : _nearBottom;

        /// <summary>
        /// This frame's press: held (<paramref name="pressing"/>), its <paramref name="balance"/> (-1 .. 1, + up) and loaded
        /// end <paramref name="dir"/> (+1 top, -1 bottom, 0 neither), running <paramref name="haste"/> times as fast as usual.
        /// All of them are read only while pressing.
        /// </summary>
        public void Update(bool pressing, double balance, double dir, double haste = 1)
        {
            Visible = pressing;
            if (!pressing) return;
            _loaded = dir;
            Green = Math.Min(AmberTo, GreenHalf / Math.Max(1e-3, haste));
            Needle = Math.Max(-Clamp, Math.Min(Clamp, balance));
            _nearTop = Math.Max(0, Needle - GrowFrom) / GrowFrom;
            _nearBottom = Math.Max(0, -Needle - GrowFrom) / GrowFrom;
        }
    }
}
