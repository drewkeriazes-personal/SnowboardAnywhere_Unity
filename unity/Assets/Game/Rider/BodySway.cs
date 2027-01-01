using System;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// His weight swaying from edge to edge, drawn: he steers with his ankles and knees, so the board and his legs go at once and
    /// the rest of him comes over them in his own time. His hips trail the turn by no more than his legs can bend, and his chest
    /// stays back further still. A push he can give is the same whatever the distance, so a small move is quick and a full swing
    /// takes <see cref="Time"/>. Nothing in the ride reads it. Plain C#, so the dotnet tests read it.
    /// </summary>
    public sealed class BodySway
    {
        /// <summary>the furthest the body trails the lean the turn asks of it, and the chest the body (rad)</summary>
        public const float LegsBend = 0.52f, ChestBends = 0.31f;
        /// <summary>the most the body's speed changes when it sways (rad/s²): softer than the board's, the sway adds its own</summary>
        public const float Push = 110;
        /// <summary>a full swing at speed: of the lean (rad), and of the pose's edge (-1 to 1)</summary>
        const float FullLean = 1.4f, FullEdge = 2;
        /// <summary>
        /// the furthest behind he may be, in the same two: about where he is bent all he can. Left to swing on past it he would come
        /// back late from a turn cut short, and in quick linked turns never get over at all
        /// </summary>
        const float MostLean = 1, MostEdge = 1.4f;
        /// <summary>the push that covers a full swing to 90% in <see cref="Time"/>, for each of its length over the time squared</summary>
        const float Pushes = 2.6f;
        /// <summary>the last of it settles this softly (s), and he goes over to it, or back from it, over this (s)</summary>
        const float Settles = 0.08f, Changes = 0.2f;

        readonly Follow _lean = new Follow(), _edge = new Follow(), _wait = new Follow();

        /// <summary>how long a full swing of his body takes (s); 0 and he is drawn with the turn</summary>
        public float Time { get; set; }
        /// <summary>the last time there was one: turned off in a sway, he finishes it</summary>
        float _time;
        /// <summary>how much of it shows now, 0 to 1</summary>
        public float Wait => _wait.x;
        /// <summary>the chest behind the hips, + toward the toes (rad)</summary>
        public float Chest { get; private set; }

        /// <summary>how far he is from settled over the board, his body or his chest, 0 to 1</summary>
        public float Behind { get; private set; }

        /// <summary>
        /// one frame: the body's lean (rad) where the turn asks for `asked`; `share` is how much of this there is to be (0 in the
        /// air, on a rail or braking)
        /// </summary>
        public float Lean(float asked, float share, float dt)
        {
            if (Time > 0) _time = Time;
            _wait.Spring(Time > 0 ? share : 0, Changes, dt);
            if (Wait < 1e-3f) { _lean.Snap(asked); Chest = Behind = 0; return asked; }
            Sway(_lean, asked, FullLean, MostLean, dt);
            float trails = Wait * Within(asked - _lean.x, LegsBend), lean = asked - trails;
            Chest = Wait * Within(_lean.x - lean, ChestBends);
            Behind = 1 - (1 - Math.Abs(trails) / LegsBend) * (1 - Math.Abs(Chest) / ChestBends);
            return lean;
        }

        /// <summary>and the edge his shoulders are posed for, of `asked` (-1 to 1); after <see cref="Lean"/></summary>
        public float Shoulders(float asked, float dt)
        {
            if (Wait < 1e-3f) { _edge.Snap(asked); return asked; }
            Sway(_edge, asked, FullEdge, MostEdge, dt);
            return asked + (_edge.x - asked) * Wait;
        }

        public void Reset(float lean) { _lean.Snap(lean); _wait.Snap(0); Chest = Behind = 0; }

        void Sway(Follow f, float to, float full, float most, float dt)
        {
            // the first of a slow swing is quick, his body bent all it can; the rest is slower by as much, so the whole takes its time
            float rest = _time + Math.Max(0, _time - 0.4f) / 3;
            f.Ease(to, Settles, dt, float.PositiveInfinity, Pushes * full / (rest * rest));
            float behind = to - f.x;
            if (Math.Abs(behind) <= most) return;
            f.x = to - Math.Sign(behind) * most;
            if (f.v * behind < 0) f.v = 0; // still going the old way
        }

        /// <summary>`by`, bending over to no more than `most`</summary>
        static float Within(float by, float most) => most * (float)Math.Tanh(by / most);
    }
}
