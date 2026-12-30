# Multiplayer cosmetics and desktop keyboard

Multiplayer Cosmetics targets the PC build of Beat Saber 1.40.8 on Windows and in MoltenVR. It adds renderers only to the local client's representations of other players. It sends no cosmetic data to the server.

- Sabers use mesh renderers from the local CustomSabersLite selection when the local model is present. Gameplay tracking and stock trails remain managed by the game.
- Colored remote blocks use the selected CustomNotes arrow or dot mesh for their color. Bombs use the selected pack when available. Slider-specific substitutions remain separate.
- Remote walls use the selected CustomWalls material, optional overlay and optional replacement mesh. The original wall is restored when its gameplay object returns to the pool. Custom wall shaders may differ from stock clipping and effects.
- While the game window has desktop focus and its keyboard is open, normal characters and Backspace go to the most recently enabled supported keyboard. Use the existing VR buttons to submit or cancel. Built-in keyboards and BSML modal keyboards have separate input adapters. No OS-wide keyboard access is used.

## Physical keyboard and shortcuts (0.3.3)

Leave **Mod Settings → Multiplayer Cosmetics → Physical keyboard** on to type in search. The setting is independent of the remote cosmetics switches. With a supported in-game keyboard open, typing `RPG` should enter all three letters without reloading songs or switching FPFC. Close the keyboard to use shortcuts again. When two keyboards overlap, the most recently opened active keyboard owns input until it closes. Losing window focus, disabling physical typing or disabling the plug-in releases the guard.

`DesktopKeyboard.Current` selects the same live target for shortcut checks and text delivery, including checks before the first frame update. On the built-in keyboards, the active editor must be connected to the text event. A disabled or non-interactable editor releases shortcuts. The bridge reads the current receiver each time so switching fields on a shared keyboard takes effect immediately.

BSML requires a shown modal and active text label. Dismissing the modal or detaching a built-in field releases shortcuts even while the closing animation runs, unless another active keyboard still owns input. ChatPlex keeps its own text handler and explicitly signals show and close. A selected menu button or a hidden keyboard alone cannot start capture.

`KeyboardShortcuts.cs` filters the managed Unity keyboard queries used by the installed shortcut handlers. It covers press, hold and release by key code or name, and the Input System button flags on keyboard devices. It preserves mouse, joystick and VR buttons, the original text stream and Backspace. On Windows the bridge detects the Backspace transition from the raw current and previous button values. The guard keeps no history of typed keys and never changes other mods' bindings. A plug-in reading raw device events or implementing its own native input outside these queries can still observe input. System shortcuts are outside its scope.

See the [shortcut test report](reports/DESKTOP_KEYBOARD_SHORTCUTS.md) for checked bindings, the Mac installation receipt and live verification steps.

## Installation and verification

With Beat Saber closed, run `bash scripts/install-multiplayer-cosmetics.sh`. Use `--stage` to build and generate the install plan without modifying the game. The installer signs the app and prints a rollback receipt. See [BeatTogether rollback](features-beattogether.md) for rollback and re-signing.

The plugin compiled against the installed 1.40.8 assemblies. Multiplayer appearance, keyboard focus, and behavior during pooling and scene changes still need an in-game check. Verify with a remote player and a map with walls and both arrow and dot blocks. For keyboard input, pick an in-game search field, focus the game window on the Mac, type a few characters, press Backspace, and submit with the in-game keyboard.

The first installed build was skipped by BSIPA because its embedded manifest and entry-point namespaces differed. The installer now checks the compiled entry point before applying it. A successful startup logs `Multiplayer Cosmetics startup completed.`

Remote arrow and dot blocks use the same 0.4 baseline and note-size setting as CustomNotes and inherit the remote note's visual transform. They use the active note color and the model's color intensity, honoring renderers marked to keep their original color. The cloned visual hierarchy retains Unity Animator and Animation components. Gameplay scripts and physics components are stripped from the clone, so script-driven effects may differ. Runtime size, tint, rotation, and animation are pending a headset retest.

Remote saber meshes use the remote player's left and right note palette from their gameplay color manager. The plugin applies renderer-local overrides only to material slots CustomSabersLite designates as colorable. It retains the selected model and fixed-color details. In-game comparison against a player with a different palette remains pending.

Use **Mod Settings → Multiplayer Cosmetics**. The master **Remote cosmetics** switch keeps the four saved choices intact. **Remote blocks**, **Remote bombs**, **Remote sabers** and **Remote walls** each control just their own category. Physical keyboard input can be disabled independently. On Windows the bridge receives focused keyboard input through Unity Input System, with legacy input available when Unity exposes no current keyboard device.

For Windows PCVR 1.40.8, install BSIPA and Beat Saber Markup Language 1.12.5 or a compatible version. Replace `Plugins/MultiplayerCosmetics.dll` next to `Beat Saber.exe`. Keep the matching cosmetics mods for the models you want to use. CustomSabersLite is now captured at its own initialization hook as well as the game container hook. Windows playback and settings persistence still need a live retest.

Version 0.3.1 waits for the main menu before registering settings and reattaches the menu on scene changes. Earlier builds could hit a BSML initialization error before the menu appeared. Toggling a category routes refreshes to the active remote objects of that kind and restores their stock visual when disabled. Pooled objects recheck their choice on initialization. A late CustomSabersLite model can be resolved under the correct local hand. The game retains its own colliders, tracking, scoring and personal models. A remote bomb uses the selected CustomNotes pack's bomb prefab when available and retains its authored colors. Packs without a bomb model retain the stock bomb.

See [Windows setup](windows-plugins.md) for verified staging and the installer.
