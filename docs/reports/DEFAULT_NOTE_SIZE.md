# Default note scaling on macOS

T82 · 2026-12-23 · testing · Beat Saber 1.40.8, CustomNotes 2.6.9

## Diagnosis and fix

The stock choice uses selection index zero. PlayerInstaller previously exited immediately for this selection, even with Custom Notes enabled and Note Size set to 75%. The custom-model path also assumes populated prefab and material fields, so simply removing the early return would be unsafe.

AssemblyTool/StockNoteSize.cs changes the installer during conversion. Disabled and unit-size Default retain their early exits. Other stock sizes go through the existing modifier, auto-disable, watermark and score-submission checks, then return before custom prefab setup. The original model path remains in place. The normal qosmetics-notes conversion now includes this change. For an already converted 2.6.9 DLL, use AssemblyTool stock-note-size INPUT BRIDGE OUTPUT once and install the matching bridge alongside it. The patch checks the input version and expected instructions.

QosmeticsBridge/StockNotes.cs registers SiraUtil decorators for regular or Pro notes, chain heads, chain links and bombs. Zenject connects the spawn callback before use. Beat Saber resets transforms when reusing notes, so each spawn derives the display scale from the game's uniform scale or the original mesh scale. Arrow and dot visuals follow the cube. An inverse-scale parent isolates cuttable children, including trailing Pro Mode offsets, from the visual scale. A one-time prefab adjustment alone was rejected because the game resets cuttable scales at initialization. The stock path uses the saved size directly and applies it to shared visuals across cameras.

## Verification and limits

- Inspected installed prefab hierarchies and controller initialization. Checked inverse-scale arithmetic for 12 cuttable children at 50%, 75%, 100% and 125%. This does not measure live scoring or collisions.
- AssemblyTool and QosmeticsBridge Release builds succeeded. Added the game references required by SiraUtil, injection and the initialization event. One System.Net.Http assembly version warning remains in the bridge build. BSIPA also warns that upstream CustomNotes targeted 1.39.1.
- Three Qosmetics package tests passed. The repository manifest validator passed. Run `python3 scripts/check-stock-notes.py TOOL_DLL CUSTOMNOTES_DLL BRIDGE_DLL` to check the installed branch structure and spawn callback. This passed on staged and installed assemblies.
- Installed only Plugins/CustomNotes.dll and Libs/QosmeticsBridge.dll using the rollback transaction, re-signed the app and compared both installed files with the staged outputs. No preferences or models were edited. Roll back both files together using the local Compatibility-Rollback receipt 20261223T171527796081Z with the game closed.
- MoltenVR launched with the existing fpfc and -nocamera2 arguments. At 18:16:32 the native log recorded `[StockNotes] Applied 0.75 to NoteCube at spawn, scale (0.75, 0.75, 0.75)`. The saved model selection was null and the user confirmed the result in game.
- Live checks of other sizes, bombs, chains, Pro Mode, multiplayer, headset-only behavior, custom-model switching and physical cuts remain open. For regression testing compare Default at 75% and 100% in separate compatible songs, switch to a custom model, then disable the mod. Check that repeated spawns stay the same size and compare cut boundaries. No game binaries or private assets are included in Git.

## Installed SHA-256

- CustomNotes.dll `48e0a0164803b52e6803ff648753db9b9c7f62f086d95fb3f8c39820f21cad30`
- QosmeticsBridge.dll `56baa53e5e81c5cf81cdaae641c633a955c83e2c871bf2a86102a15564abb4f0`
