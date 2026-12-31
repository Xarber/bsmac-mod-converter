// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace PhysicalKeyboard {
    public sealed class DesktopKeyboard : MonoBehaviour {
        static readonly List<DesktopKeyboard> Visible = new List<DesktopKeyboard>();
        internal Behaviour Keyboard;
        internal bool HandlesOwnText;
        UnityEngine.InputSystem.Keyboard windowsKeyboard;
        FieldInfo textEvent;
        PropertyInfo modalModel;

        void OnEnable() => Visible.Add(this);
        void OnDisable() {
            Visible.Remove(this);
            BindWindowsKeyboard(null);
        }

        internal static void ReleaseInput() {
            foreach (var target in Visible)
                if (target != null) target.BindWindowsKeyboard(null);
        }

        void BindWindowsKeyboard(UnityEngine.InputSystem.Keyboard keyboard) {
            if (ReferenceEquals(windowsKeyboard, keyboard)) return;
            if (windowsKeyboard != null) windowsKeyboard.onTextInput -= TextInput;
            windowsKeyboard = keyboard;
            if (windowsKeyboard != null) windowsKeyboard.onTextInput += TextInput;
        }

        // HMUI disconnects the field before the keyboard finishes fading out.
        // Cache the accessor, never the handler, since focus can move in place.
        Action<char> TextHandler => textEvent?.GetValue(Keyboard) as Action<char>;

        bool HasTextTarget() {
            if (Keyboard == null || !Keyboard.isActiveAndEnabled) return false;
            if (HandlesOwnText) return true; // ChatPlex explicitly enables/disables this bridge on show/close.
            try {
                if (textEvent == null && modalModel == null) {
                    var type = Keyboard.GetType();
                    modalModel = AccessTools.Property(type, "Keyboard");
                    if (modalModel == null)
                        textEvent = AccessTools.Field(type, "textKeyWasPressedEvent") ??
                                    AccessTools.Field(type, "keyWasPressedEvent");
                }
                if (modalModel != null) {
                    // BSML keeps the text label enabled during dismissal.
                    return Plugin.Property(Keyboard, "ModalView") is Behaviour view && view != null &&
                           view.isActiveAndEnabled && Plugin.Property(view, "isShown") is true &&
                           ModalLabel() != null;
                }
                var handler = TextHandler;
                if (handler == null) return false;
                return !(handler.Target is Behaviour editor) ||
                       (editor != null && editor.isActiveAndEnabled && !(Plugin.Property(editor, "interactable") is false));
            } catch (Exception error) {
                Plugin.ReportOnce("desktop keyboard focus", error);
                return false;
            }
        }

        Behaviour ModalLabel() {
            var model = modalModel.GetValue(Keyboard);
            var label = model == null ? null : Plugin.Property(model, "KeyboardText") as Behaviour;
            return label != null && label.isActiveAndEnabled ? label : null;
        }

        // Use the same live target for text delivery and hotkey filtering. A mod's
        // Tick can run before our Update, including on the first frame of a modal.
        static DesktopKeyboard Current {
            get {
                if (Visible.Count == 0 || !Plugin.Running || !Plugin.Options.Enabled || !Application.isFocused)
                    return null;
                for (int i = Visible.Count - 1; i >= 0; --i) {
                    var target = Visible[i];
                    if (target != null && target.HasTextTarget())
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
                if (modalModel != null) {
                    var label = ModalLabel();
                    if (label != null) AppendToModal(label, input);
                    return;
                }
                var typing = TextHandler;
                var delete = AccessTools.Field(Keyboard.GetType(), "deleteButtonWasPressedEvent")?.GetValue(Keyboard) as Action;
                foreach (char character in input) {
                    if (character == '\b') delete?.Invoke();
                    else if (!char.IsControl(character)) typing?.Invoke(character);
                }
            } catch (Exception e) {
                Plugin.ReportOnce("desktop keyboard", e);
                enabled = false;
            }
        }
        static void AppendToModal(Behaviour label, string input) {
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
