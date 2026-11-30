using UnityEngine;

namespace SnowboardAnywhere.Spike.Ride
{
    /// <summary>
    /// A plain chase camera behind the rider, swung round to the direction of travel; a stand-in for the TS chase rig
    /// (world/Camera*.ts) until U-40 and the camera cards.
    /// </summary>
    public sealed class ChaseCamera : MonoBehaviour
    {
        public RideDriver driver;
        public float distance = 7, height = 2.6f, lookAhead = 4, follow = 4, clearance = 1.8f;
        float yaw;
        bool placed;

        void LateUpdate() => Follow(Time.deltaTime);

        /// <summary>move toward the spot behind the rider; dt 0 snaps there</summary>
        public void Follow(float dt)
        {
            var s = driver.sim;
            if (s == null) return; // the driver failed to start and logged why
            var target = driver.rider.position;
            float want = s.speed > 1.5 ? Mathf.Atan2((float)s.vx, (float)s.vy) * Mathf.Rad2Deg : PackFrame.Yaw(s.heading);
            yaw = placed && dt > 0 ? Mathf.LerpAngle(yaw, want, 1 - Mathf.Exp(-follow * dt)) : want;
            placed = true;
            var back = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var pos = target - back * distance + Vector3.up * height;
            // never under the snow on the slope behind the rider
            pos.y = Mathf.Max(pos.y, (float)driver.dem.groundHeight(pos.x, pos.z) + clearance);
            transform.position = pos;
            transform.LookAt(target + back * lookAhead + Vector3.up * 0.8f);
        }
    }
}
