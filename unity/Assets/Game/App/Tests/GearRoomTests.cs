using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The gear room through Main.unity: opened from the live menu and from a paused ride, a piece changed on the rider in it
    /// and on the one riding, and everything it borrows given back (the camera, the sun, the fog and ambient, the menus, the
    /// ride where it stood, the rider's snow). Play mode, with packs/synth.
    /// </summary>
    public sealed class GearRoomTests
    {
        const string RoomObject = "Gear room";
        static readonly int SnowCover = Shader.PropertyToID("_RiderSnowCoverK"), Wind = Shader.PropertyToID("_RiderWind");
        App _app;

        [SetUp]
        public void Profile() => App.TestProfile = true;

        [TearDown]
        public void NoProfile()
        {
            App.TestProfile = false;
            RunOptions.Current = null;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
        }

        IEnumerator Boot(bool live, string scene = "cheers")
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "synth", "meta.json")))
                Assert.Ignore("no synth pack (set SBA_PACKS)");
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth", "-gearScene", scene });
            SceneManager.LoadScene("Main");
            yield return null;
            _app = Object.FindAnyObjectByType<App>();
            yield return Until(() => _app.Menu != null && (!live || _app.Menu.ready), 540, "the menu");
        }

        static IEnumerator Until(System.Func<bool> done, float seconds, string what)
        {
            for (float t0 = Time.realtimeSinceStartup; !done();)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, seconds, what);
                yield return null;
            }
        }

        static Camera Drawing() => Camera.allCameras.Single();
        static bool RoomExists => GameObject.Find(RoomObject) != null;

        IEnumerator Enter(Button by)
        {
            NavScreen.Press(by);
            yield return Until(RoomReady, 30, "the room opens");
            Assert.True(RoomExists);
            Assert.AreEqual("Gear room camera", Drawing().name, "the room's camera is the only one drawing");
            Assert.False(_app.Scene.Sky.Sun.enabled, "the mountain's sun does not light the room");
            Assert.False(RenderSettings.fog, "no fog indoors");
        }

        /// <summary>the whole UI: the menu itself is off the panel in a ride</summary>
        VisualElement Ui => _app.GetComponent<UIDocument>().rootVisualElement;

        /// <summary>the room's screen: the pause menu has a button by the same name</summary>
        VisualElement Room => Ui.Children().Single(e => e.name == "gear");

        bool RoomReady() => RoomExists && Room.Q(className: "black").style.opacity.value == 0;

        IEnumerator Leave()
        {
            NavScreen.Press(Ui.Q<Button>("gear-done"));
            yield return Until(() => Room.style.display == DisplayStyle.None, 30, "the room shuts");
            Assert.False(RoomExists, "nothing of it is left in the scene");
            Assert.True(_app.Scene.Sky.Sun.enabled, "the sun is back");
        }

        /// <summary>what the room borrows from the whole game</summary>
        string Borrowed() => string.Join("; ", Drawing().name, RenderSettings.fog, RenderSettings.ambientMode,
            RenderSettings.ambientSkyColor,
            RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor, RenderSettings.reflectionIntensity,
                Probe(RenderSettings.ambientProbe),
            Shader.GetGlobalFloat(SnowCover), Shader.GetGlobalVector(Wind));

        /// <summary>the mouse pressed and let go on the room, at a place in its camera's view</summary>
        static void Press(VisualElement gear, Vector2 share)
        {
            var room = gear.worldBound;
            var at = new Vector2(room.x + share.x * room.width, room.y + (1 - share.y) * room.height);
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = at })) Send(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = at })) Send(up);
            void Send(EventBase e)
            {
                e.target = gear.Q(className: "turn");
                e.target.SendEvent(e);
            }
        }

        static Color32 Swatch(string lens)
        {
            int rgb = Lenses.Swatch(lens);
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        /// <summary>the lens colour as drawn: a material rounds a colour's last digits</summary>
        static Color32 Goggles(Transform on) => on.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
            .First(m => m.name == "goggles kit").GetColor("_BaseColor");

        static int Locals() => Resources.FindObjectsOfTypeAll<Material>().Count(m => m.name.StartsWith("local "));

        static int Furs() => Resources.FindObjectsOfTypeAll<Material>().Count(m => m.name.StartsWith("yeti "));

        static string Probe(SphericalHarmonicsL2 p) => $"{p[0, 0]:F4} {p[1, 0]:F4} {p[2, 0]:F4} {p[0, 1]:F4}";

        [UnityTest, Timeout(600000)]
        public IEnumerator FromTheMenuAndBack()
        {
            yield return Boot(false);
            if (!_app.Menu.ready)
            {
                _app.Menu.PressGear();
                yield return null;
                Assert.False(RoomExists, "not before the resort has loaded");
                StringAssert.Contains("gear room", _app.Menu.note);
            }
            yield return Until(() => _app.Menu.ready, 540, "the menu goes live");
            yield return null;
            string before = Borrowed();
            int fur = Furs();
            var game = Drawing();
            var (at, turn, fov) = (game.transform.position, game.transform.rotation, game.fieldOfView);
            yield return Enter(_app.Menu.el.Q<Button>("gear-link"));
            Assert.AreEqual((at, turn, fov), (game.transform.position, game.transform.rotation, game.fieldOfView),
                "the picture of the mountain is taken and the game's camera put back");
            Assert.AreEqual(DisplayStyle.None, _app.Menu.el.style.display.value, "the menu steps out");

            var gear = Room;
            string preset = GearRows.Value(_app.Settings, "outfit.preset");
            string jacket = GearRows.Hex(_app.Settings, "outfit.jacket");
            NavScreen.Press(gear.Q("g-outfit.preset").Query<Button>(className: "arr").Last());
            yield return null;
            Assert.AreNotEqual(preset, GearRows.Value(_app.Settings, "outfit.preset"), "the setting changed");
            Assert.AreNotEqual(jacket, GearRows.Hex(_app.Settings, "outfit.jacket"));
            ColorUtility.TryParseHtmlString(GearRows.Hex(_app.Settings, "outfit.jacket"), out var worn);
            var jackets = GameObject.Find(RoomObject).GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => r.sharedMaterials)
                .Where(m => m.name == "jacket kit").ToList();
            Assert.That(jackets, Is.Not.Empty);
            Assert.That(jackets.All(m => m.GetColor("_BaseColor") == RiderKit.Worn(worn)), "he wears it at once");
            Assert.That(GameObject.Find(RoomObject).GetComponentsInChildren<Renderer>(true).Select(r =>
                r.gameObject.layer).Distinct().Single(),
                Is.EqualTo(LayerMask.NameToLayer("GearRoom")), "and nothing of the room is on a layer the mountain's camera draws alone");

            var room = GameObject.Find(RoomObject).GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
                .Where(m => m.name.StartsWith("gear room ")).ToList();
            Assert.Greater(room.Count, 6);
            Assert.That(room.All(m => m.GetFloat("_ClearCoatMask") == 1), "the fire and the window glow whatever the light outside");

            string lens = Game.UI.Settings.OUTFIT_LENS[GearRows.Value(_app.Settings, "outfit.preset")];
            Assert.AreEqual(Swatch(lens), Goggles(GameObject.Find(RoomObject).transform), "the outfit's lens on him in the room");

            NavScreen.Press(gear.Q("g-outfit.preset").Q<Button>(className: "open"));
            var tiles = MenuNav.top.root;
            MenuNav.top.Focus(tiles.Query(className: "tile").Where(t => t.Q<Label>(className: "lbl").text == "Powder blue").First());
            Assert.AreEqual(Swatch("blue"), Goggles(GameObject.Find(RoomObject).transform), "an outfit only tried on brings its lens");
            NavScreen.Press(tiles.Q("outfits-done"));
            Assert.AreEqual(Swatch(lens), Goggles(GameObject.Find(RoomObject).transform), "and it goes with it");

            for (float from = Time.realtimeSinceStartup; Time.realtimeSinceStartup - from < 1;) yield return null; // at the stop by now
            var mug = GameObject.Find("mug").transform;
            Assert.AreEqual("mug hand", mug.parent.name, "the yeti has his beer");
            Assert.Less(Vector3.Distance(mug.parent.parent.position, mug.position), 0.4f, "in his fist");
            var eye = Drawing();
            var rider = GameObject.Find(RoomObject).GetComponentsInChildren<SkinnedMeshRenderer>()
                .First(r => r.sharedMaterials.Any(m => m.name == "jacket kit")).bounds.center;
            foreach (var part in new[] { mug, mug.root.GetComponentsInChildren<Transform>().First(t => t.name == "LFoot") })
            {
                var seen = eye.WorldToViewportPoint(part.position);
                Assert.That(seen.x, Is.InRange(0.6f, 1f), $"{part.name}: right of the rider and well clear of the panel");
                Assert.Greater(seen.z, eye.WorldToViewportPoint(rider).z, $"{part.name}: behind the rider");
            }

            var walls = GameObject.Find(RoomObject).transform;
            var picture = walls.Find("picture").GetComponent<Renderer>();
            Assert.AreEqual("mountain picture", picture.sharedMaterial.GetTexture("_BaseMap").name);
            // 4 cm of frame round it, and the post's near side is at 0.21
            Assert.Less(walls.InverseTransformPoint(picture.bounds.max).z + 0.04f, 0.21f - 0.05f, "its frame hangs clear of the post");
            // the stove's own half width and depth, and the length of his hair
            Vector3 facing = GearRoomShell.FireFacing, side = Vector3.Cross(Vector3.up, facing), stove = GearRoomShell.Fire - facing * 0.27f;
            var bones = mug.root.GetComponentsInChildren<Transform>();
            foreach (string limb in new[] { "LArm", "LFore", "LHand", "LThigh", "LShin", "LFoot" })
            {
                var from = walls.InverseTransformPoint(bones.First(t => t.name == limb).position) - stove;
                float ahead = Mathf.Abs(Vector3.Dot(from, facing)), along = Mathf.Abs(Vector3.Dot(from, side));
                Assert.That(ahead > 0.29f + 0.1f || along > 0.35f + 0.1f, $"the yeti's {limb} is clear of the stove");
            }
            Transform Wall(string mesh) => walls.Find("wall " + mesh);
            foreach (string piece in new[] { "Board_Plain", "Board_MountainRepair", "Board_RetroStripes", "Board_NightMoon",
                "Board_TwinSuns", "Board_Ridgeline",
                "Board_TealLeaves", "Board_Mini", "MiniBoot_L", "MiniBoot_R", "Boot_L", "Boot_R" })
                Assert.NotNull(Wall(piece), $"{piece} is in the room");
            NavScreen.Press(gear.Q<Button>("tab-Board")); // the rack is out of the first stop's picture
            for (int i = 0; i < 90; i++) yield return null;
            Click("Board_NightMoon");
            Assert.AreEqual("nightMoon", Worn("boardArt"), "a click on a board in the rack");
            for (int i = 0; i < 90; i++) yield return null;
            object Worn(string piece) => _app.Settings.Outfit[piece];
            void ClickAt(Vector3 world) => Press(gear, Drawing().WorldToViewportPoint(world));
            void Click(string mesh) => ClickAt(Wall(mesh).GetComponent<Renderer>().bounds.center);
            string Stood() => walls.GetComponentsInChildren<MeshFilter>().Single(m => m.name.StartsWith("stand Board_")).sharedMesh.name;
            StringAssert.Contains("NightMoon", Stood(), "it stands on the turntable");
            var card = gear.Q("board-card");
            Assert.AreEqual("NIGHT MOON 158", card.Q<Label>(className: "name").text, "with its card");
            bool small = gear.panel.visualTree.Query(className: "short").First() != null
                || gear.panel.visualTree.Query(className: "narrow").First() != null;
            Assert.AreEqual(!small, card.resolvedStyle.width > 200, "the card is drawn where the window has room for it");
            var table = walls.Find("board stand/stand table");
            float yaw = table.localEulerAngles.y;
            for (int i = 0; i < 60; i++) yield return null;
            Assert.AreNotEqual(yaw, table.localEulerAngles.y, "and turns by itself");
            var middle = Drawing().WorldToViewportPoint(table.TransformPoint(0, 0.9f, 0));
            Assert.That(middle.x, Is.EqualTo(0.52f).Within(0.06f), "between the panel and its card");
            Click("Board_RetroStripes");
            Assert.AreEqual("retroStripes", Worn("boardArt"));
            Click("Board_RetroStripes");
            Assert.AreEqual("plain", Worn("boardArt"), "a click on the one he has puts it back");
            Click("Boot_L");
            Assert.AreEqual("strapless", Worn("boots"));
            StringAssert.Contains("Plain", Stood());
            ClickAt(table.TransformPoint(0, 0.9f, 0));
            Assert.AreEqual(("plain", "strapless"), ((string)Worn("boardArt"), (string)Worn("boots")),
                "nor does a click on the one that turns");
            NavScreen.Press(gear.Q<Button>("tab-Rider"));
            for (int i = 0; i < 90; i++) yield return null;
            ClickAt(walls.TransformPoint(0.25f, 0.9f, 0.45f));
            Assert.AreEqual(("plain", "strapless"), ((string)Worn("boardArt"), (string)Worn("boots")), "a click on him changes nothing");

            yield return Leave();
            yield return null;
            Assert.AreEqual(Swatch(lens), Goggles(_app.Scene.PlayerView.Group), "and on the rider outside");
            Assert.AreEqual(fur, Furs(), "the yeti's materials went with him");
            Assert.AreEqual(AppState.Menu, _app.State);
            Assert.AreEqual(DisplayStyle.Flex, _app.Menu.el.style.display.value, "the menu is back");
            Assert.AreSame(_app.Menu.nav, MenuNav.top, "and has the keys");
            Assert.AreEqual(before, Borrowed(), "nothing leaks out of the room");
        }

        /// <summary>between the middles of the two mugs with their glass touching, and 2 cm (m)</summary>
        const float MugsTouch = 0.171f;

        /// <summary>what each scene has in the room that the others do not, and his hand on it</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheLocalIsAtEachOfHisScenes()
        {
            yield return Boot(true);
            string before = Borrowed();
            foreach (var (scene, holds) in new[] { ("cheers", "pint"), ("computer", null), ("game", "second pad"),
                ("wax", "tool"), ("bolts", "tool") })
            {
                RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth", "-gearScene", scene });
                yield return Enter(_app.Menu.el.Q<Button>("gear-link"));
                var room = GameObject.Find(RoomObject).transform;
                var bones = room.Find("local").GetComponentsInChildren<Transform>();
                for (int i = 0; i < 120; i++) yield return null;
                foreach (string always in new[] { "menu screen", "game screen", "flames", "pad" })
                    Assert.NotNull(room.Find(always), $"{scene}: the room is furnished the same whatever he is at ({always})");
                Assert.AreEqual(scene == "game" ? 2 : 1, room.Cast<Transform>().Count(t => t.name == "game player"), $"{scene}: players");
                if (scene == "game")
                {
                    Vector3 Grip(string side) => bones.Single(t => t.name == side + "Grip").position;
                    Assert.That((room.Find(holds).position - (Grip("Left") + Grip("Right")) / 2).magnitude, Is.LessThan(0.02f),
                        "the pad is between his hands");
                }
                else if (holds != null)
                {
                    var thing = room.GetComponentsInChildren<Transform>().Single(t => t.name == holds);
                    var grip = bones.Single(t => t.name == (holds == "pint" ? "LeftGrip" : "RightGrip")).position;
                    var held = holds == "pint" ? thing.position : thing.TransformPoint(0, GearRoomShell.ToolGrip, 0);
                    Assert.That((held - grip).magnitude, Is.LessThan(holds == "pint" ? 0.12f : 0.01f), $"{scene}: in his hand");
                }
                Assert.AreEqual(2, room.Cast<Transform>().Count(t => t.name == "local friend"), $"{scene}: his friends are there too");
                if (scene == "cheers") yield return Clinks(room);
                var board = room.Find("wall Board_MountainRepair").GetComponent<Renderer>().bounds.center;
                Press(Room, Drawing().WorldToViewportPoint(board));
                yield return Leave();
                yield return null;
                Assert.Zero(Locals(), $"{scene}: his materials went with him");
                Assert.AreEqual(before, Borrowed(), $"{scene}: nothing leaks out of the room");
            }
        }

        /// <summary>the two mugs meet glass to glass, and he drinks with his tipped to him and not away</summary>
        static IEnumerator Clinks(Transform room)
        {
            var things = room.GetComponentsInChildren<Transform>();
            Transform his = things.Single(t => t.name == "pint"), yetis = things.Single(t => t.name == "mug");
            float nearest = 9, end = Time.time + 90;
            while (nearest > MugsTouch && Time.time < end)
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(his.position, yetis.position));
                yield return null;
            }
            Assert.That(nearest, Is.LessThan(MugsTouch), "the mugs touch");
            while (Vector3.Angle(his.up, Vector3.up) < 35 && Time.time < end) yield return null;
            var toHim = things.Single(t => t.name == "local").position - his.position;
            toHim.y = 0;
            Assert.That(Vector3.Dot(his.up, toHim.normalized), Is.GreaterThan(0.4f), "tipped to him");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator FromAPausedRideAndBackToTheSameSpot()
        {
            yield return Boot(true);
            NavScreen.Press(_app.Menu.el.Q<Button>("ride"));
            for (int i = 0; i < 60; i++) yield return null;
            _app.Rides.OpenPause();
            yield return null;
            yield return null;
            var r = _app.Scene.Session.Rider;
            var at = (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Heading);
            string before = Borrowed();
            for (int visit = 0; visit < 2; visit++)
            {
                yield return Enter(_app.Pause.el.Q<Button>("gear"));
                for (int i = 0; i < 30; i++) yield return null;
                Assert.AreEqual(at, (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Heading), "the ride waits as it was");
                yield return Leave();
                yield return null;
                Assert.True(_app.Rides.Paused, "still paused");
                Assert.AreSame(_app.Pause.screen, MenuNav.top, "the pause menu has the keys");
                Assert.AreEqual(before, Borrowed(), "nothing leaks out of the room");
            }
            Assert.AreEqual(at, (r.X, r.Y, r.Z, r.Vx, r.Vy, r.Heading));
        }
    }
}
