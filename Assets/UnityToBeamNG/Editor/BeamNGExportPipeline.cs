using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnityToBeamNG
{
    [Serializable]
    public class ManifestObject
    {
        public string id;
        public string unityName;
        public string hierarchyPath;
        public string prefabSource;
        public string beamNGName;
        public string meshFile;
        public string[] materials;
        public string collision;
        public float[] position;
        public float[] rotationMatrix;
        public float[] scale;
    }

    [Serializable]
    public class ExportManifest
    {
        public string tool = "Unity to BeamNG 0.6.0";
        public string unityVersion;
        public string levelName;
        public string mapName;
        public string author;
        public string coordinateConvention = "BeamNG(x,y,z) = Unity(x,z,y); triangle winding reversed; rotationMatrix transposed.";
        public List<ManifestObject> objects = new List<ManifestObject>();
    }

    public static class BeamNGExportPipeline
    {
        public static BeamNGExportReport LastReport;
        public static string LastExportPath;
        public static string LastZipPath;

        /// <summary>Replaces the progress window (tests: return true = Cancel was pressed).</summary>
        public static Func<string, float, bool> TestProgress;
        static List<Terrain> GroundCache;

        /// <summary>Terrain height below a point, null outside of every terrain.</summary>
        static float? Ground(Vector3 p)
        {
            foreach (var t in GroundCache)
            {
                var o = t.transform.position; var sz = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + sz.x && p.z >= o.z && p.z <= o.z + sz.z) return o.y + t.SampleHeight(p);
            }
            return null;
        }

        public static BeamNGExportReport Validate(BeamNGExportSettings s) { return Run(s, true); }
        public static BeamNGExportReport Export(BeamNGExportSettings s) { return Run(s, false); }

        static BeamNGExportReport Run(BeamNGExportSettings s, bool validateOnly)
        {
            var r = new BeamNGExportReport();
            LastReport = r;
            current = s;
            string tmp = null;
            var ctx = new BeamNGExportContext
            {
                Settings = s,
                Report = r,
                Progress = TestProgress ?? ((step, p) => EditorUtility.DisplayCancelableProgressBar("Unity to BeamNG", step, p))
            };
            GroundCache = null;
            try
            {
                if (ctx.Cancelled("Checking settings", 0.02f)) return Abort(r, tmp);
                BeamNGValidator.ValidateSettings(s, r, !validateOnly);
                if (r.HasErrors) return Finish(s, r, "Error (settings)");

                // scene preparation BEFORE the scan so that generated objects (signal lamps, hidden Road Architect lenses) are part of it
                BeamNGRoadTools.RepairLampMaterials();
                if (BeamNGRoadArchitectSignals.NeedsConversion())
                {
                    int rl, rs; var notes = new List<string>();
                    int ri = BeamNGRoadArchitectSignals.Convert(out rl, out rs, notes);
                    if (ri > 0) r.Add(ReportStatus.PASS, "Traffic", $"Road Architect: {ri} intersection(s) converted automatically ({rl} traffic light(s), {rs} stop sign(s)).");
                    foreach (var nt in notes) r.Add(ReportStatus.WARNING, "Traffic", nt, "");
                }
                {
                    int found = BeamNGRoadTools.FindRoadArchitectRoads();
                    if (found > 0) r.Add(ReportStatus.PASS, "Roads", $"{found} Road Architect road(s) were found and marked automatically.");
                }
                if (ctx.Cancelled("Scanning scene", 0.05f)) return Abort(r, tmp);
                var scan = BeamNGSceneScanner.Scan(s, r);
                BeamNGValidator.ValidateScan(scan, s, r);
                if (validateOnly || r.HasErrors)
                    return Finish(s, r, r.HasErrors ? "Validation: errors" : "Validation ok (nothing exported)");

                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var finalDir = Path.Combine(s.exportDirectory, s.levelName + "_" + stamp);
                for (int k = 2; Directory.Exists(finalDir) || File.Exists(finalDir + ".zip"); k++) finalDir = Path.Combine(s.exportDirectory, s.levelName + "_" + stamp + "_" + k);
                tmp = Path.Combine(s.exportDirectory, ".tmp_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                ctx.Root = tmp;
                ctx.LevelDir = Path.Combine(tmp, "levels", s.levelName);
                ctx.ExtrasDir = Path.Combine(tmp, "extras");
                Directory.CreateDirectory(ctx.LevelDir);
                Directory.CreateDirectory(ctx.ExtrasDir);

                var reg = new BeamNGMaterialRegistry();
                foreach (var rm in BeamNGRoadExporter.RoadArchitectMaterials(reg.RoadMarker)) reg.RoadSurface.Add(rm);
                var tex = new BeamNGTextureExporter(ctx);
                var manifest = new ExportManifest { unityVersion = Application.unityVersion, levelName = s.levelName, mapName = s.mapName, author = s.author };

                ctx.Poll("Roads", 0.06f);
                ctx.RoadPaths = BeamNGRoadExporter.Collect(r, s.autoRoadModels, what => ctx.Poll("Roads: " + what, 0.07f));
                GroundCache = s.exportTerrain ? scan.Terrains : new List<Terrain>();
                ctx.RoadLines = BeamNGRoadExporter.BuildLines(BeamNGSpeedSignExporter.Apply(ctx), ctx, GroundCache.Count > 0 ? Ground : (Func<Vector3, float?>)null);
                ctx.Poll("Traffic", 0.09f);
                BeamNGSignalExporter.Export(ctx);
                BeamNGSpeedSignExporter.WriteMapJson(ctx);

                TerrainResult terrain = null;
                if (s.exportTerrain && scan.Terrains.Count > 0)
                {
                    terrain = BeamNGTerrainExporter.Export(ctx, scan.Terrains, tex);
                    if (ctx.Aborted) return Abort(r, tmp);
                    r.Exported += scan.Terrains.Count;
                }

                var staticLines = new List<string>();
                if (s.exportMeshes && scan.Meshes.Count > 0)
                {
                    staticLines = BeamNGMeshExporter.ExportAll(ctx, scan, reg, manifest);
                    if (ctx.Aborted || staticLines == null) return Abort(r, tmp);
                }
                r.Skipped = scan.SkippedLod + scan.SkippedExcluded + scan.InvalidMeshes;

                ctx.Poll("Water", 0.80f);
                var waterLines = BeamNGWaterExporter.Export(ctx);

                if (ctx.Cancelled("Vegetation (trees, details)", 0.80f)) return Abort(r, tmp);
                var veg = BeamNGVegetationExporter.Export(ctx, scan, reg);
                if (veg == null || ctx.Aborted) return Abort(r, tmp);

                if (ctx.Cancelled("Minimap", 0.845f)) return Abort(r, tmp);
                var mini = BeamNGMinimapExporter.Export(ctx, scan, terrain, veg);
                if (ctx.Aborted) return Abort(r, tmp);

                if (ctx.Cancelled("Converting materials", 0.85f)) return Abort(r, tmp);
                BeamNGMaterialExporter.Export(ctx, reg, tex);

                if (ctx.Cancelled("Writing level files", 0.88f)) return Abort(r, tmp);
                var spawns = BeamNGLevelBuilder.ResolveSpawns(ctx, scan);
                var sky = BeamNGSkyExporter.Export(ctx);
                BeamNGLevelBuilder.Build(ctx, scan, terrain, staticLines, spawns, veg, mini, waterLines, sky);
                BeamNGModInfo.WriteModInfo(ctx);
                BeamNGModInfo.WriteLicensePlate(ctx);

                File.WriteAllText(Path.Combine(ctx.ExtrasDir, "export_manifest.json"), JsonUtility.ToJson(manifest, true), new UTF8Encoding(false));

                if (ctx.Cancelled("Validating structure", 0.9f)) return Abort(r, tmp);
                BeamNGPackageBuilder.ValidateStructure(ctx);
                if (r.HasErrors) { CleanDir(tmp); return Finish(s, r, "Error (validation)"); }

                if (ctx.Cancelled("Creating ZIP", 0.94f)) return Abort(r, tmp);
                var zipName = s.levelName + ".zip";
                var zipTmp = Path.Combine(tmp, zipName);
                BeamNGPackageBuilder.CreateZip(tmp, zipTmp, (name, p) => ctx.Poll("Creating ZIP: " + name, 0.94f + 0.05f * p));
                if (!BeamNGPackageBuilder.VerifyZip(zipTmp, ctx)) { CleanDir(tmp); return Finish(s, r, "Error (ZIP)"); }
                r.Add(ReportStatus.PASS, "ZIP", $"{zipName} created and contents checked (root: levels/{s.levelName}/).");

                ctx.Poll("Finishing", 0.99f);
                r.Save(Path.Combine(tmp, "export_report.txt"));
                Directory.Move(tmp, finalDir);
                tmp = null;
                LastExportPath = finalDir;
                LastZipPath = Path.Combine(finalDir, zipName);

                if (s.copyZipToModsFolder)
                {
                    var dest = Path.Combine(s.beamNGModsFolder, zipName);
                    bool ok = !File.Exists(dest) || EditorUtility.DisplayDialog("Overwrite ZIP?", dest + " already exists. Overwrite?", "Overwrite", "Cancel");
                    if (ok) CopyToMods(ctx, LastZipPath, dest);
                    else r.Add(ReportStatus.WARNING, "ZIP", "Copying to the mods folder was cancelled.");
                }
                return Finish(s, r, r.HasWarningsOrManual() ? "ZIP created, with limitations (not tested in game)" : "ZIP created (not tested in game)");
            }
            catch (OperationCanceledException) { return Abort(r, tmp); }
            catch (Exception e)
            {
                Debug.LogException(e);
                r.Add(ReportStatus.ERROR, "Pipeline", "Unexpected error: " + e.Message, "See the Unity console for details.");
                CleanDir(tmp);
                return Finish(s, r, "Error (exception)");
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        /// <summary>Copies under a temporary name first, so that BeamNG never sees half a file.</summary>
        static void CopyToMods(BeamNGExportContext ctx, string zip, string dest)
        {
            string part = dest + ".part";
            try
            {
                using (var a = File.OpenRead(zip)) using (var b = File.Create(part))
                {
                    var buf = new byte[1 << 20]; int n; long done = 0;
                    while ((n = a.Read(buf, 0, buf.Length)) > 0) { ctx.Poll("Copying to the mods folder", 0.99f + 0.01f * done / Mathf.Max(1, a.Length)); b.Write(buf, 0, n); done += n; }
                }
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(part, dest);
                ctx.Report.Add(ReportStatus.PASS, "ZIP", "ZIP copied to mods folder: " + dest);
            }
            catch (OperationCanceledException) { ctx.Report.Add(ReportStatus.WARNING, "ZIP", "Copying to the mods folder was cancelled. The ZIP itself is finished."); }
            catch (IOException e) { ctx.Report.Add(ReportStatus.WARNING, "ZIP", "The ZIP is finished, but it could not be copied to the mods folder: " + e.Message, "Close BeamNG (it keeps the old map open) or free some disk space, then copy the ZIP yourself or export again."); }
            catch (UnauthorizedAccessException e) { ctx.Report.Add(ReportStatus.WARNING, "ZIP", "The ZIP is finished, but it could not be copied to the mods folder: " + e.Message, "Close BeamNG and copy the ZIP yourself."); }
            finally { try { if (File.Exists(part)) File.Delete(part); } catch { } }
        }

        static BeamNGExportReport Abort(BeamNGExportReport r, string tmp)
        {
            CleanDir(tmp);
            r.Add(ReportStatus.WARNING, "Pipeline", "Export cancelled. Nothing was written.");
            return Finish(current, r, "Cancelled");
        }
        static BeamNGExportSettings current;

        static BeamNGExportReport Finish(BeamNGExportSettings s, BeamNGExportReport r, string status)
        {
            s.lastExportTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            s.lastExportStatus = status;
            s.Save();
            return r;
        }

        static void CleanDir(string dir)
        {
            try { if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }
}
