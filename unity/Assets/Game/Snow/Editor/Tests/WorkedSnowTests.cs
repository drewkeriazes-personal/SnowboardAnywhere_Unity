using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Snow.EditorTests
{
    /// <summary>
    /// The snow a track worked over, as the terrain reads it to drop the groomer's lines (SnowDeform.hlsl,
    /// SnowDeformWorked): whole under even a 1 cm knife cut whichever way it runs, in High's window and Medium's, and none
    /// beside it. On the GPU.
    /// </summary>
    public sealed class WorkedSnowTests
    {
        [Test]
        public void AKnifeCutWipesTheLinesUnderTheBoardAndNoFurther([Values(0, 30, 45, 90)] int heading,
            [Values(512, 256)] int res)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
            double size = res == 512 ? 64 : 48, a = heading * Math.PI / 180, fx = Math.Sin(a), fy = Math.Cos(a);
            var o = WorldFrame.Origin;
            var stamp = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Game/Snow/Stamp.shader"));
            var lane = new TrackLane("test lane", stamp, stamp, (x, z) => 0, null);
            var deform = new SnowDeform(res, size) { originX = o.x - size / 2, originY = o.y - size / 2 };
            Texture2D read = null;
            try
            {
                for (int k = -10; k <= 10; k++)
                    lane.Add(new TrackSection
                    {
                        X = o.x + fx * k * 0.5, Y = o.y + fy * k * 0.5, AcrossX = (float)fy, AcrossY = (float)-fx,
                        HalfWidth = TrackProfile.MinHalf, Depth = 0.05f, Tilt = 1, Fill = 1, NormalZ = 1,
                    });
                deform.sources.Add(lane);
                deform.Capture();
                read = Read(deform.Texture);
                for (double along = -3; along <= 3; along += 0.07)
                {
                    double Worked(double off) =>
                        Sample(read, 0.5 + (fx * along + fy * off) / size, 0.5 + (fy * along - fx * off) / size);
                    foreach (double off in new[] { -0.05, 0, 0.05 })
                        Assert.That(Worked(off), Is.GreaterThan(0.85), $"{off} m off the cut, {along:F2} m along");
                    foreach (double off in new[] { -0.6, 0.6 })
                        Assert.That(Worked(off), Is.Zero, $"{off} m off the cut, {along:F2} m along");
                }
            }
            finally
            {
                lane.Dispose();
                deform.Dispose();
                Object.DestroyImmediate(stamp);
                if (read != null) Object.DestroyImmediate(read);
            }
        }

        /// <summary>
        /// alpha between texel centres, as the GPU's bilinear sampler takes it (Texture2D.GetPixelBilinear counts from the
        /// texels' corners, half a texel off)
        /// </summary>
        static double Sample(Texture2D t, double u, double v)
        {
            double x = u * t.width - 0.5, y = v * t.height - 0.5;
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            double Row(int j) => t.GetPixel(x0, j).a * (x0 + 1 - x) + t.GetPixel(x0 + 1, j).a * (x - x0);
            return Row(y0) * (y0 + 1 - y) + Row(y0 + 1) * (y - y0);
        }

        static Texture2D Read(RenderTexture rt)
        {
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp };
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = was;
            return t;
        }
    }
}
