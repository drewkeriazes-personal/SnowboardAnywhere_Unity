using System.Collections.Generic;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// Peak and town names over the 3D view while riding (TS #labels, game/src/ui/Labels.ts), on the rules in
    /// <see cref="HorizonPick"/>. The pick, with its sight lines, runs at 15 Hz as TS's cost allows; the picked labels
    /// are projected again every frame, so they keep up with a turning camera instead of stepping at 15 Hz, and one that
    /// slips behind the camera or off the view's edge between picks is hidden.
    /// </summary>
    public sealed class HorizonLabels
    {
        public readonly VisualElement el = new VisualElement { name = "labels", pickingMode = PickingMode.Ignore };
        readonly PackReader _pack;
        readonly List<HorizonItem> _items;
        readonly List<Label> _pool = new List<Label>();
        List<HorizonPlaced> _placed = new List<HorizonPlaced>();
        int _frame;

        /// <param name="ground">the ground height at a pack point, for towns the pack gives no height</param>
        public HorizonLabels(PackReader pack, System.Func<double, double, double> ground)
        {
            _pack = pack;
            _items = HorizonPick.Keep(pack.Features, pack.Meta.Bounds, ground);
        }

        /// <summary>how many labels show now</summary>
        public int ShownCount { get; private set; }

        /// <summary>
        /// One frame: off when not <paramref name="visible"/> (Settings > Peak names, not in a storm, not over the map),
        /// else the pick every 4th frame, at most <paramref name="maxPeaks"/> peaks, and the labels placed for
        /// <paramref name="cam"/> on a HUD of <paramref name="size"/> px.
        /// </summary>
        public void Frame(Camera cam, bool visible, bool metric, Vector2 size, int maxPeaks = HorizonPick.FullPeaks)
        {
            if (!visible || cam == null || !(size.x > 0 && size.y > 0)) // off, or the HUD not laid out yet
            {
                if (_placed.Count > 0) _placed = new List<HorizonPlaced>();
                _frame = 0; // back on, the first frame picks
                Show(0);
                return;
            }
            bool View(double x, double y, double z, out double nx, out double ny)
            {
                var v = LensView.Viewport(cam, WorldFrame.ToUnity(x, y, z));
                nx = v.x * 2 - 1;
                ny = v.y * 2 - 1;
                return v.z >= cam.nearClipPlane && v.z <= cam.farClipPlane;
            }
            if (_frame++ % 4 == 0)
            {
                var (cx, cy, cz) = WorldFrame.ToPack(cam.transform.position);
                _placed = HorizonPick.Pick(_items, cx, cy, cz, View, size.x, size.y,
                    it => SightLine.Clear(_pack, cx, cy, cz, it.X, it.Y, it.Z), metric, maxPeaks);
            }
            int shown = 0;
            foreach (var p in _placed)
                if (HorizonPick.Screen(p.Item, View, size.x, size.y, out double sx, out double sy)) Put(shown++, p, (float)sx, (float)sy);
            Show(shown);
        }

        void Put(int i, HorizonPlaced p, float sx, float sy)
        {
            if (i == _pool.Count)
            {
                var n = new Label { pickingMode = PickingMode.Ignore, enableRichText = true };
                n.AddToClassList("label");
                var tick = new VisualElement { pickingMode = PickingMode.Ignore };
                tick.AddToClassList("tick");
                n.Add(tick);
                el.Add(n);
                _pool.Add(n);
            }
            var l = _pool[i];
            bool peak = p.Item.Kind == HorizonKind.Peak;
            l.EnableInClassList("peak", peak);
            l.EnableInClassList("town", !peak);
            // a peak's name bold and its height plain, smaller and dimmer
            string name = $"<noparse>{p.Item.Name}</noparse>";
            l.text = peak ? $"<b>{name}</b><size=11><color=#FFFFFFBF>{p.Height}</color></size>" : name;
            l.style.left = Mathf.Round(sx);
            l.style.top = Mathf.Round(sy);
            l.style.opacity = (float)p.Opacity * (peak ? 1 : 0.9f);
        }

        void Show(int n)
        {
            ShownCount = n;
            for (int i = 0; i < _pool.Count; i++) _pool[i].style.display = i < n ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
