using System.Collections.Generic;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The snow the three throw, into the ride's own spray: a plume off the edge as he carves, and the fan of a slash, which hangs
    /// where he threw it, so the player behind him rides into it.
    /// </summary>
    sealed class MateSpray
    {
        /// <summary>particles a second: for a full edge at Fast m/s (the player's throws more), and in a slash; Most in a frame</summary>
        const float CarveRate = 400, SlashRate = 3200, Fast = 15;
        const int Most = 64;
        /// <summary>no snow is drawn further off than this (m)</summary>
        const float Seen = 150;

        readonly Rng _rng = new Rng(5);
        readonly float[] _due = new float[MateStyle.All.Count];

        float Between(float least, float most) => least + (most - least) * (float)_rng.next();

        public void Frame(IReadOnlyList<MateRider> mates, Spray spray, Vector3 eye, float dt)
        {
            bool any = false;
            for (int i = 0; i < mates.Count; i++) any |= Throw(mates[i], spray, eye, dt);
            if (any) spray.Commit();
        }

        bool Throw(MateRider m, Spray spray, Vector3 eye, float dt)
        {
            var b = m.Body;
            int who = (int)m.Style.Who;
            var at = WorldFrame.ToUnity(b.X, b.Y, b.Z);
            if (!b.OnGround || b.Crashed > 0 || b.Speed < 4 || (at - eye).sqrMagnitude > Seen * Seen) { _due[who] = 0; return false; }
            float edge = Mathf.Clamp((float)b.EdgeAngle, -1, 1), fast = Mathf.Clamp01((float)b.Speed / Fast);
            bool slash = m.Slashing;
            _due[who] += dt * fast * (slash ? SlashRate : CarveRate * edge * edge);
            int n = Mathf.Min(Most, (int)_due[who]);
            if (n == 0) return false;
            _due[who] -= n;
            var v = WorldFrame.Dir(b.Vx, b.Vy, b.Vz);
            var ahead = new Vector3(v.x, 0, v.z).normalized;
            // the snow goes out of the turn: off the other side from the edge he is on
            var side = Vector3.Cross(Vector3.up, ahead) * -Mathf.Sign(edge);
            for (int i = 0; i < n; i++)
            {
                var from = at + ahead * Between(-0.7f, 0.7f) + side * Between(0, 0.25f) + Vector3.up * 0.05f;
                var throwing = slash
                    ? v * Between(0.25f, 0.6f) + side * Between(1.5f, 6) + Vector3.up * Between(1.5f, 5.5f)
                    : v * Between(0.35f, 0.65f) + side * Between(0.8f, 3) + Vector3.up * Between(0.5f, 2.2f);
                bool cloud = _rng.next() < 0.45;
                spray.Emit(from, throwing, cloud ? Between(0.7f, slash ? 1.9f : 1.2f) : Between(0.5f, 1),
                    cloud ? Between(0.25f, slash ? 0.9f : 0.45f) : Between(0.12f, slash ? 0.3f : 0.24f),
                    cloud ? SprayKind.Cloud : SprayKind.Grains);
            }
            return true;
        }
    }
}
