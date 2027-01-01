using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The local in the gear room, at whichever of his scenes this visit found: a beer with the yeti, his desk, or the bench. He
    /// is made with the room and goes with it. His model is posed for its scene, so this only breathes, looks and moves his hands;
    /// what they hold is placed first and the hand brought to it.
    /// </summary>
    sealed class GearLocal
    {
        /// <summary>the yeti's mug and his, out from the middle to where they touch (m)</summary>
        const float YetiMug = 0.158f * GearYeti.Size, OwnMug = 0.158f * GearRoomShell.PintSize;
        /// <summary>his mug's middle from the bar of its handle, and the way it lies round from the front of his fist (deg)</summary>
        const float Handle = 0.245f * GearRoomShell.PintSize, HandleTurn = 25;
        /// <summary>his hand's turn with the mug held out, and at his mouth, where it also tips (deg)</summary>
        const float OutTurn = -50, MouthTurn = 48, MouthTip = -38;
        /// <summary>m each way: a stroke of the iron, and where its middle is from where he works; deg: a turn of the driver</summary>
        const float StrokeHalf = 0.20f, StrokeMid = 0.10f, DriverTurn = 32;

        readonly Transform _room, _pint, _tool;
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
            (_room, _scene, _pint, _tool, _mix) = (room, scene, shell.Pint, shell.Tool, mix);
            _view = new LocalView(room, scene);
            var spot = LocalSpot.Of(scene);
            _view.Root.localPosition = spot.At;
            _view.Root.localRotation = spot.Turn;
            Manners = new LocalManners(scene, seed);
            _random = new System.Random(seed);
            if (_pint == null) return;
            Toast = new Toast(seed);
            var out_ = Quaternion.Euler(0, HandleTurn, 0);
            _pint.SetParent(_view.LeftGrip, false);
            _pint.localRotation = out_ * Quaternion.Euler(0, -90, 0);
            _pint.localPosition = out_ * new Vector3(0, 0, Handle);
        }

        /// <summary>what he is doing just now</summary>
        public LocalManners Manners { get; }
        /// <summary>the toast he shares with the yeti (null but in Cheers)</summary>
        public Toast Toast { get; }
        /// <summary>his eyes (world)</summary>
        public Vector3 Head => _view.Eyes;
        /// <summary>drawn: off only to measure what he costs</summary>
        public bool Visible { set => _view.Visible = value; }

        /// <summary>where the mugs touch: between the two seats, nearer the yeti, whose arm is the longer</summary>
        static Vector3 Touch => GearRoomShell.Seat + new Vector3(-0.72f, 1.15f, -0.33f);
        static Vector3 Across => Vector3.ProjectOnPlane(GearRoomShell.Seat - LocalSpot.Of(LocalScene.Cheers).At, Vector3.up).normalized;
        /// <summary>the middle of the yeti's mug as they touch (world)</summary>
        public Vector3 YetiMeets => _room.TransformPoint(Touch + Across * YetiMug);

        public void Notice() => Manners.Notice();

        /// <param name="still">Reduce motion: he only breathes and blinks</param>
        /// <param name="rider">the rider's head (world)</param>
        public void Frame(float dt, bool still, Vector3 rider, GearYeti yeti)
        {
            _time += dt;
            if (still) Manners.Eyes(dt);
            else
            {
                Manners.Held = Toast != null && Toast.On;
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
            else Tune(still, rider);
            _view.Blink(Manners.Blink);
        }

        Vector3 World(Vector3 own) => _view.Root.TransformPoint(own);

        // ---------------------------------------------------------------- with the yeti

        void Drink(Vector3 rider, GearYeti yeti)
        {
            float raise = Toast.Raise, sip = Mathf.Max(Toast.Sip, Manners.Sip);
            _view.Turn("Spine", -3 * sip, 0, 0);
            _view.Turn("Spine1", 0, 12 * raise, 0);
            _view.Turn("Head", -9 * sip, 0, 0);
            // the fire holds his eye, and the company
            var fire = _room.TransformPoint(GearRoomShell.Fire);
            float drift = 0.5f + 0.5f * Mathf.Sin(_time * 0.23f);
            var to = Vector3.Lerp(Vector3.Lerp(fire, yeti.Head, drift), yeti.Head, Toast.Look);
            float w = Mathf.Max(0.55f * (1 - sip), Toast.Look);
            _view.LookAt(Vector3.Lerp(to, rider, Manners.Glance), Mathf.Max(w, Manners.Glance));

            var outTurn = Quaternion.Euler(0, OutTurn, 0);
            var met = _room.TransformPoint(Touch - Across * OwnMug);
            var out_ = met - _view.Root.rotation * (outTurn * (HandleWay * Handle));
            // the rim to his lip
            var mouthTurn = Quaternion.Euler(MouthTip, 0, 0) * Quaternion.Euler(0, MouthTurn, 0);
            var lip = _view.Eyes + _view.Root.TransformDirection(0, -0.072f, 0.012f);
            var atMouth = lip - _view.Root.rotation * (Quaternion.Euler(MouthTip, 0, 0) * new Vector3(0, 0.058f, -0.052f))
                - _view.Root.rotation * (mouthTurn * (HandleWay * Handle));
            var grip = Vector3.Lerp(Vector3.Lerp(World(_view.RestGrip(true)), out_, raise), atMouth, sip);
            _view.Reach(true, grip, Quaternion.Slerp(Quaternion.Slerp(Quaternion.identity, outTurn, raise), mouthTurn, sip));
            _view.Reach(false, World(_view.RestGrip(false)), Quaternion.identity);
        }

        static Vector3 HandleWay => Quaternion.Euler(0, HandleTurn, 0) * Vector3.forward;

        // ---------------------------------------------------------------- at the desk

        void Work(float dt, bool still, Vector3 rider)
        {
            float lean = Manners.Leaning, typing = still ? 0 : Manners.Typing, mousing = still ? 0 : Manners.Mousing;
            _view.Turn("Spine", -5 * lean, 0, 0);
            _view.Turn("Spine1", -4 * lean, 0, 0);
            var screen = Vector3.Lerp(_room.TransformPoint(GearRoomShell.MenuScreen), _room.TransformPoint(GearRoomShell.MountainScreen), Mathf.Clamp01(1.4f * lean));
            _view.LookAt(Vector3.Lerp(screen, rider, Manners.Glance), Mathf.Lerp(0.7f, 1, Manners.Glance));

            Vector3 left = _view.RestGrip(true), right = _view.RestGrip(false);
            right += Vector3.Lerp(Vector3.zero, new Vector3(-0.155f, 0.022f, 0.012f), typing);
            right += mousing * new Vector3(0.022f * Mathf.Sin(_time * 2.1f) + 0.01f * Mathf.Sin(_time * 5.3f), 0, 0.018f * Mathf.Sin(_time * 1.7f + 1));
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
                _nextKey = _random.NextDouble() < 0.16 ? 0.35f + 0.3f * (float)_random.NextDouble() : 0.085f + 0.08f * (float)_random.NextDouble();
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
            _view.LookAt(Vector3.Lerp(_room.TransformPoint(at), rider, Manners.Glance), Mathf.Lerp(0.8f, 1, Manners.Glance));
            _view.Reach(false, _tool.TransformPoint(0, GearRoomShell.ToolGrip, 0), Quaternion.Euler(0, turn, 0));
            _view.Reach(true, World(_view.RestGrip(true)), Quaternion.identity);
            // heard as it sets off either way
            if (!still && lifted < 0.3f && Mathf.Abs(stroke) > 0.985f && Mathf.Abs(_wasStroke) <= 0.985f && waxing) _mix.Scrape();
            _wasStroke = stroke;
        }

        public void Destroy() => _view.Destroy();
    }
}
