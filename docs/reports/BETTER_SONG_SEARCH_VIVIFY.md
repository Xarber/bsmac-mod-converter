# Vivify in Better Song Search

T88 · 31 December 2026 · Beat Saber 1.40.8 for macOS · `f4b8088`

## Behavior

Open **Better Song Search → Filters → Requirement → Vivify**. The choice follows Cinema. Any clears the restriction. Each difficulty must carry the Vivify flag and meet the other active filters. A map with only some Vivify difficulties can therefore disappear when a different difficulty or characteristic is selected.

[The compatibility edit](../../implementation/tools/AssemblyTool/VivifyFilter.cs) targets Better Song Search 0.8.1. Its existing BSML dropdown binds to `FilterOptions.modOptions`. The existing difficulty predicate checks a bit mask from `FilterView`. The edit appends one choice and extends that mask lookup to five entries. The ranking lookup is separate. Older choices keep their existing order and preset strings.

SongDetailsCache 1.4.0 retains the 16 flag from catalog format 3 even though its enum lacks a name for it. The on-disk snapshot used here held 209,667 difficulties, including 394 carrying that bit. Results depend on the catalog date and metadata. Newly uploaded maps and missing or stale tags can affect search. Search does not download assets or make a conversion request.

## Checks and update path

- The original assembly reproduced the missing choice after reading all 394 tagged rows. The [check](../../tests/managed-search/Requirements.cs) uses the installed catalog parser, reads the dropdown and calls the real filter without starting Unity.
- The staged and installed copies each matched all 209,667 difficulty flags. Vivify selected 394 difficulties across 177 songs. All 192 combinations of six choices and 32 masks passed. Each choice survived a preset round trip. The default remained Any and all four ranking choices remained available.
- A second check compared the catalog with 58 local chart sets in format 2.x containing a Windows bundle. Chart hashes matched. All 204 difficulty requirements agreed with the filter, including 19 charts mixing Vivify and ordinary difficulties. For example, Hush matched on Standard and Lightshow and was excluded on Lawless.
- Only the two expected initializers changed among 557 methods. See the [installation report](DESKTOP_MOD_UPDATE.md) for the receipt and recovery. The player chose to leave the game closed, so the visible dropdown still awaits a live check.
- Use `scripts/check-managed-fixture.sh requirements "/path/to/Beat Saber.app" "/path/to/BetterSongSearch.dll"` with a local catalog containing Vivify.
- The fresh compatibility script includes the edit when Better Song Search is present. Use `AssemblyTool bss-vivify input.dll output.dll` on an unmodified 0.8.1 copy only. Unsupported or previously extended inputs are rejected. Install with a hash-checked plan and retain its rollback receipt. Updating the upstream mod can replace the patch. Check the new version for native Vivify support before adapting the edit.
