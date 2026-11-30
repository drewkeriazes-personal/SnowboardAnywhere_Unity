using System;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// FEAT-067 (U-51): the rider's bootprints on a ride: <see cref="FootSteps"/> finds where the boots come down (walking,
    /// and stepping off the board when unstrapping) and <see cref="Bootprints"/> presses them into the snow and the
    /// deformation target. TS Session wires riderView.onPlant to bootprints.add; RideFrame.syncView runs both on the render
    /// pose (SnowTrail.Frame).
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

        /// <summary>per frame on the render pose; `fillRate` the tracks' (FEAT-107)</summary>
        public void Update(Rider r, float dt, float fillRate)
        {
            steps.Update(r, dt);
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
