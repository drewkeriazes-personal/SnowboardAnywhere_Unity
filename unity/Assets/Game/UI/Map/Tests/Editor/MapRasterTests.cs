using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.UI.Map.Tests
{
    /// <summary>
    /// The base map's texture on Vail: 1024 px on the long side, uploaded south-up (row 0 of the image is north), a lift's
    /// end dot red, and the hillshade once the mid set is in. The drawing itself is tested in dotnet (Map.Tests).
    /// </summary>
    public sealed class MapRasterTests
    {
        [Test]
        public void BaseMapDrawsTheFeatures()
        {
            var stream = PackStream.Open("vail");
            var r = new MapRaster(stream.Reader);
            Assert.AreEqual(1024, Math.Max(r.width, r.height));
            var l = stream.Reader.Features.Lifts.First(k => k.Name == "Skyline Express Lift").Stations;
            var (px, py) = r.ToPixel(l[0][0], l[0][1]);
            var c = r.texture.GetPixel((int)px, r.height - 1 - (int)py);
            Assert.Greater(c.r, 0.6f, $"the lift's end dot is red: {c}"); Assert.Less(c.g, 0.4f, $"{c}");
            Assert.True(r.TryShade(s => { s.LoadAll(); return true; }), "the hillshade draws once the mid set is in");
            Assert.True(r.shaded);
            Assert.True(r.TryShade(_ => false), "drawn for good: the image it was drawn on is let go");
        }
    }
}
