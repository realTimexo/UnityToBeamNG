using System.Collections.Generic;
using UnityEngine;

namespace UnityToBeamNG
{
    /// <summary>
    /// Turns single centre lines into one connected network: ends that meet share a point, an end next to another road is
    /// connected to it (T junction), and two roads that cross at the same height share a point (crossing). Bridges stay apart.
    /// </summary>
    public static class BeamNGRoadNetwork
    {
        public const float LevelTolerance = 2.5f;     // roads further apart in height do not touch (bridge / tunnel)
        const float CellSize = 32f;

        struct Seg { public int P, I; }
        struct Cut { public int I; public float T; public Vector3 Q; }

        static float Flat(Vector3 d) { return Mathf.Sqrt(d.x * d.x + d.z * d.z); }
        static float Length(RoadPath p) { float l = 0; for (int i = 1; i < p.Points.Count; i++) l += Vector3.Distance(p.Points[i - 1], p.Points[i]); return l; }

        public static void Connect(List<RoadPath> roads, out int joinedEnds, out int crossings)
        {
            joinedEnds = 0; crossings = 0;
            var joined = JoinEnds(roads, ref joinedEnds);
            ConnectToSides(roads, joined, ref joinedEnds);
            Cross(roads, ref crossings);
        }

        static HashSet<long> JoinEnds(List<RoadPath> roads, ref int count)
        {
            var ends = new List<int>(); var joined = new HashSet<long>();      // end = path * 2 + (1 if last point)
            for (int i = 0; i < roads.Count; i++) if (!roads[i].Loop) { ends.Add(i * 2); ends.Add(i * 2 + 1); }
            var grid = new Dictionary<long, List<int>>();
            foreach (var e in ends) Put(grid, End(roads, e), e);
            var done = new HashSet<int>();
            foreach (var e in ends)
            {
                if (done.Contains(e)) continue;
                var p = End(roads, e); var group = new List<int> { e }; var w = roads[e / 2].Width;
                foreach (var o in Near(grid, p, 13f))
                {
                    if (o == e || done.Contains(o)) continue;
                    var q = End(roads, o); float r = Mathf.Max(BeamNGRoadExporter.SnapDistance, 0.5f * Mathf.Min(w, roads[o / 2].Width));
                    if (o / 2 == e / 2) { if (Length(roads[e / 2]) < 4f * r) continue; }
                    else if (Length(roads[o / 2]) < 2f * r || Length(roads[e / 2]) < 2f * r) r = BeamNGRoadExporter.SnapDistance;
                    if (Flat(q - p) <= r && Mathf.Abs(q.y - p.y) < LevelTolerance) group.Add(o);
                }
                if (group.Count < 2) continue;
                var avg = Vector3.zero; foreach (var x in group) avg += End(roads, x); avg /= group.Count;
                foreach (var x in group) { SetEnd(roads, x, avg); done.Add(x); joined.Add(x); }
                count++;
            }
            return joined;
        }

        struct Hit { public int End, Path; public Vector3 Q; }

        static void ConnectToSides(List<RoadPath> roads, HashSet<long> joined, ref int count)
        {
            // first find all connections on the unchanged roads, then change the roads
            var segs = Index(roads); var hits = new List<Hit>();
            for (int e = 0; e < roads.Count * 2; e++)
            {
                if (roads[e / 2].Loop || joined.Contains(e)) continue;
                var p = End(roads, e); float best = float.MaxValue; var hit = new Hit { End = e, Path = -1 };
                foreach (var s in Near(segs, p, 16f))
                {
                    if (s.P == e / 2) continue;
                    Vector3 a, b; Ends(roads, s, out a, out b);
                    var ab = b - a; float l2 = ab.x * ab.x + ab.z * ab.z; if (l2 < 1e-6f) continue;
                    float t = Mathf.Clamp01(((p.x - a.x) * ab.x + (p.z - a.z) * ab.z) / l2); var q = a + ab * t; float d = Flat(p - q);
                    if (d < best && d <= roads[s.P].Width * 0.5f + 1.5f && Mathf.Abs(q.y - p.y) < LevelTolerance) { best = d; hit.Path = s.P; hit.Q = q; }
                }
                if (hit.Path >= 0) hits.Add(hit);
            }
            foreach (var h in hits)
            {
                var pts = roads[h.End / 2].Points; bool last = (h.End & 1) == 1;
                float reach = Mathf.Max(2f, roads[h.Path].Width * 0.5f);
                while (pts.Count > 2 && Flat(pts[last ? pts.Count - 1 : 0] - h.Q) < reach) pts.RemoveAt(last ? pts.Count - 1 : 0);
                if (Flat(pts[last ? pts.Count - 1 : 0] - h.Q) < 0.05f) SetEnd(roads, h.End, h.Q);
                else if (last) pts.Add(h.Q); else pts.Insert(0, h.Q);
                count++;
            }
            var cuts = new Dictionary<int, List<Cut>>();
            foreach (var h in hits) AddCut(cuts, h.Path, Locate(roads[h.Path], h.Q));
            Apply(roads, cuts);
        }

        static Cut Locate(RoadPath r, Vector3 q)
        {
            var res = new Cut { Q = q }; float best = float.MaxValue; int n = r.Points.Count - 1 + (r.Loop ? 1 : 0);
            for (int i = 0; i < n; i++)
            {
                Vector3 a = r.Points[i], b = r.Points[(i + 1) % r.Points.Count]; var ab = b - a; float l2 = ab.x * ab.x + ab.z * ab.z; if (l2 < 1e-6f) continue;
                float t = Mathf.Clamp01(((q.x - a.x) * ab.x + (q.z - a.z) * ab.z) / l2); float d = Vector3.Distance(q, a + ab * t);
                if (d < best) { best = d; res.I = i; res.T = t; }
            }
            return res;
        }

        static void Cross(List<RoadPath> roads, ref int count)
        {
            var segs = Index(roads); var cuts = new Dictionary<int, List<Cut>>(); var tested = new HashSet<string>();
            foreach (var cell in segs.Values)
                for (int x = 0; x < cell.Count; x++)
                    for (int y = x + 1; y < cell.Count; y++)
                    {
                        Seg s = cell[x], o = cell[y];
                        if (s.P > o.P || (s.P == o.P && s.I > o.I)) { var tmp = s; s = o; o = tmp; }
                        if (s.P == o.P && (o.I - s.I < 2 || (roads[s.P].Loop && s.I == 0 && o.I == roads[s.P].Points.Count - 1))) continue;
                        Vector3 a, b, c, d; Ends(roads, s, out a, out b); Ends(roads, o, out c, out d);
                        float rx = b.x - a.x, rz = b.z - a.z, sx = d.x - c.x, sz = d.z - c.z, det = rx * sz - rz * sx;
                        if (Mathf.Abs(det) < 1e-6f) continue;
                        float t = ((c.x - a.x) * sz - (c.z - a.z) * sx) / det, u = ((c.x - a.x) * rz - (c.z - a.z) * rx) / det;
                        if (t < 0f || t > 1f || u < 0f || u > 1f) continue;
                        Vector3 p = a + (b - a) * t, q = c + (d - c) * u;
                        if (Mathf.Abs(p.y - q.y) > LevelTolerance) continue;
                        var m = (p + q) * 0.5f;
                        if (AtEnd(roads[s.P], m) && AtEnd(roads[o.P], m)) continue;
                        if (!tested.Add(s.P + ":" + s.I + ":" + o.P + ":" + o.I)) continue;
                        AddCut(cuts, s.P, new Cut { I = s.I, T = t, Q = m }); AddCut(cuts, o.P, new Cut { I = o.I, T = u, Q = m });
                        if (!AtEnd(roads[s.P], m) && !AtEnd(roads[o.P], m)) count++;
                    }
            Apply(roads, cuts);
        }

        static bool AtEnd(RoadPath r, Vector3 q) { return !r.Loop && (Flat(r.Points[0] - q) < 1f || Flat(r.Points[r.Points.Count - 1] - q) < 1f); }

        static void Apply(List<RoadPath> roads, Dictionary<int, List<Cut>> cuts)
        {
            foreach (var kv in cuts)
            {
                var r = roads[kv.Key]; var l = kv.Value; var P = r.Points;
                l.Sort((x, y) => x.I != y.I ? y.I.CompareTo(x.I) : y.T.CompareTo(x.T));     // back to front: the indices stay valid
                foreach (var c in l)
                {
                    if (AtEnd(r, c.Q)) continue;
                    int i0 = c.I, i1 = (c.I + 1) % P.Count;
                    // move an existing point if it is very close, otherwise add one
                    int near = Flat(P[i0] - c.Q) < Flat(P[i1] - c.Q) ? i0 : i1;
                    bool isEnd = !r.Loop && (near == 0 || near == P.Count - 1);
                    if (!isEnd && Flat(P[near] - c.Q) < 1.5f) P[near] = c.Q; else P.Insert(c.I + 1, c.Q);
                }
            }
        }

        static void AddCut(Dictionary<int, List<Cut>> d, int p, Cut c) { List<Cut> l; if (!d.TryGetValue(p, out l)) d[p] = l = new List<Cut>(); l.Add(c); }
        static Vector3 End(List<RoadPath> r, int e) { var p = r[e / 2].Points; return (e & 1) == 0 ? p[0] : p[p.Count - 1]; }
        static void SetEnd(List<RoadPath> r, int e, Vector3 v) { var p = r[e / 2].Points; p[(e & 1) == 0 ? 0 : p.Count - 1] = v; }
        static void Ends(List<RoadPath> r, Seg s, out Vector3 a, out Vector3 b) { var p = r[s.P].Points; a = p[s.I]; b = p[(s.I + 1) % p.Count]; }

        static long Key(int x, int z) { return ((long)x << 32) ^ (uint)z; }
        static int C(float v) { return Mathf.FloorToInt(v / CellSize); }
        static void Put<T>(Dictionary<long, List<T>> g, Vector3 p, T v) { long k = Key(C(p.x), C(p.z)); List<T> l; if (!g.TryGetValue(k, out l)) g[k] = l = new List<T>(); l.Add(v); }

        static List<T> Near<T>(Dictionary<long, List<T>> g, Vector3 p, float r)
        {
            var res = new List<T>(); var seen = new HashSet<T>(); List<T> l;
            for (int x = C(p.x - r); x <= C(p.x + r); x++) for (int z = C(p.z - r); z <= C(p.z + r); z++)
                    if (g.TryGetValue(Key(x, z), out l)) foreach (var v in l) if (seen.Add(v)) res.Add(v);
            return res;
        }

        static Dictionary<long, List<Seg>> Index(List<RoadPath> roads)
        {
            var g = new Dictionary<long, List<Seg>>();
            for (int p = 0; p < roads.Count; p++)
            {
                int n = roads[p].Points.Count - 1 + (roads[p].Loop ? 1 : 0);
                for (int i = 0; i < n; i++)
                {
                    Vector3 a, b; var s = new Seg { P = p, I = i }; Ends(roads, s, out a, out b);
                    for (int x = C(Mathf.Min(a.x, b.x)); x <= C(Mathf.Max(a.x, b.x)); x++)
                        for (int z = C(Mathf.Min(a.z, b.z)); z <= C(Mathf.Max(a.z, b.z)); z++)
                        { long k = Key(x, z); List<Seg> l; if (!g.TryGetValue(k, out l)) g[k] = l = new List<Seg>(); l.Add(s); }
                }
            }
            return g;
        }
    }
}
