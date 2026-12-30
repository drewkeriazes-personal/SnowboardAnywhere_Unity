using System;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.EditorTools
{
    /// <summary>
    /// The soft shade under what stands on the snow, in the stills as the ride has it, once every other step has built its things:
    /// the view's rider, the trees, and the picture of what is built round the eye. `-noskyshade` leaves it out, or parts of it;
    /// `-skyShade` sets how strong it is.
    /// </summary>
    sealed class SkyShadeStillStep : StillStep
    {
        static SkyShadeGlobals _last;
        SkyShadePart _on;

        public override int Order => 900;

        public override void Setup(StillScene scene)
        {
            _last?.Dispose(); // the spot before this one's
            _last = new SkyShadeGlobals();
            _on = SkyShadeParts.On(scene.Options.NoSkyShade, out string unknown);
            if (unknown != null) throw new ArgumentException($"-noskyshade: no part is called {unknown}");
            SkyShadeGlobals.Strength(scene.Options.SkyShade);
            SkyShadeGlobals.Trees((_on & SkyShadePart.Trees) != 0);
        }

        public override void BeforeRender(StillScene scene, EyePose pose)
        {
            _last.Rider((_on & SkyShadePart.Rider) != 0 ? scene.RiderShade : null);
            bool built = (_on & SkyShadePart.Built) != 0, rails = (_on & SkyShadePart.Rails) != 0;
            var (x, y, _) = WorldFrame.ToPack(scene.Camera.transform.position);
            var shapes = StandingShapes.Round(x, y, scene.Terrain.GroundNow, built ? scene.Standing : null, rails ? scene.Jibs : null,
                built ? scene.Towers?.Invoke() : null, out _);
            var map = new BuiltShadeMap(draw => draw());
            map.Draw(x, y, shapes, 0);
            _last.Built(map.Take());
            Debug.Log($"StillCapture: {pose.id} sky shade {_on}: {shapes.Count} built things round the eye, rider "
                + (scene.RiderShade != null ? "in" : "none"));
        }
    }
}
