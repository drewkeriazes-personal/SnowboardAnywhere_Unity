using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The textured rider's materials (Resources/RiderKit.mat, RiderKit.hlsl): one per slot over the rig's own, on the model's
    /// one texture set, with that slot's colour as the tint and the gloves' as the accent on every piece. The rig's plain
    /// materials stay the outfit's record and still draw what is built in code (the poles, the Original's board).
    /// </summary>
    public static class RiderKit
    {
        public const string Template = "RiderKit";
        /// <summary>
        /// the darkest and lightest a tint goes (linear): under the first, folds and seams have nothing left to be darker
        /// than; over the second they burn out in the sun. A black outfit is charcoal black, a white one snow's own white
        /// </summary>
        public const float Darkest = 0.022f, Lightest = 0.8f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Metallic = Shader.PropertyToID("_Metallic"),
            Smoothness = Shader.PropertyToID("_Smoothness"),
            Accent = Shader.PropertyToID("_SpecColor"), Indoors = Shader.PropertyToID("_ClearCoatMask");

        /// <summary>
        /// the kit over a rig's materials, or those themselves for a body drawn in a look of its own (a ghost, the menu's
        /// riders). Plain ones are a rider indoors or in the menu, who takes none of the ride's wind and snow
        /// </summary>
        public static Material[] Over(Material[] mats)
        {
            if (!Textured(mats, out bool outdoors)) return mats;
            var template = Resources.Load<Material>(Template);
            var kit = Array.ConvertAll(mats, m =>
            {
                var k = new Material(template) { name = m.name + " kit" };
                k.SetFloat(Indoors, outdoors ? 0 : 1);
                return k;
            });
            Paint(mats, kit);
            return kit;
        }

        /// <summary>whether a body in these materials takes textures (a ghost does not), and whether it is out in the wind and snow</summary>
        static bool Textured(Material[] mats, out bool outdoors)
        {
            string shader = mats[0].shader.name;
            outdoors = shader == RiderRig.SNOW_SHADER;
            return outdoors || shader == RiderRig.PLAIN_SHADER;
        }

        /// <summary>
        /// a material in the kit's shader for gear with a picture of its own, the caller's to destroy; null where
        /// <see cref="Over"/> would leave a body plain
        /// </summary>
        public static Material Gear(Material[] mats, Texture colour, Texture normal, Texture mask, float tiles = 1)
        {
            if (!Textured(mats, out bool outdoors)) return null;
            var k = new Material(Resources.Load<Material>(Template)) { name = colour.name };
            Retexture(k, colour, normal, mask, tiles);
            k.SetFloat(Metallic, 0);
            k.SetFloat(Indoors, outdoors ? 0 : 1);
            return k;
        }

        /// <summary>another texture set on a kit material, the weave repeating `tiles` times across it</summary>
        public static void Retexture(Material kit, Texture colour, Texture normal, Texture mask, float tiles)
        {
            kit.SetTexture("_BaseMap", colour);
            kit.SetTexture("_BumpMap", normal);
            kit.SetTexture("_MetallicGlossMap", mask);
            kit.SetTextureScale("_DetailAlbedoMap", new Vector2(tiles, tiles));
        }

        /// <summary>the outfit's board colour and its accent onto a board's own material</summary>
        public static void PaintBoard(Material[] mats, Material board)
        {
            board.SetColor(BaseColor, Worn(mats[(int)RiderRig.M.Board].GetColor(BaseColor)));
            board.SetColor(Accent, Worn(mats[(int)RiderRig.M.Gloves].GetColor(BaseColor)));
        }

        /// <summary>the boots' colour and the jacket's, as their trim, onto the ski boots' own material</summary>
        public static void PaintSkiBoots(Material[] mats, Material boots)
        {
            boots.SetColor(BaseColor, Worn(mats[(int)RiderRig.M.Boots].GetColor(BaseColor)));
            boots.SetColor(Accent, Worn(mats[(int)RiderRig.M.Jacket].GetColor(BaseColor)));
        }

        /// <summary>
        /// the outfit's colours and the lens's shine as they are on `mats` now, onto the kit; the lens is no cloth, so it takes
        /// its colour exactly
        /// </summary>
        public static void Paint(Material[] mats, Material[] kit)
        {
            if (kit == mats) return;
            var accent = Worn(mats[(int)RiderRig.M.Gloves].GetColor(BaseColor));
            for (int i = 0; i < kit.Length; i++)
            {
                var picked = mats[i].GetColor(BaseColor);
                kit[i].SetColor(BaseColor, i == (int)RiderRig.M.Goggles ? picked : Worn(picked));
                kit[i].SetFloat(Metallic, mats[i].GetFloat(Metallic));
                kit[i].SetFloat(Smoothness, mats[i].GetFloat(Smoothness));
                kit[i].SetColor(Accent, accent);
            }
        }

        /// <summary>a picked colour as cloth of it: kept off pure black and pure white (<see cref="Darkest"/>)</summary>
        public static Color Worn(Color picked)
        {
            var c = picked.linear;
            for (int i = 0; i < 3; i++) c[i] = Mathf.Clamp(c[i], Darkest, Lightest);
            return c.gamma;
        }
    }
}
