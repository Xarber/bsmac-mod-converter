// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HMUI;
using IPA;
using UnityEngine;

namespace BsmacMenuRecovery {
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin {
        static readonly Harmony Hooks = new Harmony("it.xcenter.bsmac.menu-recovery");
        static IPA.Logging.Logger log;
        static Type animationType;
        static readonly string PacketPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "Application Support", "bsmac", "mod-converter", "automatic", "menu-logo.frames");

        [Init]
        public Plugin(IPA.Logging.Logger logger) {
            log = logger;
            if (Environment.OSVersion.Platform != PlatformID.Unix && Environment.OSVersion.Platform != PlatformID.MacOSX)
                return;
            if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX))
                return;
            Install(typeof(CurvedCanvasSettings), "a927fbc25e9c4a38a9946a2535853bad", "Start", nameof(BeforeStart));
            if (!File.Exists(PacketPath)) return;
            // Do not load an optional disabled mod or touch its native libraries.
            var sdk = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "ChatPlexSDK_BS");
            animationType = sdk?.GetType("CP_SDK.Animation.AnimationInfo");
            if (animationType != null)
                Install(sdk.GetType("CP_SDK.Animation.WEBP.WEBPDecoder"), "99a6d6f4a2f64a94978d2a0dde2d0459",
                        "Process", nameof(BeforeIcon));
        }

        static void Install(Type type, string moduleId, string method, string prefix) {
            try {
                if (type == null || type.Module.ModuleVersionId.ToString("N") != moduleId) {
                    log.Warn("Unrecognized menu component. Skipping " + prefix);
                    return;
                }
                var target = AccessTools.DeclaredMethod(type, method);
                if (target == null) throw new MissingMethodException();
                Hooks.Patch(target, prefix: new HarmonyMethod(typeof(Plugin), prefix));
                log.Info("Enabled menu recovery for " + type.Name);
            } catch (Exception e) {
                log.Warn("Unable to enable " + prefix + " (" + e.GetType().Name + ")");
            }
        }

        static bool BeforeStart(CurvedCanvasSettings __instance) {
            if (__instance == null || __instance.canvas != null) return true;
            // Graphic.canvas skips disabled canvases. Use the actual host, never
            // an unrelated root, and preserve the scene's enabled state and layout.
            __instance.raycastTarget = false;
            if (CanvasBinding.TryBind(__instance)) {
                log.Info("Restored curved channels on an inactive menu canvas.");
            } else {
                CanvasBinding.Defer(__instance, message => log.Info(message));
            }
            return false;
        }

        static bool BeforeIcon(byte[] __0, object __1) {
            if (!(__1 is Delegate callback) || animationType == null || !MenuIcon.Matches(__0)) return true;
            object info;
            try {
                info = MenuIcon.Load(PacketPath, animationType);
            } catch (Exception e) {
                log.Warn("Could not read the local menu animation (" + e.GetType().Name + ")");
                return true;
            }
            // The SDK callback queues the texture upload on its Unity coroutine.
            // Never run either decoder or the callback a second time.
            try {
                callback.DynamicInvoke(info);
                log.Info("Queued the local ChatPlex loading animation.");
            } catch (Exception e) {
                log.Warn("Could not queue the loading animation (" + e.GetType().Name + ")");
            }
            return false;
        }

        [OnEnable] public void Enable() { }

        [OnDisable]
        public void Disable() {
            CanvasBinding.Clear();
            Hooks.UnpatchSelf();
        }
    }
}
