using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The gear with a look of its own: the boards, and the strapless boots with the bindings they step into
    /// (Resources/Gear, from tools/gear_art and tools/rider_model/build_gear.py). A modelled skier wears the ski boots from there.
    /// </summary>
    public sealed partial class RiderRig
    {
        const string GearFolder = "Gear/";
        /// <summary>how often the kit's weave repeats over the gear's textures: 5 cm a time, from build_gear.py's texels a metre</summary>
        const float GearTiles = 2048 / 1936f / 0.05f, SkiBootTiles = 1024 / 1701f / 0.05f;

        /// <summary>the board's mesh in the file; null for the Original rider's plain strip and for skis</summary>
        readonly string boardMesh;
        /// <summary>the boots worn in place of the body's own, by their meshes' name in the file; null for those</summary>
        readonly string boots;
        const string StraplessBoot = "Boot", SkiBoot = "SkiBoot";
        bool Strapless => boots == StraplessBoot;
        readonly List<Material> ownMats = new List<Material>();
        Material gearMat, boardMat, skiBootMat;

        /// <summary>half the length of the board ridden, and how much longer that is than the plain one's (m)</summary>
        public float BoardHalf => boardMesh != null && BoardShape.Of(Look.Board) is BoardShape s ? s.Length / 2 : BOARD_HALF;
        public float BoardLonger => BoardHalf - BOARD_HALF;
        /// <summary>how far the board's middle is ahead of the middle of his stance, toward the deck's +z (m): a goofy rider's nose is at -z</summary>
        public float BoardAhead { get; private set; }
        /// <summary>how much farther out its edge is by the hand that carries it than the Original's narrower strip (m)</summary>
        public float EdgeOut => boardMesh != null ? 0.01f : 0;

        /// <summary>a crowd's riders all have the plain board, in its far version</summary>
        string BoardMeshName(bool farOnly)
        {
            bool design = !farOnly && BoardShape.Of(Look.Board) != null;
            if (discipline != Discipline.Board || GearFile == null || (model == null && !design)) return null;
            return BoardFile(design ? Look.Board : BoardArt.Plain) + (farOnly ? "_far" : "");
        }

        static string BoardFile(BoardArt art) => "Board_" + art;

        static GameObject gearFile;
        static GameObject GearFile => gearFile != null ? gearFile : gearFile = Resources.Load<GameObject>(GearFolder + "RiderGear");

        /// <summary>a gear mesh from the file, the caller's to destroy</summary>
        public static Mesh GearMesh(string name)
        {
            var f = Array.Find(GearFile.GetComponentsInChildren<MeshFilter>(true), m => m.name == name);
            return Copied(GearFile, f);
        }

        /// <summary>the gear's own textures over `mats` (RiderKit.Gear)</summary>
        public static Material GearMaterial(Material[] mats) => RiderKit.Gear(mats, GearMap("RiderGear_Color"), GearMap("RiderGear_Normal"),
            GearMap("RiderGear_Mask"), GearTiles);

        /// <summary>a board's pictures over `mats`, in its rider's board colour where the design leaves room for it</summary>
        public static Material BoardMaterial(Material[] mats, BoardArt art)
        {
            string f = BoardFile(art);
            var m = RiderKit.Gear(mats, GearMap(f + "_Color"), GearMap(f + "_Normal"), GearMap(f + "_Mask"));
            if (m != null) RiderKit.PaintBoard(mats, m);
            return m;
        }

        /// <summary>a board's mesh, its nose at Unity's +z; the caller's to destroy</summary>
        public static Mesh BoardMesh(BoardArt art) => GearMesh(BoardFile(art));

        /// <summary>this rig's board, turned round for goofy</summary>
        Mesh BoardDeck(bool goofy)
        {
            var mesh = GearMesh(boardMesh);
            // a far rider's is the plain one
            float back = boardMesh == BoardFile(Look.Board) ? BoardShape.Of(Look.Board)?.Setback ?? 0 : 0, turn = goofy ? -1 : 1;
            BoardAhead = turn * back;
            if (!goofy && back == 0) return mesh;
            mesh.vertices = Array.ConvertAll(mesh.vertices, v => new Vector3(turn * v.x, v.y, turn * (v.z + back)));
            mesh.RecalculateBounds();
            if (!goofy) return mesh;
            mesh.normals = Array.ConvertAll(mesh.normals, n => new Vector3(-n.x, n.y, -n.z));
            mesh.tangents = Array.ConvertAll(mesh.tangents, t => new Vector4(-t.x, t.y, -t.z, t.w));
            return mesh;
        }

        /// <summary>
        /// the Board material in what `look`'s board is, or `plain` for the plain one and for skis (no look): the gondola's
        /// rack and the monster draw it plain
        /// </summary>
        public static void PaintBoard(Material[] mats, RiderLook look, Color plain) => mats[(int)M.Board].SetColor("_BaseColor",
            look != null && BoardShape.Of(look.Board) is BoardShape s && ColorUtility.TryParseHtmlString(s.Colour, out var c) ? c : plain);

        /// <summary>
        /// what is worn on the feet instead of the body's own: a modelled skier's ski boots, near and far, or the strapless ones the
        /// look picks, which a far rider's body does without
        /// </summary>
        string BootsWorn(bool farOnly)
        {
            if (GearFile == null) return null;
            if (discipline == Discipline.Ski) return model != null ? SkiBoot : null;
            return !farOnly && Look.Boots == BootPick.Strapless ? StraplessBoot : null;
        }

        /// <summary>the outfit's colours as they are on <see cref="mats"/> now, onto everything drawn over them</summary>
        public void Paint()
        {
            RiderKit.Paint(mats, worn);
            if (boardMat != null && boardMat != mats[(int)M.Board]) RiderKit.PaintBoard(mats, boardMat);
            if (skiBootMat != null && skiBootMat != mats[(int)M.Boots]) RiderKit.PaintSkiBoots(mats, skiBootMat);
        }

        static Texture2D GearMap(string name) => Resources.Load<Texture2D>(GearFolder + name);

        Material Own(Material made, M plain)
        {
            if (made == null) return mats[(int)plain];
            ownMats.Add(made);
            return made;
        }

        Material BoardMat => boardMat != null ? boardMat : boardMat = Own(BoardMaterial(mats, Look.Board), M.Board);

        Material GearMat => gearMat != null ? gearMat : gearMat = Own(GearMaterial(mats), M.Boots);

        /// <summary>the ski boots' own textures, the shell in the boots' colour and its trim in the jacket's, as the ski's band</summary>
        Material SkiBootMat
        {
            get
            {
                if (skiBootMat != null) return skiBootMat;
                var made = RiderKit.Gear(mats, GearMap("SkiBoot_Color"), GearMap("SkiBoot_Normal"), GearMap("SkiBoot_Mask"), SkiBootTiles);
                if (made != null) RiderKit.PaintSkiBoots(mats, made);
                return skiBootMat = Own(made, M.Boots);
            }
        }

        /// <summary>the strapless boots' bindings, one mesh for both feet, or null with the outfit's own boots</summary>
        (Mesh mesh, Material[] mats)? StepIn() => Strapless ? (GearMesh("StepIn"), new[] { GearMat }) : ((Mesh, Material[])?)null;

        /// <summary>
        /// where a boot gives way from the shin to the foot, the height of its middle and how far it takes (m over the soles' origin):
        /// the modelled rider's own boots and his pants bend there too (rider_parts.py ANKLE_FROM, ANKLE_OVER), so none of them
        /// comes through another when the shin leans
        /// </summary>
        const float AnkleFrom = 0.15f, AnkleOver = 0.12f;

        /// <summary>
        /// the boots worn in place of the body's own, the sole on the foot and the shaft on the shin (each mesh's origin is its foot
        /// bone's); none with those. A pair of ski boots is one mesh, its far version in the crowd's plain colour for a crowd
        /// </summary>
        Renderer[] HangBoots(bool far = false, bool plain = false)
        {
            var feet = new[] { ("_L", B.LeftLeg, B.LeftFoot), ("_R", B.RightLeg, B.RightFoot) };
            if (boots == null) return new Renderer[0];
            if (Strapless) return Array.ConvertAll(feet, f => Boots(boots + f.Item1, GearMat, boots, f));
            var mat = plain ? mats[(int)M.Boots] : SkiBootMat;
            return new[] { far ? Boots("boots far", mat, boots + "_far", feet) : Boots("boots", mat, boots, feet) };
        }

        Renderer Boots(string name, Material mat, string file, params (string side, B shin, B foot)[] feet)
        {
            if (sharedBody == null || !sharedBody.Meshes.TryGetValue(name, out var worn))
            {
                var parts = Array.ConvertAll(feet, f => Booted(GearMesh(file + f.side), f.shin, f.foot));
                worn = parts[0];
                if (parts.Length > 1)
                {
                    worn = new Mesh();
                    worn.CombineMeshes(Array.ConvertAll(parts, p => new CombineInstance { mesh = p }), true, false);
                    worn.boneWeights = parts.SelectMany(p => p.boneWeights).ToArray(); // combining renumbers the bones for each mesh
                    foreach (var p in parts) Gone(p);
                }
            }
            var r = Skin(name, worn);
            r.sharedMaterials = new[] { mat };
            return r;
        }

        /// <summary>a boot's mesh moved to its foot in the bind pose, and hung on the two bones</summary>
        Mesh Booted(Mesh mesh, B shin, B foot)
        {
            var at = body.InverseTransformPoint(this[foot].position); // every bone is unrotated in the bind pose
            var pos = Array.ConvertAll(mesh.vertices, v => v + at);
            mesh.vertices = pos;
            mesh.boneWeights = Array.ConvertAll(pos, p =>
            {
                float up = RigMath.Smooth(AnkleFrom - AnkleOver / 2, AnkleFrom + AnkleOver / 2, p.y);
                return RigMesh.Weights(new[] { ((int)foot, 1 - up), ((int)shin, up) });
            });
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
