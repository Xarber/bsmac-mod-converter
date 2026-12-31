# Noodle Extensions note timing

T85–T87 · 31 December 2026 · testing · `ee8dcce`

## What the player saw

The three reports concern Beat Saber 1.40.8 in MoltenVR with Noodle Extensions 1.7.18, Heck 1.7.14 and CustomJSONData 2.6.8. The player had selected Static with a fixed 0.60 s approach. JDFixer and Zen mode were off. The maps loaded at normal speed. The note counts and object properties below came from the local difficulty files. The play results are aggregate observations from local logs and replays.

| Map and difficulty | Object data | Static observation before the fix | Dynamic result after the player switched |
| --- | --- | --- | --- |
| WHY'S THIS DEALER? · 51058 · Standard Expert+ | 870 notes, speed 18, offset −0.5 beats | Graph present. Two runs had zero score and no playable notes reported. | Clear with 806 good cuts, 14 bad cuts and 50 misses. |
| Celeste First Steps · 44750 · Lawless Expert+ | 591 notes, speed 16, offset 0 | All 143 recorded events in the sample were misses. | 23 good cuts in 23 events in a short sample. |
| LAND OF FIRE [FITBEAT] · 5112d · Standard Expert+ | 497 notes, speeds 16 and 18, offset 0 | 48 misses in 48 events in the sample. | 21 good cuts, one bad cut and two misses in 24 events. |

The Dynamic results came from the existing mod before installing the Static correction. The user confirmed the maps worked. Their change to **Player Options → Note Jump Duration Type → Dynamic** is preserved. No game settings, chart data, playback rate, score filters or replay files were edited.

## Cause and change

The scheduler and pooled movement provider both read an optional object offset in beats as if it were the selected duration in seconds. A negative half-second combined with the 0.5 s movement phase left the scheduler no useful lead time. A zero value produced zero travel distance and non-finite gravity. This explains why one map could have no callbacks while others showed misplaced notes and immediate misses. It also explains why the apparent speed on Land of Fire changed without changing its authored note jump speeds.

[AssemblyTool](../../implementation/tools/AssemblyTool/NoodleJumpDuration.cs) checks the version, fields, branch shapes and assignments before editing. In Static mode `SpawnDataManager.GetJumpDuration` reads the selected player value. `NoodleMovementDataProvider.InitObject` takes the same value from its initialization cache for full and half durations. The full jump is twice the selected approach time. At 0.60 s the calculated distances are 19.2 m at speed 16 and 21.6 m at speed 18. Dynamic still applies beat offsets. The patch leaves map-specific speeds, collision, scoring and the Vivify rendering pipeline alone.

## Verification

- The [isolated Mono fixture](../../tests/managed-noodle/JumpDuration.cs) runs the actual scheduling and movement methods with synthetic inputs, including zero, positive, negative and absent overrides, a reused provider and a simulated 90 Hz update loop. It does not submit scores.
- The previous build failed 15 of 28 cases. All 28 passed on each of two staged builds, one prepared from the installed copy and one from an upstream backup. All 440 method bodies matched between these two outputs. Only the two expected methods changed from the installed version.
- The [installed copy](DESKTOP_MOD_UPDATE.md) passed all 28 cases again in isolated Mono. The installation did not change the player's Dynamic setting.
- Recheck with `scripts/check-noodle-jump.sh "/path/to/Beat Saber.app" "/path/to/NoodleExtensions.dll"`. A live Static play with controller contact still needs a player-started session. Leave Dynamic selected unless deliberately comparing the two modes. Back up the current plug-in through the checked [installation procedure](../REPLICATE_INSTALLATION.md) before replacement.
