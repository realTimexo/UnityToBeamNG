using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace UnityToBeamNG
{
    /// <summary>Files next to levels/: mod_info (name, icon and description in the game's mod list) and the default license plate of the map.</summary>
    public static class BeamNGModInfo
    {
        /// <summary>Folder name below mod_info/: letters and digits only, always the same for one map.</summary>
        public static string ModId(string levelName)
        {
            uint a = 2166136261u, b = 5381u;
            foreach (var ch in levelName ?? "") { a = (a ^ ch) * 16777619u; b = b * 33u + ch; }
            return ("UTB" + a.ToString("X8") + b.ToString("X8")).Substring(0, 15);
        }

        public static string Description(BeamNGExportSettings s) { return string.IsNullOrWhiteSpace(s.description) ? "Made with UnityToBeamNG!" : s.description.Trim(); }

        public static void WriteModInfo(BeamNGExportContext c)
        {
            var s = c.Settings; string id = ModId(s.levelName), dir = "mod_info/" + id + "/";
            string src = s.modIconPath; bool own = !string.IsNullOrEmpty(src);
            if (own && !File.Exists(src)) { c.Report.Add(ReportStatus.WARNING, "Mod info", "The selected mod icon does not exist any more: " + Path.GetFileName(src) + ". The preview image is used.", "Pick the icon again in the 'Map' tab."); own = false; }
            if (!own) src = c.Abs("preview.png");
            bool icon = false;
            try { File.WriteAllBytes(c.AbsRoot(dir + "icon.jpg"), Square(File.ReadAllBytes(src), 512)); icon = true; }
            catch (Exception e) { c.Report.Add(ReportStatus.WARNING, "Mod info", "The mod icon could not be used: " + e.Message, "Use a PNG or JPG image."); }
            string text = Description(s);
            var o = new JsonObj().Str("title", s.mapName).Str("tag_line", text).Str("username", s.author).Str("version_string", s.version).Str("text", text);
            if (icon) o.Str("icon", "icon.jpg");
            File.WriteAllText(c.AbsRoot(dir + "info.json"), o.ToString(), new UTF8Encoding(false));
            c.Report.Add(ReportStatus.PASS, "Mod info", "Name, author, version, description and " + (own && icon ? "your own icon" : "icon (preview image)") + " written for the mod list of the game.");
        }

        /// <summary>Crops the middle square and scales it.</summary>
        public static byte[] Square(byte[] image, int size)
        {
            Texture2D t = null, o = null;
            try
            {
                t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!t.LoadImage(image)) throw new Exception("the image could not be read");
                int m = Mathf.Min(t.width, t.height), x0 = (t.width - m) / 2, y0 = (t.height - m) / 2;
                var px = t.GetPixels32(); var res = new Color32[size * size]; float f = (float)m / size;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        // average of all source pixels; transparent parts become dark grey (JPG has no transparency)
                        int ax = x0 + Mathf.FloorToInt(x * f), bx = Mathf.Max(ax + 1, x0 + Mathf.FloorToInt((x + 1) * f)), ay = y0 + Mathf.FloorToInt(y * f), by = Mathf.Max(ay + 1, y0 + Mathf.FloorToInt((y + 1) * f));
                        float r = 0, g = 0, b = 0; int n = 0;
                        for (int v = ay; v < by && v < t.height; v++) for (int u = ax; u < bx && u < t.width; u++)
                            { var c = px[v * t.width + u]; float a = c.a / 255f; r += c.r * a + 40f * (1f - a); g += c.g * a + 42f * (1f - a); b += c.b * a + 46f * (1f - a); n++; }
                        if (n == 0) n = 1;
                        res[y * size + x] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
                    }
                o = new Texture2D(size, size, TextureFormat.RGB24, false); o.SetPixels32(res); o.Apply();
                return o.EncodeToJPG(90);
            }
            finally
            {
                if (t != null) UnityEngine.Object.DestroyImmediate(t);
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
            }
        }

        public const int MaxPlateLength = 10;

        /// <summary>User text to the game's pattern: # = random digit, @ = random letter. Characters that would break the pattern are removed.</summary>
        public static string PlatePattern(string text)
        {
            var sb = new StringBuilder(); int n = 0;
            foreach (var ch in (text ?? "").Trim().ToUpperInvariant())
            {
                if (ch < 0x20 || ch == '"' || ch == '{' || ch == '}' || ch == '\\' || ch == '%') continue;
                if (n++ >= MaxPlateLength) break;
                sb.Append(ch == '#' ? "{d}" : ch == '@' ? "{c}" : ch.ToString());
            }
            return sb.ToString();
        }

        static string Format(string background, string normal, string font, int w, int h, float left, float top, float width, float height, float size)
        {
            var text = new JsonObj().Str("name", "plate").Str("type", "text").Str("text", "{plate}").Str("color", "#000000").Str("font", font).Num("fontSize", size)
                .Num("letterSpacing", 0).Str("fit", "shrink").Raw("style", new JsonObj().Str("position", "absolute").Num("left", left).Num("top", top).Num("width", width).Num("height", height).ToString());
            var root = new JsonObj().Str("name", "root").Raw("style", new JsonObj().Str("alignItems", "center").Str("justifyContent", "center").ToString()).Raw("children", "[" + text + "]");
            var o = new JsonObj().Str("background", background).Num("emboss", 1).Arr("size", w, h).Raw("root", root.ToString());
            if (normal != null) o.Str("normal", normal);
            return o.ToString();
        }

        public static string PlateJson(BeamNGExportSettings s)
        {
            string pattern = PlatePattern(s.licensePlateText); if (pattern.Length == 0) pattern = s.licensePlateStyle == BeamNGPlateStyle.GermanEU ? "{c} {c}{c} {D}{d}{d}" : "{c}{c}{c}-{d}{d}{d}{d}";
            const string de = "vehicles/common/licenseplates/driver_training/license_plate_german_new_", us = "vehicles/common/licenseplates/default/license_plate_generic_new_wide_d.png";
            string wide, small;
            if (s.licensePlateStyle == BeamNGPlateStyle.GermanEU)
            {
                wide = Format(de + "wide_d.png", de + "wide_n.png", "plateFE", 1024, 196, 127, 33, 850, 130, 180);
                small = Format(de + "usformat_d.png", null, "plateFE", 512, 256, 64, 78, 424, 100, 124);
            }
            else
            {
                wide = Format(s.licensePlateStyle == BeamNGPlateStyle.PlainWhite ? "#ffffff" : us, null, "plate", 1024, 196, 68, 8, 888, 180, 180);
                small = Format("#ffffff", null, "plate", 512, 256, 16, 28, 480, 200, 110);
            }
            var vars = new JsonObj().Raw("plate", new JsonObj().Str("type", "string").Str("default", pattern).Num("minLength", 0).Num("maxLength", MaxPlateLength)
                .Raw("charsets", new JsonObj().Str("c", "ABCDEFGHIJKLMNOPQRSTUVWXYZ").Str("d", "0123456789").Str("D", "123456789").ToString()).ToString());
            return new JsonObj().Str("name", s.mapName).Str("type", "licenseplate").Num("version", 3).Raw("format", new JsonObj().Raw("30-15", small).Raw("52-11", wide).ToString()).Raw("vars", vars.ToString()).ToString();
        }

        public static void WriteLicensePlate(BeamNGExportContext c)
        {
            var s = c.Settings;
            if (PlatePattern(s.licensePlateText).Length == 0 && s.licensePlateStyle == BeamNGPlateStyle.GameDefault) return;
            File.WriteAllText(c.AbsRoot("vehicles/common/licenseplates/" + s.levelName + "/licensePlate-default.sktemplate.json"), PlateJson(s), new UTF8Encoding(false));
            c.Report.Add(ReportStatus.PASS, "License plate", "Default license plate written: vehicles without their own plate text get it on this map.");
        }
    }
}
