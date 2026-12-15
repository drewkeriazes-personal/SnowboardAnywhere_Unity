using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>The raw device snapshot: every key and pad button has a bit of its own.</summary>
    public sealed class DeviceSnapshotTests
    {
        [Test]
        public void EveryKeyHasItsOwnBit()
        {
            foreach (DeviceKey k in Enum.GetValues(typeof(DeviceKey)))
            {
                var d = new DeviceSnapshot();
                d.SetKey(k, true, true);
                foreach (DeviceKey other in Enum.GetValues(typeof(DeviceKey)))
                {
                    Assert.AreEqual(other == k, d.KeyHeld(other), $"{k} held reads as {other}");
                    Assert.AreEqual(other == k, d.KeyPressed(other), $"{k} pressed reads as {other}");
                }
            }
        }

        [Test]
        public void EveryPadButtonHasItsOwnBit()
        {
            for (int b = 0; b < PAD.BUTTONS; b++)
            {
                var d = new DeviceSnapshot();
                d.SetPad(b, true, false);
                for (int other = 0; other < PAD.BUTTONS; other++) Assert.AreEqual(other == b, d.PadHeld(other), $"{b} reads as {other}");
            }
        }
    }
}
