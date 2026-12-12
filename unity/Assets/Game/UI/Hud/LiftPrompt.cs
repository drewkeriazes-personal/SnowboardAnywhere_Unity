using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>what the lift prompt reads this frame (TS PromptState, minus the strap message the strap key owns, #380)</summary>
    public struct LiftPromptState
    {
        public LiftRide ride;
        /// <summary>carried this frame (TS RideFrame onLift)</summary>
        public bool onLift;
        /// <summary>the free camera is off the rider (free fly)</summary>
        public bool detached;
        public Rider rider;
        public bool usingPad, metric;
        /// <summary>a lift's name as the pack has it, or null</summary>
        public Func<LiftLine, string> name;
        /// <summary>a ride action's key as shown (a pad glyph or the keyboard key, marked as a key)</summary>
        public Func<string, string> key;
        /// <summary>the free look key as shown</summary>
        public string lookKey;
    }

    /// <summary>
    /// The prompt in the middle of the screen for the lift you are on or near (the lift branches of TS ui/ContextPrompt.ts):
    /// on a lift, skip to the top and the 5x hold; in a boarding zone, E rides up (or picks a lift where two or more load);
    /// too fast, slow down; nearer than 60 m, ride to the lift. Rich text, the lift's name on the first line; "" for none.
    /// The strap rows (E or B away from lifts) come with the strap key, #380.
    /// </summary>
    public static class LiftPrompt
    {
        static string Name(string s) => $"<size=20><b><noparse>{s}</noparse></b></size>";
        static string Dim(string s) => $"<size=13><color=#FFFFFFB3> {s}</color></size>";

        public static string Text(in LiftPromptState s)
        {
            var lr = s.ride;
            if (lr == null) return "";
            var k = s.key;
            if (s.onLift)
            {
                var l = lr.lift;
                string pct = Units.F(lr.up / (l != null ? LiftLine.rideLength(l) : 1) * 100, 0);
                string five = lr.fast ? "<b>5x speed</b>" : "5x speed";
                return $"{Name(NameOf(s, l))}\n{k("lift")} skip to the {(l?.kind == LiftKind.carpet ? "end" : "top")}{Dim(pct + "%")}\n{k("tuck")} hold for {five}   {s.lookKey} look around";
            }
            if (lr.nearby == null || s.detached) return "";
            string name = Name(NameOf(s, lr.nearby));
            string strapIn = s.rider.Unstrapped ? "strap in and " : "";
            if (lr.canBoard && lr.choices.Count > 1) return $"{Name($"{lr.choices.Count} lifts here")}\n{k("lift")} {strapIn}pick a lift";
            if (lr.canBoard) return $"{name}\n{k("lift")} {strapIn}{Verb(lr.nearby.kind)}";
            if (lr.blocker == "fast") return $"{name}\nslow down to board {(s.usingPad ? k("brake") : Key("↓"))} brake";
            string dist = s.metric ? $"{Units.F(lr.nearbyDist, 0)} m" : $"{Units.F(lr.nearbyDist * 3.28084, 0)} ft";
            return $"{name}\nride to the lift{Dim(dist)} then {k("lift")}";
        }

        /// <summary>a key as the prompt marks it (TS kbd: the accent colour, bold)</summary>
        public static string Key(string label) => $"<b><color=#FFD166>[{label}]</color></b>";

        static string NameOf(in LiftPromptState s, LiftLine l) => (l != null ? s.name?.Invoke(l) : null) ?? "Lift";

        static string Verb(LiftKind kind) =>
            kind == LiftKind.gondola ? "board the gondola" : kind == LiftKind.surface ? "grab the lift" : kind == LiftKind.carpet ? "step on" : "ride up";
    }
}
