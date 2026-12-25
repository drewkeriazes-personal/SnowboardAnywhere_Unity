using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The gear with a look of its own: the boards, and the strapless boots with the bindings they step into
    /// (Resources/Gear, from tools/gear_art and tools/rider_model/build_gear.py). A skier wears none of it.
    /// </summary>
    public sealed partial class RiderRig
    {
        const string GearFolder = "Gear/";
        /// <summary>how often the kit's weave repeats over the gear's textures: 5 cm a time, from build_gear.py's texels a metre</summary>
        const float GearTiles = 2048 / 1913f / 0.05f;

        /// <summary>the board's mesh in the file; null for the Original rider's plain strip and for skis</summary>
        readonly string boardMesh;
        /// <summary>the strapless boots are on: the body leaves its own out</summary>
        readonly bool ownBoots;
        readonly List<Material> ownMats = new List<Material>();
        Material gearMat, boardMat;

        /// <summary>half the length of the board ridden, and how much longer that is than the plain one's (m)</summary>
        public float BoardHalf => boardMesh != null && BoardShape.Of(Look.Board) is BoardShape s ? s.Length / 2 : BOARD_HALF;
        public float BoardLonger => BoardHalf - BOARD_HALF;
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
            if (!goofy) return mesh;
            mesh.vertices = Array.ConvertAll(mesh.vertices, v => new Vector3(-v.x, v.y, -v.z));
            mesh.normals = Array.ConvertAll(mesh.normals, n => new Vector3(-n.x, n.y, -n.z));
            mesh.tangents = Array.ConvertAll(mesh.tangents, t => new Vector4(-t.x, t.y, -t.z, t.w));
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// the Board material in what `look`'s board is, or `plain` for the plain one and for skis (no look): the gondola's
        /// rack and the monster draw it plain
        /// </summary>
        public static void PaintBoard(Material[] mats, RiderLook look, Color plain) => mats[(int)M.Board].SetColor("_BaseColor",
            look != null && BoardShape.Of(look.Board) is BoardShape s && ColorUtility.TryParseHtmlString(s.Colour, out var c) ? c : plain);

        /// <summary>the outfit's colours as they are on <see cref="mats"/> now, onto everything drawn over them</summary>
        public void Paint()
        {
            RiderKit.Paint(mats, worn);
            if (boardMat != null && boardMat != mats[(int)M.Board]) RiderKit.PaintBoard(mats, boardMat);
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

        /// <summary>the strapless boots' bindings, one mesh for both feet, or null with the outfit's own boots</summary>
        (Mesh mesh, Material[] mats)? StepIn() => ownBoots ? (GearMesh("StepIn"), new[] { GearMat }) : ((Mesh, Material[])?)null;

        /// <summary>
        /// where a boot gives way from the shin to the foot, the height of its middle and how far it takes (m over the soles' origin):
        /// the modelled rider's own boots and his pants bend there too (rider_parts.py ANKLE_FROM, ANKLE_OVER), so none of them
        /// comes through another when the shin leans
        /// </summary>
        const float AnkleFrom = 0.15f, AnkleOver = 0.12f;

        /// <summary>
        /// the strapless boots, the sole on the foot and the shaft on the shin (each mesh's origin is its foot bone's); none with
        /// the outfit's own
        /// </summary>
        Renderer[] HangBoots()
        {
            if (!ownBoots) return new Renderer[0];
            Renderer One(B shin, B foot, string name)
            {
                var mesh = GearMesh(name);
                var at = body.InverseTransformPoint(this[foot].position); // every bone is unrotated in the bind pose
                var pos = Array.ConvertAll(mesh.vertices, v => v + at);
                mesh.vertices = pos;
                mesh.boneWeights = Array.ConvertAll(pos, p =>
                {
                    float up = RigMath.Smooth(AnkleFrom - AnkleOver / 2, AnkleFrom + AnkleOver / 2, p.y);
                    return RigMesh.Weights(new[] { ((int)foot, 1 - up), ((int)shin, up) });
                });
                mesh.RecalculateBounds();
                var r = Skin(name, mesh);
                r.sharedMaterials = new[] { GearMat };
                return r;
            }
            return new[] { One(B.LeftLeg, B.LeftFoot, "Boot_L"), One(B.RightLeg, B.RightFoot, "Boot_R") };
        }
    }
}
