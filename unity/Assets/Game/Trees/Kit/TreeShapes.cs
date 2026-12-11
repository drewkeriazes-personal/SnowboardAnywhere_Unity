using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using static SnowboardAnywhere.Game.Trees.Kit.KitParts;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// U-45: the FEAT-156 tree geometry per species, variant and LOD (TS world/trees/generate.ts), the same seeded plans and
    /// the same random draws in the same order, so each tree has the TS shape. Built at unit height with natural
    /// proportions, then normalised to crown radius 1 (the instance scales x and z by the crown radius and y by the height).
    /// LOD0: tapered trunk and alpha-tested branch cards (2 segments, bent down), bent crown normals. LOD1: trunk and stacked
    /// star-edged cones or blobs on the dense cell. Frame: three.js (x east, y up, z = -north); TreeKit flips z for Unity.
    /// </summary>
    public static class TreeShapes
    {
        public const int Variants = 4;
        /// <summary>FEAT-298: the core a widened crown keeps at its natural width, in trunk radii</summary>
        const double CORE_K = 1.6;

        sealed class Whorl { public double Y, R, Rot; public int Cards; }
        sealed class Clump { public double X, Y, Z, R; }
        sealed class Limb { public List<Pt> Pts = new List<Pt>(); public List<Pt> Tips = new List<Pt>(); }
        sealed class SprayP { public double X, Y, Z, Az, Up, Len; }
        sealed class Stub { public double Y, Az, Len; }

        sealed class Plan
        {
            public Species Sp;
            /// <summary>the species' crown radius over its height (the contract's crown ratio)</summary>
            public double R;
            public int Variant;
            public double Lean, LeanAz;
            public List<Whorl> Whorls = new List<Whorl>();
            public List<Clump> Clumps = new List<Clump>();
            public double CrownTop = 0.97, TrunkTop = 0.97;
            public string Top = "none";
            public List<Stub> Stubs = new List<Stub>();
            public double Fork;
            public List<Limb> Limbs = new List<Limb>();
            public List<SprayP> Sprays = new List<SprayP>();
            public int Seed;
        }

        static bool IsConifer(TreeForm f) => f == TreeForm.Spruce || f == TreeForm.Fir || f == TreeForm.Douglas || f == TreeForm.Lodgepole || f == TreeForm.Hemlock || f == TreeForm.Limber;

        /// <summary>the crown radius profile (share of the max) at t = 0 (crown base) .. 1 (top)</summary>
        public static double CrownProfile(TreeForm form, double t)
        {
            switch (form)
            {
                case TreeForm.Spruce: return t < 0.15 ? 0.86 + 0.14 * t / 0.15 : Math.Pow(1 - (t - 0.15) / 0.85, 0.92);
                case TreeForm.Fir: return t < 0.06 ? 0.9 + 0.1 * t / 0.06 : Math.Pow(1 - (t - 0.06) / 0.94, 1.12);
                case TreeForm.Douglas: return t < 0.12 ? 0.85 + 0.15 * t / 0.12 : Math.Pow(1 - (t - 0.12) / 0.88, 0.8);
                case TreeForm.Lodgepole: return Math.Pow(Math.Sin(Math.PI * Math.Min(1, 0.12 + t * 0.95)), 0.7);
                case TreeForm.Hemlock: return t < 0.1 ? 0.88 + 0.12 * t / 0.1 : Math.Pow(1 - (t - 0.1) / 0.9, 0.85);
                case TreeForm.Limber: return t < 0.15 ? 0.8 + 0.2 * t / 0.15 : 0.25 + 0.75 * Math.Pow(1 - (t - 0.15) / 0.85, 0.75);
                case TreeForm.Hardwood: return Math.Sqrt(Math.Max(0, Math.Sin(Math.PI * Math.Min(1, 0.25 + 0.75 * t))));
                default: return 1 - t;
            }
        }

        static void HardwoodPlan(Plan plan, Func<double> r)
        {
            var sp = plan.Sp; double R = plan.R; int v = plan.Variant;
            plan.Fork = 0.32 + 0.08 * (v % 2) + 0.06 * r();
            plan.TrunkTop = plan.Fork;
            int nL = 3 + v % 2 + (r() < 0.3 ? 1 : 0); bool leader = v >= 2;
            double fy = plan.Fork - 0.02, rb = sp.Trunk * 0.62;
            for (int i = 0; i < nL; i++)
            {
                double az = (double)i / nL * Math.PI * 2 + r() * 0.6;
                bool isLeader = leader && i == 0;
                double re = isLeader ? R * 0.08 : R * (0.5 + 0.2 * r()), ye = isLeader ? 0.9 + 0.04 * r() : Lerp(0.7, 0.86, r());
                double ca = Math.Cos(az), sa = Math.Sin(az);
                var mid = new Pt(ca * re * 0.72, fy + (ye - fy) * 0.38, sa * re * 0.72, rb * 0.62);
                var end = new Pt(ca * re, ye, sa * re, rb * 0.25);
                var limb = new Limb(); limb.Pts.AddRange(new[] { new Pt(ca * sp.Trunk * 0.3, fy, sa * sp.Trunk * 0.3, rb), mid, end }); limb.Tips.Add(end);
                plan.Limbs.Add(limb);
                var forks = new List<Pt>();
                foreach (int side in new[] { -1, 1 })
                {
                    double fa = az + side * (0.6 + 0.4 * r()), fr = R * (0.6 + 0.15 * r()), fyE = Math.Min(0.9, mid.Y + Lerp(0.14, 0.3, r()));
                    var tip = new Pt(Math.Cos(fa) * fr, fyE, Math.Sin(fa) * fr, rb * 0.1);
                    var f = new Limb(); f.Pts.Add(new Pt(mid.X, mid.Y, mid.Z, mid.R * 0.6)); f.Pts.Add(tip); f.Tips.Add(tip);
                    plan.Limbs.Add(f);
                    limb.Tips.Add(tip);
                    forks.Add(new Pt((mid.X + tip.X) / 2, (mid.Y + tip.Y) / 2, (mid.Z + tip.Z) / 2, 0));
                }
                { double a1 = az + (r() - 0.5) * 0.4, u1 = 0.55 + 0.35 * r(), l1 = R * (0.85 + 0.2 * r()); plan.Sprays.Add(new SprayP { X = mid.X, Y = mid.Y, Z = mid.Z, Az = a1, Up = u1, Len = l1 }); }
                foreach (var f in forks) { double a1 = Math.Atan2(f.Z, f.X) + (r() - 0.5) * 0.5, u1 = 0.45 + 0.4 * r(), l1 = R * (0.6 + 0.15 * r()); plan.Sprays.Add(new SprayP { X = f.X, Y = f.Y, Z = f.Z, Az = a1, Up = u1, Len = l1 }); }
                if (!isLeader) { double a1 = az + (r() - 0.5) * 0.6, u1 = 0.9 + 0.4 * r(), l1 = R * (0.6 + 0.15 * r()); plan.Sprays.Add(new SprayP { X = end.X * 0.9, Y = end.Y - 0.04, Z = end.Z * 0.9, Az = a1, Up = u1, Len = l1 }); }
            }
            for (int k = 0; k < 2; k++)
            {
                double x = (r() - 0.5) * R * 0.3, y = 0.76 + 0.06 * r(), z = (r() - 0.5) * R * 0.3, a1 = r() * Math.PI * 2, u1 = 1.1 + 0.3 * r(), l1 = R * (0.7 + 0.15 * r());
                plan.Sprays.Add(new SprayP { X = x, Y = y, Z = z, Az = a1, Up = u1, Len = l1 });
            }
        }

        static Plan MakePlan(Species sp, double R, int variant)
        {
            int seed = sp.Id * 1000 + variant * 17 + 5;
            var r = TreeSpecies.Rng(seed);
            var plan = new Plan { Sp = sp, R = R, Variant = variant, Seed = seed };
            plan.Lean = r() * 4 * Math.PI / 180; plan.LeanAz = r() * Math.PI * 2;
            var form = sp.Form;
            if (IsConifer(form))
            {
                plan.Top = form == TreeForm.Limber ? "none" : "leader";
                if (form == TreeForm.Limber) plan.Lean *= 2.2;
                if (variant == 3 && (form == TreeForm.Spruce || form == TreeForm.Fir)) plan.Top = r() < 0.5 ? "double" : "broken";
                if (plan.Top == "broken") { plan.CrownTop = 0.86; plan.TrunkTop = 0.9; }
                int n = (int)Math.Floor(Lerp(sp.Whorls[0], sp.Whorls[1], (variant + r()) / 4) + 0.5);
                double y0 = sp.CrownBase + (form == TreeForm.Lodgepole ? (r() - 0.5) * 0.06 : 0), y1 = plan.CrownTop - (plan.Top == "broken" ? 0 : 0.03);
                for (int i = 0; i < n; i++)
                {
                    if (i > 1 && i < n - 2 && r() < 0.08 + 0.04 * variant + (form == TreeForm.Limber ? 0.16 : 0)) continue;
                    double t = (i + 0.3 + (r() - 0.5) * 0.5) / n;
                    double y = Lerp(y0, y1, t);
                    double rr = R * CrownProfile(form, Clamp01(t)) * (form == TreeForm.Limber ? 0.7 + 0.6 * r() : 0.88 + 0.24 * r());
                    double rot = r() * Math.PI * 2;
                    int cards = (int)Math.Floor(Lerp(sp.Cards[0], sp.Cards[1], r()) + 0.5);
                    plan.Whorls.Add(new Whorl { Y = y, R = Math.Max(R * 0.12, rr), Rot = rot, Cards = cards });
                }
                if (form == TreeForm.Lodgepole)
                    for (int i = 0, k = 2 + (int)Math.Floor(r() * 3); i < k; i++)
                    {
                        double y = Lerp(0.25, sp.CrownBase - 0.04, r()), az = r() * Math.PI * 2, len = R * (0.3 + 0.3 * r());
                        plan.Stubs.Add(new Stub { Y = y, Az = az, Len = len });
                    }
            }
            else if (form == TreeForm.Krummholz)
            {
                int n = 2 + (variant + (int)Math.Floor(r() * 2)) % 3;
                for (int i = 0; i < n; i++)
                {
                    double t = n == 1 ? 0 : (double)i / (n - 1);
                    double x = Lerp(-0.45, 0.6, t) * R * 0.8 + (r() - 0.5) * 0.1, z = (r() - 0.5) * 0.5 * R;
                    double lr = R * (0.38 + 0.12 * r()) * (1 - 0.25 * t);
                    double h = i == 0 ? 0.9 + 0.1 * r() : 0.45 + 0.25 * r() * (1 - t);
                    plan.Clumps.Add(new Clump { X = x, Y = h, Z = z, R = lr });
                }
            }
            else if (form == TreeForm.Aspen)
            {
                plan.TrunkTop = 0.95;
                int n = (int)Math.Floor(Lerp(sp.Whorls[0], sp.Whorls[1], r()) + 0.5);
                for (int i = 0; i < n; i++)
                {
                    double y = Lerp(sp.CrownBase, 0.9, (i + r() * 0.6) / n), rr = R * (0.75 + 0.3 * r()) * (1 - 0.35 * i / n), rot = i * 2.4 + r();
                    int cards = (int)Math.Floor(Lerp(sp.Cards[0], sp.Cards[1], r()) + 0.5);
                    plan.Whorls.Add(new Whorl { Y = y, R = rr, Rot = rot, Cards = cards });
                }
            }
            else if (form == TreeForm.Hardwood) HardwoodPlan(plan, r);
            else if (form == TreeForm.Snag)
            {
                plan.Top = variant % 2 == 1 ? "broken" : "none";
                plan.TrunkTop = plan.Top == "broken" ? 0.72 + 0.15 * r() : 1;
                int n = variant == 0 ? 0 : 2 + (int)Math.Floor(r() * 5);
                for (int i = 0; i < n; i++)
                {
                    double y = Lerp(0.3, plan.TrunkTop - 0.08, r()), az = r() * Math.PI * 2, len = 0.03 + 0.06 * r();
                    plan.Stubs.Add(new Stub { Y = y, Az = az, Len = len });
                }
            }
            return plan;
        }

        struct Tints { public Rgb Needle, NeedleDense, Bark; }

        static Tints TintsOf(Species sp, int variant, double[] cellMean, double[] barkMean, Func<double> r)
        {
            var needle = Rgb.Hex(sp.Needles[0]).Lerp(Rgb.Hex(sp.Needles[1]), Clamp01(variant / 3.0 * 0.8 + r() * 0.2));
            needle = needle * (1 + (r() - 0.5) * 0.08);
            double cm = Or(cellMean[sp.Cells[0]]), dm = Or(cellMean[TreeSpecies.Dense]), bm = Or(barkMean[sp.BarkSwatch]);
            return new Tints { Needle = needle * (1 / cm), NeedleDense = needle * (1 / dm), Bark = Rgb.Hex(sp.Bark) * (1 / bm) };
        }

        static double Or(double v) => v == 0 || double.IsNaN(v) ? 0.5 : v;

        static void Trunk(KitBuilder b, List<Pt> path, int sides, UvRect uv, Rgb c, Func<double, double> ao, bool close = false)
        {
            if (b.Chords) sides = Math.Min(sides, 4);
            for (int i = 0, v0 = b.Count; i <= sides; i++) b.RootV.Add(v0 + i);
            Tube(b, path, sides, uv, c, ao, close);
        }

        static List<Pt> TrunkPath(Plan plan, int segs, double top, double taperTo = 0.15)
        {
            var sp = plan.Sp;
            var r = TreeSpecies.Rng(plan.Seed + 99);
            var pts = new List<Pt>();
            for (int i = 0; i <= segs; i++)
            {
                double t = (double)i / segs, y = top * t;
                double wob = sp.Form == TreeForm.Snag || sp.Form == TreeForm.Krummholz ? 0.012 : 0.003;
                double x = (r() - 0.5) * wob * (i > 0 ? 1 : 0), z = (r() - 0.5) * wob * (i > 0 ? 1 : 0);
                pts.Add(new Pt(x, y, z, sp.Trunk * Lerp(1, taperTo, Math.Pow(t, 0.9)) * (i == 0 ? 1.25 : 1)));
            }
            return pts;
        }

        static void ApplyLean(KitBuilder b, Plan plan)
        {
            double tx = Math.Tan(plan.Lean) * Math.Cos(plan.LeanAz), tz = Math.Tan(plan.Lean) * Math.Sin(plan.LeanAz);
            for (int i = 0; i < b.Pos.Count; i += 3) { double y = b.Pos[i + 1]; b.Pos[i] += y * tx; b.Pos[i + 2] += y * tz; }
        }

        static double NormY(TreeForm f) => f == TreeForm.Krummholz ? 0.3 : f == TreeForm.Aspen || f == TreeForm.Lodgepole ? 0.75 : f == TreeForm.Hardwood ? 0.7 : 0.45;

        static KitBuilder Lod0(Plan plan, double[] cellMean, double[] barkMean, bool chords)
        {
            var sp = plan.Sp; var form = sp.Form; double R = plan.R;
            var r = TreeSpecies.Rng(plan.Seed + 1);
            var tn = TintsOf(sp, plan.Variant, cellMean, barkMean, r);
            var b = new KitBuilder { NormR = R, NormY = NormY(form), Chords = chords };
            var bark = TreeAtlas.BarkRect(sp.BarkSwatch);
            Func<double, double> trunkAo = y => form == TreeForm.Aspen || form == TreeForm.Snag || form == TreeForm.Lodgepole ? 0.85 + 0.15 * y : form == TreeForm.Hardwood ? 0.7 + 0.3 * y : 0.4 + 0.2 * y;
            CardAo CardAoFor(double rLocal) => (x, y, z, t) =>
                (0.5 + 0.5 * Clamp01(Sim.Geom2D.Length(x, z) / Math.Max(1e-3, rLocal))) * (0.78 + 0.22 * Clamp01(y)) * (0.9 + 0.1 * t);
            CardAo Const(double k) => (x, y, z, t) => k;

            if (IsConifer(form))
            {
                Trunk(b, TrunkPath(plan, 4, plan.TrunkTop), 7, bark, tn.Bark, trunkAo);
                for (int wi = 0; wi < plan.Whorls.Count; wi++)
                {
                    var w = plan.Whorls[wi];
                    double t = Clamp01((w.Y - sp.CrownBase) / Math.Max(0.1, plan.CrownTop - sp.CrownBase));
                    var cell = TreeAtlas.CellRect(sp.Cells[wi % sp.Cells.Length]);
                    for (int j = 0; j < w.Cards; j++)
                    {
                        double az = w.Rot + (double)j / w.Cards * Math.PI * 2 + (r() - 0.5) * 0.5;
                        double pitch = sp.Pitch * (0.8 + 0.4 * r()), bend = sp.Droop * (0.7 + 0.6 * r());
                        if (form == TreeForm.Spruce) { pitch += 0.3 * (1 - t); bend += 0.2 * (1 - t); }
                        if (form == TreeForm.Fir && t > 0.75) { pitch = -0.35 * (t - 0.6) * 2.5; bend = -0.2; }
                        if (form == TreeForm.Douglas) bend -= 0.1 * t;
                        if (form == TreeForm.Hemlock) { pitch -= 0.08 * t; bend += 0.28 * (1 - 0.5 * t); }
                        if (form == TreeForm.Limber) pitch -= 0.25 * t;
                        double len = w.R * (0.9 + 0.2 * r());
                        double trunkR = sp.Trunk * (1 - w.Y * 0.85);
                        var dir = new V3(Math.Cos(az) * Math.Cos(pitch), -Math.Sin(pitch), Math.Sin(az) * Math.Cos(pitch));
                        var o = new V3(Math.Cos(az) * trunkR, w.Y + (r() - 0.5) * 0.01, Math.Sin(az) * trunkR);
                        double roll = (j % 2 == 1 ? 1 : -1) * (0.35 + 0.5 * r());
                        double width = len * (form == TreeForm.Lodgepole ? 1.35 : 1.2);
                        Card(b, o, dir, len, width, roll, bend, cell, tn.Needle, CardAoFor(w.R));
                    }
                }
                var fillCell = TreeAtlas.CellRect(sp.Cells[0]);
                double yb = form == TreeForm.Lodgepole ? sp.CrownBase + 0.04 : 0.06, fillH = (plan.CrownTop - yb) / 2.2;
                for (int k = 0; k < 3; k++)
                    for (int j = 0; j < 2; j++)
                    {
                        double az = plan.Seed + k * 1.1 + j * Math.PI / 2;
                        double yy = yb + k * fillH * 0.62;
                        double rr = R * CrownProfile(form, Clamp01((yy + fillH * 0.5 - sp.CrownBase) / (plan.CrownTop - sp.CrownBase))) * 0.9;
                        b.HoldK = 0.35;
                        Card(b, new V3(0, yy, 0), new V3(0, 1, 0), fillH * 1.1, rr * 1.6, az, 0, fillCell, tn.Needle, Const(0.55), true);
                        b.HoldK = 1;
                    }
                var leaderCell = TreeAtlas.CellRect(sp.Cells[0]);
                if (form == TreeForm.Hemlock)
                    for (int k = 0; k < 2; k++)
                    {
                        b.HoldK = 0.5;
                        Card(b, new V3(0, plan.CrownTop - 0.08, 0), new V3(0.15, 1, 0.05), 0.08, R * 0.35, k * Math.PI / 2 + 0.3, 1.1, leaderCell, tn.Needle, Const(1));
                        b.HoldK = 1;
                    }
                else if (plan.Top == "leader" || plan.Top == "double")
                {
                    var tops = plan.Top == "double" ? new[] { -1, 1 } : new[] { 0 };
                    foreach (int s in tops)
                    {
                        double lx = s * R * 0.12, lean = s * 0.25;
                        for (int k = 0; k < 2; k++)
                        {
                            b.HoldK = 0.5;
                            Card(b, new V3(lx, plan.CrownTop - 0.07, 0), new V3(Math.Sin(lean), 1, 0), 0.1, R * 0.5, k * Math.PI / 2 + 0.3, 0, leaderCell, tn.Needle, Const(1), true);
                            b.HoldK = 1;
                        }
                    }
                }
                else if (plan.Top == "broken")
                    Tube(b, new[] { new Pt(0, plan.CrownTop - 0.02, 0, sp.Trunk * 0.3), new Pt(0.004, plan.TrunkTop, 0, sp.Trunk * 0.18) }, 4, bark, tn.Bark, _ => 0.9);
                foreach (var st in plan.Stubs)
                    Card(b, new V3(0, st.Y, 0), new V3(Math.Cos(st.Az), -0.25, Math.Sin(st.Az)), st.Len, st.Len * 0.7, 0.4, 0.2, TreeAtlas.CellRect(TreeSpecies.Dead),
                        Rgb.Hex(0x8a837b) * (1 / Or(cellMean[TreeSpecies.Dead])), Const(0.8), true);
            }
            else if (form == TreeForm.Krummholz)
            {
                Tube(b, new[] { new Pt(-0.2 * R, 0, 0, sp.Trunk), new Pt(0, 0.35, 0.02, sp.Trunk * 0.6) }, 5, bark, tn.Bark, _ => 0.5);
                var cells = new[] { TreeAtlas.CellRect(sp.Cells[0]), TreeAtlas.CellRect(sp.Cells[1]) };
                for (int ci = 0; ci < plan.Clumps.Count; ci++)
                {
                    var c = plan.Clumps[ci];
                    int n = ci == 0 ? 18 : 15;
                    for (int j = 0; j < n; j++)
                    {
                        double az = (r() - 0.5) * (ci == 0 ? 1.8 : 3.4), up = -0.15 + 0.6 * r();
                        var dir = new V3(Math.Cos(az) * Math.Cos(up), Math.Sin(up), Math.Sin(az) * Math.Cos(up));
                        double hgt = c.Y * (0.35 + 0.65 * r());
                        var o = new V3(c.X - c.R * 0.35, hgt - 0.1, c.Z + (r() - 0.5) * c.R * 0.5);
                        double len = c.R * (0.9 + 0.5 * r()), roll = (j % 2 == 1 ? 1 : -1) * (0.5 + 0.6 * r());
                        double cy = c.Y;
                        Card(b, o, dir, len, c.R * 1.1, roll, 0.25, cells[j % 2], tn.Needle, (x, y, z, t) => 0.55 + 0.45 * Clamp01(y / cy), true);
                    }
                }
            }
            else if (form == TreeForm.Aspen)
            {
                Trunk(b, TrunkPath(plan, 4, plan.TrunkTop, 0.25), 7, bark, tn.Bark, trunkAo);
                var twig = new[] { TreeAtlas.CellRect(sp.Cells[0]), TreeAtlas.CellRect(sp.Cells[1]) };
                foreach (var w in plan.Whorls)
                    for (int j = 0; j < w.Cards; j++)
                    {
                        double az = w.Rot + (double)j / w.Cards * Math.PI * 2, up = 0.65 + 0.35 * r();
                        var dir = new V3(Math.Cos(az) * Math.Cos(up), Math.Sin(up), Math.Sin(az) * Math.Cos(up));
                        double trunkR = sp.Trunk * (1 - w.Y * 0.7);
                        var o = new V3(Math.Cos(az) * trunkR, w.Y, Math.Sin(az) * trunkR);
                        double len = w.R / Math.Cos(up) * 0.85;
                        var end = o + dir * (len * 0.6);
                        Tube(b, new[] { new Pt(o.X, o.Y, o.Z, sp.Trunk * 0.3), new Pt(end.X, end.Y, end.Z, sp.Trunk * 0.12) }, 3, TreeAtlas.BarkRect(sp.BarkSwatch), tn.Bark, _ => 0.9);
                        for (int k = 0; k < 2; k++) Card(b, o + dir * (len * 0.15), dir, len, len * 0.7, k * Math.PI / 2 + r() * 0.4, -0.1, twig[(j + k) % 2], tn.Needle, Const(0.95), true);
                    }
                for (int k = 0; k < 3; k++)
                {
                    double dx = (r() - 0.5) * 0.4, dz = (r() - 0.5) * 0.4;
                    Card(b, new V3(0, plan.TrunkTop - 0.1, 0), new V3(dx, 1, dz), 0.12, 0.1, k * 1.05, 0, twig[k % 2], tn.Needle, Const(1), true);
                }
            }
            else if (form == TreeForm.Hardwood)
            {
                Trunk(b, TrunkPath(plan, 3, plan.Fork + 0.03, 0.6), 7, bark, tn.Bark, trunkAo);
                foreach (var l in plan.Limbs)
                {
                    bool main = l.Pts.Count == 3;
                    Tube(b, l.Pts, main ? 5 : 3, bark, tn.Bark, trunkAo, false, main ? (Func<double, double>)(t => 0.8 - 0.45 * t) : t => 0.55 - 0.35 * t);
                }
                var twig = new[] { TreeAtlas.CellRect(sp.Cells[0]), TreeAtlas.CellRect(sp.Cells[1]) };
                b.HoldK = 0.45;
                for (int k = 0; k < plan.Sprays.Count; k++)
                {
                    var s2 = plan.Sprays[k];
                    var dir = new V3(Math.Cos(s2.Az) * Math.Cos(s2.Up), Math.Sin(s2.Up), Math.Sin(s2.Az) * Math.Cos(s2.Up));
                    double roll = r() * 0.6;
                    for (int j = 0; j < 2; j++)
                        Card(b, new V3(s2.X, s2.Y, s2.Z), dir, s2.Len, s2.Len * 0.85, roll + j * Math.PI / 2, -0.1, twig[(k + j) % 2],
                            tn.Needle, (x, y, z, t) => 0.8 + 0.2 * Clamp01(Sim.Geom2D.Length(x, z) / R));
                }
                b.HoldK = 1;
            }
            else if (form == TreeForm.Snag)
            {
                Trunk(b, TrunkPath(plan, 3, plan.TrunkTop, plan.Top == "broken" ? 0.5 : 0.05), 6, bark, tn.Bark, _ => 0.85, true);
                foreach (var st in plan.Stubs)
                {
                    double ox = Math.Cos(st.Az) * sp.Trunk * 0.8, oz = Math.Sin(st.Az) * sp.Trunk * 0.8;
                    Tube(b, new[] { new Pt(ox, st.Y, oz, sp.Trunk * 0.3), new Pt(ox + Math.Cos(st.Az) * st.Len, st.Y - st.Len * 0.2, oz + Math.Sin(st.Az) * st.Len, sp.Trunk * 0.05) }, 3, bark, tn.Bark, _ => 0.8);
                }
                if (plan.Variant >= 2)
                    for (int k = 0; k < 2; k++)
                    {
                        double az = r() * Math.PI * 2, y = Lerp(0.4, plan.TrunkTop - 0.1, r());
                        Card(b, new V3(0, y, 0), new V3(Math.Cos(az), -0.1, Math.Sin(az)), 0.12, 0.09, 0.8, 0.1, TreeAtlas.CellRect(TreeSpecies.Dead), tn.Needle, Const(0.85), true);
                    }
            }
            ApplyLean(b, plan);
            return b;
        }

        static KitBuilder Lod1(Plan plan, double[] cellMean, double[] barkMean)
        {
            var sp = plan.Sp; var form = sp.Form; double R = plan.R;
            var r = TreeSpecies.Rng(plan.Seed + 1);
            var tn = TintsOf(sp, plan.Variant, cellMean, barkMean, r);
            var b = new KitBuilder { NormR = R, NormY = NormY(form) };
            UvRect bark = TreeAtlas.BarkRect(sp.BarkSwatch), dense = TreeAtlas.CellRect(TreeSpecies.Dense);
            var c = tn.NeedleDense * 0.82;
            if (IsConifer(form))
            {
                bool lodge = form == TreeForm.Lodgepole;
                Trunk(b, TrunkPath(plan, 1, lodge ? sp.CrownBase + 0.1 : 0.3, 0.6), 5, bark, tn.Bark, _ => 0.7);
                int tiers = lodge ? 2 : 4;
                double y0 = sp.CrownBase, y1 = plan.CrownTop;
                for (int k = 0; k < tiers; k++)
                {
                    double ta = (double)k / tiers, tb = (double)(k + 1) / tiers;
                    double ya = Lerp(y0, y1, ta), yb = Lerp(y0, y1, tb);
                    double rr = 0;
                    foreach (var w in plan.Whorls) if (w.Y >= ya - 0.02 && w.Y < yb + 0.02) rr = Math.Max(rr, w.R);
                    if (rr == 0) rr = R * CrownProfile(form, ta);
                    double top = k == tiers - 1 ? (plan.Top == "broken" ? y1 : form == TreeForm.Limber ? y1 : 1) : Lerp(y0, y1, Math.Min(1, tb + 0.18));
                    double droop = form == TreeForm.Spruce ? 0.35 : form == TreeForm.Fir ? 0.12 : lodge ? 0 : form == TreeForm.Hemlock ? 0.3 : form == TreeForm.Limber ? -0.05 : 0.15;
                    if (form == TreeForm.Limber && k == tiers - 1) Blob(b, 0, ya, 0, rr, (top - ya) * 0.6, 0.03, 5, r() * 6.28, dense, c);
                    else StarCone(b, ya - (form == TreeForm.Spruce ? 0.03 : 0.015), top, rr * (lodge ? 0.9 : 0.86), 5, r() * 6.28, droop, dense, c, 0.6, 0, 0, lodge && k == 0 ? 0.1 : 0.25);
                }
            }
            else if (form == TreeForm.Krummholz)
            {
                for (int i = 0; i < Math.Min(3, plan.Clumps.Count); i++)
                {
                    var cl = plan.Clumps[i];
                    Blob(b, cl.X + cl.R * 0.35, cl.Y * 0.55, cl.Z, cl.R * 1.2, cl.Y * 0.45, cl.Y * 0.55, 5, r() * 6.28, dense, c);
                }
            }
            else if (form == TreeForm.Aspen)
            {
                Trunk(b, TrunkPath(plan, 2, plan.TrunkTop, 0.3), 5, bark, tn.Bark, _ => 0.9);
                var twig = TreeAtlas.CellRect(sp.Cells[0]);
                for (int k = 0; k < 3; k++)
                    Card(b, new V3(0, sp.CrownBase - 0.02, 0), new V3(0, 1, 0), 1 - sp.CrownBase, R * 2.0, k * Math.PI / 3 + 0.2, 0, twig, tn.Needle, (x, y, z, t) => 0.9, true, true);
            }
            else if (form == TreeForm.Hardwood)
            {
                Trunk(b, TrunkPath(plan, 1, plan.Fork + 0.03, 0.6), 5, bark, tn.Bark, _ => 0.85);
                foreach (var l in plan.Limbs) if (l.Pts.Count == 3) Tube(b, new[] { l.Pts[0], l.Pts[2] }, 4, bark, tn.Bark, _ => 0.85, false, t => 0.7 - 0.4 * t);
                var twig = TreeAtlas.CellRect(sp.Cells[0]);
                double bas = plan.Fork - 0.04;
                for (int k = 0; k < 4; k++)
                {
                    b.HoldK = 0.45;
                    Card(b, new V3(0, bas, 0), new V3(0, 1, 0), 1 - bas, R * 2.1, k * Math.PI / 4 + 0.2, 0, twig, tn.Needle, (x, y, z, t) => 0.9, true, true);
                    b.HoldK = 1;
                }
            }
            else if (form == TreeForm.Snag)
            {
                Trunk(b, TrunkPath(plan, 2, plan.TrunkTop, plan.Top == "broken" ? 0.5 : 0.05), 5, bark, tn.Bark, _ => 0.85, true);
                for (int i = 0; i < Math.Min(3, plan.Stubs.Count); i++)
                {
                    var st = plan.Stubs[i];
                    Tube(b, new[] { new Pt(0, st.Y, 0, sp.Trunk * 0.35), new Pt(Math.Cos(st.Az) * st.Len, st.Y - st.Len * 0.2, Math.Sin(st.Az) * st.Len, sp.Trunk * 0.05) }, 3, bark, tn.Bark, _ => 0.8);
                }
            }
            ApplyLean(b, plan);
            return b;
        }

        /// <summary>[species][variant] LOD0 and LOD1 (TS buildTreeGeometries) for the atlas's cell and bark means</summary>
        public static (KitMesh[][] lod0, KitMesh[][] lod1) Build(SpeciesRule species, double[] cellMean, double[] barkMean) =>
            (Meshes(species, p => Lod0(p, cellMean, barkMean, false)), Meshes(species, p => Lod1(p, cellMean, barkMean)));

        /// <summary>[species][variant] LOD0 with each bent branch card as one quad (<see cref="KitBuilder.Chords"/>), for mid distance</summary>
        public static KitMesh[][] Lod0Chords(SpeciesRule species, double[] cellMean, double[] barkMean) =>
            Meshes(species, p => Lod0(p, cellMean, barkMean, true));

        /// <summary>one LOD's mesh per species and variant, each from its seeded plan, with the FEAT-298 core where the form has one</summary>
        static KitMesh[][] Meshes(SpeciesRule species, Func<Plan, KitBuilder> lod)
        {
            int n = TreeSpecies.Count;
            var meshes = new KitMesh[n][];
            for (int s = 0; s < n; s++)
            {
                var sp = TreeSpecies.All[s];
                double R = species.CrownRatio[s];
                meshes[s] = new KitMesh[Variants];
                for (int v = 0; v < Variants; v++)
                {
                    var plan = MakePlan(sp, R, v);
                    var b = lod(plan);
                    if (sp.Form != TreeForm.Krummholz && sp.Form != TreeForm.Snag)
                    {
                        double lx = Math.Tan(plan.Lean) * Math.Cos(plan.LeanAz), lz = Math.Tan(plan.Lean) * Math.Sin(plan.LeanAz);
                        b.Core = new[] { R, Math.Min(0.5 * R, sp.Trunk * CORE_K), lx, lz };
                    }
                    meshes[s][v] = b.Build(R);
                }
            }
            return meshes;
        }

        /// <summary>the impostor frame's half-width per species in crown radii: every LOD0 variant's widest point, times 1.04</summary>
        public static double[] HalfWidths(KitMesh[][] lod0)
        {
            var hw = new double[lod0.Length];
            for (int s = 0; s < lod0.Length; s++)
            {
                double w = 1;
                foreach (var m in lod0[s]) for (int i = 0; i < m.Pos.Length; i += 3) w = Math.Max(w, Math.Max(Math.Abs(m.Pos[i]), Math.Abs(m.Pos[i + 2])));
                hw[s] = w * 1.04;
            }
            return hw;
        }
    }
}
