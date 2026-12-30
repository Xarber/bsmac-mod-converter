// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MultiplayerCosmetics {
    public sealed class DesktopKeyboard : MonoBehaviour {
        static readonly List<DesktopKeyboard> Visible = new List<DesktopKeyboard>();
        internal Behaviour Keyboard;
        internal bool HandlesOwnText;
        UnityEngine.InputSystem.Keyboard windowsKeyboard;

        void OnEnable() => Visible.Add(this);
        void OnDisable() {
            Visible.Remove(this);
            BindWindowsKeyboard(null);
        }

        void BindWindowsKeyboard(UnityEngine.InputSystem.Keyboard keyboard) {
            if (ReferenceEquals(windowsKeyboard, keyboard)) return;
            if (windowsKeyboard != null) windowsKeyboard.onTextInput -= TextInput;
            windowsKeyboard = keyboard;
            if (windowsKeyboard != null) windowsKeyboard.onTextInput += TextInput;
        }

        // Use the same live target for text delivery and hotkey filtering. A mod's
        // Tick can run before our Update, including on the first frame of a modal.
        static DesktopKeyboard Current {
            get {
                if (Visible.Count == 0 || !Plugin.Running || !Plugin.Options.DesktopTyping || !Application.isFocused)
                    return null;
                for (int i = Visible.Count - 1; i >= 0; --i) {
                    var target = Visible[i];
                    if (target != null && target.Keyboard != null && target.Keyboard.isActiveAndEnabled)
                        return target;
                }
                return null;
            }
        }

        internal static bool CapturesInput => Current != null;
        bool IsTarget => !HandlesOwnText && ReferenceEquals(Current, this);

        void TextInput(char character) {
            if (IsTarget && !char.IsControl(character)) Receive(character.ToString());
        }

        bool legacyUnavailable;
        void Update() {
            if (Application.platform == RuntimePlatform.WindowsPlayer) {
                BindWindowsKeyboard(IsTarget ? UnityEngine.InputSystem.Keyboard.current : null);
                if (windowsKeyboard != null) {
                    // The shortcut guard masks the public button flags. Read the
                    // physical transition directly for this one editing action.
                    var key = windowsKeyboard.backspaceKey;
                    if (key.device.wasUpdatedThisFrame && key.IsValueConsideredPressed(key.ReadValue()) &&
                        !key.IsValueConsideredPressed(key.ReadValueFromPreviousFrame())) Receive("\b");
                    return;
                }
            }
            if (IsTarget && !legacyUnavailable) {
                try { Receive(Input.inputString); }
                catch (InvalidOperationException) {
                    // Input System only. Leave device hot-plug detection active.
                    legacyUnavailable = true;
                }
            }
        }

        void Receive(string input) {
            if (string.IsNullOrEmpty(input)) return;
            try {
                var model = Plugin.Property(Keyboard, "Keyboard");
                if (model != null) {
                    AppendToModal(model, input);
                    return;
                }
                var type = Keyboard.GetType();
                var typing = (Action<char>)(AccessTools.Field(type, "textKeyWasPressedEvent") ??
                    AccessTools.Field(type, "keyWasPressedEvent"))?.GetValue(Keyboard);
                var delete = AccessTools.Field(type, "deleteButtonWasPressedEvent")?.GetValue(Keyboard) as Action;
                foreach (char character in input) {
                    if (character == '\b') delete?.Invoke();
                    else if (!char.IsControl(character)) typing?.Invoke(character);
                }
            } catch (Exception e) {
                Plugin.ReportOnce("desktop keyboard", e);
                enabled = false;
            }
        }
        static void AppendToModal(object keyboard, string input) {
            if (!(Plugin.Property(keyboard, "KeyboardText") is Behaviour label) || !label.isActiveAndEnabled) return;
            var property = AccessTools.Property(label.GetType(), "text");
            var value = (string)property.GetValue(label) ?? "";
            foreach (char character in input) {
                if (character == '\b') {
                    if (value.Length != 0) value = value.Substring(0, value.Length -
                        (value.Length > 1 && char.IsSurrogatePair(value, value.Length - 2) ? 2 : 1));
                } else if (!char.IsControl(character)) value += character;
            }
            property.SetValue(label, value);
        }
    }
}
