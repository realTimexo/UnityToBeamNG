#if UNITYTOBEAMNG_TESTS
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using NUnit.Framework;
using UnityEngine;

namespace UnityToBeamNG.Tests
{
    public class BeamNGTests
    {
        [Test]
        public void Converter_SwapsYZ()
        {
            Assert.AreEqual(new Vector3(1, 3, 2), BeamNGCoordinateConverter.Position(new Vector3(1, 2, 3)));
        }

        [Test]
        public void Converter_Identity_GivesIdentityMatrix()
        {
            var m = BeamNGCoordinateConverter.RotationMatrix(BeamNGCoordinateConverter.Rotation(Quaternion.identity));
            CollectionAssert.AreEqual(new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, m);
        }

        [Test]
        public void Converter_UnityYaw90_UsesTransposedLayout()
        {
            // Unity: facing +Z (north); after a 90 degree yaw it faces +X (east).
            // Standard column-vector matrix would be [0,1,0,-1,0,0,0,0,1]; BeamNG layout is its transpose.
            var m = BeamNGCoordinateConverter.RotationMatrix(BeamNGCoordinateConverter.Rotation(Quaternion.Euler(0, 90, 0)));
            CollectionAssert.AreEqual(new float[] { 0, -1, 0, 1, 0, 0, 0, 0, 1 }, RoundAll(m));
        }

        [Test]
        public void Converter_UnityPitch_IsTransposedToo()
        {
            // 11 degree pitch around Unity X: the standard layout has +sin at [1][2]; the transposed layout has it at [2][1].
            var m = BeamNGCoordinateConverter.RotationMatrix(BeamNGCoordinateConverter.Rotation(Quaternion.Euler(11, 0, 0)));
            Assert.AreEqual(Mathf.Sin(11 * Mathf.Deg2Rad), m[7], 1e-4f);
            Assert.AreEqual(-Mathf.Sin(11 * Mathf.Deg2Rad), m[5], 1e-4f);
        }

        static float[] RoundAll(float[] v)
        {
            var o = new float[v.Length];
            for (int i = 0; i < v.Length; i++) o[i] = Mathf.Round(v[i] * 1000f) / 1000f + 0f;
            return o;
        }

        [Test]
        public void Converter_MatrixIsOrthonormalForArbitraryRotation()
        {
            var m = BeamNGCoordinateConverter.RotationMatrix(BeamNGCoordinateConverter.Rotation(Quaternion.Euler(10, 20, 30)));
            float det = m[0] * (m[4] * m[8] - m[5] * m[7]) - m[1] * (m[3] * m[8] - m[5] * m[6]) + m[2] * (m[3] * m[7] - m[4] * m[6]);
            Assert.AreEqual(1f, det, 1e-4f);
        }

        [Test]
        public void LevelName_Validation()
        {
            Assert.IsTrue(BeamNGEditorUtilities.IsValidLevelName("my_map_1"));
            Assert.IsFalse(BeamNGEditorUtilities.IsValidLevelName("My Map"));
            Assert.IsFalse(BeamNGEditorUtilities.IsValidLevelName(""));
        }

        [Test]
        public void Json_ObjectIsSingleLine()
        {
            var l = new JsonObj().Str("class", "SpawnSphere").Arr("position", 1, 2.5f, 3).ToString();
            Assert.AreEqual("{\"class\":\"SpawnSphere\",\"position\":[1,2.5,3]}", l);
            Assert.IsFalse(l.Contains("\n"));
        }

        [Test]
        public void Dae_ForCube_HasCorrectCounts()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var mesh = go.GetComponent<MeshFilter>().sharedMesh;
                var r = new BeamNGExportReport();
                var dae = BeamNGMeshExporter.BuildDae(mesh, "cube", new[] { "mat" }, r);
                StringAssert.Contains("<triangles material=\"mat-material\" count=\"12\">", dae);
                StringAssert.Contains("count=\"72\"", dae);
                Assert.IsFalse(r.HasErrors);
            }
            finally { Object.DestroyImmediate(go); }
        }

        // ---- Full run: terrain + cube + spawn -> ZIP ----
        [Test]
        public void Pipeline_ProducesZipWithExpectedStructure()
        {
            var dir = Path.Combine(Path.GetTempPath(), "bng_test_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var td = new TerrainData { heightmapResolution = 129, size = new Vector3(200, 40, 200) };
            var terrain = Terrain.CreateTerrainGameObject(td);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.position = new Vector3(50, 5, 50);
            var spawn = new GameObject("spawn");
            spawn.AddComponent<BeamNGSpawnPoint>().spawnName = "spawns_default";
            spawn.transform.position = new Vector3(100, 2, 100);
            try
            {
                var s = new BeamNGExportSettings
                {
                    persist = false,
                    levelName = "test_level",
                    mapName = "Test",
                    exportDirectory = dir,
                    terrainResolution = 128
                };
                var r = BeamNGExportPipeline.Export(s);
                Assert.IsFalse(r.HasErrors, r.ToText());
                Assert.IsTrue(File.Exists(BeamNGExportPipeline.LastZipPath), "ZIP is missing");

                var names = new List<string>();
                using (var za = new ZipArchive(File.OpenRead(BeamNGExportPipeline.LastZipPath), ZipArchiveMode.Read))
                    foreach (var e in za.Entries) names.Add(e.FullName);

                CollectionAssert.Contains(names, "levels/test_level/info.json");
                CollectionAssert.Contains(names, "levels/test_level/theTerrain.ter");
                CollectionAssert.Contains(names, "levels/test_level/main/items.level.json");
                CollectionAssert.Contains(names, "levels/test_level/main/MissionGroup/Gameplay/items.level.json");
                CollectionAssert.Contains(names, "levels/test_level/main.materials.json");
                foreach (var n in names) Assert.IsFalse(n.Contains("\\"), n);

                // .ter size: 1 + 4 + R*R*2 + R*R + 4 + names
                var terEntry = names.Find(n => n.EndsWith("theTerrain.ter"));
                using (var za = new ZipArchive(File.OpenRead(BeamNGExportPipeline.LastZipPath), ZipArchiveMode.Read))
                    Assert.GreaterOrEqual(za.GetEntry(terEntry).Length, 1 + 4 + 128L * 128 * 3 + 4);
            }
            finally
            {
                Object.DestroyImmediate(terrain);
                Object.DestroyImmediate(td);
                Object.DestroyImmediate(cube);
                Object.DestroyImmediate(spawn);
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void Forest_Line_HasDocumentedFields()
        {
            var line = BeamNGVegetationExporter.ForestLine("tree_oak", new Vector3(1.5f, 2f, 3f), new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, 0.85f);
            Assert.AreEqual("{\"type\":\"tree_oak\",\"pos\":[1.5,2,3],\"rotationMatrix\":[1,0,0,0,1,0,0,0,1],\"scale\":0.85}", line);
        }

        [Test]
        public void Forest_Collision_ShapesPointOutward()
        {
            foreach (var col in new[] { BeamNGVegetationExporter.MakePrism(new Vector2(0, 0), 0.4f, 0f, 5f, 8), BeamNGVegetationExporter.MakeBox(new Bounds(Vector3.zero, Vector3.one * 2f)) })
            {
                var center = Vector3.zero;
                foreach (var v in col.V) center += v;
                center /= col.V.Length;
                for (int i = 0; i < col.T.Length; i += 3)
                {
                    var a = col.V[col.T[i]]; var b = col.V[col.T[i + 1]]; var c = col.V[col.T[i + 2]];
                    Assert.Greater(Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - center), 0f);
                }
            }
        }

        [Test]
        public void Foliage_Detection_IgnoresBark()
        {
            var shader = Shader.Find("Standard");
            var leaf = new Material(shader) { name = "Oak_Leaves" };
            var bark = new Material(shader) { name = "Oak_Bark" };
            try
            {
                Assert.IsTrue(BeamNGVegetationExporter.LooksLikeFoliage(leaf));
                Assert.IsFalse(BeamNGVegetationExporter.LooksLikeFoliage(bark));
            }
            finally { Object.DestroyImmediate(leaf); Object.DestroyImmediate(bark); }
        }

        [Test]
        public void Pipeline_WithoutSpawn_FailsWithError()
        {
            var dir = Path.Combine(Path.GetTempPath(), "bng_test_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var s = new BeamNGExportSettings { persist = false, levelName = "no_spawn", exportDirectory = dir };
                var r = BeamNGExportPipeline.Export(s);
                Assert.IsTrue(r.HasErrors);
                Assert.AreEqual(0, Directory.GetFiles(dir, "*.zip", SearchOption.AllDirectories).Length);
            }
            finally { Object.DestroyImmediate(cube); try { Directory.Delete(dir, true); } catch { } }
        }

        // ---------- roads from 3D models ----------

        static Mesh Strip(params Vector3[] line) { return Strip(8f, line); }

        /// <summary>Flat road mesh along a line (one quad per section).</summary>
        static Mesh Strip(float width, Vector3[] line)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
            for (int i = 0; i < line.Length; i++)
            {
                var d = line[Mathf.Min(i + 1, line.Length - 1)] - line[Mathf.Max(i - 1, 0)]; d.y = 0; d.Normalize();
                var side = new Vector3(d.z, 0, -d.x) * width * 0.5f;
                v.Add(line[i] - side); v.Add(line[i] + side); uv.Add(new Vector2(0, i)); uv.Add(new Vector2(1, i));
                if (i > 0) { int b = i * 2; t.AddRange(new[] { b - 2, b, b - 1, b - 1, b, b + 1 }); }
            }
            var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static List<BeamNGRoadTracer.Line> Trace(params Mesh[] meshes)
        {
            var l = new List<RoadSurface>(); int wide;
            foreach (var m in meshes) l.Add(new RoadSurface { Mesh = m, Matrix = Matrix4x4.identity, Submeshes = new List<int> { 0 } });
            return BeamNGRoadTracer.Trace(l, null, out wide);
        }

        static float Length(List<Vector3> p) { float s = 0; for (int i = 1; i < p.Count; i++) s += Vector3.Distance(p[i - 1], p[i]); return s; }

        [Test]
        public void Tracer_StraightRoad_IsOneLineFromEndToEnd()
        {
            foreach (var yaw in new[] { 0f, 30f, 45f, 77f })
            {
                var q = Quaternion.Euler(0, yaw, 0);
                var l = Trace(Strip(q * new Vector3(0, 2, 0), q * new Vector3(0, 2, 100)));
                Assert.AreEqual(1, l.Count, "yaw " + yaw);
                Assert.AreEqual(8f, l[0].Width, 1f, "width at yaw " + yaw);
                Assert.AreEqual(100f, Length(l[0].Points), 3f, "length at yaw " + yaw);
                foreach (var p in l[0].Points) { var o = Quaternion.Inverse(q) * p; Assert.Less(Mathf.Abs(o.x), 0.8f, "yaw " + yaw); Assert.AreEqual(2f, p.y, 0.01f); }
            }
        }

        [Test]
        public void Tracer_Crossing_HasFourArmsWithOneSharedPoint()
        {
            var l = Trace(Strip(new Vector3(-60, 0, 0), new Vector3(60, 0, 0)), Strip(new Vector3(0, 0, -60), new Vector3(0, 0, 60)));
            Assert.AreEqual(4, l.Count);
            foreach (var x in l) { var a = x.Points[0]; var b = x.Points[x.Points.Count - 1]; Assert.Less(Mathf.Min(a.magnitude, b.magnitude), 1f); Assert.AreEqual(60f, Length(x.Points), 3f); }
        }

        [Test]
        public void Tracer_BridgeOverRoad_StaysSeparate()
        {
            var l = Trace(Strip(new Vector3(-60, 0, 0), new Vector3(60, 0, 0)), Strip(new Vector3(0, 6, -60), new Vector3(0, 6, 60)));
            Assert.AreEqual(2, l.Count);
            foreach (var x in l) Assert.AreEqual(120f, Length(x.Points), 3f);
        }

        [Test]
        public void Tracer_CurbStrip_IsNoRoad()
        {
            Assert.AreEqual(0, Trace(Strip(0.4f, new[] { new Vector3(0, 0, 0), new Vector3(0, 0, 80) })).Count);
        }

        [Test]
        public void RoadNames_CurbsAndLampsAreNoRoads()
        {
            foreach (var n in new[] { "roads_3_4", "road_8f21", "Asphalt 01", "MainStreet", "Strasse", "dirt_road" }) Assert.IsTrue(BeamNGRoadModels.IsRoadName(n), n);
            foreach (var n in new[] { "street_lamp", "StreetLight", "road_curb", "roadsign", "broadleaf", "plane", "railroad", "planet", "Sidewalk", "tree_street", "gravel" }) Assert.IsFalse(BeamNGRoadModels.IsRoadName(n), n);
        }

        [Test]
        public void MarkedModel_BecomesRoadNetwork_EvenNextToOtherObjects()
        {
            var parent = new GameObject("World"); var objs = new List<GameObject> { parent };
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("Piece " + i); go.transform.SetParent(parent.transform); go.transform.position = new Vector3(0, 0, i * 50f);
                go.AddComponent<MeshFilter>().sharedMesh = Strip(new Vector3(0, 0, 0), new Vector3(0, 0, 50)); go.AddComponent<MeshRenderer>();
                go.AddComponent<BeamNGRoad>();   // default source, like marks made with older versions
                objs.Add(go);
            }
            try
            {
                var r = new BeamNGExportReport(); var l = BeamNGRoadExporter.Collect(r);
                Assert.AreEqual(1, l.Count, r.ToText());
                Assert.AreEqual(150f, Length(l[0].Points), 3f);
                var line = BeamNGRoadExporter.BuildLines(l)[0];
                StringAssert.Contains("\"overObjects\":false", line);
            }
            finally { Object.DestroyImmediate(parent); }
        }

        static RoadPath Line(float w, params Vector3[] p) { return new RoadPath { Name = "r", Width = w, Points = new List<Vector3>(p) }; }

        [Test]
        public void Network_ConnectsTJunction_AndCrossing_ButNotBridge()
        {
            int j, c;
            var t = new List<RoadPath> { Line(8, new Vector3(-50, 0, 0), new Vector3(50, 0, 0)), Line(8, new Vector3(3, 0, 4.5f), new Vector3(3, 0, 60)) };
            BeamNGRoadNetwork.Connect(t, out j, out c);
            Assert.AreEqual(1, j); CollectionAssert.Contains(t[0].Points, t[1].Points[0]);

            var x = new List<RoadPath> { Line(8, new Vector3(-50, 0, 0), new Vector3(50, 0, 0)), Line(8, new Vector3(3, 0.5f, -60), new Vector3(3, 0.5f, 60)) };
            BeamNGRoadNetwork.Connect(x, out j, out c);
            Assert.AreEqual(1, c); Assert.AreEqual(3, x[0].Points.Count); Assert.AreEqual(x[0].Points[1], x[1].Points[1]);

            var b = new List<RoadPath> { Line(8, new Vector3(-50, 0, 0), new Vector3(50, 0, 0)), Line(8, new Vector3(3, 6, -60), new Vector3(3, 6, 60)) };
            BeamNGRoadNetwork.Connect(b, out j, out c);
            Assert.AreEqual(0, c + j); Assert.AreEqual(2, b[0].Points.Count);
        }

        // ---------- meshes ----------

        [Test]
        public void Dae_DetailLevelName_KeepsItsPixelSize()
        {
            var m = Strip(new Vector3(0, 0, 0), new Vector3(0, 0, 50)); var w = new StringWriter();
            BeamNGMeshExporter.Write(w, m, "House 12", new[] { "wall" }, new BeamNGExportReport(), null, null, new ShapeOptions { LodPixels = 60, Lod1 = m, Lod1Pixels = 12 });
            StringAssert.Contains("name=\"House_12_a60\"", w.ToString()); StringAssert.Contains("name=\"House_12_a12\"", w.ToString());
        }

        [Test]
        public void Dae_SharedVertex_WithTwoTilings_IsCopied()
        {
            var m = new Mesh { vertices = new[] { new Vector3(0, 0, 0), new Vector3(0, 0, 1), new Vector3(1, 0, 0), new Vector3(1, 0, 1) }, uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 0), new Vector2(1, 1) }, subMeshCount = 2 };
            m.SetTriangles(new[] { 0, 1, 2 }, 0); m.SetTriangles(new[] { 2, 1, 3 }, 1);
            var w = new StringWriter();
            BeamNGMeshExporter.Write(w, m, "wall", new[] { "a", "b" }, new BeamNGExportReport(), new[] { new Vector4(1, 1, 0, 0), new Vector4(5, 5, 0, 0) });
            StringAssert.Contains("wall-uv-arr\" count=\"12\">0 0 0 1 1 0 5 5 5 0 0 5 ", w.ToString().Replace("_mesh", ""));
        }

        [Test]
        public void Lod_WithMissingCurb_IsRejected()
        {
            // house block (submesh 0) + thin curb (submesh 1): a coarse grid deletes the curb
            var cube = GameObject.CreatePrimitive(PrimitiveType.Sphere).GetComponent<MeshFilter>(); var big = cube.sharedMesh; Object.DestroyImmediate(cube.gameObject);
            var v = new List<Vector3>(big.vertices); var uv = new List<Vector2>(big.uv); var t1 = big.triangles; int n = v.Count; var t2 = new List<int>();
            for (int i = 0; i < 40; i++) { v.Add(new Vector3(i * 0.02f, 0, 0)); v.Add(new Vector3(i * 0.02f, 0, 0.005f)); uv.Add(Vector2.right * i); uv.Add(new Vector2(i, 1)); if (i > 0) { int b = n + i * 2; t2.AddRange(new[] { b - 2, b, b - 1, b - 1, b, b + 1 }); } }
            var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.subMeshCount = 2; m.SetTriangles(t1, 0); m.SetTriangles(t2, 1); m.RecalculateNormals(); m.RecalculateBounds();
            var lod = BeamNGMeshSimplifier.Simplify(m, 0.1f, true);
            Assert.IsNotNull(lod); Assert.IsFalse(BeamNGMeshSimplifier.LooksLike(m, lod)); Assert.IsTrue(BeamNGMeshSimplifier.LooksLike(m, m));
        }

        // ---------- mod info, license plate, cancel ----------

        [Test]
        public void Plate_Pattern()
        {
            Assert.AreEqual("K {c}{c} {d}{d}{d}", BeamNGModInfo.PlatePattern(" k @@ ### "));
            Assert.AreEqual("ABC", BeamNGModInfo.PlatePattern("a\"{b}c"));
            Assert.AreEqual(BeamNGModInfo.MaxPlateLength, BeamNGModInfo.PlatePattern("ABCDEFGHIJKLMNOP").Length);
        }

        static GameObject[] SmallScene()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); cube.transform.localScale = new Vector3(100, 1, 100);
            var spawn = new GameObject("spawn"); spawn.AddComponent<BeamNGSpawnPoint>().spawnName = "spawns_default"; spawn.transform.position = new Vector3(0, 2, 0);
            return new[] { cube, spawn };
        }

        [Test]
        public void Pipeline_WritesModInfoIconAndPlate()
        {
            var dir = Path.Combine(Path.GetTempPath(), "bng_test_" + System.Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            var objs = SmallScene();
            try
            {
                var icon = Path.Combine(dir, "my icon.png"); var t = new Texture2D(64, 32); File.WriteAllBytes(icon, t.EncodeToPNG());
                var s = new BeamNGExportSettings { persist = false, levelName = "info_level", mapName = "Info Map", author = "me", description = "Line \"one\"", exportDirectory = dir, modIconPath = icon, licensePlateText = "K @@ ###", licensePlateStyle = BeamNGPlateStyle.GermanEU };
                var r = BeamNGExportPipeline.Export(s); Assert.IsFalse(r.HasErrors, r.ToText());
                using (var za = new ZipArchive(File.OpenRead(BeamNGExportPipeline.LastZipPath), ZipArchiveMode.Read))
                {
                    string id = "mod_info/" + BeamNGModInfo.ModId("info_level") + "/";
                    Assert.IsNotNull(za.GetEntry(id + "icon.jpg")); Assert.IsNotNull(za.GetEntry("vehicles/common/licenseplates/info_level/licensePlate-default.sktemplate.json"));
                    using (var sr = new StreamReader(za.GetEntry(id + "info.json").Open())) { var j = sr.ReadToEnd(); StringAssert.Contains("\"tag_line\":\"Line \\\"one\\\"\"", j); StringAssert.Contains("\"title\":\"Info Map\"", j); }
                }
            }
            finally { foreach (var o in objs) Object.DestroyImmediate(o); try { Directory.Delete(dir, true); } catch { } }
        }

        [Test]
        public void Cancel_WorksInEveryStep_AndLeavesNothingBehind()
        {
            var dir = Path.Combine(Path.GetTempPath(), "bng_test_" + System.Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            var objs = SmallScene(); var steps = new List<string>();
            try
            {
                var s = new BeamNGExportSettings { persist = false, levelName = "cancel_level", exportDirectory = dir };
                BeamNGExportPipeline.TestProgress = (step, p) => { steps.Add(step); return false; };
                BeamNGExportPipeline.Export(s); Assert.Greater(steps.Count, 10);
                foreach (var d in Directory.GetDirectories(dir)) Directory.Delete(d, true);
                int total = steps.Count;
                for (int stop = 0; stop < total - 1; stop++)
                {
                    int n = 0; BeamNGExportPipeline.TestProgress = (step, p) => n++ == stop;
                    var r = BeamNGExportPipeline.Export(s);
                    if (n <= stop) continue;
                    Assert.AreEqual("Cancelled", s.lastExportStatus, "step " + stop + " " + steps[stop]);
                    Assert.AreEqual(0, Directory.GetFileSystemEntries(dir).Length, "files left after step " + stop + " " + steps[stop]);
                }
            }
            finally { BeamNGExportPipeline.TestProgress = null; foreach (var o in objs) Object.DestroyImmediate(o); try { Directory.Delete(dir, true); } catch { } }
        }

        // ---- 0.6.0: sky, time, normal maps, spawn pictures, yield signs, crossings, thin shapes ----
        static string ReadZip(string name)
        {
            using (var za = new ZipArchive(File.OpenRead(BeamNGExportPipeline.LastZipPath), ZipArchiveMode.Read))
            { var e = za.GetEntry(name); if (e == null) return null; using (var sr = new StreamReader(e.Open())) return sr.ReadToEnd(); }
        }

        static byte[] ZipBytes(string name)
        {
            using (var za = new ZipArchive(File.OpenRead(BeamNGExportPipeline.LastZipPath), ZipArchiveMode.Read))
            using (var st = za.GetEntry(name).Open()) using (var ms = new MemoryStream()) { st.CopyTo(ms); return ms.ToArray(); }
        }

        [Test]
        public void Normal_IsUnpackedFromEveryUnityFormat()
        {
            var want = new Color32(200, 90, 0, 255);
            foreach (var p in new[] { new Color32(200, 90, 220, 255), new Color32(255, 90, 255, 200), new Color32(200, 90, 0, 255) })   // RGB, DXT5nm (AG), BC5 (RG)
            {
                var n = BeamNGTextureExporter.UnpackNormal(p, 1f);
                Assert.AreEqual(want.r, n.r, 2, p.ToString()); Assert.AreEqual(want.g, n.g, 2, p.ToString()); Assert.Greater(n.b, 200);
            }
            Assert.AreEqual(new Color32(128, 128, 255, 255), BeamNGTextureExporter.UnpackNormal(new Color32(128, 128, 255, 255), 1f));
            Assert.Less(BeamNGTextureExporter.UnpackNormal(new Color32(200, 128, 255, 255), 0.5f).r, 180);
        }

        [Test]
        public void Sky_FacePictures_AreCompleteAndDistinct()
        {
            for (int f = 0; f < 6; f++)
            {
                var hit = new HashSet<int>();
                for (int d = 0; d < 8; d++) for (int r = 0; r < 8; r++) { int u, v; BeamNGSkyExporter.FacePixel(f, 8, r, d, out u, out v); hit.Add(v * 8 + u); }
                Assert.AreEqual(64, hit.Count, "face " + f);
            }
        }

        [Test]
        public void ThinShapes_AreRecognised()
        {
            foreach (var n in new[] { "Curb_01", "kerb stone", "Sidewalk", "wooden_fence", "GuardRail", "Leitplanke_3", "Hedge", "rail" }) Assert.IsTrue(BeamNGMeshExporter.IsThinName(n), n);
            foreach (var n in new[] { "House", "Tree", "train", "Trailer", "Car" }) Assert.IsFalse(BeamNGMeshExporter.IsThinName(n), n);
        }

        [Test]
        public void SpeedLimits_CutTheRoad_AndPiecesStayConnected()
        {
            var rp = new RoadPath { Name = "r", Width = 8f }; for (int i = 0; i <= 40; i++) rp.Points.Add(new Vector3(0, 0, i * 10));
            System.Func<float, float, float, BeamNGSpeedSignExporter.Kind, BeamNGSpeedSignExporter.Limit> lim = (a, b, v, k) => new BeamNGSpeedSignExporter.Limit { Road = rp, From = a, To = b, Start = a, Forward = true, Speed = v, Kind = k };
            var parts = BeamNGSpeedSignExporter.Split(rp, new List<BeamNGSpeedSignExporter.Limit> { lim(100, 300, 20, BeamNGSpeedSignExporter.Kind.Sign), lim(200, 900, 10, BeamNGSpeedSignExporter.Kind.Sign), lim(135, 165, 8, BeamNGSpeedSignExporter.Kind.Crossing) });
            CollectionAssert.AreEqual(new[] { 0f, 20f, 8f, 20f, 10f }, parts.ConvertAll(p => p.SpeedLimit));
            for (int i = 1; i < parts.Count; i++) Assert.AreEqual(parts[i - 1].Points[parts[i - 1].Points.Count - 1], parts[i].Points[0]);
            Assert.AreEqual(rp.Points[0], parts[0].Points[0]); Assert.AreEqual(rp.Points[40], parts[4].Points[parts[4].Points.Count - 1]);
            Assert.AreEqual(1, BeamNGSpeedSignExporter.Split(rp, new List<BeamNGSpeedSignExporter.Limit>()).Count);
        }

        [Test]
        public void SignNames_AreRecognised()
        {
            Assert.AreEqual(2, BeamNGRoadTools.KindByName("Yield Sign (3)")); Assert.AreEqual(2, BeamNGRoadTools.KindByName("sign_give-way"));
            Assert.AreEqual(1, BeamNGRoadTools.KindByName("StopSign_02")); Assert.AreEqual(3, BeamNGRoadTools.KindByName("Crosswalk_A"));
            Assert.AreEqual(0, BeamNGRoadTools.KindByName("crosswalk_sign")); Assert.AreEqual(0, BeamNGRoadTools.KindByName("BusStop"));
        }

        [Test]
        public void Pipeline_SkyTimePicturesSignsAndNormals()
        {
            var dir = Path.Combine(Path.GetTempPath(), "bng_test_" + System.Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            var made = new List<Object>(); var oldSky = RenderSettings.skybox;
            try
            {
                System.Func<string, Vector3, GameObject> obj = (n, p) => { var g = new GameObject(n); g.transform.position = p; made.Add(g); return g; };
                var road = obj("road", Vector3.zero); road.AddComponent<BeamNGRoad>();
                for (int i = 0; i < 11; i++) { var q = new GameObject("p" + i); q.transform.SetParent(road.transform); q.transform.position = new Vector3(0, 0, -100 + i * 20); }
                var a = obj("a", new Vector3(0, 1, -50)).AddComponent<BeamNGSpawnPoint>(); a.spawnName = "spawn_a"; a.description = "First place";
                var b = obj("b", new Vector3(0, 1, 50)).AddComponent<BeamNGSpawnPoint>(); b.spawnName = "spawn_b"; b.isDefault = false;
                var pic = new Texture2D(32, 18); for (int i = 0; i < 32 * 18; i++) pic.SetPixel(i % 32, i / 32, Color.red); pic.Apply(); made.Add(pic);
                var d = obj("d", new Vector3(0, 1, 0)).AddComponent<BeamNGSpawnPoint>(); d.spawnName = "spawn_d"; d.isDefault = false; d.preview = pic;
                var y1 = obj("yield_east", new Vector3(5, 0, 80)).AddComponent<BeamNGTrafficSign>(); y1.type = BeamNGSignType.Yield; y1.autoDirection = true;
                var y2 = obj("yield_west", new Vector3(-5, 0, -80)).AddComponent<BeamNGTrafficSign>(); y2.type = BeamNGSignType.Yield; y2.autoDirection = true;
                obj("zebra", new Vector3(0, 0, 10)).AddComponent<BeamNGPedestrianCrossing>();
                var bump = new Texture2D(32, 32, TextureFormat.RGBA32, false, true); for (int i = 0; i < 1024; i++) bump.SetPixel(i % 32, i / 32, new Color(0.7f, 0.4f, 0.9f, 1f)); bump.Apply(); bump.name = "bump"; made.Add(bump);
                var mat = new Material(Shader.Find("Standard")) { name = "bumpy" }; mat.SetTexture("_BumpMap", bump); made.Add(mat);
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); made.Add(cube); cube.GetComponent<MeshRenderer>().sharedMaterial = mat; cube.transform.position = new Vector3(20, 0, 0);
                var sky = new Material(Shader.Find("Skybox/Procedural")) { name = "test_sky" }; made.Add(sky);
                var s = new BeamNGExportSettings { persist = false, levelName = "sky_level", mapName = "Sky", exportDirectory = dir, timeOfDay = 0.87f, skyMode = BeamNGSkyMode.UnitySkybox, skyAsset = sky, skyFaceSize = 256 };
                var r = BeamNGExportPipeline.Export(s);
                Assert.IsFalse(r.HasErrors, r.ToText());
                const string L = "levels/sky_level/";
                var env = ReadZip(L + "main/MissionGroup/Environment/items.level.json");
                StringAssert.Contains("\"time\":0.87", env); StringAssert.Contains("\"version\":2", env);
                StringAssert.Contains("\"class\":\"SkyBox\"", env); StringAssert.Contains("\"fogDensity\":0,", env); StringAssert.Contains("sky_level_unity_sky_cubemap", env);
                StringAssert.Contains("skybox_6.png", ReadZip(L + "art/skies/unity_sky/main.materials.json"));
                Assert.IsNotNull(ReadZip(L + "unity_sky.json")); Assert.IsNotNull(ReadZip("lua/ge/extensions/unityToBeamNG/sky.lua")); Assert.IsNotNull(ReadZip("scripts/unity_to_beamng_sky/modScript.lua"));
                var t = new Texture2D(2, 2); made.Add(t); t.LoadImage(ZipBytes(L + "art/skies/unity_sky/skybox_1.png")); Assert.AreEqual(256, t.width);

                var info = ReadZip(L + "info.json");
                StringAssert.Contains("First place", info); StringAssert.Contains("preview_spawn_b.png", info); StringAssert.Contains("preview_spawn_d.png", info);
                t.LoadImage(ZipBytes(L + "preview_spawn_d.png")); Assert.Greater(t.GetPixel(600, 300).r, 0.9f); Assert.Less(t.GetPixel(600, 300).g, 0.1f);

                var sig = ReadZip(L + "signals.json");
                StringAssert.Contains("yield_yield_east", sig); StringAssert.Contains("basicStop", sig);
                // right-hand traffic: the sign east of the road is for traffic driving north, the one west of it for traffic driving south
                StringAssert.IsMatch("yield_yield_east[^}]*\"dir\":\\[-?0,1,0\\]", sig); StringAssert.IsMatch("yield_yield_west[^}]*\"dir\":\\[-?0,-1,-?0\\]", sig);
                var map = ReadZip(L + "map.json"); StringAssert.Contains("_part2", map); StringAssert.Contains("\"speedLimit\":8.33", map);
                StringAssert.Contains("bump.normal.png", ReadZip(L + "main.materials.json"));
                t.LoadImage(ZipBytes(L + "art/textures/bump.normal.png")); Assert.AreEqual(0.7f, t.GetPixel(5, 5).r, 0.03f); Assert.AreEqual(0.4f, t.GetPixel(5, 5).g, 0.03f);

                s.skyMode = BeamNGSkyMode.BeamNG; s.exportNormalMaps = false;
                Assert.IsFalse(BeamNGExportPipeline.Export(s).HasErrors);
                env = ReadZip(L + "main/MissionGroup/Environment/items.level.json"); StringAssert.DoesNotContain("SkyBox", env); StringAssert.Contains("BNG_Sky_02_cubemap", env); StringAssert.Contains("\"version\":2", env);
                StringAssert.DoesNotContain("normalMap", ReadZip(L + "main.materials.json"));
            }
            finally { RenderSettings.skybox = oldSky; foreach (var o in made) if (o != null) Object.DestroyImmediate(o); Directory.Delete(dir, true); }
        }
    }
}
#endif
