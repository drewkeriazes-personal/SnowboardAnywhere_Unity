using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>what the lift prompt reads this frame (TS PromptState, minus the strap message the strap key owns, #380)</summary>
    public struct LiftPromptState
    {
        public LiftRide Ride;
        /// <summary>carried this frame (TS RideFrame onLift)</summary>
        public bool OnLift;
        /// <summary>the free camera is off the rider (free fly)</summary>
        public bool Detached;
        public Rider Rider;
        public bool UsingPad, Metric;
        /// <summary>a lift's name as the pack has it, or null</summary>
        public Func<LiftLine, string> Name;
        /// <summary>a ride action's key as shown (a pad glyph or the keyboard key, marked as a key)</summary>
        public Func<string, string> Key;
        /// <summary>the free look key as shown</summary>
        public string LookKey;
    }

    /// <summary>
    /// The prompt in the middle of the screen for the lift you are on or near (the lift branches of TS ui/ContextPrompt.ts):
    /// on a lift, skip to the top and the 5x hold; in a boarding zone, E rides up (or picks a lift where two or more load);
    /// too fast, slow down; nearer than 60 m, ride to the lift. Rich text, the lift's name on the first line; "" for none.
    /// The strap rows (E or B away from lifts) come with the strap key, #380.
    /// </summary>
    public static class LiftPrompt
    {
        static string Title(string s) => $"<size=20><b><noparse>{s}</noparse></b></size>";
        static string Dim(string s) => $"<size=13><color=#FFFFFFB3> {s}</color></size>";

        public static string Text(in LiftPromptState s)
        {
            var lr = s.Ride;
            if (lr == null) return "";
            var k = s.Key;
            if (s.OnLift)
            {
                var l = lr.lift;
                string pct = Units.F(lr.up / (l != null ? LiftLine.rideLength(l) : 1) * 100, 0);
                string five = lr.fast ? "<b>5x speed</b>" : "5x speed";
                string end = l?.kind == LiftKind.carpet ? "end" : "top";
                return $"{Title(NameOf(s, l))}\n{k("lift")} skip to the {end}{Dim(pct + "%")}\n"
                    + $"{k("tuck")} hold for {five}   {s.LookKey} look around";
            }
            if (lr.nearby == null || s.Detached) return "";
            string name = Title(NameOf(s, lr.nearby));
            string strapIn = s.Rider.Unstrapped ? "strap in and " : "";
            if (lr.canBoard && lr.choices.Count > 1) return $"{Title($"{lr.choices.Count} lifts here")}\n{k("lift")} {strapIn}pick a lift";
            if (lr.canBoard) return $"{name}\n{k("lift")} {strapIn}{Verb(lr.nearby.kind)}";
            if (lr.blocker == "fast") return $"{name}\nslow down to board {(s.UsingPad ? k("brake") : Key("↓"))} brake";
            string dist = s.Metric ? $"{Units.F(lr.nearbyDist, 0)} m" : $"{Units.F(lr.nearbyDist * 3.28084, 0)} ft";
            return $"{name}\nride to the lift{Dim(dist)} then {k("lift")}";
        }

        /// <summary>a key as the prompt marks it (TS kbd: the accent colour, bold)</summary>
        public static string Key(string label) => $"<b><color=#FFD166>[{label}]</color></b>";

        static string NameOf(in LiftPromptState s, LiftLine l) => (l != null ? s.Name?.Invoke(l) : null) ?? "Lift";

        static string Verb(LiftKind kind) => kind switch
        {
            LiftKind.gondola => "board the gondola",
            LiftKind.surface => "grab the lift",
            LiftKind.carpet => "step on",
            _ => "ride up",
        };
    }
}
