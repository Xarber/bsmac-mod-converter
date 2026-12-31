// SPDX-License-Identifier: AGPL-3.0-only
// Local integration fixture. All chart objects are synthetic. Load the selected
// plug-in in a separate Mono process, without a Unity scene or a game launch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using CustomJSONData.CustomBeatmap;
using Heck.Deserialize;
using UnityEngine;
using Mode = BeatmapObjectSpawnMovementData.NoteJumpValueType;

internal static class JumpDuration {
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Assembly Mod = Assembly.LoadFrom(Environment.GetEnvironmentVariable("NOODLE_TEST_ASSEMBLY"));
    static Type ModType(string name) => Mod.GetType("NoodleExtensions." + name, true);
    static object Make(Type type, params object[] args) => Activator.CreateInstance(type, Instance, null, args, null);

    // Supply already deserialized timing fields. Parsing rotations and building the
    // scene normally require Unity native functions unavailable in standalone Mono.
    static IObjectCustomData Timing(float? speed, float? beats) {
        var type = ModType("NoodleObjectData");
        var data = FormatterServices.GetUninitializedObject(type);
        type.GetField("<Njs>k__BackingField", Instance).SetValue(data, speed);
        type.GetField("<SpawnOffset>k__BackingField", Instance).SetValue(data, beats);
        return (IObjectCustomData)data;
    }

    static void Check(float actual, float expected, string label, float tolerance = 0.0001f) {
        if (!(Math.Abs(actual - expected) <= tolerance))
            throw new InvalidDataException($"{label}: got {actual}, expected {expected}");
    }

    static void Run(Mode mode, float setting, float bpm, float baseSpeed, float? overrideSpeed,
                    float? beats, float expectedHalf) {
        var config = new BeatmapObjectSpawnController.InitData(bpm, 4, baseSpeed, mode, setting);
        var movement = new BeatmapObjectSpawnMovementData();
        using var original = new VariableMovementDataProvider(null, null);
        original.Init(movement.startHalfJumpDurationInBeats, movement.maxHalfJumpDistance,
                      baseSpeed, 0, bpm, mode, setting, movement.centerPos, Vector3.forward);
        var ready = ModType("HarmonyPatches.SmallFixes.InitializedSpawnMovementData");
        var holder = FormatterServices.GetUninitializedObject(ready);
        ready.GetField("<MovementData>k__BackingField", Instance).SetValue(holder, movement);

        var objects = new Dictionary<BeatmapObjectData, IObjectCustomData>();
        var context = Make(typeof(DeserializedData), null, null, objects);
        var scheduler = Make(ModType("Managers.SpawnDataManager"), holder, config, original, context);
        var provider = (IVariableMovementDataProvider)Make(ModType("Managers.NoodleMovementDataProvider"),
            original, config, holder, context);
        var init = provider.GetType().GetMethod("InitObject", Instance);
        var note = NoteData.CreateBasicNoteData(3, 3 * bpm / 60, 0, 1, (NoteLineLayer)0, (ColorType)0, (NoteCutDirection)0);
        objects.Add(note, Timing(overrideSpeed, beats));
        var map = new CustomBeatmapData(4, new CustomData(), new CustomData(), new CustomData(), new Version(3, 3, 0));
        CustomBeatmapData.AddBeatmapObjectData(map, note);
        using var callbacks = (IDisposable)Make(ModType("Managers.NoodleObjectsCallbacksManager"),
            new BeatmapCallbacksController.InitData(map, 0, false), scheduler, context, null);
        float now = 0, dispatched = -1;
        int count = 0;
        BeatmapDataCallback<NoteData> onNote = n => { count++; dispatched = now; };
        callbacks.GetType().GetMethod("AddBeatmapCallback", Instance).MakeGenericMethod(typeof(NoteData))
            .Invoke(callbacks, new object[]{0f, onNote});
        var update = callbacks.GetType().GetMethod("ManualUpdate", Instance);
        for (int tick = 0; tick <= 360; tick++) {
            now = tick / 90f;
            update.Invoke(callbacks, new object[]{now});
        }
        Check(count, 1, "callbacks");
        float lead = expectedHalf + 0.5f;
        Check(dispatched, note.time - lead, "callback time", 1f / 90f + 0.0001f);

        init.Invoke(provider, new object[]{note});
        float speed = overrideSpeed ?? baseSpeed;
        Check(provider.spawnAheadTime, lead, "movement lead");
        Check(provider.halfJumpDuration, expectedHalf, "approach");
        Check(provider.jumpDuration, 2 * expectedHalf, "duration");
        Check(provider.noteJumpSpeed, speed, "speed");
        Check(provider.jumpDistance, 2 * expectedHalf * speed, "distance");
        Check(provider.CalculateCurrentNoteJumpGravity(1), 2 / (expectedHalf * expectedHalf), "gravity");
        if (beats.HasValue || overrideSpeed.HasValue) {
            Check(provider.moveEndPosition.z, movement.centerPos.z + expectedHalf * speed, "approach start");
            Check(provider.jumpEndPosition.z, movement.centerPos.z - expectedHalf * speed, "approach end");
        }

        // Reuse the same provider with a plain object. No override may leak.
        var next = NoteData.CreateBombNoteData(5, 5 * bpm / 60, 0, 0, (NoteLineLayer)0);
        objects.Add(next, Timing(null, null));
        init.Invoke(provider, new object[]{next});
        Check(provider.spawnAheadTime, original.spawnAheadTime, "pool lead");
        Check(provider.jumpDuration, original.jumpDuration, "pool duration");
        Check(provider.jumpDistance, original.jumpDistance, "pool distance");
        Check(provider.noteJumpSpeed, baseSpeed, "pool speed");
    }

    static int Main() {
        int passed = 0, failed = 0;
        void Test(Mode mode, float value, float bpm, float speed, float? local, float? beats, float expected) {
            try {
                Run(mode, value, bpm, speed, local, beats, expected);
                passed++;
            } catch (Exception e) {
                Console.Error.WriteLine($"{mode} {value}s/value, BPM {bpm}, NJS {speed}/{local}, offset {beats}: {e.GetBaseException().Message}");
                failed++;
            }
        }
        foreach (float seconds in new[]{0.4f, 0.6f, 0.75f}) {
            Test(Mode.JumpDuration, seconds, 140, 18, 18, -0.5f, seconds);
            Test(Mode.JumpDuration, seconds, 180, 16, 16, 0, seconds);
            Test(Mode.JumpDuration, seconds, 150, 16, 16, 0, seconds);
            Test(Mode.JumpDuration, seconds, 150, 16, 18, 0, seconds);
            Test(Mode.JumpDuration, seconds, 120, 14, null, 1.25f, seconds);
            Test(Mode.JumpDuration, seconds, 120, 14, 17, null, seconds);
            Test(Mode.JumpDuration, seconds, 120, 14, null, null, seconds);
        }
        Test(Mode.BeatOffset, -0.5f, 140, 18, 18, -0.5f, 1.5f * 60 / 140);
        Test(Mode.BeatOffset, 0, 180, 16, 16, 0, 2f / 3);
        Test(Mode.BeatOffset, 0, 150, 16, 16, 0, 0.8f);
        Test(Mode.BeatOffset, 0, 150, 16, 18, 0, 0.8f);
        Test(Mode.BeatOffset, -0.25f, 120, 14, null, 1.25f, 1.625f);
        Test(Mode.BeatOffset, -0.25f, 120, 14, 20, null, 0.375f);
        Test(Mode.BeatOffset, -0.25f, 120, 14, null, null, 0.875f);
        Console.WriteLine($"Noodle jump checks: {passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
