using System;
using UnityEditor;
using UnityEngine;

namespace UnityToBeamNG
{
    public enum BeamNGSkyMode { BeamNG, UnitySkybox }
    public enum BeamNGPlateStyle { GameDefault, GermanEU, PlainWhite }

    [Serializable]
    public class BeamNGExportSettings
    {
        const string PrefsKey = "UnityToBeamNG.Settings.v1";

        // --- Map ---
        public string mapName = "My Map";
        public string levelName = "my_map";          // internal name: only a-z, 0-9, _
        public string author = "";
        public string description = "";
        public string version = "1.0";
        public string previewImagePath = "";         // optional own preview image for the level list (otherwise a screenshot of the spawn is rendered)
        public string modIconPath = "";              // icon in the game's mod list (empty = the preview image)
        public string licensePlateText = "";         // default license plate of the map; # = random digit, @ = random letter; empty = the game's own
        public BeamNGPlateStyle licensePlateStyle = BeamNGPlateStyle.GameDefault;
        public string exportDirectory = "";

        // --- BeamNG ---
        public string beamNGInstallPath = "";        // optional, informational only
        public string beamNGModsFolder = "";         // optional target for "copy ZIP"
        public bool copyZipToModsFolder = false;
        public string beamNGTargetVersion = "BeamNG.drive 0.41";

        // --- Terrain ---
        public int terrainResolution = 1024;         // power of two, 64..8192
        public int maxTextureSize = 2048;

        // --- Modules ---
        public bool exportNormalMaps = true;
        public bool exportTerrain = true;
        public bool exportMeshes = true;
        public bool smartCollision = true;           // performance: heavy objects get a simplified collision mesh, tiny ones none
        public int smartHeavyTris = 1500;            // above this triangle count an object uses the simplified collision
        public bool autoLod = true;                  // performance: heavy objects get an extra simplified detail level for distance
        public int autoLodMinTris = 2500;
        public bool collideAllByDefault = true;      // meshes without a collider still collide
        public bool minimapRoads = true;             // draw roads into the minimap image (BeamNG draws the road network itself)
        public bool minimapInfoJson = true;          // also register the image in info.json "minimap" (otherwise only TerrainBlock.minimapImage)
        public bool minimapOffsetBottomLeft = false; // info.json offset = bottom-left corner instead of top-left
        public bool minimapFlipV = false;            // mirror the image vertically (if BeamNG shows it upside down)
        public bool minimapFlipH = false;
        public bool exportMinimap = true;            // top-down minimap image + info.json "minimap" entry
        public int minimapPixels = 0;                // 0 = auto (terrain resolution, max 2048); else 512..4096 (pixels, square)

        // --- Vegetation (v0.4.0) ---
        public bool autoDetectWater = true;           // flat meshes with a water material / HDRP WaterSurface -> BeamNG water
        public bool exportVegetation = true;         // Unity terrain trees (Paint Trees) + details (Paint Details) -> BeamNG forest items
        public bool treeCollision = true;            // trees get a trunk collision shape (Colmesh-1) + collidable = true
        public float minCollidableTreeHeight = 2.5f; // trees lower than this (bushes) get no collision
        public bool exportDetails = true;            // grass / detail meshes from Paint Details
        public float detailDensity = 0.5f;           // 0.05..1: share of Unity's detail instances that is exported
        public int maxDetailInstances = 200000;      // hard budget; density is reduced automatically if exceeded
        public bool forestLods = true;               // forest shapes: LOD naming (_a<px>), automatic billboard, null detail (far culling)
        public bool vegetationWind = true;           // vertex colours (wind weights) + windScale > 0 + ForestWindEmitter
        public float windStrength = 0.6f;            // windScale of trees / grass
        public bool detailMeshCollision = false;     // collision (bounding box) for detail MESHES (rocks etc.); grass never collides

        // --- Roads ---
        public bool autoRoadModels = true;           // no road marked: recognise 3D road models by their names

        // --- Spawn ---
        public bool terrainPbr = true;               // PBR v1.5 terrain materials + TerrainMaterialTextureSet (real terrain textures). Off = classic v1 (BeamNG may show only an average colour)
        public bool driveOnLeft = false;             // left-hand traffic (info.json roadRules.rightHandDrive)
        public bool snapSpawnToGround = true;
        public float spawnClearance = 0.5f;          // meters above the ground that was found
        public string spawnObjectGid = "";           // persisted reference to the spawn GameObject
        [NonSerialized] public Transform spawnObject;

        // --- Environment ---
        public BeamNGSkyMode skyMode = BeamNGSkyMode.BeamNG;
        public string skyAssetGid = "";              // persisted reference to the chosen skybox (material, cubemap or 360 degree picture); empty = the scene's skybox
        [NonSerialized] public UnityEngine.Object skyAsset;
        public int skyFaceSize = 1024;               // pixels per side of the cube
        public float skyBrightness = 1f;
        public bool skyAtNight = false;              // false = BeamNG's stars at night
        public float timeOfDay = 0.13f;
        public float visibleDistance = 3000f;

        public string lastExportTime = "";
        public string lastExportStatus = "no export yet";

        [NonSerialized] public bool persist = true;

        public static BeamNGExportSettings Load()
        {
            BeamNGExportSettings s = null;
            var json = EditorPrefs.GetString(PrefsKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try { s = JsonUtility.FromJson<BeamNGExportSettings>(json); } catch { s = null; }
            }
            if (s == null) s = new BeamNGExportSettings();
            s.ResolveSpawnObject();
            GlobalObjectId sky;
            if (!string.IsNullOrEmpty(s.skyAssetGid) && GlobalObjectId.TryParse(s.skyAssetGid, out sky)) s.skyAsset = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(sky);
            return s;
        }

        public void Save()
        {
            if (!persist) return;
            spawnObjectGid = spawnObject != null ? GlobalObjectId.GetGlobalObjectIdSlow(spawnObject.gameObject).ToString() : "";
            skyAssetGid = skyAsset != null ? GlobalObjectId.GetGlobalObjectIdSlow(skyAsset).ToString() : "";
            EditorPrefs.SetString(PrefsKey, JsonUtility.ToJson(this));
        }

        public void ResolveSpawnObject()
        {
            spawnObject = null;
            if (string.IsNullOrEmpty(spawnObjectGid)) return;
            GlobalObjectId id;
            if (!GlobalObjectId.TryParse(spawnObjectGid, out id)) return;
            var go = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as GameObject;
            if (go != null) spawnObject = go.transform;
        }
    }
}
