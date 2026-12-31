using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// U-55: a pack's props, as TS session/World.ts builds them and states/RideFrame.ts maintains them: the landmarks,
    /// the SLOW signs, the trail signs, the lifts' unload signs and the lamps on lit runs (all three Unity's own), the
    /// boundary rope (on the sim's Boundary.fromFeatures, the rope the out of bounds dice read) and the time trial gates (on
    /// Courses.buildCourses).
    /// Posts go into `feed` (null: drawn, not solid).
    /// </summary>
    public sealed class WorldProps
    {
        public readonly GameObject root = new GameObject("props");
        public readonly Landmarks landmarks;
        public readonly SlowSigns slowSigns;
        public readonly TrailSigns trailSigns;
        public readonly UnloadSigns unloadSigns;
        public readonly PatrolSigns patrolSigns;
        public readonly BoundaryRope rope;
        public readonly TrialGates gates;
        public readonly ParkLamps lamps;

        /// <param name="lifts">the drawn lifts, whose tops get unload signs; null: none</param>
        /// <param name="liftShown">is lift i drawn yet? Null: all are</param>
        public WorldProps(PackReader pack, ColliderFeed feed, IPropGround ground = null, string trailSigns = null,
            IReadOnlyList<LiftRuntime> lifts = null, Func<int, bool> liftShown = null)
        {
            ground = ground ?? new PackGround(pack);
            var contract = ShippedContract.Value; // read here: the signs want it on a worker
            landmarks = new Landmarks(pack.Meta, ground, feed);
            slowSigns = new SlowSigns(pack.Features, pack.Meta.Slug, ground, feed);
            var boundary = Boundary.fromFeatures(pack.Features, pack.Meta.Bounds);
            if (boundary != null) rope = new BoundaryRope(boundary, ground);
            lamps = new ParkLamps(pack.Features.Lights, ground, feed);
            gates = new TrialGates(Courses.buildCourses(pack.Features, contract.Course), ground);
            this.trailSigns = new TrailSigns(pack.Features, pack.Meta.Slug, ground, feed,
                TrailSignPlace.KeepOut(pack.Meta, gates.clusters),
                TrailSignSwitch.Parse(trailSigns, Debug.LogWarning), pack.Meta.Grading,
                sites => SignTrees.Near(pack, contract, sites), bowls: () => BowlWays.Of(pack));
            unloadSigns = new UnloadSigns(lifts ?? Array.Empty<LiftRuntime>(), liftShown, ground, feed, pack.Meta.Grading);
            var asked = TrailSignSwitch.Parse(trailSigns, _ => { });
            var parks = ParkRuns.Of(pack.Features);
            var circles = TrailSignPlace.KeepOut(pack.Meta, gates.clusters).ToList();
            var font = SignLook.Font; // read here, too
            patrolSigns = new PatrolSigns(() => PatrolPlan.Of(pack, contract, circles, asked.Off, asked.Rule, site =>
                new TrailSignKit(site.Panels, site.Stations[0].Comes, font, asked.Size, pack.Meta.Grading, parks).Wide)?.Signs,
                ground, font, this.trailSigns.RoomAt);
            foreach (var go in new[]
            {
                landmarks.root, slowSigns.root, this.trailSigns.root, unloadSigns.Root, patrolSigns.Root, rope?.root, gates.root,
                lamps.root,
            })
                if (go != null) go.transform.SetParent(root.transform, false);
        }

        /// <summary>
        /// each frame (RideFrame's order): the rope round the streaming focus (fx, fy), the landmarks and signs re-seated,
        /// sign posts near the rider (rx, ry), the gates near the rider while trials are on; the landmark just passed through
        /// (none while <paramref name="riding"/> is false: (rx, ry) is then the menu's camera, not a rider)
        /// </summary>
        public Landmark Maintain(double dt, double fx, double fy, double rx, double ry, bool riding = true)
        {
            rope?.Update(dt, fx, fy);
            var passed = landmarks.Maintain(rx, ry, riding);
            slowSigns.Maintain(fx, fy, rx, ry);
            trailSigns.Maintain(fx, fy, rx, ry);
            unloadSigns.Maintain(fx, fy, rx, ry);
            patrolSigns.Maintain(fx, fy);
            lamps.Maintain(fx, fy, rx, ry);
            gates.UpdateGates(rx, ry);
            return passed;
        }
    }
}
