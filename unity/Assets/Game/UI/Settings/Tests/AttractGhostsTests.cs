using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// The menu's ghosts on a flat field with a ridge that can rise between them and the camera: each take rides as a
    /// full rider body in its outfit and gear, fades where its window starts in frame, draws fewer meshes and poses less
    /// often far out, and is skipped while the terrain hides it (TS world/AttractGhosts.ts).
    /// </summary>
    public sealed class AttractGhostsTests
    {
        /// <summary>
        /// a flat field at 0 m, with a <see cref="Ridge"/> m high bank across y -55..-35 (wider than the 8 sight
        /// samples' spacing)
        /// </summary>
        sealed class Field : IGround
        {
            public double Ridge;
            public double groundHeight(double x, double y, double z = double.NaN) => y > -55 && y < -35 ? Ridge : 0;
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            {
                o ??= new double[3];
                o[0] = 0; o[1] = 0; o[2] = 1;
                return o;
            }
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        readonly Field _field = new Field();
        readonly List<Object> _made = new List<Object>();
        AttractGhosts _ghosts;

        [TearDown]
        public void Clean()
        {
            _ghosts?.Destroy();
            foreach (var o in _made) Object.DestroyImmediate(o);
            _made.Clear();
        }

        /// <summary>a 2 s take north up the field at 10 m/s from (x, 0), sampled at 20 Hz</summary>
        static AttractGhost Take(string discipline, string stance, string outfit, double x = 0)
        {
            string N(double v) => JsonOut.num(v);
            var samples = Enumerable.Range(0, 41).Select(k => JsonOut.obj(("t", N(k / 20.0)), ("x", N(x)), ("y", N(k / 2.0)), ("z", "0"),
                ("h", "0"), ("hd", "0"), ("vy", "10"), ("f", stance == "goofy" ? "17" : "1")));
            var json = JsonOut.obj(("version", "1"), ("discipline", JsonOut.str(discipline)), ("stance", JsonOut.str(stance)),
                ("outfit", outfit == null ? "null" : JsonOut.str(outfit)), ("samples", JsonOut.arr(samples)));
            return new AttractGhost(AttractTake.parse(json), discipline);
        }

        /// <summary>a camera at pack (0, <paramref name="y"/>, <paramref name="z"/>) looking at the take's middle</summary>
        Camera Cam(double y, double z = 5)
        {
            var cam = new GameObject("menu camera").AddComponent<Camera>();
            _made.Add(cam.gameObject);
            cam.farClipPlane = 2000;
            cam.transform.position = WorldFrame.ToUnity(0, y, z);
            cam.transform.LookAt(WorldFrame.ToUnity(0, 10, 0));
            return cam;
        }

        AttractGhosts Ghosts(params AttractGhost[] takes) => _ghosts = new AttractGhosts(takes.ToList(), _field);

        static Renderer[] Meshes(RiderView v) => v.Group.GetComponentsInChildren<Renderer>(true);
        static bool Drawn(RiderView v, string name) =>
            Meshes(v).Any(r => r.name.StartsWith(name) && r.enabled && r.gameObject.activeInHierarchy);

        static bool Wears(RiderView v, string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var want);
            return Meshes(v).SelectMany(r => r.sharedMaterials).Any(m =>
            {
                var c = m.GetColor("_BaseColor");
                return Near(c, want) || Near(c, want.linear) || Near(c, RiderKit.Worn(want)); // the last on the modelled rider's cloth
            });
        }

        static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.03f;

        [UnityTest]
        public IEnumerator RidesInTheTakesOutfitAndGear()
        {
            var g = Ghosts(Take("ski", "goofy", "Neon 90s"), Take("board", "regular", "no such outfit", 3));
            g.Restart(Cam(-30));
            g.Update(0.6);
            yield return null; // the board rig a skier replaces goes at the end of the frame
            Assert.AreEqual(2, g.shown, "both ride");
            var ski = g.View(0);
            Assert.True(Drawn(ski, "ski left") && Drawn(ski, "pole left"), "skis and poles on the ski take");
            Assert.False(Drawn(ski, "deck"), "no board under a skier");
            Assert.True(Wears(ski, "#d6ff00"), "Neon 90s' jacket");
            Assert.True(Wears(ski, "#ffd23f"), "and the yellow lens it comes with");
            var board = g.View(1);
            Assert.True(Drawn(board, "deck") && !Drawn(board, "ski left"), "a board under the board take");
            Assert.True(Wears(board, "#15171c"), "an unknown outfit picks the preset by its place, as TS: All black for the 2nd");
        }

        [UnityTest]
        public IEnumerator AnAddedTakeRidesAfterTheNextRestart()
        {
            var g = Ghosts(Take("board", "regular", "Classic red"));
            g.Restart(Cam(-30));
            g.Add(Take("ski", "goofy", "Neon 90s"));
            Assert.AreEqual(2, g.count);
            Assert.False(g.View(1).Group.gameObject.activeSelf, "hidden until a restart fits its window");
            g.Restart(Cam(-30));
            g.Update(0.6);
            yield return null;
            Assert.AreEqual(2, g.shown, "the saved take rides with the others");
            Assert.True(Drawn(g.View(1), "ski left") && Wears(g.View(1), "#d6ff00"), "in its own gear and outfit");
        }

        static Mesh Worn(RiderView v, string part) => v.Rig.body.Find(part).GetComponent<SkinnedMeshRenderer>().sharedMesh;

        /// <summary>one for the boarders and one for the skiers, whose body has ski boots</summary>
        [Test]
        public void GhostsShareOneBody()
        {
            var g = Ghosts(Take("board", "regular", "Classic red"), Take("board", "goofy", "Neon 90s", 3),
                Take("ski", "regular", "Neon 90s", 6), Take("ski", "regular", "Classic red", 9));
            foreach (string part in new[] { "body head", "body core", "body limbs", "body far" })
                for (int i = 0; i < g.count; i += 2) Assert.AreSame(Worn(g.View(i), part), Worn(g.View(i + 1), part), $"{part} of ghost {i}");
            Assert.AreSame(Worn(g.View(2), "boots"), Worn(g.View(3), "boots"), "the ski boots too");
            Mesh Deck(int i) => g.View(i).Rig.deck.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreNotSame(Deck(0), Deck(1), "each bends its own board");
            Assert.True(Wears(g.View(0), "#ef4444") && Wears(g.View(1), "#d6ff00"), "each in its own colours");
        }

        [Test]
        public void TheFirstPoseBuildsNoRig()
        {
            var g = Ghosts(Take("board", "regular", "Classic red"), Take("board", "goofy", "Classic red", 3),
                Take("ski", "goofy", "Classic red", 6));
            var built = Enumerable.Range(0, g.count).Select(i => g.View(i).Rig).ToList();
            g.Restart(Cam(-30));
            g.Update(0.6);
            Assert.AreEqual(g.count, g.shown, "all three ride");
            for (int i = 0; i < g.count; i++) Assert.AreSame(built[i], g.View(i).Rig, $"ghost {i}: in its take's gear from the start");
        }

        [Test]
        public void StartsOnThePickedBody()
        {
            var s = Settings.Defaults();
            s.obj("outfit")["model"] = "original";
            _ghosts = new AttractGhosts(new List<AttractGhost> { Take("board", "regular", "Classic red") }, _field, s);
            var rig = _ghosts.View(0).Rig;
            Assert.AreEqual(RiderModel.Original, rig.Look.Model);
            _ghosts.Dress(s);
            Assert.AreSame(rig, _ghosts.View(0).Rig, "the same pick builds nothing");
            s.obj("outfit")["model"] = "v4";
            _ghosts.Dress(s);
            Assert.AreEqual(RiderModel.V4, _ghosts.View(0).Rig.Look.Model, "another pick does");
        }

        /// <summary>every material the ghost wears is at the take's alpha, and it casts no shadow</summary>
        static void Fading(AttractGhosts g, double alpha, string when)
        {
            Assert.AreEqual(alpha, g.Alpha(0), 1e-6, when);
            foreach (var r in Meshes(g.View(0)))
            {
                Assert.AreEqual(ShadowCastingMode.Off, r.shadowCastingMode, $"{when}: {r.name}'s shadow");
                foreach (var m in r.sharedMaterials)
                    Assert.AreEqual(alpha, m.GetColor("_BaseColor").a, 1e-5, $"{when}: {m.name} on {r.name}");
            }
        }

        /// <summary>on both bodies, in every gear</summary>
        [UnityTest]
        public IEnumerator FadesWhereItsWindowStartsInFrame([Values] RiderModel model,
            [Values("board regular", "board goofy", "ski regular")] string gear)
        {
            var g = Ghosts(Take(gear.Split(' ')[0], gear.Split(' ')[1], "Classic red"));
            g.View(0).SetLook(RiderLook.Default.WithModel(model));
            g.Restart(Cam(-30));
            Assert.AreEqual(0, g.Alpha(0), 1e-6, "starting in frame, it fades in from nothing");
            g.Update(0.25);
            yield return null; // a rig it replaced goes at the end of the frame
            Fading(g, 0.5, "half way through the 0.5 s fade");
            // the body picked in Settings while it fades
            var other = Settings.Defaults();
            other.obj("outfit")["model"] = model == RiderModel.V4 ? "original" : "v4";
            g.Dress(other);
            g.Update(0.125);
            yield return null;
            Fading(g, 0.75, "on the other body");
            g.Update(0.5);
            Assert.AreEqual(1, g.Alpha(0), 1e-6, "then solid");
            var worn = Meshes(g.View(0)).SelectMany(r => r.sharedMaterials);
            Assert.True(worn.All(m => m.GetColor("_BaseColor").a == 1), "on every material");
            Assert.True(Meshes(g.View(0)).Any(r => r.shadowCastingMode == ShadowCastingMode.On), "with its shadow");
        }

        [Test]
        public void DrawsFewerMeshesFarOut()
        {
            var g = Ghosts(Take("board", "regular", "Classic red"));
            g.View(0).SetLook(RiderLook.Default.WithModel(RiderModel.Original)); // the modelled one has a far body instead
            foreach (var (y, head, binding) in new[] { (-20.0, true, true), (-150.0, true, false), (-400.0, false, false) })
            {
                g.Restart(Cam(y, 20));
                g.Update(0.6);
                var v = g.View(0);
                Assert.True(Drawn(v, "deck") && Drawn(v, "body core") && Drawn(v, "body limbs"), $"{-y} m: the board and the body");
                Assert.AreEqual(head, Drawn(v, "body head"), $"{-y} m: the head");
                Assert.AreEqual(binding, Drawn(v, "binding"), $"{-y} m: the bindings");
                if (y < -250) Assert.True(Meshes(v).All(r => r.shadowCastingMode == ShadowCastingMode.Off), "no shadow far out");
            }
        }

        [Test]
        public void AModelledGhostKeepsItsFarBodyFarOut()
        {
            var g = Ghosts(Take("board", "regular", "Classic red"));
            g.View(0).SetLook(RiderLook.Default.WithModel(RiderModel.V4));
            foreach (var y in new[] { -150.0, -400.0 })
            {
                g.Restart(Cam(y, 20));
                g.Update(0.6);
                Assert.True(Drawn(g.View(0), "body far"), $"{-y} m: the LOD1 body the LODGroup draws out here");
            }
        }

        [Test]
        public void FarOutItSlidesBetweenPoses()
        {
            var g = Ghosts(Take("board", "regular", "Classic red"));
            g.Restart(Cam(-400, 20));
            for (int f = 1; f <= 30; f++)
            {
                g.Update(1 / 60.0);
                var at = g.View(0).Group.position;
                var want = WorldFrame.ToUnity(0, 10 * f / 60.0, 0);
                if (f == 1) continue;
                Assert.AreEqual(want.z, at.z, 0.02, $"frame {f}: on the take's line, posed or slid");
            }
        }

        [Test]
        public void HiddenBehindTheRidge()
        {
            var g = Ghosts(Take("board", "regular", "Classic red"));
            _field.Ridge = 40;
            g.Restart(Cam(-70)); // inside 80 m: checked every frame
            g.Update(0.6);
            Assert.AreEqual(0, g.shown, "the ridge hides it, and it is not drawn");
            _field.Ridge = 0;
            g.Update(1 / 60.0);
            Assert.AreEqual(1, g.shown, "out from behind the terrain it rides at once");
        }
    }
}
