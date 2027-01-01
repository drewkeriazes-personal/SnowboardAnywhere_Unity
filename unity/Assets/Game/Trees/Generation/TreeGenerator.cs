using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// One 1 km instance cell's trees, ready to draw (TS Vegetation's Cell after load, regenerate and prepare): the records
    /// (the pack's detected crowns from trees/ and farTrees/, then the stand's generated stems) and per tree its kit species,
    /// variant, drawn crown radius, yaw, colour variation, impostor thinning draw, crown growth past the stems (BUG-123),
    /// glade trim and crown lean. Pack metres (x east, y north, z up); <see cref="Records"/> is float32 as the TS records.
    /// </summary>
    public sealed class TreeCell
    {
        public int Cx, Cy;
        /// <summary>the cell's south-west corner and side (pack metres)</summary>
        public double MinX, MinY, Size;
        /// <summary>RecordFloats per tree: x, y, z, height, crown (record), pack species id; the first CrownCount are the pack's</summary>
        public float[] Records;
        public int CrownCount;
        /// <summary>the Forest density the stems were generated at (0: none)</summary>
        public double Density;
        public byte[] Species, Variant;
        /// <summary>drawn crown radius (m), yaw (rad), the impostor thinning draw 0..1, the crown's squared growth less one past the stems</summary>
        public float[] Crown, Yaw, Thin, Grow;
        /// <summary>a conifer on open snow, which the shaders grow far off (TreeKit.hlsl TreeLoneGrowth)</summary>
        public bool[] Lone;
        /// <summary>3 per tree: brightness and slight hue shift (r, g, b multipliers)</summary>
        public float[] Tint;
        /// <summary>3 per tree: (t, bare, hs) of the glade trim (TrimLean.TreeTrim); zero untrimmed</summary>
        public float[] Trim;
        /// <summary>2 per tree: the lean's three.js xz angle and its reach (m); null when no tree in the cell leans</summary>
        public float[] Lean;
        /// <summary>the stand's stem crown area per 100 m block (null: no stand)</summary>
        public float[] StemArea;
        /// <summary>lowest base and highest top (m)</summary>
        public float ZMin, ZMax;
        /// <summary>the snowpack the bases were sunk into (null: on the bare ground, as TS draws them)</summary>
        public TreeBurial Burial;

        /// <summary>
        /// Lets go of what only the drawn instances take from the cell, once they are staged: the yaw, thinning, growth, tint,
        /// variant and lone flag. The records, crowns, species, trim and lean stay for the riders, the puffs and the snow wells.
        /// </summary>
        public void DropDrawn()
        {
            Variant = null;
            Yaw = Thin = Grow = Tint = null;
            Lone = null;
        }

        public int Count => Records.Length / PackReader.RecordFloats;
        public int StemCount => Count - CrownCount;
        public string Key => $"{Cx}_{Cy}";
    }

    /// <summary>
    /// U-44: the production tree generator, the port of what TS world/Vegetation.ts and world/trees/ do to a cell before it
    /// draws, plain C# so it runs off the main thread and under dotnet test. U-45's instancing draws a TreeCell; U-29's
    /// collider takes the trunks from its records. Same pack, same cell, same density: the same trees as TS, bit for bit.
    /// </summary>
    public sealed class TreeGenerator
    {
        public readonly PackReader Pack;
        /// <summary>the contract's species: each one's crown ratio and the drawn clamp</summary>
        public readonly SpeciesRule Species;
        /// <summary>the pack's crown widths (FEAT-298), or null</summary>
        public readonly CrownWidths Widths;
        /// <summary>a pack from before DATA-020 (no treeSpecies): ids 0 conifer, 1 aspen, 2 krummholz</summary>
        public readonly bool Legacy;
        /// <summary>the baked tree lines (FEAT-334), or null (off, none in the pack, or no cover levels to gate them)</summary>
        public readonly TreeLineIndex Lines;
        /// <summary>leaves out the trees in the lifts' way (null: TS's trees, some of which stand in gondola cabins)</summary>
        public readonly LiftCut Cut;
        /// <summary>FEAT-337: stems in clumps (TS default); false scatters them evenly (`?evenstems`)</summary>
        public readonly bool Clumps;
        readonly HashSet<(int, int)> standCells;
        readonly bool openCrowns;
        volatile TreeBurial burial;

        /// <summary>
        /// the snowpack the next builds sink every tree into (null: none, the TS trees bit for bit). Set from the main thread;
        /// a build reads it once, and <see cref="TreeStream"/> rebuilds the cells buried in another.
        /// </summary>
        public TreeBurial Burial { get => burial; set => burial = value; }

        public TreeGenerator(PackReader pack, PackContract contract, bool treeLines = true, bool clumps = true, bool liftCut = true,
            bool openCrowns = true)
        {
            this.openCrowns = openCrowns;
            Pack = pack;
            Species = contract.Species;
            Widths = CrownWidths.Of(pack.Meta, contract.WidthStep);
            Legacy = !pack.Meta.HasTreeSpecies;
            Lines = treeLines ? TreeLineIndex.Of(pack) : null;
            Clumps = clumps;
            Cut = liftCut ? LiftCut.Of(pack, contract) : null;
            standCells = new HashSet<(int, int)>(ParseCells(pack.Meta.Stands?.Cells));
        }

        InstancesMeta Inst => Pack.Meta.Instances;

        /// <summary>every cell that has trees to draw: detected crowns, the far ring's, or a stand</summary>
        public IEnumerable<(int cx, int cy)> Cells()
        {
            var seen = new HashSet<(int, int)>();
            foreach (var list in new[] { Inst?.TreeCells, Inst?.FarTreeCells, Pack.Meta.Stands?.Cells }) // a pack with no instances has no detected trees
                foreach (var c in ParseCells(list))
                    if (seen.Add(c)) yield return c;
        }

        /// <summary>a pack cell list as cells: meta.json spells a cell "x_y" (the stands/ file names too)</summary>
        static IEnumerable<(int cx, int cy)> ParseCells(string[] keys)
        {
            if (keys == null) yield break;
            foreach (var k in keys)
            {
                int u = k.IndexOf('_');
                yield return (int.Parse(k.Substring(0, u), CultureInfo.InvariantCulture), int.Parse(k.Substring(u + 1), CultureInfo.InvariantCulture));
            }
        }

        /// <summary>the cell's stand image, decoded (null: none)</summary>
        public StandGrid Stand(int cx, int cy)
        {
            var st = Pack.Meta.Stands;
            string path = Path.Combine(Pack.Dir, "stands", $"{cx}_{cy}.png");
            if (st == null || !standCells.Contains((cx, cy)) || !File.Exists(path)) return null;
            return StandGrid.From(st, Png.DecodeRgba(File.ReadAllBytes(path), out _, out _), Inst.MinX + cx * Inst.CellSize, Inst.MinY + cy * Inst.CellSize);
        }

        /// <summary>the generated stems of a stand at a density (TS generateStems with the pack's widths, tree lines and clumps)</summary>
        public float[] Stems(StandGrid g, double density) =>
            Stands.Generate(g, density, Species, Widths, Lines != null ? Lines.PlaceStem : (StemPlacer)null, Clumps);

        /// <summary>
        /// Cell (cx, cy) with its stand's stems at <paramref name="density"/> (the Forest setting, 0..1; 0: the pack's crowns
        /// only, as TS draws past the stems' reach). <paramref name="trim"/>: the glade trim and lean too (the near LODs' only;
        /// TS works them out per sub-tile as those first read them), else Trim stays zero and Lean null.
        /// </summary>
        public TreeCell Build(int cx, int cy, double density, bool trim = true)
        {
            string key = $"{cx}_{cy}";
            var snow = Burial;
            // the sink reads the stand at each base; loading here (a benign race, as TreeCover's) keeps it off the timing
            if (snow != null && Pack.Canopy != null && !Pack.Canopy.Loaded) Pack.Canopy.Load();
            var own = Clear(Pack.ReadRecords("trees", key));
            var far = Clear(Pack.ReadRecords("farTrees", key));
            var g = Stand(cx, cy);
            var stems = g != null && density > 0 ? Clear(Stems(g, density)) : new float[0];
            var d = new float[own.Length + far.Length + stems.Length];
            own.CopyTo(d, 0); far.CopyTo(d, own.Length); stems.CopyTo(d, own.Length + far.Length);
            // sunk once every tree is placed on the bare ground, so the stand, clumps and tree lines see what TS sees
            float[] sink = null;
            if (snow != null) d = snow.Bury(d, out sink);
            var c = new TreeCell
            {
                Cx = cx, Cy = cy, MinX = Inst.MinX + cx * Inst.CellSize, MinY = Inst.MinY + cy * Inst.CellSize, Size = Inst.CellSize,
                Records = d, CrownCount = (own.Length + far.Length) / PackReader.RecordFloats, Density = stems.Length > 0 ? density : 0,
                StemArea = g != null ? Stands.Area(g, Species, Widths) : null, Burial = snow,
            };
            Prepare(c, trim, sink);
            // BUG-123: no stands in the pack, nothing grows; a cell without one grows only its far-ring crowns
            c.Grow = Stands.GrowRatio(d, c.Crown, c.CrownCount, c.MinX, c.MinY, Pack.Meta.Stands != null ? c.StemArea ?? new float[0] : null,
                Pack.Meta.Bounds, Widths?.CrownArea ?? 1);
            return c;
        }

        float[] Clear(float[] records) => Cut?.Clear(records) ?? records;

        /// <summary>a conifer on its own is drawn as wide as it grows there (<see cref="OpenCrowns"/>), and flagged when its ground is open</summary>
        void Widen(TreeCell c, StandCover cover)
        {
            var d = c.Records;
            for (int i = 0; i < c.Count; i++)
            {
                int o = i * PackReader.RecordFloats;
                double closed = TrimLean.StandGate(cover.At(d[o], d[o + 1]));
                var form = TreeSpecies.All[c.Species[i]].Form;
                c.Crown[i] = (float)OpenCrowns.Radius(form, d[o + 3], c.Crown[i], closed);
                c.Lone[i] = closed <= 0 && !TreeSpecies.LeafOff(form);
            }
        }

        /// <summary>
        /// TS Vegetation.prepare and trimTile (every sub-tile at once): the per-tree draws. <paramref name="sink"/>: each tree's
        /// sink into the snowpack (null: none), which its trim line is raised by
        /// </summary>
        void Prepare(TreeCell c, bool trim, float[] sink)
        {
            var d = c.Records;
            int n = c.Count;
            c.Species = new byte[n]; c.Variant = new byte[n]; c.Crown = new float[n]; c.Lone = new bool[n]; c.Yaw = new float[n]; c.Tint = new float[n * 3];
            c.Thin = new float[n]; c.Trim = new float[n * 3];
            float zMin = float.PositiveInfinity, zMax = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                int o = i * 6;
                double x = d[o], y = d[o + 1], h = d[o + 3];
                int s = TreeSpecies.SpeciesFor(d[o + 5], x, y, Legacy);
                c.Species[i] = (byte)s; c.Variant[i] = (byte)TreeSpecies.VariantFor(s, x, y);
                c.Crown[i] = (float)TreeSpecies.CrownRadius(Species, s, h, d[o + 4], Widths != null);
                c.Yaw[i] = (float)TreeSpecies.Yaw(s, x, y);
                double b = 0.94 + 0.12 * TreeSpecies.Hash01(x, y, 13);
                c.Tint[i * 3] = (float)(b * (0.97 + 0.06 * TreeSpecies.Hash01(x, y, 17))); c.Tint[i * 3 + 1] = (float)b;
                c.Tint[i * 3 + 2] = (float)(b * (0.97 + 0.06 * TreeSpecies.Hash01(x, y, 19)));
                c.Thin[i] = (float)TreeSpecies.Hash01(x, y, 23);
                zMin = Math.Min(zMin, d[o + 2]); zMax = Math.Max(zMax, (float)(d[o + 2] + h));
            }
            c.ZMin = n > 0 ? zMin : 0; c.ZMax = n > 0 ? zMax : 0;
            if (n == 0) return;
            var cover = new StandCover(c);
            if (openCrowns) Widen(c, cover);
            if (!trim || Lines == null) return;
            var hit = new double[5];
            for (int i = 0; i < n; i++)
            {
                double x = d[i * 6], y = d[i * 6 + 1], level = Lines.TrimAt(x, y);
                if (level <= 0) continue;
                float sunk = sink?[i] ?? 0;
                TrimLean.TreeTrim(level, TrimLean.StandGate(cover.At(x, y)), x, y, c.Trim, i * 3, sunk);
                c.Lean = TrimLean.LineCanopy(Lines, x, y, c.Crown[i], c.Trim, i, c.Lean, n, hit);
                // a crown that would lean into a lift's carriers stands straight
                if (Cut != null && c.Lean != null && c.Lean[i * 2 + 1] > 0 && Cut.Reaches(x, y, d[i * 6 + 2] + sunk + d[i * 6 + 3],
                    c.Crown[i] + TrimLean.CrownGrow(c.Trim, c.Lean, i, c.Crown[i]))) c.Lean[i * 2] = c.Lean[i * 2 + 1] = 0;
            }
        }
    }
}
