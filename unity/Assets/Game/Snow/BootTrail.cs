using System;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// FEAT-067 (U-51): the rider's bootprints on a ride: <see cref="FootSteps"/> finds where the boots come down (walking,
    /// and stepping off the board when unstrapping) and <see cref="Bootprints"/> presses them into the snow and the
    /// deformation target. TS Session wires riderView.onPlant to bootprints.add: the rider view steps <see cref="steps"/>
    /// (RiderView.Steps), so the drawn boots stand on the prints; this only presses and fills them (SnowTrail.Frame).
    /// </summary>
    public sealed class BootTrail : IDisposable
    {
        public readonly FootSteps steps;
        public readonly Bootprints prints;
        readonly SnowDeform deform;

        public BootTrail(DemGround ground, Shader shader, Shader stampShader, SnowDeform deform, Transform parent = null)
        {
            this.deform = deform;
            prints = new Bootprints(ground, shader, stampShader, parent);
            steps = new FootSteps((x, y) => ground.groundHeight(x, y)) { onPlant = prints.Add };
            deform?.sources.Add(prints);
        }

        /// <summary>the gait stepped on the render pose, where no rider view steps it (the tools)</summary>
        public void StepAlone(Rider r, float dt)
        {
            r.ApplyRenderPose();
            try { steps.Update(r, dt); }
            finally { r.RestoreSimPose(); }
        }

        /// <summary>per frame; `fillRate` the tracks' (FEAT-107)</summary>
        public void Update(float dt, float fillRate)
        {
            prints.fillRate = fillRate;
            prints.Update(dt);
        }

        public void Dispose()
        {
            deform?.sources.Remove(prints);
            prints.Dispose();
        }
    }
}
