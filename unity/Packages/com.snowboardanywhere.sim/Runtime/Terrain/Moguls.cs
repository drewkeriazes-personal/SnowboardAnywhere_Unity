using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// FEAT-059 / FEAT-147 / FEAT-268: the shape of a mogul field, a port of TS game/src/terrain/Moguls.ts (the GLSL copy
    /// is the renderer's, U-43). The pack says where fields are and how strong; this turns that into a height in pack metres,
    /// aligned to the local downhill direction: rider lines down the fall line in 40 m anchor cells, blended with a
    /// variance-preserving mix, sized by the slope, and broken up on a worn tree line. Pure functions, safe on any thread
    /// (the scratch is per thread: the terrain's workers build the bumps while the sim rides them, U-43).
    /// </summary>
    public static class Moguls
    {
        public const double MOGUL_TURN_MIN = 4, MOGUL_TURN_MAX = 7;
        /// <summary>tallest bump the client draws, m</summary>
        public const double MOGUL_MAX_AMP = 1.8;
        public const double MOGUL_CREEP_M_PER_DAY = 0.08;
        /// <summary>half-width of the central difference the fall line is measured over, m (BUG-064)</summary>
        public const double MOGUL_FALL_D = 30;
        public const double WORN_K = 0.45;
        public const double MOGUL_CELL = 40;
        public const int MOGUL_REGION = 2;

        const double SIZE_LO = 0.55, SIZE_HI = 1.38, SIZE_DEG0 = 16, SIZE_DEG1 = 32, VAR = MogulShape.PortedVariety;
        public const double LINE_SPACING = 0.3, LINE_SIDE = 1.2, LINE_VAR = 0.45, LINE_FADE_P = 0.15, LINE_FADE_P_FLAT = 0.8, LINE_FADE = 0.85;
        public const double LINE_STEEP_SPACING = 1.3, LINE_STEEP_DEG = 25, LINE_FLAT_DEG = 15, LINE_FLAT_AMP = 0.3;
        const double FADE_EDGE = 0.05, WF_REF = 1.7, JITTER_CELL = 25, JITTER_U = 0.8, JITTER_V = 0.8, N_MEAN = 0.33;
        const double CAP_KNEE = 1.1;
        /// <summary>the share of the bump spacing a shelf's lip drops over: on a 30 degree pitch at 5 m spacing a level shelf
        /// steps down about 2 m at 60 to 70 degrees</summary>
        const double SHELF_DROP = 0.3;
        /// <summary>degrees of pitch the shelves come in over (<see cref="shelfPitch"/>), and their share below that</summary>
        const double SHELF_DEG0 = 22, SHELF_DEG1 = 38, SHELF_LIGHT = 0.35;
        /// <summary>
        /// degrees of pitch <see cref="MogulShape.Tight"/> comes in over, and the share the bump spacing shrinks by at full
        /// tight: 4 to 7 m becomes 2.4 to 4.2 m, the 3 to 4 m of real steep fields
        /// </summary>
        const double TIGHT_DEG0 = 25, TIGHT_DEG1 = 40, TIGHT_MAX = 0.4;
        /// <summary>the share of the lane next to its line where a shelf's lip bends round to its neighbour's</summary>
        const double SHELF_BEND = 0.5;
        /// <summary>the share of a shelf's step left in the trough between bumps: none, so the lips end at the rut a rider
        /// turns round instead of hooking through it</summary>
        const double SHELF_TROUGH = 0;
        /// <summary>the most of the lane's widening and narrowing a full shelf replaces, so shelves keep the bumps' variety
        /// in size and spacing</summary>
        const double SHELF_WAVE = 0.5;

        /// <summary>bump height in metres per unit amplitude for a slope of `slopeTan` (rise over run)</summary>
        public static double mogulSize(double slopeTan)
        {
            double d = Math.Atan(Math.Abs(slopeTan)) * (180 / Math.PI);
            double t = Math.Min(1, Math.Max(0, (d - SIZE_DEG0) / (SIZE_DEG1 - SIZE_DEG0)));
            return SIZE_LO + (SIZE_HI - SIZE_LO) * t * t * (3 - 2 * t);
        }

        /// <summary>
        /// the share of <see cref="MogulShape.Shelf"/> a pitch gets: riders brake into shelves on the steep and flow round
        /// rounded bumps on a moderate black, so a light touch up to SHELF_DEG0 and all of it from SHELF_DEG1
        /// </summary>
        public static double shelfPitch(double slopeTan) =>
            SHELF_LIGHT + (1 - SHELF_LIGHT) * Geom2D.SmoothStep(Math.Atan(Math.Abs(slopeTan)) * (180 / Math.PI), SHELF_DEG0, SHELF_DEG1);

        /// <summary>how much of <see cref="MogulShape.Tight"/> a pitch gets: none to TIGHT_DEG0, all of it from TIGHT_DEG1</summary>
        public static double tightPitch(double slopeTan) =>
            Geom2D.SmoothStep(Math.Atan(Math.Abs(slopeTan)) * (180 / Math.PI), TIGHT_DEG0, TIGHT_DEG1);

        /// <summary>FEAT-268: 0 at LINE_FLAT_DEG of pitch and gentler .. 1 from LINE_STEEP_DEG</summary>
        public static double lineSteep(double slopeTan) =>
            Geom2D.SmoothStep(Math.Atan(Math.Abs(slopeTan)) * (180 / Math.PI), LINE_FLAT_DEG, LINE_STEEP_DEG);

        /// <summary>the share of a tree line's bump height left at this pitch, `line` its pattern weight (1 off the lines)</summary>
        public static double lineEase(double slopeTan, double line) => line > 0 ? 1 - line * (1 - LINE_FLAT_AMP) * (1 - lineSteep(slopeTan)) : 1;

        /// <summary>the integer hash the mogul field and the tree lines share, in uint32 arithmetic (the shader's mogHash)</summary>
        internal static uint hashBits(int a, int b, int c)
        {
            uint h = unchecked((uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 1442695041u);
            h = unchecked((h ^ (h >> 13)) * 1274126177u);
            return h ^ (h >> 16);
        }

        /// <summary>cheap 2D hash to -1..1</summary>
        static double hash(int ix, int iy, int salt) => (hashBits(ix, iy, salt) & 0xffff) / 32767.5 - 1;

        static double h01(int ix, int iy, int salt) => 0.5 + 0.5 * hash(ix, iy, salt);

        static int floor(double v) => (int)Math.Floor(v);

        /// <summary>bilinear value noise in -1..1 at a 25 m cell size; writes its slope into `g`</summary>
        static double jitter(double x, double y, int salt, double[] g)
        {
            double fx = x / JITTER_CELL, fy = y / JITTER_CELL;
            double fix = Math.Floor(fx), fiy = Math.Floor(fy);
            int ix = (int)fix, iy = (int)fiy;
            double tx = fx - fix, ty = fy - fiy;
            double sx = tx * tx * (3 - 2 * tx), sy = ty * ty * (3 - 2 * ty);
            double a = hash(ix, iy, salt), b = hash(ix + 1, iy, salt), c = hash(ix, iy + 1, salt), d = hash(ix + 1, iy + 1, salt);
            double lo = a * (1 - sx) + b * sx, hi = c * (1 - sx) + d * sx;
            g[0] = ((b - a) * (1 - sy) + (d - c) * sy) * 6 * tx * (1 - tx) / JITTER_CELL;
            g[1] = (hi - lo) * 6 * ty * (1 - ty) / JITTER_CELL;
            return lo * (1 - sy) + hi * sy;
        }

        static double cellBlend(double t)
        {
            double z = Math.Min(1, Math.Max(0, (t - 0.4) / 0.2));
            return z * z * (3 - 2 * z);
        }

        static double cellBlendD(double t)
        {
            double z = (t - 0.4) / 0.2;
            return z <= 0 || z >= 1 ? 0 : 30 * z * (1 - z);
        }

        /// <summary>one pattern region's rider lines (FEAT-147)</summary>
        sealed class Region
        {
            public int rx, ry, dom, domOff;
            public double lam, w, order, phi;
        }

        static Region region(int rx, int ry, Region o)
        {
            o.rx = rx; o.ry = ry;
            o.lam = MOGUL_TURN_MIN + (MOGUL_TURN_MAX - MOGUL_TURN_MIN) * h01(rx, ry, 11);
            o.w = o.lam * (0.62 + 0.2 * h01(rx, ry, 12));
            o.order = h01(rx, ry, 13);
            o.dom = h01(rx, ry, 16) < 0.3 ? 0 : 3 + floor(h01(rx, ry, 14) * 2.999);
            o.domOff = floor(h01(rx, ry, 15) * 4.999);
            o.phi = 6.2831853 * h01(rx, ry, 17);
            return o;
        }

        /// <summary>line i of region r at distance U down the fall line: [v across, dv/dU] into `o`</summary>
        static void line(Region r, int i, double U, double[] o)
        {
            bool dom = r.dom > 0 && (((i + r.domOff) % r.dom) + r.dom) % r.dom == 0;
            double loose = dom ? 0 : 1 - r.order;
            double lam = r.lam * (1 + 0.36 * loose * (h01(r.rx * 97 + i, r.ry, 21) - 0.5));
            double phi = r.phi + i * Math.PI + 2.2 * loose * (h01(r.rx * 97 + i, r.ry, 22) - 0.5);
            double a = r.w * (dom ? 0.42 : 0.24 + 0.14 * h01(r.rx * 97 + i, r.ry, 23));
            double kap = 6.2831853 / lam;
            double th = kap * U + phi;
            o[0] = i * r.w + a * Math.Sin(th);
            o[1] = a * kap * Math.Cos(th);
        }

        /// <summary>one thread's scratch (TS keeps these as module arrays)</summary>
        sealed class Scratch
        {
            public readonly Region[] REG = { new Region(), new Region(), new Region(), new Region() };
            public readonly double[] JG1 = new double[2], JG2 = new double[2], LA = new double[2], LB = new double[2], LC = new double[2];
            /// <summary>a cell's field and its shelf, each with its slopes (cellField)</summary>
            public readonly double[] CELL = new double[6];
            /// <summary>a lane's two lines further down the fall line, for <see cref="MogulShape.Drop"/></summary>
            public readonly double[] LD = new double[2], LE = new double[2];
        }

        /// <summary>
        /// The shape knobs every evaluation reads, the shader's through TerrainLod. Set it before the terrain builds: chunks
        /// already built keep the shape they were built with.
        /// </summary>
        public static MogulShape Shape { get; set; } = MogulShape.Ported;

        [ThreadStatic] static Scratch tls;

        /// <summary>
        /// one cell's field at local (U, V): [n, dn/dU, dn/dV, shelf, its dU, its dV] into CELL; `L` the tree line's pattern
        /// weight, `shelf` the share of the pitch the shelves cancel here, `shelfN` their rise per metre in bump-size units
        /// </summary>
        static void cellField(Scratch z, Region r, double U0, double V0, double L, double fadeP, MogulShape k, double shelf, double shelfN)
        {
            double[] LA = z.LA, LB = z.LB, LC = z.LC, CELL = z.CELL;
            double U = U0, V = V0, uU = 1, vU = 0;
            // a tree line's bumps (and with Wander any field's) sit off their even spacing by a random shift per half bump
            double spacing = L * LINE_SPACING;
            if (k.Wander > 0) spacing = Math.Min(MogulShape.MaxWander, spacing + k.Wander);
            if (spacing > 0)
            {
                double p = 2 * U0 / r.lam, pmd = Math.Floor(p), pf = p - pmd, ps = pf * pf * (3 - 2 * pf), pd = 6 * pf * (1 - pf);
                int pm = (int)pmd;
                double sa = hash(r.rx * 97, r.ry * 89 + pm, 32), sb = hash(r.rx * 97, r.ry * 89 + pm + 1, 32);
                double oa = hash(r.rx * 97, r.ry * 89 + pm, 33), ob = hash(r.rx * 97, r.ry * 89 + pm + 1, 33);
                U = U0 + spacing * 0.5 * r.lam * (sa + (sb - sa) * ps);
                uU = 1 + spacing * (sb - sa) * pd;
                V = V0 + L * LINE_SIDE * (oa + (ob - oa) * ps);
                vU = 2 * L * LINE_SIDE * (ob - oa) * pd / r.lam;
            }
            int i0 = floor(V / r.w);
            line(r, i0, U, LA); line(r, i0 + 1, U, LB);
            int j = i0;
            double[] lo = LA, hi = LB;
            if (V < LA[0]) { line(r, i0 - 1, U, LC); j = i0 - 1; lo = LC; hi = LA; }
            else if (V >= LB[0]) { line(r, i0 + 2, U, LC); j = i0 + 1; lo = LB; hi = LC; }
            double g = hi[0] - lo[0], gU = hi[1] - lo[1];
            double t = Math.Min(1, Math.Max(0, (V - lo[0]) / g));
            double tU = -(lo[1] + t * gU) / g, tV = 1 / g;
            double kb = U / r.lam, md = Math.Floor(kb), f = kb - md;
            int m = (int)md;
            double sf = f * f * (3 - 2 * f), sfU = 6 * f * (1 - f) / r.lam;
            double tw = t, twT = 1, twU = 0;
            if (k.Skew > 0) tw = skewLane(r, j, m, t, sf, sfU, k.Skew, out twT, out twU);
            double s = Math.Max(Math.Sin(Math.PI * tw), 1e-6);
            double sh = Math.Pow(s, 1.5), shW = 1.5 * Math.Sqrt(s) * Math.PI * Math.Cos(Math.PI * tw); // shW: dsh/dtw
            double shT = shW * twT, shU = shW * twU;
            double gw = g, gwU = gU;
            if (k.Drop > 0) gw = dropGap(z, r, j, U, k.Drop, out gwU);
            double q = gw / (r.w * WF_REF);
            double wf = q >= 1 ? 1 : Math.Pow(q, 1.5), wfG = q >= 1 ? 0 : 1.5 * Math.Sqrt(q) / (r.w * WF_REF);
            // a shelf's sawtooth takes over the bump's shape down the fall line from the lane's widening and narrowing
            if (shelf > 0) { wf += (1 - wf) * shelf * SHELF_WAVE; wfG *= 1 - shelf * SHELF_WAVE; }
            double vr = k.Variety + L * (LINE_VAR - VAR);
            double ka = 1 + vr * hash(r.rx * 97 + j, r.ry * 89 + m, 31), kz = 1 + vr * hash(r.rx * 97 + j, r.ry * 89 + m + 1, 31);
            if (L > 0)
            {
                ka *= 1 - L * LINE_FADE * Geom2D.SmoothStep(fadeP - h01(r.rx * 97 + j, r.ry * 89 + m, 34), -FADE_EDGE, FADE_EDGE);
                kz *= 1 - L * LINE_FADE * Geom2D.SmoothStep(fadeP - h01(r.rx * 97 + j, r.ry * 89 + m + 1, 34), -FADE_EDGE, FADE_EDGE);
            }
            double mult = ka + (kz - ka) * sf, multU = (kz - ka) * 6 * f * (1 - f) / r.lam;
            double nU = multU * wf * sh + mult * wfG * gwU * sh + mult * wf * shT * tU + mult * wf * shU, nV = mult * wf * shT * tV;
            CELL[0] = mult * wf * sh;
            CELL[1] = nU * uU + nV * vU;
            CELL[2] = nV;
            CELL[3] = CELL[4] = CELL[5] = 0;
            if (shelfN > 0)
            {
                // each step takes its bump's size, so the staircase is as uneven as the bumps
                shelfCell(r, j, U, t, tU, tV, sh, shT, shU, shelfN, uU, vU, CELL);
                CELL[4] = mult * CELL[4] + multU * uU * CELL[3];
                CELL[5] *= mult;
                CELL[3] *= mult;
            }
        }

        /// <summary>
        /// <see cref="MogulShape.Shelf"/> into CELL[3..5]: lane j's shelves, a smoothed sawtooth down the fall line in bump-size
        /// units, its lips straight across the lane and half a bump off its neighbours' (the phase steps by pi over the last
        /// <see cref="SHELF_BEND"/> of the lane, so the lips bend downhill into the trough a rider turns round), full height
        /// on the bump and <see cref="SHELF_TROUGH"/> of it in the trough. Continuous across the lane lines.
        /// </summary>
        static void shelfCell(Region r, int j, double U, double t, double tU, double tV, double sh, double shT, double shU,
            double shelfN, double uU, double vU, double[] CELL)
        {
            double zb = Math.Max(0, (t - 1 + SHELF_BEND) / SHELF_BEND); // 0 .. 1 through the bend
            double b = zb * zb * (3 - 2 * zb), bT = 6 * zb * (1 - zb) / SHELF_BEND;
            // alternate lanes step the phase up then back down by pi, so the lips zigzag (staggered) instead of lining up
            // into one long diagonal
            double odd = ((j % 2) + 2) % 2, dir = 1 - 2 * odd;
            double sw = shelfSaw(r, U, r.phi + (odd + dir * b) * Math.PI - Math.PI / 2, shelfN, out double swU, out double swP);
            double f = SHELF_TROUGH + (1 - SHELF_TROUGH) * sh, fT = (1 - SHELF_TROUGH) * shT;
            double pU = dir * Math.PI * bT * tU, pV = dir * Math.PI * bT * tV; // the phase's slopes through the bend
            double sU = (swU + swP * pU) * f + sw * (fT * tU + (1 - SHELF_TROUGH) * shU), sV = swP * pV * f + sw * fT * tV;
            CELL[3] = sw * f;
            CELL[4] = sU * uU + sV * vU;
            CELL[5] = sV;
        }

        /// <summary>
        /// The shelf ramp at `phase`, its slopes down the fall line (`swU`) and in the phase (`swP`): it rises at `shelfN`
        /// per metre (cancelling that share of the pitch: the shelf) for all but the last <see cref="SHELF_DROP"/> of the
        /// bump spacing, then drops back smoothly (the lip). Mean 0; phase -pi/2 puts the lip behind the lane's widest point.
        /// </summary>
        static double shelfSaw(Region r, double U, double phase, double shelfN, out double swU, out double swP)
        {
            double p = U / r.lam + phase / (2 * Math.PI), x = p - Math.Floor(p), size = shelfN * r.lam;
            double z = Math.Max(0, (x - 1 + SHELF_DROP) / SHELF_DROP);
            double dx = 1 - 6 * z * (1 - z) / SHELF_DROP; // d/dx of x - smoothstep(z)
            swU = size * dx / r.lam;
            swP = size * dx / (2 * Math.PI);
            return size * (x - z * z * (3 - 2 * z) - 0.5 * (1 - SHELF_DROP));
        }

        /// <summary>
        /// <see cref="MogulShape.Skew"/>: lane j's coordinate `t` warped to t + c t (1 - t), c per bump, so the crest sits off
        /// the lane's middle; the warped t, and its slopes in t and down the fall line (`sf` the bump blend, `sfU` its
        /// slope). The warp keeps a finite slope at both edges, so the lane lines stay smooth.
        /// </summary>
        static double skewLane(Region r, int j, int m, double t, double sf, double sfU, double skew, out double twT, out double twU)
        {
            double ca = skew * hash(r.rx * 97 + j, r.ry * 89 + m, 35), cz = skew * hash(r.rx * 97 + j, r.ry * 89 + m + 1, 35);
            double c = ca + (cz - ca) * sf;
            twT = 1 + c * (1 - 2 * t);
            twU = t * (1 - t) * (cz - ca) * sfU;
            return t + c * t * (1 - t);
        }

        /// <summary>
        /// <see cref="MogulShape.Drop"/>: lane j's width read a little further down the fall line where the lane narrows (the
        /// bump's downhill face) and a little behind where it widens, so the downhill face is the steep one. The lane's
        /// width is w - A sin(th), th below, ignoring a loose line's own spacing and phase. Returns it, its slope in `gwU`.
        /// </summary>
        static double dropGap(Scratch z, Region r, int j, double U, double drop, out double gwU)
        {
            double d = drop * (0.6 + 0.4 * h01(r.rx * 97 + j, r.ry, 37));
            double kap = 2 * Math.PI / r.lam, th = kap * U + r.phi + j * Math.PI;
            double uw = U + d * Math.Sin(th) / kap;
            line(r, j, uw, z.LD); line(r, j + 1, uw, z.LE);
            gwU = (z.LE[1] - z.LD[1]) * (1 + d * Math.Cos(th));
            return z.LE[0] - z.LD[0];
        }

        /// <summary>
        /// Bump height (0..MOGUL_MAX_AMP m with the ported <see cref="Shape"/>) at pack (x, y). `fallX, fallY` the downhill
        /// vector with the slope as its length, `amp` the field strength 0..1, `creepM` the uphill shift, `line` 0..1 how much
        /// of a tree line's pattern applies.
        /// </summary>
        public static double mogulHeight(double x, double y, double amp, double fallX, double fallY, double creepM, double line = 0) =>
            mogulEval(x, y, amp, fallX, fallY, creepM, line, null);

        /// <summary>height and its slope in one evaluation: [h, dh/dx, dh/dy] into `o`, returns h</summary>
        public static double mogulHeightGrad(double x, double y, double amp, double fallX, double fallY, double creepM, double[] o, double line = 0) =>
            mogulEval(x, y, amp, fallX, fallY, creepM, line, o);

        static double mogulEval(double x, double y, double amp, double fallX, double fallY, double creepM, double line, double[] o)
        {
            if (o != null) { o[0] = 0; o[1] = 0; o[2] = 0; }
            if (amp <= 0) return 0;
            var z = tls ??= new Scratch();
            var shape = Shape;
            double[] JG1 = z.JG1, JG2 = z.JG2, CELL = z.CELL;
            double l = Geom2D.Length(fallX, fallY);
            double size = mogulSize(l) * lineEase(l, line) * shape.Height, a = Math.Min(1, amp) * size;
            // tight: the whole pattern shrinks by `g` on the steep; the shelves' rise per pattern metre shrinks with it
            double g = shape.Tight > 0 ? 1 / (1 - TIGHT_MAX * shape.Tight * tightPitch(l)) : 1;
            double shelf = shape.Shelf * shelfPitch(l), shelfN = shelf > 0 && size > 0 ? shelf * l / size / g : 0;
            double steep = line > 0 ? lineSteep(l) : 1, fadeP = LINE_FADE_P_FLAT + (LINE_FADE_P - LINE_FADE_P_FLAT) * steep;
            double sU = 1 / (1 + line * (LINE_STEEP_SPACING - 1) * steep);
            double fx = 1, fy = 0;
            if (l > 1e-6) { fx = fallX / l; fy = fallY / l; }
            double ju = JITTER_U * jitter(x, y, 1, JG1), jv = JITTER_V * jitter(x, y, 2, JG2);
            double Ux = (fx + JITTER_U * JG1[0]) * sU * g, Uy = (fy + JITTER_U * JG1[1]) * sU * g;
            double Vx = (-fy + JITTER_V * JG2[0]) * g, Vy = (fx + JITTER_V * JG2[1]) * g;
            double gx = x / MOGUL_CELL - 0.5, gy = y / MOGUL_CELL - 0.5;
            double fix = Math.Floor(gx), fiy = Math.Floor(gy);
            int ix = (int)fix, iy = (int)fiy;
            double wx = cellBlend(gx - fix), wy = cellBlend(gy - fiy);
            double dwx = cellBlendD(gx - fix) / MOGUL_CELL, dwy = cellBlendD(gy - fiy) / MOGUL_CELL;
            double acc = 0, ww = 0, dax = 0, day = 0, dwx2 = 0, dwy2 = 0, shelfH = 0, shelfX = 0, shelfY = 0;
            for (int c = 0; c < 4; c++)
            {
                int ox = c & 1, oy = c >> 1;
                double wxc = ox != 0 ? wx : 1 - wx, wyc = oy != 0 ? wy : 1 - wy;
                double w = wxc * wyc;
                double dwdx = (ox != 0 ? dwx : -dwx) * wyc, dwdy = wxc * (oy != 0 ? dwy : -dwy);
                if (w <= 0 && dwdx == 0 && dwdy == 0) continue;
                double dx = x - (ix + ox + 0.5) * MOGUL_CELL, dy = y - (iy + oy + 0.5) * MOGUL_CELL;
                double u = dx * fx + dy * fy;
                double v = -dx * fy + dy * fx;
                var r = region(floor((ix + ox) / (double)MOGUL_REGION), floor((iy + oy) / (double)MOGUL_REGION), z.REG[c]);
                cellField(z, r, (u + creepM + ju) * sU * g, (v + jv) * g, line, fadeP, shape, shelf, shelfN);
                double dev = CELL[0] - N_MEAN;
                acc += w * dev; ww += w * w;
                if (o != null)
                {
                    double hx = CELL[1] * Ux + CELL[2] * Vx, hy = CELL[1] * Uy + CELL[2] * Vy;
                    dax += dwdx * dev + w * hx; day += dwdy * dev + w * hy;
                    dwx2 += w * dwdx; dwy2 += w * dwdy;
                }
                if (shelfN > 0)
                {
                    // the shelves blend linearly (the weights sum to 1) and stay out of the cap: a cap would round their lips
                    shelfH += w * CELL[3];
                    shelfX += dwdx * CELL[3] + w * (CELL[4] * Ux + CELL[5] * Vx);
                    shelfY += dwdy * CELL[3] + w * (CELL[4] * Uy + CELL[5] * Vy);
                }
            }
            double rs = 1 / Math.Sqrt(ww);
            double n = N_MEAN + acc * rs, k = 1;
            // the soft cap rides up with the height spread: the knee 0.2 below the tallest bump's 1 + Variety
            double knee = CAP_KNEE + (shape.Variety - VAR), top = 1 + shape.Variety;
            if (n > knee) { double d = (n - knee) / (top - knee); n = knee + (top - knee) * d / (1 + d); k = 1 / ((1 + d) * (1 + d)); }
            double h = a * n;
            if (shelfN > 0) h += a * shelfH;
            if (o != null)
            {
                double s = a * k * rs, t = acc * rs * rs;
                o[0] = h; o[1] = s * (dax - t * dwx2); o[2] = s * (day - t * dwy2);
                if (shelfN > 0) { o[1] += a * shelfX; o[2] += a * shelfY; }
            }
            return h;
        }

        /// <summary>unit fall direction at (x, y) from central differences of `baseH` at +-d m, into `o`; east on flat ground</summary>
        public static double[] fallFrom(Func<double, double, double> baseH, double x, double y, double[] o, double d = 6)
        {
            downhillFrom(baseH, x, y, o, d);
            double l = Geom2D.Length(o[0], o[1]);
            if (l < 1e-6) { o[0] = 1; o[1] = 0; return o; }
            o[0] /= l; o[1] /= l;
            return o;
        }

        /// <summary>downhill vector at (x, y), slope as its length, from central differences of `baseH` at +-d m, into `o`</summary>
        public static double[] downhillFrom(Func<double, double, double> baseH, double x, double y, double[] o, double d = MOGUL_FALL_D)
        {
            o[0] = -(baseH(x + d, y) - baseH(x - d, y)) / (2 * d);
            o[1] = -(baseH(x, y + d) - baseH(x, y - d)) / (2 * d);
            return o;
        }
    }
}
