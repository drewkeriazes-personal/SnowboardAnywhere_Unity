using System.Collections.Generic;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>A label's box on the panel, px, y down.</summary>
    public readonly struct LabelBox
    {
        public readonly float X, Y, Width, Height;

        public LabelBox(float x, float y, float width, float height) { X = x; Y = y; Width = width; Height = height; }

        public float XMax => X + Width;
        public float YMax => Y + Height;

        /// <summary>a strict overlap, as Unity's Rect.Overlaps: boxes that only touch don't</summary>
        public bool Overlaps(LabelBox o) => o.XMax > X && o.X < XMax && o.YMax > Y && o.Y < YMax;
    }

    /// <summary>The boxes of the labels placed this frame, so a new one can go only where it overlaps none.</summary>
    public sealed class LabelBoxes
    {
        readonly List<LabelBox> _placed = new List<LabelBox>();

        public int Count => _placed.Count;

        /// <summary>the width of a line of text, estimated (Barlow averages a little over half its size)</summary>
        public static float Width(string text, float size) => text.Length * size * 0.52f;

        public void Clear() => _placed.Clear();

        public void Add(LabelBox b) => _placed.Add(b);

        public bool Free(LabelBox b)
        {
            foreach (var q in _placed) if (b.Overlaps(q)) return false;
            return true;
        }
    }
}
