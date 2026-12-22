// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Bsmac {
    public sealed class RenderDiagnostics : MonoBehaviour {
        static readonly string Marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "Application Support", "bsmac", "mod-converter", "automatic", "render-diagnostics");
        const int Limit = 48;
        string label;
        AssetBundle bundle;
        string filter;
        readonly HashSet<string> reported = new();
        readonly HashSet<string> cameras = new();

        internal static void Observe(string original, string derivative, AssetBundle bundle) {
            try {
                if (bundle == null || !File.Exists(Marker)) return;
                var observer = new GameObject("Bsmac Vivify shader diagnostics").AddComponent<RenderDiagnostics>();
                DontDestroyOnLoad(observer.gameObject);
                observer.bundle = bundle;
                observer.label = Path.GetFileName(Path.GetDirectoryName(original)) + " / " + Path.GetFileName(derivative);
                observer.filter = new FileInfo(Marker).Length <= 1024 ? File.ReadAllText(Marker).Trim() : "";
                observer.StartCoroutine(observer.Sample());
            } catch (Exception error) {
                Debug.LogWarning("[BsmacRender] Unable to start shader diagnostics: " + error.Message);
            }
        }

        IEnumerator Sample() {
            // Keep checking late drops, without inspecting every frame. Observe
            // actual render callbacks for just one frame per sample.
            for (int sample = 0; sample < 32; ++sample) {
                yield return new WaitForSecondsRealtime(sample == 0 ? 3f : sample == 1 ? 8f : 15f);
                if (bundle == null || reported.Count >= Limit) break;
                Camera.onPostRender += CameraSample;
                yield return null;
                Camera.onPostRender -= CameraSample;
                if (bundle == null || reported.Count >= Limit) break;
                try {
                    foreach (var renderer in FindObjectsOfType<Renderer>()) {
                        if (reported.Count >= Limit) break;
                        if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                        Report(renderer);
                    }
                } catch (Exception error) {
                    Debug.LogWarning("[BsmacRender] Material inspection stopped: " + error.Message);
                    break;
                }
            }
            Debug.Log("[BsmacRender] " + label + " sampled renderer diagnostics=" + reported.Count);
            Destroy(gameObject);
        }

        void OnDisable() => Camera.onPostRender -= CameraSample;

        static string Describe(Texture texture) => texture == null ? "unbound" :
            $"{texture.width}x{texture.height}/{texture.dimension}/{texture.graphicsFormat}";

        void CameraSample(Camera cam) {
            if (cam == null || cameras.Count >= 24) return;
            try {
                var line = $"{cam.name} stereo={cam.stereoEnabled} hdr={cam.allowHDR} " +
                    $"depthMode={cam.depthTextureMode} depthEnabled={Shader.IsKeywordEnabled("DEPTH_TEXTURE_ENABLED")} " +
                    $"depth={Describe(Shader.GetGlobalTexture("_CameraDepthTexture"))} " +
                    $"bloomPrepass={Describe(Shader.GetGlobalTexture("_BloomPrePassTexture"))}";
                if (cameras.Add(line)) Debug.Log("[BsmacCamera] " + label + " | " + line);
            } catch (Exception error) {
                Camera.onPostRender -= CameraSample;
                Debug.LogWarning("[BsmacCamera] Inspection skipped: " + error.GetType().Name);
            }
        }

        void Report(Renderer renderer) {
            var materials = renderer.sharedMaterials;
            for (int slot = 0; slot < materials.Length && reported.Count < Limit; ++slot) {
                var material = materials[slot];
                if (material == null) {
                    var missing = renderer.name + " missing material in slot " + slot;
                    if (reported.Add(missing)) Debug.LogWarning("[BsmacRender] " + label + " | " + missing);
                    continue;
                }
                var shader = material.shader;
                string shaderName = shader == null ? "<missing>" : shader.name;
                bool supported = shader != null && shader.isSupported;
                bool errorShader = shaderName == "Hidden/InternalErrorShader";
                bool matchesFilter = filter.Length > 0 && shaderName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
                if (supported && !errorShader && !matchesFilter && material.passCount > 0) continue;
                string hierarchy = renderer.name;
                for (var node = renderer.transform.parent; node != null && hierarchy.Length < 256; node = node.parent)
                    hierarchy = node.name + "/" + hierarchy;
                var keywords = material.shaderKeywords ?? Array.Empty<string>();
                string line = $"{hierarchy} slot={slot} material={material.name} shader={shaderName} " +
                    $"supported={supported} passes={material.passCount} keywords={string.Join(",", keywords)}";
                if (reported.Add(line)) Debug.LogWarning("[BsmacRender] " + label + " | " + line);
            }
        }
    }
}
