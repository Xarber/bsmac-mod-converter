// SPDX-License-Identifier: AGPL-3.0-only
// scripts/check-managed-fixture.sh supplies a disposable working directory.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;

static class Migration {
    const string Name = "Physical Keyboard";
    const string OldFile = "Multiplayer Cosmetics.json";
    static void Check(bool valid, string message) {
        if (!valid) throw new InvalidOperationException(message);
    }

    static void Run() {
        var keyboard = Assembly.LoadFrom(Environment.GetEnvironmentVariable("KEYBOARD_TEST_ASSEMBLY"));
        Check(!keyboard.GetReferencedAssemblies().Any(a => a.Name == "MultiplayerCosmetics"), "Cosmetics dependency");
        var read = keyboard.GetType("PhysicalKeyboard.LegacyPreference", true)
            .GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic);
        var menu = keyboard.GetType("PhysicalKeyboard.Plugin", true);
        Check(menu.GetProperty("Enabled") != null && menu.GetProperty("Cosmetics") == null, "Menu ownership");
        using (var stream = keyboard.GetManifestResourceStream("PhysicalKeyboard.manifest.json"))
        using (var reader = new StreamReader(stream)) {
            var manifest = JObject.Parse(reader.ReadToEnd());
            Check((string)manifest["name"] == Name && (string)manifest["id"] == "BsmacPhysicalKeyboard" &&
                  manifest["dependsOn"]["BsmacMultiplayerCosmetics"] == null, "Unexpected manifest");
        }
        int warnings = 0;
        Action<string> warn = message => ++warnings;
        string folder = Path.Combine(Path.GetTempPath(), "bsmac-keyboard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
            string old = Path.Combine(folder, OldFile), current = Path.Combine(folder, Name + ".json");
            bool? Read() => (bool?)read.Invoke(null, new object[] {folder, Name, warn});
            Check(Read() == null, "Fresh installation");
            foreach (var value in new[] {true, false}) {
                string data = new JObject {["DesktopTyping"] = value, ["Enabled"] = !value}.ToString();
                File.WriteAllText(old, data);
                Check(Read() == value && File.ReadAllText(old) == data && !File.Exists(current), "Import " + value);
            }
            File.WriteAllText(old, "{\"DesktopTyping\":\"false\"}");
            Check(Read() == null, "Invalid type");
            File.WriteAllText(old, "{}");
            Check(Read() == null, "Absent legacy field");
            File.WriteAllText(old, "{");
            Check(Read() == null && warnings == 1, "Malformed legacy file");
            File.WriteAllText(current, "{\"Enabled\":true}");
            Check(Read() == null && warnings == 1, "Existing independent config must win without reading legacy data");
        } finally { Directory.Delete(folder, true); }
        Console.WriteLine("Passed independent keyboard manifest and seven first-launch cases.");
    }

    public static int Main() {
        try { Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
