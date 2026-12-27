using System;
using SnowboardAnywhere.Game.Sky;
using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// U-50: falling snow, ported from TS world/Snow.ts. A fixed set of flakes lives in a cube of at most <see cref="Box"/> metres that
    /// wraps around the camera; the fall, the wind and the flutter all happen in SnowParticles.shader from <see cref="Time"/>,
    /// so a frame only sets a few constants. Flakes are world space, so riding fast streams them past the camera.
    /// How many fall and how they look come from the weather (<see cref="Weather.FallingSnow"/>, <see cref="Flakes"/>).
    /// </summary>
    public sealed class FallingSnow : IDisposable
    {
        public const float Box = 60;
        /// <summary>TS Session: flakes by quality (high, medium, low)</summary>
        public const int High = 16000, Medium = 9000, Low = 4500;

        /// <summary>per flake: xyz the start in the box (0..1), w its variation</summary>
        public readonly GraphicsBuffer Seeds;
        /// <summary>flakes drawn now (0: none)</summary>
        public int Count { get; private set; }
        public float Time { get; private set; }
        /// <summary>the gusting wind the flakes drift on (Unity world x, z; m/s); the spray's clouds drift on 0.3 of it</summary>
        public Vector2 Wind { get; private set; } = CalmWind;
        /// <summary>how far the wind has carried the flakes (Unity world x, z; m), wrapped in their <see cref="Box"/></summary>
        public Vector2 Drifted { get; private set; }
        /// <summary>the wind before any flake has fallen: what the terrain's drifts lean on when it is not snowing</summary>
        public static readonly Vector2 CalmWind = new Vector2(2, -1);

        public FallingSnow(int seed = 0)
        {
            var rnd = seed == 0 ? new System.Random() : new System.Random(seed);
            var s = new Vector4[High];
            for (int i = 0; i < s.Length; i++) s[i] = new Vector4((float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble());
            Seeds = new GraphicsBuffer(GraphicsBuffer.Target.Structured, High, 16);
            Seeds.SetData(s);
        }

        /// <summary>how the flakes falling now look and move</summary>
        public Flakes Look { get; private set; } = Flakes.Of(Cover.Storm);

        /// <summary>TS applySettings: this weather's share of the quality's <paramref name="flakes"/>, and their look</summary>
        public void Set(Cover weather, int flakes = High)
        {
            Count = Math.Min(High, (int)Math.Round(flakes * Weather.FallingSnow(weather)));
            Look = Flakes.Of(weather);
        }

        /// <summary>
        /// the ride's wind clock: while flakes fall they drift on its gust, so they swirl as the trees sound; null (a replay
        /// dressing, a still) drifts them on <see cref="Time"/>
        /// </summary>
        public WindClock Clock { get; set; }

        /// <summary>
        /// per frame: the fall's clock and the gusty wind, mostly from the west (TS Snow.update). With no flakes the wind
        /// holds, so the snow already on the rocks and slopes does not swing round with every gust.
        /// </summary>
        public void Update(float dt)
        {
            if (Count == 0) return;
            Time += dt;
            var (east, north) = WindClock.Drift(Clock?.Time ?? Time);
            Wind = new Vector2((float)east, (float)north) * (float)Look.Drift;
            Drifted = new Vector2(Mathf.Repeat(Drifted.x + Wind.x * dt, Box), Mathf.Repeat(Drifted.y + Wind.y * dt, Box));
        }

        public void Dispose() => Seeds.Release();
    }
}
