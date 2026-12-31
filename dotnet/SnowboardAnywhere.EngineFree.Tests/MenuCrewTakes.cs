using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Rides the friends behind Vail's menu and writes their takes: the game's own rider in Realistic on Vail's snow, a scripted
    /// player's hands on the pad. Run by hand after a change to the ride (docs/dev/app.md > Ride the menu's friends again).
    /// Their timetable is index.json's `cast`; AttractCastTests checks them together.
    /// </summary>
    [Explicit("writes takes; run by hand to ride them again")]
    public sealed class MenuCrewTakes
    {
        const double Frame = 1.0 / 60, Deg = Math.PI / 180;
        /// <summary>they set off this far behind the eye (m), this fast (m/s); the take starts this long before the frame (s)</summary>
        const double Behind = 16, From = 5.5, Lead = 1.5;
        /// <summary>their turns: a left and a right in this long, how wide for their speed, and how far ahead they aim (s)</summary>
        const double Turns = 3.8, Wide = 0.28, Look = 1.1;

        /// <summary>one friend's run: where they come in, the lane they keep to, and what they do down it</summary>
        sealed class Run
        {
            public string File, Outfit, Stance = "regular";
            /// <summary>metres to the right of the menu's eye, and where in a turn they start (rad)</summary>
            public double Lane, Phase;
            public (double at, Func<Hands, IEnumerable> move)[] Moves;

            /// <summary>each move and how far past the eye it starts (m)</summary>
            public Run Does(params (double at, Func<Hands, IEnumerable> move)[] moves) { Moves = moves; return this; }
        }

        /// <summary>four friends, and the same four again on their next lap in another order</summary>
        static readonly Run[] Crew =
        {
            new Run { File = "crew-1-neon.json", Outfit = "Neon 90s", Lane = -3 }
                .Does((16, h => h.Butter(1, 1, 360)), (52, h => h.Ollie(0.45, false))),
            new Run { File = "crew-1-red.json", Outfit = "Classic red", Stance = "goofy", Lane = -8, Phase = 2 }
                .Does((22, h => h.Butter(-1, -1, 180)), (45, h => h.Butter(-1, 1, 180))),
            new Run { File = "crew-1-blue.json", Outfit = "Powder blue", Lane = 0, Phase = 4 }
                .Does((24, h => h.Spin(-1, 360)), (50, h => h.Press(1, 1.2))),
            new Run { File = "crew-1-orange.json", Outfit = "Safety orange", Lane = -12, Phase = 1 }
                .Does((20, h => h.Press(-1, 1.6)), (42, h => h.Ollie(0.5, true))),

            new Run { File = "crew-2-blue.json", Outfit = "Powder blue", Lane = -5, Phase = 1 }
                .Does((17, h => h.Ollie(0.5, false)), (34, h => h.Butter(1, 1, 180)), (58, h => h.Spin(1, 180))),
            new Run { File = "crew-2-orange.json", Outfit = "Safety orange", Lane = -10, Phase = 3 }
                .Does((22, h => h.Butter(1, -1, 360))),
            new Run { File = "crew-2-red.json", Outfit = "Classic red", Stance = "goofy", Lane = -1, Phase = 5 }
                .Does((20, h => h.Press(1, 1.5)), (40, h => h.Butter(-1, 1, 180))),
            new Run { File = "crew-2-neon.json", Outfit = "Neon 90s", Lane = -14, Phase = 2 }
                .Does((24, h => h.Spin(1, 360)), (50, h => h.Ollie(0.5, true))),
        };

        /// <summary>a player's thumbs and fingers on the pad, no faster than a hand goes</summary>
        sealed class Hands
        {
            const double Quick = 12;
            readonly Rider _r;
            readonly RideMapping _map = new RideMapping();
            RideSnapshot _pad;
            public readonly List<string> Tricks = new List<string>();
            double _left, _right, _x, _y;

            public Hands(Rider r) { _r = r; r.TrickLanded += Tricks.Add; }

            double Turned => Math.Abs(_r.Triggers.Turned) / Deg;

            public bool Grab => _pad.Grab > 0;

            void Pull(double side, double depth) { _left = side < 0 ? depth : 0; _right = side > 0 ? depth : 0; }

            void End(int end, float held) { if (end > 0) _pad.PressNose = held; else _pad.PressTail = held; }

            static IEnumerable For(double seconds) { for (double t = 0; t < seconds; t += Frame) yield return null; }

            /// <summary>weight onto an end (+1 the nose), then a trigger (+1 right) until it comes round to `turn` by itself</summary>
            public IEnumerable Butter(int end, double side, double turn)
            {
                int landed = Tricks.Count;
                End(end, 1);
                foreach (var _ in For(0.45)) yield return null;
                Pull(side, 1);
                while (Turned < turn - 70) yield return null;
                Pull(0, 0);
                while (Tricks.Count == landed) yield return null;
                End(end, 0);
            }

            /// <summary>the board spun flat with the skate button, leaning back up the hill all the way round</summary>
            public IEnumerable Spin(double side, double turn)
            {
                _pad.Skate = 1; _y = -0.45;
                Pull(side, 1);
                while (Turned < turn - 26) yield return null;
                Pull(0, 0);
                while (Turned < turn - 8) yield return null;
                _pad.Skate = 0; _y = 0;
            }

            /// <summary>an end held up, the stick against the way it tips</summary>
            public IEnumerable Press(int end, double seconds)
            {
                End(end, 1);
                for (double t = 0; t < seconds; t += Frame)
                {
                    _y = Math.Max(-1, Math.Min(1, -3 * _r.PressBalance));
                    yield return null;
                }
                End(end, 0); _y = 0;
            }

            public IEnumerable Ollie(double charge, bool grab)
            {
                _pad.Jump = 1;
                foreach (var _ in For(charge)) yield return null;
                _pad.Jump = 0;
                foreach (var _ in For(0.1)) yield return null;
                _pad.Grab = grab ? 1 : 0;
                foreach (var _ in For(0.3)) yield return null;
                _pad.Grab = 0;
                while (!_r.OnGround) yield return null;
            }

            /// <summary>the stick to the side for the line, when no move has the hands</summary>
            public void Steer(double x) => _x = x;

            static float To(float now, double want) => (float)(now + Math.Max(-Quick * Frame, Math.Min(Quick * Frame, want - now)));

            public Input Read()
            {
                _pad.AcrossLeft = _pad.Brake = To(_pad.AcrossLeft, _left);
                _pad.AcrossRight = _pad.Tuck = To(_pad.AcrossRight, _right);
                _pad.StickX = To(_pad.StickX, _x); _pad.StickY = To(_pad.StickY, _y);
                return _map.Map(_pad, _r);
            }
        }

        /// <summary>prints each one's tricks, from when they set off</summary>
        [Test]
        public void RideThemAgain()
        {
            var entry = AttractEntry.find(Path.Combine(Repo.StreamingAssets, "attract"), "vail", null);
            var eye = AttractContent.From(entry).Shot("Vail", 0, 0, 0).Pose(0);
            var pack = PackReader.Load(Repo.PackDir("vail"));
            var stream = new PackStream(pack, _ => { });
            var session = new RideSession(stream);
            var view = new ShotView(eye, stream.GroundNow(eye.x, eye.y), session.RiderGround);
            foreach (var run in Crew) File.WriteAllText(Path.Combine(entry.dir, run.File), Ride(session, view, eye, run).ToJson());
        }

        /// <summary>from out of the frame, down the lane, until the menu has lost sight of them over the roll</summary>
        static AttractTake Ride(RideSession session, ShotView view, EyePose eye, Run run)
        {
            double h = eye.h * Deg, sin = Math.Sin(h), cos = Math.Cos(h);
            var r = session.Rider;
            r.Goofy = run.Stance == "goofy";
            r.SnowTriggers = SnowTriggers.Dig;
            session.Place(eye.x - Behind * sin + run.Lane * cos, eye.y - Behind * cos - run.Lane * sin, h, true);
            r.Vx = From * sin; r.Vy = From * cos; r.Speed = From;
            var hands = new Hands(r);
            var replay = new Replay();
            Action record = () => replay.step(r, false, hands.Grab);
            Action<FallReason> fell = why => Assert.Fail($"{run.File}: {why}");
            r.OnStep += record; r.Fell += fell;
            double t = 0, first = -1, last = 0;
            int next = 0, told = 0;
            IEnumerator move = null;
            void Told(string what) =>
                TestContext.WriteLine($"  {t:F1} s, {view.Distance(r.X, r.Y, r.Z):F0} m from the eye at {r.Speed:F1} m/s: {what}");
            TestContext.WriteLine($"{run.File}: {run.Outfit}, {run.Stance}");
            for (t = 0; t < 30 && (first < 0 || t < last + 1); t += Frame)
            {
                double ahead = (r.X - eye.x) * sin + (r.Y - eye.y) * cos, right = (r.X - eye.x) * cos - (r.Y - eye.y) * sin;
                if (move == null && next < run.Moves.Length && ahead > run.Moves[next].at)
                {
                    Told($"starts move {next + 1}");
                    move = run.Moves[next++].move(hands).GetEnumerator();
                }
                if (move != null && !move.MoveNext()) move = null;
                double turn = Math.Sin(run.Phase + (t + Look) / Turns * 2 * Math.PI) * Wide * r.Speed;
                double off = RiderMath.Wrap(h + Math.Atan2(run.Lane + turn - right, Look * r.Speed) - Math.Atan2(r.Vx, r.Vy));
                hands.Steer(move != null ? 0 : Math.Max(-0.8, Math.Min(0.8, 2 * off)));
                session.Tick(Frame, hands.Read());
                if (view.Sees(r.X, r.Y, r.Z)) { if (first < 0) first = t; last = t; }
                while (told < hands.Tricks.Count) Told(hands.Tricks[told++]);
            }
            r.OnStep -= record; r.Fell -= fell;
            TestContext.WriteLine($"  in view {first:F1} to {last:F1} s");
            return AttractTake.Of(replay, Math.Max(replay.start, first - Lead), replay.end, "vail", "board", run.Stance, run.Outfit);
        }
    }
}
