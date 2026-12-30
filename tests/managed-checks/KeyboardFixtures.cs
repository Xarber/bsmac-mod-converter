// SPDX-License-Identifier: AGPL-3.0-only
// In-memory keyboard, focus and control state. Never reads the host keyboard.
using System;
using System.Reflection;
using MultiplayerCosmetics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace HarmonyLib {
    static class AccessTools {
        public static FieldInfo Field(Type type, string name) => type.GetField(name);
        public static PropertyInfo Property(Type type, string name) => type.GetProperty(name);
    }
}

namespace UnityEngine {
    public enum KeyCode { None, Tab = 9, G = 103, P = 112, R = 114, F4 = 285, Mouse0 = 323, JoystickButton0 = 330 }
    public enum RuntimePlatform { OSXPlayer, WindowsPlayer }
    public class Behaviour {
        public bool enabled = true;
        public bool isActiveAndEnabled => enabled;
    }
    public class MonoBehaviour : Behaviour {}
    public static class Application {
        public static bool isFocused = true;
        public static RuntimePlatform platform;
    }
    public static class Input {
        public static string inputString;
        public static bool GetKey(KeyCode key) => Read(key);
        public static bool GetKeyDown(KeyCode key) => Read(key);
        public static bool GetKeyUp(KeyCode key) => Read(key);
        public static bool GetKey(string key) => Read(key);
        public static bool GetKeyDown(string key) => Read(key);
        public static bool GetKeyUp(string key) => Read(key);
        static bool Read(KeyCode key) {
            bool pressed = key != KeyCode.None;
            Plugin.FilterKey(key, ref pressed);
            return pressed;
        }
        static bool Read(string key) {
            bool pressed = true;
            Plugin.FilterNamedKey(key, ref pressed);
            return pressed;
        }
    }
}

namespace UnityEngine.InputSystem {
    public class InputDevice { public bool wasUpdatedThisFrame = true; }
    public class Keyboard : InputDevice {
        public static Keyboard current;
        public readonly ButtonControl backspaceKey;
        public Keyboard() { backspaceKey = new ButtonControl(this); }
        public event Action<char> onTextInput;
        public void Type(char c) => onTextInput?.Invoke(c);
    }
    namespace Controls {
        public class ButtonControl {
            public InputDevice device;
            public float Previous, Value;
            public ButtonControl(InputDevice source) { device = source; }
            public float ReadValue() => Value;
            public float ReadValueFromPreviousFrame() => Previous;
            public bool IsValueConsideredPressed(float value) => value > .5f;
            bool Read(bool pressed) {
                Plugin.FilterButton(this, ref pressed);
                return pressed;
            }
            public bool isPressed => Read(Value > .5f);
            public bool wasPressedThisFrame => Read(Value > .5f && Previous == 0);
            public bool wasReleasedThisFrame => Read(Value == 0 && Previous > .5f);
        }
    }
}

namespace MultiplayerCosmetics {
    public sealed partial class Plugin {
        internal static object Property(object target, string name) => target.GetType().GetProperty(name)?.GetValue(target);
        static void PatchPostfix(MethodInfo method, string hook) {
            if (typeof(Plugin).GetMethod(hook, BindingFlags.NonPublic | BindingFlags.Static) == null)
                throw new MissingMethodException(hook);
            Patched.Add(method);
        }
        internal static int InstallForTest() { InstallShortcutGuards(); return Patched.Count; }
    }
}

static class KeyboardFixtures {
    sealed class Search : Behaviour {
        public string Text = "";
        public Action<char> keyWasPressedEvent;
        public Action deleteButtonWasPressedEvent;
        public Search() {
            keyWasPressedEvent = c => Text += c;
            deleteButtonWasPressedEvent = () => Text = Text.Substring(0, Text.Length - 1);
        }
    }
    sealed class Modal : Behaviour {
        public Modal Keyboard => this;
        public Modal KeyboardText => this;
        public string text { get; set; } = "";
    }
    static void Check(bool valid, string message) {
        if (!valid) throw new Exception("Keyboard: " + message);
    }
    static void Send(DesktopKeyboard bridge, string method) =>
        typeof(DesktopKeyboard).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(bridge, null);

    internal static void Test() {
        var plugin = new Plugin();
        plugin.Start();
        Check(Plugin.InstallForTest() == 9, "both legacy overloads and all button queries");
        Check(Input.GetKeyDown(KeyCode.R) && Input.GetKeyDown(KeyCode.G), "closed shortcuts");
        var search = new Search();
        var bridge = new DesktopKeyboard { Keyboard = search };
        Send(bridge, "OnEnable");
        Input.inputString = "RPG";
        // Shortcut polling may precede this component's Update.
        Check(!Input.GetKeyDown(KeyCode.R) && !Input.GetKeyDown(KeyCode.G) &&
              !Input.GetKey(KeyCode.P) && !Input.GetKeyUp(KeyCode.F4), "key codes");
        Check(!Input.GetKeyDown("r") && !Input.GetKey("left shift") && !Input.GetKeyUp("space"), "key names");
        Check(Input.GetKey(KeyCode.Mouse0) && Input.GetKeyUp(KeyCode.JoystickButton0) &&
              Input.GetKey("Mouse 1") && Input.GetKeyDown("joystick 2 button 0"), "pointer and joystick");
        Send(bridge, "Update");
        Check(search.Text == "RPG", "typed RPG exactly once");
        Input.inputString = "\bG\r";
        Send(bridge, "Update");
        Check(search.Text == "RPG", "Backspace and edit");
        var modal = new Modal();
        var overlay = new DesktopKeyboard { Keyboard = modal };
        Send(overlay, "OnEnable");
        Input.inputString = "x\U0001F331\b";
        Send(bridge, "Update");
        Send(overlay, "Update");
        Check(search.Text == "RPG" && modal.text == "x", "only top modal receives text and Unicode deletion");
        overlay.HandlesOwnText = true;
        Send(overlay, "Update");
        Send(bridge, "Update");
        Check(!Input.GetKeyDown(KeyCode.R) && modal.text == "x" && search.Text == "RPG", "native text owner");
        Send(overlay, "OnDisable");
        Check(!Input.GetKeyDown(KeyCode.G), "outer keyboard restored");
        Application.isFocused = false;
        Send(bridge, "Update");
        Check(Input.GetKeyDown(KeyCode.G) && search.Text == "RPG", "unfocused app");
        Application.isFocused = true;
        plugin.DesktopTyping = false;
        Send(bridge, "Update");
        Check(Input.GetKeyDown(KeyCode.R) && search.Text == "RPG", "opt out");
        plugin.DesktopTyping = true;
        search.enabled = false;
        Check(Input.GetKey(KeyCode.Tab), "inactive target");
        search.enabled = true;
        Application.platform = RuntimePlatform.WindowsPlayer;
        var keyboard = Keyboard.current = new Keyboard();
        Send(bridge, "Update");
        keyboard.Type('!');
        var backspace = keyboard.backspaceKey;
        backspace.Value = 1;
        Check(!backspace.wasPressedThisFrame && new ButtonControl(new InputDevice()) { Value = 1 }.isPressed,
            "only keyboard buttons masked");
        Send(bridge, "Update");
        backspace.Previous = 1;
        Send(bridge, "Update");
        Check(search.Text == "RPG", "Windows text and one Backspace per press");
        backspace.Value = 0;
        Check(!backspace.wasReleasedThisFrame, "keyboard release is masked");
        Send(bridge, "OnDisable");
        keyboard.Type('X');
        Check(Input.GetKeyDown(KeyCode.R) && Input.GetKeyDown(KeyCode.G) && backspace.wasReleasedThisFrame &&
              search.Text == "RPG", "closed shortcuts and detached listener");
        Send(bridge, "OnEnable");
        plugin.Disable();
        Check(Input.GetKeyDown("r") && Input.GetKeyUp(KeyCode.G) && Plugin.Failure == null, "plug-in disabled");
        Send(bridge, "OnDisable");
        Console.WriteLine("Passed keyboard shortcut, typing, editing, nested modal and lifecycle checks.");
    }
}
