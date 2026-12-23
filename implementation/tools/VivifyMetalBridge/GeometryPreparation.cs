// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bsmac {
    // Only touches Metal-tagged prefab renderers in the validated map bundle.
    // The source mesh can be shared by ordinary scenery, arrows or colliders.
    public sealed class GeometryPreparation : MonoBehaviour {
        readonly Dictionary<(int mesh, int slot, string kind, float tessellation, Vector4 dimensions), Mesh> cache = new();
        AssetBundle owner;
        int vertices;

        [Serializable]
        sealed class Receipt {
            public int schemaVersion = 0, linkedMetalPipelines = 0;
            public string sourceSha256 = "", outputSha256 = "", compatibility = "";
            public string[] geometryProfiles = null;
            public string geometryInputSha256 = "";
        }

        internal static void Apply(AssetBundle bundle, string path, string original, string converted) {
            if (bundle == null) return;
            GeometryPreparation instance = null;
            try {
                // Ordinary maps never need a second prefab traversal. Only
                // expand profiles the worker verified in this exact pair.
                var parent = Directory.GetParent(path)?.Parent;
                if (parent == null || Path.GetFileName(path) != "asset.bundle") return;
                var file = new FileInfo(Path.Combine(parent.FullName, "receipt.json"));
                if (!file.Exists || file.Length > 16384) return;
                var receipt = JsonUtility.FromJson<Receipt>(File.ReadAllText(file.FullName));
                if (receipt == null || receipt.schemaVersion != 3 || receipt.compatibility != "translated" ||
                    receipt.linkedMetalPipelines <= 0 || receipt.sourceSha256 != original ||
                    receipt.outputSha256 != converted || receipt.geometryProfiles == null ||
                    receipt.geometryProfiles.Length == 0 || receipt.geometryProfiles.Length > 6) return;
                var allowed = new HashSet<string>(receipt.geometryProfiles);
                var inputFile = new FileInfo(Path.Combine(file.DirectoryName, "Converted", "geometry.bin"));
                if (!inputFile.Exists || inputFile.Length > GeometryInputs.Limit ||
                    (inputFile.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Missing geometry inputs. Refresh with the matching converter.");
                var inputs = GeometryInputs.Read(File.ReadAllBytes(inputFile.FullName), receipt.geometryInputSha256, allowed);
                var visited = new HashSet<int>();
                foreach (var prefab in bundle.LoadAllAssets<GameObject>()) {
                    if (prefab == null) continue;
                    foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true)) {
                        if (!visited.Add(renderer.GetInstanceID())) continue;
                        var materials = renderer.sharedMaterials;
                        for (int slot = 0; slot < materials.Length; ++slot) {
                            Material mat = materials[slot];
                            if (mat == null || mat.shader == null) continue;
                            string kind = mat.GetTag("BsmacGeometry", false, "");
                            if (!allowed.Contains(kind) || !Known(kind, mat.shader.name)) continue;
                            try {
                                if (instance == null) {
                                    instance = new GameObject("Bsmac Vivify geometry").AddComponent<GeometryPreparation>();
                                    DontDestroyOnLoad(instance.gameObject);
                                    instance.owner = bundle;
                                    instance.StartCoroutine(instance.ReleaseAfterMap());
                                }
                                if (mat.GetTag("BsmacMeshSHA256", false, "") != receipt.geometryInputSha256)
                                    throw new InvalidDataException("Packet does not match the verified map");
                                instance.Prepare(renderer, slot, kind, mat, inputs);
                            } catch (Exception error) {
                                Debug.LogWarning($"[BsmacGeometry] {kind} {renderer.name}: {error.Message}");
                            }
                            break;
                        }
                    }
                }
                if (instance != null)
                    Debug.Log($"[BsmacGeometry] Prepared {instance.cache.Count} distinct meshes ({instance.vertices} vertices)");
            } catch (Exception error) {
                Debug.LogWarning("[BsmacGeometry] Unable to prepare geometry: " + error.Message);
            }
        }

        static bool Known(string kind, string shader) => kind switch {
            "blade3" => shader == "Roystan/Grass",
            "blade7" => shader == "Bytesized/Grass",
            "cut12" => shader == "Vilar/GeometryDissolve",
            "outline12" => shader == "Vilar/GeometryDissolveOutline",
            "light8" => shader == "AreaLit/LightMesh",
            "quad4" => shader == "AshleyScarlet/ParticleScreen/Visualizer",
            _ => false
        };

        void Prepare(MeshRenderer renderer, int slot, string kind, Material mat,
                     Dictionary<(string kind, string name), GeometryInputs> inputs) {
            var filter = renderer.GetComponent<MeshFilter>();
            var original = filter == null ? null : filter.sharedMesh;
            // Do not request arrays from Unity. isReadable is insufficient
            // when the original player bundle has stripped its CPU buffers.
            if (original == null || !inputs.TryGetValue((kind, original.name), out var source))
                throw new InvalidDataException("Missing verified geometry for this mesh");
            int part = source.PartForSlot(slot);
            float tessellation = 1f;
            if (kind == "blade7" && mat.HasProperty("_BaseStages") && mat.HasProperty("_MaxStages"))
                tessellation = GeometryTopology.NearStages(mat.GetFloat("_BaseStages"), mat.GetFloat("_MaxStages"));
            else if (kind == "blade3" && mat.HasProperty("_TessellationUniform"))
                tessellation = mat.GetFloat("_TessellationUniform");
            // The inspected grass has separate field, tree and lawn sizes. Its
            // chart animates wind, colors and fog, never these four dimensions.
            Vector4 dimensions = default;
            if (kind == "blade3") {
                dimensions = new Vector4(mat.GetFloat("_BladeHeight"), mat.GetFloat("_BladeHeightRandom"),
                                         mat.GetFloat("_BladeWidth"), mat.GetFloat("_BladeWidthRandom"));
            }
            var key = (original.GetInstanceID(), slot, kind, tessellation, dimensions);
            if (!cache.TryGetValue(key, out Mesh mesh)) {
                if (cache.Count >= 48 || vertices > 3500000) throw new InvalidOperationException("Map geometry budget exceeded");
                mesh = new Mesh { name = source.Name + " (Metal)", indexFormat = IndexFormat.UInt32 };
                try {
                    if (kind == "quad4") GeometryExpansion.Points(source, mesh, slot);
                    else GeometryExpansion.Surface(source, mesh, slot, kind, tessellation, dimensions);
                    if (mesh.vertexCount > 3500000 - vertices)
                        throw new InvalidOperationException("Map vertex budget exceeded");
                    vertices = checked(vertices + mesh.vertexCount);
                    int produced = mesh.vertexCount;
                    mesh.UploadMeshData(true);
                    cache.Add(key, mesh);
                    Debug.Log($"[BsmacGeometry] {kind} {source.Name} slot {slot} input={source.InputCount(part)} " +
                        $"vertices={produced}");
                } catch {
                    Destroy(mesh);
                    throw;
                }
            }
            // The translated instance array only describes two transforms.
            // Draw each patch with its own object matrix, still sharing the mesh.
            if (kind == "blade3") mat.enableInstancing = false;
            filter.sharedMesh = mesh;
        }

        IEnumerator ReleaseAfterMap() {
            while (owner != null) yield return new WaitForSecondsRealtime(1f);
            Destroy(gameObject);
        }

        void OnDestroy() {
            foreach (var mesh in cache.Values) if (mesh != null) Destroy(mesh);
            cache.Clear();
        }
    }
}
