using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// The eat sequence (FEAT-100, TS world/Eat.ts), cut down to its gentle form: grab (the camera cut to high in front,
    /// looking down at the monster) -> lift the rider to the face -> unhinge the jaw -> one bite (the rider is gone) ->
    /// burp -> fade, then <see cref="done"/> and the EATEN card. Same step lengths as TS. Not ported: the rip in half
    /// (two extra rider views), the second bite, the board spat out, the puffs, confetti and sounds.
    /// </summary>
    public sealed class MonsterEat
    {
        static readonly (string step, float len)[] STEPS = { ("grab", 0.5f), ("lift", 1.0f), ("jaw", 0.8f), ("bite", 0.7f), ("burp", 1.1f), ("fade", 0.7f) };

        public bool active { get; private set; }
        /// <summary>the card can show</summary>
        public bool done { get; private set; }
        /// <summary>the monster the sequence poses</summary>
        public int monster { get; private set; } = -1;
        /// <summary>where the rider is drawn (world) and whether it still is</summary>
        public Vector3 riderAt { get; private set; }
        public bool riderShown { get; private set; }

        float t;
        double mx, my, mz, heading;
        Vector3 grabbed;

        public void Start(MonsterState m, double riderX, double riderY, double riderZ)
        {
            active = true; done = false; t = 0; monster = m.id; riderShown = true;
            // the monster stands where it caught the rider, facing it
            mx = m.x; my = m.y; mz = m.z;
            heading = System.Math.Atan2(riderX - m.x, riderY - m.y);
            grabbed = riderAt = WorldFrame.ToUnity(riderX, riderY, riderZ);
        }

        public void End() { active = false; done = false; monster = -1; }

        float Phase(string step)
        {
            float at = 0;
            foreach (var (s, len) in STEPS)
            {
                if (s == step) return Mathf.Clamp01((t - at) / len);
                at += len;
            }
            return 0;
        }

        static float Smooth(float x) => x * x * (3 - 2 * x);

        /// <summary>a frame of the sequence: the monster's pose, the rider's place, and the camera</summary>
        public void Update(MonsterView v, IGround ground, Camera cam, float dt)
        {
            if (!active) return;
            t += dt;
            float total = 0;
            foreach (var (_, len) in STEPS) total += len;
            float grab = Smooth(Phase("grab")), lift = Smooth(Phase("lift")), jaw = Smooth(Phase("jaw")), bite = Smooth(Phase("bite")), burp = Phase("burp");
            // the rider: grabbed where it stood, lifted to the face, pulled into the mouth on the bite
            var face = v.Mouth + v.root.forward * 0.9f;
            var held = Vector3.Lerp(Vector3.Lerp(grabbed, face, lift), v.Mouth, bite);
            riderAt = held;
            riderShown = bite < 0.95f;
            var chest = held + Vector3.up * 0.9f;
            var side = v.root.right * 0.25f;
            Vector3? lh = grab > 0 && riderShown ? Vector3.Lerp(v.lHand, chest - side, grab) : (Vector3?)null;
            Vector3? rh = grab > 0 && riderShown ? Vector3.Lerp(v.rHand, chest + side, grab) : (Vector3?)null;
            float jawOpen = Mathf.Max(0, jaw - bite * 0.9f) + (burp > 0 ? 0.3f * Mathf.Sin(burp * Mathf.PI) : 0);
            float headPitch = 0.5f * jaw * (1 - bite) + 0.4f * Mathf.Sin(burp * Mathf.PI);
            v.Eat(mx, my, mz, heading, 0, lh, rh, headPitch, jawOpen, ground, dt);
            // the camera: high in front of the monster, looking down at it (TS cameraPose)
            if (cam != null)
            {
                var at = v.root.position + Vector3.up * 2.2f;
                cam.transform.position = at + v.root.forward * 7 + Vector3.up * 3.5f + v.root.right * 2;
                cam.transform.LookAt(at);
                cam.fieldOfView = 60;
            }
            if (t >= total) done = true;
        }
    }
}
