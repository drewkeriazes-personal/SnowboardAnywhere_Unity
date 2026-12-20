using SnowboardAnywhere.Game.World;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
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
        static readonly int HandLId = Shader.PropertyToID("_RiderHandL"), HandRId = Shader.PropertyToID("_RiderHandR");

        /// <summary>
        /// a hand holds the cloth still this far round its fist (m): a glove's half width, so the cloth it rests on stays
        /// put and its own cuff, about 10 cm from the fist, keeps rippling
        /// </summary>
        const float HAND_PIN = 0.045f;
        /// <summary>the fist's middle sits this far past the wrist along the hand (m)</summary>
        const float FIST_FROM_WRIST = 0.07f;

        /// <summary>the flutter's knobs for every view (-wind; RideScene sets it at boot)</summary>
        public static WindTune Flutter { get; set; } = WindTune.Default;

        /// <summary>xyz downwind (world) times the full flap (m), w the wave's phase (the view's clock times the rate)</summary>
        public Vector4 Wind { get; private set; }

        /// <summary>each hand's fist (world) and its pin radius, as the shader reads them, from the pose drawn this frame</summary>
        public Vector4 HandL { get; private set; }
        public Vector4 HandR { get; private set; }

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

        /// <summary>
        /// the hands as the pose left them, so cloth under a hand (on the back, a knee, the board in a grab) stays under it
        /// and never billows through the glove: after the pose, as the hands move every frame
        /// </summary>
        void PinCloth()
        {
            HandL = Fist(B.LeftForeArm, B.LeftHand);
            HandR = Fist(B.RightForeArm, B.RightHand);
            if (snowCovered) { Shader.SetGlobalVector(HandLId, HandL); Shader.SetGlobalVector(HandRId, HandR); }
            else foreach (var m in mats)
                if (m.HasProperty(HandLId)) { m.SetVector(HandLId, HandL); m.SetVector(HandRId, HandR); }
        }

        Vector4 Fist(B forearm, B hand)
        {
            Vector3 w = Rig[hand].position, along = (w - Rig[forearm].position).normalized;
            var p = w + along * FIST_FROM_WRIST;
            bool finite = float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z);
            return finite ? new Vector4(p.x, p.y, p.z, HAND_PIN) : Vector4.zero; // a NaN pins nothing
        }
    }
}
