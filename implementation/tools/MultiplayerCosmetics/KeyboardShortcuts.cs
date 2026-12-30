// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem.Controls;

namespace MultiplayerCosmetics {
    public sealed partial class Plugin {
        static void InstallShortcutGuards() {
            // Patch the managed queries, never the native input stream. This keeps
            // inputString, text events and non-keyboard controls available to UI.
            int before = Patched.Count;
            foreach (string name in new[] { nameof(Input.GetKey), nameof(Input.GetKeyDown), nameof(Input.GetKeyUp) }) {
                Guard(typeof(Input).GetMethod(name, new[] { typeof(KeyCode) }), nameof(FilterKey));
                Guard(typeof(Input).GetMethod(name, new[] { typeof(string) }), nameof(FilterNamedKey));
            }
            foreach (string name in new[] { nameof(ButtonControl.isPressed), nameof(ButtonControl.wasPressedThisFrame),
                                            nameof(ButtonControl.wasReleasedThisFrame) })
                Guard(typeof(ButtonControl).GetProperty(name)?.GetMethod, nameof(FilterButton));

            log.Info($"Desktop keyboard shortcut guards attached: {Patched.Count - before}/9.");
        }

        static void Guard(MethodInfo method, string hook) {
            try {
                if (method == null) throw new MissingMethodException(hook);
                PatchPostfix(method, hook);
            } catch (Exception error) {
                log.Warn($"Could not guard {method?.Name ?? hook}: {error.Message}");
            }
        }

        // Unity's KeyCode also includes mouse and joystick buttons starting at Mouse0.
        internal static void FilterKey(KeyCode __0, ref bool __result) {
            if (__result && __0 > KeyCode.None && __0 < KeyCode.Mouse0 && DesktopKeyboard.CapturesInput)
                __result = false;
        }

        internal static void FilterNamedKey(string __0, ref bool __result) {
            if (__result && !string.IsNullOrEmpty(__0) && DesktopKeyboard.CapturesInput &&
                !__0.StartsWith("mouse ", StringComparison.OrdinalIgnoreCase) &&
                !__0.StartsWith("joystick ", StringComparison.OrdinalIgnoreCase))
                __result = false;
        }

        internal static void FilterButton(ButtonControl __instance, ref bool __result) {
            if (__result && __instance.device is UnityEngine.InputSystem.Keyboard && DesktopKeyboard.CapturesInput)
                __result = false;
        }
    }
}
