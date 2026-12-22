// SPDX-License-Identifier: AGPL-3.0-only
using System;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Settings;
using IPA.Config;
using IPA.Config.Stores;
using BeatSaberMarkupLanguage.Util;
using System.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace MultiplayerCosmetics {
    public sealed partial class Plugin {
        internal static Preferences Options { get; private set; } = new Preferences();

        static void LoadSettings(Config config) => Options = config.Generated<Preferences>();

        [UIValue("cosmetics")]
        public bool Cosmetics {
            get => Options.Enabled;
            set => Change(() => Options.Enabled = value);
        }

        [UIValue("blocks")]
        public bool Blocks {
            get => Options.Blocks;
            set => Change(() => Options.Blocks = value);
        }

        [UIValue("bombs")]
        public bool Bombs {
            get => Options.Bombs;
            set => Change(() => Options.Bombs = value);
        }

        [UIValue("sabers")]
        public bool Sabers {
            get => Options.Sabers;
            set => Change(() => Options.Sabers = value);
        }

        [UIValue("walls")]
        public bool Walls {
            get => Options.Walls;
            set => Change(() => Options.Walls = value);
        }

        [UIValue("desktop-typing")]
        public bool DesktopTyping {
            get => Options.DesktopTyping;
            set => Options.DesktopTyping = value;
        }

        static void Change(Action change) {
            var before = Options.Active();
            change();
            var changed = before ^ Options.Active();
            if ((changed & (RemoteKind.Blocks | RemoteKind.Bombs)) != 0)
                foreach (var note in UnityEngine.Object.FindObjectsOfType<RemoteNote>()) note.Refresh(changed);
            if ((changed & RemoteKind.Sabers) != 0)
                foreach (var saber in UnityEngine.Object.FindObjectsOfType<RemoteVisual>()) saber.Refresh();
            if ((changed & RemoteKind.Walls) != 0)
                foreach (var wall in UnityEngine.Object.FindObjectsOfType<RemoteWall>()) wall.Refresh();
        }

        int menuGeneration;
        BSMLSettings settings;

        async void RegisterSettings() {
            int generation = ++menuGeneration;
            SceneManager.activeSceneChanged -= SceneChanged;
            SceneManager.activeSceneChanged += SceneChanged;
            try {
                await MainMenuAwaiter.WaitForMainMenuAsync();
                if (menuGeneration == generation) AttachMenu();
            } catch (Exception error) { ReportOnce("settings", error); }
        }

        async void SceneChanged(Scene previous, Scene current) {
            if (!current.name.StartsWith("MainMenu", StringComparison.OrdinalIgnoreCase)) return;
            int generation = ++menuGeneration;
            try {
                await Task.Yield();
                await MainMenuAwaiter.WaitForMainMenuAsync();
                if (menuGeneration == generation) AttachMenu();
            } catch (Exception error) { ReportOnce("settings refresh", error); }
        }

        void AttachMenu() {
            var current = BSMLSettings.Instance;
            settings?.RemoveSettingsMenu(this);
            current.AddSettingsMenu("Multiplayer Cosmetics", "MultiplayerCosmetics.Settings.bsml", this);
            settings = current;
            log.Info("Multiplayer Cosmetics settings registered.");
        }

        [IPA.OnDisable]
        public void Disable() {
            Running = false;
            ++menuGeneration;
            SceneManager.activeSceneChanged -= SceneChanged;
            try { settings?.RemoveSettingsMenu(this); }
            catch (Exception error) { ReportOnce("settings removal", error); }
            settings = null;
            Harmony.UnpatchSelf();
            Patched.Clear();
            foreach (var note in UnityEngine.Object.FindObjectsOfType<RemoteNote>()) note.Clear();
            foreach (var saber in UnityEngine.Object.FindObjectsOfType<RemoteVisual>()) saber.Stop();
            foreach (var wall in UnityEngine.Object.FindObjectsOfType<RemoteWall>()) wall.Restore();
            Array.Clear(localSabers, 0, localSabers.Length);
            Array.Clear(localContainers, 0, localContainers.Length);
            noteLoader = null;
        }
    }
}
