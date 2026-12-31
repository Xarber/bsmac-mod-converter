// SPDX-License-Identifier: AGPL-3.0-only
using Mono.Cecil;
using Mono.Cecil.Cil;

// SongDetailsCache 1.4 passes through the fifth MapMods bit even though
// its enum has no name for it. Keep the existing BSML binding, difficulty
// predicate and string-based preset format.
internal static class VivifyFilter {
    static MethodDefinition Initializer(ModuleDefinition module, string type) =>
        module.GetType(type).Methods.Single(m => m.IsStatic && m.IsConstructor);

    static int Assignment(MethodDefinition method, string field) {
        var code = method.Body.Instructions;
        return code.IndexOf(code.Single(i => i.OpCode == OpCodes.Stsfld &&
            i.Operand is FieldDefinition f && f.Name == field && f.DeclaringType == method.DeclaringType));
    }

    internal static void Apply(AssemblyDefinition asm) {
        if (asm.Name.Name != "BetterSongSearch" || asm.Name.Version != new Version(0, 8, 1, 0))
            throw new InvalidOperationException("Expected BetterSongSearch 0.8.1");

        var options = Initializer(asm.MainModule, "BetterSongSearch.Configuration.FilterOptions");
        var code = options.Body.Instructions;
        int store = Assignment(options, "modOptions");
        string[] labels = { "Any", "Noodle Extensions", "Mapping Extensions", "Chroma", "Cinema" };
        int start = store - 3 * labels.Length;
        const string listType = "System.Collections.Generic.List`1<System.Object>";
        if (start < 1 || code[start - 1].OpCode != OpCodes.Newobj ||
            code[start - 1].Operand is not MethodReference ctor || ctor.DeclaringType.FullName != listType)
            throw new InvalidOperationException("Unexpected or already extended requirement list");
        for (int n = 0; n < labels.Length; n++) {
            int k = start + n * 3;
            if (code[k].OpCode != OpCodes.Dup || code[k+1].OpCode != OpCodes.Ldstr ||
                !Equals(code[k+1].Operand, labels[n]) || code[k+2].OpCode != OpCodes.Callvirt ||
                code[k+2].Operand is not MethodReference add || add.Name != "Add" ||
                add.DeclaringType.FullName != listType)
                throw new InvalidOperationException("Unexpected requirement at position " + n);
        }

        // There is a second Range(0, 4) for rankings. Anchor this one to the
        // MapMods dictionary and check both selectors before extending it.
        var view = Initializer(asm.MainModule, "BetterSongSearch.UI.FilterView");
        var init = view.Body.Instructions;
        int end = Assignment(view, "funnyMapThing");
        if (end < 10 || init[end - 10].OpCode != OpCodes.Ldc_I4_0 ||
            init[end - 9].OpCode != OpCodes.Ldc_I4_4 ||
            init[end - 8].Operand is not MethodReference range || range.Name != "Range" ||
            range.DeclaringType.FullName != "System.Linq.Enumerable" ||
            init[end - 6].Operand is not MethodDefinition key ||
            init[end - 3].Operand is not MethodDefinition bit ||
            init[end - 1].Operand is not MethodReference dictionary || dictionary.Name != "ToDictionary" ||
            bit.ReturnType.FullName != "SongDetailsCache.Structs.MapMods" ||
            !key.Body.Instructions.Select(i => i.OpCode.Code).SequenceEqual(new[] {
                Code.Ldsfld, Code.Ldarg_1, Code.Ldc_I4_1, Code.Add, Code.Callvirt, Code.Ret }) ||
            key.Body.Instructions[0].Operand != code[store].Operand ||
            !bit.Body.Instructions.Select(i => i.OpCode.Code).SequenceEqual(new[] {
                Code.Ldc_I4_1, Code.Ldarg_1, Code.Ldc_I4_S, Code.And, Code.Shl, Code.Ret }) ||
            bit.Body.Instructions[2].Operand is not (sbyte)31)
            throw new InvalidOperationException("Unexpected mod flag mapping");

        var il = options.Body.GetILProcessor();
        var target = code[store];
        var append = (MethodReference)target.Previous.Operand;
        il.InsertBefore(target, il.Create(OpCodes.Dup));
        il.InsertBefore(target, il.Create(OpCodes.Ldstr, "Vivify"));
        il.InsertBefore(target, il.Create(OpCodes.Callvirt, append));
        init[end - 9].OpCode = OpCodes.Ldc_I4_5;
    }
}
