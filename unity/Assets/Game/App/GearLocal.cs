using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The local in the gear room, at whichever of his scenes this visit found: a beer with the yeti, his desk, a game on the
    /// floor, or the bench. He is made with the room and goes with it. His model is posed for its scene, so this only breathes,
    /// looks and moves his hands; what they hold is placed first and the hand brought to it.
    /// </summary>
    sealed class GearLocal
    {
        /// <summary>the yeti's mug, out from its middle to where they touch (m)</summary>
        const float YetiMug = GearRoomShell.MugOut * GearYeti.Size;
        /// <summary>m each way: a stroke of the iron, and where its middle is from where he works; deg: a turn of the driver</summary>
        const float StrokeHalf = 0.20f, StrokeMid = 0.10f, DriverTurn = 32;

        readonly Transform _room, _tool;
        readonly HeldMug _mug;
        bool _here = true;
        readonly HeldPad _pad;
        readonly Toast _toast;
        readonly LocalScene _scene;
        readonly LocalView _view;
        readonly RoomMix _mix;
        readonly System.Random _random;
        readonly float[] _keys = new float[FingerNames.Length];
        static readonly string[] FingerNames = { "Index", "Middle", "Ring", "Pinky" };
        float _time, _nextKey, _wasStroke;
        bool _leftKeys;

        public GearLocal(Transform room, LocalScene scene, GearRoomShell shell, RoomMix mix, int seed)
        {
            (_room, _scene, _tool, _mix) = (room, scene, shell.Tool, mix);
            _view = new LocalView(room, LocalModel.Of(scene));
            var spot = LocalSpot.Of(scene);
            _view.Root.localPosition = spot.At;
            _view.Root.localRotation = spot.Turn;
            Manners = new LocalManners(scene, seed);
            _random = new System.Random(seed);
            if (scene == LocalScene.Game) _pad = new HeldPad(_view, shell.Pads[1], seed);
            if (shell.Pint == null) return;
            _toast = new Toast(seed);
            _mug = new HeldMug(_view, shell.Pint);
        }

        /// <summary>what he is doing just now</summary>
        public LocalManners Manners { get; }
        /// <summary>the toast he shares with the yeti (null but in Cheers)</summary>
        public Toast Toast => _here ? _toast : null;
        /// <summary>his eyes (world)</summary>
        public Vector3 Head => _here ? _view.Eyes : _room.TransformPoint(GearRoomShell.Fire); // nobody looks at an empty stool
        /// <summary>drawn: off only to measure what he costs</summary>
        public bool Visible { set => _view.Visible = value; }

        /// <summary>where the mugs touch: out in front between the two seats, as far as a man's arm goes</summary>
        static Vector3 Touch => GearRoomShell.Seat + new Vector3(-0.81f, 1.09f, -0.49f);
        static Vector3 Across => Vector3.ProjectOnPlane(GearRoomShell.Seat - LocalSpot.Of(LocalScene.Cheers).At, Vector3.up).normalized;
        /// <summary>the middle of the yeti's mug as they touch (world)</summary>
        public Vector3 YetiMeets => _room.TransformPoint(Touch + Across * YetiMug);

        Vector3 Meets => _room.TransformPoint(Touch - Across * HeldMug.Out);

        /// <summary>between the two mugs' middles as they touch (m), and as they are</summary>
        public static float Touching => YetiMug + HeldMug.Out;
        public float Apart(GearYeti yeti) => Vector3.Distance(_mug.At, yeti.Mug);
        /// <summary>how far short of the meeting his mug stops, and the yeti's (m)</summary>
        public (float His, float Yetis) Short(GearYeti yeti) => (Vector3.Distance(_mug.At, Meets), Vector3.Distance(yeti.Mug, YetiMeets));

        /// <summary>the turn he asks of the game, -1 left to 1 right (0 but at it)</summary>
        public float Steers => _pad?.Turn ?? 0;

        public void Notice() => Manners.Notice();

        /// <summary>he is in the room: not while you ride as him</summary>
        public bool Here
        {
            set
            {
                _here = Visible = value;
                if (_tool != null) _tool.gameObject.SetActive(value);
                _pad?.Show(value);
            }
        }

        /// <param name="still">Reduce motion: he only breathes and blinks</param>
        /// <param name="rider">the rider's head (world), or you when he is at the game with his back to them</param>
        public void Frame(float dt, bool still, Vector3 rider, GearYeti yeti)
        {
            if (!_here) return; // none of his sounds either
            _time += dt;
            if (still) Manners.Eyes(dt);
            else
            {
                Manners.Held = Toast != null && Toast.On;
                Manners.Pleased = Toast != null ? Mathf.Max(Toast.Look, Toast.Raise) : _pad?.Pleased ?? 0;
                Manners.Frame(dt);
                Toast?.Frame(dt, Manners.Free && yeti.Free);
                if (Toast != null && Toast.Clinked) _mix.Clink();
            }
            _view.Rest();
            float breath = Mathf.Sin(_time * 1.45f);
            _view.Turn("Spine1", -0.5f * breath, 0, 0);
            _view.Turn("Neck", 0.35f * breath, 0, 0);
            if (_scene == LocalScene.Cheers) Drink(rider, yeti);
            else if (_scene == LocalScene.Desk) Work(dt, still, rider);
            else if (_scene == LocalScene.Game)
            {
                _view.LookAt(Vector3.Lerp(_room.TransformPoint(GearRoomShell.GameScreen), rider, Manners.Glance),
                    Mathf.Lerp(0.8f, 1, Manners.Glance));
                _pad.Hold(dt, still);
            }
            else Tune(still, rider);
            _view.Face(Manners.Smile, Manners.Brows, Manners.Blink);
        }

        Vector3 World(Vector3 own) => _view.Root.TransformPoint(own);

        // ---------------------------------------------------------------- with the yeti

        void Drink(Vector3 rider, GearYeti yeti)
        {
            float raise = Toast.Raise, sip = Mathf.Max(Toast.Sip, Manners.Sip);
            _view.Turn("Spine", 9 * raise - 3 * sip, 0, 0);
            _view.Turn("Spine1", 0, 12 * raise, 0);
            _view.Turn("Head", -9 * sip, 0, 0);
            // the fire holds his eye, and the company
            var fire = _room.TransformPoint(GearRoomShell.Fire);
            float drift = 0.5f + 0.5f * Mathf.Sin(_time * 0.23f);
            var to = Vector3.Lerp(Vector3.Lerp(fire, yeti.Head, drift), yeti.Head, Toast.Look);
            float w = Mathf.Max(0.55f, Toast.Look) * (1 - 0.8f * sip);
            _view.LookAt(Vector3.Lerp(to, rider, Manners.Glance), Mathf.Max(w, Manners.Glance));

            _mug.Hold(Meets, raise, sip);
            _view.Reach(false, World(_view.RestGrip(false)), Quaternion.identity);
        }

        // ---------------------------------------------------------------- at the desk

        void Work(float dt, bool still, Vector3 rider)
        {
            float lean = Manners.Leaning, typing = still ? 0 : Manners.Typing, mousing = still ? 0 : Manners.Mousing;
            _view.Turn("Spine", -5 * lean, 0, 0);
            _view.Turn("Spine1", -4 * lean, 0, 0);
            var screen = Vector3.Lerp(_room.TransformPoint(GearRoomShell.MenuScreen), _room.TransformPoint(GearRoomShell.MountainScreen),
                Mathf.Clamp01(1.4f * lean));
            _view.LookAt(Vector3.Lerp(screen, rider, Manners.Glance), Mathf.Lerp(0.7f, 1, Manners.Glance));

            Vector3 left = _view.RestGrip(true), right = _view.RestGrip(false);
            right += Vector3.Lerp(Vector3.zero, new Vector3(-0.155f, 0.022f, 0.012f), typing);
            right += mousing * new Vector3(0.022f * Mathf.Sin(_time * 2.1f) + 0.01f * Mathf.Sin(_time * 5.3f), 0, 0.018f
                * Mathf.Sin(_time * 1.7f + 1));
            left.x += typing * 0.012f * Mathf.Sin(_time * 1.3f);
            _view.Reach(true, World(left), Quaternion.identity);
            _view.Reach(false, World(right), Quaternion.Euler(0, -14 * typing, 0));
            Type(dt, typing);
        }

        /// <summary>a finger at a time, in bursts with a breath between words</summary>
        void Type(float dt, float typing)
        {
            _nextKey -= dt;
            if (_nextKey <= 0 && typing > 0.8f)
            {
                _leftKeys = _random.NextDouble() < 0.35 ? _leftKeys : !_leftKeys;
                int f = _random.Next(FingerNames.Length);
                _keys[f] = 1;
                _nextKey = _random.NextDouble() < 0.16 ? 0.35f + 0.3f * (float)_random.NextDouble() : 0.085f + 0.08f
                    * (float)_random.NextDouble();
                _mix.Key();
            }
            for (int f = 0; f < _keys.Length; f++)
            {
                _keys[f] = Mathf.Max(0, _keys[f] - dt / 0.11f);
                if (_keys[f] > 0) _view.Press(_leftKeys, FingerNames[f], 15 * Mathf.Sin(Mathf.PI * _keys[f]));
            }
        }

        // ---------------------------------------------------------------- at the bench

        void Tune(bool still, Vector3 rider)
        {
            float stroke = still ? 0 : Manners.Stroke, lifted = still ? 0 : Manners.Lifted;
            bool waxing = _scene == LocalScene.Wax;
            var spot = LocalSpot.Of(_scene);
            var at = GearRoomShell.BenchWork + Vector3.up * (waxing ? 0.06f * lifted : 0.0105f + 0.03f * lifted);
            if (waxing) at += spot.D(StrokeMid + StrokeHalf * stroke, 0, -0.03f * lifted);
            else at += spot.D(0.02f, 0, 0.02f); // on one of the disc's screws
            float turn = waxing ? 0 : DriverTurn * stroke;
            _tool.localPosition = at;
            _tool.localRotation = spot.Turn * Quaternion.Euler(waxing ? 10 * lifted : 0, 90 + turn, 0);

            _view.Turn("Spine", 0, waxing ? 4 * stroke : 0, 0);
            _view.Turn("Spine", 2.5f * (1 - lifted) - 3 * lifted, 0, 0);
            // he looks up at the mountain while the tool is off the board
            var outside = _room.TransformPoint(spot.P(0.4f, 1.75f, 6));
            var to = Vector3.Lerp(_room.TransformPoint(at), outside, lifted);
            _view.LookAt(Vector3.Lerp(to, rider, Manners.Glance), Mathf.Lerp(0.8f, 1, Manners.Glance));
            _view.Reach(false, _tool.TransformPoint(0, GearRoomShell.ToolGrip, 0), Quaternion.Euler(0, turn, 0));
            _view.Reach(true, World(_view.RestGrip(true)), Quaternion.identity);
            // heard as it sets off either way
            if (!still && lifted < 0.3f && Mathf.Abs(stroke) > 0.985f && Mathf.Abs(_wasStroke) <= 0.985f && waxing) _mix.Scrape();
            _wasStroke = stroke;
        }

        public void Destroy() => _view.Destroy();
    }
}
