using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace UnityToBeamNG
{
    /// <summary>Decides which parts of a 3D model are the drivable road surface (by the names of objects, materials and textures).</summary>
    public static class BeamNGRoadModels
    {
        static readonly Regex Road = new Regex("(?<!b)road|asphalt|street|strasse|stra\u00dfe|highway|motorway|freeway|autobahn|fahrbahn|carriageway|tarmac|racetrack|race_track|raceway|(?<!p)lane(?!t)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex OnRoad = new Regex("zebra|crosswalk|marking|centerline|centreline|centre_line|center_line", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex NotRoad = new Regex("curb|kerb|bordstein|sidewalk|footpath|footway|pavement|paving|gehweg|b\u00fcrgersteig|grass|(dirt|gravel|soil)(?!.*(road|street))|rail|barrier|fence|wall|lamp|light|sign|pole|pillar|bench|(?<!s)tree|bush|cone|building|house|roof|facade|water|terrain|tram|train|collider|shoulder|ditch|bridge_side|props?(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static bool IsRoadName(string s) { return !string.IsNullOrEmpty(s) && Road.IsMatch(s) && !NotRoad.IsMatch(s); }
        public static bool IsNotRoadName(string s) { return !string.IsNullOrEmpty(s) && NotRoad.IsMatch(s); }

        /// <summary>2 = road, 1 = unknown, 0 = something else (curb, sidewalk, lamp ...).</summary>
        static int Rate(MeshRenderer mr, Material m, bool ignoreObjectName)
        {
            string obj = ignoreObjectName ? "" : mr.name;
            if (IsNotRoadName(obj)) return 0;
            if (m != null)
            {
                if (IsNotRoadName(m.name)) return 0;
                if (IsRoadName(m.name) || OnRoad.IsMatch(m.name)) return 2;
                var t = m.HasProperty("_MainTex") ? m.mainTexture : null;
                if (t != null) { if (IsNotRoadName(t.name)) return 0; if (IsRoadName(t.name)) return 2; }
            }
            return IsRoadName(obj) ? 2 : 1;
        }

        static IEnumerable<MeshRenderer> Usable(IEnumerable<MeshRenderer> src)
        {
            foreach (var mr in src)
            {
                if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                var lg = mr.GetComponentInParent<LODGroup>();
                if (lg != null)
                {
                    bool lower = false; var lods = lg.GetLODs();
                    for (int i = 1; i < lods.Length && !lower; i++) foreach (var x in lods[i].renderers) if (x == mr) lower = true;
                    if (lower && System.Array.IndexOf(lods[0].renderers, mr) < 0) continue;
                }
                yield return mr;
            }
        }

        static void AddSurfaces(IEnumerable<MeshRenderer> src, GameObject marked, bool roadsOnly, List<RoadSurface> into, List<string> unreadable)
        {
            var sure = new List<RoadSurface>(); var maybe = new List<RoadSurface>();
            foreach (var mr in Usable(src))
            {
                var mf = mr.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                var mats = mr.sharedMaterials; RoadSurface a = null, b = null;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    int rate = Rate(mr, mats.Length == 0 ? null : mats[Mathf.Min(s, mats.Length - 1)], mr.gameObject == marked);
                    if (rate == 0 || (rate == 1 && roadsOnly)) continue;
                    if (!mesh.isReadable) { unreadable.Add(BeamNGEditorUtilities.HierarchyPath(mr.transform)); break; }
                    if (rate == 2) { if (a == null) sure.Add(a = New(mesh, mr)); a.Submeshes.Add(s); }
                    else { if (b == null) maybe.Add(b = New(mesh, mr)); b.Submeshes.Add(s); }
                }
            }
            into.AddRange(sure.Count > 0 || roadsOnly ? sure : maybe);
        }
        static RoadSurface New(Mesh m, MeshRenderer mr) { return new RoadSurface { Mesh = m, Matrix = mr.transform.localToWorldMatrix, Submeshes = new List<int>() }; }

        /// <summary>Road surfaces of an object the user marked (its own mesh and all meshes below it).</summary>
        public static void FromMarked(GameObject go, List<RoadSurface> into, List<string> unreadable)
        {
            AddSurfaces(go.GetComponentsInChildren<MeshRenderer>(), go, false, into, unreadable);
        }

        /// <summary>All 3D road models of the open scene, recognised by name.</summary>
        public static List<RoadSurface> FromScene(List<string> unreadable)
        {
            var l = new List<RoadSurface>();
            AddSurfaces(Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None), null, true, l, unreadable);
            return l;
        }

        /// <summary>True if the object is a hand-made centre line: at least two direct children that are plain points without a model.</summary>
        public static bool HasPointChildren(GameObject go)
        {
            int n = 0; Vector3 last = Vector3.zero;
            foreach (Transform t in go.transform)
            {
                if (!t.gameObject.activeInHierarchy || t.GetComponentInChildren<Renderer>(true) != null) continue;
                if (n == 0 || (t.position - last).sqrMagnitude > 0.0025f) { n++; last = t.position; }
                if (n >= 2) return true;
            }
            return false;
        }
        public static bool HasMeshes(GameObject go) { return go.GetComponentInChildren<MeshRenderer>() != null; }
    }
}
