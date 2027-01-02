using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Snow.EditorTests
{
    /// <summary>
    /// A track as the camera sees it (Tracks.shader, SnowCut.hlsl): its floor lies under snow that is drawn with no hole in it.
    /// Red ground stands for that snow and green for the board, so what is in front at a point is its colour. Over ice, a cut
    /// takes the ice's. On the GPU.
    /// </summary>
    public sealed class TrackDrawnTests
    {
        const int Px = 64;
        const float Groove = 0.05f, BoardHalf = 0.13f;
        static readonly int IceGround = Shader.PropertyToID("_SnowIceGround"), IceDay = Shader.PropertyToID("_SnowIceDay"),
            BakedSky = Shader.PropertyToID("_TerrainAoRect");

        readonly List<Object> _made = new List<Object>();
        TrackLane _lane;
        Camera _camera;
        RenderTexture _target;
        Light[] _others;
        AmbientMode _mode;
        SphericalHarmonicsL2 _probe;
        Vector4 _iceGround, _iceDay, _bakedSky;

        T Made<T>(T o) where T : Object { _made.Add(o); return o; }

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (batchmode -nographics?)");
            (_iceGround, _iceDay) = (Shader.GetGlobalVector(IceGround), Shader.GetGlobalVector(IceDay));
            _bakedSky = Shader.GetGlobalVector(BakedSky);
            Shader.SetGlobalVector(BakedSky, Vector4.zero); // a ride before this one leaves its resort's
            (_mode, _probe) = (RenderSettings.ambientMode, RenderSettings.ambientProbe);
            _others = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(l => l.enabled).ToArray();
            foreach (var light in _others) light.enabled = false;
            var sky = new SphericalHarmonicsL2();
            sky.AddAmbientLight(new Color(0.5f, 0.5f, 0.5f));
            (RenderSettings.ambientMode, RenderSettings.ambientProbe) = (AmbientMode.Custom, sky);
            Ice(0);
            // the cut's place and colour alone, whatever maps another test left behind
            TerrainTerms.Set(TerrainTerm.SnowDetail | TerrainTerm.SkyVisibility | TerrainTerm.SkyShade | TerrainTerm.MountainShade
                | TerrainTerm.TrenchShadow | TerrainTerm.CoverLevels);
            _camera = Made(new GameObject("eye", typeof(Camera))).GetComponent<Camera>();
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _camera.nearClipPlane = 0.1f;
            _camera.fieldOfView = 6;
            _target = Made(new RenderTexture(Px, Px, 24, RenderTextureFormat.ARGBFloat));
            _camera.targetTexture = _target;
        }

        [TearDown]
        public void TearDown()
        {
            if (_others == null) return;
            _lane?.Dispose();
            _lane = null;
            SnowTracks.SetBoard(new Rider(null, null) { IsOnFoot = true }); // none
            TerrainTerms.Set(TerrainTerm.None);
            Shader.SetGlobalVector(IceGround, _iceGround);
            Shader.SetGlobalVector(IceDay, _iceDay);
            Shader.SetGlobalVector(BakedSky, _bakedSky);
            (RenderSettings.ambientMode, RenderSettings.ambientProbe) = (_mode, _probe);
            if (_camera != null) _camera.targetTexture = null;
            foreach (var o in _made) if (o != null) Object.DestroyImmediate(o);
            _made.Clear();
            foreach (var light in _others) if (light != null) light.enabled = true;
            _others = null;
        }

        /// <summary>the same share of ice everywhere: the night's refreeze, with no day to thaw it</summary>
        static void Ice(float share)
        {
            Shader.SetGlobalVector(IceGround, new Vector4(0, 0, share, 0));
            Shader.SetGlobalVector(IceDay, Vector4.zero);
        }

        /// <summary>
        /// a flat board's track north through the origin, over snow of this height, and the snow itself in red, `drawn` m higher
        /// </summary>
        void Track(float depth, Func<float, float> snow = null, float half = BoardHalf, float tilt = 0, bool pipe = false, float drawn = 0)
        {
            snow ??= _ => 0;
            var o = WorldFrame.Origin;
            _lane?.Dispose();
            var tracks = Made(new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Game/Snow/Tracks.shader")));
            _lane = new TrackLane("test lane", tracks, tracks, (x, z) => snow(z), null);
            for (int k = -6; k <= 6; k++)
                _lane.Add(new TrackSection
                {
                    X = o.x, Y = o.y + k * 0.5, Z = o.z + snow(k * 0.5f), AcrossX = 1, HalfWidth = half, Depth = depth, Tilt = tilt,
                    Fill = 1, NormalZ = 1, InPipe = pipe,
                });
            _lane.Flush();
            var at = Enumerable.Range(-12, 25).Select(k => k * 0.25f).ToArray();
            Sheet(Color.red, at.Select(z => (snow(z) + drawn, z)).ToArray(), 3);
        }

        /// <summary>a strip north through these heights, `half` m to either side</summary>
        void Sheet(Color color, (float Y, float Z)[] along, float half)
        {
            var mesh = Made(new Mesh
            {
                vertices = along.SelectMany(p => new[] { new Vector3(-half, p.Y, p.Z), new Vector3(half, p.Y, p.Z) }).ToArray(),
                triangles = Enumerable.Range(0, along.Length - 1)
                    .SelectMany(i => new[] { 0, 2, 1, 1, 2, 3 }.Select(v => v + 2 * i)).ToArray(),
            });
            var m = Made(new Material(Shader.Find("Universal Render Pipeline/Unlit")));
            m.SetColor("_BaseColor", color);
            var go = Made(new GameObject("sheet", typeof(MeshFilter), typeof(MeshRenderer)));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        /// <summary>the colour at a point, seen from 4.5 m off, `degrees` over the ground, looking `way`</summary>
        Color See(Vector3 at, float degrees, Vector3 way)
        {
            float a = degrees * Mathf.Deg2Rad;
            _camera.transform.position = at + (Vector3.up * Mathf.Sin(a) - way * Mathf.Cos(a)) * 4.5f;
            _camera.transform.LookAt(at);
            _camera.Render();
            var was = RenderTexture.active;
            RenderTexture.active = _target;
            var tex = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            tex.ReadPixels(new Rect(Px / 2, Px / 2, 1, 1), 0, 0);
            RenderTexture.active = was;
            var c = tex.GetPixel(0, 0);
            Object.DestroyImmediate(tex);
            return c;
        }

        static void AssertTrack(Color c) => Assert.That(c.b, Is.GreaterThan(0.1f), $"the track, not the snow over it: {c}");
        static void AssertSnow(Color c) =>
            Assert.That((c.r > 0.9f, c.g < 0.01f, c.b < 0.01f), Is.EqualTo((true, true, true)), $"the snow: {c}");

        [Test]
        public void TheFloorShowsFromBehindAtTheChaseCamerasAngles([Values(18, 24, 29, 35, 50)] float degrees)
        {
            Track(Groove);
            AssertSnow(See(new Vector3(1, 0, 0.1f), degrees, Vector3.forward));
            AssertTrack(See(new Vector3(0, 0, 0.1f), degrees, Vector3.forward));
        }

        [Test]
        public void SnowThatBulgesOverTheStraightRibbonDoesNotCoverIt([Values(24, 35)] float degrees)
        {
            float Snow(float z) => 0.03f * Mathf.Max(0, 1 - Mathf.Abs(z - 0.25f) / 0.25f);
            Track(Groove, Snow);
            AssertTrack(See(new Vector3(0, Snow(0.23f), 0.23f), degrees, Vector3.forward));
        }

        [Test]
        public void SnowDrawnALittleHighDoesNotCoverIt([Values(18, 29)] float degrees)
        {
            Track(Groove, drawn: 0.018f);
            AssertTrack(See(new Vector3(0, 0, 0.1f), degrees, Vector3.forward));
        }

        [Test]
        public void TheBoardIsNotDrawnOver([Values(24, 29, 45, 60, 85)] float degrees)
        {
            Track(Groove);
            Sheet(Color.green, new[] { (0.004f, 0f), (0.004f, 1.55f) }, BoardHalf); // a deck lying on the snow, looked down on by first person
            var o = WorldFrame.Origin;
            SnowTracks.SetBoard(new Rider(null, null) { X = o.x, Y = o.y + 0.775, Z = o.z });
            var deck = See(new Vector3(0, 0.004f, 0.2f), degrees, Vector3.forward);
            Assert.That((deck.g > 0.9f, deck.b < 0.01f), Is.EqualTo((true, true)), $"the deck: {deck}");
            AssertTrack(See(new Vector3(0, 0, -0.1f), degrees, Vector3.forward));
        }

        /// <summary>a wide board's nose, 2 cm out past the waist the track is kept clear of in the chase cameras</summary>
        [Test]
        public void NorIsAWideNoseLookedDownOn([Values(60, 85)] float degrees)
        {
            const float nose = 0.1525f;
            Track(Groove, half: nose);
            Sheet(Color.green, new[] { (0.004f, 0f), (0.004f, 1.55f) }, nose);
            var o = WorldFrame.Origin;
            SnowTracks.SetBoard(new Rider(null, null) { X = o.x, Y = o.y + 0.775, Z = o.z });
            var edge = See(new Vector3(0.145f, 0.004f, 0.5f), degrees, Vector3.forward);
            Assert.That((edge.g > 0.9f, edge.b < 0.01f), Is.EqualTo((true, true)), $"the nose's edge: {edge}");
        }

        [Test]
        public void ATailOverTheSnowIsNotDrawnOverFromInFront([Values(24, 35)] float degrees)
        {
            const float Up = 0.02f; // under what the floor is pulled past the snow
            Track(Groove);
            Sheet(Color.green, new[] { (Up, 0f), (Up, 1.55f) }, BoardHalf);
            var o = WorldFrame.Origin;
            SnowTracks.SetBoard(new Rider(null, null) { X = o.x, Y = o.y + 0.775, Z = o.z });
            var tail = See(new Vector3(0, Up, 0.02f), degrees, Vector3.back); // the line runs on to the snow behind the tail
            Assert.That((tail.g > 0.9f, tail.b < 0.01f), Is.EqualTo((true, true)), $"the tail's end: {tail}");
        }

        [Test]
        public void ABoardSwungAcrossItsHeadingLeavesNoPlainSnowInTheTrack([Values(24, 29)] float degrees)
        {
            Track(Groove, half: 0.7f); // a brake's wide track
            var o = WorldFrame.Origin;
            SnowTracks.SetBoard(new Rider(null, null) { X = o.x, Y = o.y, Z = o.z, BoardYaw = Math.PI / 2 });
            AssertTrack(See(new Vector3(0, 0, -0.4f), degrees, Vector3.forward)); // along his heading, off the board
            AssertSnow(See(new Vector3(0.4f, 0, 0), degrees, Vector3.forward)); // behind the board, which would cover it
        }

        [Test]
        public void ABoardUpOnItsEdgeLeavesNoPlainSnowUnderIt([Values(24, 29)] float degrees)
        {
            Track(Groove);
            var deck = Made(new GameObject("deck")).transform;
            // on its right edge: seen from behind, the left half of where it would lie flat is open track
            deck.SetPositionAndRotation(new Vector3(0.03f, 0.1f, 0), Quaternion.Euler(0, 0, -60));
            SnowTracks.SetBoard(new Rider(null, null), (deck, null, 0.78f, 0));
            AssertTrack(See(new Vector3(-0.08f, 0, -0.3f), degrees, Vector3.forward));
        }

        [Test]
        public void ABoardUnderTheSnowDoesNotBreakTheTrack([Values(24, 29)] float degrees)
        {
            Track(0.07f);
            var deck = Made(new GameObject("deck")).transform;
            deck.position = new Vector3(0, -0.06f, 0);
            SnowTracks.SetBoard(new Rider(null, null), (deck, null, 0.78f, 0));
            AssertTrack(See(new Vector3(0, 0, -0.3f), degrees, Vector3.forward));
        }

        [Test]
        public void SkisOnTheirEdgesLeaveNoPlainSnowBetweenThem([Values(24, 29)] float degrees)
        {
            Track(Groove, half: 0.3f); // both skis' tracks in one
            Transform Ski(float x)
            {
                var ski = Made(new GameObject("ski")).transform;
                ski.SetPositionAndRotation(new Vector3(x, 0.02f, 0), Quaternion.Euler(0, 0, -50));
                return ski;
            }
            SnowTracks.SetBoard(new Rider(null, null) { Discipline = Discipline.Ski }, (Ski(-0.12f), Ski(0.12f), 0.78f, 0));
            AssertTrack(See(new Vector3(0, 0, -0.3f), degrees, Vector3.forward));
        }

        [TestCase(false, 0, true)]
        [TestCase(true, 0, false, TestName = "OnFootNoBoardIsKeptClear")]
        [TestCase(false, 1, false, TestName = "InACrashNoBoardIsKeptClear")]
        public void OnlyABoardUnderARiderIsKeptClear(bool onFoot, double crashed, bool kept)
        {
            SnowTracks.SetBoard(new Rider(null, null) { IsOnFoot = onFoot, Crashed = crashed });
            Assert.That(Shader.GetGlobalVector("_TrackBoardHalf").x > 0, Is.EqualTo(kept));
        }

        [Test]
        public void FromTheSideTheNearSnowStillHidesADeepFloor()
        {
            Track(0.2f);
            AssertSnow(See(new Vector3(0.75f, 0, 0.1f), 15, Vector3.left));
        }

        [Test]
        public void OverIceTheFloorIsIceAndAnEdgeLeavesAPaleLine()
        {
            Color Floor(float share, float half, float tilt, bool pipe = false)
            {
                Track(Groove, null, half, tilt, pipe);
                Ice(share);
                return See(new Vector3(0, -Groove, 0.1f), 85, Vector3.forward);
            }
            Color snow = Floor(0, BoardHalf, 0), ice = Floor(1, BoardHalf, 0), edge = Floor(1, 0.02f, 1);
            AssertTrack(snow);
            Assert.That(ice.r / ice.b, Is.LessThan(0.92f * snow.r / snow.b), $"bluer than snow: {ice}, {snow}");
            Assert.That(ice.r, Is.LessThan(0.9f * snow.r), "and darker");
            Assert.That(edge.r, Is.GreaterThan(1.05f * ice.r), $"an edge's line is whiter: {edge}, {ice}");
            Color pipeSnow = Floor(0, BoardHalf, 0, true), pipeIce = Floor(1, BoardHalf, 0, true);
            Assert.That(pipeIce.r, Is.EqualTo(pipeSnow.r).Within(1e-4), "a pipe draws no ice");
        }
    }
}
