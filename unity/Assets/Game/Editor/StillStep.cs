using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.EditorTools
{
    /// <summary>
    /// One feature's part of a <see cref="StillCapture"/> shot. StillCapture finds every subclass, makes a fresh one per
    /// spot and runs each hook in <see cref="Order"/>, so a feature's stills live in a file in its own editor folder.
    /// </summary>
    public abstract class StillStep
    {
        /// <summary>Where the step runs among the others, lowest first; ties go by type name.</summary>
        public abstract int Order { get; }

        /// <summary>Once per spot, after the camera, sky, terrain and buildings are built.</summary>
        public virtual void Setup(StillScene scene) { }

        /// <summary>Per view, once the eye is placed and before its pose is checked; may move the eye.</summary>
        public virtual void PlaceEye(StillScene scene, EyePose pose) { }

        /// <summary>Per view, once the terrain has settled round the eye.</summary>
        public virtual void Settle(StillScene scene, EyePose pose) { }

        /// <summary>Per view, after every step's <see cref="Settle"/>, just before the render.</summary>
        public virtual void BeforeRender(StillScene scene, EyePose pose) { }

        /// <summary>Per view, after the render, before the still is written.</summary>
        public virtual void AfterRender(StillScene scene, EyePose pose) { }
    }

    /// <summary>What a <see cref="StillStep"/> works on: one spot's scene, and the eye of the view being shot.</summary>
    public sealed class StillScene
    {
        public StillScene(PackStream stream, Camera camera, TerrainLod terrain, SkyRig sky)
        {
            Stream = stream;
            Camera = camera;
            Terrain = terrain;
            Sky = sky;
        }

        public PackStream Stream { get; }
        public Camera Camera { get; }
        public TerrainLod Terrain { get; }
        public SkyRig Sky { get; }
        /// <summary>the tool's own words (-out, -month, -notrees, ...)</summary>
        public CommandArgs Args => CommandArgs.Current;
        /// <summary>the game options (-nomoguls, -debug moguls, -roadsOnSnow, -snowdepth, ...)</summary>
        public GameOptions Options => RunOptions.Current;

        /// <summary>the view being shot as the spot names it: for a chase view the rider's x, y and heading, not the camera's</summary>
        public EyePose View { get; set; }

        /// <summary>the -quality and -newsnow pairing being shot (the game's look at that Detail and New snow), or null</summary>
        public StillConditions Conditions { get; set; }

        /// <summary>the posts and buildings standing in the still, as the ride's collider has them</summary>
        public ColliderFeed Standing { get; } = new ColliderFeed();
        /// <summary>the parks' rails and boxes, once the step that builds them has run</summary>
        public IReadOnlyList<JibShape> Jibs { get; set; }
        /// <summary>the parks as laid, once the same step has; null with none</summary>
        public PackParks Parks { get; set; }
        /// <summary>the lifts, once theirs has (none: null)</summary>
        public IReadOnlyList<LiftRuntime> Lifts { get; set; }
        /// <summary>the network they are in, for a step that seats riders on them</summary>
        public ILiftNetwork LiftNetwork { get; set; }
        /// <summary>their towers</summary>
        public Func<IEnumerable<double[]>> Towers { get; set; }
        /// <summary>the sky the view's rider hides from the snow, or null with none in it</summary>
        public RiderShade RiderShade { get; set; }

        /// <summary>The ground height under the eye for this view, in metres; a step that moves the eye sets it.</summary>
        public double Ground { get; set; }
    }
}
