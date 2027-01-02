using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// FEAT-488: the options the dev console changes mid-game (GameOptions.Apply and Reset, as OptionConsole runs them)
    /// change the scene at once: -weather, -time, -valleyfog, -lens, -debug moguls, -lead on the player's body, the feature flags with -grind and -lineAssist over them, -cam fp
    /// on the ride camera and -cam eye on the menu; boot options are drawn from the first frame, an unrelated setting
    /// leaves them set, and picking the setting under -weather or -lens ends it. Each check adds to one list, so a run
    /// shows every case that failed. Play mode, with packs/synth (SBA_PACKS or packs/ beside the checkout).
    /// </summary>
    public sealed class LiveOptionsTests
    {
        static readonly int DebugMogulsId = Shader.PropertyToID("_DebugMoguls");
        readonly List<string> _failed = new List<string>();

        [SetUp] public void TestProfile() => App.TestProfile = true;

        [TearDown]
        public void PlayerProfile()
        {
            App.TestProfile = false;
            RunOptions.Current = null;
            Shader.SetGlobalFloat(DebugMogulsId, 0);
        }

        void Check(bool ok, string what)
        {
            if (!ok) _failed.Add(what);
        }

        static void Set(GameOptions o, params string[] words) => Assert.That(o.Apply(words, true), Is.Empty, string.Join(" ", words));

        [UnityTest, Timeout(600000)]
        public IEnumerator TheConsolesLiveOptionsChangeTheScene()
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "synth", "meta.json")))
                Assert.Ignore("no synth pack (set SBA_PACKS)");
            var o = RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth", "-cam", "fp", "-weather", "storm", "-lens", "blue" });
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            for (float t0 = Time.realtimeSinceStartup; app.Menu == null || !app.Menu.ready;)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            var scene = app.Scene;
            var cam = Camera.main;
            var lens = cam.GetComponent<GoggleLens>();
            var s = app.Settings;

            // the menu draws its shot's held weather over -weather (TS currentWeather); -weather is drawn once the hold ends
            var held = scene.HeldConditions?.Clouds;
            Check(held != null && scene.Sky.Cover == held, $"the menu draws its shot's weather {held} (got {scene.Sky.Cover})");
            scene.ReleaseConditions();

            // boot options, from the first frame; a change to another setting leaves them
            Check(scene.Sky.Cover == Cover.Storm, $"boot -weather storm is drawn (got {scene.Sky.Cover})");
            Check(lens.Setting == "blue", $"boot -lens blue is worn (got {lens.Setting})");
            s["fov"] = 70.0;
            scene.ApplySettings(s, "fov");
            Check(o.Weather == "storm" && o.Lens == "blue" && scene.Sky.Cover == Cover.Storm && lens.Setting == "blue",
                "Field of view leaves -weather and -lens");

            // the weather, valley fog and the time, set and reset live
            Set(o, "-weather", "few", "-valleyfog", "-time", "6");
            Check(scene.Sky.Cover == Cover.Few, $"-weather few (got {scene.Sky.Cover})");
            Check(scene.Sky.ValleyFog, "-valleyfog");
            Check(Math.Abs(scene.Sky.Clock.Hour(DateTime.UtcNow) - 6) < 1e-9, $"-time 6 (got {scene.Sky.Clock.Hour(DateTime.UtcNow)})");
            o.Reset("time");
            o.Reset("valleyfog");
            Check(scene.Sky.Clock.TimeParam == null, "reset time: the Time of day setting");
            Check(!scene.Sky.ValleyFog, "reset valleyfog");
            s["clouds"] = "overcast";
            scene.ApplySettings(s, "clouds");
            Check(o.Weather == null && scene.Sky.Cover == Cover.Overcast,
                $"a Weather pick ends -weather (option {o.Weather}, drawn {scene.Sky.Cover})");

            // the sun's glare in it, off and back
            Check(lens.Glare, "the goggles glare");
            Set(o, "-nogoggleglare");
            Check(!lens.Glare, "-nogoggleglare");
            o.Reset("nogoggleglare");
            Check(lens.Glare, "reset nogoggleglare");

            // first person's lens, off and back to the setting's
            float curve = lens.Curve;
            Set(o, "-fpLens", "curve=0");
            yield return null;
            yield return null;
            Check(curve > 0 && lens.Curve == 0, $"-fpLens curve=0 (curve {curve} to {lens.Curve})");
            o.Reset("fpLens");
            yield return null;
            yield return null;
            Check(lens.Curve == curve, $"reset fpLens (curve {lens.Curve})");

            // the lens: live, then a Goggle lens pick ends it
            Set(o, "-lens", "yellow");
            Check(lens.Setting == "yellow", $"-lens yellow (got {lens.Setting})");
            s["goggleLens"] = "green";
            scene.ApplySettings(s, "goggleLens");
            Check(o.Lens == null && lens.Setting == "green", $"a Goggle lens pick ends -lens (option {o.Lens}, worn {lens.Setting})");

            // the rider's goggles wear it, and Auto follows the weather and the hour with no setting touched
            Material Goggles() => scene.PlayerView.Group.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
                .First(m => m.name == "goggles kit");
            void Wears(string worn, string when)
            {
                int rgb = Lenses.Swatch(worn);
                var want = (Color)new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                Check(Goggles().GetColor("_BaseColor") == want, $"{when}: goggles in {worn} {want} (got {Goggles().GetColor("_BaseColor")})");
            }
            yield return null;
            yield return null;
            Wears("green", "a Goggle lens pick");
            Set(o, "-lens", "blue");
            yield return null;
            yield return null;
            Wears("blue", "-lens from the console");
            o.Reset("lens");
            s["goggleLens"] = "auto";
            scene.ApplySettings(s, "goggleLens");
            foreach (var (weather, hour, worn) in new[] { ("storm", "12", "yellow"), ("overcast", "12", "rose"), ("overcast", "0", "clear") })
            {
                Set(o, "-weather", weather, "-time", hour);
                yield return null;
                yield return null;
                Wears(worn, $"Auto in {weather} at {hour}:00");
            }
            o.Reset("weather");
            o.Reset("time");

            // the mogul tint
            Set(o, "-debug", "moguls");
            Check(Shader.GetGlobalFloat(DebugMogulsId) == 1, "-debug moguls tints the terrain");
            o.Reset("debug");
            Check(Shader.GetGlobalFloat(DebugMogulsId) == 0, "reset debug: no tint");

            // -farRock: taken live
            Set(o, "-farRock", "steepness");
            Check(TerrainRelief.RockFrom == FarRock.Steepness, "-farRock steepness switches the far mountains' rock");
            o.Reset("farRock");
            Check(TerrainRelief.RockFrom == FarRock.Both, "reset farRock: the layer, and steepness where it does not know");

            // -cam fp: the ride starts in first person; reset: Settings > Camera
            app.Menu.Pick(Mode.free);
            Submit(app.Menu.el.Q<Button>("ride"));
            for (float t = Time.time; Time.time - t < 1;) yield return null;
            Check(scene.Rig != null && scene.Rig.mode == CameraMode.fp, $"boot -cam fp rides in first person (got {scene.Rig?.mode})");
            o.Reset("cam");
            Check(scene.Rig.mode == CameraMode.chase, $"reset cam: Settings > Camera's chase (got {scene.Rig.mode})");
            Set(o, "-cam", "fp");
            Check(scene.Rig.mode == CameraMode.fp, $"-cam fp mid-ride (got {scene.Rig.mode})");
            o.Reset("cam");

            // -lead: the knobs on the player's body, clamped to the slider's end; reset: the defaults
            var view = scene.PlayerView;
            Set(o, "-lead", "upper=0.3,lag=0.5");
            Check(view.LeadUpper == 0.3f && view.LeadHips == LeadTune.Default.Hips && view.BoardLag == LeadTune.MaxLag,
                $"-lead upper=0.3,lag=0.5 (got {view.LeadUpper}, {view.LeadHips}, {view.BoardLag})");
            o.Reset("lead");
            Check(view.LeadUpper == LeadTune.Default.Upper && view.BoardLag == LeadTune.Default.Lag, "reset lead: the defaults");
            var r = scene.Session.Rider;
            double x = r.X, y = r.Y;

            // the feature flags, picked mid-ride, and the command line over the knobs it gives
            (s["grindSlow"], s["lineAssist"], s["treeSnow"]) = ("light", true, "often");
            app.SettingChanged("grindSlow");
            Check(r.GrindTune.Slow == 0.2 && r.LineAssist.Label == "on" && scene.TreeSnowRate == 3,
                $"the flags reach the ride (slow {r.GrindTune.Slow}, assist {r.LineAssist.Label}, tree snow {scene.TreeSnowRate})");
            Set(o, "-grind", "cue=0", "-lineAssist", "off");
            Check(r.GrindTune.Slow == 0.2 && r.GrindTune.Cue == 0 && r.LineAssist.IsOff,
                $"-grind cue=0 keeps the flag's slow, -lineAssist off wins (slow {r.GrindTune.Slow}, assist {r.LineAssist.Label})");
            o.Reset("grind");
            o.Reset("lineAssist");
            foreach (var id in new[] { "grindSlow", "lineAssist", "treeSnow" }) s.Remove(id);
            app.SettingChanged("grindSlow");
            Check(r.GrindTune.Slow == 0 && r.LineAssist.IsOff && scene.TreeSnowRate == 1, "back at the defaults");

            // -cam eye: the menu's eye camera held at the pose, moved when the pose changes, the menu back on reset
            app.BackToMenu();
            yield return null;
            Set(o, "-cam", "eye", "-x", Num(x), "-y", Num(y), "-h", "90", "-pitch", "-10");
            yield return null;
            Check(At(cam, x, y, 90, -10), $"-cam eye holds the eye at {x:F1}, {y:F1}, h 90, pitch -10 ({Pose(cam)})");
            Check(!app.Menu.shown, "the menu steps away for the eye camera");
            Set(o, "-x", Num(x + 50));
            yield return null;
            Check(At(cam, x + 50, y, 90, -10), $"-x moves the held eye ({Pose(cam)})");
            o.Reset("cam");
            yield return null;
            Check(app.Menu.shown, "reset cam: the menu is back");

            // a scene reload leaves the options behind: the old scene no longer listens
            Object.Destroy(scene.gameObject);
            Object.Destroy(app.gameObject);
            yield return null;
            Set(o, "-weather", "storm", "-debug", "moguls", "-cam", "eye");
            yield return null;

            Assert.That(_failed, Is.Empty, string.Join("; ", _failed));
        }

        static string Num(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        static bool At(Camera cam, double x, double y, double h, double pitch)
        {
            var (cx, cy, _) = WorldFrame.ToPack(cam.transform.position);
            var (ch, cp, _) = WorldFrame.HeadingPitchRoll(cam.transform.rotation);
            return Math.Abs(cx - x) < 0.01 && Math.Abs(cy - y) < 0.01
                && Math.Abs(Mathf.DeltaAngle((float)ch, (float)h)) < 0.01 && Math.Abs(cp - pitch) < 0.01;
        }

        static string Pose(Camera cam)
        {
            var (cx, cy, _) = WorldFrame.ToPack(cam.transform.position);
            var (ch, cp, _) = WorldFrame.HeadingPitchRoll(cam.transform.rotation);
            return $"camera at {cx:F2}, {cy:F2}, h {ch:F2}, pitch {cp:F2}";
        }

        static void Submit(Button b)
        {
            b.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
        }
    }
}
