using System;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>One rock of a cell, placed: what is drawn, and the collider when enough of it shows.</summary>
    public struct PlacedRock
    {
        /// <summary>the record's spot and the ground under it (pack m)</summary>
        public double X, Y, Z;
        public double Size, Yaw, Type;
        /// <summary>how far the season's snow has it under (m), on top of how deep its type sits</summary>
        public double Sink;
        /// <summary>the snow has it all: not drawn, no collider</summary>
        public bool Buried;
        public int Variant;
        /// <summary>the rock's up axis, halfway to the slope (three.js frame; RockShape.HalfTilt)</summary>
        public double TiltX, TiltY, TiltZ;
        /// <summary>a tint near 1 (the shader supplies the rock tone)</summary>
        public double TintR, TintG, TintB;
        /// <summary>whether it has a collider, and the collider</summary>
        public bool Solid;
        public RockFit Fit;
    }

    /// <summary>
    /// Port of the per-rock half of game/src/world/Rocks.ts (load): a cell's records (x, y, z, size, yaw, type) placed on
    /// the ground as it is loaded now. The variant and the tint are integer hashes of the position, the same on every
    /// platform, where TS hashed through sin; which variant and shade a rock gets differs from TS by design.
    /// </summary>
    public static class RockPlacer
    {
        /// <summary>the smallest rock drawn (m): smaller records are drawn at this size</summary>
        public const double MinSize = 0.6;
        /// <summary>rocks up to this size (m) are scenery: ridden through, never a collider</summary>
        public const double SolidOver = 0.9;
        /// <summary>the yaw steps the instance buffer holds; the collider is fit at the yaw drawn</summary>
        public const int YawSteps = 1024;
        const int TintSalt = 41, WarmthSalt = 43;

        /// <param name="colliders">false: fit none (a still, a menu camera)</param>
        /// <param name="snow">the settled snowpack they stand in; null: bare ground</param>
        public static PlacedRock[] Place(float[] records, DemGround ground, bool colliders, SnowpackState snow = null)
        {
            int n = records.Length / PackReader.RecordFloats;
            var o = new PlacedRock[n];
            var normal = new double[3];
            var m = new double[16];
            for (int i = 0; i < n; i++)
            {
                int r = i * PackReader.RecordFloats;
                double x = records[r], y = records[r + 1];
                var rock = new PlacedRock
                {
                    X = x, Y = y, Z = GroundOr(ground.pack, x, y, records[r + 2]),
                    Size = Math.Max(MinSize, records[r + 3]),
                    Yaw = Math.Round(records[r + 4] / (2 * Math.PI) * YawSteps) / YawSteps * 2 * Math.PI,
                    Type = records[r + 5],
                    Variant = (int)(Hash.rockIndex(x, y) % RockShape.Variants),
                };
                ground.groundNormal(x, y, normal);
                RockShape.HalfTilt(normal, out rock.TiltX, out rock.TiltY, out rock.TiltZ);
                // a little lighter or darker, warmer or cooler
                double tone = 0.85 + 0.3 * Hash.species01(x, y, TintSalt), warm = Hash.species01(x, y, WarmthSalt);
                rock.TintR = tone * (0.98 + 0.05 * warm); rock.TintG = tone; rock.TintB = tone * (1.0 + 0.05 * (1 - warm));
                if (snow != null) rock.Sink = SinkIn(snow, ground, x, y, rock.Z, normal);
                bool solid = colliders && rock.Size > SolidOver;
                if (solid || rock.Sink > 0)
                {
                    RockShape.Place(m, x, y, rock.Z - rock.Sink, rock.Size, rock.Yaw, rock.Type, normal);
                    bool shows = RockShape.Fit(RockShape.Variant(rock.Variant).Points, m, x, y, rock.Z, normal, out var fit);
                    rock.Buried = rock.Sink > 0 && !shows;
                    if (solid && shows) { rock.Solid = true; rock.Fit = fit; }
                }
                o[i] = rock;
            }
            return o;
        }

        /// <summary>
        /// The snow (m) over the bare ground a rock at (x, y, z) stands on: the drawn ground is the snow's surface, so it sinks
        /// the rock. A cliff holds none, by the rule its own rock shows by (<see cref="RockSnow.Cliff"/>).
        /// </summary>
        static double SinkIn(SnowpackState snow, DemGround ground, double x, double y, double z, double[] normal)
        {
            double depth = RockSnow.Depth(snow, z, normal[0] / normal[2], normal[1] / normal[2]);
            return depth > 0 ? depth * (1 - Exposure.CliffAt(ground, x, y)) : 0;
        }

        /// <summary>the DEM height from the finest set with data here, the record's own z where none has any yet</summary>
        static double GroundOr(PackReader pack, double x, double y, double z)
        {
            foreach (var s in pack.Sets)
            {
                if (!s.Contains(x, y)) continue;
                double h = s.Sample(x, y);
                if (!double.IsNaN(h)) return h;
            }
            return z;
        }
    }
}
