using SnowboardAnywhere.Game.World;
using UnityEngine;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The wind the clothes flutter in (RiderWind.hlsl): the apparent wind of the rider's own speed and the view's clock.
    /// A view drawn in RiderSnow (the player's) sets the shader's global, as the snow cover does; any other view sets it on
    /// its own materials that take it (the ghost's GhostBody), never through a MaterialPropertyBlock, which would opt them
    /// out of the SRP Batcher. Materials without it (the baked people's and the menu ghosts' Lit) stay still.
    /// </summary>
    public sealed partial class RiderView
    {
        static readonly int WindId = Shader.PropertyToID("_RiderWind");

        /// <summary>xyz the apparent wind (world, m/s), w the clock the flutter runs on (s)</summary>
        public Vector4 Wind { get; private set; }

        void Blow(SimRider r)
        {
            var v = WorldFrame.Dir(r.Vx, r.Vy, r.Vz);
            // a NaN in the sim never reaches the vertices
            if (!(float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z))) v = Vector3.zero;
            Wind = new Vector4(-v.x, -v.y, -v.z, breathT);
            if (snowCovered) Shader.SetGlobalVector(WindId, Wind);
            else foreach (var m in mats) if (m.HasProperty(WindId)) m.SetVector(WindId, Wind);
        }
    }
}
