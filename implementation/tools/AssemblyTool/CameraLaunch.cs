// SPDX-License-Identifier: AGPL-3.0-only
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class CameraLaunch {
    internal static void Apply(AssemblyDefinition assembly, string output) {
        var module = assembly.MainModule;
        var plugin = module.GetType("Camera2.Plugin");
        if (assembly.Name.Name != "Camera2" || plugin == null || File.Exists(output))
            throw new InvalidOperationException("Expected Camera2 and a new output file");

        // Reference Unity's own core library, never the build host's System.Runtime.
        var types = module.TypeSystem;
        TypeReference Core(string name) => new("System", name, module, types.CoreLibrary);
        var arguments = new MethodReference("GetCommandLineArgs", new ArrayType(types.String), Core("Environment"));
        var array = Core("Array");
        var index = new MethodReference("IndexOf", types.Int32, array);
        index.Parameters.Add(new ParameterDefinition(array));
        index.Parameters.Add(new ParameterDefinition(types.Object));
        foreach (var name in new[] { "Init", "OnApplicationStart", "OnApplicationQuit" }) {
            var method = plugin.Methods.Single(m => m.Name == name);
            if (!method.HasBody || method.ReturnType.MetadataType != MetadataType.Void ||
                method.Body.Instructions.Any(i => i.Operand as string == "-nocamera2"))
                throw new InvalidOperationException($"Unexpected or already patched Camera2 method {name}");
            var il = method.Body.GetILProcessor();
            var start = method.Body.Instructions[0];
            il.InsertBefore(start, il.Create(OpCodes.Call, arguments));
            il.InsertBefore(start, il.Create(OpCodes.Ldstr, "-nocamera2"));
            il.InsertBefore(start, il.Create(OpCodes.Call, index));
            il.InsertBefore(start, il.Create(OpCodes.Ldc_I4_0));
            il.InsertBefore(start, il.Create(OpCodes.Blt, start));
            if (name == "Init") {
                var info = method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
                    .Single(m => m.Name == "Info" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.MetadataType == MetadataType.String);
                il.InsertBefore(start, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(start, il.Create(OpCodes.Ldstr, "Camera2 skipped for this launch (-nocamera2)"));
                il.InsertBefore(start, il.Create(OpCodes.Callvirt, info));
            }
            il.InsertBefore(start, il.Create(OpCodes.Ret));
        }
        assembly.Write(output);
    }
}
