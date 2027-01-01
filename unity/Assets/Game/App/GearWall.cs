using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The boards and boots kept in the gear room (GearRoomShell builds the rack and the pegs they are on): the designs stood
    /// in the rack with their tops out, the plain one over the back wall in the rider's board colour, the mini one on its peg
    /// with its boots under it, and the strapless boots on the floor. A click on one puts it on, and on one he has puts the
    /// plain gear back.
    /// </summary>
    sealed class GearWall
    {
        /// <summary>the boards' bases against the rack's rail, and where the tails stand (m)</summary>
        const float RailX = 3.39f, LedgeY = 0.385f;
        static readonly (BoardArt art, float z)[] Rack =
        {
            (BoardArt.TwinSuns, -0.86f), (BoardArt.MountainRepair, -1.2f), (BoardArt.Ridgeline, -1.54f), (BoardArt.RetroStripes, -1.88f),
            (BoardArt.NightMoon, -2.22f), (BoardArt.TealLeaves, -2.55f),
        };
        const float MiniY = 1.5f, MiniZ = -2.84f;

        readonly struct Piece
        {
            public readonly Renderer On;
            public readonly string Row, Value;
            public Piece(Renderer on, string row, string value) => (On, Row, Value) = (on, row, value);
        }

        readonly Transform _root;
        readonly Material[] _mats;
        readonly LocalScene _scene;
        readonly List<Piece> _pieces = new List<Piece>();
        readonly List<Object> _made = new List<Object>();
        readonly Dictionary<BoardArt, (Mesh mesh, Material mat)> _boards = new Dictionary<BoardArt, (Mesh, Material)>();
        Material _plain, _gear;

        /// <param name="mats">the room rider's plain materials, whose board colour the plain board takes</param>
        /// <param name="scene">what the local is at: at the bench he has his own board off the rack</param>
        public GearWall(Transform root, Material[] mats, LocalScene scene) => (_root, _mats, _scene) = (root, mats, scene);

        /// <summary>everything onto the walls, a piece a frame: each board brings three textures</summary>
        public IEnumerable<string> Hang()
        {
            foreach (var (art, z) in Rack)
            {
                float half = BoardShape.Of(art).Value.Length / 2;
                if (art == BoardArt.MountainRepair && _scene >= LocalScene.Wax) OnTheBench(art);
                else Board(art, new Vector3(RailX, LedgeY + half, z), Upright, Setting(art));
                yield return art.ToString();
            }
            _plain = Board(BoardArt.Plain, new Vector3(1.43f, 2.92f, 2.925f), Quaternion.LookRotation(Vector3.left, Vector3.back), "plain");
            yield return "plain board";
            Board(BoardArt.Mini, new Vector3(RailX + 0.02f, MiniY, MiniZ), Upright, null);
            _gear = Made(RiderRig.GearMaterial(_mats));
            // toes down on their laces, and a little apart
            var hung = Quaternion.LookRotation(Vector3.left + Vector3.down * 0.7f);
            Put("MiniBoot_L", _gear, new Vector3(3.31f, 0.8f, MiniZ + 0.065f), hung * Quaternion.Euler(0, 9, 4));
            Put("MiniBoot_R", _gear, new Vector3(3.32f, 0.77f, MiniZ - 0.065f), hung * Quaternion.Euler(0, -14, -5));
            foreach (var (mesh, z, yaw) in new[] { ("Boot_L", -1.62f, -101f), ("Boot_R", -1.4f, -74f) })
                Click(Put(mesh, _gear, new Vector3(2.88f, RiderRig.ANKLE_H, z), Quaternion.Euler(0, yaw, 0)), "outfit.boots", "strapless");
            yield return "boots";
        }

        /// <summary>in the local's vises, its base up to be waxed or its top up for the bindings, and still to be picked</summary>
        void OnTheBench(BoardArt art)
        {
            bool waxed = _scene == LocalScene.Wax;
            Board(art, GearRoomShell.BenchBoard, Quaternion.LookRotation(Vector3.right, waxed ? Vector3.down : Vector3.up), Setting(art));
            var lies = _pieces[_pieces.Count - 1].On.transform;
            float foot = _boards[art].mesh.bounds.min.y; // flat there: the tips are turned up, not down
            lies.localPosition += Vector3.up * (waxed ? foot : -foot - DeckThick);
        }

        /// <summary>m, a board from its base to its top between the bindings</summary>
        const float DeckThick = 0.012f;

        /// <summary>the nose up, the top out from the right wall</summary>
        static readonly Quaternion Upright = Quaternion.LookRotation(Vector3.up, Vector3.left);

        /// <summary>an art's word in the settings ("mountainRepair")</summary>
        static string Setting(BoardArt art) => char.ToLowerInvariant(art.ToString()[0]) + art.ToString().Substring(1);

        T Made<T>(T it) where T : Object
        {
            _made.Add(it);
            return it;
        }

        Material Board(BoardArt art, Vector3 at, Quaternion turn, string value)
        {
            var mat = Made(RiderRig.BoardMaterial(_mats, art));
            var mesh = RiderRig.BoardMesh(art);
            var r = Put(mesh, mat, at, turn);
            _boards[art] = (mesh, mat);
            if (value != null) Click(r, "outfit.boardArt", value);
            return mat;
        }

        /// <summary>a board's mesh and pictures, for the one on the stand to share</summary>
        public (Mesh mesh, Material mat) Of(BoardArt art) => _boards[art];

        void Click(Renderer on, string row, string value) => _pieces.Add(new Piece(on, row, value));

        Renderer Put(string mesh, Material mat, Vector3 at, Quaternion turn) => Put(RiderRig.GearMesh(mesh), mat, at, turn);

        Renderer Put(Mesh mesh, Material mat, Vector3 at, Quaternion turn)
        {
            var o = new GameObject("wall " + mesh.name);
            o.transform.SetParent(_root, false);
            o.transform.localPosition = at;
            o.transform.localRotation = turn;
            o.AddComponent<MeshFilter>().sharedMesh = Made(mesh);
            var r = o.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return r;
        }

        /// <summary>the plain board in the colour picked, which his own shows only while he rides the plain one</summary>
        public void Dress(Settings s)
        {
            if (_plain != null && ColorUtility.TryParseHtmlString(s.Outfit.Board, out var c))
                _plain.SetColor("_BaseColor", RiderKit.Worn(c));
        }

        /// <summary>
        /// the row and the word that a click along `ray` picks, or null; one he has on gives the row's plain word. Nothing
        /// farther off than `to` counts: he or the board on its stand is before it
        /// </summary>
        public (string row, string value)? At(Ray ray, float to, Settings s)
        {
            Piece? hit = null;
            foreach (var p in _pieces)
                if (p.On.bounds.IntersectRay(ray, out float d) && d < to) (hit, to) = (p, d);
            if (!(hit is Piece h)) return null;
            bool on = GearRows.Value(s, h.Row) == SettingsRows.ValueText(SettingsRows.ById(h.Row), s, h.Value);
            return (h.Row, on ? (string)Settings.OUTFIT_LOOK[h.Row.Substring("outfit.".Length)] : h.Value);
        }

        public void Destroy()
        {
            foreach (var o in _made) Object.Destroy(o);
        }
    }
}
