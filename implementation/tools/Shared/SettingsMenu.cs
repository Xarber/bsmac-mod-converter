// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Threading.Tasks;
using BeatSaberMarkupLanguage.Settings;
using BeatSaberMarkupLanguage.Util;
using UnityEngine.SceneManagement;

namespace Bsmac {
    // Linked into each plugin. BSML resolves resources in the host assembly.
    internal sealed class SettingsMenu {
        int generation;
        object host;
        string title, resource;
        Action<string> info;
        Action<string, Exception> report;
        BSMLSettings settings;

        internal void Register(object owner, string name, string file, Action<string> registered,
                               Action<string, Exception> reportError) {
            host = owner;
            title = name;
            resource = file;
            info = registered;
            report = reportError;
            SceneManager.activeSceneChanged -= SceneChanged;
            SceneManager.activeSceneChanged += SceneChanged;
            Attach(false);
        }

        void SceneChanged(Scene previous, Scene current) {
            if (current.name.StartsWith("MainMenu", StringComparison.OrdinalIgnoreCase)) Attach(true);
        }

        async void Attach(bool refresh) {
            int request = ++generation;
            try {
                if (refresh) await Task.Yield();
                await MainMenuAwaiter.WaitForMainMenuAsync();
                if (generation != request) return;
                var current = BSMLSettings.Instance;
                settings?.RemoveSettingsMenu(host);
                current.AddSettingsMenu(title, resource, host);
                settings = current;
                info(title + " settings registered.");
            } catch (Exception error) { report("settings", error); }
        }

        internal void Unregister() {
            ++generation;
            SceneManager.activeSceneChanged -= SceneChanged;
            try { settings?.RemoveSettingsMenu(host); }
            catch (Exception error) { report("settings removal", error); }
            settings = null;
            host = null;
        }
    }
}
