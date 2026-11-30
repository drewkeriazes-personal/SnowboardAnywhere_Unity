using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>
    /// FEAT-442 (U-53): mapbox earcut 2.2.4 as three.js ships it (THREE.ShapeUtils.triangulateShape with no holes), so a
    /// roof gets the same triangles as in TS. The z-order hash TS uses past 80 points only speeds up the ear test (it
    /// checks the same points), so it is left out.
    /// </summary>
    public static class Earcut
    {
        sealed class Node
        {
            public readonly int i;
            public readonly double x, y;
            public Node prev, next;
            public Node(int i, double x, double y) { this.i = i; this.x = x; this.y = y; }
        }

        /// <summary>triangles over a ring of [x, y] points, as vertex indices, three per triangle</summary>
        public static List<int> Triangulate(IReadOnlyList<double[]> pts)
        {
            var tris = new List<int>();
            var outer = LinkedList(pts);
            if (outer == null || outer.next == outer.prev) return tris;
            EarcutLinked(outer, tris, 0);
            return tris;
        }

        static Node LinkedList(IReadOnlyList<double[]> pts)
        {
            double sum = 0;
            for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++) sum += (pts[j][0] - pts[i][0]) * (pts[i][1] + pts[j][1]);
            Node last = null;
            if (sum > 0) for (int i = 0; i < pts.Count; i++) last = Insert(i, pts[i], last);
            else for (int i = pts.Count - 1; i >= 0; i--) last = Insert(i, pts[i], last);
            if (last != null && Equals(last, last.next)) { Remove(last); last = last.next; }
            return last;
        }

        static Node Filter(Node start, Node end = null)
        {
            if (start == null) return start;
            end ??= start;
            var p = start;
            bool again;
            do
            {
                again = false;
                if (Equals(p, p.next) || Area(p.prev, p, p.next) == 0)
                {
                    Remove(p);
                    p = end = p.prev;
                    if (p == p.next) break;
                    again = true;
                }
                else p = p.next;
            } while (again || p != end);
            return end;
        }

        static void EarcutLinked(Node ear, List<int> tris, int pass)
        {
            if (ear == null) return;
            var stop = ear;
            while (ear.prev != ear.next)
            {
                Node prev = ear.prev, next = ear.next;
                if (IsEar(ear))
                {
                    tris.Add(prev.i); tris.Add(ear.i); tris.Add(next.i);
                    Remove(ear);
                    ear = next.next;
                    stop = next.next;
                    continue;
                }
                ear = next;
                if (ear == stop)
                {
                    if (pass == 0) EarcutLinked(Filter(ear), tris, 1);
                    else if (pass == 1) EarcutLinked(CureLocalIntersections(Filter(ear), tris), tris, 2);
                    else SplitEarcut(ear, tris);
                    break;
                }
            }
        }

        static bool IsEar(Node ear)
        {
            Node a = ear.prev, b = ear, c = ear.next;
            if (Area(a, b, c) >= 0) return false;
            double x0 = Math.Min(a.x, Math.Min(b.x, c.x)), y0 = Math.Min(a.y, Math.Min(b.y, c.y));
            double x1 = Math.Max(a.x, Math.Max(b.x, c.x)), y1 = Math.Max(a.y, Math.Max(b.y, c.y));
            for (var p = c.next; p != a; p = p.next)
                if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1 && InTriangle(a.x, a.y, b.x, b.y, c.x, c.y, p.x, p.y) && Area(p.prev, p, p.next) >= 0)
                    return false;
            return true;
        }

        static Node CureLocalIntersections(Node start, List<int> tris)
        {
            var p = start;
            do
            {
                Node a = p.prev, b = p.next.next;
                if (!Equals(a, b) && Intersects(a, p, p.next, b) && LocallyInside(a, b) && LocallyInside(b, a))
                {
                    tris.Add(a.i); tris.Add(p.i); tris.Add(b.i);
                    Remove(p);
                    Remove(p.next);
                    p = start = b;
                }
                p = p.next;
            } while (p != start);
            return Filter(p);
        }

        static void SplitEarcut(Node start, List<int> tris)
        {
            var a = start;
            do
            {
                for (var b = a.next.next; b != a.prev; b = b.next)
                {
                    if (a.i == b.i || !IsValidDiagonal(a, b)) continue;
                    var c = Split(a, b);
                    a = Filter(a, a.next);
                    c = Filter(c, c.next);
                    EarcutLinked(a, tris, 0);
                    EarcutLinked(c, tris, 0);
                    return;
                }
                a = a.next;
            } while (a != start);
        }

        static bool InTriangle(double ax, double ay, double bx, double by, double cx, double cy, double px, double py) =>
            (cx - px) * (ay - py) >= (ax - px) * (cy - py) && (ax - px) * (by - py) >= (bx - px) * (ay - py) && (bx - px) * (cy - py) >= (cx - px) * (by - py);

        static bool IsValidDiagonal(Node a, Node b) =>
            a.next.i != b.i && a.prev.i != b.i && !IntersectsPolygon(a, b) &&
            (LocallyInside(a, b) && LocallyInside(b, a) && MiddleInside(a, b) && (Area(a.prev, a, b.prev) != 0 || Area(a, b.prev, b) != 0) ||
             Equals(a, b) && Area(a.prev, a, a.next) > 0 && Area(b.prev, b, b.next) > 0);

        static double Area(Node p, Node q, Node r) => (q.y - p.y) * (r.x - q.x) - (q.x - p.x) * (r.y - q.y);

        static bool Equals(Node a, Node b) => a.x == b.x && a.y == b.y;

        static bool Intersects(Node p1, Node q1, Node p2, Node q2)
        {
            int o1 = Math.Sign(Area(p1, q1, p2)), o2 = Math.Sign(Area(p1, q1, q2)), o3 = Math.Sign(Area(p2, q2, p1)), o4 = Math.Sign(Area(p2, q2, q1));
            if (o1 != o2 && o3 != o4) return true;
            return o1 == 0 && OnSegment(p1, p2, q1) || o2 == 0 && OnSegment(p1, q2, q1) || o3 == 0 && OnSegment(p2, p1, q2) || o4 == 0 && OnSegment(p2, q1, q2);
        }

        static bool OnSegment(Node p, Node q, Node r) =>
            q.x <= Math.Max(p.x, r.x) && q.x >= Math.Min(p.x, r.x) && q.y <= Math.Max(p.y, r.y) && q.y >= Math.Min(p.y, r.y);

        static bool IntersectsPolygon(Node a, Node b)
        {
            var p = a;
            do
            {
                if (p.i != a.i && p.next.i != a.i && p.i != b.i && p.next.i != b.i && Intersects(p, p.next, a, b)) return true;
                p = p.next;
            } while (p != a);
            return false;
        }

        static bool LocallyInside(Node a, Node b) =>
            Area(a.prev, a, a.next) < 0 ? Area(a, b, a.next) >= 0 && Area(a, a.prev, b) >= 0 : Area(a, b, a.prev) < 0 || Area(a, a.next, b) < 0;

        static bool MiddleInside(Node a, Node b)
        {
            var p = a;
            bool inside = false;
            double px = (a.x + b.x) / 2, py = (a.y + b.y) / 2;
            do
            {
                if (p.y > py != p.next.y > py && p.next.y != p.y && px < (p.next.x - p.x) * (py - p.y) / (p.next.y - p.y) + p.x) inside = !inside;
                p = p.next;
            } while (p != a);
            return inside;
        }

        static Node Split(Node a, Node b)
        {
            Node a2 = new Node(a.i, a.x, a.y), b2 = new Node(b.i, b.x, b.y), an = a.next, bp = b.prev;
            a.next = b; b.prev = a;
            a2.next = an; an.prev = a2;
            b2.next = a2; a2.prev = b2;
            bp.next = b2; b2.prev = bp;
            return b2;
        }

        static Node Insert(int i, double[] pt, Node last)
        {
            var p = new Node(i, pt[0], pt[1]);
            if (last == null) { p.prev = p; p.next = p; }
            else { p.next = last.next; p.prev = last; last.next.prev = p; last.next = p; }
            return p;
        }

        static void Remove(Node p) { p.next.prev = p.prev; p.prev.next = p.next; }
    }
}
