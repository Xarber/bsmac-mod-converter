# Physical Keyboard and the December gameplay update

T85–T89 · 31 December 2026 · Beat Saber 1.40.8 on Apple Silicon · testing

## What changed

Physical typing used to ship inside Multiplayer Cosmetics 0.3.3. That placed the keyboard switch beside the remote player settings. The split in `49bef92` gives [Physical Keyboard](../features-physical-keyboard.md) its own BSIPA identity, settings page, input hooks, configuration and installer. [Multiplayer Cosmetics](../features-multiplayer-cosmetics.md) retains its master switch and four object switches. Both compile the same settings registration helper into their own DLL. Either can run by itself.

Open **Mod Settings → Physical Keyboard → Enable physical keyboard** to change desktop typing. The saved switch was on at shutdown. The standalone config did not exist during installation. On first initialization, Physical Keyboard copies the old boolean if available. An existing standalone setting always wins. The installer leaves the user's settings alone.

The same installation included the [Vivify search requirement](BETTER_SONG_SEARCH_VIVIFY.md) and [Static note timing correction](NOODLE_JUMP_TIMING.md). The earlier [Vivify worker update](VIVIFY_VARIANT_PAIRING.md) was a separate operation outside the app.

## What was checked

- Built the two plug-ins and AssemblyTool using the local .NET SDK 11.0.100 and installed game references. Checked all four installed BSIPA entry points. Inspected both settings resources and their bindings. Five belong to cosmetics and one belongs to the keyboard. Neither assembly references the other.
- The [managed checks](../../tests/managed-checks) exercised registration, recreation and removal with synthetic menus, 64 switch combinations, editing and shortcut behavior. The [local fixture runner](../../scripts/check-managed-fixture.sh) checked keyboard metadata and seven preference cases in disposable files, including disabled legacy settings and an established standalone preference.
- A separate Mono process exercised the installed assemblies with simulated input. All nine shortcut guards and five keyboard lifecycle hooks attached. The 22 focus cases covered window focus, detached editors, field changes, nested targets, dismissal and disabled input. Typing `RPG` left the reload and FPFC handlers idle. Shortcuts returned on dismissal. The expanded check covered 136 keyboard values, 187 pointer and joystick values, 26 named queries, press, hold and release, and keyboard, mouse and gamepad buttons. The [previous report](DESKTOP_KEYBOARD_SHORTCUTS.md) describes the original conflict and installed handlers.
- Staged each first-party installer separately. Each plan selected just its own DLL. Both outputs matched the combined installation across their identities, embedded resources and method bodies (56 keyboard and 110 cosmetics methods). The private Windows kit from `49bef92` passed its archive and checksum checks with four first-party DLLs and the shared settings source. The kit stayed local. PC gameplay remains untested.
- Both compatibility edits rejected repeated application, wrong versions, unexpected identities and unexpected field or initializer layouts. All twelve Better Song Search resources and the Noodle Extensions resource matched the original bytes. See the linked reports for the actual catalog and movement results.
- Python tests on macOS passed 76 cases and skipped seven Windows-specific cases. The focused evidence above covers `UADS-QA-001`, `UADS-SEC-001` `UADS-DATA-001` and `UADS-DATA-002` for this update. No managed coverage percentage or full-project compliance claim is implied.

## Local installation and recovery

The player requested a normal quit and immediate installation, with the game left closed. After confirming the process had exited, the installer checked the previous hashes, wrote the following files together and signed the app. A strict deep signature check passed. The rollback copies of all three replaced files and the four installed hashes matched the plan. All 339 protected inputs matched their pre-install hashes, including unrelated plug-ins, game libraries, top-level preference files, the catalog and sampled Vivify inputs. Dynamic remains selected.

| Installed file | Version or patch source | SHA-256 |
| --- | --- | --- |
| `PhysicalKeyboard.dll` | 1.0.0 · `49bef92` | `c4509bd37fe079c562b4273ca5619a58af3f07a9221e419ea8f8b3d24cf32538` |
| `MultiplayerCosmetics.dll` | 0.4.0 · `49bef92` | `72dbddda348f9d9157d123fb584cc62ecc61c35e5e8c1cd444f1f5be05466b1d` |
| `BetterSongSearch.dll` | 0.8.1 · `f4b8088` | `a8ab4d42e137c480c1ee45231a9dcfd29629413149cedcb3ac93edb49ba47dc0` |
| `NoodleExtensions.dll` | 1.7.18 · `ee8dcce` | `78d8862fe6d123fe0f181dcf0d3ed6058b03da3377733b2651d481393aa97aab` |

The private receipt is `Compatibility-Rollback/20261231T013115113318Z/receipt.json` alongside the app. A rehearsal on copies restored the three prior DLLs and removed only the newly added keyboard DLL. To recover this exact transaction, first use `mod_installer.require_closed()`, then `transaction.rollback(receipt)` from `bsmac_converter` with the trusted local receipt. Finish with `mod_installer.sign(app)` and verify the signature. Stop on any hash mismatch. Restoring this receipt also reverts the search and timing changes. It leaves the external worker, charts and user preferences in place.

## Remaining live checks

Beat Saber stayed closed after installation. The installed assemblies passed isolated checks. A later player-started session is needed to observe the new menu rows, first-launch preference import, actual typing and controller interaction in Unity, and live Static timing. See [testing](../TESTING.md) for the procedure. No game files, logs, catalogs, configurations or compiled plug-ins are included in Git.
