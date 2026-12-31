using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// The chase cameras on a rail or box, in Realistic: low and tight behind him, looking down it. With the board along the
    /// rail it is straight behind; with the board across, it is off to the side the board is turned to, and while the board goes
    /// on round it stays there. The game runs slower as they come in. The view goes by one weight, a spring that starts
    /// <see cref="GrindIn"/> before he is on and lets go <see cref="GrindOut"/> before the end; off a rail nothing changes.
    /// </summary>
    public sealed partial class ChaseCamera
    {
        /// <summary>
        /// with the board all the way across: Side is the most it goes to either side, and the look ahead is along the rail's top
        /// </summary>
        public static readonly Framing OnRail = new Framing
        {
            Dist = 2.3f, Height = 1.4f, Clear = 0.8f, LookAhead = 5, LookUp = 0.4f, Side = 0.8f, Lead = 1,
        };
        /// <summary>
        /// with the board along the rail it is this much higher (m), enough to see the rail over his head (1.75 m up) from 5 m
        /// ahead of him on, and looks at the rail's top this share as far ahead, which keeps the board's tail in frame
        /// </summary>
        const float MiddleUp = 1.15f, MiddleAhead = 0.55f;
        /// <summary>it comes in from this long before he is on, and goes out from this long before the end (s)</summary>
        const double GrindIn = 0.5, GrindOut = 0.5;
        /// <summary>the time on a rail that is worth the whole move (s); less is a share of it</summary>
        const double GrindWhole = 1;
        /// <summary>the share of square across under which the board is in line, and over which it is square</summary>
        const double InLine = 0.1, Square = 0.95;
        /// <summary>the slowing lets go this long after he is on, or this long before the end (s); and its depth (a share)</summary>
        const double SlowOn = 0.15, SlowOut = 0.45, Slowing = 0.3;
        /// <summary>the springs' rates, and how fast the camera follows its place there (1/s)</summary>
        const float GrindRate = 8, SlowRate = 10, GrindFollow = 10, SideRate = 6;

        /// <summary>the rail looked down, kept while the view goes out; null with no weight left</summary>
        JibShape _jib;
        float _grind, _grindV, _slow, _slowV;
        /// <summary>where between the sides it is: -1 left, 0 the middle, 1 right</summary>
        float _side, _sideV;
        /// <summary>the side he turned the board to (+1 right), and whether he is going on round past square</summary>
        int _way;
        bool _round;
        /// <summary>how fast the game ran his last frame</summary>
        float _ran = 1;

        /// <summary>the grind camera is on: the setting, and not Reduce motion</summary>
        public bool GrindCam { get; set; }
        /// <summary><see cref="OnRail"/>, or the -grindCam knobs over it</summary>
        public Framing GrindView { get; set; } = OnRail;
        /// <summary>
        /// how fast the camera asks the game to run: under 1 while it comes in on a grind. The slower of this and
        /// <see cref="Grind.TimeScale"/> holds, never the two multiplied
        /// </summary>
        public double TimeScale => 1 - _slow;

        /// <summary><see cref="GrindView"/> for where between the sides it is now</summary>
        Framing GrindTo
        {
            get
            {
                var to = GrindView;
                float middle = 1 - _side * _side; // squared: level as it passes over the middle, side to side
                to.Height += MiddleUp * middle;
                to.LookAhead *= 1 - (1 - MiddleAhead) * middle;
                to.LookUp *= 1 - middle;
                to.Side *= _side;
                return to;
            }
        }

        /// <summary>the grind view's share now: looking behind lets it go</summary>
        float GrindW => _grind * (1 - _glanceW);

        void LeaveGrind()
        {
            _jib = null;
            _grind = _grindV = _slow = _slowV = _side = _sideV = 0;
            _way = 0; _round = false;
        }

        void FollowGrind(Rider r, float dt)
        {
            _ran = (float)Math.Min(TimeScale, Grind.TimeScale(r));
            var (view, slow) = GrindNow(r);
            if (_jib == null) return;
            Spring(ref _grind, ref _grindV, view, GrindRate, dt);
            Spring(ref _slow, ref _slowV, slow, SlowRate, dt);
            Spring(ref _side, ref _sideV, SideOf(r), SideRate, dt);
            if (view == 0 && slow == 0 && _grind < 0.002f && _slow < 0.002f) LeaveGrind();
        }

        /// <summary>
        /// the side it is going to, by how far across the board is: the way he turned it from in line. On his way round past square it
        /// stays all the way there, or a spin would swing it to and fro
        /// </summary>
        float SideOf(Rider r)
        {
            // his travel turns with a spin in the air, so one he has not landed yet is no side
            double turned = Math.Sin(RailTurn.Turned(r)), across = Math.Abs(turned), rate = r.Rail.Rate;
            if (!r.Grinding || !r.Rail.Asked) _way = Math.Sign(turned);
            else if (across < InLine && rate != 0) _way = Math.Sign(rate);
            _round = r.Grinding && rate * _way > 0 && (_round || across > Square || _side * _way > 0.5f);
            return (float)(_way * (_round ? 1 : across));
        }

        /// <summary>where the two weights are going: the view's share of the whole move, and the share of its speed the game loses</summary>
        (float view, float slow) GrindNow(Rider r)
        {
            // a lift stops his steps, so the rail he was coming onto would stay his
            bool off = !GrindCam || FirstPerson || Detached || _subject.OnLift || !RailAim.Helps(r);
            var g = r.Rail;
            // a spin off the rail that comes down on it again keeps the view through the air
            bool coming = g.Coming(r) && (g.NextIn <= GrindIn || g.Next == _jib);
            if (off || !r.Grinding && !coming) return default;
            _jib = r.Grinding ? g.Jib : g.Next;
            double on = r.Grinding ? g.Time : 0;
            double left = r.Grinding ? (g.Dir > 0 ? _jib.PlanLength - g.S : g.S) / g.Speed : g.NextFor;
            double end = r.Grinding ? left : g.NextIn + left;
            // with the grind's own slowing on, his way in goes to that and is held until the grind has it
            double grinds = Grind.Slowing(r);
            double slow = !g.Shown && on < SlowOn && (grinds > 0 || end > SlowOut) ? grinds > 0 ? grinds : Slowing : 0;
            return ((float)(end > GrindOut ? Math.Min(1, (on + left) / GrindWhole) : 0),
                (float)slow);
        }

        /// <summary>
        /// one frame of a critically damped spring in closed form: it starts and stops gently, never overshoots, and is the
        /// same at any frame rate
        /// </summary>
        static void Spring(ref float x, ref float v, float to, float rate, float dt)
        {
            float off = x - to, turn = v + off * rate, e = UnityMath.Exp(-rate * dt);
            x = to + e * (off + turn * dt);
            v = e * (v - turn * rate * dt);
        }

        /// <summary>
        /// `f`, `dist` and `height` taken to <see cref="GrindView"/> by the share `w`, higher over a falling rail by its fall: the
        /// view tips down along it, and from lower the meter over his head would leave the top of the frame
        /// </summary>
        Framing OntoRail(Rider r, Framing f, float w, ref float dist, ref float height)
        {
            var to = GrindTo;
            dist += (to.Dist - dist) * w;
            float over = GrindView.LookAhead, fall = (float)Math.Max(0, RailTop(r, 0) - RailTop(r, over)) / Math.Max(1, over);
            height += (to.Height + fall * to.Dist - height) * w;
            f.Clear += (to.Clear - f.Clear) * w;
            f.Side += (to.Side - f.Side) * w;
            f.Lead += (to.Lead - f.Lead) * w;
            f.TuckDrop *= 1 - w;
            return f;
        }

        /// <summary>the rail's top ahead of him, the way the view faces</summary>
        Float3 RailAhead(Rider r, Float3 rider, Float3 way)
        {
            var to = GrindTo;
            var at = rider + way * to.LookAhead;
            at.Y = (float)(RailTop(r, to.LookAhead) - WorldFrame.Origin.z) + to.LookUp;
            return at;
        }

        /// <summary>the rail's top `ahead` m on from him the way he travels, level past its ends (pack metres)</summary>
        double RailTop(Rider r, double ahead)
        {
            _jib.Local(r.X, r.Y, out double s, out _);
            bool up = r.Vx * Math.Sin(_jib.Heading) + r.Vy * Math.Cos(_jib.Heading) < 0;
            return _jib.TopAt(s + (up ? -ahead : ahead), out _);
        }

        /// <summary>`hill` with the grind's value over it by the grind camera's share</summary>
        float GrindOver(float hill, float rail) => _grind == 0 ? hill : hill + (rail - hill) * GrindW;
    }
}
