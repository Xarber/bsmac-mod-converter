# Metal rendering for Beat Saber 1.40.8

Vivify runs inside Unity on the Mac. The [BeatLeader replayer](https://github.com/BeatLeader/BeatLeader-Replayer/blob/6a5043cd5d07372aa7019f24b45586e9e1217afc/crates/bsr-vivify/src/convert/programs.rs) is a useful independent reference for how to handle a missing GPU stage. This implementation keeps the game’s camera, depth pass, HDR targets, bloom, post-effects and VR tracking. It does not import the web renderer, any replacement map assets or compiled Windows shader code into the repository.

## What changed

- Unity’s [shader targets](https://docs.unity3d.com/2022.3/Documentation/Manual/SL-ShaderCompileTargets.html) preclude the Direct3D geometry stage on Metal. Six exact source Shader digests are recognized by `implementation/python/bsmac_converter/geometry.py`. The converter adds a Metal subshader and keeps the original Direct3D subshaders. It reads a bounded set of geometry instructions, carries over the evaluated wind, UV, transformation and output logic, and retains the original fragment programs through the regular translation path. The relevant requirement bits are removed only from the replacement programs.
- The bridge reads the registered derivative’s version 3 receipt, checks both digests, its translation and linkage status and the profile list, then recognizes tagged prefab material slots. `GeometryPreparation.cs` creates render-only meshes in memory. Other users of the source mesh, including colliders, stay on the original. Eight exact derivative mesh digests permit a single change of the CPU readability flag. Every other non-shader object must match the source byte for byte. Keep the receipt and Converted folder together.
- The static grass grid is capped at 175,000 roots per mesh. It approximates camera-adaptive tessellation and can differ from Windows in density or silhouettes. The point visualizer expands up to 420,000 input points, and the light/dissolve paths handle up to 30,000 source triangles each. Runtime totals are bounded to 48 mesh variants and 3.5 million vertices per map. A mismatched mesh is reported with `[BsmacGeometry]`. This is a reviewable set of supported shapes, not a general hull/domain shader emulator.
- Each strict automatic map conversion reopens the serialized derivative. The converter matches vertex and fragment programs on shared keywords and links each distinct pair on the installed Metal driver at 4× sampling. Unreferenced programs are compiled separately. The worker refuses incomplete new conversions and keeps existing registrations on failure. The runtime verifies both hashes against the checked index and loads the derivative with its own nonzero CRC. Original map files and metadata stay untouched.
- The 2018 structured-buffer path now accepts version 201802150. The rounded-rectangle repair corrects scalar-array stride and tail reuse only for the inspected 320-byte constant layout. Shared shader libraries still require full conversion before installation. Never change AssetBundleLoadingTools manifest Platforms to indicate Metal. It is a VR-mode filter.
- `scripts/stage-startup-shaders.py` handles the separately loaded SiraLocalizer 2.0.3 fonts and AssetBundleLoadingTools diagnostic shader when present. Source CRC and SHA, derivative integrity and 1×/4× linkage are checked. The library manifest and original diagnostic behavior are retained. The diagnostic shader may itself intentionally flag a bad material. Converting it does not repair other missing materials.

| Map | Profiles to check in game |
| --- | --- |
| 43a4b · Yoi Okashi to Warui Okashi | Roystan/Grass, including field and fruit-tree submesh 1 |
| 43a25 · Lifelike | Bytesized/Grass, wind and seven-vertex strips |
| 43999 · 42-flux | Vilar/GeometryDissolve and Outline on arrows, blocks and debris, plus six-pass bloom |
| 43a5d · Through The Screen | AreaLit/LightMesh and AshleyScarlet/ParticleScreen/Visualizer |
| 43a1f · you · Hard Standard | DropWisp depth occlusion and DropEffects blur. Compare around beat 112.5 against the [same preview](https://replayer.beatleader.com/?id=43a1f&difficulty=Hard&mode=Standard). |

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
"$py" -I scripts/upgrade-metal.py "$tools"
"$py" -I scripts/upgrade-metal.py "$tools" --apply
```

The first invocation only prepares derivatives and checks the upgrade. The second runs the same checks, applies the worker, bridge and staged index together, and verifies the app signature. Add `--startup` to both invocations for upstream, unpatched startup shaders. Add `--cosmetics /path/to/MultiplayerCosmetics.dll` for the newly built managed plugin. Never use Windows game files for this upgrade. A failed stage leaves the live index alone. The receipt is saved under the instance’s Compatibility-Rollback directory. For a rollback with the game closed, use `"$py" -I -m bsmac_converter.cli rollback "/path/to/receipt.json"`, then ad-hoc sign and verify the app according to the replication guide. A modified installed target blocks rollback. Preserve later changes and reconcile them first.

For a subsequent deliberate rebuild of an existing registration, use `prepare-map "/path/to/bundleWindows2021.vivify" --refresh` or `rescan-maps --refresh` through the CLI. This saves the previous index before each changed registration and rejects a concurrent change to that row. The automatic in-game request never enables refresh.

## Desktop effects and verification

Run `"$py" -I -m bsmac_converter.cli pc-effects` to preview and add `--apply` to restore desktop effects once. This uses the 1.40.8 standalone choices for the main effect, bloom, high mirror quality, distortion, smoke, depth and one shockwave particle. It leaves movement, input, resolution, AA and personal models alone. The game’s own depth controller sets the depth keyword, and Camera2 can follow that setting. Maps may change their camera state. The preset can increase GPU load. A separate receipt protects settings, and no preference is forced on later launches.

```sh
"$py" -I scripts/verify-vivify-render.py --assembly-tool "$tools/AssemblyTool.dll"
```

This checks all local registered maps and the installed DepthBlit CRC call site. The basic pixel tests require local maps 43a1f, 43a4b, 43a25 and 43999. With 43a5d present, the suite also checks dissolve, outline, wireframe, light data and particle motion on single-layer and stereo targets. It changes the cut plane, camera projection and simulated audio texture. These draws use the actual converted programs with synthetic inputs on the local Metal device. They do not sample live music or verify the AudioLink plug-in. Use `--links-only` for other collections. No maps are downloaded. The suite cannot verify Unity’s selected variants, tracking, animations over time or exact headset parity. Launch only from MoltenVR. Check both eyes, including a late drop, and compare the same map version, difficulty, time and camera with Windows. Use the [diagnostic markers](features-automatic-vivify.md) to identify remaining unsupported slots.
