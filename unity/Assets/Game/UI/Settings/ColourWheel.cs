using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The disc of every hue and saturation, red at the top and clockwise, and its marker. Drawn at full brightness
    /// whatever the picked colour's is, so a black piece's wheel can still be read. The tints blend in sRGB
    /// (<see cref="SrgbPanel"/>), where a hue is straight from white at the middle to its rim, so a fan is exact.
    /// </summary>
    public sealed class ColourWheel : VisualElement
    {
        /// <summary>a multiple of 6, so a segment ends at each pure hue, where the ramps turn</summary>
        const int Segments = 96;

        readonly Dragged _marker;

        /// <param name="picked">the pointer put the marker here: a disc of radius 1, y up</param>
        public ColourWheel(Action<double, double> picked)
        {
            AddToClassList("wheel");
            generateVisualContent += Draw;
            _marker = new Dragged(this, at =>
            {
                float half = layout.width / 2;
                picked((at.x - half) / half, (half - at.y) / half);
            });
        }

        public void Mark(ColourPick pick)
        {
            var (x, y) = pick.Marker;
            _marker.Put(50 + 50 * x, 50 - 50 * y, SideSheet.Colour(pick.Hex));
        }

        void Draw(MeshGenerationContext ctx)
        {
            float r = contentRect.width / 2;
            if (!(r > 1)) return;
            var mesh = ctx.Allocate(Segments + 2, Segments * 3);
            mesh.SetNextVertex(new Vertex { position = new Vector3(r, r, Vertex.nearZ), tint = Color.white });
            for (int i = 0; i <= Segments; i++)
            {
                double a = 2 * Math.PI * i / Segments;
                var (red, green, blue) = new Hsv(360.0 * i / Segments, 1, 1).Rgb;
                mesh.SetNextVertex(new Vertex
                {
                    position = new Vector3(r + r * (float)Math.Sin(a), r - r * (float)Math.Cos(a), Vertex.nearZ),
                    tint = new Color((float)red, (float)green, (float)blue),
                });
            }
            for (int i = 1; i <= Segments; i++)
            {
                mesh.SetNextIndex(0);
                mesh.SetNextIndex((ushort)i);
                mesh.SetNextIndex((ushort)(i + 1));
            }
        }
    }

    /// <summary>The brightness bar: black at the left to the picked hue and saturation at full brightness.</summary>
    public sealed class BrightBar : VisualElement
    {
        readonly Dragged _marker;
        Color _full;

        /// <param name="picked">the pointer put the marker here, 0..1</param>
        public BrightBar(Action<double> picked)
        {
            AddToClassList("bright");
            generateVisualContent += Draw;
            _marker = new Dragged(this, at => picked(at.x / layout.width));
        }

        public void Mark(ColourPick pick)
        {
            var c = pick.Colour;
            _marker.Put(100 * c.Val, 50, SideSheet.Colour(pick.Hex));
            var full = SideSheet.Colour(new Hsv(c.Hue, c.Sat, 1).Hex);
            if (full == _full) return;
            _full = full;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext ctx)
        {
            float w = contentRect.width, h = contentRect.height;
            if (!(w > 1)) return;
            var mesh = ctx.Allocate(4, 6);
            foreach (var (x, y) in new[] { (0f, 0f), (w, 0f), (w, h), (0f, h) })
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = x > 0 ? _full : Color.black });
            foreach (ushort i in new ushort[] { 0, 1, 2, 0, 2, 3 }) mesh.SetNextIndex(i);
        }
    }

    /// <summary>A marker on a control that follows the pointer from the press to the release, and the rim over its edge.</summary>
    sealed class Dragged
    {
        readonly VisualElement _dot;

        public Dragged(VisualElement on, Action<Vector2> at)
        {
            SettingsScreen.Add(on, "rim").pickingMode = PickingMode.Ignore;
            _dot = SettingsScreen.Add(on, "dot");
            _dot.pickingMode = PickingMode.Ignore;
            on.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                on.CapturePointer(e.pointerId);
                at(e.localPosition);
            });
            on.RegisterCallback<PointerMoveEvent>(e => { if (on.HasPointerCapture(e.pointerId)) at(e.localPosition); });
            on.RegisterCallback<PointerUpEvent>(e => on.ReleasePointer(e.pointerId));
        }

        /// <summary>its middle, in percent of the control from the left and the top</summary>
        public void Put(double x, double y, Color c)
        {
            _dot.style.left = Length.Percent((float)x);
            _dot.style.top = Length.Percent((float)y);
            _dot.style.backgroundColor = c;
        }
    }
}
