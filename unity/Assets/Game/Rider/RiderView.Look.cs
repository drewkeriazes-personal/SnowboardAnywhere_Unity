using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>What the rider wears and rides: the gear, the look's pieces, the outfit's colours and the lens</summary>
    public sealed partial class RiderView
    {
        /// <summary>
        /// The gear the sim rider rides: snowboard or skis, and FEAT-139's regular or goofy (the board turned round; skis have
        /// no stance). A change rebuilds the rig in the same materials and starts the pose afresh, as TS rebuild().
        /// </summary>
        void SetGear(bool g, Discipline d)
        {
            bool rebuild = d != discipline || (g != goofy && d == Discipline.Board);
            goofy = g; discipline = d;
            if (rebuild) Rebuild(Rig.Look);
        }

        /// <summary>
        /// the pieces this rider wears (Settings > Rider > Outfit); the rig is rebuilt only when they change, and a
        /// balaclava's colour alone only paints it
        /// </summary>
        public void SetLook(RiderLook look)
        {
            look ??= RiderLook.Default;
            bool tint = look.FaceTint != faceTint;
            if (tint)
            {
                faceTint = look.FaceTint;
                mats[(int)RiderRig.M.Skin].SetColor("_BaseColor", faceTint is int c ? Rgb(c) : skin);
            }
            if (!Rig.Look.Equals(look)) Rebuild(look);
            else if (tint) Rig.Paint();
        }

        /// <summary>the face's own colour, for when the balaclava comes off, and the tint it has on now</summary>
        readonly Color skin;
        int? faceTint;

        static Color Rgb(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        /// <summary>
        /// a new rig for the gear and `look`, in the same materials, starting afresh (TS rebuild()): the pose from the
        /// table's neutral, the press flat, no tumble (its bind directions were the old bones'), no absorb
        /// </summary>
        void Rebuild(RiderLook look)
        {
            Rig.Destroy();
            RiderRig.PaintBoard(mats, Board ? look : null, plainBoard);
            Rig = new RiderRig(Lean, mats, goofy, discipline, look, shared: shared);
            Blend.Reset(P.neutral);
            ShowFirstPerson();
            ResetPress();
            ResetStance();
            Tumble.Reset();
            Absorb.Reset();
            ResetArms();
            ResetLanding();
            ResetSkate();
            visLive = false;
            clothFresh = true;
        }

        /// <summary>the outfit's colours on this rider (TS RiderView.setOutfit; RiderRig.SetOutfit)</summary>
        public void SetOutfit(string jacket, string pants, string helmet, string board, string gloves)
        {
            RiderRig.SetOutfit(mats, jacket, pants, helmet, board, gloves);
            if (ColorUtility.TryParseHtmlString(board ?? "", out var picked)) plainBoard = picked;
            RiderRig.PaintBoard(mats, Board ? Rig.Look : null, plainBoard);
            Rig.Paint();
        }

        /// <summary>
        /// dressed as one of the gear room's people in his own colours and lens, for a rider who is not the player; built with
        /// <see cref="RiderPerson.Look"/>, this makes no second rig. Past 17 m he is drawn with his far body, as anyone
        /// </summary>
        public void Wear(RiderPerson who)
        {
            var o = who.Outfit;
            SetOutfit(o.Jacket, o.Pants, o.Helmet, o.Board, o.Gloves);
            SetLook(who.Look);
            SetLens(who.Lens);
        }

        /// <summary>the outfit's own board colour, which a plain board and skis take</summary>
        Color plainBoard;

        string lens;

        /// <summary>
        /// The goggles in the lens worn, its colour and its shine as they look from outside (a Lenses id, "auto" resolved; TS
        /// RiderView.setLens). Cheap when it is worn already, so it can be set every frame; a new rig keeps it, since every
        /// body draws its lens in the Goggles material.
        /// </summary>
        public void SetLens(string worn)
        {
            if (worn == lens) return;
            lens = worn;
            var (metallic, smoothness) = Lens.Lenses.Finish(worn);
            var goggles = mats[(int)RiderRig.M.Goggles];
            goggles.SetColor("_BaseColor", Rgb(Lens.Lenses.Swatch(worn)));
            goggles.SetFloat("_Metallic", metallic);
            goggles.SetFloat("_Smoothness", smoothness);
            Rig.Paint();
        }
    }
}
