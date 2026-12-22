using System.Collections.Generic;
using UnityEngine;

namespace UnityToBeamNG
{
    /// <summary>
    /// Fast vertex-clustering simplification (grid based). Used for (1) simplified collision meshes of heavy objects and
    /// (2) a lower visual detail level for distant viewing. Submeshes (materials) and surface directions are kept apart, and every cluster uses a real vertex of the mesh, so textures are not smeared.
    /// </summary>
    public static class BeamNGMeshSimplifier
    {
        public static int TriangleCount(Mesh m)
        {
            int n = 0;
            for (int s = 0; s < m.subMeshCount; s++) if (m.GetTopology(s) == MeshTopology.Triangles) n += (int)(m.GetIndexCount(s) / 3);
            return n;
        }

        /// <summary>True if the simplified mesh still has every part (surface area per material) and the same texture size as the original.</summary>
        public static bool LooksLike(Mesh a, Mesh b)
        {
            for (int s = 0; s < a.subMeshCount; s++)
            {
                float areaA, areaB, lo, hi, lo2, hi2, bad;
                Measure(a, s, 0f, 0f, out areaA, out lo, out hi, out bad);
                Measure(b, s, lo / 1.6f, hi * 1.6f, out areaB, out lo2, out hi2, out bad);
                if (areaA < 1e-6f) continue;
                if (areaB < areaA * 0.65f || areaB > areaA * 1.4f) return false;
                if (bad > areaB * 0.12f) return false;
            }
            return true;
        }

        /// <summary>Surface area, 5 %/95 % range of the texture scale (UV per metre) and the area outside the given range.</summary>
        static void Measure(Mesh m, int sub, float min, float max, out float area, out float lo, out float hi, out float outside)
        {
            area = 0f; lo = 0f; hi = float.MaxValue; outside = 0f;
            if (sub >= m.subMeshCount || m.GetTopology(sub) != MeshTopology.Triangles) return;
            var v = m.vertices; var uv = m.uv; bool hasUV = uv.Length == v.Length; var t = m.GetTriangles(sub);
            var list = new List<KeyValuePair<float, float>>();
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                float ar = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * 0.5f; if (ar < 1e-10f) continue;
                area += ar;
                if (!hasUV) continue;
                var e = uv[t[i + 1]] - uv[t[i]]; var f = uv[t[i + 2]] - uv[t[i]];
                float d = Mathf.Sqrt(Mathf.Abs(e.x * f.y - e.y * f.x) * 0.5f / ar);
                list.Add(new KeyValuePair<float, float>(d, ar));
                if (max > 0f && (d < min || d > max)) outside += ar;
            }
            if (list.Count == 0) return;
            list.Sort((x, y) => x.Key.CompareTo(y.Key));
            float acc = 0f; lo = list[0].Key; hi = list[list.Count - 1].Key; bool gotLo = false;
            foreach (var kv in list)
            {
                acc += kv.Value;
                if (!gotLo && acc >= area * 0.05f) { lo = kv.Key; gotLo = true; }
                if (acc >= area * 0.95f) { hi = kv.Key; break; }
            }
        }

        /// <summary>Simplifies towards <paramref name="targetRatio"/> (0..1) of the triangles; returns null if nothing meaningful is gained.
        /// <paramref name="maxError"/> (mesh units) limits how far a point may move.</summary>
        public static Mesh Simplify(Mesh src, float targetRatio, bool keepUv, float maxError = float.MaxValue)
        {
            int total = TriangleCount(src);
            if (total < 24) return null;
            int target = Mathf.Max(12, Mathf.RoundToInt(total * targetRatio));
            var b = src.bounds;
            float diag = Mathf.Max(0.01f, b.size.magnitude);
            // search the cell size: smaller cells keep more triangles
            float limit = maxError >= float.MaxValue ? diag / 2f : Mathf.Min(diag / 2f, maxError / 1.75f);   // cell diagonal = largest possible move
            float lo = Mathf.Min(diag / 2000f, limit), hi = limit, cell = Mathf.Min(diag / 40f, limit);
            Mesh best = null;
            for (int it = 0; it < 7; it++)
            {
                var res = Cluster(src, cell, keepUv);
                int tc = res == null ? 0 : TriangleCount(res);
                if (res != null && tc >= 4) { if (best != null) Object.DestroyImmediate(best); best = res; } else if (res != null) Object.DestroyImmediate(res);
                if (tc > target && cell >= limit * 0.999f) break;
                if (tc > target) lo = cell; else hi = cell;
                cell = Mathf.Sqrt(lo * hi);
                if (tc > 0 && Mathf.Abs(tc - target) < target * 0.15f) break;
            }
            if (best != null && TriangleCount(best) >= total * 0.8f) { Object.DestroyImmediate(best); best = null; }
            return best;
        }

        static Mesh Cluster(Mesh src, float cell, bool keepUv)
        {
            var verts = src.vertices; var nrm = src.normals; var uv = src.uv;
            bool hasN = nrm != null && nrm.Length == verts.Length, hasUV = keepUv && uv != null && uv.Length == verts.Length;
            var min = src.bounds.min;
            var outV = new List<Vector3>(); var outN = new List<Vector3>(); var outUV = new List<Vector2>(); var count = new List<int>();
            var tris = new List<int[]>();
            for (int s = 0; s < src.subMeshCount; s++)
            {
                if (src.GetTopology(s) != MeshTopology.Triangles) { tris.Add(new int[0]); continue; }
                var idx = src.GetTriangles(s);
                var map = new Dictionary<long, int>();
                var remap = new Dictionary<int, int>();
                var list = new List<int>();
                for (int i = 0; i + 2 < idx.Length; i += 3)
                {
                    int a = Cl(idx[i], verts, min, cell, map, remap, outV, outN, outUV, count, nrm, uv, hasN, hasUV);
                    int bb = Cl(idx[i + 1], verts, min, cell, map, remap, outV, outN, outUV, count, nrm, uv, hasN, hasUV);
                    int c = Cl(idx[i + 2], verts, min, cell, map, remap, outV, outN, outUV, count, nrm, uv, hasN, hasUV);
                    if (a == bb || bb == c || a == c) continue;
                    list.Add(a); list.Add(bb); list.Add(c);
                }
                tris.Add(list.ToArray());
            }
            if (outV.Count == 0) return null;
            for (int i = 0; i < outV.Count; i++)
            {
                if (hasN) outN[i] = outN[i].normalized;
            }
            var m = new Mesh { name = src.name + "_lod", hideFlags = HideFlags.DontSave };
            if (outV.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(outV);
            if (hasN) m.SetNormals(outN);
            if (hasUV) m.SetUVs(0, outUV);
            m.subMeshCount = tris.Count;
            for (int s = 0; s < tris.Count; s++) m.SetTriangles(tris[s], s, false);
            m.RecalculateBounds();
            return m;
        }

        static int Cl(int vi, Vector3[] verts, Vector3 min, float cell, Dictionary<long, int> map, Dictionary<int, int> remap,
            List<Vector3> outV, List<Vector3> outN, List<Vector2> outUV, List<int> count, Vector3[] nrm, Vector2[] uv, bool hasN, bool hasUV)
        {
            int r;
            if (remap.TryGetValue(vi, out r)) return r;
            var p = verts[vi];
            long x = (long)((p.x - min.x) / cell), y = (long)((p.y - min.y) / cell), z = (long)((p.z - min.z) / cell);
            // main direction of the surface (6 sides): the two sides of a curb or a house corner must not be mixed
            long side = 0;
            if (hasN && hasUV)
            {
                var q = nrm[vi]; float ax = Mathf.Abs(q.x), ay = Mathf.Abs(q.y), az = Mathf.Abs(q.z);
                side = ax >= ay && ax >= az ? (q.x > 0 ? 0 : 1) : ay >= az ? (q.y > 0 ? 2 : 3) : (q.z > 0 ? 4 : 5);
            }
            long key = (x & 0xFFFFF) | ((y & 0xFFFFF) << 20) | ((z & 0xFFFFF) << 40) | (side << 60);
            if (!map.TryGetValue(key, out r))
            {
                r = outV.Count; map[key] = r;
                outV.Add(p); outN.Add(Vector3.zero); outUV.Add(hasUV ? uv[vi] : Vector2.zero); count.Add(0);
            }
            count[r]++;
            if (hasN) outN[r] += nrm[vi];
            remap[vi] = r;
            return r;
        }

        /// <summary>Collision shape (Unity space) from a simplified mesh.</summary>
        public static ColMesh ToCol(Mesh m)
        {
            var v = m.vertices; var t = new List<int>();
            for (int s = 0; s < m.subMeshCount; s++) if (m.GetTopology(s) == MeshTopology.Triangles) t.AddRange(m.GetTriangles(s));
            return new ColMesh { V = v, T = t.ToArray() };
        }
    }
}
