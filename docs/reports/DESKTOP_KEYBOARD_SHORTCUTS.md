# Desktop keyboard shortcut checks

T83 · 2026-12-30 · `testing` · implementation `b374b14` · Multiplayer Cosmetics 0.3.2 · Beat Saber 1.40.8

## Reproduction and correction

In 0.3.1 the keyboard bridge forwarded text, and unrelated mods could still read the same physical key presses. With an active HMUI keyboard and synthetic `RPG` input, SongCore requested a reload once and SiraUtil requested an FPFC toggle once. The search keyboard received all three letters.

In 0.3.2 the [bridge](../features-multiplayer-cosmetics.md) checks the active text target on each positive keyboard query. While the keyboard owns input, Unity's managed key queries and keyboard button flags report no press, hold or release to shortcut callers. The text path stays available. A new keyboard binding that uses these queries needs no entry in a shortcut list.

## Mac checks

A separate process used the installed Apple Silicon Unity 2022.3.33f1 Mono runtime, local managed assemblies, HarmonyX 2.16.1 and Input System 1.7.0. The fixture supplied synthetic input, a focused window and active components. It replaced action endpoints with counters or test objects. No Beat Saber scene, user save, actual keyboard recording or network session was involved. The local harness and logs stay outside the source repository.

- Staged and installed builds attached all nine query filters. A separate check on the installed build attached all five keyboard lifecycle hooks. In the installed build, the HMUI keyboard received `RPG` exactly once. The real SongCore 3.15.3 and SiraUtil 3.2.1 polling methods requested zero reloads and zero toggles while typing. Both actions returned when the keyboard closed. Disabling **Physical keyboard** released the guard.
- Before opening, while open and after closing, the installed build passed press, hold and release checks for all 136 distinct keyboard values in the installed Unity `KeyCode` enum. Aliases count once. All 187 mouse and joystick values remained available. The tests also exercised 26 named queries and the three Input System button flags with synthetic keyboard, mouse and gamepad devices.
- A scan of managed call sites in the installed plug-ins, libraries and game assemblies guided additional tests. The table lists checks of actual polling methods with simulated inputs. No scene changes, song refreshes, shader reloads or bakes ran.

| Polling path | Bindings checked while open and closed |
| --- | --- |
| SongCore loader | R, Ctrl+R and Ctrl+X |
| SiraUtil FPFC and song controls | G, W/A/S/D/Q/E, F2 pause and resume, F4 restart, Escape |
| BeatLeader replay and flying camera | H, C, Space, left/right arrows on press and release via test bindings, W/A/S/D movement |
| ScoreSaber replay | All ten digit seeks |
| Camera2 viewport | F1, Ctrl+Shift+F1, synthetic K scene binding. The fixture isolated the keyboard block from rendering and substituted counters for scene and reload calls. |
| NotCounters | Left and right Shift modifier checks |
| Heck, Chroma, ReeSabers | Space menu reload, Ctrl+E, F9 |
| HMUI keyboard binder | Tab, Return, F1, Shift, Control, Alt, backquote |

The generic `anyKeyDown` flag remains available. Camera2 and NotCounters check individual keys before acting. The guard leaves macOS shortcuts, raw native events, editor-specific input actions and controller input alone. The tests cover the paths above. They do not establish that every third-party input implementation uses those paths.

## Regression and installation evidence

- UADS-QA-001 and UADS-QA-002. `dotnet run --project tests/managed-checks -c Release` passed. The reusable in-memory fixture covers the entire 0–509 range including gaps, named keys, non-keyboard controls, text editing, nested modals, focus, opt-out and disable. It also checks Windows text and Backspace with doubles. Coverlet measured 36/38 changed executable lines (94.7%) and 50/60 changed branches (83.3%) in `DesktopKeyboard.cs` and `KeyboardShortcuts.cs` against `742bc4b`. This excludes plug-in startup wiring, which the separate Mono checks exercise.
- The Python suite passed 61 checks on macOS. Seven Windows-only process and path checks were skipped locally. Release compilation against the 1.40.8 references had zero errors and warnings. The BSIPA entry-point check passed.
- UADS-SEC-001. The installer changed only `Plugins/MultiplayerCosmetics.dll` in the plan and re-signed the app. The installed file matched the staged bytes. Deep strict signature verification passed. The SongCore and SiraUtil assemblies, SiraUtil and Multiplayer Cosmetics settings and the disabled-mod list were unchanged. A rollback on disposable copies restored the original bytes.
- Installed SHA-256 `8622404d8dd8588c5b2d3e5178e7d45e129a535e9e09c23491b62c773f6fdb32`. The instance receipt is `Compatibility-Rollback/20261230T084347656364Z/receipt.json`. To undo, close the game and use the [receipt rollback and re-signing procedure](../features-beattogether.md). Preserve any newer changes.
- UADS-DOC-001 and UADS-DOC-004. The feature guide, test procedure and [queue](../ACTIVE_TASKS.md) record the scope and outstanding live check. No binary release or branch promotion was requested.

## Remaining live check

The user controls game launches. On the next MoltenVR launch, check for nine attached guards, type `RPG` in song search, delete and retype the final letter, then dismiss the keyboard with the pointer. Confirm that the song list and FPFC stayed unchanged during typing and that normal shortcuts return once closed. Repeat in a BSML modal. Real Mac keyboard focus, headset use, physical Windows input and arbitrary third-party UI remain unverified.
