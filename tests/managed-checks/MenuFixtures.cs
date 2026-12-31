// SPDX-License-Identifier: AGPL-3.0-only
// In-memory doubles for the optional Unity, BSML and IPA surfaces used by Settings.cs.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MultiplayerCosmetics;

namespace IPA {
    public sealed class OnDisableAttribute : Attribute {}
    namespace Config {
        public class Config {}
        namespace Stores {
            static class Fixtures {
                public static T Generated<T>(this Config config) where T : new() => new T();
            }
        }
    }
}

namespace BeatSaberMarkupLanguage {
    namespace Attributes {
        public sealed class UIValueAttribute : Attribute {
            public UIValueAttribute(string name) { Name = name; }
            public string Name { get; }
        }
    }
    namespace Util {
        public static class MainMenuAwaiter {
            internal static TaskCompletionSource Ready = new();
            public static Task WaitForMainMenuAsync() => Ready.Task;
        }
    }
    namespace Settings {
        public class BSMLSettings {
            public static BSMLSettings Instance { get; set; }
            readonly HashSet<object> menus = new();
            public HashSet<object> Menus { get { lock (menus) return new(menus); } }
            public void RemoveSettingsMenu(object host) { lock (menus) menus.Remove(host); }
            public void AddSettingsMenu(string name, string file, object host) {
                bool keyboard = host is PhysicalKeyboard.Plugin;
                if ((!keyboard && !(host is Plugin)) ||
                    name != (keyboard ? "Physical Keyboard" : "Multiplayer Cosmetics") ||
                    file != host.GetType().Namespace + ".Settings.bsml")
                    throw new Exception("settings menu routed to the wrong plugin");
                lock (menus) if (!menus.Add(host)) throw new Exception("repeated settings row");
            }
        }
    }
}
namespace UnityEngine {
    public static class Object {
        public static T[] FindObjectsOfType<T>() => new[] { Registry<T>.Active };
        internal static class Registry<T> { internal static readonly T Active = Activator.CreateInstance<T>(); }
    }
    namespace SceneManagement {
        public record Scene(string name);
        public static class SceneManager {
            public static event Action<Scene, Scene> activeSceneChanged;
            public static void Switch(string scene) => activeSceneChanged?.Invoke(new Scene("game"), new Scene(scene));
        }
    }
}
namespace MultiplayerCosmetics {
    internal class RemoteNote {
        public RemoteKind Changed;
        public void Refresh(RemoteKind mask) => Changed |= mask;
        public void Clear() => Changed = 0;
    }
    internal class RemoteWall {
        public int Calls;
        public void Refresh() => ++Calls;
        public void Restore() => Calls = 0;
    }
    internal class RemoteVisual {
        public int Calls;
        public void Refresh() => ++Calls;
        public void Stop() => Calls = 0;
    }
    public sealed partial class Plugin {
        static class Harmony { public static void UnpatchSelf() {} }
        static readonly TestLog log = new();
        sealed class TestLog {
            public void Info(string text) {}
            public void Warn(string text) => throw new Exception(text);
        }
        static readonly HashSet<System.Reflection.MethodInfo> Patched = new();
        static readonly object[] localSabers = new object[2], localContainers = new object[2];
        static object noteLoader = new();
        internal static bool Running { get; private set; }
        public static Exception Failure;
        internal static void ReportOnce(string source, Exception error) => Failure = error;
        public void Start() {
            if (noteLoader == null) noteLoader = new();
            Running = true;
            RegisterSettings();
        }
    }
}
