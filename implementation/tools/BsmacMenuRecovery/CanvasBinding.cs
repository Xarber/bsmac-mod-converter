// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using HMUI;
using UnityEngine;

namespace BsmacMenuRecovery {
    internal static class CanvasBinding {
        static readonly List<(CurvedCanvasSettings view, int expires, Action<string> log)> Pending = new();

        internal static bool TryBind(CurvedCanvasSettings view) {
            var canvas = view.canvas ?? view.GetComponent<Canvas>();
            if (canvas == null) return false;
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord2;
            view.SetAllDirty();
            return true;
        }

        internal static void Defer(CurvedCanvasSettings view, Action<string> log) {
            if (Pending.Count == 0) Canvas.preWillRenderCanvases += Retry;
            Pending.Add((view, Time.frameCount + 120, log));
        }

        static void Retry() {
            for (int i = Pending.Count - 1; i >= 0; --i) {
                var item = Pending[i];
                if (item.view != null) {
                    if (TryBind(item.view)) item.log("Restored curved channels after menu attachment.");
                    else if (Time.frameCount < item.expires) continue;
                    else item.log("A detached curved menu never received a canvas.");
                }
                Pending.RemoveAt(i);
            }
            if (Pending.Count == 0) Clear();
        }

        internal static void Clear() {
            Canvas.preWillRenderCanvases -= Retry;
            Pending.Clear();
        }
    }
}
