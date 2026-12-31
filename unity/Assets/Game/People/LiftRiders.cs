using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>One rider seated on a lift's carrier: which carrier, where on it, which way they face and how they look.</summary>
    public readonly struct LiftSeat
    {
        public readonly int Carrier;
        /// <summary>the rider origin in the carrier's model space (Unity metres: origin at the grip, -z up the line)</summary>
        public readonly float X, Y, Z;
        /// <summary>faces back down the line (a cabin's front bench); else up it</summary>
        public readonly bool FacesBack;
        /// <summary>in a gondola cabin (the gear in the rack outside); else on a chair</summary>
        public readonly bool Cabin;
        public readonly bool Skis;
        public readonly int Outfit;
        /// <summary>which person he is (<see cref="Wardrobe.Row"/>, <see cref="Wardrobe.Height"/>)</summary>
        public readonly int Who;
        /// <summary>the carrier's distance from the focus (m, on the map)</summary>
        public readonly double Distance;

        public LiftSeat(int carrier, float x, float y, float z, bool facesBack, bool cabin, bool skis, int outfit, int who, double distance)
        {
            Carrier = carrier; X = x; Y = y; Z = z; FacesBack = facesBack; Cabin = cabin; Skis = skis; Outfit = outfit; Who = who;
            Distance = distance;
        }
    }

    /// <summary>
    /// Who rides the lifts with the other riders on: a share of the chairs' and cabins' seats on the way up, from the loading
    /// point to the unloading point (the span the player rides seated), busier where the crowd is (its expected riders round
    /// the lift's loading point, the base greens' boost included). A carrier's riders are drawn from a hash of the lift, the
    /// carrier and its lap (counted from the bottom bull wheel), so they stay put all the way up, are drawn again each trip,
    /// and a still at a pinned time shows the same riders every run. Engine-free; <see cref="CrowdView"/> draws them.
    /// </summary>
    public sealed class LiftRiders
    {
        /// <summary>
        /// The share of seats taken: Quiet on a lift with no crowd at its foot, rising toward Full as the expected crowd
        /// there grows past BusyE (taste calls: a summit chair runs quiet, a base quad on a holiday near full)
        /// </summary>
        public const double Quiet = 0.1, Full = 0.75, BusyE = 8;
        /// <summary>riders are drawn on carriers this near the focus (m): a 1 m figure is about 3 px there at 1080p</summary>
        public const double DrawR = 350;
        /// <summary>riders in a cabin, which show only through its near version's glass: solid from here on (m, BuiltDetail)</summary>
        public const double CabinDrawR = 100;
        /// <summary>about a third of riders on a board, as the crowd (<see cref="Crowd"/>'s Make)</summary>
        public const double SkiShare = 0.7;
        /// <summary>a cabin's seats: four a bench, two benches facing each other</summary>
        public const int CabinSeats = 8;

        readonly IReadOnlyList<LiftRuntime> _lifts;
        readonly double[] _expected;
        readonly int[] _salt;
        readonly double[] _at = new double[3];

        /// <param name="lifts">the lifts, in the order their index is asked by (LiftNetwork.All)</param>
        /// <param name="lines">the crowd's runs, whose expected riders round each loading point set how busy its lift is</param>
        public LiftRiders(IReadOnlyList<LiftRuntime> lifts, CrowdLines lines)
        {
            _lifts = lifts;
            _expected = new double[lifts.Count];
            _salt = new int[lifts.Count];
            var scratch = new List<CrowdSlot>();
            for (int i = 0; i < lifts.Count; i++)
            {
                var l = lifts[i];
                _expected[i] = lines.Expected(l.bottom[0], l.bottom[1], CrowdLines.BaseR, scratch);
                _salt[i] = unchecked((int)Hash.fnv1a($"{l.feature.Name}|{l.feature.Type}|{i}"));
            }
        }

        /// <summary>the share of lift i's seats taken at the Rider density's <paramref name="scale"/> (Few 0.5, Busy 2)</summary>
        public double Share(int i, double scale) => Quiet + (Full - Quiet) * (1 - Math.Exp(-_expected[i] * scale / BusyE));

        /// <summary>
        /// Lift i's seated riders at <paramref name="time"/> (the carriers' clock) into <paramref name="into"/> (cleared
        /// first), at <paramref name="crowd"/>'s Rider density: none while the crowd is off (Settings > Other riders, or
        /// `-people off`), on a surface lift or carpet, on the way down, outside the load points, on carrier
        /// <paramref name="hidden"/> (the player's own, -1 none) or past DrawR (a cabin: CabinDrawR) from the focus (fx, fy).
        /// </summary>
        public void Fill(int i, double time, int hidden, double fx, double fy, Crowd crowd, List<LiftSeat> into)
        {
            into.Clear();
            var l = _lifts[i];
            bool cabin = l.kind == LiftKind.gondola;
            if (!crowd.Enabled || (!cabin && l.kind != LiftKind.chair) || l.nCarriers == 0 || l.spacing <= 0) return;
            double loop = 2 * l.length, bottom = l.upFromA ? 0 : l.length, share = Share(i, crowd.DensityScale);
            int seats = cabin ? CabinSeats : l.seats;
            for (int k = 0; k < l.nCarriers; k++)
            {
                if (k == hidden) continue;
                // how far the carrier is past the bottom bull wheel, and its lap: the up rope runs from 0 to the length
                double p = k * l.spacing + time * l.speed + l.offset + l.shift - bottom;
                double lap = Math.Floor(p / loop), q = p - lap * loop;
                if (q < LiftLine.LOAD_OFFSET || q > l.length - LiftLine.LOAD_OFFSET) continue;
                l.CarrierAt(k, time, _at);
                double d = Geom2D.Length(_at[0] - fx, _at[1] - fy);
                if (d > (cabin ? CabinDrawR : DrawR)) continue;
                int first = into.Count;
                for (int s = 0; s < seats; s++)
                {
                    double trip = lap * 16 + s;
                    if (Hash.treeLine01(_salt[i], k, trip) >= share) continue;
                    bool skis = Hash.treeLine01(_salt[i] + 1, k, trip) < SkiShare;
                    int outfits = Wardrobe.All.Count, outfit = Math.Min(outfits - 1, (int)(Hash.treeLine01(_salt[i] + 2, k, trip) * outfits));
                    // no two side by side match; a plain loop, for this runs every frame and Wardrobe.Unworn takes a closure
                    for (int n = 0; n < outfits && WornBeside(into, first, outfit); n++) outfit = (outfit + 1) % outfits;
                    int who = (int)(Hash.treeLine01(_salt[i] + 3, k, trip) * 1000);
                    into.Add(Seat(k, s, seats, cabin, skis, outfit, who, d));
                }
            }
        }

        /// <summary>somebody on the carrier whose riders start at `first` has it on</summary>
        static bool WornBeside(List<LiftSeat> seated, int first, int outfit)
        {
            for (int i = first; i < seated.Count; i++) if (seated[i].Outfit == outfit) return true;
            return false;
        }

        /// <summary>
        /// Seat s of a carrier: on a chair, spread across its bench facing up the line, the rider origin SEAT_TOP under
        /// the seat top (as the player's own chair seats them); in a cabin, four a bench, the back bench facing up the line
        /// and the front one facing down it
        /// </summary>
        public static LiftSeat Seat(int carrier, int s, int seats, bool cabin, bool skis, int outfit, int who, double distance)
        {
            if (!cabin)
            {
                double w = LiftRuntime.ChairWidth(seats);
                return new LiftSeat(carrier, (float)(-w / 2 + w / seats * (s + 0.5)),
                    (float)(LiftRuntime.CHAIR_SEAT_TOP - LiftRuntime.SEAT_TOP), 0, false, false, skis, outfit, who, distance);
            }
            const int perBench = CabinSeats / 2;
            double bench = LiftRuntime.CABIN_W - 0.2; // the bench's length across the cabin (LiftKit.CabinShell)
            bool front = s >= perBench;
            double x = -bench / 2 + bench / perBench * (s % perBench + 0.5);
            double y = LiftRuntime.CABIN_FLOOR_Y + LiftRuntime.CABIN_BENCH_H - LiftRuntime.SEAT_TOP;
            double z = front ? -LiftRuntime.CABIN_SEAT_Z : LiftRuntime.CABIN_SEAT_Z;
            return new LiftSeat(carrier, (float)x, (float)y, (float)z, front, true, skis, outfit, who, distance);
        }
    }
}
