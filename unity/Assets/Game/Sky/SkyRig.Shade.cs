using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>The cumulus' shade on the mountain: the map for each camera, and the same answer for what is lit from the CPU</summary>
    public sealed partial class SkyRig
    {
        /// <summary>off under -nocloudshade</summary>
        public bool CloudShadows = true;

        static CloudShade cloudShade;
        CloudShadePass shadePass;

        /// <summary>the most of the direct light a cloud takes now; none over the map's mountain view, which is read as a map</summary>
        double CloudStrength => CloudShadows && !overview && pass?.Clouds != null ? CloudShade.StrengthOf(Light, Drawn) : 0;

        /// <summary>the share of the sun, or the moon, the clouds leave at a pack point, as the snow there is drawn with</summary>
        public double CloudSun(double x, double y, double z)
        {
            double strength = CloudStrength;
            return strength > 0 ? cloudShade.Share(x, y, z, Light.LightDirPack, CloudWind, Weather.Coverage(Drawn), strength) : 1;
        }

        static readonly int SunSeenId = Shader.PropertyToID("_SA_SunSeen");

        /// <summary>the share of the sun's disc the sky drawn lets through to a pack point (not what stands on the ground)</summary>
        public double SunSeen(double x, double y, double z)
        {
            double up = CloudShade.SunUp(Light, TrueSunElevation);
            return up > 0 && pass?.Clouds != null
                ? up * cloudShade.SunSeen(x, y, z, Light.SunDirPack, CloudWind, Weather.Coverage(Drawn)) : up;
        }

        /// <summary>as this camera starts to draw: toward the sun, and how much of it there is, for the goggles' glare</summary>
        void SunFor(Camera cam)
        {
            var (x, y, z) = WorldFrame.ToPack(cam.transform.position);
            Vector4 sun = SunDir;
            sun.w = (float)SunSeen(x, y, z);
            Shader.SetGlobalVector(SunSeenId, sun);
        }

        static void NoSun() => Shader.SetGlobalVector(SunSeenId, Vector4.zero);

        /// <summary>null, said once, with no shader for it</summary>
        CloudShadePass ShadePass()
        {
            if (shadePass != null) return shadePass;
            var shader = Resources.Load<Shader>("CloudShade");
            if (shader == null)
            {
                Debug.LogError("SkyRig: CloudShade.shader missing, the clouds throw no shadows");
                CloudShadows = false;
                return null;
            }
            var material = new Material(shader) { hideFlags = HideFlags.DontSave };
            material.SetTexture(CloudBaseId, cloudBase);
            return shadePass = new CloudShadePass(material);
        }

        /// <summary>as this camera starts to draw: its map, or none</summary>
        void ShadeFor(Camera cam)
        {
            double strength = CloudStrength;
            if (strength <= 0 || !(ShadePass() is CloudShadePass shade)) return;
            bool stale = shade.Aim(cam.transform.position, Light.LightDirPack, CloudWind, Weather.Coverage(Drawn), strength);
            if (!stale) return;
            cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(shade);
        }
    }
}
