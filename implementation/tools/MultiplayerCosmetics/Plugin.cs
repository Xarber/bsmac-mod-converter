// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using IPA;
using UnityEngine;

namespace MultiplayerCosmetics {
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed partial class Plugin {
        static IPA.Logging.Logger log;
        static object noteLoader;
        static readonly Component[] localSabers = new Component[2];
        static readonly Component[] localContainers = new Component[2];
        static readonly System.Collections.Generic.HashSet<MethodInfo> Patched = new();
        static readonly Harmony Harmony = new Harmony("it.xcenter.bsmac.multiplayer-cosmetics");
        static Type WallLoader => AccessTools.TypeByName("CustomWalls.Utilities.MaterialAssetLoader");

        [Init]
        public Plugin(IPA.Logging.Logger logger, IPA.Config.Config config) {
            log = logger;
            LoadSettings(config);
        }

        internal static bool Running { get; private set; }

        [OnEnable]
        public void Enable() {
            Running = true;
            Patch("CustomNotes.Managers.NoteAssetLoader", "Initialize", nameof(NoteLoaderReady));
            Patch("MultiplayerConnectedPlayerGameNoteController", "Init", nameof(NoteReady), 4);
            Patch("MultiplayerConnectedPlayerBombNoteController", "Init", nameof(BombReady), 2);
            Patch("MultiplayerConnectedPlayerObstacleController", "Init", nameof(WallReady), 2);
            RegisterSettings();
            Patch("CustomSabersLite.Components.LiteSaberModelController", "PreInit", nameof(LocalSaberReady), 2);
            Patch("SaberModelContainer", "Start", nameof(SaberReady));
            Patch("UIKeyboard", "Awake", nameof(KeyboardReady));
            Patch("HMUI.UIKeyboard", "Awake", nameof(KeyboardReady));
            Patch("BeatSaberMarkupLanguage.Components.ModalKeyboard", "OnEnable", nameof(KeyboardReady));
            const string chatKeyboard = "CP_SDK.UI.Modals.Keyboard";
            if (AccessTools.TypeByName(chatKeyboard) != null) {
                Patch(chatKeyboard, "OnShow", nameof(ChatKeyboardShown));
                Patch(chatKeyboard, "OnClose", nameof(ChatKeyboardClosed));
            }
            InstallShortcutGuards();
            log.Info("Multiplayer Cosmetics startup completed.");
        }

        static void Patch(string typeName, string methodName, string hook, int count = 0) {
            try {
                var type = AccessTools.TypeByName(typeName);
                var method = type?.GetMethods(AccessTools.allDeclared)
                    .SingleOrDefault(candidate => candidate.Name == methodName && candidate.GetParameters().Length == count);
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
        static object StaticProperty(Type type, string name) =>
            type == null ? null : AccessTools.Property(type, name)?.GetValue(null);
        internal static object Field(object value, string name) =>
            value == null ? null : AccessTools.Field(value.GetType(), name)?.GetValue(value);
        static object Selection(object list, object index) =>
            list is IList items && index is int selected && selected >= 0 && selected < items.Count ? items[selected] : null;
        static void NoteLoaderReady(object __instance) => noteLoader = __instance;

        static void NoteReady(Component __instance, object __0) => ApplyNote(__instance, __0, false);

        static void BombReady(Component __instance, object __0) => ApplyNote(__instance, __0, true);

        internal static void ApplyNote(Component __instance, object __0, bool bomb) {
            try {
                var existing = __instance.GetComponent<RemoteNote>() ?? __instance.gameObject.AddComponent<RemoteNote>();
                existing.Bind(__instance, __0, bomb);
                if (!Running || !Options.Allows(bomb ? RemoteKind.Bombs : RemoteKind.Blocks)) { existing.Clear(); return; }
                var color = Property(__0, "colorType")?.ToString();
                var direction = Property(__0, "cutDirection")?.ToString();
                if (!bomb && color != "ColorA" && color != "ColorB") { existing?.Clear(); return; }
                var selection = Property(noteLoader, "CustomNoteSelected") is true
                    ? Selection(Property(noteLoader, "CustomNoteObjects"), Property(noteLoader, "SelectedNoteIdx")) : null;
                var side = color == "ColorA" ? "Left" : "Right";
                var prefab = Property(selection, bomb ? "NoteBomb" : "Note" + (direction == "Any" ? "Dot" : "") + side) as GameObject;
                var anchor = Field(__instance, "_noteTransform") as Transform;
                var cube = anchor == null ? null : anchor.Find("NoteCube");
                if (prefab == null || anchor == null) { existing?.Clear(); return; }

                var visualsType = AccessTools.TypeByName("ColorNoteVisuals");
                var stock = visualsType == null ? null : __instance.GetComponentInChildren(visualsType, true);
                var tint = !bomb && Field(stock, "_noteColor") is Color noteColor ? (Color?)noteColor : null;
                var descriptor = Property(selection, "Descriptor");
                float strength = Field(descriptor, "NoteColorStrength") is float multiplier ? multiplier : 1f;
                var config = Field(noteLoader, "config");
                var sizeMethod = config == null ? null : AccessTools.Method(config.GetType(), "GetNoteSize");
                float size = sizeMethod?.Invoke(config, null) is float customSize ? customSize : 1f;
                existing.Apply(prefab, cube ?? anchor, 0.4f * size, tint, strength);
            } catch (Exception e) { ReportOnce(bomb ? "bomb" : "note", e); }
        }

        internal static void WallReady(Component __instance) {
            try {
                var old = __instance.GetComponent<RemoteWall>() ?? __instance.gameObject.AddComponent<RemoteWall>();
                old.Controller = __instance;
                old.Restore();
                if (!Running || !Options.Allows(RemoteKind.Walls)) return;
                var loader = WallLoader;
                var selection = Selection(StaticProperty(loader, "CustomMaterialObjects"), StaticProperty(loader, "SelectedMaterial"));
                var selected = Property(selection, "MaterialRenderer") as Renderer;
                var setter = __instance.GetComponentInChildren(AccessTools.TypeByName("ObstacleMaterialSetter"), true);
                var core = Field(setter, "_obstacleCoreRenderer") as Renderer;
                if (selected == null || core == null || Equals(Property(selection, "FileName"),
                    Property(StaticProperty(AccessTools.TypeByName("CustomWalls.Data.CustomMaterial"), "DefaultMaterial"), "FileName"))) return;
                var materials = selected.sharedMaterials;
                if (materials.Length == 0 || materials.Any(m => m == null || m.shader == null || !m.shader.isSupported)) return;
                var descriptor = Property(selection, "Descriptor");
                var model = Property(selection, "MaterialMeshFilter") as MeshFilter;
                old.Apply(core, selected, model, descriptor);
            } catch (Exception e) { ReportOnce("wall", e); }
        }

        static void LocalSaberReady(Component __instance, object __1) {
            try {
                var remote = AccessTools.TypeByName("MultiplayerConnectedPlayerFacade");
                if (remote == null || __instance.GetComponentInParent(remote) != null) return;
                var hand = Property(__1, "saberType")?.ToString();
                if (hand == "SaberA") localSabers[0] = __instance;
                if (hand == "SaberB") localSabers[1] = __instance;
            } catch (Exception e) { ReportOnce("local saber", e); }
        }

        // Some installations attach the model after SaberModelContainer.Start.
        // Look only under the matching local hand, never under a remote avatar.
        static Component FindLocalSaber(int hand) {
            var model = localSabers[hand];
            if (model != null) return model;
            var container = localContainers[hand];
            if (container == null) return null;
            var type = AccessTools.TypeByName("CustomSabersLite.Components.LiteSaberModelController");
            return type == null ? null : localSabers[hand] = container.GetComponentInChildren(type, true);
        }

        static void SaberReady(Component __instance) {
            try {
                var saber = Field(__instance, "_saber");
                var side = Property(saber, "saberType")?.ToString();
                if (side != "SaberA" && side != "SaberB") return;
                int hand = side == "SaberA" ? 0 : 1;
                var remote = AccessTools.TypeByName("MultiplayerConnectedPlayerFacade");
                if (remote == null) return;
                if (__instance.GetComponentInParent(remote) == null) {
                    localContainers[hand] = __instance;
                    FindLocalSaber(hand);
                    return;
                }
                var controller = __instance.GetComponentInChildren(AccessTools.TypeByName("SaberModelController"), true);
                var manager = Field(controller, "_colorManager");
                var colorType = AccessTools.TypeByName("ColorType");
                var lookup = manager == null || colorType == null ? null :
                    AccessTools.Method(manager.GetType(), "ColorForType", new[] { colorType });
                var tint = lookup?.Invoke(manager, new[] { Enum.Parse(colorType, hand == 0 ? "ColorA" : "ColorB") }) as Color?;
                var visual = __instance.GetComponent<RemoteVisual>() ?? __instance.gameObject.AddComponent<RemoteVisual>();
                visual.Tint = tint;
                visual.Source = () => FindLocalSaber(hand);
                visual.Refresh();
            } catch (Exception e) { ReportOnce("saber", e); }
        }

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
            if (Reported.Add(feature)) log.Warn("Multiplayer Cosmetics " + feature + ": " + e.Message);
        }
    }
}
