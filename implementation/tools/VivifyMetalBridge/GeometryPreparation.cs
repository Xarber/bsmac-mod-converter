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
        readonly Dictionary<(int mesh, int slot, string kind, float tessellation), Mesh> cache = new();
        AssetBundle owner;
        int vertices;

        [Serializable]
        sealed class Receipt {
            public int schemaVersion = 0, linkedMetalPipelines = 0;
            public string sourceSha256 = "", outputSha256 = "", compatibility = "";
            public string[] geometryProfiles = null;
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
                                instance.Prepare(renderer, slot, kind, mat);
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

        void Prepare(MeshRenderer renderer, int slot, string kind, Material mat) {
            var filter = renderer.GetComponent<MeshFilter>();
            var source = filter == null ? null : filter.sharedMesh;
            if (source == null || slot >= source.subMeshCount || !source.isReadable || source.vertexCount > 100000)
                throw new InvalidOperationException("Unexpected source mesh, slot or readability");
            float tessellation = mat.HasProperty("_TessellationUniform") ? mat.GetFloat("_TessellationUniform") : 1f;
            var key = (source.GetInstanceID(), slot, kind, tessellation);
            if (!cache.TryGetValue(key, out Mesh mesh)) {
                if (cache.Count >= 48 || vertices > 3500000) throw new InvalidOperationException("Map geometry budget exceeded");
                mesh = new Mesh { name = source.name + " (Metal)", indexFormat = IndexFormat.UInt32 };
                try {
                    if (kind == "quad4") Points(source, mesh, slot);
                    else Surface(source, mesh, slot, kind, tessellation);
                    if (mesh.vertexCount > 3500000 - vertices)
                        throw new InvalidOperationException("Map vertex budget exceeded");
                    vertices = checked(vertices + mesh.vertexCount);
                    mesh.UploadMeshData(true);
                    cache.Add(key, mesh);
                } catch {
                    Destroy(mesh);
                    throw;
                }
            }
            filter.sharedMesh = mesh;
        }

        static void Points(Mesh source, Mesh target, int slot) {
            int count = checked((int)source.GetIndexCount(slot));
            if (source.subMeshCount != 1 || source.vertexCount != 1 || source.GetTopology(slot) != MeshTopology.Points)
                throw new InvalidOperationException("Expected repeated point primitives");
            int[] indices = GeometryTopology.Indices(4, count);
            var positions = new Vector3[count * 4];
            var point = source.vertices[0];
            if (point != Vector3.zero)
                for (int i = 0; i < positions.Length; i++) positions[i] = point;
            target.vertices = positions;
            target.SetIndices(indices, MeshTopology.Triangles, 0, false);
            var bounds = source.bounds;
            bounds.Expand(200f);
            target.bounds = bounds;
        }

        static void Surface(Mesh source, Mesh target, int slot, string kind, float tessellation) {
            int width = GeometryTopology.Width(kind);
            bool grass = width == 3 || width == 7;
            bool light = width == 8;
            if (source.subMeshCount > 8 || source.GetTopology(slot) != MeshTopology.Triangles ||
                source.GetIndexCount(slot) > 3 * (grass ? GeometryTopology.MaxGrass : GeometryTopology.MaxTriangles))
                throw new InvalidOperationException("Unexpected surface topology or size");
            for (int part = 0; part < source.subMeshCount; ++part)
                if (source.GetIndexCount(part) > 3 * GeometryTopology.MaxGrass)
                    throw new InvalidOperationException("Submesh exceeds geometry budget");
            int[] triangles = source.GetTriangles(slot);
            int faces = triangles.Length / 3;
            var roots = grass ? GeometryTopology.Roots(faces, tessellation, width == 7) : null;
            int groups = checked(faces * (roots?.Length ?? 1));
            Vector3[] p = source.vertices, n = source.normals;
            Vector4[] t = source.tangents;
            Vector2[] uv = source.uv;
            bool keep = source.subMeshCount > 1;
            int first = keep ? ((p.Length + width - 1) / width) * width : 0;
            int count = checked(first + groups * width);
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var tangents = new Vector4[count];
            var coords = new Vector2[count];
            var packed = new List<Vector4>[6];
            if (!grass) {
                for (int j = 0; j < packed.Length; j++) {
                    packed[j] = new List<Vector4>(count);
                    for (int i = 0; i < first; ++i) packed[j].Add(default);
                }
            }
            Vector3 Normal(int i) => n.Length == p.Length ? n[i] : Vector3.up;
            Vector4 Tangent(int i) => t.Length == p.Length ? t[i] : new Vector4(1, 0, 0, 1);
            Vector2 UV(int i) => uv.Length == p.Length ? uv[i] : Vector2.zero;
            void Corner(int j, int i) {
                var normal = Normal(i);
                var tangent = Tangent(i);
                var tex = UV(i);
                packed[j].Add(new Vector4(p[i].x, p[i].y, p[i].z, normal.x));
                packed[j + 1].Add(new Vector4(normal.y, normal.z, tangent.x, tangent.y));
                packed[j + 2].Add(new Vector4(tangent.z, tangent.w, tex.x, tex.y));
            }
            void Copy(int dest, int i) {
                positions[dest] = p[i];
                normals[dest] = Normal(i);
                tangents[dest] = Tangent(i);
                coords[dest] = UV(i);
            }
            if (keep) for (int i = 0; i < p.Length; i++) Copy(i, i);
            int v = first;
            for (int f = 0; f < triangles.Length; f += 3) {
                int a = triangles[f], b = triangles[f + 1], c = triangles[f + 2];
                if (grass) {
                    foreach (var root in roots) {
                        var pos = p[a] * root.a + p[b] * root.b + p[c] * root.c;
                        var normal = Normal(a) * root.a + Normal(b) * root.b + Normal(c) * root.c;
                        var tangent = Tangent(a) * root.a + Tangent(b) * root.b + Tangent(c) * root.c;
                        for (int i = 0; i < width; ++i, ++v) {
                            positions[v] = pos;
                            normals[v] = normal;
                            tangents[v] = tangent;
                        }
                    }
                } else {
                    for (int i = 0; i < width; i++, v++) {
                        // Retain ABC for the regular forward pass. Remaining
                        // triangles collapse in that pass only.
                        int offset = light ? (i == 2 ? 2 : i == 1 || i == 3 ? 1 : 0) : 0;
                        Copy(v, triangles[f + offset]);
                        Corner(0, triangles[f + (offset + 1) % 3]);
                        Corner(3, triangles[f + (offset + 2) % 3]);
                    }
                }
            }
            if (v != count) throw new InvalidOperationException("Geometry vertex count mismatch");
            target.vertices = positions;
            target.normals = normals;
            target.tangents = tangents;
            target.uv = coords;
            if (!grass) for (int j = 0; j < packed.Length; ++j) target.SetUVs(j + 1, packed[j]);
            target.subMeshCount = source.subMeshCount;
            for (int i = 0; i < source.subMeshCount; ++i) {
                if (i == slot)
                    target.SetIndices(GeometryTopology.Indices(width, groups, first), MeshTopology.Triangles, slot, false);
                else target.SetIndices(source.GetIndices(i), source.GetTopology(i), i, false);
            }
            var bounds = source.bounds;
            if (!light) bounds.Expand(Math.Max(0.5f, bounds.size.magnitude * 0.1f));
            target.bounds = bounds;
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
