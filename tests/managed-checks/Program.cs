// SPDX-License-Identifier: AGPL-3.0-only
using System;
using Bsmac.AvatarRendering;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Settings;
using BeatSaberMarkupLanguage.Util;
using Bsmac;
using MultiplayerCosmetics;
using UnityEngine.SceneManagement;
using Obj = UnityEngine.Object;

public static class ManagedChecks {
    static void Check(bool success, string reason) {
        if (!success) throw new Exception(reason);
    }
    static void Reject(Action action) {
        try { action(); } catch (ArgumentException) { return; }
        throw new Exception("Invalid topology accepted");
    }

    static void TestTopology() {
        foreach (var kind in new[] {"blade3", "blade7", "light8", "quad4", "cut12", "outline12"}) {
            int width = GeometryTopology.Width(kind);
            int[] indices = GeometryTopology.Indices(width, 3, width);
            Check(indices.Min() == width && indices.Max() == 4 * width - 1, "original submesh overwritten");
            for (int i = 0; i < indices.Length; i += 3)
                Check(indices[i] / width == indices[i + 2] / width, "strip crosses primitives");
        }
        Check(GeometryTopology.Indices(4, 1).SequenceEqual(new[] {0, 1, 2, 2, 1, 3}), "quad orientation");
        Check(GeometryTopology.Indices(8, 1).Length == 12, "two light quads");
        Check(GeometryTopology.Indices(12, 1).SequenceEqual(Enumerable.Range(0, 12)), "four separate triangles");
        Check(GeometryTopology.Indices(4, 409920).Length == 2459520, "point expansion");
        Check(GeometryTopology.Indices(7, 1).Length == 15, "seven-vertex strip");
        foreach (bool points in new[] {false,true}) {
            foreach (int count in new[] {1, 972, 2048, 41088}) {
                var roots = GeometryTopology.Roots(count, 100, points);
                Check(roots.Length * count <= GeometryTopology.MaxGrass, "grass budget");
                foreach (var site in roots)
                    Check(Math.Abs(site.a + site.b + site.c - 1) < 1e-5 && site.a > -1e-5 && site.b >= 0 && site.c >= 0,
                        "grass outside source triangle");
            }
        }
        int[] triangle = { 0, 1, 2 };
        Check(GeometryTopology.FaceCount(triangle, 3, 3, 3) == 1, "available mesh");
        Reject(() => GeometryTopology.FaceCount(Array.Empty<int>(), 123264, 0, 20881));
        Reject(() => GeometryTopology.FaceCount(triangle, 3, 0, 3));
        Reject(() => GeometryTopology.FaceCount(triangle, 3, 2, 2));
        Reject(() => GeometryTopology.FaceCount(new[] { 0, 1, -1 }, 3, 3, 3));
        Reject(() => GeometryTopology.FaceCount(new[] { 0, 1 }, 2, 3, 3));
        Check(GeometryTopology.Roots(41088, 5, false).Length == 4, "terrain budget");
        Check(GeometryTopology.Roots(972, 5, false).Length == 25, "canopy density");
        Check(GeometryTopology.Roots(1, 4, false).Length == 16, "triangle domains");
        var near = GeometryTopology.NearStages(3, 2);
        var field = GeometryTopology.Roots(2048, near, true);
        Check(near == 5 && field.Length == 27 && field.Distinct().Count() == 27, "point rings 15 + 9 + 3");
        Check(field.Count(p => p.a > 0 && p.b > 0 && p.c > 0) == 12, "interior points");
        Check(GeometryTopology.Roots(1, 4, true).Length == 19, "even point domain includes center");
        Check(GeometryTopology.NearStages(3, -1) == 3 && GeometryTopology.NearStages(31, 4) == 32 &&
              GeometryTopology.NearStages(-2, 1) == 1, "bounded stages");
        Reject(() => GeometryTopology.NearStages(float.NaN, 1));
        Reject(() => GeometryTopology.NearStages(1, float.PositiveInfinity));
        Reject(() => GeometryTopology.Indices(0, 1));
        Reject(() => GeometryTopology.Indices(7, 3, 5));
        Reject(() => GeometryTopology.Indices(4, 420001));
        Reject(() => GeometryTopology.Indices(6, 1));
        Reject(() => GeometryTopology.Roots(60000, 1, true));
        Reject(() => GeometryTopology.Roots(1, float.NaN, false));
    }

    static void TestGeometryInputs() {
        static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        static void Invalid(Action action) {
            try { action(); } catch (Exception e) when (e is IOException || e is InvalidDataException || e is ArgumentException) {
                return;
            }
            throw new Exception("Invalid geometry packet accepted");
        }
        var allowed = new HashSet<string> { "blade3" };
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(0x474d5342);
        writer.Write(1); writer.Write(1);
        writer.Write("blade3"); writer.Write("Plane");
        writer.Write(3); writer.Write(1);
        for (int i = 0; i < 42; ++i) writer.Write(i * 0.1f);
        writer.Write(3); writer.Write(0); writer.Write(1); writer.Write(2);
        byte[] raw = buffer.ToArray();
        var result = GeometryInputs.Read(raw, Hash(raw), allowed);
        var item = result[("blade3", "Plane")];
        Check(RenderFixtures.Expand(item, 2) == 12, "single surface");
        Check(item.VertexCount == 3 && item.InputCount(item.PartForSlot(0)) == 3, "mesh packet");
        Invalid(() => item.PartForSlot(1));
        Invalid(() => GeometryInputs.Read(raw, Hash(new byte[0]), allowed));
        Invalid(() => GeometryInputs.Read(raw, Hash(raw), new HashSet<string> { "cut12" }));
        foreach (var size in new[] { 5, 12, 16, 29, 66, raw.Length - 1, raw.Length + 1 }) {
            var broken = raw.ToArray();
            Array.Resize(ref broken, size);
            Invalid(() => GeometryInputs.Read(broken, Hash(broken), allowed));
        }
        raw[raw.Length - 4] = 3;
        Invalid(() => GeometryInputs.Read(raw, Hash(raw), allowed));

        // Optional locally converted geometry. Never upload packets to CI.
        var directory = Environment.GetEnvironmentVariable("BSMAC_GEOMETRY_TEST_INPUTS");
        if (string.IsNullOrEmpty(directory)) return;
        foreach (var (map, kinds, records) in new[] { ("43a4b", "blade3", 3), ("43a25", "blade7", 1),
                   ("43999", "cut12,outline12", 3), ("43a5d", "light8,quad4", 6) }) {
            var bytes = File.ReadAllBytes(Path.Combine(directory, map + ".test.bin"));
            var meshes = GeometryInputs.Read(bytes, Hash(bytes), new HashSet<string>(kinds.Split(',')));
            Check(meshes.Count == records, "source geometry count");
            int vertices = 0;
            foreach (var entry in meshes.Values) {
                vertices += RenderFixtures.Expand(entry, entry.Kind == "blade7" ? GeometryTopology.NearStages(3, 2) : 5);
                if (entry.Kind == "blade7") Check(vertices == 2048 * 27 * 7, "near grass density");
                if (entry.Kind == "quad4") Check(entry.PointCount == 409920, "particle count");
                if (entry.Kind == "light8" && entry.Name == "Sphere")
                    Check(entry.PartForSlot(1) == 0, "additional material redraws the last submesh");
                if (entry.Kind == "blade3" && entry.Name == "Plane.001")
                    Check(entry.InputCount(0) == 123264 && entry.VertexCount == 20881, "terrain");
                if (entry.Kind == "blade3" && entry.Parts.Length == 2)
                    Check(entry.InputCount(1) == 2916, "tree foliage");
            }
            Check(vertices > 0 && vertices <= 3500000, "expansion budget");
            Console.WriteLine($"Expanded {records} local mesh records into {vertices} vertices for {map}.");
        }
    }

    static async Task TestMenu() {
        var menu = new Plugin();
        var values = typeof(Plugin).GetProperties().Where(p => p.GetCustomAttribute<UIValueAttribute>() != null)
            .ToDictionary(p => p.GetCustomAttribute<UIValueAttribute>().Name);
        var toggles = XDocument.Load("implementation/tools/MultiplayerCosmetics/Settings.bsml")
            .Descendants("toggle-setting").ToList();
        Check(toggles.Count == 5 && toggles.All(t => (string)t.Attribute("apply-on-change") == "true"), "menu apply");
        Check(toggles.Select(t => (string)t.Attribute("value")).Order().SequenceEqual(values.Keys.Order()), "bindings");
        var keyboard = new PhysicalKeyboard.Plugin();
        var binding = typeof(PhysicalKeyboard.Plugin).GetProperty("Enabled").GetCustomAttribute<UIValueAttribute>();
        var single = XDocument.Load("implementation/tools/PhysicalKeyboard/Settings.bsml")
            .Descendants("toggle-setting").Single();
        Check((string)single.Attribute("apply-on-change") == "true" &&
            (string)single.Attribute("value") == binding.Name && !values.ContainsKey(binding.Name),
            "standalone keyboard binding");
        menu.Start();
        keyboard.Start();
        keyboard.Disable();
        Check(Plugin.Failure == null && PhysicalKeyboard.Plugin.Failure == null, "registered before menu ready");
        var first = BSMLSettings.Instance = new BSMLSettings();
        MainMenuAwaiter.Ready.SetResult();
        Check(first.Menus.SetEquals(new[] {menu}), "missing initial menu");
        keyboard.Start();
        Check(first.Menus.SetEquals(new object[] {menu, keyboard}), "separate initial rows");
        var next = BSMLSettings.Instance = new BSMLSettings();
        SceneManager.Switch("MainMenu");
        for (int i = 0; i < 100 && next.Menus.Count != 2; i++) await Task.Delay(10);
        Check(first.Menus.Count == 0 && next.Menus.SetEquals(new object[] {menu, keyboard}), "menu recreation");

        var note = Obj.Registry<RemoteNote>.Active;
        var saber = Obj.Registry<RemoteVisual>.Active;
        var wall = Obj.Registry<RemoteWall>.Active;
        menu.Bombs = false;
        Check(note.Changed == RemoteKind.Bombs && saber.Calls == 0 && wall.Calls == 0, "independent bomb switch");
        note.Changed = 0;
        menu.Blocks = false;
        Check(note.Changed == RemoteKind.Blocks && saber.Calls == 0 && wall.Calls == 0, "independent block switch");
        note.Changed = 0;
        menu.Sabers = false;
        Check(note.Changed == 0 && saber.Calls == 1 && wall.Calls == 0, "independent saber switch");
        menu.Walls = false;
        Check(note.Changed == 0 && saber.Calls == 1 && wall.Calls == 1, "independent wall switch");

        for (int i = 0; i < 64; ++i) {
            menu.Cosmetics = (i & 16) != 0;
            keyboard.Enabled = (i & 32) != 0;
            menu.Blocks = (i & 1) != 0;
            menu.Bombs = (i & 2) != 0;
            menu.Sabers = (i & 4) != 0;
            menu.Walls = (i & 8) != 0;
            Check((int)Plugin.Options.Active() == ((i & 16) != 0 ? i & 15 : 0), "toggle combination");
            menu.Cosmetics = false;
            Check(Plugin.Options.Active() == 0, "master off");
            menu.Cosmetics = true;
            Check((int)Plugin.Options.Active() == (i & 15) && keyboard.Enabled == ((i & 32) != 0),
                "master switch must preserve individual and keyboard preferences");
        }
        menu.Disable();
        Check(next.Menus.SetEquals(new[] {keyboard}) && PhysicalKeyboard.Plugin.Running && keyboard.Enabled,
              "keyboard must survive disabling cosmetics");
        menu.Start();
        keyboard.Disable();
        Check(next.Menus.SetEquals(new[] {menu}) && Plugin.Running && menu.Cosmetics,
              "cosmetics must survive disabling keyboard");
        menu.Disable();
        Check(next.Menus.Count == 0 && Plugin.Failure == null && PhysicalKeyboard.Plugin.Failure == null,
              "settings cleanup");
    }

    public static async Task Main() {
        for (int mask = 0; mask < 16; mask++) {
            var prefs = new AvatarPreferences { Enabled = (mask & 1) != 0, Menu = (mask & 2) != 0, Gameplay = (mask & 4) != 0, Replays = (mask & 8) != 0 };
            Check(prefs.Allows(true, false) == ((mask & 3) == 3), "avatar menu");
            Check(prefs.Allows(false, false) == ((mask & 5) == 5), "avatar gameplay");
            Check(prefs.Allows(false, true) == ((mask & 9) == 9), "avatar replay");
        }
        Check(AvatarPolicy.Select(true, true, false, false, false) == TrackingSource.Replay, "recorded poses without headset");
        Check(AvatarPolicy.Select(true, false, true, false, true) == TrackingSource.None, "wait for replay");
        Check(AvatarPolicy.Select(false, false, true, false, false) == TrackingSource.Pointer, "desktop menu");
        Check(AvatarPolicy.Select(false, false, true, true, true) == TrackingSource.Controllers, "VR");
        Check(!AvatarPolicy.Show(false, true, "BeatLeader.Replayer.PlayerViewCameraView", 9), "first person");
        Check(AvatarPolicy.Show(false, false, "BeatLeader.Replayer.StaticCameraView", 4), "replay spectator");
        Check(AvatarPolicy.Show(false, false, "BeatLeader.Replayer.FlyingCameraView", 4), "free replay camera");
        Check(!AvatarPolicy.Show(false, false, "BeatLeader.Replayer.FlyingCameraView", .1f), "free camera near head");
        Check(AvatarPolicy.Show(true, true, null, 4) && !AvatarPolicy.Show(true, false, null, 4) && !AvatarPolicy.Show(true, true, null, .1f), "Camera2 mask and proximity");
        TestTopology();
        TestGeometryInputs();
        RenderFixtures.TestMenuRecovery();
        await TestMenu();
        KeyboardFixtures.Test();
        Console.WriteLine("Passed topology, menu lifecycle, active refresh routing and 64 switch combinations.");
    }
}
