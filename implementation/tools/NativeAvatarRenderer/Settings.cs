// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Threading.Tasks;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Settings;
using BeatSaberMarkupLanguage.Util;
using UnityEngine.SceneManagement;

namespace Bsmac.AvatarRendering {
    public sealed partial class Plugin {
        internal static AvatarPreferences Options;
        [UIValue("enabled")] public bool Enabled { get => Options.Enabled; set => Options.Enabled = value; }
        [UIValue("menu")] public bool Menu { get => Options.Menu; set => Options.Menu = value; }
        [UIValue("gameplay")] public bool Gameplay { get => Options.Gameplay; set => Options.Gameplay = value; }
        [UIValue("replays")] public bool Replays { get => Options.Replays; set => Options.Replays = value; }

        BSMLSettings settings;
        int generation;

        [IPA.OnEnable] public void Enable() {
            SceneManager.activeSceneChanged += SceneChanged;
            Register();
        }

        void SceneChanged(Scene previous, Scene current) {
            if (current.name.StartsWith("MainMenu", StringComparison.OrdinalIgnoreCase)) Register();
        }

        async void Register() {
            int request = ++generation;
            try {
                await Task.Yield();
                await MainMenuAwaiter.WaitForMainMenuAsync();
                if (request != generation) return;
                settings?.RemoveSettingsMenu(this);
                settings = BSMLSettings.Instance;
                settings.AddSettingsMenu("Native Avatar Renderer", "Bsmac.AvatarRendering.Settings.bsml", this);
                Log.Info("Avatar visibility settings registered.");
            } catch (Exception error) { Log.Error("Avatar menu registration failed: " + error); }
        }

        [IPA.OnExit] public void Exit() {
            ++generation;
            SceneManager.activeSceneChanged -= SceneChanged;
        }
    }
}
