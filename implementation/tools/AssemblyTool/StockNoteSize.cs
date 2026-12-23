// SPDX-License-Identifier: AGPL-3.0-only
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class StockNoteSize {
    internal static void Apply(AssemblyDefinition asm, AssemblyDefinition bridge) {
        if (asm.Name.Name != "CustomNotes" || asm.Name.Version != new Version(2, 6, 9, 0))
            throw new InvalidOperationException("Expected CustomNotes 2.6.9");
        var module = asm.MainModule;
        var installer = module.GetType("CustomNotes.Installers.PlayerInstaller");
        var method = installer.Methods.Single(m => m.Name == "InstallBindings");
        var body = method.Body.Instructions;
        var il = method.Body.GetILProcessor();
        var selected = body.Single(i => i.Operand is MethodReference m && m.Name == "get_CustomNoteSelected");
        var config = installer.Fields.Single(f => f.Name == "config");
        var size = module.GetType("CustomNotes.PluginConfig").Methods.Single(m => m.Name == "get_NoteSize");
        var pro = body.First(i => i.Operand is MethodReference m && m.Name == "get_proMode");
        var custom = body.Single(i => i.Operand is MethodReference m && m.Name == "get_CustomNoteObjects")
            .Previous.Previous;
        var register = bridge.MainModule.GetType("Bsmac.Qosmetics.StockNotes").Methods.Single(m => m.Name == "Register");
        if (selected.Next.OpCode != OpCodes.Brtrue_S || selected.Next.Next.OpCode != OpCodes.Ret ||
            pro.Next.OpCode != OpCodes.Stloc_0 || custom.OpCode != OpCodes.Ldarg_0 ||
            custom.Previous.OpCode != OpCodes.Pop || body.Any(i => i.Operand is MethodReference r &&
                r.DeclaringType.FullName == "Bsmac.Qosmetics.StockNotes"))
            throw new InvalidOperationException("Unexpected or patched CustomNotes installer");

        // Let non-unit stock size reach the original modifier and score checks.
        var skip = selected.Next.Next;
        var enabled = (Instruction)selected.Next.Operand;
        il.InsertBefore(skip, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(skip, il.Create(OpCodes.Ldfld, config));
        il.InsertBefore(skip, il.Create(OpCodes.Callvirt, size));
        il.InsertBefore(skip, il.Create(OpCodes.Ldc_R4, 1f));
        il.InsertBefore(skip, il.Create(OpCodes.Bne_Un, enabled));

        // Stop before any custom material, prefab or memory pool setup.
        var container = (MethodReference)body.First(i => i.Operand is MethodReference m && m.Name == "get_Container").Operand;
        void Emit(Instruction i) => il.InsertBefore(custom, i);
        Emit(il.Create(OpCodes.Ldarg_0));
        Emit(il.Create(OpCodes.Ldfld, installer.Fields.Single(f => f.Name == "noteAssetLoader")));
        Emit(il.Create(OpCodes.Callvirt, (MethodReference)selected.Operand));
        Emit(il.Create(OpCodes.Brtrue, custom));
        Emit(il.Create(OpCodes.Ldarg_0));
        Emit(il.Create(OpCodes.Call, container));
        Emit(il.Create(OpCodes.Ldarg_0));
        Emit(il.Create(OpCodes.Ldfld, config));
        Emit(il.Create(OpCodes.Callvirt, size));
        Emit(il.Create(OpCodes.Ldloc_0));
        Emit(il.Create(OpCodes.Call, module.ImportReference(register)));
        Emit(il.Create(OpCodes.Ret));
    }
}
