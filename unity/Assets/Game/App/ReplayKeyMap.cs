using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>The replay viewer's fixed keys and pad buttons (TS ReplayState.update reads raw codes, not the keymap).</summary>
    public static class ReplayKeyMap
    {
        /// <param name="takeKeys">-debug: I, O and L mark and save a menu take</param>
        public static ReplayKeys From(in DeviceSnapshot d, bool takeKeys = false)
        {
            bool right = d.KeyHeld(DeviceKey.Right) || d.PadHeld(PAD.RIGHT);
            bool left = d.KeyHeld(DeviceKey.Left) || d.PadHeld(PAD.LEFT);
            return new ReplayKeys
            {
                PlayPause = d.KeyPressed(DeviceKey.Space) || d.PadPressed(PAD.A),
                Faster = d.KeyPressed(DeviceKey.Up) || d.PadPressed(PAD.RB),
                Slower = d.KeyPressed(DeviceKey.Down) || d.PadPressed(PAD.LB),
                Scrub = (right ? 1 : 0) - (left ? 1 : 0),
                NextCamera = d.KeyPressed(DeviceKey.C) || d.PadPressed(PAD.Y),
                Clean = d.KeyPressed(DeviceKey.H) || d.PadPressed(PAD.X),
                Photo = d.KeyPressed(DeviceKey.P),
                ZoomOut = d.KeyPressed(DeviceKey.Minus),
                ZoomIn = d.KeyPressed(DeviceKey.Equals),
                Earlier = d.KeyPressed(DeviceKey.Comma),
                Later = d.KeyPressed(DeviceKey.Period),
                MarkIn = takeKeys && d.KeyPressed(DeviceKey.I),
                MarkOut = takeKeys && d.KeyPressed(DeviceKey.O),
                SaveTake = takeKeys && d.KeyPressed(DeviceKey.L),
            };
        }
    }
}
