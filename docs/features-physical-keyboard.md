# Physical Keyboard 1.0.0

This standalone BSIPA mod adds desktop typing to Beat Saber 1.40.8 on MoltenVR and Windows. It works without Multiplayer Cosmetics. Open **Mod Settings → Physical Keyboard** to turn it on or off.

While the game window has desktop focus and its keyboard is open, normal characters and Backspace go to the most recently enabled supported keyboard. Use the existing VR buttons to submit or cancel. Built-in keyboards and BSML modal keyboards have separate input adapters. No OS-wide keyboard access is used.

## Focus and shortcuts

Leave **Mod Settings → Physical Keyboard → Enable physical keyboard** on to type in search. The setting is independent of the remote cosmetics switches. With a supported in-game keyboard open, typing `RPG` should enter all three letters without reloading songs or switching FPFC. Close the keyboard to use shortcuts again. When two keyboards overlap, the most recently opened active keyboard owns input until it closes. Losing window focus, disabling physical typing or disabling the plug-in releases the guard.

`DesktopKeyboard.Current` selects the same live target for shortcut checks and text delivery, including checks before the first frame update. On the built-in keyboards, the active editor must be connected to the text event. A disabled or non-interactable editor releases shortcuts. The bridge reads the current receiver each time so switching fields on a shared keyboard takes effect immediately.

BSML requires a shown modal and active text label. Dismissing the modal or detaching a built-in field releases shortcuts even while the closing animation runs, unless another active keyboard still owns input. ChatPlex keeps its own text handler and explicitly signals show and close. A selected menu button or a hidden keyboard alone cannot start capture.

`KeyboardShortcuts.cs` filters the managed Unity keyboard queries used by the installed shortcut handlers. It covers press, hold and release by key code or name, and the Input System button flags on keyboard devices. It preserves mouse, joystick and VR buttons, the original text stream and Backspace. On Windows the bridge detects the Backspace transition from the raw current and previous button values. The guard keeps no history of typed keys and never changes other mods' bindings. A plug-in reading raw device events or implementing its own native input outside these queries can still observe input. System shortcuts are outside its scope.

See the [standalone update report](reports/DESKTOP_MOD_UPDATE.md) for the current Mac installation receipt and checks. The [previous combined plug-in report](reports/DESKTOP_KEYBOARD_SHORTCUTS.md) covers the original shortcut conflict.

## Installation and migration

- With the game closed, use `bash scripts/install-physical-keyboard.sh` to install just this mod. Add `--stage` for a plan without installation. To upgrade a combined version, use `bash scripts/install-desktop-mods.sh MultiplayerCosmetics PhysicalKeyboard` once. The two plug-ins can be enabled or removed independently afterwards. [Windows instructions](windows-plugins.md) cover the corresponding PC kit.
- BSIPA loads `BsmacPhysicalKeyboard` before `BsmacMultiplayerCosmetics` when both are present. Only BSIPA and BSML are required plug-ins. Unity Input System, legacy input, game-provided JSON and Harmony use the local installation. If an enabled older assembly still includes the keyboard bridge, the separate bridge declines to attach so keystrokes are delivered once.
- Before creating `UserData/Physical Keyboard.json`, the new mod imports a boolean `DesktopTyping` from `UserData/Multiplayer Cosmetics.json` if available. The new `Enabled` value then belongs exclusively to Physical Keyboard. An existing standalone file takes priority. Fresh installs default to on. No typed characters are stored.
- [SettingsMenu.cs](../implementation/tools/Shared/SettingsMenu.cs) is compiled into both DLLs. Each owner registers its own BSML resource, refreshes the menu after returning from gameplay and removes its own row on shutdown. Physical Keyboard owns its Harmony patches and releases Windows text callbacks on disable. Neither plug-in references the other assembly.
- Installation uses the local reversible installer and prints a receipt. For a rollback to a combined version, restore both DLLs together using that receipt. The two versions have separate preferences. Keep a copy of the pre-upgrade preferences if reverting.
