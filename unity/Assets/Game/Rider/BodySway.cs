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
        /// <summary>he counts as settled only once he has been over the board about this long (s): a turn sweeping past him is not it</summary>
        const float Stays = 0.2f;
        /// <summary>how far ahead he feels a turn coming up (s), so he does not lean out after one that is ending</summary>
        const float Feels = 0.2f;

        readonly Follow _lean = new Follow(), _edge = new Follow(), _wait = new Follow();

        /// <summary>how long a full swing of his body takes (s); 0 and he is drawn with the turn</summary>
        public float Time { get; set; }
        /// <summary>the last time there was one: turned off in a sway, he finishes it</summary>
        float _time;
        /// <summary>what the turn asked of each the frame before</summary>
        float _leanAsked, _edgeAsked;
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
            if (Wait < 1e-3f) { _lean.Snap(_leanAsked = asked); Chest = Behind = 0; return asked; }
            Sway(_lean, asked, ref _leanAsked, FullLean, MostLean, dt);
            float trails = Wait * Within(asked - _lean.x, LegsBend), lean = asked - trails;
            Chest = Wait * Within(_lean.x - lean, ChestBends);
            float behind = 1 - (1 - Math.Abs(trails) / LegsBend) * (1 - Math.Abs(Chest) / ChestBends);
            Behind = Math.Max(behind, behind + (Behind - behind) * (float)Math.Exp(-dt / Stays));
            return lean;
        }

        /// <summary>and the edge his shoulders are posed for, of `asked` (-1 to 1); after <see cref="Lean"/></summary>
        public float Shoulders(float asked, float dt)
        {
            if (Wait < 1e-3f) { _edge.Snap(_edgeAsked = asked); return asked; }
            Sway(_edge, asked, ref _edgeAsked, FullEdge, MostEdge, dt);
            return asked + (_edge.x - asked) * Wait;
        }

        public void Reset(float lean) { _lean.Snap(_leanAsked = lean); _wait.Snap(0); Chest = Behind = 0; }

        void Sway(Follow f, float to, ref float was, float full, float most, float dt)
        {
            // a turn further over than he is, but coming up: he goes for where it will be, upright at most
            float change = dt > 0 ? (to - was) / dt * Feels : 0, go = to;
            was = to;
            if (to * (to - f.x) > 0 && change * to < 0) go = Math.Abs(change) < Math.Abs(to) ? to + change : 0;
            // the first of a slow swing is quick, his body bent all it can; the rest is slower by as much, so the whole takes its time
            float rest = _time + Math.Max(0, _time - 0.4f) / 3;
            // past where the turn wants him and still going, he catches himself with all he has, or he would swing out before he stood up
            if (f.v * (go - f.x) < 0) f.v -= Math.Sign(f.v) * Math.Min(Math.Abs(f.v), Push * dt);
            f.Ease(go, Settles, dt, float.PositiveInfinity, Pushes * full / (rest * rest));
            float behind = to - f.x;
            if (Math.Abs(behind) <= most) return;
            f.x = to - Math.Sign(behind) * most;
            if (f.v * behind < 0) f.v = 0; // still going the old way
        }

        /// <summary>`by`, bending over to no more than `most`</summary>
        static float Within(float by, float most) => most * (float)Math.Tanh(by / most);
    }
}
