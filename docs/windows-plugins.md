# Windows PCVR · Beat Saber 1.40.8

All four first-party BSIPA plug-ins target the same managed PC game assemblies on Windows and macOS. Leave the original Direct3D game, Vivify, native networking and asset loaders on Windows. The MoltenVR converters and patched Mac versions of third-party mods are Mac-only.

## Install from the PC kit or the testing checkout

Close the game. Install the matching BSIPA 4.3.6 first. Physical Keyboard, Multiplayer Cosmetics and Player Backup need BeatSaberMarkupLanguage 1.12.5. Native Avatar Renderer needs SiraUtil 3.2.1. For a prepared kit, extract the ZIP first. For a source checkout, use the .NET 11 SDK and a local 1.40.8 installation. Only Player Backup needs Python 3.12, available on PATH or via the Windows Python launcher. The kit includes a standard-library backup worker. It needs no shader dependencies or pip downloads.

Run in PowerShell from the extracted kit or checkout, substituting the folder containing Beat Saber.exe.

```powershell
.\scripts\install-windows.ps1 -GameDirectory 'D:\SteamLibrary\steamapps\common\Beat Saber'
```

Append `-Mods MultiplayerCosmetics,NativeAvatarRenderer` to install only the visual mods, or `-Mods PlayerBackup` for backup only. Use `-StageOnly` to verify the plug-ins without installing. Add `-ReplaceExisting` for an upgrade. A locally prepared kit with a checksum manifest uses prebuilt managed DLLs and needs no SDK. Only use a trusted kit. The manifest checks integrity, not authorship. Never copy proprietary game references.

- **Physical Keyboard** requires BSML and Harmony. Install it alone with `-Mods PhysicalKeyboard`, or upgrade both plug-ins together with `-Mods MultiplayerCosmetics,PhysicalKeyboard -ReplaceExisting` if you have the older combined version. It imports the prior keyboard toggle on first use. Check **Mod Settings → Physical Keyboard** and confirm typing and Backspace work in a focused search field. Shortcuts should return on dismissal.
- **Multiplayer Cosmetics** 0.4.0 handles remote cosmetics only. Use matching PC versions of CustomNotes, CustomSabersLite and CustomWalls for the desired models. Check that the selected remote cosmetics inherit the other player's palette.
- **Native Avatar Renderer** uses the saved BeatAvatar, controllers and headset poses. Configure a third-person camera that includes the avatar layer. It does not install a camera mod.
- **Player Backup** uses the current Unity save directory, game folder and `Beat Saber_Data/CustomLevels`. Its worker lives in `%LOCALAPPDATA%\Bsmac\player-sync` and stores a persistent session using Windows DPAPI for the current Windows user. It waits for the old PID and checks for a running game before applying a restore. Only a confirmed, successful restore can request a restart. Local snapshots and configuration are separate from the plug-ins.

Keep the installation receipt inside `Compatibility-Rollback`. With the game closed, compare each installed file to the receipt's SHA-256 before restoring its matching prior DLL or moving a newly added DLL out of Plugins. The receipt covers DLLs only. On worker upgrade the previous module folder is retained in %LOCALAPPDATA%\Bsmac\player-sync\previous-pc-… using the receipt folder name. If rolling that back too, preserve the current venv\Lib\site-packages\bsmac_converter folder before restoring the matching prior folder to that location. Leave existing saves, the Python runtime and account data in place.

## Reproduce the kit

Run `python scripts/package-windows.py "/path/to/Beat Saber" "/path/to/new-kit.zip"` at the corresponding commit. Local Mac users can point the first argument to the 1.40.8 Resources directory. The script builds AnyCPU managed plug-ins, checks their embedded manifest entry points, includes the matching first-party sources and license, and verifies the entire archive. The source checkout needs .NET 11 and Python 3.12. The kit contains no game assemblies, third-party plug-ins, settings, map data, shaders or account credentials. To build from the kit's sources, move its sha256.json aside and use the installer with `-StageOnly` against your own PC installation.

## Validation

Windows CI exercises synthetic snapshots, restore path checks, process waiting, a DPAPI round trip, a fixture menu and a disposable installation with inert DLLs and the real Python worker. This is separate from tests against the local managed references and from Windows gameplay. Before release, test real sign-in, a reversible restore in an isolated profile, restart, the avatar camera and one multiplayer session on PCVR.
