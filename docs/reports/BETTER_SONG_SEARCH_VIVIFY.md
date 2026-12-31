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
- Only the two expected initializers changed among 557 methods. See the [installation report](DESKTOP_MOD_UPDATE.md) for the receipt and recovery. The player subsequently confirmed 177 results with the Vivify option selected in game.
- Use `scripts/check-managed-fixture.sh requirements "/path/to/Beat Saber.app" "/path/to/BetterSongSearch.dll"` with a local catalog containing Vivify.
- The fresh compatibility script includes the edit when Better Song Search is present. Use `AssemblyTool bss-vivify input.dll output.dll` on an unmodified 0.8.1 copy only. Unsupported or previously extended inputs are rejected. Install with a hash-checked plan and retain its rollback receipt. Updating the upstream mod can replace the patch. Check the new version for native Vivify support before adapting the edit.

## Why the totals differed on 2026-12-31

The [first](https://api.beatleader.com/maps?mapRequirements=256&count=100&page=1) and [second](https://api.beatleader.com/maps?mapRequirements=256&count=100&page=2) BeatLeader results pages contained **182 map versions**. Better Song Search found **177 songs** with 394 qualifying difficulties. The local SongDetailsCache snapshot was generated at 2026-12-30 20:43:36 UTC. Its stored ETag matched the [published catalog](https://raw.githubusercontent.com/kinsi55/BeatSaberScrappedData/master/songDetails2_v3.gz) during the comparison. Live totals can change.

1. Group BeatLeader versions by base BeatSaver ID. Credits (`4f0a9`) and 3 BIG SHOTS FROM [KITCHEN GUN] (`43a4a`) had two distinct hashes each. That left **180 IDs**.
2. Compare with all local IDs before applying any requirement filter. Four were missing from the catalog. [Flower In A Hurricane](https://api.beatsaver.com/maps/id/56d7e) arrived after generation. [FLOW](https://api.beatsaver.com/maps/id/54ea4) carried the automapper flag, though the reason for its exclusion is unconfirmed. BeatSaver returned 404 for [53132](https://api.beatsaver.com/maps/id/53132) and [Mangos](https://api.beatsaver.com/maps/id/465fa). That left **176 IDs**. Each had a matching version hash and Vivify flag locally.
3. Compare in the other direction. [Wasteland](https://api.beatsaver.com/maps/id/4589a) carried Vivify in BeatSaver and the local catalog. Its [BeatLeader record](https://api.beatleader.com/maps?search=4589a&count=10) had the same hash and a requirement mask of 6, without BeatLeader's Vivify bit of 256. That added **one local match**.

The calculation is **182 − 2 − 4 + 1 = 177**. SongDetailsCache uses bit 16 for Vivify. The installed filter matched every flagged song in that snapshot. No catalog, preset, requirement flag or song was changed for this comparison.
