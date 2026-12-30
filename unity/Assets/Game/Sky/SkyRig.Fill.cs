using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>The sky's fill as the ambient probe: the hemisphere's two colours, and its sides (SkyLight.Sides.cs)</summary>
    public sealed partial class SkyRig
    {
        /// <summary>off under -noskyside: the same fill on every side</summary>
        public bool SkySides
        {
            get => Light.Sides;
            set { if (Light.Sides == value) return; Light.Sides = value; ApplyClock(); }
        }

        /// <summary>-brightSide: how much of a deck's light comes from the sun's side; null: <see cref="SkyLight.BrightSide"/></summary>
        public double? BrightSide
        {
            set
            {
                double side = value ?? SkyLight.BrightSide;
                if (Light.DeckSide == side) return;
                Light.DeckSide = side;
                ApplyClock();
            }
        }

        /// <summary>the probe's terms, in <see cref="SphericalHarmonicsL2"/>'s order</summary>
        const int Up = 1, North = 2, East = 3, EastUp = 4, UpNorth = 5, NorthSquare = 6, EastNorth = 7, EastSquare = 8;

        /// <summary>what one of each term gives where its polynomial (y, z, x, xy, yz, 3zz - 1, xz, xx - yy) is 1</summary>
        static float[] unit;

        static float[] Units()
        {
            float half = Mathf.Sqrt(0.5f);
            Vector3 up = Vector3.up, north = Vector3.forward, east = Vector3.right;
            var at = new[] { up, up, north, east, (east + up) * half, (up + north) * half, north, (east + north) * half, east };
            var there = new[] { 1, 1, 1, 1, 0.5f, 0.5f, 2, 0.5f, 1 };
            var units = new float[9];
            var got = new Color[1];
            for (int i = 0; i < 9; i++)
            {
                var one = new SphericalHarmonicsL2();
                one[0, i] = 1;
                one.Evaluate(new[] { at[i] }, got);
                units[i] = got[0].r / there[i];
            }
            return units;
        }

        /// <summary>
        /// Custom mode draws the probe as given. Trilight has three colours and no compass, so a probe made again from them
        /// would lose the sides.
        /// </summary>
        void ApplyFill()
        {
            unit ??= Units();
            var sh = new SphericalHarmonicsL2();
            float three = (float)(1 / Math.PI), bright = (float)Light.HemiIntensity * three;
            Color sky = Lin(Light.HemiColor) * bright, ground = Lin(SkyLight.HemiGround) * bright;
            // TS HemisphereLight: irradiance mix(ground, sky, 0.5 + 0.5 n.y) = mean + half n.y
            sh.AddAmbientLight((sky + ground) * 0.5f);
            // along the ground toward the sun
            double x = SunDir.x, z = SunDir.z, flat = Math.Sqrt(x * x + z * z);
            float e = flat > 1e-6 ? (float)(x / flat) : 0, n = flat > 1e-6 ? (float)(z / flat) : 0;
            for (int c = 0; c < 3; c++)
            {
                float side = (float)Light.Side[c] * three, sideUp = (float)Light.SideUp[c] * three;
                float across = (float)Light.SideAcross[c] * three;
                void Add(int term, float amount) => sh[c, term] += amount / unit[term];
                Add(Up, (sky[c] - ground[c]) * 0.5f);
                Add(East, side * e);
                Add(North, side * n);
                Add(EastUp, sideUp * e);
                Add(UpNorth, sideUp * n);
                // t t - s s = (ee - nn)(xx - zz) + 4 e n x z, and xx - zz is half of (xx - yy) - (3zz - 1)
                Add(EastNorth, across * 4 * e * n);
                Add(EastSquare, across * (e * e - n * n) * 0.5f);
                Add(NorthSquare, -across * (e * e - n * n) * 0.5f);
            }
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = sh;
        }
    }
}
