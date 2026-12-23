// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Reflection;
using UnityEngine;

namespace Bsmac.AvatarRendering {
    // Optional plugins expose their scene objects through internal types in 1.40.8.
    sealed class Spectator {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static Type Resolve(string name) {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies()) {
                var type = assembly.GetType(name);
                if (type != null) return type;
            }
            return null;
        }
        static readonly Type managerType = Resolve("BeatLeader.Replayer.Emulation.VirtualPlayersManager");
        static readonly Type viewType = Resolve("BeatLeader.Replayer.ViewableCameraController");
        static readonly Type camType = Resolve("Camera2.Behaviours.Cam2");
        static readonly FieldInfo rig = managerType?.GetField("_playerTransforms", Members);
        static readonly FieldInfo head = rig?.FieldType.GetField("_headTransform", Members);
        static readonly FieldInfo left = rig?.FieldType.GetField("_leftHandTransform", Members);
        static readonly FieldInfo right = rig?.FieldType.GetField("_rightHandTransform", Members);
        static readonly PropertyInfo priority = managerType?.GetProperty("PriorityPlayer", Members);
        static readonly PropertyInfo selected = viewType?.GetProperty("SelectedView", Members);
        static readonly PropertyInfo camera = viewType?.GetProperty("Camera", Members);
        static readonly PropertyInfo settings = camType?.GetProperty("settings", Members);
        Behaviour manager, view;
        public bool Replay => manager != null || view != null;

        static Behaviour Find(Type type) => type == null ? null : UnityEngine.Object.FindObjectOfType(type) as Behaviour;
        public void Refresh() {
            if (manager == null) manager = Find(managerType);
            if (view == null) view = Find(viewType);
        }
        public bool Recorded(out Transform h, out Transform l, out Transform r) {
            h = l = r = null;
            if (manager == null || priority?.GetValue(manager) == null) return false;
            var player = rig?.GetValue(manager) as Component;
            if (player == null) return false;
            h = head?.GetValue(player) as Transform;
            l = left?.GetValue(player) as Transform;
            r = right?.GetValue(player) as Transform;
            return h != null && l != null && r != null;
        }
        public string ReplayView(Camera c) => view != null && camera?.GetValue(view) as Camera == c
            ? selected?.GetValue(view)?.GetType().FullName : null;

        public bool Positionable(Camera c) {
            if (camType == null || c.name != "Cam") return false;
            var owner = c.GetComponentInParent(camType);
            if (owner == null) return false;
            var config = settings?.GetValue(owner);
            if (config == null) return false;
            var type = config.GetType();
            return (type.GetField("type", Members)?.GetValue(config) ??
                type.GetProperty("type", Members)?.GetValue(config))?.ToString() == "Positionable";
        }
    }
}
