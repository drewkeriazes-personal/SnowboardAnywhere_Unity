using UnityEngine;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// Draws a new yeti for a few frames as a speck in front of the camera, every distance and both heads, while the ride is
    /// still loading: his meshes and textures reach the GPU and the driver builds his shaders then, not on the frame he
    /// appears. Then he is hidden and this goes.
    /// </summary>
    sealed class YetiWarmUp : MonoBehaviour
    {
        const int Frames = 3;
        /// <summary>his size as a speck, and how far ahead of the camera it is (m)</summary>
        const float Speck = 1e-3f, Ahead = 2;

        MonsterView view;
        int drawn;

        public static void Draw(MonsterView view)
        {
            if (!Application.isPlaying)
            {
                view.visible = false;
                return;
            }
            view.ShowAll();
            view.root.localScale = Vector3.one * Speck;
            view.root.gameObject.AddComponent<YetiWarmUp>().view = view;
        }

        /// <summary>a monster needs the view now: whole again, drawn or not</summary>
        public static void End(MonsterView view)
        {
            view.root.localScale = Vector3.one;
            if (view.root.TryGetComponent(out YetiWarmUp warm)) Destroy(warm);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return; // nothing draws him yet
            if (drawn++ < Frames)
            {
                transform.position = cam.transform.position + cam.transform.forward * Ahead;
                return;
            }
            view.visible = false;
            End(view);
        }
    }
}
