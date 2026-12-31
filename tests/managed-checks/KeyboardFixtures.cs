// SPDX-License-Identifier: AGPL-3.0-only
// In-memory keyboard, focus and control state. Never reads the host keyboard.
using System;
using System.Reflection;
using PhysicalKeyboard;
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
    public enum KeyCode {
        None, Tab = 9, G = 103, P = 112, R = 114, F4 = 285,
        Mouse0 = 323, JoystickButton0 = 330, Joystick8Button19 = 509
    }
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

namespace PhysicalKeyboard {
    public sealed partial class Plugin {
        static class Harmony { public static void UnpatchSelf() {} }
        static readonly TestLog log = new();
        sealed class TestLog {
            public void Info(string text) {}
            public void Warn(string text) => throw new Exception(text);
        }
        static readonly System.Collections.Generic.HashSet<MethodInfo> Patched = new();
        internal static bool Running { get; private set; }
        public static Exception Failure;
        internal static void ReportOnce(string source, Exception error) => Failure = error;
        public void Start() {
            Running = true;
            RegisterSettings();
        }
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
        public Modal ModalView => this;
        public bool isShown { get; set; } = true;
        public Label KeyboardText { get; } = new Label();
        public string text => KeyboardText.text;
    }
    sealed class Label : Behaviour {
        public string text { get; set; } = "";
    }
    sealed class Editor : Behaviour {
        public bool interactable { get; set; } = true;
        public string Text = "";
        public void Type(char c) => Text += c;
    }
    sealed class LegacyKeyboard : Behaviour {
        public Action<char> textKeyWasPressedEvent;
        public Action deleteButtonWasPressedEvent;
    }
    static void Check(bool valid, string message) {
        if (!valid) throw new Exception("Keyboard: " + message);
    }
    static void Send(DesktopKeyboard bridge, string method) =>
        typeof(DesktopKeyboard).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(bridge, null);

    static void CheckFieldLifetime() {
        var keyboard = new Search { keyWasPressedEvent = null };
        var bridge = new DesktopKeyboard { Keyboard = keyboard };
        var first = new Editor();
        var second = new Editor();
        Send(bridge, "OnEnable");
        Input.inputString = "R";
        Check(Input.GetKeyDown(KeyCode.R), "idle keyboard without a field");
        keyboard.keyWasPressedEvent = first.Type;
        Check(!Input.GetKeyDown(KeyCode.R), "connected field");
        Send(bridge, "Update");
        first.enabled = false;
        Check(Input.GetKeyDown(KeyCode.G), "inactive field with active keyboard");
        Send(bridge, "Update");
        first.enabled = true;
        first.interactable = false;
        Check(Input.GetKeyDown(KeyCode.G), "disabled field with active keyboard");
        Send(bridge, "Update");
        keyboard.keyWasPressedEvent = second.Type;
        Input.inputString = "G";
        Check(!Input.GetKeyDown(KeyCode.G), "field transfer without keyboard recreation");
        Send(bridge, "Update");
        keyboard.keyWasPressedEvent = null;
        CheckShortcutQueries(false);
        Send(bridge, "Update");
        Check(first.Text == "R" && second.Text == "G", "text stayed with the active editor");
        Send(bridge, "OnDisable");

        var legacy = new LegacyKeyboard { textKeyWasPressedEvent = second.Type,
            deleteButtonWasPressedEvent = () => second.Text = "" };
        var oldBridge = new DesktopKeyboard { Keyboard = legacy };
        Send(oldBridge, "OnEnable");
        Check(!Input.GetKeyDown(KeyCode.G), "standalone text entry");
        Input.inputString = "\bP";
        Send(oldBridge, "Update");
        Check(second.Text == "P", "standalone editing");
        Send(oldBridge, "OnDisable");

        var modal = new Modal { isShown = false };
        var overlay = new DesktopKeyboard { Keyboard = modal };
        Send(overlay, "OnEnable");
        Check(Input.GetKeyDown(KeyCode.R), "modal created before show");
        modal.isShown = true;
        Check(!Input.GetKeyDown(KeyCode.R), "modal shown");
        modal.KeyboardText.enabled = false;
        Check(Input.GetKeyDown(KeyCode.R), "inactive modal label");
        modal.KeyboardText.enabled = true;
        modal.isShown = false;
        Check(Input.GetKeyDown(KeyCode.G), "modal hiding before disable");
        Send(overlay, "Update");
        Check(modal.text == "", "hidden modal ignored text");
        Send(overlay, "OnDisable");
    }

    static void CheckShortcutQueries(bool typing) {
        // Exercise the entire numeric range, including unassigned values. A remap
        // from a letter to a modifier, function key or number must stay protected.
        for (int code = 0; code <= (int)KeyCode.Joystick8Button19; ++code) {
            var key = (KeyCode)code;
            bool expected = key != KeyCode.None && (!typing || key >= KeyCode.Mouse0);
            Check(Input.GetKeyDown(key) == expected && Input.GetKey(key) == expected &&
                  Input.GetKeyUp(key) == expected, "key state for code " + code);
        }
        foreach (string key in new[] { "left ctrl", "left shift", "f1", "f2", "f4", "escape",
                                       "space", "left", "right", "[1]", "0", "w", "x", "h", "c" })
            Check(Input.GetKeyDown(key) == !typing && Input.GetKey(key) == !typing &&
                  Input.GetKeyUp(key) == !typing, "named key " + key);
        foreach (string key in new[] { "Mouse 1", "mouse 6", "joystick button 3", "Joystick 2 Button 0" })
            Check(Input.GetKeyDown(key) && Input.GetKey(key) && Input.GetKeyUp(key), "pointer or joystick " + key);

        foreach (var device in new InputDevice[] { new Keyboard(), new InputDevice() }) {
            bool expected = !typing || !(device is Keyboard);
            var button = new ButtonControl(device) { Value = 1 };
            Check(button.isPressed == expected && button.wasPressedThisFrame == expected &&
                  !button.wasReleasedThisFrame, "device press");
            button.Previous = 1;
            Check(button.isPressed == expected && !button.wasPressedThisFrame, "device hold");
            button.Value = 0;
            Check(!button.isPressed && !button.wasPressedThisFrame &&
                  button.wasReleasedThisFrame == expected, "device release");
        }
    }

    internal static void Test() {
        var plugin = new Plugin();
        plugin.Start();
        Check(Plugin.InstallForTest() == 9, "both legacy overloads and all button queries");
        CheckShortcutQueries(false);
        CheckFieldLifetime();
        var search = new Search();
        var bridge = new DesktopKeyboard { Keyboard = search };
        Send(bridge, "OnEnable");
        Input.inputString = "RPG";
        // Shortcut polling may precede this component's Update.
        CheckShortcutQueries(true);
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
        plugin.Enabled = false;
        Send(bridge, "Update");
        Check(Input.GetKeyDown(KeyCode.R) && search.Text == "RPG", "opt out");
        plugin.Enabled = true;
        search.enabled = false;
        Check(Input.GetKey(KeyCode.Tab), "inactive target");
        search.enabled = true;
        Application.platform = RuntimePlatform.WindowsPlayer;
        var keyboard = Keyboard.current = new Keyboard();
        Send(bridge, "Update");
        plugin.Enabled = false;
        keyboard.Type('X');
        Check(Input.GetKeyDown(KeyCode.R) && search.Text == "RPG", "instant release while typing");
        plugin.Enabled = true;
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
        CheckShortcutQueries(false);
        Check(Input.GetKeyDown(KeyCode.R) && Input.GetKeyDown(KeyCode.G) && backspace.wasReleasedThisFrame &&
              search.Text == "RPG", "closed shortcuts and detached listener");
        Send(bridge, "OnEnable");
        plugin.Disable();
        Check(Input.GetKeyDown("r") && Input.GetKeyUp(KeyCode.G) && Plugin.Failure == null, "plug-in disabled");
        Send(bridge, "OnDisable");
        Console.WriteLine("Passed keyboard shortcut, typing, editing, nested modal and lifecycle checks.");
    }
}
