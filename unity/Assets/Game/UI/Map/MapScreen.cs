using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// FEAT-453 (U-70): the full map over the world (TS states/MapState.ts, FEAT-162): it opens on the 2D map or the 3D
    /// mountain view (the game asks for one); V, Triangle or the button in its corner switch between them (not while the
    /// view flies down to a drop); Esc, M or Circle close it, also mid flight. A drop (a click on the 2D map, facing downhill
    /// there; or a mountain view zone) closes it and goes to <see cref="Dropped"/>. The game holds the rider still while it
    /// is open.
    /// </summary>
    public sealed class MapScreen
    {
        public readonly VisualElement el;
        public readonly ResortMap map;
        public readonly MountainView mountain;
        /// <summary>a drop-in: x, y, heading (pack metres, radians) and the zone it came from (null for the 2D map)</summary>
        public event Action<double, double, double, DropZone> Dropped;
        public event Action Closed;
        /// <summary>why a drop-in can't happen now ("during Outrun"), or null</summary>
        public Func<string> blocked;
        /// <summary>
        /// the map key went down this frame (the game's rebound map action, TS MapState's action('map')); null: M, D-pad
        /// right or a touchpad click
        /// </summary>
        public Func<bool> mapKey;

        public bool open => map.fullOpen;
        /// <summary>the view the map was in when it last closed or dropped in (false before it first opens): 3D or 2D</summary>
        public bool LastIn3d { get; private set; }

        /// <param name="downhill">the downhill heading at x, y (the 2D map's drop-in faces it)</param>
        public MapScreen(ResortMap map, MountainParts parts, Func<double, double, double> downhill)
        {
            this.map = map;
            parts.onToggle = Toggle3d;
            parts.drop = (z, x, y, h) => Drop(x, y, h, z);
            parts.blocked = () => blocked?.Invoke();
            mountain = new MountainView(parts);
            el = new VisualElement { name = "map", pickingMode = PickingMode.Ignore };
            el.AddToClassList("map-fill");
            el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Map"));
            el.Add(map.el); el.Add(mountain.el);
            map.onToggle3d = Toggle3d;
            map.onPick = (x, y) => { if (blocked?.Invoke() == null) Drop(x, y, downhill(x, y), null); };
        }

        /// <param name="in3d">straight into the mountain view, else the 2D map</param>
        public void Open(bool in3d)
        {
            map.Open();
            if (in3d) Toggle3d();
            RefreshToggle();
        }

        public void Close()
        {
            if (!map.fullOpen) return;
            LastIn3d = mountain.on;
            mountain.Leave();
            map.Close();
            Closed?.Invoke();
        }

        /// <summary>FEAT-054: the 2D map or the 3D mountain view (not while the 3D view is flying down to a drop)</summary>
        public void Toggle3d()
        {
            if (!map.fullOpen || mountain.flight != null) return;
            if (mountain.on) { mountain.Leave(); map.Set3d(false); }
            else { map.Set3d(true); mountain.Enter(); }
        }

        void Drop(double x, double y, double h, DropZone z)
        {
            // a zone comes only from the mountain view, which has already left itself once its flight lands
            LastIn3d = z != null;
            mountain.Leave();
            map.Close();
            Dropped?.Invoke(x, y, h, z);
            Closed?.Invoke();
        }

        /// <summary>once a frame while open: close, switch, then the open view's own keys, pad and flight</summary>
        public void Update(float dt)
        {
            if (!map.fullOpen) return;
            // Esc, Circle, or the map key (M, D-pad right, a touchpad click by default: TS MapState's action('map'))
            bool mapKeyDown = mapKey?.Invoke() ?? (MapDraw.Pressed(Key.M) || Bindings.MapPadPressed(MapDraw.pad));
            if (MapDraw.Pressed(Key.Escape) || mapKeyDown || MapDraw.PadPressed(g => g.buttonEast))
            {
                Close();
                return;
            }
            if (MapDraw.Pressed(Key.V) || MapDraw.PadPressed(g => g.buttonNorth)) Toggle3d();
            RefreshToggle();
            if (mountain.on) mountain.Update(dt);
            else map.Update(dt);
        }

        void RefreshToggle() => (mountain.on ? mountain.to2d : map.to3d).Refresh();
    }
}
