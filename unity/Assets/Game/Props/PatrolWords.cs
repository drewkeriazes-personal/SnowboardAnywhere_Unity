using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>what one patrol sign says</summary>
    public sealed class PatrolWords
    {
        /// <summary>which message it is, whatever names are in it: a resort has each at most once</summary>
        public string Key;
        /// <summary>capitals, with <see cref="PatrolFace.Tied"/> between words that stay on one line</summary>
        public string Text;
        /// <summary>eighths of a turn right of straight up, as <see cref="TrailSignSites.Arrow"/>; null: none</summary>
        public int? Arrow;
        /// <summary>one of <see cref="MarkerLetters"/>'; null: none</summary>
        public string Drawing;
        /// <summary>orange and even, with no drawing, no heart and no joke</summary>
        public bool Hazard;
    }

    /// <summary>a run, a hike, bare rock or the rope as the sign's reader has it: its arrow, null when it is behind him</summary>
    public readonly struct PatrolWay
    {
        public readonly string Name;
        public readonly int? Arrow;
        public PatrolWay(string name, int? arrow) { (Name, Arrow) = (name, arrow); }
    }

    /// <summary>a run that starts at the lift's top</summary>
    public sealed class PatrolRun
    {
        public PatrolWay Way;
        /// <summary>all the way down, so nobody is sent on to something else</summary>
        public bool Easy, Groomed;
        /// <summary>somewhere on it</summary>
        public bool Expert, Gladed;
        /// <summary>m</summary>
        public double Length;
    }

    /// <summary>what is true where a sign stands, all of it from the pack</summary>
    public sealed class PatrolFacts
    {
        public List<(PatrolWay way, int minutes)> Hikes = new List<(PatrolWay, int)>();
        public List<PatrolRun> Runs = new List<PatrolRun>();
        /// <summary>the boundary rope and rock that shows through a winter's snow, close by; null: none</summary>
        public PatrolWay? Rope, Rocks;
        public bool HighestLift;
    }

    /// <summary>
    /// Everything patrol may write. A message that says something of the place is only offered where that is so; what changes while
    /// he rides (the hour, new snow) is never stated, as the sign stays the same.
    /// </summary>
    public static class PatrolMessages
    {
        /// <summary>a run his legs will know about, and one to pace himself on (m)</summary>
        const double Legs = 2500, Long = 3500;
        const int Left = 6, Right = 2;

        /// <summary>true anywhere, any time</summary>
        static readonly (string key, string text, string drawing)[] Anywhere =
        {
            ("biscuit", "PATROL DOG ON DUTY. NAME:~BISCUIT", "paw"),
            ("last chair", "CATCH THE LAST CHAIR, THEN HEAD DOWN!", "sun"),
            ("high fives", "HIGH FIVES ARE FREE", "smile"),
            ("water", "DRINK WATER. COFFEE DOESN'T COUNT", null),
            ("buckles", "CHECK YOUR BUCKLES. YES,~YOU", "smile"),
            ("look around", "LOOK UP. LOOK AROUND. NICE,~HUH?", "peaks"),
            ("sunscreen", "SUNSCREEN! YOUR NOSE TOO", "sun"),
            ("one more", "ONE MORE LAP? ONE MORE LAP.", "heart"),
            ("friends", "WAIT FOR YOUR FRIENDS!", "smile"),
            ("whooping", "LOUD WHOOPING IS ALLOWED", null),
            ("lifties", "WAVE AT THE LIFTIES", "heart"),
            ("snacks", "YOU BROUGHT SNACKS, RIGHT?", null),
            ("say hi", "SAY HI TO WHOEVER YOU RODE UP WITH", "heart"),
            ("phones", "PHONES AWAY. MOUNTAIN ON", "peaks"),
            ("good day", "ANY DAY UP HERE IS A GOOD DAY", "sun"),
            ("goggles", "GOGGLES DOWN. GRIN ON", "smile"),
            ("mittens", "MITTENS BEAT GLOVES. TRUST US", null),
            ("mom", "CALL YOUR MOM. LATER. GO RIDE!", "heart"),
        };

        /// <summary>what may stand here; of two with one key the first is the better, when it fits</summary>
        public static IEnumerable<PatrolWords> For(PatrolFacts f)
        {
            foreach (var (way, minutes) in f.Hikes.Where(h => h.way.Arrow != null))
                foreach (string text in new[] { $"HIKE TO {way.Name}! {minutes}~MIN. WORTH~IT", $"HIKE! {way.Name}, {minutes}~MIN" })
                    yield return new PatrolWords { Key = $"hike {way.Name}", Text = text, Arrow = way.Arrow };
            PatrolWords Warn(string key, string text, int arrow) =>
                new PatrolWords { Key = key, Text = text, Arrow = arrow, Hazard = true };
            if (f.Rope?.Arrow is int rope) yield return Warn("rope", "SKI AREA BOUNDARY. STAY INSIDE THE ROPE", rope);
            if (f.Rocks?.Arrow is int rocks) yield return Warn("rocks", "ROCKS ARE REAL. PICK YOUR LINE", rocks);
            foreach (var words in f.Runs.SelectMany(OfRun)) yield return words;
            if (f.HighestLift)
                yield return new PatrolWords { Key = "highest", Text = "HIGHEST LIFT ON THE HILL. BREATHE!", Drawing = "peaks" };
            foreach (var (key, text, drawing) in Anywhere) yield return new PatrolWords { Key = key, Text = text, Drawing = drawing };
        }

        static IEnumerable<PatrolWords> OfRun(PatrolRun run)
        {
            if (run.Length > Legs)
                yield return new PatrolWords { Key = "legs", Text = "YOUR LEGS WILL COMPLAIN. IGNORE THEM", Drawing = "smile" };
            if (!(run.Way.Arrow is int arrow)) yield break;
            string name = run.Way.Name;
            PatrolWords Say(string key, string text, string drawing = null, bool hazard = false) =>
                new PatrolWords { Key = key, Text = text, Arrow = arrow, Drawing = drawing, Hazard = hazard };
            if (run.Expert)
            {
                yield return Say("experts", $"{name}: EXPERTS~ONLY", hazard: true);
                yield break;
            }
            if (run.Length > Long) yield return Say("long", $"{name} IS A LONG ONE. PACE YOURSELF");
            if (run.Easy) yield return Say("first day", $"FIRST DAY? TRY {name}", "smile");
            if (run.Gladed) yield return Say("trees", $"LIKE TREES? {name}. BRING A BUDDY");
            if (run.Groomed) yield return Say("groomers", $"LIKE GROOMERS? {name}");
            else if (!run.Easy && (arrow == Left || arrow == Right))
                yield return Say("deep", $"IF IT'S DEEP, GO {(arrow == Left ? "LEFT" : "RIGHT")}!");
            yield return Say("favorite", $"OUR FAVORITE: {name}", "heart");
        }
    }
}
