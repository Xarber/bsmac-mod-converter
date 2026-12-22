# Windows PCVR · Beat Saber 1.40.8

All three first-party BSIPA plug-ins target the same managed PC game assemblies on Windows and macOS. Leave the original Direct3D game, Vivify, native networking and asset loaders on Windows. The MoltenVR converters and patched Mac versions of third-party mods are Mac-only.

## Install from a checkout of testing

Close the game. Install the matching BSIPA 4.3.6 first. Multiplayer Cosmetics and Player Backup need BeatSaberMarkupLanguage 1.12.5. Native Avatar Renderer needs SiraUtil 3.2.1. Build from source using the .NET 11 SDK and a local 1.40.8 installation. Only Player Backup needs Python 3.12 with the Windows Python launcher.

Run in PowerShell from the checkout, substituting the folder containing Beat Saber.exe.

```powershell
.\scripts\install-windows.ps1 -GameDirectory 'D:\SteamLibrary\steamapps\common\Beat Saber'
```

Append `-Mods MultiplayerCosmetics,NativeAvatarRenderer` to install only the visual mods, or `-Mods PlayerBackup` for backup only. Use `-StageOnly` to verify the plug-ins without installing. Add `-ReplaceExisting` for an upgrade. A locally prepared kit with a checksum manifest uses prebuilt managed DLLs and needs no SDK. Only use a trusted kit. The manifest checks integrity, not authorship. Never copy proprietary game references.

- **Multiplayer Cosmetics** includes physical keyboard support. Use matching PC versions of CustomNotes, CustomSabersLite and CustomWalls for the desired models. Check that the selected remote cosmetics inherit the other player's palette, and that keyboard text and Backspace go only to a focused game keyboard.
- **Native Avatar Renderer** uses the saved BeatAvatar, controllers and headset poses. Configure a third-person camera that includes the avatar layer. It does not install a camera mod.
- **Player Backup** uses the current Unity save directory, game folder and `Beat Saber_Data/CustomLevels`. Its worker lives in `%LOCALAPPDATA%\Bsmac\player-sync` and stores a persistent session using Windows DPAPI for the current Windows user. It waits for the old PID and checks for a running game before applying a restore. Only a confirmed, successful restore can request a restart. Local snapshots and configuration are separate from the plug-ins.

Keep the installation receipt inside `Compatibility-Rollback`. With the game closed, compare each installed file to the receipt's SHA-256 before restoring its matching prior DLL or moving a newly added DLL out of Plugins. The receipt covers DLLs only. Leave existing saves, the Python runtime and account data in place.

## Validation

Windows CI runs synthetic snapshots, restore path checks, process waiting, a DPAPI round trip and a staged install with inert files. This is separate from tests against the local managed references and from Windows gameplay. Before release, test real sign-in, a reversible restore in an isolated profile, restart, the avatar camera and one multiplayer session on PCVR.
