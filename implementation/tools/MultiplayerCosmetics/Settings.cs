// SPDX-License-Identifier: AGPL-3.0-only
using System;
using BeatSaberMarkupLanguage.Attributes;
using IPA.Config;
using IPA.Config.Stores;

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

        readonly Bsmac.SettingsMenu menu = new();
        void RegisterSettings() => menu.Register(this, "Multiplayer Cosmetics", "MultiplayerCosmetics.Settings.bsml",
            log.Info, ReportOnce);

        [IPA.OnDisable]
        public void Disable() {
            Running = false;
            menu.Unregister();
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
