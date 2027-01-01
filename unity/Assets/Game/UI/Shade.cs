using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The dark wash behind a menu's text, TS theme.css's <c>linear-gradient</c>s of rgba(6, 10, 20). USS has no gradients,
    /// so each is a 1-pixel-wide ramp the stylesheet stretches over its box.
    /// </summary>
    static class Shade
    {
        /// <param name="cls">its class beside <c>shade</c>, and its texture's name</param>
        /// <param name="fromLeft">it runs from the left edge; else from the bottom</param>
        /// <param name="made">takes the texture, for the owner to free</param>
        /// <param name="stops">the distance from that edge, 0..1 of the box from 0 up, and the alpha there; past the last it holds</param>
        public static VisualElement Make(string cls, bool fromLeft, List<Texture2D> made, params (float at, float alpha)[] stops)
        {
            const int n = 256;
            var tex = new Texture2D(fromLeft ? n : 1, fromLeft ? 1 : n, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp, name = cls,
            };
            var px = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                // the distance from the dark edge (a texture's row 0 is its bottom)
                float d = (i + 0.5f) / n, v = stops[stops.Length - 1].alpha;
                for (int k = 1; k < stops.Length; k++)
                {
                    var (from, to) = (stops[k - 1], stops[k]);
                    if (d <= to.at) { v = Mathf.Lerp(from.alpha, to.alpha, (d - from.at) / (to.at - from.at)); break; }
                }
                px[i] = new Color(6 / 255f, 10 / 255f, 20 / 255f, v);
            }
            tex.SetPixels32(px);
            tex.Apply();
            made.Add(tex);
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("shade");
            e.AddToClassList(cls);
            e.style.backgroundImage = tex;
            return e;
        }
    }
}
