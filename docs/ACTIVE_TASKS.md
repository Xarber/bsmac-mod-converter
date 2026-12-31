# Active assignment

Updated 2026-11-24. Preserve originals and working mods; do not edit AGENTS.md. User controls launching: never launch Beat Saber. Usage-window information is unavailable.

| ID | Original request | State | Evidence / next action / blocker |
| --- | --- | --- | --- |
| T01 | Recover previous handoff and diagnostics | Verified | Prior chat and local diagnostics recovered; previous suggested steps were not assumed executed. |
| T02 | Diagnose Vivify and other maps returning to picker | Implemented | Narrow Noodle/Chroma transpiler repairs installed; synthetic tests passed in installed game Mono. All custom maps including requirement-free Color still returned while vanilla $100 Bills worked. Confirmed malformed local song URLs; corrected FileHelpers with LocalMediaBridge, runtime retest pending. |
| T03 | Preserve originals, validate CRC/SHA and narrow Vivify loader | Implemented | Original and derivative CRC/SHA validated. Bridge logged successful validated Metal bundle loads. Two derivative paths moved from Desktop to Application Support cache/maps; original maps and Info.dat unchanged. Retest permission prompt and gameplay. |
| T04 | Final CustomWalls structured buffer conversion | Implemented | 80 Metal variants compiled, fourth bundle installed and signed. PixelWalls works per user; other materials unverified. Snow crash remains T12. |
| T05 | raz0r and broader shader libraries | Blocked | raz0r installed preserving manifest VR-mode Platforms semantics; runtime loaded 6 manifests/644 shaders, visual replacement unverified. Further conversion refused by 2300 MiB disk gate; roughly 533 MiB free at checkpoint. Older 201802150 format handling prepared but not integration verified. |
| T06 | Install compatible PC AudioLink | Implemented | Official 1.1.1+1.40.8 asset and dependencies verified; 28 Metal variants compiled, bundle and CRC installed. Runtime installers observed; reactive appearance pending working custom-song playback. |
| T07 | Public original-source repository, context and implementation folders | Implemented | Xarber/bsmac-mod-converter public, testing default, beta/main seed branches. Original code AGPL-3.0-only; no extracted/proprietary assets published. Commit 61df0ab pushed to testing; remote branch SHA verified. |
| T08 | CLI, safe automatic conversion, rollback and tests | Implemented | CLI scan/watch stages derivatives with content cache and validation; no persistent watcher running. 17 Python tests passed. New local-file URL and compatibility tests passed in installed Mono. Broader-library integration blocked by disk. |
| T09 | Backed-up installation, signing and runtime evidence | Implemented | Latest transaction 20261124T201937894623Z installs local URI correction and renderer. Ad-hoc signature and deep strict verification passed after installation. No headset verification claimed. |
| T10 | Actual in-game avatar in Camera2, free renderer | Implemented | Original NativeAvatarRenderer compiled and installed. Uses saved built-in avatar and actual HMD/controller poses, no replacement model. Runtime service availability and Camera2 appearance pending. |
| T11 | macOS Kinect v2 alternative to Amethyst | Verified | Research report documents Apple Silicon driver foundations, no verified turnkey skeleton-to-MoltenVR tracker pipeline. No installation or full-body support claim. |
| T12 | MysticalSnowWalls selection crash | Blocked | User reproduced crash. Its named shader is Spawn Holo (Optimized), distinct from final particle-buffer bundle. No matching macOS crash report found; no safe reproducible trace yet. Do not select Snow again until investigated. |

## Next runtime checks

User launches exactly one session through MoltenVR. First test Color (cover/preview/play), then Mapping-only The Wall, Noodle-only Drowned Rotten and Alone, Chroma-only Ignite, finally you. Check Desktop permission prompt and saved avatar in Camera2. Preserve logs after each return/crash. Avoid MysticalSnowWalls. Runtime-dependent items remain unverified until actual evidence arrives.

## History

Initial source commit d50e0f8; compatibility/context commit 2ff7f6b; local-media fix commit 61df0ab. Initial GitHub quality run 45472973930 passed after public visibility; later revisions require their own checks. No binary release or branch promotion authorized/performed. Unsigned commits used because configured hardware signing key was unavailable.

## Resumed assignment — 2026-11-25

The user's separate session supersedes the earlier avatar and custom-note open status. The user reports working built-in avatar in Camera2, original Plasma Notes, custom maps including Noodle/Mapping Extensions and Chroma, custom walls, and Vivify redirection. Individual wall and AudioLink visual results still need specific evidence. The verified live index contains 11 map pairs. Some effects remain magenta per user report.

| ID | Request | State | Evidence / next action |
| --- | --- | --- | --- |
| T13 | Consolidate CRC, legacy/modern shader conversion and index changes | In Progress | Bounded UnityFS LZMA, targeted unsigned constructor repair, 2019 and 2021 kind-2 handling, separate experimental receipts and merge-safe publication are checkpointed. Real bundles checked; 42-flux particle programs succeed, but four variant jobs share incompatible Metal code and require per-job blob index allocation. Add durable opt-in real-bundle regressions and retest more legacy assets. |
| T14 | Integrate automatic asset preparation and cache management | In Progress | Vivify preparation installed and enabled under rollback receipt 20261125T060312425682Z. Tests verified isolated conversion, index preservation and installed Mono worker execution. User-started Final Slaughter verified uncached conversion, registration, and transition into gameplay. The missing-file download path, Back action and visual parity still require verification. Loose notes, walls and sabers also installed under receipt 20261125T062031452982Z. Host tests passed and a user-started session loaded all nine existing notes with the updated bridge. First-use conversion, note file events and reload still need game verification. External avatars need a loose-asset loader; the working built-in renderer already uses game assets. |
| T15 | Identify and repair remaining magenta materials | Implemented | Original bounded observer found Roystan/Grass. T60 adds six source-specific profiles, startup shader checks and extended diagnostics. Live visual confirmation depends on a user-started session. |
| T16 | Geometry and tessellation parity or documented fallbacks | Implemented | T60 covers the four affected map bundles with bounded static topology plus animated Metal programs. Hardware checks cover both grass families. See metal-rendering.md for limits and remaining live checks. |
| T17 | Reconcile prior compatibility, avatar/notes, Kinect and release work | Queued | Verify provenance of locally working avatar and Qosmetics implementations before consolidating original source. Continue prior open compatibility checks after T13–T16. No release promotion. |

### Usage checkpoint

At 06:49 Rome on November 25, the five-hour window had 84% remaining and resets November 25 at 11:42. The weekly window had 6% remaining and resets November 30 at 11:09. No reset credit was available. The reset was more than five days away, so the 35% minimum under UADS §0 applies. New work is paused. Resume by checking usage and running the opt-in integration checks for current T13 sources. Then split modern blob indices by job where code differs and use the inspected Vivify lifecycle to implement T14. The user continues to own game launches.

The user overrode the weekly usage checkpoint for this chat. Continue observing the five-hour limit. The automatic Vivify scope advanced as described under T14.

T18 (queued after automatic conversion): enable SiraUtil FPFC with G on the native MoltenVR path. Existing SiraUtil 3.2.1 already loads and its JSON already maps G. Inspect the launch-argument gate, XR lifecycle and Camera2 compatibility before changing binaries. No changes applied to SiraUtil yet.

T19 (2026-11-25): GitHub and BeatLeader replays. Publish project source and docs to `testing`, keeping game assets, configurations and replays local. The installed version includes in-game replay playback/download. The standalone downloader is locally installed and passed a real public download. The local macOS replay path patch and cache setting were installed with backup receipt 20261125T063018371000Z. Deep strict signature verification passed. Later inspection found 11 BSOR files in each of Replays and ReplayerCache, establishing persistence in both corrected directories. Visual replay playback still requires user confirmation.

## Second handoff — November 25

| ID | Request | State | Evidence / next action |
| --- | --- | --- | --- |
| T20 | Preserve working Plasma colors and generalize Qosmetics | Implemented | Snapshot hashes match the previously working bridge. Original patch source consolidated in `implementation/tools/QosmeticsBridge`. `.cyoob` discovery, checked PC extraction and runtime note adaptation installed, receipt 20261125T151418478483Z. Plasma and True Acc Bloq V2 passed conversion rehearsals. True Acc is present for user-owned runtime verification. Android-only, debris, packaged walls/sabers and external avatars remain open. |
| T21 | Restore Multiplayer+ | Implemented | Local 6.4.2 throws in `Present`. Upstream 6.4.5 removes the early multiplexer call and ships an explicit 1.40.8-compatible archive. Installed the three modules already present as a matched set, receipt 20261125T151452347099Z. Verify menu, lobby, and SongChartVisualizer in game. |
| T22 | Restore BeatTogether | Implemented | The game log showed Unity skipped the adjacent native library map. Replace it with checked assembly imports to the ARM64 ENet and OpenSSL libraries. A live BeatTogether lobby is pending. See [installation and rollback](features-beattogether.md). |
| T23 | Complete modern program index handling | Implemented | The experimental 42-flux rerun translated 624 jobs and compiled all emitted sources. Two shader families retain 28 unsupported geometry programs. Candidate stays unregistered pending focused runtime diagnostics and a visual test. |

T18 follow-up: later user-started logs show the SiraUtil FPFC controller invoking XR enable and disable repeatedly. The current installation already has an active toggle path. User confirmation of both directions and Camera2 behavior is pending. No SiraUtil replacement was applied here.

## Installer and replication
The original BeatMods cache workaround is ported to the repo as `bsmac-mod-installer`. See the setup guide and installed inventory. Local patch installation is hash-checked with rollback. Continue toward complete clean-instance replication by checking historical patch sites and authorizations against their actual upstream inputs, then testing the complete setup on a clean instance.

Desktop independence checkpoint: verified 475 archive entries outside Desktop and all 12 live map registrations inside the app. Clean catalog and backend bootstrap tested. Historical exact experimental geometry build recipes and end-to-end clean install remain open.

### Fresh installation follow-up

| ID | Request | State | Evidence / next action |
| --- | --- | --- | --- |
| T24 | Fresh installed MoltenVR instance to patched 1.40.8 with automatic conversion | In Progress | Added pinned AudioLink and BeatLeader acquisition and a single installer for the core patch set. An isolated Apple Silicon rehearsal built the managed bridges and produced the complete core staging plan from upstream DLLs and original managed files. Full clean-instance install and gameplay, the separately authorized ReeSabers package, and unsupported shader effects remain open. |
| T25 | Preserve useful Desktop conversion work before deletion | Verified | The private copy and SHA-256 inventory match all conversion files; five Desktop Finder metadata files changed. The repository archive guide catalogs the material, local evidence, and maintained reproduction tools. |
| T26 | Replace Counters+ with NotCounters after repository work | Implemented | The fresh profile pins NotCounters 1.2.0 for 1.40.8. Verify the local replacement independently, preserving Counters+ and its settings for rollback. |
| T27 | Document and fix Camera2 omission after fresh install showed a magenta screen | Implemented | Camera2-only staging produced a hash-checked plan and a shader resource byte-identical to the working reference. New installs include the same patch. Confirm the affected system's desktop mirror and headset after a user-owned launch. |

T28 — Player Backup plugin installed on the reference Mac after a warning-free build and signed transaction. Local versioned backup, selective restore, and hash-pinned model download tests passed. In-game interaction, map and mod download resolvers, and X-Center ID backend deployment remain pending. See [player backups](features-player-backup.md).

T29 — Fixed the BSIPA manifest namespace rejection from the reference Player.log. Selectable restore now covers model files and reviewed map/mod packages. Added OIDC handoff service and cloud CLI. Pending live menu retest, automatic discovery of source URLs, and production deployment and consent verification.

T30 — Deployed Player Sync on X-Center and verified public health, issuer sign-in entry, and pending pickup. The second game log showed BSMLSettings was accessed before initialization. The installed plugin now waits for the main menu. Runtime menu and authenticated transfer remain pending.

T31 — Added visible queue status, local archive history, X-Center browser login, and current-version upload/download to Player Backup. Build and installation can be verified without launching. Live in-game UI and authenticated transfer remain runtime checks.

T32 — Reactive backup controls, live snapshots, automatic cloud transfers and per-row restore staged. The issuer returned invalid_client for the deployed registration credentials. Existing keys were preserved. Live in-game layout and signed-in backup remain pending.

T33 — Compact the backup layout and report live snapshot progress and operation-specific errors. Verify the native layout on the next user-owned launch.

T34 — Use the native BSML settings container for vertical layout and full-width toggle rows. Native visual verification pending.

T35 — Add opt-in Keychain session reuse, launch-based backup frequency, compact history and cloud-only download rows. Native layout and signed-in runtime verification pending.

T36 — Add multiple dated snapshots per game version, automatic backup cap, and confirmation-based deletion. Browser-hosted renewal consent documented in the SDK. Native layout and signed-in round trip pending.

T37 — Keep delete confirmation in the selected row and constrain feedback to single-line layout. Native visual check pending.

T38 — Hide the empty history footer. Both reference snapshots contained distinct avatar bytes, but no restore receipt was present. The confirmation action now starts the worker before shutdown. The worker waits for the previous process, applies the restore and requests a MoltenVR relaunch only on success. Avatar byte restore and rollback are tested offline. User-owned in-game confirmation remains pending.

T39 — Restore receipt and logs confirmed MoltenVR launched and OpenXR reached a focused session. Added targeted macOS activation of only the already-running instance, and a fixed-height empty-history row. Cloud-only download and foreground restart await native verification.

T40 — The live black-screen process inherited DOORSTOP_INITIALIZED and reported a BSIPA Harmony load failure. Relaunch now clears old injector and launcher state. Empty history uses the existing backup row. Native relaunch verification pending.

T41 — Cloud archives move to delegated personal Files. Legacy archives migrate only for the matching owner after consent and byte verification. Added reversible local-only clearing. Live user consent and migration checks remain pending.

T42 — Use browseable X-Center ID app files scoped to the signed-in user. Import matching legacy personal Files without deleting originals, and fix the plugin cloud-history decoder and cloud labels. Live account sign-in, history and quota visibility remain native checks.

T43 — Export four private user-owned Beat Saber collections. Portal publishing requires the verified registration owner and a passkey. Recent play history is absent from the inspected save. Native export and destination consent remain pending.

T44 — Add Windows paths, installer, DPAPI session storage, and non-destructive process exit checks. Test the layout with synthetic files and compile the managed plugin. Windows runtime verification is pending.

T45 — Re-register Player Backup settings when returning to a main-menu scene, preserving single registration and removing the event on disable. In-game return from a song remains a verification step.

T46 — Stop requesting Files read. The older recovery code remains for explicitly granted tokens. BeatTogether transport remediation is tracked under T22. Multiplayer+ avatar tracking delay remains user-reported and lacks a confirmed cause.

T47 — Player Backup waits off the game thread for macOS Keychain access during saved sign-in. Verify delayed approval after a rebuilt game.

T48 — BeatTogether active song start: installed the ScoreSaber 3.4.2 optional pause-controller patch after two matching player-initialization failures. Recheck normal maps as an active player and solo pause behavior. MultiplayerCore status-repository warning remains open independently. Direct endpoint JSON was healthy and the latest compatible MultiplayerCore release does not document a fix.

T49 — User reported an active BeatTogether round completed. The game log recorded Multiplayer LevelFinishEvent. MultiplayerCore status remains tracked separately.
T50 — Checked PC song tools and keyboard availability. BetterSongList already supplies a random selection. RandomSongPlayer is a separate PC BeatSaver downloader. Tatenshi RecentlyPlayed and Metalit MoreButtons are Quest releases. Solo environments canceled by the user.
T51 — Built the 1.40.8 multiplayer cosmetics and desktop keyboard plugin. In-game visual and keyboard checks remain pending. See [multiplayer cosmetics](features-multiplayer-cosmetics.md).

T52 — Fixed the BSIPA entry-point namespace mismatch observed in the 16:05 game log. The installer verifies manifest discovery metadata before applying the DLL. Runtime rendering and typing still need a fresh game session.

T53 — Remote notes rendered but the user reported oversized meshes, missing color, and missing rotation or animation. Installed a dedicated remote note visual using CustomNotes sizing and tint with the game's moving note transform and the model's animation hierarchy. Release build, IPA entry point, and installed signature passed. Live visual retest pending.

T54 — User verified remote blocks. Updated remote saber material overrides to use each remote player's note palette. Build and IPA entry-point validation passed. Live comparison with different palettes is pending.

T55 — User confirmed Windows remote blocks and reported missing remote sabers. Added the CustomSabersLite initialization hook, persisted cosmetics and typing toggles, and a Windows desktop-input route. Windows VR verification pending. Removed Camera2 from the Mac instance with a rollback copy.

T56 — Add independent remote blocks, bombs, sabers, and walls preferences and support CustomNotes bomb prefabs. Live multiplayer and settings persistence require retesting.
T57 — Replay names in X-Center ID. The current Beat Saber service only uploads backup ZIPs. BeatLeader replays are local files and public leaderboard downloads. Identify an existing replay uploader or confirm a new replay cloud workflow before changing file permissions.

T58 — Player Backup editable cloud metadata. Added upload flags, backfill for tracked Browseable snapshots, a persistent per-account file ID and digest index, and hash-checked display labels/downloads. Backend rename and replacement regression tests run locally. Standalone replay uploader is absent.

T59 — Added a cancellable Sync cloud backups action. It refreshes cloud metadata and Editable flags, uploads missing local snapshots by digest, and reports conflicts. The updated backend is deployed. Signed-in sync and dashboard rename still need live verification.

## Rendering and PC mod compatibility follow-up, 2026-12-22

| ID | Priority and request | State | Dependencies, evidence and next action |
| --- | --- | --- | --- |
| T60 | High. Improve Vivify Metal rendering including magenta materials, camera depth and bloom. Continues T13–T16. | Implemented | All 13 map pairs reopened. 348 shaders and 2,134 distinct pipelines linked at 1× and 4× on M4. Offscreen grass, bloom, depth, occlusion and eye checks passed. Desktop settings backed up and applied. 07fe69b, fdb11cd. Installed the bridge and worker with rollback, checked codesign and all registered pairs. Live play confirmed the bridge, depth on you, and new visual failures tracked in T63–T64. The user owns gameplay launches. |
| T61 | High. Support Windows for the authored PC mods. | Implemented | 87870d9, 441168a, 0f325c7. Windows CI 51193173181 passed installer, isolated worker, restore, DPAPI and menu fixture checks. All three AnyCPU entry points verified and a 07fe69b kit staged locally. Windows CI 51198001843 passed. No Windows gameplay target is attached. |
| T62 | High. Keep remote cosmetics switchable globally and independently for blocks, bombs, sabers and walls. | Implemented | 94f247f, 0f325c7. Resolved early BSML registration in code. All 64 settings combinations and menu refresh passed in the portable harness, including Windows CI. Installed the same DLL from the PC kit on Mac. Settings registered on launch. Gameplay verification needs a remote player. |
| T63 | High. Restore the black flower sequence and stop the black/white mountain flashes in you. | Implemented | Follow-up to T60. Guarded You blur tap count, low-opacity fade, ending radius and shadow terms. On M4 the old ending positions and zero-tap color failed finite checks. Updated mono and stereo draws passed. Exact flower and mountain timing requires playback. |
| T64 | High. Correct the notes, grass and moving flashes in Yoi Okashi. | Implemented | Follow-up to T60. Live desktop view showed a blank note face and large shapes across the camera. Seven grass preparations threw on triangles. Fixed packet-driven expansion with unprepared-root rejection, four note variants and the missing debris alias. Isolated draws passed. Needs a user-owned gameplay run. |
| T65 | Critical. Stop native crashes on 42-flux and Through The Screen, restore Lifelike grass and investigate misaligned or missing UI after relaunch. | Implemented | Takes precedence for crash safety. Both macOS reports show SIGSEGV. Only Through The Screen has the Unity stack identifying Mesh.get_vertices in GeometryPreparation. Replaced source reads with validated packets. Exercised 13 records from four maps. Addressed the two recurring menu null errors. Their connection to the user-visible layout remains unverified. Stop after installation and scoped validation. |

Plan and gates apply to UADS-DATA-001/002, SEC-001/002, QA-001/002, DOC-001 and GIT-001/002. Keep testing isolated from releases. Complete source, safety tests and documentation before application builds. Rendering and Windows tests may run independently. Do not edit AGENTS.md or launch the game.

Build gate for T60–T62. Independent source work, test preparation, settings restoration, local GPU checks and upgrade documentation are ready. The next verification depends on AssemblyTool, the bridge and three managed plug-ins built with the local references. No release or promotion.
Build gate for T63–T65. Independent implementation, documentation, 54 Python tests, isolated storage of the four fused registrations, managed fixtures and initial M4 draws are complete. The remaining steps require compiling the two revised managed assemblies against local 1.40.8 references, checking Mono loading, installing with rollback and verifying the installed worker, signature and GPU paths. No player launch or release.

T63–T65 installation evidence on 2026-12-23. `3b314a7`, `d56d27a` and `e0f0a7c` built and installed with a verified receipt. Strict signature verification, isolated rollback, 13 registered pairs, all 34 M4 draw checks and cold/reuse/rejection checks passed. See the [verification report](reports/VERIFICATION.md#streamed-mesh-crash-and-rendering-follow-up-2026-12-23). Status remains Implemented pending actual gameplay and menu observation. The user requested the session end after these fixes. No automatic launch or follow-up work.

## Playback corrections · 2026-12-23

| ID | Request and dependency in arrival order | State | Evidence and next action |
| --- | --- | --- | --- |
| T66 | High. Restore dense Lifelike blades after T65. | Verified | The near hull factor is five. The local mesh fixture expanded to 387,072 vertices (55,296 strips), up from the logged 43,008 vertices. Bridge `aea5c6c` installed. Single and stereo draws passed. User confirmed the in-game result in T70. |
| T67 | High. Correct the white background, missing colors and bright mountains in you after T63. | Failed | Restored reversed-Z far depth, bounded numeric uniforms and dark mountain lighting. The shortened camera test with the local sphere now preserves flower and line colors and the rings. `8e0637c` installed. Both blur passes and single and stereo draws passed. The user still observed white scenes and alternating light. Reopened in T71. |
| T68 | High. Correct moving green triangles obscuring Yoi Okashi after T64. | Verified | The bridge isolates transforms and binds static dimensions and corner IDs to each prepared root. All three original inputs expanded to 585,351 vertices total. `17573cc` installed. The full-field GPU probe and installed draws passed. User reported that Yoi Okashi looks correct in T70. |
| T69 | Normal. Check the TV energy bar at 0:22 in Through The Screen. Preserve 42-flux and working behavior. | Verified | Both charts position the existing EnergyPanel with the TV HUD. The panel is enabled. A native blend test passed on the TV target format. Actual game visibility remains unverified. No chart or HUD changes needed for this check. |

Grouped by shared rendering dependencies. Independent code, regression tests, documentation, staged pairs, 100 protected hashes and GPU probes were ready before the bridge build. Installation and validation required the compiled bridge. The five-file rollback test, signature, 13 registrations and 38 offscreen draws passed. The two refreshed maps are 43a1f and 43a4b. See [verification](reports/VERIFICATION.md#playback-corrections-2026-12-23). No release. The user controls launching and asked to stop after the corrections. No unattended playback or follow-up.

## Follow-up after playback · 2026-12-23

| ID | Request and dependency in arrival order | State | Evidence and next action |
| --- | --- | --- | --- |
| T70 | High. Explain which conversion paths are general and which are exceptions. Preserve the four working maps. | Verified | The user reported Lifelike, Through The Screen, 42-flux and Yoi Okashi working after T66–T69. The latest game log records the new blade counts. The shared translation path and the existing profile and fingerprint limits are distinguished in the rendering guide. All 12 other index entries, including those four, matched their previous values after installation and rescan. |
| T71 | High. Reopen T67. The white scenes persist in you and the final landscape alternates light and dark even on pause. | Implemented | A full-vector write into the old layout reproduced both symptoms on Metal with the installed main effect and a fixed chart. The converter now isolates vulnerable Color and Vector slots. Installed `2d289f6` with rollback. The [verification report](reports/VERIFICATION.md#t70-and-t71--material-uploads-on-metal) records both write orders, the installed scenes and a fixed foreground over two cycles. In-game verification is pending the user-controlled launch. Check the flower around 1:25, the lines at 1:35, the following rings, and the foreground at 2:02 with playback paused for at least 13 seconds. |

T71 build gate. The shared change, regression fixtures, documentation, Swift type check and focused tests preceded staging. No application or bridge build was needed. The installed bridge and Metal compiler matched the validated tools. No game launch or release.

- T72 · In Progress · Enable saved avatars in third-person BeatLeader and Camera2, with FPFC pointer and estimated menu hands. Preserve VR and exclude first person. Verify policy, installed assemblies and live rendering.
- T73 · Queued after T72 preparation · Back up, enable Camera2 last, restart via MoltenVR and check runtime.
- T72 · Implemented in da3805c. Native 1.40.8 confirmed Pointer and Replay on Camera2 with nine renderers. Desktop gameplay showed an offset from the sabers. First-person exclusion tested in policy only. Windows fixture omitted the new source, corrected with T74.
- T73 · Verified · Backed up and verified installation, enabled only Camera2 and relaunched through MoltenVR.
- T74 · In Progress · Follow saber handles in gameplay and replays, preserve menu fallback. Verify native build and Camera2.
- T74 · Implemented in 6d96c4d. Build, CI and native startup passed. Gameplay grip alignment unverified. User clarified the main menu is the target.
- T75 · In Progress · Bind FPFC hands to MenuPlayerController while retaining pointer gaze. Check runtime binding on both sides.
- T75 · Implemented in c29abe5. Camera2 active, both bindings found, hands unclear visually. Verify untracked positions using the native menu anchors in 0.2.3.
- T75 · Implemented in a5ab41f. Native Camera2 screenshot verified two hands at floor markers, with the displayed menu sabers above them. Tracking mask zero confirmed. Physical reconnect and first-person visual checks remain open. Local build clean, managed checks passed, Python suite 61 passed and 7 skipped.
- T76 · Supersedes T75 floor pose. Implemented standing rest beside the avatar, pending Camera2 visual check.
- T76 · Verified 30afaae on native 1.40.8 with Camera2. Build clean, tracking mask zero, both hands visible at hip height. Physical controller transition untested.
- T77 · In Progress · Move idle hands back 15 cm and rotate mirrored fingers downward. Check Camera2.
- T77 · Fingers down confirmed in Camera2. T78 · In progress · Rotate palms inward and add master and independent menu, gameplay and replay switches. Verify all 16 combinations and native registration.
- T78 · Implemented 80a046a. Native 1.40.8 registration and four saved defaults confirmed. Camera2 showed downward fingers and the near glove from outside. Build, CI and 16 policy combinations passed. Both palms together, interactive toggling across scenes and physical controllers remain unverified. BSIPA logged repeated config reads and writes at startup, then stopped.
- T79 · Implemented · Roll idle palms 90° toward hips. Native inspection depends on the renderer build.
- T79 · Verified · 0.3.1 built cleanly, installed with rollback, FPFC mask 0 and nine renderers confirmed on 1.40.8. User confirmed pose. Physical reconnect untested.
- T80 · Implemented · MoltenVR -nocamera2 startup guard. Build and verify both modes on 1.40.8.
- T80 · Verified · Native MoltenVR 1.40.8 launch with fpfc -nocamera2 logged skip and zero Camera2 Harmony entries. Restored fpfc alone and retried launch, Camera2 loaded with Harmony hooks. Disabled Mods.json unchanged. AssemblyTool Release and schema checks passed.
- T81 · Implemented · Restore BeatLeader camera under -nocamera2 and check built-in spectator avatar. Native checks depend on staged BeatLeader.
- T81 · Native 1.40.8 playback verified under fpfc -nocamera2. Release tool build, managed checks and schema passed. Static and Flying visibility policy passed. Fullscreen input returned noWindowsAvailable when opening replay settings, so visual third-person verification remains pending.
- T82 · Implemented · Default note visual size through the CustomNotes installer. Build, inspect staged branch and test prefab scales before installing.
- T82 · Verified · Default at 75% on native 1.40.8 confirmed by spawn log and user. See [report](reports/DEFAULT_NOTE_SIZE.md) for rollback, checks and remaining coverage.
- T83 · Queued · 2026-12-29 · Normal priority · Extend the [Mac keyboard input mod](features-multiplayer-cosmetics.md) from T51 to suppress all game and mod keyboard shortcuts while the in-game keyboard is open. Keep typing and editing working. The user reports that typing `RPG` reloads all songs on `R` and switches FPFC on `G`. Verify that the search field receives `RPG` without triggering either action, and that shortcuts resume when the keyboard closes. Queue only until requested.
- T83 · In Progress · 2026-12-30 · User requested implementation. Inspect the installed keyboard and shortcut paths, protect focused typing, then check editing, modal closure, settings, and staged installation on 1.40.8. The user controls game launches.
- T83 · Implemented · 2026-12-30 · Focused keyboard guard, regression fixtures and installation guidance ready. The original 0.3.1 reproduces both actions on simulated input in the installed Mono runtime. Managed tests and the local Python suite passed (61 passed, 7 skipped). §8 review complete. Staging 0.3.2 against the installed 1.40.8 references is the next dependency for comparing the shortcut handlers and performing a reversible install. Live verification requires a user launch.
- T83 · Implemented · 2026-12-30 · Installed 0.3.2 from `b374b14` on macOS 1.40.8 and verified the app signature and rollback on a copy. The user also requested a check of other shortcuts. Isolated Mono checks passed for `RPG`, all 136 distinct Unity keyboard codes, 187 preserved pointer and joystick codes, and the [additional mod bindings](reports/DESKTOP_KEYBOARD_SHORTCUTS.md). The managed tests now sweep the whole key range. Pending the next user-started MoltenVR session, confirm live search, editing and shortcut restoration after dismissal.
- T83 · In Progress · 2026-12-30 · The user asked whether suppression is limited to open keyboards and active fields. A follow-up isolated check found that 0.3.2 kept suppressing R and G after the field disconnected during dismissal. Check the live text receiver and modal visibility, cover focus transfers and dismissal before disable, then compare against the installed 1.40.8 handlers. Game launch remains user-controlled.
- T83 · Implemented · 2026-12-30 · 0.3.3 checks the active text receiver, field interactivity and BSML modal state. The updated managed fixture failed on 0.3.2 and passed with the correction. §8 review complete. The remaining assembly checks, reversible installation and signature verification depend on the staged plug-in. Live checks await the user's next launch.
- T83 · Implemented · 2026-12-30 · Installed 0.3.3 (`60c5763`) on macOS 1.40.8. The [focus and dismissal report](reports/DESKTOP_KEYBOARD_SHORTCUTS.md) records 22 isolated state checks, the repeated full key sweep, verified signature and rollback on a copy. Pending live search and dismissal confirmation at the next user-started MoltenVR session.
- T84 · In Progress · 2026-12-31 · Fix automatic Vivify conversion for Hush (5617f, Muse) without restarting Beat Saber. The local log and original Unity 2019.4 tables show eight ForwardBase passes with 24 vertex and 32 fragment variants each. Reproduce the mismatch, verify source-backed pairing and rejection cases, then test a separate copy on Metal. Limit installation to the external worker and checked cache. Preserve all originals and existing registrations. The user reports everything else working. Game startup and live playback remain user-controlled.
- T84 · Scope confirmed · The user requires an engine-wide fix. Derive checks from the shared keyword combinations and source tables without song identifiers or shader-specific rules. Verify unrelated synthetic layouts and compare existing working maps before applying the worker change.
- T85 · In Progress · 2026-12-31 · High priority, before the final T84 report at the user's request. Investigate WHY'S THIS DEALER? (51058, Standard Expert+) reading all notes but generating no blocks, haptics or misses. Compare chart metadata, spawn scheduling and gameplay events on macOS 1.40.8. Protect the original charts, scores and the running session. Verify common cases and regression cases before any installation.
- T86 · In Progress · 2026-12-31 · High priority, paired with T85. Celeste First Steps (44750, Lawless Expert+) has visible but misplaced, apparently fast notes that cannot be cut. Compare movement, jump settings, hit windows and recorded results with T85 and working maps. Keep native play under user control.
- T87 · In Progress · 2026-12-31 · Check the reported speed of Land of Fire [Fitbeat] (5112d, Standard Expert+) with T85–T86. The user switched from Static to Dynamic and confirmed Dealer now works. Compare both modes against chart settings, preserve per-object speed overrides and test callback timing separately from the Metal conversion.
- T84 · Verified · 2026-12-31 · Installed the external validator from `ebe276c`. Both preparation paths accepted the checked derivative. All 376 pipelines linked at 1× and 4× on Apple M4. The running game loaded the map and recorded successful cuts. See the [Hush report](reports/VIVIFY_VARIANT_PAIRING.md) for prior-map comparisons, test scope and rollback.
- T85–T87 · Implemented · 2026-12-31 · Static mode misuses per-object beat offsets as seconds. Reproduced 15 failures in 28 isolated callback and movement checks against the installed 1.7.18 mod. The user switched to Dynamic and confirmed Dealer. Replays confirm cuts on all three maps. §8 review complete for the timing change. Staging and testing the two guarded method edits requires the AssemblyTool build. Installation requires a closed game. A live Static check depends on a user-controlled launch.
- T88 · In Progress · 2026-12-31 · The user confirmed the maps work on Dynamic and requested Vivify under Better Song Search requirements. Inspect 0.8.1's list, difficulty filter and preset handling against the local SongDetailsCache 1.4.0 data. Preserve existing choices and tags. Stage and verify with the T85–T87 compatibility update, without starting or interrupting the game.
- T89 · In Progress · 2026-12-31 · Separate Physical Keyboard from Multiplayer Cosmetics at the user’s request. Give each plug-in independent settings, loading, shutdown, packaging and installation. Preserve the current keyboard preference and focused shortcut guards. Verify both together and alone. Batch with T88 and the pending timing installation so the user can load all changes in one launch.
- T85–T87 · Implemented · Both staged timing variants from `ee8dcce` passed 28/28 isolated checks. Compared all 440 method bodies from the two build paths. See [timing evidence](reports/NOODLE_JUMP_TIMING.md).
- T88–T89 · Implemented · 2026-12-31 · Reproduced the five-choice dropdown with a catalog containing 394 Vivify difficulties. Added a guarded compatibility edit and isolated catalog check. Split the keyboard and cosmetics plug-ins, menu registration, config import and installers. Managed toggle and lifecycle checks passed. §8 review complete for this batch. The remaining catalog, packaged assembly, migration, staging and rollback checks require the compiled tools and plug-ins. Installation requires a closed game. The player controls launch.
- T85–T89 · Implemented · 2026-12-31 · The player authorized a normal quit, immediate update and keeping the game closed. After the process exited, installed the timing correction (`ee8dcce`), search correction (`f4b8088`) and two independent keyboard/cosmetics plug-ins (`49bef92`) in a single hash-checked transaction. The four installed copies, three prior backups, 339 preserved inputs and strict app signature verified. The managed fixtures passed again against the installed copies. The next packaging check requires the committed sources and PC kit build. No publication or game launch.
- T85–T89 · Verified · 2026-12-31 · Installation and isolated checks complete. All 28 [timing cases](reports/NOODLE_JUMP_TIMING.md) passed. The [Vivify filter](reports/BETTER_SONG_SEARCH_VIVIFY.md) matched 394 difficulties in 177 songs. [Physical Keyboard and Multiplayer Cosmetics](reports/DESKTOP_MOD_UPDATE.md) passed independent staging, settings, shortcut and backup checks. The private PC kit passed archive validation. The game stayed closed.
- T85–T89 · Blocked · Live Unity checks only. The user asked to keep Beat Saber closed. At a future user-started session, confirm the standalone toggle and preference import, song search dropdown, typing and controller behavior. A live Static comparison requires opting into Static. Preserve Dynamic by default. Windows gameplay also remains untested.
- T90 · In Progress · 2026-12-31 · High. Settings → Mod Settings → OK highlights but cannot finish. The player's new session shows the click reaches the apply handler, then BSML writes a dropdown string to an integer field. Reproduce against the installed Player Backup settings, correct the binding, check all settings and confirm persistence on disposable schedules. Keep the current game session intact during investigation. Installation needs a closed game. The player controls launches.
- T91 · In Progress · 2026-12-31 · Explain 177 Vivify songs in Better Song Search versus 182 on BeatLeader. Compare the local and public catalog metadata by map ID, version and difficulty. Keep independent filters separate and avoid modifying the catalog. The player's observation confirms the T88 dropdown works. Startup confirmed the T89 plug-ins registered separately and the saved enabled preference carried over.
- T91 · Verified · 2026-12-31. The [ID and version comparison](reports/BETTER_SONG_SEARCH_VIVIFY.md) matched 176 common hashes. Two additional versions, four BeatLeader-only IDs and one local-only tag account for the difference. No search change needed.
- T90 · Implemented · 2026-12-31. Player Backup 0.1.1 uses explicit BSML field binding. The installed 0.1.0 reproduced the reported exception in isolation. Source, regression fixture, documentation, T91 and installation preparation are ready. Remaining checks depend on building the replacement DLL. After validation the player authorized a normal quit, a reversible installation and leaving the game closed. Live menu verification awaits their next launch.
- T90 · 2026-12-31 · Scope check. The current source passed the BSML fixture but included the later Windows worker revision 87870d9 relative to the installed Mac plug-in. That build was withheld. Apply only the two Player Backup source changes to the matching a763d37 source in a disposable directory. Require the existing assembly identity, method set and all method bodies to match before installing. Keep Windows support on testing.
- T90 · Implemented · 2026-12-31 · [c0b0f00 and verification](reports/MOD_SETTINGS_OK.md). Replacement built and installed with the game closed. Staged and installed Mono checks passed, including repeated applies, 20 schedule pairs, launch counts and five toggles. All 214 method bodies matched the original. Strict signature verification and rollback-copy integrity passed. All 331 other protected files matched.
- T90 · Blocked · Live interaction only. The player explicitly requested that Beat Saber stay closed. In the next user-started session verify that OK returns from any mod page and leaves the existing Player Backup choices intact. No further installation or relaunch is scheduled.
- T90 · Verified · 2026-12-31. The player subsequently confirmed success. A user-started session loaded 0.1.1, wrote a valid schedule and reinitialized the main menu without the previous exception. The game was closed at the final check. All three [source quality jobs](https://github.com/Xarber/bsmac-mod-converter/actions/runs/52883778297) passed for `ad67b09`. See the [verification report](reports/MOD_SETTINGS_OK.md).
