# Metal rendering for Beat Saber 1.40.8

Vivify runs inside Unity on the Mac. The [BeatLeader replayer](https://github.com/BeatLeader/BeatLeader-Replayer/blob/6a5043cd5d07372aa7019f24b45586e9e1217afc/crates/bsr-vivify/src/convert/programs.rs) is a useful independent reference for how to handle a missing GPU stage. This implementation keeps the game’s camera, depth pass, HDR targets, bloom, post-effects and VR tracking. It does not import the web renderer, any replacement map assets or compiled Windows shader code into the repository.

## What changed

- Unity’s [shader targets](https://docs.unity3d.com/2022.3/Documentation/Manual/SL-ShaderCompileTargets.html) preclude the Direct3D geometry stage on Metal. Six exact source Shader digests are recognized by `implementation/python/bsmac_converter/geometry.py`. The converter adds a Metal subshader and keeps the original Direct3D subshaders. It reads a bounded set of geometry instructions, carries over the evaluated wind, UV, transformation and output logic, and retains the original fragment programs through the regular translation path. The relevant requirement bits are removed only from the replacement programs.
- The bridge reads the registered derivative’s version 3 receipt, checks both digests, its translation and linkage status and the profile list, then recognizes tagged prefab material slots. `GeometryPreparation.cs` creates render-only meshes in memory. Other users of the source mesh, including colliders, stay on the original. Never set CPU readability on a streamed Unity mesh or read back source mesh arrays at runtime. Unity can report a readable object after discarding its CPU data. The observed native crash occurred in the getter itself, before managed validation could run.
- For the six supported profiles, `mesh_inputs.py` decodes the original mesh and stream on disk. Nine map mesh fingerprints and four installed Unity primitive fingerprints are recognized. Conversion reopens the derivative, compares the streams and original meshes byte for byte, reconstructs the packet, and verifies the SHA-256 against the Metal tag and receipt. Preserve `receipt.json`, `Converted/geometry.bin` (at most 16 MiB) and `Converted/asset.bundle` together. `GeometryInputs.cs` bounds all record sizes, coordinates and indices. `GeometryExpansion.cs` builds fresh output buffers using those records, preserving ordinary slots on shared surfaces. Only marked roots can emit grass. No game data ships with the source.
- `material_layout.py` reads ShaderLab property types and the actual per-stage constant layout during legacy vertex and fragment translation. An unaligned Color or Vector, or one sharing its 16-byte write with another constant, gets a separate aligned float4 at the end of the Metal globals buffer. The original slot stays as same-type padding. Reads still see the original two or three components. Both the embedded parameter bytes and the pass table use the new address and size. This rule uses no song names, property names or program hashes. It leaves safe fields, camera data, arrays, nested structures, custom geometry paths and the separate modern adapter alone. Unknown or inconsistent candidate declarations stop conversion before publication.
- `map_repairs.py` recognizes 22 input program hashes. It protects two-sided note highlights and cut planes, the zero-step blur, low-opacity panel, mountain lighting and ending strip radius. Only the exact Yoi Okashi catalog accepts one additional lookup name for the debris prefab. It points at the existing object and preload range. Both serialized catalog digests are pinned. Every other non-shader object and all map metadata must match the originals.
- In `you`, the black shell is about 4,576 world units from the center. A shorter far plane clips it and leaves the additive light passes over the camera clear color. The two matching SimpleColor vertex programs keep the distant shell at the far depth on Metal. Small props keep their normal depth. The DropSkybox has its own depth just in front of the shell. Its mirror count and both DropEffects passes accept integer and float uploads bounded to 64. Zero blur steps preserve the central sample. These depth guards alone did not resolve the reported white background. A full black RGBA write could set glow to one, causing the main effect to add white across the screen. The same layout could replace the mountain light's reach of 241.9 with zero. Its time-dependent radius then crossed zero, even with chart playback stopped. The new layout preserves the glow, radius and ambient intensity of 0.031. The mountain pass uses the original light and fog math without an extra gamma adjustment.
- Lifelike's point domain uses the near-field hull limit from `_BaseStages` plus `_MaxStages`. A factor of five yields 15 outer, nine middle and three inner sites on each triangle. Do not substitute `_TessellationUniform` from the triangle domain. The local terrain fixture has 2,048 faces and produces 55,296 seven-vertex strips before distance and wind processing.
- Roystan patches share prepared meshes, with each patch drawn using its own object matrix. The translated instanced variant has only two complete transforms. Clamping subsequent column reads onto the last column can project an entire patch incorrectly. The bridge disables this form of instancing for the recognized material. The vertex program also rejects out-of-range instances. For these three-corner blades UV0 stores the marker and corner, and UV1 carries the four static size parameters from the source material. Their layout differs with fog enabled. Shared mesh keys include these sizes. Wind, colors, fog and culling remain live.
- The static grass grid is capped at 175,000 roots per mesh. It approximates camera-adaptive tessellation and can differ from Windows in density or silhouettes. The point visualizer expands up to 420,000 input points, and the light/dissolve paths handle up to 30,000 source triangles each. Runtime totals are bounded to 48 mesh variants and 3.5 million vertices per map. A mismatched mesh is reported with `[BsmacGeometry]`. This is a reviewable set of supported shapes, not a general hull/domain shader emulator.
- Each strict automatic map conversion reopens the serialized derivative. The converter matches vertex and fragment programs on shared keywords and links each distinct pair on the installed Metal driver at 4× sampling. Unreferenced programs are compiled separately. The worker refuses incomplete new conversions and keeps existing registrations on failure. The runtime verifies both hashes against the checked index and loads the derivative with its own nonzero CRC. Original map files and metadata stay untouched.
- The 2018 structured-buffer path now accepts version 201802150. The rounded-rectangle repair corrects scalar-array stride and tail reuse only for the inspected 320-byte constant layout. Shared shader libraries still require full conversion before installation. Never change AssetBundleLoadingTools manifest Platforms to indicate Metal. It is a VR-mode filter.
- `scripts/stage-startup-shaders.py` handles the separately loaded SiraLocalizer 2.0.3 fonts and AssetBundleLoadingTools diagnostic shader when present. Source CRC and SHA, derivative integrity and 1×/4× linkage are checked. The library manifest and original diagnostic behavior are retained. The diagnostic shader may itself intentionally flag a bad material. Converting it does not repair other missing materials.

| Map | Profiles to check in game |
| --- | --- |
| 43a4b · Yoi Okashi to Warui Okashi | Roystan/Grass, field and fruit-tree submesh 1, two-sided note color and cut debris |
| 43a25 · Lifelike | Bytesized/Grass, wind and seven-vertex strips |
| 43999 · 42-flux | Vilar/GeometryDissolve and Outline on arrows, blocks and debris, plus six-pass bloom |
| 43a5d · Through The Screen | AreaLit/LightMesh and AshleyScarlet/ParticleScreen/Visualizer |
| 43a1f · you · Hard Standard | Check the flower and light trails at 1:25, backlit lines at 1:35, colored rings after beat 112.5 and dark mountains at 2:02. Check end strip stability, DropWisp depth occlusion and DropEffects blur. Compare around beat 112.5 against the [same preview](https://replayer.beatleader.com/?id=43a1f&difficulty=Hard&mode=Standard). |

## Checking unequal shader variant tables

`metal_validation.py` links the programs referenced by each serialized pass. It compares only keywords common to the vertex and fragment stages, keeping global, local and unified keyword indices separate. Every vertex variant needs an exact fragment match. A match always takes precedence over alternatives.

A fragment can combine two options that the same pass exposes separately on the vertex side. For example, a pass might have vertex keys `base`, `base+A`, `base+B` and an additional fragment key `base+A+B`. For that extra key the validator requires all of the following.

1. The pass retains its Direct3D entries. The ordered keyword sets, hardware tiers and group membership of both stages agree with Metal. Legacy tables must also keep the original blob indices. Modern tables intern their blobs separately and the modern adapter checks the resulting program and parameter bytes.
2. There are exactly two maximal vertex subsets of the extra key. Their union explains every shared keyword, and their intersection exists as an exact base. Other shared switches stay in both subsets.
3. Every additional fragment program links with **both** sets of vertex programs on the GPU. An absent, corrupt or incompatible program fails validation. Identical pairs of source texts only need one GPU link.

This only changes the validation manifest. The serialized variants and Unity's runtime selection remain unchanged. No map identity, shader name, keyword spelling or asset hash selects this behavior. See the [regression and local conversion results](reports/VIVIFY_VARIANT_PAIRING.md).

## Existing MoltenVR install

Start with an already patched Vivify 1.0.5 and working automatic worker. For a fresh install use the [replication guide](REPLICATE_INSTALLATION.md). Close Beat Saber first. Use the existing .NET 11, Swift compiler and Python 3.12 environment. Work from the repository root.

```sh
bs="$HOME/Library/Application Support/bsmac"
game="$bs/instances/1.40.8/Beat Saber.app/Contents/Resources"
py="$bs/mod-converter/automatic/venv/bin/python"
tools=$(mktemp -d)
swiftc -O implementation/tools/compile-metal.swift -o "$tools/compile-metal"
dotnet build implementation/tools/AssemblyTool -c Release -o "$tools"
dotnet build implementation/tools/VivifyMetalBridge -c Release -o "$tools" "-p:UnityManaged=$game/Beat Saber_Data/Managed"
dotnet build implementation/tools/BsmacMenuRecovery -c Release -o "$tools" "-p:GameResources=$game"
"$py" -I scripts/upgrade-metal.py "$tools" --menu-recovery
"$py" -I scripts/upgrade-metal.py "$tools" --menu-recovery --apply
```

The first invocation only prepares derivatives and checks the upgrade. The second runs the same checks, applies the worker, bridge and staged index together, and verifies the app signature. Add `--startup` to both invocations for upstream, unpatched startup shaders. Add `--cosmetics /path/to/MultiplayerCosmetics.dll` for the newly built managed plugin. Never use Windows game files for this upgrade. A failed stage leaves the live index alone. The receipt is saved under the instance’s Compatibility-Rollback directory. For a rollback with the game closed, use `"$py" -I -m bsmac_converter.cli rollback "/path/to/receipt.json"`, then ad-hoc sign and verify the app according to the replication guide. A modified installed target blocks rollback. Preserve later changes and reconcile them first.

For a subsequent deliberate rebuild of an existing registration, use `prepare-map "/path/to/bundleWindows2021.vivify" --refresh` or `rescan-maps --refresh` through the CLI. This saves the previous index before each changed registration and rejects a concurrent change to that row. The automatic in-game request also upgrades an older fused receipt that predates the mesh packet. An invalid existing packet stops reuse. Use an explicit verified upgrade for earlier flat copies or other outdated shaders.

For a bridge and shader update restricted to specific chart folders, repeat `--refresh-only` with the full map key. Each key must uniquely identify the first word of a chart folder, ignoring case. Omit the option for the original full refresh. Retained rows are checked against the installed files under the same lock. Lifelike needs only the new bridge for the density change.

```sh
"$py" -I scripts/upgrade-metal.py "$tools" --refresh-only 43a1f --refresh-only 43a4b
"$py" -I scripts/upgrade-metal.py "$tools" --refresh-only 43a1f --refresh-only 43a4b --apply
```

### Recovery after an interrupted load

Use the paired bridge and worker upgrade above with the game closed. It stages the derivatives before touching the live registration. Use the same procedure after updating a previous build. Avoid reusing an older bridge with a new receipt. Do not clear the game profile, change a map CRC or disable ordinary mods. The optional `--menu-recovery` step is specific to the inspected 1.40.8 HMUI and the Mac. Omit the menu build and flag for a rendering-only update.

The BSIPA helper intercepts only a curved menu that starts without a canvas. It adds the missing texture channel to the host without changing layout or enabling a hidden object. It retries delayed attachment for at most 120 frames. For the inspected ChatPlex 6.4.5 installation, the local worker extracts and decodes the exact loading icon with Pillow. The helper supplies the 72 timed frames to that SDK instead of calling its unavailable Windows WebP library. This is a private local cache in `automatic/menu-logo.frames`. Other images and plug-in versions do not take this path. Check for `BsmacMenuRecovery` in the latest BSIPA log and confirm the visible layout, including the first load and return from a level. Both menu exceptions also existed before the crashes, so their removal alone cannot establish visual recovery.

## Desktop effects and verification

Run `"$py" -I -m bsmac_converter.cli pc-effects` to preview and add `--apply` to restore desktop effects once. This uses the 1.40.8 standalone choices for the main effect, bloom, high mirror quality, distortion, smoke, depth and one shockwave particle. It leaves movement, input, resolution, AA and personal models alone. The game’s own depth controller sets the depth keyword, and Camera2 can follow that setting. Maps may change their camera state. The preset can increase GPU load. A separate receipt protects settings, and no preference is forced on later launches.

```sh
"$py" -I scripts/verify-vivify-render.py --assembly-tool "$tools/AssemblyTool.dll"
```

This checks all local registered maps and the installed DepthBlit CRC call site. The basic pixel tests require local maps 43a1f, 43a4b, 43a25 and 43999. With 43a5d present, the suite also checks dissolve, outline, wireframe, light data and particle motion on single-layer and stereo targets. It changes the cut plane, camera projection and simulated audio texture. The color tests include back-facing notes, zero blur taps, low-opacity panel output, adjacent mountain samples and finite positions across the ending radius transition. These draws use the actual converted programs with synthetic inputs on the local Metal device. They do not sample live music or verify the AudioLink plug-in. Use `--links-only` for other collections. No maps are downloaded. The suite cannot verify Unity’s selected variants, tracking, animations over time or exact headset parity. Launch only from MoltenVR. Check both eyes, including a late drop, and compare the same map version, difficulty, time and camera with Windows. Use the [diagnostic markers](features-automatic-vivify.md) to identify remaining unsupported slots.
