using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>A shot of the tour: the camera drifts from one view to the other for so long (s).</summary>
    public readonly struct GearTake
    {
        public readonly string Name;
        public readonly CameraView From, To;
        public readonly float Seconds;
        public GearTake(string name, float seconds, CameraView from, CameraView to) => (Name, Seconds, From, To) = (name, seconds, from, to);
        public CameraView At(float along) => CameraView.Between(From, To, along);
    }

    /// <summary>
    /// Where the gear room's camera stands: its stops, the detail each visit opens on, and the tour. In the room's metres (x right,
    /// y up, z toward the window). The menu covers the left quarter of a stop and the board's card the right fifth; the tour has
    /// the whole picture.
    /// </summary>
    public static class GearShots
    {
        /// <summary>where the rider stands, and aside with the local and the yeti at their beer, or he would hide their mugs</summary>
        public const float StandZ = 0.45f, StandsAt = 0.25f, StandsAside = -0.52f;
        /// <summary>the ways he faces (rad, 0 to the window): a little to the left of the picture, more, hardly, and out of the
        /// window in his goggles</summary>
        const float FacingLens = 3.3f, FacingRight = 3.5f, FacingLeft = 3.15f, FacingWindow = 2 * Mathf.PI - 1.25f;

        public static float StandX(LocalScene scene) => scene == LocalScene.Cheers ? StandsAside : StandsAt;

        /// <summary>the shot of a stop, and the way he faces in it; on skis there is no board on the stand and its stop is his</summary>
        public static (CameraView View, float Facing) Stop(GearStop stop, GearPart part, LocalScene scene, bool skis)
        {
            // low before the board, the rack and whoever plays beyond it
            if (stop == GearStop.Board && !skis)
                return (See(GearRoomShell.Stand, V(-1.75f, 0.5f, -0.6f), V(0, 0.88f, 0.02f), 54), FacingLeft);
            float aside = StandX(scene) - StandsAt;
            if (stop == GearStop.Goggles)
                return (new CameraView(-0.65f, 1.62f, -1, -0.38f, 1.55f, 1.5f, 42).Moved(aside, 0), FacingWindow);
            if (stop != GearStop.Outfit) return Whole(scene);
            var (view, facing) = Close(part);
            return (view.Moved(aside, 0), facing);
        }

        /// <summary>all of him from a little below, from the side that keeps what the local is at in the picture beside him</summary>
        static (CameraView, float) Whole(LocalScene scene) => scene switch
        {
            LocalScene.Cheers => (new CameraView(0.3f, 0.88f, -2.55f, -0.18f, 1.05f, 0.5f, 46), FacingLeft),
            LocalScene.Desk => (new CameraView(0.7f, 0.95f, -2.9f, -1, 1.02f, 0.45f, 50), FacingLens),
            // the edge of the board on its stand is near the lens
            LocalScene.Game => (new CameraView(0.85f, 0.8f, -2.85f, 0.22f, 1.05f, 0.45f, 46), FacingLens),
            _ => (new CameraView(-0.6f, 0.85f, -2.75f, -0.15f, 1.05f, 1.5f, 46), FacingRight),
        };

        /// <summary>each piece from its own best side: his left for his face, his jacket and his free hand, and for his boots the
        /// floor, with the fire behind</summary>
        static (CameraView, float) Close(GearPart part) => part switch
        {
            GearPart.Head => (new CameraView(0.7f, 1.52f, -0.7f, -0.05f, 1.58f, 0.45f, 34), FacingRight),
            GearPart.Hands => (new CameraView(0.9f, 0.85f, -0.6f, 0.35f, 0.9f, 0.42f, 36), FacingLeft),
            GearPart.Legs => (new CameraView(-0.5f, 0.3f, -1.1f, 0.05f, 0.5f, 0.45f, 44), FacingLeft),
            _ => (new CameraView(0.8f, 1.12f, -1.15f, 0, 1.27f, 0.45f, 42), FacingLens),
        };

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>from and to places given from what the shot is of</summary>
        static CameraView See(Vector3 of, Vector3 eye, Vector3 look, float fov) => new CameraView(of.x + eye.x, of.y + eye.y, of.z + eye.z,
            of.x + look.x, of.y + look.y, of.z + look.z, fov);

        static Vector3 Desk => LocalSpot.Of(LocalScene.Desk).At;
        static Vector3 Bench => LocalSpot.Of(LocalScene.Wax).At;
        static Vector3 Beer => GearRoomShell.Seat;
        static Vector3 Television => LocalSpot.Television.At;

        /// <summary>the detail this visit opens on, and what the camera is drawn by on its way from there to the first stop</summary>
        static (CameraView From, Vector3 By) Arrival(LocalScene scene) => scene switch
        {
            // between the two mugs
            LocalScene.Cheers => (See(Beer, V(-0.9f, 1.25f, -1.6f), V(-0.7f, 1.03f, -0.15f), 48), Beer + V(-0.66f, 1.3f, -3.25f)),
            // over his shoulder at the code he is writing
            LocalScene.Desk => (See(Desk, V(-0.1f, 1.42f, -0.33f), V(0.8f, 1.08f, 0.03f), 40), Desk + V(0.25f, 1.7f, -2.35f)),
            // on the floor behind the two of them, and out over their heads
            LocalScene.Game => (See(Television, V(-0.01f, 0.5f, 0.85f), V(0, 0.56f, -0.8f), 50), Television + V(-0.3f, 2.2f, 0.5f)),
            // along the board and past his tool to the mountain
            _ => (See(Bench, V(0.77f, 1.2f, 0.04f), V(-0.13f, 1.08f, 0.74f), 42), Bench + V(-0.28f, 1.5f, -1.8f)),
        };

        /// <summary>the way in to the first stop, 0..1 along it</summary>
        public static CameraView WayIn(LocalScene scene, in CameraView stop, float along)
        {
            var (from, by) = Arrival(scene);
            return CameraView.Past(from, (by.x, by.y, by.z), stop, along);
        }

        /// <summary>the tour of a visit, its own scene first; the shot of the toast waits for the mugs to go up</summary>
        public static GearTake[] Tour(LocalScene scene) => scene switch
        {
            LocalScene.Cheers => new[] { Toast, Friend, Fire, Rafters, Rack, Speaker },
            LocalScene.Desk => new[] { Code, Speaker, Hero, Fire, Corner, Friend },
            LocalScene.Game => new[] { Pads, Friend, Side, Fire, Rafters, Rack },
            _ => new[] { Work, Speaker, Outside, Fire, Rafters, Friend },
        };

        public const string Clink = "clink";

        static GearTake Toast => new GearTake(Clink, 8, See(Beer, V(-1.06f, 1.3f, -1.95f), V(-0.76f, 1.08f, -0.35f), 46),
            See(Beer, V(-0.98f, 1.26f, -1.72f), V(-0.74f, 1.06f, -0.3f), 46));
        /// <summary>the record turns in front, and he nods behind it</summary>
        static GearTake Friend => new GearTake("friend", 7, See(LocalSpot.Bar.At, V(0.95f, 1.27f, -1.2f), V(0.1f, 1.27f, -0.32f), 41),
            See(LocalSpot.Bar.At, V(0.78f, 1.32f, -1.02f), V(0.1f, 1.29f, -0.32f), 41));
        static GearTake Speaker => new GearTake("speaker", 7, See(LocalSpot.Bar.At, V(0.56f, 0.7f, -1.2f), V(0.06f, 1.05f, -0.12f), 48),
            See(LocalSpot.Bar.At, V(0.4f, 0.86f, -1.22f), V(0.06f, 1.12f, -0.12f), 48));
        static GearTake Fire => new GearTake("fire", 6, See(GearRoomShell.Fire, V(-1.2f, -0.18f, -1.07f), V(0, 0.02f, 0), 40),
            See(GearRoomShell.Fire, V(-1, -0.12f, -0.8f), V(0, 0, 0), 40));
        /// <summary>down past the fern</summary>
        static GearTake Rafters => new GearTake("rafters", 9, new CameraView(-2, 2.75f, -0.1f, 0.3f, 0.7f, 1.2f, 50),
            new CameraView(-1.9f, 2.15f, -0.6f, 0.2f, 0.85f, 1.1f, 50));
        /// <summary>the whole room from over his desk</summary>
        static GearTake Corner => new GearTake("corner", 9, new CameraView(-2.3f, 2.38f, -2.1f, 0.1f, 0.7f, 1.4f, 48),
            new CameraView(-1.95f, 2.2f, -1.75f, 0.1f, 0.75f, 1.4f, 48));
        static GearTake Rack => new GearTake("rack", 7, See(Television, V(0.05f, 1.15f, 1.65f), V(0.8f, 1, -0.3f), 46),
            See(Television, V(0.15f, 1.05f, 1.35f), V(0.8f, 0.9f, -0.4f), 46));
        static GearTake Hero => new GearTake("hero", 7, new CameraView(1.3f, 0.22f, -2.3f, 0.3f, 1.12f, 0.45f, 46),
            new CameraView(1, 0.3f, -2.15f, 0.3f, 1.15f, 0.45f, 46));
        /// <summary>both of his screens, past his hands</summary>
        static GearTake Code => new GearTake("code", 8, See(Desk, V(0.15f, 1.34f, -0.67f), V(0.78f, 1.06f, 0.15f), 44),
            See(Desk, V(0.27f, 1.26f, -0.59f), V(0.78f, 1.08f, 0.12f), 44));
        /// <summary>the two of them from over the television, and from beside it</summary>
        static GearTake Pads => new GearTake("pads", 7, See(Television, V(0, 1.25f, -0.78f), V(0, 0.3f, 0), 60),
            See(Television, V(0, 1.08f, -0.74f), V(0, 0.36f, 0), 60));
        static GearTake Side => new GearTake("side", 7, See(Television, V(0.75f, 0.62f, -0.65f), V(-0.7f, 0.62f, 0.2f), 60),
            See(Television, V(0.68f, 0.74f, -0.66f), V(-0.7f, 0.64f, 0.2f), 60));
        /// <summary>from the window's end of the bench, with the bar beyond</summary>
        static GearTake Work => new GearTake("work", 8, See(Bench, V(0.72f, 1.2f, 0.67f), V(-0.48f, 1.12f, 0.24f), 50),
            See(Bench, V(0.6f, 1.26f, 0.69f), V(-0.48f, 1.12f, 0.24f), 50));
        static GearTake Outside => new GearTake("outside", 8, See(Bench, V(-0.08f, 1.55f, -1.35f), V(0.07f, 1.15f, 1), 44),
            See(Bench, V(-0.03f, 1.5f, -1), V(0.07f, 1.17f, 1), 44));
    }
}
