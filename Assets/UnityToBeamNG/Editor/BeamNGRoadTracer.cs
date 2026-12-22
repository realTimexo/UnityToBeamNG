using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityToBeamNG
{
    /// <summary>One drivable surface: the listed submeshes of a mesh, placed in the world by Matrix.</summary>
    public class RoadSurface
    {
        public Mesh Mesh;
        public Matrix4x4 Matrix;
        public List<int> Submeshes;
    }

    /// <summary>
    /// Finds the centre lines of roads that only exist as 3D models. All road surfaces are drawn into a top-down grid (several
    /// height layers, so bridges work), the grid is thinned to a one cell wide skeleton, and the skeleton becomes a network of
    /// lines that share their junction points. One mesh may contain a whole street network.
    /// </summary>
    public static class BeamNGRoadTracer
    {
        public class Line { public List<Vector3> Points = new List<Vector3>(); public float Width; public bool Loop; }

        public const float MinWidth = 2.2f, MaxWidth = 40f;
        const float LayerGap = 1.5f;
        const int MaxCells = 2500000;

        // order used by the thinning: N, NE, E, SE, S, SW, W, NW
        static readonly int[] DX = { 0, 1, 1, 1, 0, -1, -1, -1 };
        static readonly int[] DZ = { 1, 1, 0, -1, -1, -1, 0, 1 };

        class Grid
        {
            public float Cell; public Vector3 Min;
            public readonly Dictionary<long, int> First = new Dictionary<long, int>();
            public readonly List<int> Next = new List<int>(), X = new List<int>(), Z = new List<int>();
            public readonly List<float> Y = new List<float>();
            public static long Key(int x, int z) { return ((long)x << 32) ^ (uint)z; }

            public int Find(int x, int z, float y, float tol)
            {
                int i, best = -1; float bd = tol;
                if (!First.TryGetValue(Key(x, z), out i)) return -1;
                for (; i >= 0; i = Next[i]) { float d = Mathf.Abs(Y[i] - y); if (d <= bd) { bd = d; best = i; } }
                return best;
            }
            public void Add(int x, int z, float y)
            {
                int e = Find(x, z, y, LayerGap);
                if (e >= 0) { if (y > Y[e]) Y[e] = y; return; }
                int head; long k = Key(x, z); if (!First.TryGetValue(k, out head)) head = -1;
                Next.Add(head); X.Add(x); Z.Add(z); Y.Add(y); First[k] = Y.Count - 1;
            }
            public Vector3 Pos(int i) { return new Vector3(Min.x + (X[i] + 0.5f) * Cell, Y[i], Min.z + (Z[i] + 0.5f) * Cell); }
        }

        class Edge { public int A, B; public List<int> Cells; public bool Dead; public float Length; }

        /// <summary>Traces all surfaces together. <paramref name="poll"/> is called regularly (progress / cancel) and may throw.</summary>
        public static List<Line> Trace(List<RoadSurface> surfaces, Action<string> poll, out int tooWide)
        {
            tooWide = 0;
            var result = new List<Line>();
            var g = Rasterise(surfaces, poll);
            if (g == null || g.Y.Count == 0) return result;
            if (poll != null) poll("closing gaps");
            var nb = Close(g);
            int n = g.Y.Count;
            if (poll != null) poll("measuring road width");
            var dist = Distance(g, nb);
            var alive = Thin(g, nb, poll);
            if (poll != null) poll("connecting centre lines");

            // ----- skeleton -> graph -----
            var adj = new List<int>[n];
            for (int i = 0; i < n; i++) if (alive[i]) adj[i] = Links(i, nb, alive);
            var nodePos = new Dictionary<int, Vector3>(); var nodeRad = new Dictionary<int, float>();
            var edges = new List<Edge>();
            var used = new HashSet<long>(); var seen = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (!alive[i] || adj[i].Count == 2) continue;
                nodePos[i] = g.Pos(i); nodeRad[i] = dist[i]; seen[i] = true;
                foreach (var f in adj[i])
                {
                    if (used.Contains(((long)i << 32) ^ (uint)f)) continue;
                    var cells = new List<int> { i }; int prev = i, cur = f;
                    while (true)
                    {
                        cells.Add(cur); seen[cur] = true;
                        if (adj[cur].Count != 2) break;
                        int nx = adj[cur][0] == prev ? adj[cur][1] : adj[cur][0];
                        prev = cur; cur = nx;
                    }
                    used.Add(((long)cur << 32) ^ (uint)prev); used.Add(((long)i << 32) ^ (uint)f);
                    edges.Add(MakeEdge(g, i, cur, cells));
                }
            }
            // closed rings without any junction
            for (int i = 0; i < n; i++)
            {
                if (!alive[i] || seen[i] || adj[i].Count != 2) continue;
                var cells = new List<int> { i }; seen[i] = true; int prev = i, cur = adj[i][0];
                while (cur != i) { cells.Add(cur); seen[cur] = true; int nx = adj[cur][0] == prev ? adj[cur][1] : adj[cur][0]; prev = cur; cur = nx; }
                float w = MedianWidth(g, dist, cells, 0);
                var pts = new List<Vector3>(); foreach (var c in cells) pts.Add(g.Pos(c));
                if (w < MinWidth || pts.Count * g.Cell < 3f * w) continue;
                if (w > MaxWidth) { tooWide++; continue; }
                pts.Add(pts[0]);
                var ring = Smooth(pts, w);
                if (ring.Count < 4) continue;
                ring.RemoveAt(ring.Count - 1);
                result.Add(new Line { Points = ring, Width = w, Loop = true });
            }

            // ----- clean the graph: side branches into corners, double junctions of one crossing, thin strips -----
            foreach (var e in edges)
            {
                float w = MedianWidth(g, dist, e.Cells, 0);
                if (w < MinWidth) e.Dead = true;
                else if (w > MaxWidth) { e.Dead = true; tooWide++; }
            }
            for (int pass = 0; pass < 12; pass++)
            {
                bool changed = false;
                Join(g, edges);
                var deg = Degrees(edges);
                foreach (var e in edges)
                {
                    if (e.Dead) continue;
                    int da = deg[e.A], db = deg[e.B];
                    if (e.A == e.B) { if (e.Length < 6f * nodeRad[e.A]) { e.Dead = true; changed = true; } continue; }
                    if ((da == 1) != (db == 1))
                    {
                        int j = da == 1 ? e.B : e.A;
                        if (deg[j] >= 3 && e.Length < 1.6f * nodeRad[j] + 2f * g.Cell) { e.Dead = true; changed = true; }
                    }
                    else if (da >= 3 && db >= 3 && e.Length < 1.25f * Mathf.Max(nodeRad[e.A], nodeRad[e.B]) + g.Cell)
                    {
                        // one crossing is often seen as two T junctions next to each other
                        int keep = e.A, drop = e.B;
                        nodePos[keep] = (nodePos[keep] + nodePos[drop]) * 0.5f; nodeRad[keep] = Mathf.Max(nodeRad[keep], nodeRad[drop]);
                        e.Dead = true; changed = true;
                        foreach (var o in edges) { if (o.Dead) continue; if (o.A == drop) o.A = keep; if (o.B == drop) o.B = keep; }
                        deg = Degrees(edges);
                    }
                }
                if (!changed) break;
            }
            Join(g, edges);
            var dg = Degrees(edges);

            foreach (var e in edges)
            {
                if (e.Dead) continue;
                float w = MedianWidth(g, dist, e.Cells, 1);
                bool endA = dg[e.A] == 1, endB = dg[e.B] == 1;
                if (endA && endB && e.Length < Mathf.Max(6f, 1.2f * w)) continue;
                if (w < MinWidth) continue;
                var pts = new List<Vector3>();
                Vector3 pa = nodePos.ContainsKey(e.A) ? nodePos[e.A] : g.Pos(e.A), pb = nodePos.ContainsKey(e.B) ? nodePos[e.B] : g.Pos(e.B);
                float cutA = Cut(e, w, nodeRad[e.A], endA), cutB = Cut(e, w, nodeRad[e.B], endB);
                if (!endA) pts.Add(pa);
                foreach (var c in e.Cells)
                {
                    var p = g.Pos(c);
                    if (Flat(p - pa) < cutA || Flat(p - pb) < cutB) continue;
                    pts.Add(p);
                }
                if (!endB) pts.Add(pb);
                if (pts.Count < 2) { pts.Clear(); pts.Add(pa); pts.Add(pb); }
                pts = Smooth(pts, w);
                if (endA) { pts.Reverse(); Extend(g, pts, w); pts.Reverse(); }
                if (endB) Extend(g, pts, w);
                if (pts.Count >= 2) result.Add(new Line { Points = pts, Width = w });
            }
            return result;
        }

        static float Cut(Edge e, float w, float rad, bool deadEnd) { return e.Length > 3f * Mathf.Max(w, rad) ? (deadEnd ? 0.6f * w : 0.8f * rad) : 0f; }
        static float Flat(Vector3 d) { return Mathf.Sqrt(d.x * d.x + d.z * d.z); }

        static Edge MakeEdge(Grid g, int a, int b, List<int> cells)
        {
            var e = new Edge { A = a, B = b, Cells = cells };
            for (int i = 1; i < cells.Count; i++) e.Length += Flat(g.Pos(cells[i]) - g.Pos(cells[i - 1]));
            return e;
        }

        static Dictionary<int, int> Degrees(List<Edge> edges)
        {
            var d = new Dictionary<int, int>();
            foreach (var e in edges)
            {
                int v;
                d.TryGetValue(e.A, out v); if (!e.Dead) v++; d[e.A] = v;
                d.TryGetValue(e.B, out v); if (!e.Dead) v++; d[e.B] = v;
            }
            return d;
        }

        /// <summary>Joins two lines that meet at a point where nothing else meets.</summary>
        static void Join(Grid g, List<Edge> edges)
        {
            var at = new Dictionary<int, List<Edge>>();
            foreach (var e in edges)
            {
                if (e.Dead) continue;
                List<Edge> l;
                if (!at.TryGetValue(e.A, out l)) at[e.A] = l = new List<Edge>(); l.Add(e);
                if (!at.TryGetValue(e.B, out l)) at[e.B] = l = new List<Edge>(); l.Add(e);
            }
            foreach (var kv in new List<KeyValuePair<int, List<Edge>>>(at))
            {
                var l = kv.Value; int nd = kv.Key;
                if (l.Count != 2 || l[0] == l[1]) continue;
                Edge a = l[0], b = l[1];
                if (a.Dead || b.Dead) continue;
                if (a.A == nd) { a.Cells.Reverse(); a.A = a.B; a.B = nd; }
                if (b.B == nd) { b.Cells.Reverse(); b.B = b.A; b.A = nd; }
                for (int i = 0; i < b.Cells.Count; i++) if (i > 0 || b.Cells[i] != a.Cells[a.Cells.Count - 1]) a.Cells.Add(b.Cells[i]);
                a.B = b.B; a.Length += b.Length; b.Dead = true;
                var lb = at[a.B]; for (int i = 0; i < lb.Count; i++) if (lb[i] == b) lb[i] = a;
            }
            edges.RemoveAll(x => x.Dead);
        }

        static float MedianWidth(Grid g, float[] dist, List<int> cells, int inner)
        {
            var v = new List<float>();
            int skip = inner > 0 ? cells.Count / 5 : 0;
            for (int i = skip; i < cells.Count - skip; i++) v.Add(dist[cells[i]]);
            if (v.Count == 0) return 0f;
            v.Sort();
            return 2f * v[v.Count / 2] + g.Cell;
        }

        /// <summary>Even spacing plus a moving average: removes the stair steps of the grid. The end points stay.</summary>
        static List<Vector3> Smooth(List<Vector3> p, float w)
        {
            float step = Mathf.Clamp(w * 0.25f, 1f, 2.5f);
            var r = Resample(p, step);
            int win = Mathf.Max(2, Mathf.RoundToInt(w * 0.6f / step));
            for (int pass = 0; pass < 2; pass++)
            {
                var q = new List<Vector3>(r);
                for (int i = 1; i + 1 < r.Count; i++)
                {
                    int k = Mathf.Min(win, Mathf.Min(i, r.Count - 1 - i));
                    var s = Vector3.zero; for (int j = i - k; j <= i + k; j++) s += r[j];
                    q[i] = s / (2 * k + 1);
                }
                r = q;
            }
            return Resample(r, 5f);
        }

        public static List<Vector3> Resample(List<Vector3> p, float step)
        {
            float len = 0f; for (int i = 1; i < p.Count; i++) len += Vector3.Distance(p[i - 1], p[i]);
            int n = Mathf.Max(1, Mathf.RoundToInt(len / step)); float d = len / n;
            var r = new List<Vector3> { p[0] }; float acc = 0f, next = d;
            for (int i = 1; i < p.Count && r.Count < n; i++)
            {
                float seg = Vector3.Distance(p[i - 1], p[i]);
                while (seg > 0f && next <= acc + seg && r.Count < n) { r.Add(Vector3.Lerp(p[i - 1], p[i], (next - acc) / seg)); next += d; }
                acc += seg;
            }
            r.Add(p[p.Count - 1]);
            return r;
        }

        /// <summary>Continues an open end to the edge of the road surface, so that it meets the next model.</summary>
        static void Extend(Grid g, List<Vector3> p, float w)
        {
            if (p.Count < 2) return;
            var end = p[p.Count - 1]; var from = p[p.Count - 2];
            for (int i = p.Count - 2; i >= 0; i--) { from = p[i]; if (Flat(end - from) > w) break; }
            var dir = end - from; float fl = Flat(dir); if (fl < 0.01f) return;
            dir /= fl;
            var cur = end; float step = g.Cell * 0.5f; bool moved = false;
            for (int i = 0; i < Mathf.CeilToInt(2f * w / step); i++)
            {
                var nx = cur + dir * step;
                int c = g.Find(Mathf.FloorToInt((nx.x - g.Min.x) / g.Cell), Mathf.FloorToInt((nx.z - g.Min.z) / g.Cell), cur.y, 1f);
                if (c < 0) break;
                nx.y = g.Y[c]; cur = nx; moved = true;
            }
            if (!moved) return;
            if (Flat(cur - end) < 2f) p[p.Count - 1] = cur; else p.Add(cur);
        }

        static Grid Rasterise(List<RoadSurface> surfaces, Action<string> poll)
        {
            double up = 0, all = 0; var min = new Vector3(float.MaxValue, 0, float.MaxValue); bool any = false;
            var data = new List<KeyValuePair<Vector3[], int[]>>();
            foreach (var s in surfaces)
            {
                if (poll != null) poll("reading road models");
                var v = s.Mesh.vertices; bool flip = s.Matrix.determinant < 0f;
                for (int i = 0; i < v.Length; i++) v[i] = s.Matrix.MultiplyPoint3x4(v[i]);
                var tris = new List<int>();
                foreach (var sm in s.Submeshes)
                {
                    if (sm >= s.Mesh.subMeshCount || s.Mesh.GetTopology(sm) != MeshTopology.Triangles) continue;
                    var t = s.Mesh.GetTriangles(sm);
                    if (flip) for (int i = 0; i + 2 < t.Length; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
                    tris.AddRange(t);
                }
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    Vector3 a = v[tris[i]], b = v[tris[i + 1]], c = v[tris[i + 2]];
                    float ny = Vector3.Cross(b - a, c - a).y * 0.5f; all += Math.Abs(ny); if (ny > 0) up += ny;
                    for (int k = 0; k < 3; k++) { var q = v[tris[i + k]]; min.x = Mathf.Min(min.x, q.x); min.z = Mathf.Min(min.z, q.z); any = true; }
                }
                data.Add(new KeyValuePair<Vector3[], int[]>(v, tris.ToArray()));
            }
            if (!any || all < 1e-3) return null;
            bool upOnly = up > all * 0.1;
            double area = upOnly ? up : all;
            var g = new Grid { Cell = Mathf.Clamp(Mathf.Sqrt((float)(area / MaxCells)), 0.5f, 2f), Min = new Vector3(min.x - 1f, 0f, min.z - 1f) };
            float inv = 1f / g.Cell; int done = 0;
            foreach (var kv in data)
            {
                var v = kv.Key; var t = kv.Value;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    if (poll != null && (++done & 16383) == 0) poll("reading road models");
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    var nrm = Vector3.Cross(b - a, c - a); float len = nrm.magnitude; if (len < 1e-9f) continue;
                    float ny = nrm.y / len; if (!upOnly) ny = Mathf.Abs(ny);
                    if (ny < 0.6f) continue;
                    double ax = (a.x - g.Min.x) * inv - 0.5, az = (a.z - g.Min.z) * inv - 0.5, bx = (b.x - g.Min.x) * inv - 0.5, bz = (b.z - g.Min.z) * inv - 0.5, cx = (c.x - g.Min.x) * inv - 0.5, cz = (c.z - g.Min.z) * inv - 0.5;
                    double det = (bz - cz) * (ax - cx) + (cx - bx) * (az - cz); if (Math.Abs(det) < 1e-12) continue;
                    int x0 = (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) - 1e-3), x1 = (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx)) + 1e-3);
                    int z0 = (int)Math.Ceiling(Math.Min(az, Math.Min(bz, cz)) - 1e-3), z1 = (int)Math.Floor(Math.Max(az, Math.Max(bz, cz)) + 1e-3);
                    for (int z = z0; z <= z1; z++)
                        for (int x = x0; x <= x1; x++)
                        {
                            double l1 = ((bz - cz) * (x - cx) + (cx - bx) * (z - cz)) / det, l2 = ((cz - az) * (x - cx) + (ax - cx) * (z - cz)) / det, l3 = 1 - l1 - l2;
                            if (l1 < -1e-4 || l2 < -1e-4 || l3 < -1e-4) continue;
                            g.Add(x, z, (float)(l1 * a.y + l2 * b.y + l3 * c.y));
                        }
                }
            }
            return g;
        }

        static int[] Neighbours(Grid g)
        {
            int n = g.Y.Count; var nb = new int[n * 8]; float tol = 0.6f + g.Cell * 0.5f;
            for (int i = 0; i < n; i++)
                for (int k = 0; k < 8; k++) nb[i * 8 + k] = g.Find(g.X[i] + DX[k], g.Z[i] + DZ[k], g.Y[i], tol);
            return nb;
        }

        /// <summary>Fills cracks between models and small holes (manholes).</summary>
        static int[] Close(Grid g)
        {
            for (int it = 0; it < 3; it++)
            {
                var nb0 = Neighbours(g); int n = g.Y.Count;
                var cnt = new Dictionary<long, KeyValuePair<int, float>>();
                for (int i = 0; i < n; i++)
                    for (int k = 0; k < 8; k++)
                    {
                        if (nb0[i * 8 + k] >= 0) continue;
                        long key = Grid.Key(g.X[i] + DX[k], g.Z[i] + DZ[k]); KeyValuePair<int, float> c;
                        if (!cnt.TryGetValue(key, out c)) cnt[key] = new KeyValuePair<int, float>(1, g.Y[i]);
                        else if (Mathf.Abs(c.Value - g.Y[i]) < 1f) cnt[key] = new KeyValuePair<int, float>(c.Key + 1, c.Value);
                    }
                int added = 0;
                foreach (var kv in cnt) if (kv.Value.Key >= 5) { g.Add((int)(kv.Key >> 32), (int)(uint)(kv.Key & 0xffffffffL), kv.Value.Value); added++; }
                if (added == 0) return nb0;
            }
            return Neighbours(g);
        }

        /// <summary>Distance of every cell to the edge of the road (spreads the nearest edge cell).</summary>
        static float[] Distance(Grid g, int[] nb)
        {
            int n = g.Y.Count; var src = new int[n]; var d = new float[n]; var q = new Queue<int>();
            for (int i = 0; i < n; i++)
            {
                src[i] = -1; d[i] = float.MaxValue;
                if (nb[i * 8] < 0 || nb[i * 8 + 2] < 0 || nb[i * 8 + 4] < 0 || nb[i * 8 + 6] < 0) { src[i] = i; d[i] = 0f; q.Enqueue(i); }
            }
            while (q.Count > 0)
            {
                int i = q.Dequeue(); int s = src[i];
                for (int k = 0; k < 8; k++)
                {
                    int o = nb[i * 8 + k]; if (o < 0) continue;
                    float dx = g.X[o] - g.X[s], dz = g.Z[o] - g.Z[s], v = Mathf.Sqrt(dx * dx + dz * dz);
                    if (v < d[o] - 1e-3f) { d[o] = v; src[o] = s; q.Enqueue(o); }
                }
            }
            for (int i = 0; i < n; i++) d[i] = d[i] == float.MaxValue ? 0f : d[i] * g.Cell;
            return d;
        }

        /// <summary>Zhang-Suen thinning on the layered grid.</summary>
        static bool[] Thin(Grid g, int[] nb, Action<string> poll)
        {
            int n = g.Y.Count; var alive = new bool[n]; var act = new List<int>(n);
            for (int i = 0; i < n; i++) { alive[i] = true; act.Add(i); }
            var del = new List<int>(); var p = new bool[8];
            for (int it = 0; it < 400; it++)
            {
                if (poll != null) poll("finding centre lines");
                int removed = 0;
                for (int step = 0; step < 2; step++)
                {
                    del.Clear();
                    foreach (var i in act)
                    {
                        if (!alive[i]) continue;
                        int b = 0, a = 0;
                        for (int k = 0; k < 8; k++) { int o = nb[i * 8 + k]; p[k] = o >= 0 && alive[o]; if (p[k]) b++; }
                        if (b < 2 || b > 6) continue;
                        for (int k = 0; k < 8; k++) if (!p[k] && p[(k + 1) & 7]) a++;
                        if (a != 1) continue;
                        if (step == 0 ? (p[0] && p[2] && p[4]) || (p[2] && p[4] && p[6]) : (p[0] && p[2] && p[6]) || (p[0] && p[4] && p[6])) continue;
                        del.Add(i);
                    }
                    foreach (var i in del) alive[i] = false;
                    removed += del.Count;
                }
                if (removed == 0) break;
                act.RemoveAll(i => !alive[i]);
            }
            return alive;
        }

        /// <summary>Neighbours on the skeleton; a diagonal step only counts if there is no way around the corner.</summary>
        static List<int> Links(int i, int[] nb, bool[] alive)
        {
            var l = new List<int>(3);
            for (int k = 0; k < 8; k++)
            {
                int o = nb[i * 8 + k]; if (o < 0 || !alive[o]) continue;
                if ((k & 1) == 1)
                {
                    int s1 = nb[i * 8 + k - 1], s2 = nb[i * 8 + ((k + 1) & 7)];
                    if ((s1 >= 0 && alive[s1]) || (s2 >= 0 && alive[s2])) continue;
                }
                l.Add(o);
            }
            return l;
        }
    }
}
