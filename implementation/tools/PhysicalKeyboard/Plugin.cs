// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using IPA;
using UnityEngine;

namespace PhysicalKeyboard {
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed partial class Plugin {
        static readonly System.Collections.Generic.HashSet<MethodInfo> Patched = new();
        static readonly Harmony Harmony = new Harmony("it.xcenter.bsmac.physical-keyboard");
        static IPA.Logging.Logger log;
        internal static bool Running { get; private set; }

        [Init]
        public Plugin(IPA.Logging.Logger logger, IPA.Config.Config config) {
            log = logger;
            LoadSettings(config, LegacyPreference.Read(IPA.Utilities.UnityGame.UserDataPath, config.Name, log.Warn));
        }

        [OnEnable]
        public void Enable() {
            if (Running) return;
            var previous = IPA.Loader.PluginManager.GetPluginFromId("BsmacMultiplayerCosmetics");
            if (previous?.Assembly?.GetType("MultiplayerCosmetics.DesktopKeyboard") != null) {
                log.Warn("Update Multiplayer Cosmetics to 0.4.0 or disable it before enabling Physical Keyboard. Its legacy keyboard is active.");
                return;
            }
            Running = true;
            RegisterSettings();
            Patch("UIKeyboard", "Awake", nameof(KeyboardReady));
            Patch("HMUI.UIKeyboard", "Awake", nameof(KeyboardReady));
            Patch("BeatSaberMarkupLanguage.Components.ModalKeyboard", "OnEnable", nameof(KeyboardReady));
            const string chatKeyboard = "CP_SDK.UI.Modals.Keyboard";
            if (AccessTools.TypeByName(chatKeyboard) != null) {
                Patch(chatKeyboard, "OnShow", nameof(ChatKeyboardShown));
                Patch(chatKeyboard, "OnClose", nameof(ChatKeyboardClosed));
            }
            InstallShortcutGuards();
        }

        static void Patch(string typeName, string methodName, string hook) {
            try {
                var type = AccessTools.TypeByName(typeName);
                var method = type?.GetMethods(AccessTools.allDeclared)
                    .SingleOrDefault(candidate => candidate.Name == methodName && candidate.GetParameters().Length == 0);
                if (method == null) {
                    log.Warn("Optional integration unavailable: " + typeName + "." + methodName);
                    return;
                }
                PatchPostfix(method, hook);
            }
            catch (Exception e) { log.Warn("Could not attach " + hook + ": " + e.Message); }
        }

        static void PatchPostfix(MethodInfo method, string hook) {
            if (Patched.Contains(method)) return;
            Harmony.Patch(method, postfix: new HarmonyMethod(typeof(Plugin), hook));
            Patched.Add(method);
        }

        internal static object Property(object value, string name) =>
            value == null ? null : AccessTools.Property(value.GetType(), name)?.GetValue(value);
        static DesktopKeyboard BindKeyboard(Behaviour keyboard) {
            var bridge = keyboard.GetComponent<DesktopKeyboard>() ?? keyboard.gameObject.AddComponent<DesktopKeyboard>();
            bridge.Keyboard = keyboard;
            return bridge;
        }

        static void KeyboardReady(Behaviour __instance) => BindKeyboard(__instance);

        // ChatPlex handles text via OnGUI. It only needs ownership of shortcuts.
        static void ChatKeyboardShown(Behaviour __instance) {
            var bridge = BindKeyboard(__instance);
            bridge.HandlesOwnText = true;
            bridge.enabled = true;
        }

        static void ChatKeyboardClosed(Behaviour __instance) {
            var bridge = __instance.GetComponent<DesktopKeyboard>();
            if (bridge != null) bridge.enabled = false;
        }

        static readonly System.Collections.Generic.HashSet<string> Reported = new System.Collections.Generic.HashSet<string>();
        internal static void ReportOnce(string feature, Exception e) {
            if (Reported.Add(feature)) log.Warn("Physical Keyboard " + feature + ": " + e.Message);
        }
    }
}
