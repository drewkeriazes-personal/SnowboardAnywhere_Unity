using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>The replay viewer's fixed keys and pad buttons (TS ReplayState.update reads raw codes, not the keymap).</summary>
    public static class ReplayKeyMap
    {
        public static ReplayKeys From(in DeviceSnapshot d)
        {
            bool right = d.KeyHeld(DeviceKey.Right) || d.PadHeld(PadButton.DpadRight);
            bool left = d.KeyHeld(DeviceKey.Left) || d.PadHeld(PadButton.DpadLeft);
            return new ReplayKeys
            {
                PlayPause = d.KeyPressed(DeviceKey.Space) || d.PadPressed(PadButton.South),
                Faster = d.KeyPressed(DeviceKey.Up) || d.PadPressed(PadButton.RightShoulder),
                Slower = d.KeyPressed(DeviceKey.Down) || d.PadPressed(PadButton.LeftShoulder),
                Scrub = (right ? 1 : 0) - (left ? 1 : 0),
                NextCamera = d.KeyPressed(DeviceKey.C) || d.PadPressed(PadButton.North),
                Clean = d.KeyPressed(DeviceKey.H) || d.PadPressed(PadButton.West),
                Photo = d.KeyPressed(DeviceKey.P),
                ZoomOut = d.KeyPressed(DeviceKey.Minus),
                ZoomIn = d.KeyPressed(DeviceKey.Equals),
                Earlier = d.KeyPressed(DeviceKey.Comma),
                Later = d.KeyPressed(DeviceKey.Period),
            };
        }
    }
}
