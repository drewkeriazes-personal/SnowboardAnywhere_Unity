using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding.Tests
{
    /// <summary>
    /// The day's snow on the terrain's shader: the new snow leaning to the wind's lee in the shader's frame (z south), and
    /// the skied-out and spring globals. The rest of the day's snow is tested in dotnet (EngineFree.Tests DaySnowTests).
    /// </summary>
    public sealed class DaySnowTests
    {
        [Test]
        public void NewSnowLeansToTheWindsLee()
        {
            TerrainLook.SetSnowCover(1.4, 3, 4); // a wind toward the north-east
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_TerrainSnowCover"), "clamped to 1");
            Lee(0.6f, -0.8f, "east stays x, north is -z in the shader's frame");
            TerrainLook.SetSnowCover(0.25, 0, 0);
            Assert.AreEqual(0.25f, Shader.GetGlobalFloat("_TerrainSnowCover"));
            Lee(0.6f, -0.8f, "a still wind keeps the last lee");
            TerrainLook.SetSkied(0.5, DaySnow.Spring(SnowDay.spring));
            Assert.AreEqual(0.5f, Shader.GetGlobalFloat("_TerrainSkied"));
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_TerrainSpring"), "spring snow on a spring day");
            TerrainLook.SetSkied(0.5, DaySnow.Spring(SnowDay.mid));
            Assert.AreEqual(0f, Shader.GetGlobalFloat("_TerrainSpring"), "none on any other day");
            TerrainLook.SetSnowCover(0, 1, 0);
            TerrainLook.SetSkied(0);
        }

        static void Lee(float x, float z, string what)
        {
            Vector4 lee = Shader.GetGlobalVector("_TerrainSnowLee");
            Assert.AreEqual(x, lee.x, 1e-6f, $"{what}: {lee}");
            Assert.AreEqual(z, lee.y, 1e-6f, $"{what}: {lee}");
        }
    }
}
