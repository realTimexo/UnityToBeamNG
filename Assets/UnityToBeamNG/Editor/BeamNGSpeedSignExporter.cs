using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace UnityToBeamNG
{
    /// <summary>
    /// Speed signs, speed zones and pedestrian crossings -> speed limits of the road network. The limit has to be on the road itself (field speedLimit
    /// in m/s): if a second line with a limit lies on top of a road, BeamNG merges both and keeps the HIGHER limit (lua/ge/map.lua, mergeEdgeData).
    /// So the roads are cut where a limit begins or ends. (The sign model itself is a normal mesh.)
    /// </summary>
    public static class BeamNGSpeedSignExporter
    {
        public enum Kind { Sign, Zone, Crossing }

        /// <summary>A limit on a road from metre From to metre To. Start = metre of the sign, Forward = its direction along the road.</summary>
        public class Limit { public RoadPath Road; public float From, To, Start, Speed; public bool Forward; public Kind Kind; }

        /// <summary>Reads all signs, zones and crossings and returns the roads cut into pieces with their limits.</summary>
        public static List<RoadPath> Apply(BeamNGExportContext c)
        {
            var r = c.Report; var limits = new List<Limit>();
            int signs = 0, noRoad = 0, visualOnly = 0, zones = 0, zoneBad = 0, crossings = 0, crossBad = 0;
            foreach (var sg in Object.FindObjectsByType<BeamNGSpeedSign>(FindObjectsSortMode.None))
            {
                if (!sg.gameObject.activeInHierarchy || !sg.exportEnabled) continue;
                if (!sg.affectNavigation) { visualOnly++; continue; }
                RoadPath p; float at; Vector3 tan;
                if (!Project(c.RoadPaths, sg.transform.position, out p, out at, out tan)) { noRoad++; continue; }
                bool fwd = Vector3.Dot(tan, sg.transform.forward) >= 0f;
                limits.Add(new Limit { Road = p, From = fwd ? at : at - sg.lengthMeters, To = fwd ? at + sg.lengthMeters : at, Start = at, Forward = fwd, Speed = sg.MetersPerSecond, Kind = Kind.Sign });
                signs++;
            }
            foreach (var z in Object.FindObjectsByType<BeamNGSpeedZone>(FindObjectsSortMode.None))
            {
                if (!z.gameObject.activeInHierarchy || !z.exportEnabled) continue;
                RoadPath a, b; float sa, sb; Vector3 t;
                if (z.startNode == null || z.endNode == null || !Project(c.RoadPaths, z.startNode.position, out a, out sa, out t) || !Project(c.RoadPaths, z.endNode.position, out b, out sb, out t) || a != b) { zoneBad++; continue; }
                limits.Add(new Limit { Road = a, From = Mathf.Min(sa, sb), To = Mathf.Max(sa, sb), Speed = z.MetersPerSecond, Kind = Kind.Zone });
                zones++;
            }
            foreach (var z in Object.FindObjectsByType<BeamNGPedestrianCrossing>(FindObjectsSortMode.None))
            {
                if (!z.gameObject.activeInHierarchy || !z.exportEnabled) continue;
                RoadPath p; float at; Vector3 t;
                if (!Project(c.RoadPaths, BeamNGSignalExporter.Center(z.transform), out p, out at, out t)) { crossBad++; continue; }
                limits.Add(new Limit { Road = p, From = at - z.distance, To = at + z.distance, Speed = z.MetersPerSecond, Kind = Kind.Crossing });
                crossings++;
            }
            var res = new List<RoadPath>();
            foreach (var rp in c.RoadPaths) res.AddRange(Split(rp, limits.FindAll(l => l.Road == rp)));

            if (signs > 0) r.Add(ReportStatus.PASS, "Traffic", $"{signs} speed sign(s): the limit applies to the road in front of the sign.");
            if (zones > 0) r.Add(ReportStatus.PASS, "Traffic", $"{zones} speed zone(s) written (limit applies to the road between the start and end node).");
            if (crossings > 0) r.Add(ReportStatus.PASS, "Traffic", $"{crossings} pedestrian crossing(s): traffic slows down there.");
            if (zoneBad > 0) r.Add(ReportStatus.WARNING, "Traffic", $"{zoneBad} speed zone(s) not exported: start and end node must both be next to the SAME marked road.", "Assign both nodes and mark the road in the Roads tab.");
            if (crossBad > 0) r.Add(ReportStatus.WARNING, "Traffic", $"{crossBad} pedestrian crossing(s) have no marked road next to them and are only a model.", "Mark the road in the Roads tab.");
            if (noRoad > 0) r.Add(ReportStatus.WARNING, "Traffic", $"{noRoad} speed sign(s) have no marked road within {BeamNGSignalExporter.SnapRange:F0} m: the limit is not applied (the sign is only a model).", "Mark the road in the Roads tab or move the sign next to the road.");
            if (visualOnly > 0) r.Add(ReportStatus.PASS, "Traffic", $"{visualOnly} speed sign(s) are visual only (affectNavigation off).");
            return res;
        }

        /// <summary>map.json: roads with exact height.</summary>
        public static void WriteMapJson(BeamNGExportContext c)
        {
            if (c.MapSegments.Count == 0) return;
            File.WriteAllText(c.Abs("map.json"), "{\n\"segments\":{\n" + string.Join(",\n", c.MapSegments) + "\n}\n}\n", new UTF8Encoding(false));
            c.Require("map.json");
        }

        /// <summary>Limit at metre s; 0 = none (the game chooses one by the road width). A zone counts more than a sign, a new sign more than the one before, a crossing only makes the road slower.</summary>
        static float SpeedAt(List<Limit> limits, float s)
        {
            float zone = 0f, cross = 0f; Limit ahead = null, back = null;
            foreach (var l in limits)
            {
                if (s < l.From || s > l.To) continue;
                if (l.Kind == Kind.Zone) zone = zone > 0f ? Mathf.Min(zone, l.Speed) : l.Speed;
                else if (l.Kind == Kind.Crossing) cross = cross > 0f ? Mathf.Min(cross, l.Speed) : l.Speed;
                else if (l.Forward) { if (ahead == null || l.Start > ahead.Start) ahead = l; }
                else if (back == null || l.Start < back.Start) back = l;
            }
            float v = zone;
            // BeamNG has one limit for both directions of a road: the lower one is used where signs of both directions apply
            if (v <= 0f) v = ahead != null && back != null ? Mathf.Min(ahead.Speed, back.Speed) : ahead != null ? ahead.Speed : back != null ? back.Speed : 0f;
            if (cross > 0f) v = v > 0f ? Mathf.Min(v, cross) : cross;
            return v;
        }

        /// <summary>Cuts a road where its limit changes. Neighbouring pieces share their end point, so the game connects them again.</summary>
        public static List<RoadPath> Split(RoadPath rp, List<Limit> limits)
        {
            var whole = new List<RoadPath> { rp };
            if (limits.Count == 0 || rp.Points.Count < 2) return whole;
            var P = new List<Vector3>(rp.Points);
            if (rp.Loop && Vector3.Distance(P[0], P[P.Count - 1]) > 0.01f) P.Add(P[0]);
            var at = new float[P.Count]; for (int i = 1; i < P.Count; i++) at[i] = at[i - 1] + Vector3.Distance(P[i - 1], P[i]);
            float len = at[P.Count - 1], min = Mathf.Max(6f, rp.Width * 1.25f);   // shorter pieces would be merged into one point by the game
            var cuts = new List<float> { 0f, len };
            foreach (var l in limits) { if (l.From > 0f && l.From < len) cuts.Add(l.From); if (l.To > 0f && l.To < len) cuts.Add(l.To); }
            cuts.Sort();
            var parts = new List<Vector3>();   // from, to, speed
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float a = cuts[i], b = cuts[i + 1]; if (b - a < 0.01f) continue;
                float v = SpeedAt(limits, (a + b) * 0.5f);
                if (parts.Count > 0 && Mathf.Abs(parts[parts.Count - 1].z - v) < 0.01f) parts[parts.Count - 1] = new Vector3(parts[parts.Count - 1].x, b, v);
                else parts.Add(new Vector3(a, b, v));
            }
            while (parts.Count > 1)   // too short pieces join a neighbour
            {
                int i = parts.FindIndex(q => q.y - q.x < min); if (i < 0) break;
                int k = i == 0 ? 1 : i == parts.Count - 1 ? i - 1 : parts[i - 1].y - parts[i - 1].x <= parts[i + 1].y - parts[i + 1].x ? i - 1 : i + 1;
                float v = parts[k].z, w = parts[i].z; if (w > 0f && (v <= 0f || w < v)) v = w;
                int lo = Mathf.Min(i, k); parts[lo] = new Vector3(parts[lo].x, parts[lo + 1].y, v); parts.RemoveAt(lo + 1);
            }
            if (parts.Count == 1) { rp = Copy(rp, rp.Name, rp.Points, parts[0].z); rp.Loop = whole[0].Loop; return new List<RoadPath> { rp }; }
            var res = new List<RoadPath>();
            for (int k = 0; k < parts.Count; k++)
            {
                var pts = new List<Vector3> { Point(P, at, parts[k].x) };
                for (int i = 0; i < P.Count; i++) if (at[i] > parts[k].x + 0.5f && at[i] < parts[k].y - 0.5f) pts.Add(P[i]);
                pts.Add(Point(P, at, parts[k].y));
                res.Add(Copy(rp, rp.Name + "_part" + (k + 1), pts, parts[k].z));
            }
            return res;
        }

        static RoadPath Copy(RoadPath o, string name, List<Vector3> pts, float limit)
        {
            return new RoadPath { Name = name, Points = pts, Width = o.Width, Drivability = o.Drivability, OneWay = o.OneWay, AutoLanes = o.AutoLanes, LanesLeft = o.LanesLeft, LanesRight = o.LanesRight, SpeedLimit = limit };
        }

        static Vector3 Point(List<Vector3> P, float[] at, float s)
        {
            for (int i = 1; i < P.Count; i++) if (s <= at[i]) return Vector3.Lerp(P[i - 1], P[i], (s - at[i - 1]) / Mathf.Max(1e-4f, at[i] - at[i - 1]));
            return P[P.Count - 1];
        }

        /// <summary>Nearest marked road, the metre on it and its direction there.</summary>
        static bool Project(List<RoadPath> roads, Vector3 pos, out RoadPath path, out float at, out Vector3 tan)
        {
            path = null; at = 0f; tan = Vector3.forward; float best = BeamNGSignalExporter.SnapRange * BeamNGSignalExporter.SnapRange;
            foreach (var rp in roads)
            {
                float s = 0f;
                for (int i = 0; i + 1 < rp.Points.Count; i++)
                {
                    var a = rp.Points[i]; var full = rp.Points[i + 1] - a; float len = full.magnitude;
                    var ab = full; ab.y = 0f; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) { s += len; continue; }
                    var ap = pos - a; ap.y = 0f; float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / l2);
                    var d = pos - (a + full * t); d.y *= 0.5f;   // height counts as well: a sign on a bridge is not for the road below
                    if (d.sqrMagnitude < best) { best = d.sqrMagnitude; path = rp; at = s + len * t; tan = ab.normalized; }
                    s += len;
                }
            }
            return path != null;
        }
    }
}
