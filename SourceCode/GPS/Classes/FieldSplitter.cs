// FieldSplitter.cs - Split a field boundary in two parts with a straight cut line
// parallel to a reference direction, so that the first part has a given area.
// Pure geometry: no dependency on the rest of AgOpenGPS, easy to test.
using System;
using System.Collections.Generic;

namespace AgOpenGPS
{
    public struct SplitPoint
    {
        public double E;
        public double N;

        public SplitPoint(double e, double n)
        {
            E = e;
            N = n;
        }
    }

    public class SplitResult
    {
        public List<SplitPoint> OuterA = new List<SplitPoint>();
        public List<SplitPoint> OuterB = new List<SplitPoint>();
        public List<List<SplitPoint>> HolesA = new List<List<SplitPoint>>();
        public List<List<SplitPoint>> HolesB = new List<List<SplitPoint>>();
        public List<int> HoleIndexA = new List<int>();
        public List<int> HoleIndexB = new List<int>();
        public double AreaA;
        public double AreaB;

        // Cut line value along the normal, and distance from the reference line (m)
        public double CutValue;
        public double DistanceFromReference;
        public bool TargetReached;
    }

    public static class FieldSplitter
    {
        // Signed area, positive when counter clockwise in (E, N) axes
        public static double SignedArea(IList<SplitPoint> poly)
        {
            if (poly == null || poly.Count < 3) return 0;
            double a = 0;
            int j = poly.Count - 1;
            for (int i = 0; i < poly.Count; j = i++)
            {
                a += (poly[j].E * poly[i].N) - (poly[i].E * poly[j].N);
            }
            return a * 0.5;
        }

        public static double Area(IList<SplitPoint> poly)
        {
            return Math.Abs(SignedArea(poly));
        }

        // Unit direction of an AgOpenGPS heading (radians, 0 = north, clockwise)
        public static SplitPoint Direction(double heading)
        {
            return new SplitPoint(Math.Sin(heading), Math.Cos(heading));
        }

        // Keep the part of the polygon where (p . n) <= c (Sutherland-Hodgman, one plane)
        public static List<SplitPoint> ClipHalfPlane(IList<SplitPoint> poly, SplitPoint n, double c)
        {
            var result = new List<SplitPoint>();
            if (poly == null || poly.Count < 3) return result;

            SplitPoint prev = poly[poly.Count - 1];
            double prevVal = (prev.E * n.E) + (prev.N * n.N) - c;

            for (int i = 0; i < poly.Count; i++)
            {
                SplitPoint cur = poly[i];
                double curVal = (cur.E * n.E) + (cur.N * n.N) - c;
                bool curIn = curVal <= 0;
                bool prevIn = prevVal <= 0;

                if (curIn != prevIn)
                {
                    double t = prevVal / (prevVal - curVal);
                    result.Add(new SplitPoint(prev.E + ((cur.E - prev.E) * t), prev.N + ((cur.N - prev.N) * t)));
                }
                if (curIn) result.Add(cur);

                prev = cur;
                prevVal = curVal;
            }

            return result;
        }

        // Area of part A (side p . n <= c): outer clipped minus holes clipped
        public static double AreaBelow(IList<SplitPoint> outer, IList<List<SplitPoint>> holes, SplitPoint n, double c)
        {
            double a = Area(ClipHalfPlane(outer, n, c));
            if (holes != null)
            {
                foreach (var h in holes)
                {
                    a -= Area(ClipHalfPlane(h, n, c));
                }
            }
            return Math.Max(0, a);
        }

        public static double NetArea(IList<SplitPoint> outer, IList<List<SplitPoint>> holes)
        {
            double a = Area(outer);
            if (holes != null)
            {
                foreach (var h in holes) a -= Area(h);
            }
            return Math.Max(0, a);
        }

        // Normal pointing to the field interior for the boundary edge p1-p2
        public static SplitPoint InwardNormal(IList<SplitPoint> outer, SplitPoint p1, SplitPoint p2)
        {
            double dx = p2.E - p1.E;
            double dy = p2.N - p1.N;
            double len = Math.Sqrt((dx * dx) + (dy * dy));
            if (len < 1e-9) return new SplitPoint(1, 0);
            dx /= len;
            dy /= len;

            var left = new SplitPoint(-dy, dx);
            var mid = new SplitPoint((p1.E + p2.E) * 0.5, (p1.N + p2.N) * 0.5);

            // Test a point just beside the edge, then a bit further if needed
            foreach (double step in new[] { 0.5, 2.0, 10.0 })
            {
                bool inLeft = IsInside(outer, new SplitPoint(mid.E + (left.E * step), mid.N + (left.N * step)));
                bool inRight = IsInside(outer, new SplitPoint(mid.E - (left.E * step), mid.N - (left.N * step)));
                if (inLeft != inRight) return inLeft ? left : new SplitPoint(-left.E, -left.N);
            }

            // Fallback: towards the centre of the field
            double ce = 0;
            double cn = 0;
            foreach (var p in outer)
            {
                ce += p.E;
                cn += p.N;
            }
            ce /= outer.Count;
            cn /= outer.Count;
            bool towards = ((ce - mid.E) * left.E) + ((cn - mid.N) * left.N) >= 0;
            return towards ? left : new SplitPoint(-left.E, -left.N);
        }

        // Even-odd point in polygon test
        public static bool IsInside(IList<SplitPoint> poly, SplitPoint pt)
        {
            bool inside = false;
            int j = poly.Count - 1;
            for (int i = 0; i < poly.Count; j = i++)
            {
                if ((poly[i].N > pt.N) != (poly[j].N > pt.N))
                {
                    double x = poly[i].E + ((pt.N - poly[i].N) * (poly[j].E - poly[i].E) / (poly[j].N - poly[i].N));
                    if (pt.E < x) inside = !inside;
                }
            }
            return inside;
        }

        // Normal of a heading, on the same side as a previous normal
        public static SplitPoint NormalForHeading(double heading, SplitPoint sameSideAs)
        {
            SplitPoint u = Direction(heading);
            var n = new SplitPoint(u.N, -u.E);
            if ((n.E * sameSideAs.E) + (n.N * sameSideAs.N) < 0)
            {
                n = new SplitPoint(-n.E, -n.N);
            }
            return n;
        }

        // Find the cut line parallel to the reference line so that part A, measured
        // from the reference side, has the target area (m2)
        public static SplitResult Split(IList<SplitPoint> outer, IList<List<SplitPoint>> holes,
            SplitPoint refPoint, SplitPoint normal, double targetArea)
        {
            var res = new SplitResult();
            if (outer == null || outer.Count < 3) return res;

            double minC = double.MaxValue;
            double maxC = double.MinValue;
            foreach (var p in outer)
            {
                double v = (p.E * normal.E) + (p.N * normal.N);
                if (v < minC) minC = v;
                if (v > maxC) maxC = v;
            }

            double total = NetArea(outer, holes);
            double lo = minC;
            double hi = maxC;

            if (targetArea <= 0)
            {
                hi = minC;
            }
            else if (targetArea >= total)
            {
                lo = maxC;
            }
            else
            {
                for (int i = 0; i < 80; i++)
                {
                    double mid = 0.5 * (lo + hi);
                    if (AreaBelow(outer, holes, normal, mid) < targetArea) lo = mid;
                    else hi = mid;
                    if (hi - lo < 0.0005) break;
                }
            }

            double c = 0.5 * (lo + hi);
            if (targetArea >= total) c = maxC;
            if (targetArea <= 0) c = minC;

            var minus = new SplitPoint(-normal.E, -normal.N);
            res.CutValue = c;
            res.DistanceFromReference = c - ((refPoint.E * normal.E) + (refPoint.N * normal.N));
            res.OuterA = Clean(ClipHalfPlane(outer, normal, c));
            res.OuterB = Clean(ClipHalfPlane(outer, minus, -c));

            if (holes != null)
            {
                for (int i = 0; i < holes.Count; i++)
                {
                    var ha = Clean(ClipHalfPlane(holes[i], normal, c));
                    if (Area(ha) > 1.0)
                    {
                        res.HolesA.Add(ha);
                        res.HoleIndexA.Add(i);
                    }
                    var hb = Clean(ClipHalfPlane(holes[i], minus, -c));
                    if (Area(hb) > 1.0)
                    {
                        res.HolesB.Add(hb);
                        res.HoleIndexB.Add(i);
                    }
                }
            }

            res.AreaA = NetArea(res.OuterA, res.HolesA);
            res.AreaB = NetArea(res.OuterB, res.HolesB);
            res.TargetReached = targetArea > 0 && targetArea < total && Math.Abs(res.AreaA - targetArea) < 5.0;
            return res;
        }

        // The two end points of the cut line, clipped to the polygon extent
        public static void CutLineEnds(IList<SplitPoint> outer, SplitPoint normal, double c,
            out SplitPoint a, out SplitPoint b)
        {
            var u = new SplitPoint(-normal.N, normal.E);
            double minT = double.MaxValue;
            double maxT = double.MinValue;
            foreach (var p in outer)
            {
                double t = (p.E * u.E) + (p.N * u.N);
                if (t < minT) minT = t;
                if (t > maxT) maxT = t;
            }
            var basePt = new SplitPoint(normal.E * c, normal.N * c);
            a = new SplitPoint(basePt.E + (u.E * minT), basePt.N + (u.N * minT));
            b = new SplitPoint(basePt.E + (u.E * maxT), basePt.N + (u.N * maxT));
        }

        // Remove duplicate consecutive points
        public static List<SplitPoint> Clean(List<SplitPoint> poly)
        {
            var res = new List<SplitPoint>(poly.Count);
            foreach (var p in poly)
            {
                if (res.Count > 0)
                {
                    var q = res[res.Count - 1];
                    if (Math.Abs(q.E - p.E) < 0.001 && Math.Abs(q.N - p.N) < 0.001) continue;
                }
                res.Add(p);
            }
            if (res.Count > 1)
            {
                var f = res[0];
                var l = res[res.Count - 1];
                if (Math.Abs(f.E - l.E) < 0.001 && Math.Abs(f.N - l.N) < 0.001) res.RemoveAt(res.Count - 1);
            }
            return res;
        }
    }
}
