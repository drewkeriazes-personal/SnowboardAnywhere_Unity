using System.Linq;
using System.Runtime.CompilerServices;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The soft shade under what stands on the snow, from the sky it hides (docs/dev/sky.md): the rider as he is drawn, and the
    /// picture of what is built round the camera, drawn again as he moves on and as things come and go
    /// </summary>
    public sealed partial class RideScene
    {
        /// <summary>how often what is built is looked over for a change (s)</summary>
        const float LookOver = 0.5f;

        SkyShadeGlobals _skyShade;
        SkyShadePart _skyShadeOn;
        readonly RiderShade _riderShade = new RiderShade();
        readonly BuiltShadeMap _builtShade = new BuiltShadeMap(Workers.Run);
        float _lookOver;
        int _askAgain;

        void BuildSkyShade()
        {
            _skyShade = new SkyShadeGlobals();
            ApplySkyShade();
        }

        /// <summary>-noskyshade and -skyShade, at the start and live</summary>
        void ApplySkyShade()
        {
            _skyShadeOn = SkyShadeParts.On(_options.NoSkyShade, out string unknown);
            if (unknown != null) Debug.LogWarning($"-noskyshade: no part is called {unknown} (rider, trees, rails, built)");
            SkyShadeGlobals.Strength(_options.SkyShade);
            SkyShadeGlobals.Trees((_skyShadeOn & SkyShadePart.Trees) != 0);
            _askAgain++;
            _lookOver = 0;
        }

        /// <summary>after the camera and the rider's body are placed for the frame</summary>
        void SkyShadeFrame(float dt)
        {
            using var mark = FrameMarks.Of("sky shade");
            bool rider = (_skyShadeOn & SkyShadePart.Rider) != 0 && _view.Group.gameObject.activeInHierarchy;
            if (rider) ShadeUnderRider();
            _skyShade.Rider(rider ? _riderShade : null);

            var built = _builtShade.Take();
            if (built != null) _skyShade.Built(built.Shapes > 0 ? built : null);
            var (x, y, _) = WorldFrame.ToPack(_cam.transform.position);
            _lookOver -= dt;
            if (_lookOver > 0 && !_builtShade.Moved(x, y)) return;
            _lookOver = LookOver;
            DrawBuilt(x, y);
        }

        void ShadeUnderRider()
        {
            var joints = RiderJointsOf.Read(_view.Rig);
            var (x, y, z) = WorldFrame.ToPack(_view.Group.position);
            var snow = Session.RiderGround;
            double under = snow.groundHeight(x, y, z);
            if (double.IsNaN(under)) under = z;
            var n = snow.groundNormal(x, y, null, z);
            var at = WorldFrame.ToUnity(x, y, under);
            _riderShade.Set(joints, new System.Numerics.Vector3(at.x, at.y, at.z),
                new System.Numerics.Vector3((float)n[0], (float)n[2], (float)n[1]));
        }

        void DrawBuilt(double x, double y)
        {
            var towers = _lifts?.All;
            long of = Session.Colliders.BuiltChanges;
            if (towers != null) foreach (var l in towers) of = of * 31 + RuntimeHelpers.GetHashCode(l.towers); // rebuilt on better ground
            of = of * 31 + _askAgain;
            if (!_builtShade.Wants(x, y, of)) return;
            bool built = (_skyShadeOn & SkyShadePart.Built) != 0, rails = (_skyShadeOn & SkyShadePart.Rails) != 0;
            var ground = Terrain.Moguls.Ground;
            var shapes = StandingShapes.Round(x, y, (px, py) => ground.groundHeight(px, py), built ? Session.Colliders : null,
                rails ? Session.Rider.Jibs : null, built ? towers?.SelectMany(l => l.standing) : null, out bool waiting);
            _builtShade.Draw(x, y, shapes, of);
            if (waiting) _askAgain++; // the snow under something is still loading: drawn again at the next look
        }
    }
}
