using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>A game for the mountain view's camera: ground, busy and the spot set by the test; the camera where it was placed.</summary>
    sealed class FakeMountain : IMountainHost
    {
        public static readonly Box Bounds = new Box { MinX = -5000, MinY = -5000, MaxX = 5000, MaxY = 5000 };

        public Func<double, double, double> GroundAt = (x, y) => 1000;
        public bool IsBusy;
        public double[] SpotAt = { 100, 200, 0.5 };
        public CameraPose Camera = new CameraPose { X = 0, Y = -3000, Z = 4000, Yaw = 0, Pitch = -0.7 };
        public readonly List<CameraPose> Placed = new List<CameraPose>();
        public int SpotCalls;

        public double Ground(double x, double y) => GroundAt(x, y);
        public bool Busy => IsBusy;
        public double[] Spot(DropZone zone) { SpotCalls++; return SpotAt; }
        CameraPose IMountainHost.Camera => Camera;
        public void Place(CameraPose pose) { Placed.Add(pose); Camera = pose; }

        public static MapLift Lift(string name, double[] bottom, double[] top, LiftKind kind = LiftKind.chair,
            params double[][] bends) =>
            new MapLift
            {
                feature = new LiftFeature { Name = name }, kind = kind, bottom = bottom, top = top,
                line = bends.Prepend(bottom).Append(top).ToArray(),
            };

        public static DropZone Zone(string name, double x, double y, double z = 1000, DropKind kind = DropKind.peak) =>
            new DropZone { name = name, x = x, y = y, z = z, kind = kind };

        public MountainOrbit Orbit(params DropZone[] zones) =>
            new MountainOrbit(this, Bounds, 0, 0, new[] { Lift("A", new[] { 0.0, 0, 1000 }, new[] { 0.0, 1000, 1500 }) }, zones);
    }
}
