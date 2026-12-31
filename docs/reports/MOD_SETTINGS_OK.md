# Mod Settings OK and Player Backup

2026-12-31 · T90 · macOS, Beat Saber 1.40.8, BSIPA 4.3.6 and BSML 1.12.5

## Diagnosis and fix

The user reported that **Settings → Mod Settings → OK** highlighted but the screen stayed open. The game log showed the click reached the OK handler. It sent the apply event to all loaded pages. In Player Backup 0.1.0, BSML selected a private integer field named `frequency` ahead of the explicitly named string property `Frequency`. A dropdown then tried to assign its label to the integer, throwing `ArgumentException` and preventing the normal menu restart. This happened even on an untouched page.

[Player Backup](../../implementation/tools/PlayerBackup/Plugin.cs) 0.1.1 uses BSML field opt-in on its own settings host. BSML can still find the annotated property, other named settings and actions. The [schedule code](../../implementation/tools/PlayerBackup/Schedule.cs) still converts labels to indices and retains the existing file format. No change to global OK handling, the input system, BSML, account operations or backup formats is needed.

## Verification method

The [local fixture](../../tests/managed-settings/Apply.cs) runs inside the supplied Mono runtime using the real BSML parser and dropdown apply methods. It reads the embedded settings view, verifies bindings and wires the apply event without drawing a Unity scene. It uses a temporary profile, rejects any unexpected schedule path before writing and avoids authentication and job startup. The original 0.1.0 DLL reproduced the string-to-integer exception on the first apply. See [Testing](../TESTING.md) for reproduction.

A live interaction check requires a user-started game. Press **OK** from another mod's page without editing anything. The menu should reload normally. Open **Mod Settings** again, confirm the saved automatic backup choices, and press **OK** from Player Backup. There should be no type conversion exception on either path. No backup or restore is necessary.
