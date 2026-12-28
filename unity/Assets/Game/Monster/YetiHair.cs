using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// How the yeti's hair trails him: a weight on a soft spring behind each part of him, dragged by the air, whose lag the
    /// shader bends every lock and shell by (more toward the tip). Running on, his coat streams back; as an arm swings or he
    /// stops, it swings on. The lag is only ever read as an angle, so it is bounded whatever the frame rate does.
    /// </summary>
    sealed class YetiHair
    {
        /// <summary>the bones the parts hang on, in the order of tools/yeti_model/yeti_rig.py REGION (the vertices' UV2 y)</summary>
        static readonly string[] Parts = { "Chest", "Head", "LFore", "RFore", "LShin", "RShin" };
        /// <summary>1/s^2 and 1/s: about two swings a second, a third of critical damping</summary>
        const float Stiffness = 170, Drag = 9;
        /// <summary>s of the longest step the spring takes, and the most of them in a frame</summary>
        const float Step = 1 / 120f;
        const int MostSteps = 12;
        /// <summary>a part that moves this far in a frame (m) was placed, not run there</summary>
        const float Jump = 3;
        /// <summary>the furthest a lock's tip is swung, as a share of its length</summary>
        const float Most = 0.75f;

        static readonly int LagId = Shader.PropertyToID("_YetiLag"), SnowId = Shader.PropertyToID("_YetiSnow"),
            TimeId = Shader.PropertyToID("_YetiTime"), SpeckId = Shader.PropertyToID("_YetiSpeck");

        readonly Transform[] parts;
        readonly Vector3[] at, weight, speed;
        readonly Vector4[] lag;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        bool still = true;
        float time;

        public YetiHair(YetiBody yeti)
        {
            parts = Array.ConvertAll(Parts, p => yeti[p]);
            at = new Vector3[parts.Length];
            weight = new Vector3[parts.Length];
            speed = new Vector3[parts.Length];
            lag = new Vector4[parts.Length];
        }

        /// <summary>the hair hangs still from the next frame's pose on: he was hidden, so there is nothing to trail</summary>
        public void Rest() => still = true;

        /// <summary>the lag of a part (world, a share of a lock's length)</summary>
        public Vector3 Lag(int part) => lag[part];

        /// <summary>after the pose: the weights on toward their parts by `dt` seconds</summary>
        public void Follow(float dt)
        {
            time += dt;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / Step), 0, MostSteps);
            for (int i = 0; i < parts.Length; i++)
            {
                var to = parts[i].position;
                if (still || (to - at[i]).sqrMagnitude > Jump * Jump)
                {
                    at[i] = weight[i] = to;
                    speed[i] = Vector3.zero;
                }
                for (int k = 1; k <= steps; k++)
                {
                    speed[i] += (Stiffness * (Vector3.Lerp(at[i], to, k / (float)steps) - weight[i]) - Drag * speed[i]) * Step;
                    weight[i] += speed[i] * Step;
                }
                at[i] = to;
                lag[i] = Vector3.ClampMagnitude(weight[i] - to, Most);
            }
            still = false;
        }

        /// <summary>no lock hangs or swings on the meshes drawn now, until <see cref="Dress"/>: he is drawn too small for his hair</summary>
        public static void Speck(YetiBody yeti)
        {
            var speck = new MaterialPropertyBlock();
            speck.SetFloat(SpeckId, 1);
            yeti.Set(speck);
        }

        /// <summary>the shader's values onto the meshes drawn now; `snow` 0..1, how far he is out on it: what his coat carries, and its light on him</summary>
        public void Dress(YetiBody yeti, float snow)
        {
            block.SetVectorArray(LagId, lag);
            block.SetFloat(SnowId, snow);
            block.SetFloat(TimeId, time);
            yeti.Set(block);
        }
    }
}
