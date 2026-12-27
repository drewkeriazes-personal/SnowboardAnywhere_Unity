using System;
using System.Diagnostics;
using System.Threading;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Terrain.EditorTools
{
    /// <summary>
    /// The mountains' shade in the stills, baked for the view's sun before it is shot and logged with how long the first one
    /// took: the game's Shadows at a -quality, on without one, and none under -nomountainshade.
    /// </summary>
    sealed class MountainShadeStillStep : StillStep
    {
        const double LongestBakeSeconds = 60;
        static MountainShade _last;
        MountainShade _shade;

        public override int Order => 300;

        public override void Setup(StillScene scene)
        {
            _last?.Dispose(); // the spot before this one's
            _last = _shade = new MountainShade(scene.Stream.Reader)
            {
                On = scene.Conditions?.Look.MountainShade ?? !scene.Options.NoMountainShade,
            };
        }

        public override void BeforeRender(StillScene scene, EyePose pose)
        {
            double[] light = scene.Sky.Light.LightDirPack;
            double strength = Weather.MountainShade(scene.Sky.Light, scene.Sky.Drawn);
            var clock = Stopwatch.StartNew();
            bool baking = _shade.On && !_shade.Ready;
            for (_shade.Frame(light, strength, 1); !_shade.Settled(light); _shade.Frame(light, strength, 1))
            {
                if (clock.Elapsed.TotalSeconds > LongestBakeSeconds) throw new TimeoutException($"no mountain shade after {LongestBakeSeconds} s");
                Thread.Sleep(1);
            }
            UnityEngine.Debug.Log($"StillCapture: {pose.id} mountain shade {(_shade.On ? $"{strength:F2}" : "off")}"
                + (baking ? $", heights and map in {clock.ElapsedMilliseconds} ms" : ""));
        }
    }
}
