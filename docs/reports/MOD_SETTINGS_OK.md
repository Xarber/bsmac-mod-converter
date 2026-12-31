# Mod Settings OK and Player Backup

2026-12-31 · T90 · macOS, Beat Saber 1.40.8, BSIPA 4.3.6 and BSML 1.12.5

## Diagnosis and fix

The user reported that **Settings → Mod Settings → OK** highlighted but the screen stayed open. The game log showed the click reached the OK handler. It sent the apply event to all loaded pages. In Player Backup 0.1.0, BSML selected a private integer field named `frequency` ahead of the explicitly named string property `Frequency`. A dropdown then tried to assign its label to the integer, throwing `ArgumentException` and preventing the normal menu restart. This happened even on an untouched page.

[Player Backup](../../implementation/tools/PlayerBackup/Plugin.cs) 0.1.1 uses BSML field opt-in on its own settings host. BSML can still find the annotated property, other named settings and actions. The [schedule code](../../implementation/tools/PlayerBackup/Schedule.cs) still converts labels to indices and retains the existing file format. No change to global OK handling, the input system, BSML, account operations or backup formats is needed.

## Verification method

The [local fixture](../../tests/managed-settings/Apply.cs) runs inside the supplied Mono runtime using the real BSML parser and dropdown apply methods. It reads the embedded settings view, verifies bindings and wires the apply event without drawing a Unity scene. It uses a temporary profile, rejects any unexpected schedule path before writing and avoids authentication and job startup. The original 0.1.0 DLL reproduced the string-to-integer exception on the first apply. See [Testing](../TESTING.md) for reproduction.

A live interaction check requires a user-started game. Press **OK** from another mod's page without editing anything. The menu should reload normally. Open **Mod Settings** again, confirm the saved automatic backup choices, and press **OK** from Player Backup. There should be no type conversion exception on either path. No backup or restore is necessary.

## Results and recovery

The fix is commit `c0b0f00`. The current development source built without warnings and passed the local fixture. A comparison against the installed Mac plug-in found a later Windows worker revision (`87870d9`) that added one method and changed five. That binary was withheld. For this installation only, the two Player Backup changes from `c0b0f00` were applied to a disposable export of `a763d37`, which matches the installed source. The development branch retains its Windows support.

- Both local builds used .NET SDK 11.0.100 with the 1.40.8 references. The Mac candidate matched the original assembly identity, resource names and all 214 method bodies. Its host attribute and embedded manifest changed. The IPA entry point check passed.
- The original runtime selected `BSMLFieldValue.frequency` (Int32). The candidate and installed copy selected `BSMLPropertyValue.Frequency` (String). The unchanged page applied successfully. All 20 frequency and retention pairs, repeated applies, launch count retention and reset, and five category toggles passed. The fixture also checked the view's named actions and values. The actual schedule stayed byte-identical.
- Local tests passed on macOS with 76 Python passes and seven Windows-only skips. The managed suite passed keyboard, topology, menu lifecycle, routing and 64 switch combinations. Script syntax, manifest structure, tracked-source boundary and Git whitespace checks passed. The change to binding metadata has no new executable branches. The fixture verifies the runtime lookup directly. No percentage coverage is claimed for Unity.
- The game exited normally before installation. Only `Plugins/PlayerBackup.dll` was replaced. Strict deep signature verification passed after signing. The rollback copy matched the old digest. All 331 other checked assemblies, preferences and catalog/index files retained their digests through installation and isolated testing. The installer left the game closed.
- The player subsequently confirmed success in game. The new session loaded Player Backup 0.1.1 and registered its settings. The schedule was written in the expected three-number format at 02:06:32 UTC. The main menu initialized again at 02:06:34 UTC. The prior dropdown exception was absent from the Unity log. The game was closed again at the final check. This verifies the reported workflow. The 20-pair matrix was exercised in isolation.
- [Source quality on ad67b09](https://github.com/Xarber/bsmac-mod-converter/actions/runs/52883778297) passed the source, player-sync and Windows backup jobs. These are repository checks. The gameplay evidence above is for macOS.

| Player Backup | SHA-256 |
| --- | --- |
| Prior 0.1.0 | `82e496974f7aa01b7a0552f24a2548e4ad3188d601f95df7d40002a46f4df7cf` |
| Installed 0.1.1 | `718aa38ced665096a48fcf27078bf240a15788373975bce8a08af0ae12eda0d8` |

A disposable install and rollback restored the prior digest. To recover the installed copy, use the private `Compatibility-Rollback/20261231T020358151867Z/receipt.json` alongside the app. Call `mod_installer.require_closed()`, then `transaction.rollback(receipt)` and `mod_installer.sign(app)` using the local converter. Stop if a hash differs. Restoring 0.1.0 also restores the binding bug. No cloud worker or user data migration was performed.
