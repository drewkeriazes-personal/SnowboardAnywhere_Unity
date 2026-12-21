using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// A pack's `parks` block (MapPacker DATA-018) read and built on synth's ground: a hand-made block in the pack format,
    /// its jumps where synth's -parkTest line puts them, every jump of every line built at its x, y and heading, rails and
    /// boxes left alone, a bad size or a hill the jump cannot take reported, and -parkTest's drop-in above the named park.
    /// </summary>
    public sealed class PackParksTests
    {
        PackReader _pack;
        IGround _ground;

        [SetUp]
        public void Open()
        {
            _pack = PackReader.Load(Repo.PackDir("synth"));
            _ground = new RideSession(new PackStream(_pack, new ConcurrentQueue<string>().Enqueue)).Ground;
        }

        /// <summary>a parks block with the test line's three jumps as one park's line, a rail between and two bad jumps</summary>
        string Block(out JumpShape[] line)
        {
            line = ParkTestLine.Lay(_pack.Features, _pack.Meta.Bounds, _ground, "Fall Line").Jumps.ToArray();
            Assume.That(line.Length, Is.EqualTo(3));
            string Jump(JumpShape j, string size) => string.Format(CultureInfo.InvariantCulture,
                "{{\"type\":\"jump\",\"size\":\"{0}\",\"at\":10,\"offset\":0,\"x\":{1},\"y\":{2},\"heading\":{3}}}",
                size, j.X, j.Y, (j.Heading * 180 / Math.PI + 360) % 360);
            var flat = line[0];
            return "{\"season\":\"2025-26\",\"parks\":[{\"name\":\"Synth Park\",\"osmId\":42,\"size\":\"large\",\"width\":40," +
                "\"line\":[[0,0,0],[0,10,0]],\"outline\":[[0,0],[1,0],[1,1]],\"lines\":[" +
                "{\"name\":\"Main\",\"features\":[" + Jump(line[0], "small") + "," +
                "{\"type\":\"rail\",\"kind\":\"down\",\"length\":8,\"at\":20,\"offset\":4,\"x\":1,\"y\":2,\"heading\":180}," +
                Jump(line[1], "medium") + "," + Jump(line[2], "large") + "]}," +
                "{\"name\":\"Odd\",\"features\":[" + Jump(flat, "huge") + "," +
                // facing back up the hill: the ground rises ahead, too flat for any jump
                string.Format(CultureInfo.InvariantCulture, "{{\"type\":\"jump\",\"size\":\"small\",\"at\":5,\"offset\":0,\"x\":{0},\"y\":{1},\"heading\":{2}}}",
                    flat.X, flat.Y, (flat.Heading * 180 / Math.PI + 180) % 360) + "]}]}]}";
        }

        [Test]
        public void EveryJumpIsBuiltAtItsPlaceAndHeading()
        {
            var features = Features.Parse("{\"parks\":" + Block(out var line) + "}");
            Assert.That(features.Parks.Season, Is.EqualTo("2025-26"));
            Assert.That(features.Parks.Parks[0].OsmId, Is.EqualTo("42"));
            var parks = PackParks.Lay(features, _ground);
            Assert.That(parks.Jumps.Select(j => j.Size), Is.EqualTo(new[] { JumpSize.Small, JumpSize.Medium, JumpSize.Large }),
                "the jumps in order; the rail is not a jump");
            for (int i = 0; i < 3; i++)
            {
                Assert.That(parks.Jumps[i].X, Is.EqualTo(line[i].X).Within(1e-9));
                Assert.That(parks.Jumps[i].Y, Is.EqualTo(line[i].Y).Within(1e-9));
                Assert.That(Math.IEEERemainder(parks.Jumps[i].Heading - line[i].Heading, 2 * Math.PI), Is.EqualTo(0).Within(1e-9));
                Assert.That(parks.Jumps[i].HillDeg, Is.EqualTo(line[i].HillDeg).Within(1e-6), "the hill there, as the test line measures it");
            }
            Assert.That(parks.Problems.Count, Is.EqualTo(2), string.Join("\n", parks.Problems));
            Assert.That(parks.Problems[0], Does.Contain("no size"));
            Assert.That(parks.Problems[1], Does.Contain("too flat or too steep"));
            TestContext.Out.WriteLine(parks.Text());
        }

        [Test]
        public void TheDropInIsAboveTheNamedParksFirstJump()
        {
            var parks = PackParks.Lay(Features.Parse("{\"parks\":" + Block(out var line) + "}"), _ground);
            foreach (string name in new[] { "", "synth park" })
            {
                var d = parks.DropIn(name, out string park);
                Assert.That(park, Is.EqualTo("Synth Park"));
                Assert.That(Geom2D.Length(d[0] - line[0].X, d[1] - line[0].Y), Is.EqualTo(PackParks.DropInAbove).Within(1e-6));
                line[0].PointAt(-PackParks.DropInAbove, out double x, out double y);
                Assert.That(d[0], Is.EqualTo(x).Within(1e-6), "up the jump's line");
                Assert.That(d[1], Is.EqualTo(y).Within(1e-6));
            }
            Assert.That(parks.DropIn("Nowhere", out _), Is.Null);
        }

        [Test]
        public void APackWithoutParksBuildsNone()
        {
            Assert.That(_pack.Features.Parks, Is.Null, "synth has no parks block");
            var parks = PackParks.Lay(_pack.Features, _ground);
            Assert.That(parks.Jumps, Is.Empty);
            Assert.That(parks.DropIn("", out _), Is.Null);
        }
    }
}
