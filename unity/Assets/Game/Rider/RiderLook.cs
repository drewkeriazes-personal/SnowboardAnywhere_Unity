using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>What the rider wears on the head; the goggles stay on the face with every one</summary>
    public enum HeadPiece { Helmet, Beanie, Hood, Bare }

    /// <summary>What the rider wears on the hands</summary>
    public enum HandPiece { Gloves, Mitts }

    /// <summary>
    /// The rider's look: the pieces the rig builds (the outfit's colours are the materials'). Read from the outfit setting,
    /// whose strings are the members' lowercase names; a value this build has no piece for gives the default. The rig is
    /// rebuilt only when the look changes, so it compares by value. Plain C#, so the dotnet tests read it.
    /// </summary>
    public sealed class RiderLook : IEquatable<RiderLook>
    {
        public HeadPiece Head { get; }
        public HandPiece Hands { get; }

        /// <summary>today's rider: the helmet and gloves</summary>
        public static readonly RiderLook Default = new RiderLook(HeadPiece.Helmet, HandPiece.Gloves);

        public RiderLook(HeadPiece head, HandPiece hands)
        {
            Head = head;
            Hands = hands;
        }

        /// <summary>the look in the outfit setting (its `head` and `hands`); null, or a key missing or unknown, gives the default's</summary>
        public static RiderLook FromOutfit(IDictionary<string, object> outfit) =>
            new RiderLook(Parse(outfit, "head", Default.Head), Parse(outfit, "hands", Default.Hands));

        /// <summary>an enum from a setting string by member name only: never a number string ("1"), never an unknown name</summary>
        static T Parse<T>(IDictionary<string, object> o, string key, T fallback) where T : struct, Enum =>
            o != null && o.TryGetValue(key, out var v) && v is string s
            && Array.Exists(Enum.GetNames(typeof(T)), n => string.Equals(n, s, StringComparison.OrdinalIgnoreCase))
            && Enum.TryParse(s, true, out T e) ? e : fallback;

        /// <summary>the setting string for a piece</summary>
        public static string Key<T>(T piece) where T : struct, Enum
        {
            string n = piece.ToString();
            return char.ToLowerInvariant(n[0]) + n.Substring(1);
        }

        public bool Equals(RiderLook o) => o != null && Head == o.Head && Hands == o.Hands;
        public override bool Equals(object o) => Equals(o as RiderLook);
        public override int GetHashCode() => ((int)Head * 397) ^ (int)Hands;
        public override string ToString() => $"{Head} {Hands}";
    }
}
