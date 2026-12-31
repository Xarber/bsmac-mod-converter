// SPDX-License-Identifier: AGPL-3.0-only
using Mono.Cecil;
using Mono.Cecil.Cil;

// Object offsets are beats. In Static mode only the player's JumpDuration
// value is in seconds. Use it for both scheduling and pooled movement.
internal static class NoodleJumpDuration {
    const string Init = "BeatmapObjectSpawnController/InitData";
    const string Mode = "BeatmapObjectSpawnMovementData/NoteJumpValueType";

    static bool Field(Instruction i, string owner, string name, string type) =>
        i.Operand is FieldReference f && f.DeclaringType.FullName == owner &&
        f.Name == name && f.FieldType.FullName == type;

    static Instruction[] FixedPath(MethodDefinition method, params Code[] shape) {
        // The pinned build compares against NoteJumpValueType.JumpDuration (2).
        var code = method.Body.Instructions;
        var gate = code.Single(i => i.OpCode == OpCodes.Bne_Un_S && i.Previous?.OpCode == OpCodes.Ldc_I4_2);
        var path = code.Skip(code.IndexOf(gate) + 1).Take(shape.Length).ToArray();
        if (method.IsStatic || method.Body.HasExceptionHandlers ||
            !path.Select(i => i.OpCode.Code).SequenceEqual(shape) ||
            !code.Any(i => i.Operand is MethodReference m && m.Name == "CalculateHalfJumpDurationInBeats"))
            throw new InvalidOperationException("Unexpected or patched Noodle jump calculation in " + method.Name);
        return path;
    }

    static void LoadSetting(MethodDefinition method, Instruction local, params FieldReference[] fields) {
        // Retain the original branch targets and leave one float on the stack.
        var il = method.Body.GetILProcessor();
        local.OpCode = OpCodes.Ldarg_0;
        foreach (var field in fields) {
            var load = il.Create(OpCodes.Ldfld, field);
            il.InsertAfter(local, load);
            local = load;
        }
    }

    internal static void Apply(AssemblyDefinition asm) {
        if (asm.Name.Name != "NoodleExtensions" || asm.Name.Version != new Version(1, 7, 18, 0))
            throw new InvalidOperationException("Expected NoodleExtensions 1.7.18");

        var scheduler = asm.MainModule.GetType("NoodleExtensions.Managers.SpawnDataManager");
        var spawn = scheduler.Methods.Single(m => m.Name == "GetJumpDuration" && m.Parameters.Count == 2);
        var init = scheduler.Fields.Single(f => f.Name == "_initData" && f.FieldType.FullName == Init);
        var value = spawn.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldfld &&
            Field(i, Init, "noteJumpValue", "System.Single"));
        var duration = FixedPath(spawn, Code.Ldloc_1, Code.Ldc_R4, Code.Mul, Code.Ret);
        var spawnGate = duration[0].Previous;
        var mode = spawnGate.Previous.Previous;
        if (!Field(mode, Init, "noteJumpValueType", Mode) || mode.Previous.Operand != init ||
            duration[1].Operand is not 2f || spawnGate.Operand != duration[^1].Next)
            throw new InvalidOperationException("Unexpected Noodle spawn duration");

        var provider = asm.MainModule.GetType("NoodleExtensions.Managers.NoodleMovementDataProvider");
        var move = provider.Methods.Single(m => m.Name == "InitObject" && m.Parameters.Count == 1);
        // Despite its name, this field caches the same InitData value for both modes.
        var cache = provider.Fields.Single(f => f.Name == "_noteJumpStartBeatOffset" && f.FieldType.MetadataType == MetadataType.Single);
        var store = provider.Methods.Single(m => m.IsConstructor && !m.IsStatic).Body.Instructions
            .Single(i => i.OpCode == OpCodes.Stfld && i.Operand == cache);
        var selector = move.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldfld &&
            Field(i, provider.FullName, "_noteJumpValueType", Mode));
        var motion = FixedPath(move,
            Code.Ldarg_0, Code.Ldloc_2, Code.Ldc_R4, Code.Mul, Code.Newobj, Code.Stfld,
            Code.Ldarg_0, Code.Ldloc_2, Code.Newobj, Code.Stfld, Code.Br_S);
        var movementGate = motion[0].Previous;
        var modeLocal = movementGate.Previous.Previous;
        const string optional = "System.Nullable`1<System.Single>";
        if (store.Previous.OpCode != OpCodes.Ldfld || !Field(store.Previous, Init, "noteJumpValue", "System.Single") ||
            selector.Next.OpCode != OpCodes.Stloc_S || modeLocal.OpCode != OpCodes.Ldloc_S ||
            selector.Next.Operand != modeLocal.Operand || motion[2].Operand is not 2f ||
            !Field(motion[5], provider.FullName, "_jumpDurationOverride", optional) ||
            !Field(motion[9], provider.FullName, "_halfJumpDurationOverride", optional) ||
            motion[^1].Operand != movementGate.Operand)
            throw new InvalidOperationException("Unexpected Noodle movement duration");

        LoadSetting(spawn, duration[0], init, (FieldReference)value.Operand);
        LoadSetting(move, motion[1], cache);
        LoadSetting(move, motion[7], cache);
    }
}
