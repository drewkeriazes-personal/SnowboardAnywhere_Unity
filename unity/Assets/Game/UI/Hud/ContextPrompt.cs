using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>what the prompt reads this frame (TS PromptState)</summary>
    public struct ContextPromptState
    {
        /// <summary>the session's lift ride, or null when the resort has no lifts</summary>
        public LiftRide Ride;
        /// <summary>carried this frame (TS RideFrame onLift)</summary>
        public bool OnLift;
        /// <summary>the free camera is off the rider (free fly)</summary>
        public bool Detached;
        public Rider Rider;
        /// <summary>a strap message still showing ("" for none)</summary>
        public string BoardMsg;
        public bool UsingPad, Metric;
        /// <summary>a lift's name as the pack has it, or null</summary>
        public Func<LiftLine, string> Name;
        /// <summary>a ride action's key as shown (a pad glyph or the keyboard key, marked as a key)</summary>
        public Func<string, string> Key;
        /// <summary>a ride action's pad glyphs while a pad is in use, else "" (unmarked)</summary>
        public Func<string, string> PadKey;
        /// <summary>a ride action's bound keys as text, "" for none (unmarked)</summary>
        public Func<string, string> Keys;
        /// <summary>the free look key as shown</summary>
        public string LookKey;
    }

    /// <summary>
    /// The prompt in the middle of the screen: on a lift, skip to the top and the 5x hold; by a lift, E rides up (or picks
    /// a lift where two or more load), slow down when too fast, or ride to the lift nearer than 60 m, with the strap key's
    /// unstrap beside it; away from lifts, the strap key straps in or out, and a refused strap says why. Rich text, a title
    /// on the first line; "" for none. Port of game/src/ui/ContextPrompt.ts.
    /// </summary>
    public static class ContextPrompt
    {
        static string Title(string s) => $"<size=20><b><noparse>{s}</noparse></b></size>";
        static string Dim(string s) => $"<size=13><color=#FFFFFFB3> {s}</color></size>";

        public static string Text(in ContextPromptState s)
        {
            var lr = s.Ride;
            var k = s.Key;
            if (s.OnLift && lr != null)
            {
                var l = lr.lift;
                string pct = Units.F(lr.up / (l != null ? LiftLine.rideLength(l) : 1) * 100, 0);
                string five = lr.fast ? "<b>5x speed</b>" : "5x speed";
                string end = l?.kind == LiftKind.carpet ? "end" : "top";
                return $"{Title(NameOf(s, l))}\n{k("lift")} skip to the {end}{Dim(pct + "%")}\n"
                    + $"{k("tuck")} hold for {five}   {s.LookKey} look around";
            }
            if (s.Detached) return "";
            var r = s.Rider;
            string msg = s.BoardMsg ?? "";
            if (lr?.nearby != null) return ByLift(s, lr, msg);
            // board on / off: the strap key's buttons, else E's, else the keys of either
            string bk = Pad(s, "board") ?? Pad(s, "lift") ?? Key(s.Keys("board") is var kb && kb.Length > 0 ? kb : s.Keys("lift"));
            if (msg.Length > 0) return msg;
            if (r.StrapState != StrapState.None) return "";
            if (r.IsOnFoot) return $"{bk} strap in{(r.Speed > 0.3 ? Dim("(stand still)") : "")}   {k("grab")} sprint";
            return r.CanUnstrap ? $"{bk} unstrap" : "";
        }

        /// <summary>by a lift: the strap key still straps (E boards), so both show</summary>
        static string ByLift(in ContextPromptState s, LiftRide lr, string msg)
        {
            var k = s.Key;
            var r = s.Rider;
            string sk = Pad(s, "board") ?? (s.Keys("board").Length > 0 ? Key(s.Keys("board")) : "");
            string strap = sk.Length == 0 || msg.Length > 0 || r.StrapState != StrapState.None || !r.CanUnstrap ? "" : $"\n{sk} unstrap";
            string said = msg.Length > 0 ? "\n" + msg : "";
            string name = Title(NameOf(s, lr.nearby));
            string strapIn = r.Unstrapped ? "strap in and " : "";
            if (lr.canBoard && lr.choices.Count > 1)
                return $"{Title($"{lr.choices.Count} lifts here")}\n{k("lift")} {strapIn}pick a lift{strap}{said}";
            if (lr.canBoard) return $"{name}\n{k("lift")} {strapIn}{Verb(lr.nearby.kind)}{strap}{said}";
            if (lr.blocker == "fast") return $"{name}\nslow down to board {(s.UsingPad ? k("brake") : Key("↓"))} brake{said}";
            return $"{name}\nride to the lift{Dim(Distance(lr.nearbyDist, s.Metric))} then {k("lift")}{strap}{said}";
        }

        /// <summary>a distance in whole metres, or in feet</summary>
        public static string Distance(double m, bool metric) => metric ? $"{Units.F(m, 0)} m" : $"{Units.F(m * 3.28084, 0)} ft";

        /// <summary>an action's pad glyphs marked as a key while a pad is in use, else null</summary>
        static string Pad(in ContextPromptState s, string action) => s.PadKey(action) is var p && p.Length > 0 ? Key(p) : null;

        /// <summary>a key as the prompt marks it (TS kbd: the accent colour, bold)</summary>
        public static string Key(string label) => $"<b><color=#FFD166>[{label}]</color></b>";

        static string NameOf(in ContextPromptState s, LiftLine l) => (l != null ? s.Name?.Invoke(l) : null) ?? "Lift";

        static string Verb(LiftKind kind) => kind switch
        {
            LiftKind.gondola => "board the gondola",
            LiftKind.surface => "grab the lift",
            LiftKind.carpet => "step on",
            _ => "ride up",
        };
    }
}
