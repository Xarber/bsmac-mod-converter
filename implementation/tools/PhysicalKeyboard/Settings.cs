// SPDX-License-Identifier: AGPL-3.0-only
using BeatSaberMarkupLanguage.Attributes;
using IPA.Config;
using IPA.Config.Stores;

namespace PhysicalKeyboard {
    public class Preferences {
        public virtual bool Enabled { get; set; } = true;
    }

    public sealed partial class Plugin {
        internal static Preferences Options { get; private set; } = new Preferences();
        readonly Bsmac.SettingsMenu menu = new();

        static void LoadSettings(Config config, bool? initial) {
            Options = config.Generated<Preferences>();
            if (initial.HasValue) Options.Enabled = initial.Value;
        }

        [UIValue("keyboard-enabled")]
        public bool Enabled {
            get => Options.Enabled;
            set {
                Options.Enabled = value;
                if (!value) DesktopKeyboard.ReleaseInput();
            }
        }

        void RegisterSettings() => menu.Register(this, "Physical Keyboard", "PhysicalKeyboard.Settings.bsml",
            log.Info, ReportOnce);

        [IPA.OnDisable]
        public void Disable() {
            Running = false;
            DesktopKeyboard.ReleaseInput();
            menu.Unregister();
            Harmony.UnpatchSelf();
            Patched.Clear();
        }
    }
}
