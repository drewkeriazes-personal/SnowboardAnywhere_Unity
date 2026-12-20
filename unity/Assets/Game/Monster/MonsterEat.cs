using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// The eat sequence (FEAT-100, TS world/Eat.ts), cut down to its gentle form: grab -> lift the rider to the face ->
    /// unhinge the jaw -> one bite (the rider is gone) -> burp -> fade, then <see cref="done"/> and the EATEN card. Same
    /// step lengths as TS, the first half second at 0.3x, and TS's sound cues for the steps it has (<see cref="Cues"/>).
    /// <see cref="PlaceCamera"/> is the camera high in front of the monster, looking down at it, placed after the ride
    /// camera each frame (TS OutrunMode.afterCamera). Not ported: the rip in half (two extra rider views) and its pop, the
    /// second bite and its gulp, the board spat out, the puffs and confetti.
    /// </summary>
    public sealed class MonsterEat
    {
        /// <summary>a sound cue (TS EatSound): the grab's roar, the bite's gulp, the burp, the fade's sting</summary>
        public enum Cue { Roar, Gulp, Burp, Sting }
        /// <summary>the steps' lengths (s): grab, lift, jaw, bite, burp, fade</summary>
        static readonly float[] STEPS = { 0.5f, 1.0f, 0.8f, 0.7f, 1.1f, 0.7f };
        /// <summary>the first half second (real s) runs at 0.3x</summary>
        const float SlowFor = 0.5f, SlowRate = 0.3f;
        const int GRAB = 0, LIFT = 1, JAW = 2, BITE = 3, BURP = 4, FADE = 5;

        public bool active { get; private set; }
        /// <summary>the card can show</summary>
        public bool done { get; private set; }
        /// <summary>the monster the sequence poses</summary>
        public int monster { get; private set; } = -1;
        /// <summary>where the rider is drawn (world) and whether it still is</summary>
        public Vector3 riderAt { get; private set; }
        public bool riderShown { get; private set; }

        /// <summary>seconds into the sequence, on its clock (the first half second at 0.3x)</summary>
        public float Clock => t;

        /// <summary>the cues fired and not yet heard, oldest first: the listener plays them and clears the list</summary>
        public readonly List<Cue> Cues = new List<Cue>();

        float t, real;
        bool gulped, burped, stung;
        double mx, my, mz, heading;
        Vector3 grabbed;

        public void Start(MonsterState m, double riderX, double riderY, double riderZ)
        {
            active = true; done = false; t = real = 0; monster = m.id; riderShown = true;
            gulped = burped = stung = false;
            Cues.Add(Cue.Roar); // TS Eat.start
            // the monster stands where it caught the rider, facing it
            mx = m.x; my = m.y; mz = m.z;
            heading = System.Math.Atan2(riderX - m.x, riderY - m.y);
            grabbed = riderAt = WorldFrame.ToUnity(riderX, riderY, riderZ);
        }

        public void End() { active = false; done = false; monster = -1; Cues.Clear(); }

        /// <summary>0..1 through step `k`</summary>
        float Phase(int k)
        {
            float at = 0;
            for (int i = 0; i < k; i++) at += STEPS[i];
            return Mathf.Clamp01((t - at) / STEPS[k]);
        }

        static float Smooth(float x) => x * x * (3 - 2 * x);

        /// <summary>a frame of the sequence: the monster's pose and the rider's place</summary>
        public void Update(MonsterView v, IGround ground, float dt)
        {
            if (!active) return;
            real += dt;
            t += real < SlowFor ? dt * SlowRate : dt; // the grab lands in slow motion
            float grab = Smooth(Phase(GRAB)), lift = Smooth(Phase(LIFT)), jaw = Smooth(Phase(JAW)), bite = Smooth(Phase(BITE)), burp = Phase(BURP);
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
            // TS's cue points: three quarters into the bite, 0.15 into the burp, the fade's start
            if (!gulped && Phase(BITE) > 0.75f) { gulped = true; Cues.Add(Cue.Gulp); }
            if (!burped && Phase(BURP) > 0.15f) { burped = true; Cues.Add(Cue.Burp); }
            if (!stung && Phase(FADE) > 0) { stung = true; Cues.Add(Cue.Sting); }
            if (Phase(STEPS.Length - 1) >= 1) done = true;
        }

        /// <summary>
        /// the camera high in front of the monster, looking down at it at fov 60, pushing in over the first 4 s and kept
        /// 2.5 m over the ground under it (TS Eat.cameraPose; pack metres along the monster's heading)
        /// </summary>
        public void PlaceCamera(Camera cam, IGround ground)
        {
            double push = System.Math.Min(1, t / 4.0);
            double back = 5.2 - 0.9 * push, up = 6.4 - 0.8 * push;
            double hx = System.Math.Sin(heading), hy = System.Math.Cos(heading);
            double cx = mx + hx * back, cy = my + hy * back;
            double g = ground.groundHeight(cx, cy);
            var at = WorldFrame.ToUnity(cx, cy, System.Math.Max(mz + up, (double.IsNaN(g) ? mz : g) + 2.5));
            cam.transform.position = at;
            cam.transform.LookAt(WorldFrame.ToUnity(mx + hx * 0.6, my + hy * 0.6, mz + 2.4));
            cam.fieldOfView = 60;
        }
    }
}
