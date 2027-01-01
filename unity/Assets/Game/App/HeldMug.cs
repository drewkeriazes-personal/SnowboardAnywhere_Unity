using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>A mug in a man's left fist by its handle, held out or brought to his mouth: placed first, and the hand with it.</summary>
    sealed class HeldMug
    {
        /// <summary>out from its middle to the glass (m)</summary>
        public const float Out = GearRoomShell.MugOut * GearRoomShell.PintSize;
        /// <summary>its middle from the bar of its handle, and the way it lies round from the front of his fist (deg)</summary>
        const float Handle = GearRoomShell.MugGrip * GearRoomShell.PintSize, HandleTurn = 25;
        /// <summary>his hand's turn with the mug held out, and at his mouth, where it also tips (deg)</summary>
        const float OutTurn = -35, MouthTurn = 52, MouthTip = -40;

        readonly LocalView _view;
        readonly Transform _mug;

        public HeldMug(LocalView view, Transform mug)
        {
            (_view, _mug) = (view, mug);
            var out_ = Quaternion.Euler(0, HandleTurn, 0);
            mug.SetParent(view.LeftGrip, false);
            mug.localRotation = out_ * Quaternion.Euler(0, -90, 0);
            mug.localPosition = out_ * new Vector3(0, 0, Handle);
        }

        /// <summary>its middle (world)</summary>
        public Vector3 At => _mug.position;

        static Vector3 HandleWay => Quaternion.Euler(0, HandleTurn, 0) * Vector3.forward;

        /// <param name="to">where its middle is held out to (world)</param>
        /// <param name="raise">0..1 from where he rests it to there</param>
        /// <param name="sip">0..1 to his mouth, over both</param>
        public void Hold(Vector3 to, float raise, float sip)
        {
            var root = _view.Root;
            var outTurn = Quaternion.Euler(0, OutTurn, 0);
            var out_ = to - root.rotation * (outTurn * (HandleWay * Handle));
            // the near rim to his lip, whichever way his head is turned
            var tipped = Quaternion.Euler(0, _view.HeadYaw, 0) * Quaternion.Euler(MouthTip, 0, 0);
            var mouthTurn = tipped * Quaternion.Euler(0, MouthTurn, 0);
            var lip = _view.Head(0, -0.073f, 0.022f);
            var atMouth = lip - root.rotation * (tipped * new Vector3(0, GearRoomShell.MugRim * GearRoomShell.PintSize, -Out)
                + mouthTurn * (HandleWay * Handle));
            var grip = Vector3.Lerp(Vector3.Lerp(root.TransformPoint(_view.RestGrip(true)), out_, raise), atMouth, sip);
            _view.Reach(true, grip, Quaternion.Slerp(Quaternion.Slerp(Quaternion.identity, outTurn, raise), mouthTurn, sip), 0.5f * sip);
        }
    }
}
