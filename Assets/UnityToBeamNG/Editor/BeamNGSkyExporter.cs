using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnityToBeamNG
{
    /// <summary>
    /// Unity skybox -> BeamNG sky. The skybox material (6 sided, cubemap, panoramic, procedural, own shaders) is rendered to six pictures,
    /// which become a CubemapData + sky material + SkyBox object. The sun, the shadows and the time of day stay BeamNG's own.
    /// </summary>
    public static class BeamNGSkyExporter
    {
        public const string Dir = "art/skies/unity_sky", ObjectName = "unity_skybox";
        public const string DataFile = "unity_sky.json";

        public static string MaterialName(string level) { return level + "_unity_sky"; }
        public static string CubemapName(string level) { return level + "_unity_sky_cubemap"; }

        public static bool IsSkyMaterial(Material m)
        {
            if (m == null || m.shader == null) return false;
            var n = m.shader.name.ToLowerInvariant();
            return n.StartsWith("skybox/") || n.Contains("skybox") || n.Contains("/sky") || n.StartsWith("sky");
        }

        /// <summary>All skybox materials of the project (for the menu in the window).</summary>
        public static List<Material> FindInProject()
        {
            var res = new List<Material>();
            foreach (var g in AssetDatabase.FindAssets("t:Material"))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
                if (IsSkyMaterial(m)) res.Add(m);
            }
            res.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return res;
        }

        /// <summary>Temporary copy of the chosen skybox (or of the scene's own skybox if nothing is chosen); null if there is none.</summary>
        public static Material CreateMaterial(UnityEngine.Object chosen)
        {
            Material res = null;
            var mat = chosen as Material;
            if (chosen == null) mat = RenderSettings.skybox;
            if (mat != null) res = new Material(mat);
            else if (chosen is Texture)
            {
                var tx = (Texture)chosen; bool cube = tx.dimension == UnityEngine.Rendering.TextureDimension.Cube;
                var sh = Shader.Find(cube ? "Skybox/Cubemap" : "Skybox/Panoramic");
                if (sh == null) return null;
                res = new Material(sh);
                res.SetTexture(cube ? "_Tex" : "_MainTex", tx);
                if (!cube)
                {
                    res.SetFloat("_Mapping", 1f); res.SetFloat("_ImageType", 0f);
                    res.DisableKeyword("_MAPPING_6_FRAMES_LAYOUT"); res.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
                }
            }
            if (res == null) return null;
            res.hideFlags = HideFlags.HideAndDontSave;
            if (res.HasProperty("_SunDisk"))   // BeamNG draws its own sun
            {
                res.SetFloat("_SunDisk", 0f);
                res.DisableKeyword("_SUNDISK_SIMPLE"); res.DisableKeyword("_SUNDISK_HIGH_QUALITY"); res.EnableKeyword("_SUNDISK_NONE");
            }
            return res;
        }

        // Viewing directions in BeamNG's face order: east, west, north, south, up, down (BeamNG +X -X +Y -Y +Z -Z).
        static readonly Vector3[] Looks = { new Vector3(0, 90, 0), new Vector3(0, -90, 0), Vector3.zero, new Vector3(0, 180, 0), new Vector3(-90, 0, 0), new Vector3(90, 0, 0) };

        /// <summary>Where a pixel of the view (r = from the left, d = from the top) has to be in BeamNG's cube face picture (u from the left, v from the top). Measured in game with an "F" on every face.</summary>
        public static void FacePixel(int face, int n, int r, int d, out int u, out int v)
        {
            int m = n - 1;
            switch (face)
            {
                case 0: u = d; v = r; break;
                case 1: u = m - d; v = m - r; break;
                case 2: case 4: u = r; v = m - d; break;
                default: u = m - r; v = d; break;
            }
        }

        /// <summary>Renders the skybox to six pictures (BeamNG's face order and orientation).</summary>
        public static Texture2D[] Render(Material sky, int size, float brightness)
        {
            var res = new Texture2D[6];
            var go = new GameObject("__bng_sky_cam") { hideFlags = HideFlags.HideAndDontSave };
            RenderTexture rt = null; Texture2D read = null; var active = RenderTexture.active;
            bool lin = QualitySettings.activeColorSpace == ColorSpace.Linear;
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.enabled = false; cam.cullingMask = 0; cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true; cam.allowMSAA = false; cam.useOcclusionCulling = false;
                cam.nearClipPlane = 0.1f; cam.farClipPlane = 1000f; cam.aspect = 1f; cam.fieldOfView = 90f;
                go.AddComponent<Skybox>().material = sky;
                rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                cam.targetTexture = rt; cam.aspect = 1f;
                read = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true);
                for (int f = 0; f < 6; f++)
                {
                    go.transform.rotation = Quaternion.Euler(Looks[f]);
                    cam.Render();
                    RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, size, size), 0, 0); read.Apply();
                    var src = read.GetPixels(); var dst = new Color32[src.Length];
                    for (int d = 0; d < size; d++)
                        for (int r = 0; r < size; r++)
                        {
                            var p = src[(size - 1 - d) * size + r]; int u, v; FacePixel(f, size, r, d, out u, out v);
                            dst[(size - 1 - v) * size + u] = new Color32(Byte(p.r, brightness, lin), Byte(p.g, brightness, lin), Byte(p.b, brightness, lin), 255);
                        }
                    res[f] = new Texture2D(size, size, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
                    res[f].SetPixels32(dst); res[f].Apply();
                }
                return res;
            }
            catch { foreach (var t in res) if (t != null) UnityEngine.Object.DestroyImmediate(t); throw; }
            finally
            {
                RenderTexture.active = active;
                UnityEngine.Object.DestroyImmediate(go);
                if (read != null) UnityEngine.Object.DestroyImmediate(read);
                if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            }
        }

        static byte Byte(float x, float brightness, bool lin)
        {
            if (float.IsNaN(x)) x = 0f;
            x = Mathf.Clamp01(x * brightness);
            return (byte)Mathf.RoundToInt((lin ? Mathf.LinearToGammaSpace(x) : x) * 255f);
        }

        /// <summary>Writes pictures and materials. Returns the name of the cubemap, or null if BeamNG's own sky is used.</summary>
        public static string Export(BeamNGExportContext c)
        {
            var s = c.Settings;
            if (s.skyMode != BeamNGSkyMode.UnitySkybox) return null;
            Material m = null; Texture2D[] faces = null;
            try
            {
                m = CreateMaterial(s.skyAsset);
                if (m == null)
                {
                    c.Report.Add(ReportStatus.WARNING, "Sky", "No skybox was found: BeamNG's own sky is used.", "Choose a skybox in the Sky tab, or set one in Window > Rendering > Lighting > Environment.");
                    return null;
                }
                int size = Mathf.Clamp(Mathf.ClosestPowerOfTwo(s.skyFaceSize), 256, 4096);
                c.Poll("Skybox", 0.87f);
                faces = Render(m, size, Mathf.Max(0.01f, s.skyBrightness));
                string mat = MaterialName(s.levelName), cube = CubemapName(s.levelName);
                var files = new List<string>();
                for (int i = 0; i < 6; i++)
                {
                    c.Poll("Skybox picture " + (i + 1) + "/6", 0.87f);
                    string rel = Dir + "/skybox_" + (i + 1) + ".png";
                    File.WriteAllBytes(c.Abs(rel), faces[i].EncodeToPNG()); c.Require(rel); files.Add(c.VPath(rel));
                }
                var a = new JsonObj().Str("name", mat).Str("mapTo", "unmapped_mat").Str("class", "Material").Raw("Stages", "[{},{},{},{}]").Str("cubemap", cube);
                var b = new JsonObj().Str("name", cube).Str("class", "CubemapData").Raw("cubeFace", BeamNGJson.AS(files));
                File.WriteAllText(c.Abs(Dir + "/main.materials.json"), "{\n" + BeamNGJson.Q(mat) + ":" + a + ",\n" + BeamNGJson.Q(cube) + ":" + b + "\n}\n", new UTF8Encoding(false));
                c.Require(Dir + "/main.materials.json");
                File.WriteAllText(c.Abs(DataFile), new JsonObj().Str("object", ObjectName).Str("cubemap", cube).Bool("night", s.skyAtNight).ToString(), new UTF8Encoding(false));
                c.Require(DataFile);
                File.WriteAllText(c.AbsRoot(BeamNGLuaFiles.SkyModScriptPath), BeamNGLuaFiles.SkyModScript, new UTF8Encoding(false));
                File.WriteAllText(c.AbsRoot(BeamNGLuaFiles.SkyExtensionPath), BeamNGLuaFiles.SkyExtension, new UTF8Encoding(false));
                string nm = s.skyAsset != null ? s.skyAsset.name : RenderSettings.skybox.name;
                c.Report.Add(ReportStatus.PASS, "Sky", $"Skybox '{nm}' exported (6 pictures, {size}x{size}). BeamNG's distance fog is off, because it would cover the skybox.");
                return cube;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e)
            {
                c.Report.Add(ReportStatus.WARNING, "Sky", "The skybox could not be exported (" + e.Message + "): BeamNG's own sky is used.", "");
                return null;
            }
            finally
            {
                if (m != null) UnityEngine.Object.DestroyImmediate(m);
                if (faces != null) foreach (var t in faces) if (t != null) UnityEngine.Object.DestroyImmediate(t);
            }
        }
    }
}
