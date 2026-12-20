using SnowboardAnywhere.Game.World;
using UnityEngine;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The wind the clothes flutter in (RiderWind.hlsl): the flap of the rider's own speed and fit (<see cref="Flutter"/>)
    /// downwind, and the wave's phase on the view's clock.
    /// A view drawn in RiderSnow (the player's) sets the shader's global, as the snow cover does; any other view sets it on
    /// its own materials that take it (the ghost's GhostBody), never through a MaterialPropertyBlock, which would opt them
    /// out of the SRP Batcher. Materials without it (the baked people's and the menu ghosts' Lit) stay still.
    /// </summary>
    public sealed partial class RiderView
    {
        static readonly int WindId = Shader.PropertyToID("_RiderWind");

        /// <summary>the flutter's knobs for every view (-wind; RideScene sets it at boot)</summary>
        public static WindTune Flutter { get; set; } = WindTune.Default;

        /// <summary>xyz downwind (world) times the full flap (m), w the wave's phase (the view's clock times the rate)</summary>
        public Vector4 Wind { get; private set; }

        /// <summary>the wind moves this view's clothes: the player's, or a ghost's on materials that take it</summary>
        bool Windy => snowCovered || System.Array.Exists(mats, m => m.HasProperty(WindId));

        void Blow(SimRider r)
        {
            var v = WorldFrame.Dir(r.Vx, r.Vy, r.Vz);
            // a NaN in the sim never reaches the vertices
            if (!(float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z))) v = Vector3.zero;
            float speed = v.magnitude;
            // the fit is read every frame, so a look change mid-ride flaps from the next one
            var flap = speed > 0 ? -v * (float)(Flutter.Flap(speed, Rig.Look.Fit) / speed) : Vector3.zero;
            Wind = new Vector4(flap.x, flap.y, flap.z, breathT * (float)Flutter.Rate);
            if (snowCovered) Shader.SetGlobalVector(WindId, Wind);
            else foreach (var m in mats) if (m.HasProperty(WindId)) m.SetVector(WindId, Wind);
        }
    }
}
