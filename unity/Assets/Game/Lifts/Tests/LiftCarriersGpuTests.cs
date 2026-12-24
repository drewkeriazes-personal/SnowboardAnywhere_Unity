using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;

namespace SnowboardAnywhere.Game.Lifts.Tests
{
    /// <summary>
    /// The instanced carriers draw as their MeshRenderers did: one gondola in the sun, rendered once as a MeshRenderer and
    /// once through <see cref="LiftCarriers"/>, the same pixels. The instanced draws have no per-renderer light data, so
    /// their shader has to take the main light from Forward+'s globals.
    /// Needs the GPU (batchmode with graphics).
    /// </summary>
    public sealed class LiftCarriersGpuTests
    {
        const int Size = 96;

        [Test]
        public void TheInstancedCarrierLooksLikeItsMeshRenderer()
        {
            var made = new List<Object>();
            try
            {
                var sun = new GameObject("sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(40, 150, 0);
                var cam = new GameObject("cam").AddComponent<Camera>();
                cam.transform.position = new Vector3(0, 1, -9);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                var rt = new RenderTexture(Size, Size, 24) { antiAliasing = 1 };
                cam.targetTexture = rt;
                made.AddRange(new Object[] { sun.gameObject, cam.gameObject, rt });

                var mesh = BuiltLook.ToMesh(LiftKit.CabinShell(), "cabin");
                made.Add(mesh);
                var pose = Matrix4x4.TRS(new Vector3(0, 2, 0), Quaternion.Euler(0, 30, 0), Vector3.one);

                var go = new GameObject("carrier", typeof(MeshFilter), typeof(MeshRenderer));
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial = BuiltLook.Material;
                go.transform.SetPositionAndRotation(pose.GetPosition(), pose.rotation);
                var renderer = Shot(cam, rt);
                go.SetActive(false);

                var root = new GameObject("lifts");
                var ropes = new GameObject("ropes", typeof(MeshFilter), typeof(MeshRenderer));
                ropes.transform.SetParent(root.transform, false);
                ropes.transform.position = new Vector3(0, 0, -100); // behind the camera: drawn, never in the frame
                made.AddRange(new Object[] { go, root });
                using (var piece = new BuiltInstances(BuiltDetail.Make(LiftKit.CabinShell), "cabin"))
                using (var carriers = new LiftCarriers(root))
                {
                    carriers.Set(0, ropes.GetComponent<MeshRenderer>(), new Bounds(Vector3.zero, Vector3.one * 50),
                        new List<(BuiltInstances, List<Matrix4x4>)>(), piece, 1);
                    carriers.Poses(0)[0] = pose;
                    var instanced = Shot(cam, rt);
                    int lit = 0, off = 0;
                    for (int k = 0; k < renderer.Length; k++)
                    {
                        if (renderer[k].maxColorComponent > 0.02f) lit++;
                        float d = Mathf.Max(Mathf.Abs(renderer[k].r - instanced[k].r), Mathf.Abs(renderer[k].g - instanced[k].g),
                            Mathf.Abs(renderer[k].b - instanced[k].b));
                        if (d > 2 / 255f) off++;
                    }
                    Assert.That(lit, Is.GreaterThan(Size * Size / 20), "the gondola fills part of the frame");
                    Assert.That(off, Is.LessThanOrEqualTo(lit / 100),
                        $"pixels that differ (of {lit} on the gondola): mean {Mean(renderer)} as a renderer, {Mean(instanced)} instanced");
                }
            }
            finally
            {
                foreach (var o in made) Object.DestroyImmediate(o);
            }
        }

        static Color Mean(Color[] px)
        {
            Color sum = Color.clear;
            foreach (var c in px) sum += c;
            return sum / px.Length;
        }

        static Color[] Shot(Camera cam, RenderTexture rt)
        {
            cam.Render();
            var tex = new Texture2D(Size, Size, TextureFormat.RGBAFloat, false);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            RenderTexture.active = was;
            var px = tex.GetPixels();
            Object.DestroyImmediate(tex);
            return px;
        }
    }
}
