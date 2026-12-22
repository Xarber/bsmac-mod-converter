// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Linq;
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
        Check(GeometryTopology.Roots(1, 4, false).Length == 16, "triangle domains");
        Check(GeometryTopology.Roots(1, 4, true).Length == 15, "point domains");
        Reject(() => GeometryTopology.Indices(0, 1));
        Reject(() => GeometryTopology.Indices(7, 3, 5));
        Reject(() => GeometryTopology.Indices(4, 420001));
        Reject(() => GeometryTopology.Indices(6, 1));
        Reject(() => GeometryTopology.Roots(60000, 1, true));
        Reject(() => GeometryTopology.Roots(1, float.NaN, false));
    }

    static async Task TestMenu() {
        var menu = new Plugin();
        var values = typeof(Plugin).GetProperties().Where(p => p.GetCustomAttribute<UIValueAttribute>() != null)
            .ToDictionary(p => p.GetCustomAttribute<UIValueAttribute>().Name);
        var toggles = XDocument.Load("implementation/tools/MultiplayerCosmetics/Settings.bsml")
            .Descendants("toggle-setting").ToList();
        Check(toggles.Count == 6 && toggles.All(t => (string)t.Attribute("apply-on-change") == "true"), "menu apply");
        Check(toggles.Select(t => (string)t.Attribute("value")).Order().SequenceEqual(values.Keys.Order()), "bindings");
        menu.Start();
        Check(Plugin.Failure == null, "registered before menu ready");
        var first = BSMLSettings.Instance = new BSMLSettings();
        MainMenuAwaiter.Ready.SetResult();
        Check(first.Menus.SetEquals(new[] {menu}), "missing initial menu");
        var next = BSMLSettings.Instance = new BSMLSettings();
        SceneManager.Switch("MainMenu");
        for (int i = 0; i < 100 && next.Menus.Count == 0; i++) await Task.Delay(10);
        Check(first.Menus.Count == 0 && next.Menus.SetEquals(new[] {menu}), "menu recreation");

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
            menu.DesktopTyping = (i & 32) != 0;
            menu.Blocks = (i & 1) != 0;
            menu.Bombs = (i & 2) != 0;
            menu.Sabers = (i & 4) != 0;
            menu.Walls = (i & 8) != 0;
            Check((int)Plugin.Options.Active() == ((i & 16) != 0 ? i & 15 : 0), "toggle combination");
            menu.Cosmetics = false;
            Check(Plugin.Options.Active() == 0, "master off");
            menu.Cosmetics = true;
            Check((int)Plugin.Options.Active() == (i & 15) && menu.DesktopTyping == ((i & 32) != 0),
                "master switch must preserve individual and keyboard preferences");
        }
        menu.Disable();
        Check(next.Menus.Count == 0 && Plugin.Failure == null, "settings cleanup");
    }

    public static async Task Main() {
        TestTopology();
        await TestMenu();
        Console.WriteLine("Passed topology, menu lifecycle, active refresh routing and 64 switch combinations.");
    }
}
