// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace PhysicalKeyboard {
    // Read before Generated<T> creates the new store. Never write the legacy
    // file or import any of the user's multiplayer choices.
    internal static class LegacyPreference {
        internal static bool? Read(string userData, string name, Action<string> warn) {
            string legacy = Path.Combine(userData, "Multiplayer Cosmetics.json");
            if (File.Exists(Path.Combine(userData, name + ".json")) || !File.Exists(legacy)) return null;
            try {
                var value = JObject.Parse(File.ReadAllText(legacy))["DesktopTyping"];
                return value?.Type == JTokenType.Boolean ? (bool?)value : null;
            } catch (Exception error) {
                warn("Could not import the previous keyboard preference (" + error.GetType().Name + ").");
                return null;
            }
        }
    }
}
