<p align="center"><img src="https://raw.githubusercontent.com/realTimexo/UnityToBeamNG/fe2ce44100743d5fb1e7462e7bd55e673d0f5d14/logo.png" alt="Unity to BeamNG logo" width="160"></p>

# Unity to BeamNG

Build your map in Unity, click **EXPORT TO BEAMNG**, get an installable BeamNG.drive mod ZIP.

<p align="center">
  <a href="https://github.com/realTimexo/UnityToBeamNG/releases/latest">
    <img src="https://img.shields.io/github/v/tag/realTimexo/UnityToBeamNG?include_prereleases&style=for-the-badge&color=f54635&label=VERSION" alt="Version">
  </a>
  <a href="https://github.com/realTimexo/UnityToBeamNG/releases">
    <img src="https://img.shields.io/github/downloads/realTimexo/UnityToBeamNG/total?style=for-the-badge&color=2ea44f&label=DOWNLOADS" alt="Downloads">
  </a>
  <a href="https://github.com/realTimexo/UnityToBeamNG/stargazers">
    <img src="https://img.shields.io/github/stars/realTimexo/UnityToBeamNG?style=for-the-badge&color=ffc83d&label=STARS" alt="Stars">
  </a>
  <a href="https://github.com/realTimexo/UnityToBeamNG/network/members">
    <img src="https://img.shields.io/github/forks/realTimexo/UnityToBeamNG?style=for-the-badge&color=blue&label=FORKS" alt="Forks">
  </a>
</p>

<p align="center">
  <img src="https://img.shields.io/github/issues/realTimexo/UnityToBeamNG?style=flat-square&color=f54635" alt="Issues">
  <img src="https://img.shields.io/github/last-commit/realTimexo/UnityToBeamNG?style=flat-square&color=blue" alt="Last Commit">
  <img src="https://img.shields.io/github/languages/top/realTimexo/UnityToBeamNG?style=flat-square&color=9b59b6" alt="Top Language">
  <img src="https://img.shields.io/badge/Unity-2022.2%2B-black?style=flat-square&logo=unity" alt="Unity">
  <img src="https://img.shields.io/badge/BeamNG.drive-0.41-orange?style=flat-square" alt="BeamNG.drive">
  <img src="https://img.shields.io/badge/Status-Alpha-orange?style=flat-square" alt="Alpha">
</p>

<p align="center">
  <a href="https://timexo.wuaze.com/projects/download">
    <img src="https://img.shields.io/badge/DOWNLOAD-LATEST%20PRE--RELEASE-f54635?style=for-the-badge&logo=github" alt="Download latest pre-release">
</a>
  <a href="https://github.com/realTimexo/UnityToBeamNG/releases">
    <img src="https://img.shields.io/badge/ALL%20RELEASES-View-blue?style=for-the-badge&logo=github" alt="All Releases">
  </a>
</p>

> **Status: alpha (v0.6.0).** Meshes, materials, normal maps, skybox, spawn points, collision, terrain, vegetation, the minimap, the **road network with AI traffic**, the mod icon and description and the default license plate have been checked in BeamNG.drive. Traffic light lamps, water and wind sway are **not fully verified in game**. See [Known limitations](#known-limitations).

> **This project is vibe coded.** It was written together with an AI assistant and tested by hand. Expect rough edges, and please [report bugs](https://github.com/realTimexo/UnityToBeamNG/issues/new/choose) with the files listed below - that is how it gets better.

## Preview

Left: the scene in Unity. Right: the exported map in BeamNG.drive.

![Unity scene (left) and the exported BeamNG map (right)](https://raw.githubusercontent.com/realTimexo/UnityToBeamNG/fe2ce44100743d5fb1e7462e7bd55e673d0f5d14/preview.jpg)

## How to use

![How to use Unity to BeamNG](https://raw.githubusercontent.com/realTimexo/UnityToBeamNG/fe2ce44100743d5fb1e7462e7bd55e673d0f5d14/HowToUse.gif)

## Features

- One-click export of the open Unity scene to a BeamNG level ZIP (`levels/<name>/...`)
- **Terrain** -> BeamNG `.ter` (version 9), multiple Unity terrains are merged, hole masks are kept, terrain layers become terrain materials
- **Vegetation (new in 0.4.0)** -> trees from *Paint Trees* and grass/meshes from *Paint Details* become BeamNG forest items, trees with trunk collision
- **Minimap (new in 0.4.0)** -> `minimap/terrain.png` + `info.json` entry
- **Static meshes** -> COLLADA `.dae` (reused meshes are written once), placed as `TSStatic` objects with collision
- **Materials and textures** -> `main.materials.json` + PNG textures (base color, metallic, roughness, tiling/offset baked into the UVs)
- **Spawn point** from any empty GameObject (position and facing direction), optional ground snapping
- `info.json`, preview image, sky/time of day, level objects
- Validation report with `PASS` / `WARNING` / `ERROR` / `MANUAL` and an `export_report.txt` next to the ZIP
- Cancelable export, writes to a temp folder first and only keeps the result if validation passes
- Works with larger scenes (streamed writing, terrain up to 8192x8192)

## Requirements

- Unity 2022.2 or newer (uses `FindObjectsByType`)
- BeamNG.drive (tested with 0.41)
- Meshes need **Read/Write enabled** in their import settings

## Install

1. Download the latest release ZIP from the [Releases page](https://github.com/realTimexo/UnityToBeamNG/releases) (or clone [the repository](https://github.com/realTimexo/UnityToBeamNG)).
2. Copy the folder `Assets/UnityToBeamNG` into the `Assets` folder of your Unity project.
3. Wait for Unity to compile. The menu `Tools > Unity to BeamNG` appears.

## Usage

1. Build your scene (terrain and/or meshes with materials).
2. Open `Tools > Unity to BeamNG`.
3. **Map** tab: set the map name, an internal level name (`a-z`, `0-9`, `_`) and an export folder.
4. **Spawn** tab: click *Create new spawn object* (or pick any empty GameObject). Move it where you want to start and rotate it so the blue arrow points in the driving direction.
5. Click **Validate**, read the **Report** tab, then click **EXPORT TO BEAMNG**.
6. Put the resulting `<levelname>.zip` into your BeamNG mods folder (on Windows usually `%LocalAppData%\BeamNG\BeamNG.drive\current\mods`) and start the game. The map appears in the level list.

Optional per-object settings:

| Component | Menu | What it does |
|---|---|---|
| `BeamNGSpawnPoint` | `BeamNG/Spawn Point` | Marks a GameObject as a spawn (name, display name, default flag) |
| `BeamNGCollisionSettings` | `BeamNG/Collision Settings` | Collision mode per object (Auto / None / VisibleMesh / Bounds) or exclude it from the export |

These are Unity-side settings. They are **not** native BeamNG components.

## What ends up in the ZIP

```
levels/<levelname>/
  info.json
  preview.png
  main.materials.json
  theTerrain.ter, theTerrain.terrain.json      (if a terrain is exported)
  main/items.level.json                         (MissionGroup)
  main/MissionGroup/{Environment,Terrain,Buildings,Gameplay}/items.level.json
  art/shapes/*.dae, art/shapes/main.materials.json
  art/textures/*.color.png
  art/terrains/main.materials.json
  art/forest/managedItemData.json, forest/*.forest4.json   (if the terrain has trees/details)
  main/MissionGroup/Vegetation/items.level.json            (Forest object)
  minimap/terrain.png
```

A fallback heightmap for the BeamNG World Editor terrain importer and an export manifest are written next to the ZIP in `extras/` (not part of the mod).

## Known limitations

Not implemented yet:

- Per-vertex colors, particle systems
- Several materials on top of each other on the same part of a mesh (only the first one is exported)

Limits of BeamNG itself:

- There is no yield sign type (cars stop and give way) and there are no pedestrians (cars only slow down at crossings)

Not verified in game yet (best guesses based on the BeamNG documentation):

- The binary details of the `.ter` file that the docs do not specify (material name encoding, row order)
- Terrain material JSON keys
- Rotation matrix layout of rotated objects (fixed in 0.2.1, needs confirmation)

If something is off, the export report says so. **A successful export means the files were created and structurally validated - it does not mean the map was tested in game.**

## Vegetation and minimap

Open **Tools > Unity to BeamNG > Vegetation**.

- Paint trees with *Paint Trees* and grass / rocks with *Paint Details* on your Unity Terrain, then export as usual. Tree prefabs need **Read/Write** enabled on their meshes (the tab has a button that does this for you).
- **Trees collide** (trunk shape, `Colmesh-1` node in the DAE). Trees lower than 1.5 m (bushes) do not. Detail meshes can collide via a checkbox; grass never does.
- **Details:** set the density and the instance budget. Millions of grass blades would make BeamNG slow, so the tool lowers the density automatically when the budget is exceeded (see the report).
- Forest items have only one uniform scale, so tree width/height scale is averaged. No wind and no far LODs yet.
- **Minimap:** created automatically (terrain colours, roads, buildings, trees) and added to `info.json`.

## New in 0.6.0
- **Skybox** (Sky tab): your Unity skybox as the sky in BeamNG. Press *Choose from the skyboxes in this project*, or use the skybox of the scene.
- **Normal maps**, own **picture for every spawn point**, **yield signs** and **pedestrian crossings**.
- **Start time** is exact now (it was 0.25 too early), and **speed signs** really slow the AI traffic down.
- **Curbs, fences, guard rails and hedges** always keep their exact shape. See the [changelog](CHANGELOG.md).

## New in 0.5.0
- **3D road models:** select your road models (or the object that contains them) and press *Roads > Mark selected as BeamNG road*. The centre lines, width and junctions are found in the model. Curbs, sidewalks and rails are left out by their names. Models need *Read/Write* enabled in the import settings.
- **Road network preview** in the Scene view (Roads tab).
- **Mod icon and description** in BeamNG's mod list (Map tab).
- **Default license plate** (Map tab): `#` = random digit, `@` = random letter.
- **Cancel** works in every step. See the [changelog](CHANGELOG.md) for all fixes.

## New in 0.4.3
- **Speed limit signs** (Traffic tab): simple model with the number on it (pole + sign, replaceable by your own 3D model), limit in **km/h or mph** per sign. The limit is applied to the road in front of the sign (length adjustable) via `map.json` (speed limit in m/s on the road network, per the BeamNG docs). Untested in game.
- **Performance automatically** (Modules tab): *Smart collision* - heavy objects (over 1,500 triangles by default) get a simplified collision mesh instead of exact `Visible Mesh`, tiny objects get none; *automatic distance LOD* for heavy meshes; meshes with more than ~65,000 vertices are split into parts. In Unity nothing changes. The old "Visible Mesh collision on everything is heavy" warning only appears if you turn Smart collision off.
- **Road Architect roads**: spline nodes / splines are no longer mistaken for roads (that produced hundreds of duplicate roads); roads are always searched at export; width is read from `RoadWidth()` (FritzsHero fork). Traffic lights and signs are snapped to the nearest road so BeamNG can attach them to the road network.
- **Textures**: the material colour tint (e.g. darker road textures set in Road Architect) is multiplied into the exported texture, as Unity shows it.
- **Minimap options** (Vegetation tab): BeamNG draws the road network itself, so roads are no longer painted into the image by default; offset corner and flip switches if the map is shifted.
- **Water**: texture paths for the water object are written (fixes "Texture missing" in the log).

## New in 0.4.2
- **Own preview image** (Map tab), cropped to 16:9. Empty = screenshot at the spawn point.
- **Default description** "Made with UnityToBeamNG!" when the description field is empty.
- **Stop signs** (Traffic tab): simple model or logic only (use your own 3D model). Exported as `signStop`/`basicStop` so the AI stops. They only work on roads that are part of the road network (mark roads in the Roads tab).
- **Water** (Water tab): footprint = X/Z scale, surface = Y, type lake/ocean/river/pool/stream, depth. Exported as `WaterBlock`, drawn on the minimap.
- **Roads detected automatically** (Road Architect) when none are marked; the minimap draws roads only if they exist.
- **Road Architect intersections** (traffic lights / all-way stop) are converted automatically at export (or via button in the Traffic tab): timing is taken from Road Architect, the AI obeys them. Road Architect's lamp texture (atlas) is replaced by own lamp discs placed at its `redlight`/`yellowlight`/`greenlight` objects, which switch colour in BeamNG; housings and poles are exported as they are.
- **Existing water in your scene** (large flat meshes with a water material, HDRP WaterSurface) is exported as BeamNG water automatically (can be turned off in the Water tab).
- Removed warnings for features already confirmed in game.

## New in 0.4.1

- **Terrain textures:** the real Unity terrain textures are exported as PBR (v1.5) terrain materials with a `TerrainMaterialTextureSet` (Modules tab, on by default). The export is aborted if the set is missing or a texture does not match its slot size. If BeamNG crashes on load, switch it off.
- **Minimap:** now also set as `minimapImage` on the TerrainBlock (BeamNG docs/forum), resolution "Auto".
- **Trees:** LODs (`_a100`), automatic billboard (`bb_autobillboard25`) and far culling; wind via vertex colours + `ForestWindEmitter`. Grass is culled at a distance. Tree collision only for trees taller than 2.5 m; the report lists every tree type.
- **Fixes:** too-long texture file names (Windows path limit), materials named like BeamNG classes (`Camera`, `spotlight`, `Material`).

## Reporting bugs

Use the [bug report template](https://github.com/realTimexo/UnityToBeamNG/issues/new/choose) (or the **Report an issue / bug on GitHub** button in the tool window). Please attach:

1. `export_report.txt` (in your export folder, also shown in the **Report** tab)
2. `beamng.log` from right after loading the map
3. Unity console errors (if any)
4. Screenshots of the scene in Unity and in BeamNG, plus Unity / BeamNG / tool versions

## Support the project

If this tool saves you time, you can support its development:

- Buy me a coffee: https://timexo.gumroad.com/coffee
- PayPal: https://www.paypal.com/donate/?hosted_button_id=38GT8LH75W4GU

## License

Copyright (c) 2026 Timexo. All rights reserved. See [LICENSE](LICENSE).

In short: free to use for exporting your own maps (including commercial ones). You may not redistribute or sell the code. If you show the tool or maps made with it on social media or elsewhere, link to the project: **[link to site]**.

Maps you export belong to you. This project is not affiliated with BeamNG GmbH or Unity Technologies.

## Credits

Built against the public [BeamNG documentation](https://documentation.beamng.com/) (level file formats, terrain `.ter`, level objects, materials).


## Download

Grab the newest ZIP from the **[Releases page](https://github.com/realTimexo/UnityToBeamNG/releases)** and unpack it into your Unity project (it contains `Assets/UnityToBeamNG`). Found a problem? Use the **Report an issue** button in the tool window or [open an issue](https://github.com/realTimexo/UnityToBeamNG/issues).

## Roads, AI and traffic lights

Open **Tools > Unity to BeamNG**, tabs **Roads** and **Traffic**.

- **Road network:** your visible roads stay normal meshes. The tool exports invisible `DecalRoad` objects (`road_invisible`) along the centre lines, or `map.json` entries for bridges and maps without terrain. BeamNG uses them for AI, traffic and navigation.
  - *Road Architect / any road object:* select it, press "Mark selected as BeamNG road" (the centre line is read from the Road Architect spline via reflection; if that fails, use child points).
  - *3D road models:* select them and press the same button. The road network is found in the model.
  - *Own centre line:* "Create road from points".
  - *Modular 3D pieces:* "Add road piece" creates connectors at both ends; add more connectors for T-junctions and crossings. Touching connectors are joined automatically.
- **Traffic lights:** "Create traffic intersection" places 4 lights (2 phases) with pole, head and three emissive lamps. Timings (green/yellow/all-red) are on the intersection object. Logic is exported to `signals.json` (controller type `lightsBasic`); the red/yellow/green lamp objects are switched in game by a small Lua extension shipped in the ZIP (`scripts/` and `lua/`). For your own models assign the lamp objects on the Traffic Light component.
- **Road markings / emission:** transparent materials (road markings) are exported with alpha blending, emissive materials with an emissive map.
- **Lamps:** the generated intersection has a pole with red/yellow/green lamp objects (emissive). A small Lua extension shipped in the mod (`lua/ge/extensions/unityToBeamNG/lights.lua`, started by `scripts/unity_to_beamng/modScript.lua`) shows only the lamp of the current signal state. Use your own models by assigning the lamp objects on each `BeamNGTrafficLight`.
- **Road Architect:** the centre line is read from the road's `SplineN` node objects (and the spline itself, if available). Mark the `Road1` object (or press "Find Road Architect roads in scene").
- **Road markings:** textures with alpha on marking-like materials are exported with alpha blending.


## Guide: roads, intersections, traffic lights, AI traffic

1. **Road network (needed for AI).** Your visible road stays a normal mesh. For every road press *Roads > Find Road Architect roads in scene* (or select the road and *Mark selected as BeamNG road*). Every road becomes an invisible DecalRoad (the AI navigation graph).
2. **Intersections.** Road ends that are close together, ends that touch the side of another road (T-junction) and roads that cross at the same height are connected automatically. Bridges stay separate. Check the result with *Show road network preview*.
3. **Traffic lights.** *Traffic > Create traffic intersection*: move the whole object to the crossing, then move each light next to the stop line of its arm. The blue arrow of a light must point in the driving direction of the cars it controls. Lights with the same *phase* number are green together (0 and 1 alternate). Times are on the intersection object.
4. **Own models for lights.** Disable the simple poles and assign the red/yellow/green lamp objects on each *BeamNG/Traffic Light* (emissive materials).
5. **AI traffic does not move?** Spawn only a few cars (3-5) and not all at one spot; make sure the roads form one connected network (use the preview in the Roads tab).
6. **Transparent signs.** Use a PNG with a transparent background and set the Unity material to Transparent/Cutout. The tool exports the alpha as a separate opacity map.
