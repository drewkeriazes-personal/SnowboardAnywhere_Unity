using System;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Props.EditorTools
{
    /// <summary>
    /// SLOW signs, trail signs, unload signs, patrol signs, lamps, the boundary rope and landmarks in the stills; no trial gates, as in TS.
    /// </summary>
    sealed class PropsStillStep : StillStep
    {
        /// <summary>how far round the eye the surface mask is loaded before the props are placed, in metres</summary>
        const double MaskReach = 1000;

        WorldProps _props;

        public override int Order => 500;

        public override void Setup(StillScene scene) => _props = new WorldProps(scene.Stream.Reader, scene.Standing,
            trailSigns: scene.Options.TrailSigns, lifts: scene.Lifts);

        public override void Settle(StillScene scene, EyePose pose)
        {
            LoadMask(scene.Stream.Reader.Mask, pose.x, pose.y);
            _props.trailSigns.StandAll(pose.x, pose.y);
            _props.unloadSigns.StandAll(pose.x, pose.y);
            _props.patrolSigns.StandAll(pose.x, pose.y);
            _props.lamps.SetSun(scene.Sky.TrueSunElevation);
            _props.Maintain(0, pose.x, pose.y, pose.x, pose.y);
        }

        /// <summary>the surface mask tiles round the eye, now (signs find the groomed edge once it is in)</summary>
        static void LoadMask(MaskSet mask, double x, double y)
        {
            if (mask == null) return;
            for (double v = y - MaskReach; v <= y + MaskReach; v += mask.Size)
                for (double u = x - MaskReach; u <= x + MaskReach; u += mask.Size)
                {
                    int tx = (int)Math.Floor((u - mask.Meta.MinX) / mask.Size), ty = (int)Math.Floor((v - mask.Meta.MinY) / mask.Size);
                    if (mask.Contains(u, v) && !mask.Has(u, v)) mask.LoadTile(tx, ty);
                }
        }
    }
}
