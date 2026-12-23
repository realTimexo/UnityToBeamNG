using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace UnityToBeamNG
{
    public class RoadPath
    {
        public string Name;
        public List<Vector3> Points = new List<Vector3>(); // Unity world space
        public float Width = 8f, Drivability = 1f, SpeedLimit;   // SpeedLimit in m/s, 0 = chosen by the game
        public bool OneWay, AutoLanes = true, Loop;
        public int LanesLeft = 1, LanesRight = 1;
    }

    /// <summary>
    /// Builds the BeamNG road network: every BeamNGRoad / BeamNGRoadPiece becomes an invisible DecalRoad
    /// (material road_invisible, drivability 1). BeamNG builds its AI navigation graph from DecalRoads.
    /// </summary>
    public static class BeamNGRoadExporter
    {
        public const float SnapDistance = 0.75f;

        /// <summary>Catmull-Rom resampling: BeamNG draws the minimap road and builds its AI graph between the nodes, so sparse nodes (e.g. one per 100 m) become straight chords.</summary>
        public static List<Vector3> Densify(List<Vector3> P, float step)
        {
            if (P == null || P.Count < 2) return P;
            var res = new List<Vector3>();
            for (int i = 0; i + 1 < P.Count; i++)
            {
                var p0 = P[Mathf.Max(i - 1, 0)]; var p1 = P[i]; var p2 = P[i + 1]; var p3 = P[Mathf.Min(i + 2, P.Count - 1)];
                float d = Vector3.Distance(p1, p2);
                int steps = d > step * 1.5f ? Mathf.Min(200, Mathf.CeilToInt(d / step)) : 1;
                for (int s = 0; s < steps; s++)
                {
                    float t = (float)s / steps, t2 = t * t, t3 = t2 * t;
                    res.Add(0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            res.Add(P[P.Count - 1]);
            return res;
        }

        /// <summary>What an object marked as road really is: Road Architect road, hand-made points, or a 3D model.</summary>
        public static BeamNGRoadSource EffectiveSource(BeamNGRoad road)
        {
            if (road.source != BeamNGRoadSource.ChildPoints) return road.source;
            // only the object itself counts: a 3D model next to Road Architect roads (same parent) is NOT a Road Architect road
            if (FindRaRoad(road.gameObject) != null || RaNodeTransforms(road.gameObject, false) != null) return BeamNGRoadSource.RoadArchitect;
            if (BeamNGRoadModels.HasPointChildren(road.gameObject)) return BeamNGRoadSource.ChildPoints;
            return BeamNGRoadModels.HasMeshes(road.gameObject) ? BeamNGRoadSource.MeshSurface : BeamNGRoadSource.ChildPoints;
        }

        /// <summary>Roads from 3D models. Models with the same traffic settings are traced together, so that neighbouring pieces become one network.</summary>
        static void CollectModels(List<BeamNGRoad> models, bool searchScene, List<RoadPath> list, BeamNGExportReport r, Action<string> poll)
        {
            var unreadable = new List<string>(); int before = list.Count, wide = 0, objects = 0;
            var groups = new Dictionary<string, KeyValuePair<BeamNGRoad, List<RoadSurface>>>(); var empty = new List<BeamNGRoad>();
            foreach (var m in models)
            {
                string key = m.drivability + "|" + m.oneWay + "|" + m.autoLanes + (m.autoLanes ? "" : "|" + m.lanesLeft + "|" + m.lanesRight);
                KeyValuePair<BeamNGRoad, List<RoadSurface>> g;
                if (!groups.TryGetValue(key, out g)) groups[key] = g = new KeyValuePair<BeamNGRoad, List<RoadSurface>>(m, new List<RoadSurface>());
                int n0 = g.Value.Count; BeamNGRoadModels.FromMarked(m.gameObject, g.Value, unreadable);
                if (g.Value.Count == n0) empty.Add(m); else objects++;
            }
            if (searchScene)
            {
                var found = BeamNGRoadModels.FromScene(unreadable);
                if (found.Count > 0) { groups["scene"] = new KeyValuePair<BeamNGRoad, List<RoadSurface>>(null, found); objects += found.Count; }
            }
            foreach (var g in groups.Values)
            {
                int tooWide; var lines = BeamNGRoadTracer.Trace(g.Value, poll, out tooWide); wide += tooWide;
                string name = g.Key != null && models.Count == 1 ? BeamNGEditorUtilities.SafeId(g.Key.name) : "model";
                for (int i = 0; i < lines.Count; i++)
                {
                    var rp = new RoadPath { Name = lines.Count == 1 ? name : name + "_" + (i + 1), Points = lines[i].Points, Width = lines[i].Width, Loop = lines[i].Loop };
                    if (g.Key != null) { rp.Drivability = g.Key.drivability; rp.OneWay = g.Key.oneWay; rp.AutoLanes = g.Key.autoLanes; rp.LanesLeft = g.Key.lanesLeft; rp.LanesRight = g.Key.lanesRight; }
                    list.Add(rp);
                }
            }
            foreach (var u in unreadable) r.Add(ReportStatus.WARNING, "Roads", $"'{u}': the road model is not readable, so no road can be found in it.", "Enable 'Read/Write' in the model's import settings.");
            foreach (var e in empty) r.Add(ReportStatus.WARNING, "Roads", $"'{e.name}': no road surface found in this object, skipped.", "Mark the object that contains the road mesh, or use 'Create road from points'.");
            if (wide > 0) r.Add(ReportStatus.WARNING, "Roads", $"{wide} area(s) wider than {BeamNGRoadTracer.MaxWidth:F0} m (parking lots, squares) are not used as roads.", "");
            if (list.Count > before)
            {
                float km = 0f; for (int i = before; i < list.Count; i++) for (int k = 1; k < list[i].Points.Count; k++) km += Vector3.Distance(list[i].Points[k - 1], list[i].Points[k]) / 1000f;
                r.Add(ReportStatus.PASS, "Roads", $"3D road models: {list.Count - before} road section(s), {km:F1} km, found in {objects} object(s)" + (searchScene ? " (recognised automatically by their names, because no road was marked)." : "."));
            }
            else if (models.Count > 0) r.Add(ReportStatus.WARNING, "Roads", "No centre line could be found in the marked 3D road models.", "The road surface must face upwards and be at least " + BeamNGRoadTracer.MinWidth + " m wide.");
        }

        public static List<RoadPath> Collect(BeamNGExportReport r, bool searchModels = false, Action<string> poll = null)
        {
            var list = new List<RoadPath>();
            int roadsFound = 0, piecesFound = 0;

            var roads = new List<BeamNGRoad>(UnityEngine.Object.FindObjectsByType<BeamNGRoad>(FindObjectsSortMode.None));
            roads.Sort((a, b) => string.CompareOrdinal(BeamNGEditorUtilities.HierarchyPath(a.transform), BeamNGEditorUtilities.HierarchyPath(b.transform)));
            var seenRa = new HashSet<Component>(); int removedWrong = 0, dupes = 0;
            var models = new List<BeamNGRoad>();
            foreach (var road in roads)
            {
                if (!road.gameObject.activeInHierarchy || !road.exportEnabled) continue;
                // older versions marked Road Architect spline NODES as roads (every node = the whole road again): remove such marks
                bool internalObj = false;
                foreach (var mbx in road.GetComponents<MonoBehaviour>()) if (IsRaInternal(mbx)) { internalObj = true; break; }
                if (internalObj) { UnityEngine.Object.DestroyImmediate(road); removedWrong++; continue; }
                var effectiveSource = EffectiveSource(road);
                if (effectiveSource == BeamNGRoadSource.MeshSurface) { models.Add(road); roadsFound++; continue; }
                var raRoad = effectiveSource == BeamNGRoadSource.RoadArchitect ? FindRaRoad(road.gameObject) : null;
                if (raRoad != null && !seenRa.Add(raRoad)) { dupes++; continue; }
                roadsFound++;
                List<Vector3> pts; float w = road.width;
                if (effectiveSource == BeamNGRoadSource.RoadArchitect)
                {
                    float rw;
                    pts = FromRoadArchitect(road, out rw);
                    if (pts == null)
                    {
                        r.Add(ReportStatus.WARNING, "Roads", $"'{road.name}': no Road Architect road found (components seen: {DescribeComponents(road.gameObject)}).", "Report this list on GitHub, or use 'Create road from points'.");
                        continue;
                    }
                    if (rw > 0.5f) w = rw;
                }
                else pts = Dedupe(road.ChildPointPositions());
                if (pts.Count < 2) { r.Add(ReportStatus.WARNING, "Roads", $"'{road.name}': fewer than 2 distinct points and no 3D road model, skipped.", "Components seen: " + DescribeComponents(road.gameObject)); continue; }
                list.Add(new RoadPath
                {
                    Name = BeamNGEditorUtilities.SafeId(road.name), Points = Dedupe(pts), Width = w, Drivability = road.drivability,
                    OneWay = road.oneWay, AutoLanes = road.autoLanes, LanesLeft = road.lanesLeft, LanesRight = road.lanesRight, Loop = road.closedLoop
                });
            }

            if (removedWrong > 0) r.Add(ReportStatus.PASS, "Roads", $"{removedWrong} wrong road mark(s) on Road Architect spline nodes were removed (only the road object itself counts).");
            if (dupes > 0) r.Add(ReportStatus.PASS, "Roads", $"{dupes} duplicate mark(s) of the same Road Architect road ignored.");
            var pieces = new List<BeamNGRoadPiece>(UnityEngine.Object.FindObjectsByType<BeamNGRoadPiece>(FindObjectsSortMode.None));
            pieces.Sort((a, b) => string.CompareOrdinal(BeamNGEditorUtilities.HierarchyPath(a.transform), BeamNGEditorUtilities.HierarchyPath(b.transform)));
            foreach (var p in pieces)
            {
                if (!p.gameObject.activeInHierarchy || !p.exportEnabled) continue;
                piecesFound++;
                var conns = new List<Transform>();
                foreach (var c in p.connectors) if (c != null) conns.Add(c);
                if (conns.Count < 2) { r.Add(ReportStatus.WARNING, "Roads", $"Road piece '{p.name}' needs at least 2 connectors, skipped.", "Use 'Add road piece' in the Roads tab."); continue; }
                string baseName = BeamNGEditorUtilities.SafeId(p.name);
                if (conns.Count == 2)
                    list.Add(Piece(baseName, Curve(conns[0], conns[1]), p));
                else
                {
                    var center = Junction(conns);
                    for (int i = 0; i < conns.Count; i++)
                        list.Add(Piece(baseName + "_arm" + i, new List<Vector3> { conns[i].position, center }, p));
                }
            }

            foreach (var rp in list) rp.Points = Densify(rp.Points, 8f);
            if (models.Count > 0 || (searchModels && list.Count == 0)) CollectModels(models, models.Count == 0, list, r, poll);

            int joined, crossings;
            BeamNGRoadNetwork.Connect(list, out joined, out crossings);
            if (list.Count > 0)
                r.Add(ReportStatus.PASS, "Roads", $"{list.Count} road segment(s) from {roadsFound} road object(s) and {piecesFound} road piece(s) written as road network (AI, traffic, minimap): {joined} connection(s), {crossings} crossing(s).");
            else if (roadsFound + piecesFound == 0)
                r.Add(ReportStatus.MANUAL, "Roads", "No road found in the scene: the map has no AI road network (no traffic, no AI routes).", "Use the 'Roads' tab.");
            return list;
        }

        static RoadPath Piece(string name, List<Vector3> pts, BeamNGRoadPiece p)
        {
            return new RoadPath { Name = name, Points = pts, Width = p.width, Drivability = p.drivability };
        }

        static List<Vector3> Dedupe(List<Vector3> pts)
        {
            var res = new List<Vector3>();
            foreach (var p in pts) if (res.Count == 0 || (res[res.Count - 1] - p).sqrMagnitude > 0.0025f) res.Add(p);
            return res;
        }

        /// <summary>Path inside a 2-connector piece. Connector forward points OUT of the piece.</summary>
        public static List<Vector3> Curve(Transform a, Transform b)
        {
            Vector3 pa = a.position, pb = b.position;
            var d = pb - pa; float dist = d.magnitude;
            if (dist < 0.01f) return new List<Vector3> { pa, pb };
            var dn = d / dist;
            bool straight = Vector3.Dot(-a.forward, dn) > 0.999f && Vector3.Dot(-b.forward, -dn) > 0.999f;
            if (straight) return new List<Vector3> { pa, pb };
            float k = dist * 0.33f;
            Vector3 p1 = pa - a.forward * k, p2 = pb - b.forward * k;
            var res = new List<Vector3>();
            const int n = 10;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, u = 1f - t;
                res.Add(u * u * u * pa + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * pb);
            }
            return res;
        }

        /// <summary>Junction centre: point closest to all connector lines (XZ), height = average.</summary>
        public static Vector3 Junction(List<Transform> conns)
        {
            double a11 = 0, a12 = 0, a22 = 0, b1 = 0, b2 = 0; float y = 0; Vector3 avg = Vector3.zero;
            foreach (var c in conns)
            {
                var f = c.forward; f.y = 0; if (f.sqrMagnitude < 1e-6f) continue; f.Normalize();
                double m11 = 1 - f.x * f.x, m12 = -f.x * f.z, m22 = 1 - f.z * f.z;
                a11 += m11; a12 += m12; a22 += m22;
                b1 += m11 * c.position.x + m12 * c.position.z;
                b2 += m12 * c.position.x + m22 * c.position.z;
                y += c.position.y; avg += c.position;
            }
            avg /= conns.Count; y /= conns.Count;
            double det = a11 * a22 - a12 * a12;
            if (Math.Abs(det) < 1e-4) return avg;
            float x = (float)((b1 * a22 - b2 * a12) / det), z = (float)((a11 * b2 - a12 * b1) / det);
            return new Vector3(x, y, z);
        }

        // ---------------- Road Architect (reflection, no hard dependency) ----------------

        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static object Member(object o, params string[] names)
        {
            if (o == null) return null;
            var t = o.GetType();
            foreach (var n in names)
            {
                for (var tt = t; tt != null; tt = tt.BaseType)
                {
                    var f = tt.GetField(n, All | BindingFlags.DeclaredOnly);
                    if (f != null) return f.GetValue(o);
                    var p = tt.GetProperty(n, All | BindingFlags.DeclaredOnly);
                    if (p != null && p.GetIndexParameters().Length == 0) { try { return p.GetValue(o, null); } catch { } }
                }
            }
            return null;
        }

        /// <summary>Surface and marking materials set in the slots of Road Architect roads (RoadMaterial1-4, RoadMaterialMarker1-4).</summary>
        public static HashSet<Material> RoadArchitectMaterials(HashSet<Material> markers = null)
        {
            var set = new HashSet<Material>();
            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (mb == null || !IsRoadArchitectRoad(mb)) continue;
                foreach (var n in new[] { "RoadMaterial1", "RoadMaterial2", "RoadMaterial3", "RoadMaterial4", "RoadMaterialMarker1", "RoadMaterialMarker2", "RoadMaterialMarker3", "RoadMaterialMarker4" })
                {
                    var m = Member(mb, n) as Material;
                    if (m != null) { set.Add(m); if (markers != null && n.Contains("Marker")) markers.Add(m); }
                }
            }
            return set;
        }

        static IEnumerable<MonoBehaviour> Candidates(GameObject go)
        {
            foreach (var m in go.GetComponents<MonoBehaviour>()) yield return m;
            foreach (var m in go.GetComponentsInParent<MonoBehaviour>(true)) yield return m;
            foreach (var m in go.GetComponentsInChildren<MonoBehaviour>(true)) yield return m;
        }

        /// <summary>True if the component looks like a Road Architect road (has a spline with nodes).</summary>
        public static bool IsRoadArchitectRoad(Component comp)
        {
            if (comp == null) return false;
            if (IsRaInternal(comp) || comp is BeamNGRoad) return false;
            string tn = comp.GetType().Name;
            // the road component itself: original "GSDRoad", fork "RoadArchitect.Road"; other forks: any class named *Road with a spline
            if (!(tn == "GSDRoad" || (tn == "Road" && (comp.GetType().Namespace ?? "").Contains("RoadArchitect")) || tn.EndsWith("Road", StringComparison.Ordinal))) return false;
            if (tn == "DecalRoad") return false;
            try
            {
                var spline = Member(comp, "spline", "mSpline", "Spline", "GSDSpline");
                if (spline == null) return false;
                var nl = Member(spline, "mNodes", "nodes", "Nodes") as IEnumerable;
                if (nl == null) return false;
                int n = 0; foreach (var x in nl) n++;
                return n >= 2;
            }
            catch { return false; }
        }

        static List<Vector3> FromRoadArchitect(BeamNGRoad road, out float width)
        {
            var legacy = FromRoadArchitectLegacy(road, out width);
            if (legacy != null) return legacy;
            return FromRaNodes(road.gameObject, out width);
        }

        /// <summary>Spline nodes / spline objects of Road Architect: they point to the road but are NOT the road.</summary>
        public static bool IsRaInternal(Component c)
        {
            if (c == null) return false;
            string n = c.GetType().Name;
            return n.EndsWith("SplineN", StringComparison.Ordinal) || n == "SplineNode" || n.EndsWith("SplineC", StringComparison.Ordinal) || n == "RoadSpline"
                || n.EndsWith("RoadSpline", StringComparison.Ordinal) || n == "RoadIntersection" || n == "GSDRoadIntersection";
        }

        static bool IsNodeType(Component c) { string n = c.GetType().Name; return n.EndsWith("SplineN", StringComparison.Ordinal) || n == "SplineNode"; }

        /// <summary>The Road Architect road component this object belongs to (on the object, a parent or a child), or null.</summary>
        public static Component FindRaRoad(GameObject go)
        {
            foreach (var mb in go.GetComponents<MonoBehaviour>()) if (IsRoadArchitectRoad(mb)) return mb;
            foreach (var mb in go.GetComponentsInParent<MonoBehaviour>(true)) if (IsRoadArchitectRoad(mb)) return mb;
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) if (IsRoadArchitectRoad(mb)) return mb;
            return null;
        }

        static bool TypeEndsWith(Component c, string suffix)
        {
            return c != null && c.GetType().Name.EndsWith(suffix, StringComparison.Ordinal);
        }

        /// <summary>Road Architect keeps its nodes as child objects with a "SplineN" component (below the "Spline" object).</summary>
        public static List<Transform> RaNodeTransforms(GameObject go, bool climb)
        {
            for (var t = go.transform; t != null; t = climb ? t.parent : null)
            {
                var nodes = new List<Transform>();
                foreach (var mb in t.GetComponentsInChildren<MonoBehaviour>(true))
                    if (IsNodeType(mb)) nodes.Add(mb.transform);
                if (nodes.Count >= 2) return nodes;
            }
            return null;
        }

        static List<Vector3> FromRaNodes(GameObject go, out float width)
        {
            width = -1f;
            Transform owner = null; List<Transform> nodeT = null;
            for (var t = go.transform; t != null && nodeT == null; t = t.parent)
            {
                var nodes = new List<Transform>();
                foreach (var mb in t.GetComponentsInChildren<MonoBehaviour>(true)) if (IsNodeType(mb)) nodes.Add(mb.transform);
                if (nodes.Count >= 2) { owner = t; nodeT = nodes; }
            }
            if (nodeT == null) return null;
            var pts = new List<Vector3>();
            foreach (var n in nodeT) pts.Add(n.position);

            // width from the Road component (this object or a parent)
            for (var t = owner; t != null && width < 0f; t = t.parent)
                foreach (var mb in t.GetComponents<MonoBehaviour>())
                {
                    var w = Member(mb, "RoadWidth", "roadWidth", "mRoadWidth");
                    if (w is float && (float)w > 0.5f) { width = (float)w; break; }
                }

            // smooth sampling through the SplineC itself
            try
            {
                foreach (var mb in owner.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (!(TypeEndsWith(mb, "SplineC") || TypeEndsWith(mb, "RoadSpline"))) continue;
                    var m = mb.GetType().GetMethod("GetSplineValue", All);
                    if (m == null) continue;
                    var prm = m.GetParameters();
                    if (prm.Length < 1 || prm.Length > 2) continue;
                    var samples = new List<Vector3>();
                    int count = Mathf.Clamp(pts.Count * 8, 8, 2000);
                    bool ok = true;
                    for (int i = 0; i <= count && ok; i++)
                    {
                        float tt = i / (float)count;
                        object res = prm.Length == 1 ? m.Invoke(mb, new object[] { tt }) : m.Invoke(mb, new object[] { tt, false });
                        if (res is Vector3) samples.Add((Vector3)res); else ok = false;
                    }
                    if (ok && samples.Count >= 2 && (samples[0] - pts[0]).magnitude < 25f && (samples[samples.Count - 1] - pts[pts.Count - 1]).magnitude < 25f)
                        return Dedupe(samples);
                }
            }
            catch (Exception e) { Debug.LogWarning("Road Architect spline sampling failed, using nodes: " + e.Message); }
            return Dedupe(pts);
        }

        public static string DescribeComponents(GameObject go)
        {
            var names = new SortedSet<string>();
            for (var t = go.transform; t != null; t = t.parent)
                foreach (var mb in t.GetComponentsInChildren<MonoBehaviour>(true)) if (mb != null) names.Add(mb.GetType().Name);
            var l = new List<string>(names); if (l.Count > 25) l = l.GetRange(0, 25);
            return string.Join(", ", l);
        }

        static List<Vector3> FromRoadArchitectLegacy(BeamNGRoad road, out float width)
        {
            width = -1f;
            foreach (var comp in Candidates(road.gameObject))
            {
                if (comp == null || comp == road) continue;
                try
                {
                    var spline = Member(comp, "spline", "mSpline", "Spline");
                    if (spline == null) continue;
                    var wObj = Member(comp, "RoadWidth", "roadWidth", "mRoadWidth");
                    if (wObj is float) width = (float)wObj;
                    else
                    {
                        var wm = comp.GetType().GetMethod("RoadWidth", All, null, Type.EmptyTypes, null);
                        if (wm != null) { var wv = wm.Invoke(comp, null); if (wv is float) width = (float)wv; }
                    }

                    var nodes = new List<Vector3>();
                    var nl = Member(spline, "mNodes", "nodes", "Nodes") as IEnumerable;
                    if (nl != null)
                        foreach (var n in nl)
                        {
                            var pv = Member(n, "pos", "position");
                            if (pv is Vector3) nodes.Add((Vector3)pv);
                            else { var tr = Member(n, "transform") as Transform; if (tr != null) nodes.Add(tr.position); }
                        }

                    // smooth sampling through the spline itself when the API allows it
                    var m = spline.GetType().GetMethod("GetSplineValue", All);
                    if (m != null && nodes.Count >= 2)
                    {
                        var prm = m.GetParameters();
                        var samples = new List<Vector3>();
                        int count = Mathf.Clamp(nodes.Count * 8, 8, 2000);
                        bool ok = true;
                        for (int i = 0; i <= count && ok; i++)
                        {
                            float t = i / (float)count;
                            object res = prm.Length == 1 ? m.Invoke(spline, new object[] { t })
                                       : prm.Length == 2 ? m.Invoke(spline, new object[] { t, false }) : null;
                            if (res is Vector3) samples.Add((Vector3)res); else ok = false;
                        }
                        if (ok && samples.Count >= 2 && (samples[0] - samples[samples.Count - 1]).sqrMagnitude > 0.01f) return Dedupe(samples);
                    }
                    if (nodes.Count >= 2) return Dedupe(nodes);
                }
                catch (Exception e) { Debug.LogWarning("Road Architect reflection failed: " + e.Message); }
            }
            return null;
        }

        // ---------------- items.level.json lines ----------------

        /// <summary>BeamNG puts DecalRoads onto the terrain. A road that is not on the terrain somewhere (bridge, tunnel, model without
        /// flattened terrain) keeps its exact height as a chain of waypoints in map.json instead; the game merges both into one network.</summary>
        static bool NeedsExactHeight(RoadPath rp, Func<Vector3, float?> ground)
        {
            if (ground == null) return true;   // map without terrain: the engine does not allow DecalRoads there
            foreach (var p in rp.Points) { var g = ground(p); if (g.HasValue && Mathf.Abs(g.Value - p.y) > 1f) return true; }
            return false;
        }

        static void AddSegment(BeamNGExportContext c, string name, RoadPath rp, List<Vector3> P, float width)
        {
            // points closer together than the road width would be merged into one by the game
            float gap = width * 1.15f; var pts = new List<Vector3>();
            foreach (var p in P) if (pts.Count == 0 || Vector3.Distance(pts[pts.Count - 1], p) >= gap) pts.Add(p);
            var last = P[P.Count - 1];
            if (pts[pts.Count - 1] != last) { if (pts.Count > 1 && Vector3.Distance(pts[pts.Count - 1], last) < gap) pts.RemoveAt(pts.Count - 1); pts.Add(last); }
            pts = Simplify(pts, 0.2f);
            var names = new List<string>();
            for (int i = 0; i < pts.Count; i++)
            {
                string wn = name + "_wp" + i; names.Add(wn);
                var b = BeamNGCoordinateConverter.Position(pts[i]); float h = width * 0.5f;
                c.WaypointLines.Add(new JsonObj().Str("class", "BeamNGWaypoint").Str("name", wn).Str("__parent", "SpeedLimits")
                    .Arr("position", b.x, b.y, b.z).Raw("rotationMatrix", "[1,0,0,0,1,0,0,0,1]").Arr("scale", h, h, h)
                    .Bool("drawDebug", false).Bool("excludeFromMap", false).ToString());
            }
            if (rp.Loop) names.Add(names[0]);
            var o = new JsonObj().Raw("nodes", BeamNGJson.AS(names)).Num("drivability", rp.Drivability).Bool("oneWay", rp.OneWay);
            if (!rp.AutoLanes) o.Bool("autoLanes", false).Num("lanesLeft", rp.LanesLeft).Num("lanesRight", rp.LanesRight);
            if (rp.SpeedLimit > 0f) o.Num("speedLimit", rp.SpeedLimit);
            c.MapSegments.Add(BeamNGJson.Q(name) + ":" + o);
        }

        /// <summary>Ramer-Douglas-Peucker: drops points that lie (almost) on the line between their neighbours.</summary>
        public static List<Vector3> Simplify(List<Vector3> P, float tol)
        {
            if (P.Count < 3) return P;
            var keep = new bool[P.Count]; keep[0] = keep[P.Count - 1] = true;
            var st = new Stack<KeyValuePair<int, int>>(); st.Push(new KeyValuePair<int, int>(0, P.Count - 1));
            while (st.Count > 0)
            {
                var k = st.Pop(); float best = tol; int bi = -1; var a = P[k.Key]; var ab = P[k.Value] - a; float l2 = ab.sqrMagnitude;
                for (int i = k.Key + 1; i < k.Value; i++)
                {
                    float t = l2 < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(P[i] - a, ab) / l2); float d = Vector3.Distance(P[i], a + ab * t);
                    if (d > best) { best = d; bi = i; }
                }
                if (bi < 0) continue;
                keep[bi] = true; st.Push(new KeyValuePair<int, int>(k.Key, bi)); st.Push(new KeyValuePair<int, int>(bi, k.Value));
            }
            var res = new List<Vector3>(); for (int i = 0; i < P.Count; i++) if (keep[i]) res.Add(P[i]);
            return res;
        }

        public static List<string> BuildLines(List<RoadPath> roads, BeamNGExportContext c = null, Func<Vector3, float?> ground = null)
        {
            int exact = 0;
            var lines = new List<string>();
            var used = new HashSet<string>();
            foreach (var rp in roads)
            {
                string name = "road_" + rp.Name; int n = 2;
                while (!used.Add(name)) name = "road_" + rp.Name + "_" + (n++);
                var nodes = new StringBuilder("[");
                // BeamNG builds road edges from node width and neighbouring nodes: drop nodes closer than 2 m and sharp spikes
                // (log: "centerline to edge distance exceeding 20m"), cap the width.
                var clean = new List<Vector3>();
                for (int pi = 0; pi < rp.Points.Count; pi++)
                {
                    var pt = rp.Points[pi]; bool end = pi == rp.Points.Count - 1;
                    if (clean.Count > 0 && Vector3.Distance(clean[clean.Count - 1], pt) < 1.4f)
                    {
                        // the end point is the connection to the next road: it always stays
                        if (end && clean.Count > 1) clean[clean.Count - 1] = pt; else if (end) clean.Add(pt);
                        continue;
                    }
                    if (end) { clean.Add(pt); continue; }
                    if (clean.Count >= 2)
                    {
                        var d1 = clean[clean.Count - 1] - clean[clean.Count - 2]; var d2 = pt - clean[clean.Count - 1]; d1.y = 0f; d2.y = 0f;
                        if (d1.sqrMagnitude > 1e-6f && d2.sqrMagnitude > 1e-6f && Vector3.Dot(d1.normalized, d2.normalized) < -0.5f) continue;
                    }
                    clean.Add(pt);
                }
                if (clean.Count < 2) clean = rp.Points;
                float wcap = Mathf.Clamp(rp.Width, 2f, 24f);
                if (c != null && NeedsExactHeight(rp, ground)) { AddSegment(c, name, rp, clean, wcap); exact++; continue; }
                for (int i = 0; i < clean.Count; i++)
                {
                    var b = BeamNGCoordinateConverter.Position(clean[i]);
                    if (i > 0) nodes.Append(',');
                    nodes.Append(BeamNGJson.A(b.x, b.y, b.z, wcap));
                }
                nodes.Append(']');
                var o = new JsonObj().Str("class", "DecalRoad").Str("name", name).Str("__parent", "Roads")
                    .Str("material", "road_invisible").Num("textureLength", 5f).Num("drivability", rp.Drivability)
                    .Bool("improvedSpline", true).Bool("overObjects", false)   // true: BeamNG searches the ground below the road edges and gets broken points where nothing is below; one of them destroys the whole network
                    .Bool("oneWay", rp.OneWay).Bool("looped", rp.Loop)
                    .Bool("autoLanes", rp.AutoLanes);
                if (!rp.AutoLanes) o.Num("lanesLeft", rp.LanesLeft).Num("lanesRight", rp.LanesRight);
                if (rp.SpeedLimit > 0f) o.Str("speedLimit", rp.SpeedLimit.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));   // text like in the official maps: the game ignores a number here
                o.Raw("nodes", nodes.ToString());
                lines.Add(o.ToString());
            }
            if (exact > 0) c.Report.Add(ReportStatus.PASS, "Roads", $"{exact} road segment(s) are not on a terrain (bridge, tunnel, map without terrain): written with their exact height to map.json.");
            return lines;
        }
    }
}
