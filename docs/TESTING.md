# Testing

Run `python -m pytest tests` for synthetic, redistributable regression fixtures covering CRC validation, map allowlists, preservation of originals, corruption rejection, content-addressed keys, library manifest preservation and safe installation/rollback. Generate real coverage with `coverage run --branch --source=bsmac_converter -m pytest tests` and `coverage report`.

CI runs synthetic safety tests and schema/registry validation. It cannot reconstruct private game assets or the proprietary backend. Legacy integration, Metal compilation, managed-reference builds, runtime startup, shader appearance, audio reactivity and headset gameplay require the local environment. Record these separately; missing runtime evidence is not a pass.

Initial targets for changed testable business logic are 80% line and 70% branch coverage. Overall source coverage includes uninstrumented backend-dependent legacy conversion. Do not substitute its percentage for changed-code coverage. Narrow tested-module reports and integration counts must be labeled with their exact scope.

Native test procedure: preserve hashes and backups; stop the game; install only validated staged files; sign and verify; launch the same instance; inspect new logs; test `you — Swifter` then `One of These Mornings`, each from a clean session if a prior abort leaked bundles. Confirm the bridge's success message separately from successful level initialization. For AudioLink verify provider creation, live audio sample input, CustomRenderTexture updates and visible reactive effects. For CustomWalls test all built-in walls, including procedural particle instancing. Test working mods for regressions. Never infer headset appearance from successful bundling.

## Metal rendering and PC mods

- Run `dotnet run --project tests/managed-checks -c Release` for geometry limits, indexed triangles, the BSML toggle bindings, the menu lifecycle and 64 preference combinations using in-memory Unity/BSML doubles.
- Run `python -m pytest -q tests`. The PC worker isolation test disables site packages. Windows-only process and restore cases run on the Windows runner along with `tests/windows-plugins.ps1`. Its mock DLLs stay in a disposable game folder.
- Use the [Metal rendering procedure](metal-rendering.md) for actual local derivatives, linkage at two sample counts and offscreen pixel checks. Keep GPU sources, private logs, game files and cache receipts outside Git. Separate menu harness evidence from a real in-game settings check.
- The Metal test draws the distant shell over a bright clear color with a short camera range. Check the flower lighting, backlit lines, mirror counts, both drop blur passes, foreground depth and dim mountain output in the relevant variants. The three-corner grass fixture rotates corner order and exercises mismatched size constants. The managed fixtures validate the two grass domains separately. Use `BSMAC_GEOMETRY_TEST_INPUTS` only with local, private input packets.
- For a selective upgrade, dry-run first. Preserve the previous index and compare every unselected row after installation. Check the rollback receipt against copies, verify the app signature and rerun the installed Metal checks. Offscreen passes cannot establish the exact pose, camera clear color, HUD visibility or frame timing in play.
