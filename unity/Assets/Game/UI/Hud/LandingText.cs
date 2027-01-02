using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// What a landing gets said about it: the trick and what was wrong with it, or why he fell. Told by the rider's events, whose
    /// landing comes just before its trick or its fall, in the same step. Plain C#, no UnityEngine, so dotnet tests it.
    /// </summary>
    public sealed class LandingText
    {
        readonly Rider _r;
        readonly Func<bool> _metric;
        readonly Action<string, int> _toast;
        Landing _last;
        int _step = -1;

        public LandingText(Rider r, Func<bool> metric, Action<string, int> toast)
        {
            _r = r; _metric = metric; _toast = toast;
            r.Landed += OnLanded; r.TrickLanded += OnTrick; r.Fell += OnFell;
        }

        /// <summary>the landing of this very step, if there was one</summary>
        Landing? Now => _step == _r.Steps ? _last : (Landing?)null;

        void OnLanded(Landing l)
        {
            _last = l; _step = _r.Steps;
            // a trick's own toast takes this one's place
            if (_r.LandTune.On && l.Quality == LandingQuality.Sketchy && Why(l, _metric()) is string why) Say("Sketchy: " + Lower(why));
        }

        void OnTrick(string name) => Say(_r.LandTune.On && Now is Landing l && l.Quality == LandingQuality.Sketchy
            && Why(l, _metric()) is string why ? $"{name}, sketchy: {Lower(why)}" : name);

        void OnFell(FallReason why)
        {
            if (Fall(_r, why, Now is Landing l && l.Quality == LandingQuality.Crash ? l : (Landing?)null, _metric()) is string fall) Say(fall);
        }

        void Say(string text) => _toast(text, HudText.TrickMs);

        static string Lower(string s) => char.ToLowerInvariant(s[0]) + s.Substring(1);

        /// <summary>what was wrong with the landing, in the player's units; null for nothing, and for a rail, whose own words say it</summary>
        public static string Why(in Landing l, bool metric)
        {
            string off = $"{Units.F(l.Off, 0)} degrees";
            switch (l.Fault)
            {
                case LandingFault.Hard: return $"Landed flat at {Units.Speed(l.Impact, metric)}";
                case LandingFault.LateGrab: return $"Late grab, landed flat at {Units.Speed(l.Impact, metric)}";
                case LandingFault.UnderRotated: return $"Under-rotated {off}";
                case LandingFault.OverRotated: return $"Over-rotated {off}";
                case LandingFault.Across: return $"Landed {off} across";
                case LandingFault.Flip:
                    double over = l.Flip % 360, miss = Math.Min(over, 360 - over);
                    return miss > 120 ? "Board over your head" : $"Flip {Units.F(miss, 0)} degrees {(over > 180 ? "short" : "past")}";
                default: return null;
            }
        }

        /// <summary>
        /// the toast for a fall, as he goes down: why, as far as the sim knows. `slam`: the landing he fell in, if any. Null for a
        /// wash-out and a lost press, which have their own, and for a fall with no known cause
        /// </summary>
        public static string Fall(Rider r, FallReason why, Landing? slam, bool metric = false)
        {
            string wrong = slam is Landing l ? Why(l, metric) : null;
            switch (why)
            {
                case FallReason.Rail: return "Hung up on the rail";
                case FallReason.TipOff: return "Tipped off the rail";
                case FallReason.Catch:
                    string edge = r.Discipline == Discipline.Ski ? "an edge" : r.CatchSide * r.ToeSign > 0 ? "your toe edge" : "your heel edge";
                    return wrong != null ? $"{wrong}, caught {edge}" : $"Caught {edge}";
                case FallReason.Crash:
                    return wrong ?? (r.LastHit == "wall" ? "Hit something solid" : r.LastHit == "rider" ? "Ran into another rider" : null);
                default: return null;
            }
        }
    }
}
