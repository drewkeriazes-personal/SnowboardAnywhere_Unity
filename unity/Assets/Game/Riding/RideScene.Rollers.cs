using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The ride scene's test rollers (-pumpTest), and how a test shape joins the snow already built.</summary>
    public sealed partial class RideScene
    {
        /// <summary>-pumpTest's rollers, or null without them</summary>
        public RollerShape Rollers { get; private set; }

        void BuildTestRollers(PackReader pack)
        {
            if (_options.PumpTest == null) return;
            var test = PumpTestLine.Lay(pack.Features, pack.Meta.Bounds, Terrain.Moguls.Ground, _options.PumpTest, Session.Surround);
            if (test.Problem != null) { Debug.LogWarning("-pumpTest: " + test.Problem); return; }
            Rollers = test.Rollers;
            AddToSnow(Rollers, Rollers);
            ParkDropIn = test.DropIn();
            Debug.Log(test.Text());
        }

        /// <summary>one more shape in the snow over what is built: as it is ridden, and as the terrain draws it</summary>
        void AddToSnow(ITerrainEdit ridden, ITerrainEdit drawn)
        {
            Terrain.SetEdits(With(Terrain.Moguls.Ground.edits, ridden), With(Terrain.Tree.Edits, drawn));

            static TerrainEdits With(TerrainEdits built, ITerrainEdit shape)
            {
                var all = new TerrainEdits { Lanes = built?.Lanes };
                if (built != null)
                    foreach (var e in built.All) all.Add(e);
                all.Add(shape);
                return all;
            }
        }
    }
}
