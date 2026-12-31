// SPDX-License-Identifier: AGPL-3.0-only
// Only run with check-managed-fixture.sh and trusted local 1.40.8 assemblies.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Xml.Linq;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Components.Settings;
using BeatSaberMarkupLanguage.Parser;

static class Apply {
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool ok, string detail) {
        if (!ok) throw new InvalidOperationException(detail);
    }

    static BSMLParserParams Bind(object host) {
        // An empty document exercises BSML's real host lookup without creating Unity objects.
        var ctor = typeof(BSMLParser).GetConstructors(Private).Single();
        var parser = (BSMLParser)ctor.Invoke(ctor.GetParameters().Select(p => Activator.CreateInstance(p.ParameterType)).ToArray());
        parser.Initialize();
        return parser.Parse(new XDocument(), null, host);
    }

    static void Run() {
        var assembly = Assembly.LoadFrom(Environment.GetEnvironmentVariable("SETTINGS_TEST_ASSEMBLY"));
        var type = assembly.GetType("PlayerBackup.Plugin", true);
        // Verify the exact file path before allowing any setters to run.
        var schedule = (string)type.GetProperty("SchedulePath", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var expected = Path.Combine(Directory.GetCurrentDirectory(), "profile", "Library",
                                    "Application Support", "bsmac", "player-sync", "schedule.txt");
        Check(Path.GetFullPath(schedule) == expected && !File.Exists(schedule), "Schedule outside disposable profile");
        Directory.CreateDirectory(Path.GetDirectoryName(schedule));

        // Skip the plug-in constructor, sign-in, scheduled jobs and real account storage.
        var host = FormatterServices.GetUninitializedObject(type);
        var bindings = Bind(host);
        XDocument view;
        using (var stream = assembly.GetManifestResourceStream("PlayerBackup.Settings.bsml"))
            view = XDocument.Load(stream);
        foreach (var a in view.Descendants().Attributes()) {
            if (a.Name == "on-click") Check(bindings.Actions.ContainsKey(a.Value), "Unbound action " + a.Value);
            if (a.Value.StartsWith("~")) Check(bindings.Values.ContainsKey(a.Value.Substring(1)), "Unbound " + a.Value);
        }
        var menus = view.Descendants("dropdown-list-setting").Select(node => {
            var name = (string)node.Attribute("value");
            var target = bindings.Values[name];
            var choices = (IList)bindings.Values[(string)node.Attribute("choices")].GetValue();
            Console.WriteLine("{0} -> {1}.{2} ({3})", name, target.GetType().Name, target.MemberName, target.GetValue().GetType().Name);
            var menu = (DropDownListSetting)FormatterServices.GetUninitializedObject(typeof(DropDownListSetting));
            menu.Values = choices;
            menu.AssociatedValue = target;
            bindings.AddEvent("apply", menu.ApplyValue);
            return menu;
        }).ToArray();
        var toggles = view.Descendants("bool-setting").Select(n => bindings.Values[(string)n.Attribute("value")]).ToArray();
        Check(menus.Length == 2 && menus[0].Values.Count == 5 && menus[1].Values.Count == 4 && toggles.Length == 5,
              "Backup setting inventory changed");
        // OK emits apply to every menu, even if the player never opens this page.
        bindings.EmitEvent("apply");
        Check(File.ReadAllText(schedule) == "0\n0\n0", "Untouched schedule changed");
        foreach (var menu in menus)
            Check(menu.AssociatedValue.FromUIValue && menu.AssociatedValue is BSMLPropertyValue, "Implicit dropdown binding");
        foreach (var toggle in toggles) {
            Check(toggle.FromUIValue && toggle is BSMLPropertyValue, "Implicit toggle binding");
            foreach (bool state in new[] {true, false}) {
                toggle.SetValue(state);
                Check(Equals(toggle.GetValue(), state), "Toggle " + toggle.MemberName);
            }
        }
        var index = typeof(DropDownListSetting).GetField("index", Private);
        var launches = type.GetField("launches", Private);
        for (int f = 0; f < menus[0].Values.Count; f++) {
            for (int l = 0; l < menus[1].Values.Count; l++) {
                launches.SetValue(host, 2);
                index.SetValue(menus[0], f);
                index.SetValue(menus[1], l);
                bindings.EmitEvent("apply");
                bindings.EmitEvent("apply");
                foreach (var menu in menus)
                    Check(Equals(menu.AssociatedValue.GetValue(), menu.Value), "Selection did not persist");
                // Changing frequency resets the count once. Changing the limit or reapplying keeps it.
                int expectedCount = f > 0 && l == 0 ? 0 : 2;
                Check(File.ReadAllText(schedule) == $"{f}\n{expectedCount}\n{l}", "Schedule or count changed");
            }
        }
        Console.WriteLine("Passed untouched OK, 20 schedule pairs, launch counts, repeated apply and five backup toggles.");
    }

    public static int Main() {
        try { Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
