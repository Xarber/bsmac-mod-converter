// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Bsmac {
    // All values originate in the checked packet. The destination mesh is
    // write-only, including in the regression fixtures.
    internal static class GeometryExpansion {
        static Bounds SourceBounds(GeometryInputs source) {
            var b = source.Bounds;
            return new Bounds(new Vector3(b[0], b[1], b[2]), new Vector3(b[3], b[4], b[5]) * 2f);
        }

        internal static void Points(GeometryInputs source, Mesh target, int slot) {
            int count = source.PointCount;
            if (slot != 0 || count == 0) throw new InvalidDataException("Unexpected point input");
            int[] indices = GeometryTopology.Indices(4, count);
            var positions = new Vector3[count * 4];
            var point = new Vector3(source.Data[0], source.Data[1], source.Data[2]);
            if (point != Vector3.zero)
                for (int i = 0; i < positions.Length; i++) positions[i] = point;
            target.vertices = positions;
            target.SetIndices(indices, MeshTopology.Triangles, 0, false);
            var bounds = SourceBounds(source);
            bounds.Expand(200f);
            target.bounds = bounds;
        }

        internal static void Surface(GeometryInputs source, Mesh target, int slot, string kind,
                                     float tessellation, Vector4 dimensions) {
            int width = GeometryTopology.Width(kind);
            bool grass = width == 3 || width == 7;
            bool light = width == 8;
            int[] triangles = source.Parts[source.PartForSlot(slot)];
            int faces = triangles.Length / 3;
            if (faces > (grass ? GeometryTopology.MaxGrass : GeometryTopology.MaxTriangles))
                throw new InvalidDataException("Unexpected surface size");
            var roots = grass ? GeometryTopology.Roots(faces, tessellation, width == 7) : null;
            int groups = checked(faces * (roots?.Length ?? 1));
            int subMeshes = Math.Max(source.Parts.Length, slot + 1);
            bool keep = subMeshes > 1;
            int first = keep ? ((source.VertexCount + width - 1) / width) * width : 0;
            int count = checked(first + groups * width);
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var tangents = new Vector4[count];
            var coords = new Vector2[count];
            // A separate UV stream keeps one material's dimensions per root
            // across fog variants. Ordinary base submeshes retain zero UV1.
            List<Vector4> bladeSizes = null;
            if (width == 3) {
                if (!(dimensions.x > 0 && dimensions.y >= 0 && dimensions.z > 0 && dimensions.w >= 0 &&
                      dimensions.x + dimensions.y <= 2 && dimensions.z + dimensions.w <= 1))
                    throw new InvalidDataException("Invalid grass blade dimensions");
                bladeSizes = new List<Vector4>(count);
                for (int i = 0; i < first; ++i) bladeSizes.Add(default);
            }
            var packed = new List<Vector4>[6];
            if (!grass) {
                for (int j = 0; j < packed.Length; j++) {
                    packed[j] = new List<Vector4>(count);
                    for (int i = 0; i < first; ++i) packed[j].Add(default);
                }
            }
            var data = source.Data;
            Vector3 Position(int i) => new Vector3(data[12*i], data[12*i+1], data[12*i+2]);
            Vector3 Normal(int i) => new Vector3(data[12*i+3], data[12*i+4], data[12*i+5]);
            Vector4 Tangent(int i) => new Vector4(data[12*i+6], data[12*i+7], data[12*i+8], data[12*i+9]);
            Vector2 UV(int i) => new Vector2(data[12*i+10], data[12*i+11]);
            void Corner(int j, int i) {
                var normal = Normal(i);
                var tangent = Tangent(i);
                var tex = UV(i);
                var point = Position(i);
                packed[j].Add(new Vector4(point.x, point.y, point.z, normal.x));
                packed[j + 1].Add(new Vector4(normal.y, normal.z, tangent.x, tangent.y));
                packed[j + 2].Add(new Vector4(tangent.z, tangent.w, tex.x, tex.y));
            }
            void Copy(int dest, int i) {
                positions[dest] = Position(i);
                normals[dest] = Normal(i);
                tangents[dest] = Tangent(i);
                coords[dest] = UV(i);
            }
            if (keep) for (int i = 0; i < source.VertexCount; i++) Copy(i, i);
            int v = first;
            for (int f = 0; f < triangles.Length; f += 3) {
                int a = triangles[f], b = triangles[f + 1], c = triangles[f + 2];
                if (grass) {
                    foreach (var root in roots) {
                        var pos = Position(a) * root.a + Position(b) * root.b + Position(c) * root.c;
                        var normal = Normal(a) * root.a + Normal(b) * root.b + Normal(c) * root.c;
                        var tangent = Tangent(a) * root.a + Tangent(b) * root.b + Tangent(c) * root.c;
                        for (int i = 0; i < width; ++i, ++v) {
                            positions[v] = pos;
                            normals[v] = normal;
                            tangents[v] = tangent;
                            bladeSizes?.Add(dimensions);
                            coords[v] = new Vector2(-width, i); // Only prepared roots can emit grass.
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
            if (bladeSizes != null) target.SetUVs(1, bladeSizes);
            if (!grass) for (int j = 0; j < packed.Length; ++j) target.SetUVs(j + 1, packed[j]);
            target.subMeshCount = subMeshes;
            for (int i = 0; i < subMeshes; ++i) {
                if (i == slot)
                    target.SetIndices(GeometryTopology.Indices(width, groups, first), MeshTopology.Triangles, slot, false);
                else target.SetIndices(source.Parts[i], MeshTopology.Triangles, i, false);
            }
            var bounds = SourceBounds(source);
            if (!light) bounds.Expand(Math.Max(0.5f, bounds.size.magnitude * 0.1f));
            target.bounds = bounds;
        }
    }
}
