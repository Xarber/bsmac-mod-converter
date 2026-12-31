// SPDX-License-Identifier: AGPL-3.0-only
// Read the local catalog without calling the downloader or launching Unity.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using SongDetailsCache;
using SongDetailsCache.Structs;

static class Requirements {
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static void Check(bool valid, string message) {
        if (!valid) throw new InvalidOperationException(message);
    }

    static void Run() {
        var database = typeof(SongDetailsContainer);
        using (var stream = File.OpenRead(Environment.GetEnvironmentVariable("BSS_TEST_CATALOG")))
            database.GetMethod("Process", Static).Invoke(null, new object[] { stream, true });
        var rows = (SongDifficulty[])database.GetProperty("difficulties", Static).GetValue(null);
        int flagged = rows.Count(d => ((uint)d.mods & 16) != 0);
        Console.WriteLine("Catalog: {0} difficulties, {1} Vivify.", rows.Length, flagged);
        Check(rows.Length > 0 && flagged > 0, "Use a catalog with Vivify metadata");

        var plugin = Assembly.LoadFrom(Environment.GetEnvironmentVariable("BSS_TEST_ASSEMBLY"));
        var options = plugin.GetType("BetterSongSearch.Configuration.FilterOptions", true);
        var view = plugin.GetType("BetterSongSearch.UI.FilterView", true);
        var entries = (List<object>)options.GetField("modOptions", Static).GetValue(null);
        var expected = new[] { "Any", "Noodle Extensions", "Mapping Extensions", "Chroma", "Cinema", "Vivify" };
        Check(entries.SequenceEqual(expected), "Requirement dropdown: " + string.Join(", ", entries));
        var active = view.GetField("currentFilter", Static).GetValue(null);
        var ranked = (IDictionary)view.GetField("funnyMapThing2", Static).GetValue(null);
        Check(ranked.Count == 4, "Ranked choices changed");
        var selected = options.GetProperty("mods");
        Check(Equals(selected.GetValue(active), "Any"), "Default requirement changed");
        var target = FormatterServices.GetUninitializedObject(view);
        var filter = view.GetMethod("DifficultyCheck");
        bool Accept(object diff) => (bool)filter.Invoke(target, new[] { diff });
        var mods = typeof(SongDifficulty).GetField("mods");
        foreach (var label in expected) {
            selected.SetValue(active, label);
            int bit = label == "Any" ? 0 : 1 << (Array.IndexOf(expected, label) - 1);
            for (int mask = 0; mask < 32; ++mask) {
                object synthetic = default(SongDifficulty);
                mods.SetValue(synthetic, (MapMods)mask);
                Check(Accept(synthetic) == (bit == 0 || (mask & bit) != 0), label + " mask " + mask);
            }
            var restored = JsonConvert.DeserializeObject(JsonConvert.SerializeObject(active), options);
            Check(Equals(selected.GetValue(restored), label), "Preset round trip " + label);
        }
        var matched = new HashSet<uint>();
        int count = 0;
        foreach (var row in rows) {
            bool accepted = Accept(row);
            Check(accepted == (((uint)row.mods & 16) != 0), "Per-difficulty match disagrees with catalog");
            if (accepted) { matched.Add(row.song.mapId); ++count; }
        }
        Check(count == flagged, "Lost tagged difficulties");
        selected.SetValue(active, "Any");
        Check(rows.All(row => Accept(row)), "Clearing the requirement left hidden results");
        Console.WriteLine("Passed 192 mask checks, six presets, ranking, reset and {0} matched songs.", matched.Count);
    }

    public static int Main() {
        try { Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
