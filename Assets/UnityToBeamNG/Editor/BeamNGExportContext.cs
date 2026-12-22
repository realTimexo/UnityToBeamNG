using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityToBeamNG
{
    public class WaterArea { public Vector2 Center, Size; public float Yaw; }

    /// <summary>Shared state of one export run.</summary>
    public class BeamNGExportContext
    {
        public BeamNGExportSettings Settings;
        public BeamNGExportReport Report;
        public string Root;        // temporary root folder (contains levels/ and extras/)
        public string LevelDir;    // Root/levels/<levelName>
        public string ExtrasDir;   // Root/extras (NOT zipped)
        public Func<string, float, bool> Progress;
        public bool Aborted;
        public readonly List<string> WaypointLines = new List<string>();   // speed limit chains and roads on bridges (BeamNGWaypoint objects)
        public readonly List<string> MapSegments = new List<string>();     // entries of map.json "segments"
        public readonly Dictionary<Renderer, string> LampNames = new Dictionary<Renderer, string>();
        public List<string> RoadLines = new List<string>();
        public List<RoadPath> RoadPaths = new List<RoadPath>();
        public readonly List<WaterArea> WaterAreas = new List<WaterArea>();
        public readonly Dictionary<BeamNGTrafficLight, string> SignalNames = new Dictionary<BeamNGTrafficLight, string>();
        public readonly List<string> Required = new List<string>(); // relative to LevelDir

        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        string lastStep;

        /// <summary>Updates the progress bar; true if the user pressed Cancel. Stays true once cancelled. Cheap enough for inner loops (asks Unity at most every 80 ms).</summary>
        public bool Cancelled(string step, float p)
        {
            if (Aborted) return true;
            if (Progress == null) return false;
            var head = step.Length > 6 ? step.Substring(0, 6) : step;
            if (watch.IsRunning && head == lastStep && watch.ElapsedMilliseconds < 80) return false;
            lastStep = head; watch.Restart();
            if (Progress(step, p)) Aborted = true;
            return Aborted;
        }

        /// <summary>Like Cancelled, but leaves the current export step at once (the pipeline catches the exception and cleans up).</summary>
        public void Poll(string step, float p) { if (Cancelled(step, p)) throw new OperationCanceledException(); }

        /// <summary>Virtual BeamNG path, e.g. /levels/name/art/shapes/x.dae</summary>
        public string VPath(string rel) { return "/levels/" + Settings.levelName + "/" + rel.Replace('\\', '/'); }

        public string Abs(string rel)
        {
            var p = Path.Combine(LevelDir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            return p;
        }

        /// <summary>Absolute path below the mod root (next to levels/), e.g. lua/ge/extensions/x.lua</summary>
        public string AbsRoot(string rel)
        {
            var p = Path.Combine(Root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            return p;
        }

        public void Require(string rel) { if (!Required.Contains(rel)) Required.Add(rel); }
    }
}
