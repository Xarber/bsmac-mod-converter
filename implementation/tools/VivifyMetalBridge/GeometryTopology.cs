// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Bsmac {
    // Shared by the runtime and a standalone, engine-independent topology test.
    internal static class GeometryTopology {
        internal const int MaxGrass = 175000;
        internal const int MaxPoints = 420000;
        internal const int MaxTriangles = 30000;

        internal static int Width(string kind) => kind switch {
            "blade3" => 3, "blade7" => 7, "quad4" => 4, "light8" => 8,
            "cut12" => 12, "outline12" => 12, _ => 0
        };

        // Metal draws triangle lists. Every other strip triangle flips winding.
        internal static int[] Indices(int width, int groups, int first = 0) {
            if (width <= 0 || groups <= 0 || first < 0 || first % width != 0 ||
                groups > (width == 4 ? MaxPoints : width == 3 || width == 7 ? MaxGrass : MaxTriangles))
                throw new ArgumentOutOfRangeException(nameof(groups));
            int strip = width switch { 3 or 12 => 3, 4 or 8 => 4, 7 => 7, _ => throw new ArgumentException("width") };
            int[] indices = new int[checked(groups * (width / strip) * (strip - 2) * 3)];
            int at = 0;
            int end = checked(first + groups * width);
            for (int start = first; start < end; start += strip) {
                for (int i = 0; i < strip - 2; i++) {
                    indices[at++] = start + i + (i & 1);
                    indices[at++] = start + i + 1 - (i & 1);
                    indices[at++] = start + i + 2;
                }
            }
            return indices;
        }

        // Unity may retain a nonzero GPU index count after removing both
        // CPU arrays. Reject an incomplete read before expanding any surface.
        internal static int FaceCount(int[] indices, uint expected, int actualVertices, int vertices) {
            if (indices == null || indices.Length != expected || expected == 0 || expected % 3 != 0 ||
                actualVertices <= 0 || actualVertices != vertices)
                throw new ArgumentException($"Incomplete mesh, CPU indices {indices?.Length ?? 0}/{expected}, " +
                    $"CPU vertices {actualVertices}/{vertices}");
            foreach (int i in indices) {
                if ((uint)i >= (uint)vertices) throw new ArgumentException("Surface index outside vertex array");
            }
            return indices.Length / 3;
        }

        // The point-output hull adds a distance-limited increment to its
        // base factor. Bake its near-field ceiling once per mesh. Never read
        // the orphaned uniform left over from the triangle-output shader.
        internal static float NearStages(float baseline, float maximum) {
            if (float.IsNaN(baseline) || float.IsInfinity(baseline) ||
                float.IsNaN(maximum) || float.IsInfinity(maximum))
                throw new ArgumentOutOfRangeException(nameof(baseline), "Nonfinite hull stages");
            return Math.Max(1f, Math.Min(32f, baseline + Math.Max(0f, maximum)));
        }

        // Triangle point domains have concentric rings of n, n-2, ... edge
        // segments plus a central point when n is even. Each corner belongs
        // to just one edge. Triangle-output grass still uses cell centers.
        static int PointCount(int n) =>
            3 * ((n + 1) / 2) * ((n + 2) / 2) + (n % 2 == 0 ? 1 : 0);
        internal static (float a, float b, float c)[] Roots(int triangles, float uniform, bool points) {
            if (triangles <= 0 || triangles > MaxGrass)
                throw new ArgumentOutOfRangeException(nameof(triangles), triangles, "Unexpected grass face count");
            if (float.IsNaN(uniform) || float.IsInfinity(uniform))
                throw new ArgumentOutOfRangeException(nameof(uniform), uniform, "Nonfinite tessellation");
            int n = (int)Math.Ceiling(Math.Max(1f, Math.Min(uniform, 32f)));
            int perFace = MaxGrass / triangles;
            while (n > 1 && (points ? PointCount(n) : n * n) > perFace) n--;
            if (points && perFace < 3) throw new ArgumentOutOfRangeException(nameof(triangles));
            var sites = new List<(float, float, float)>(points ? PointCount(n) : n * n);
            if (points) {
                for (int edge = n; edge > 0; edge -= 2) {
                    float inset = (n - edge) / (3f * n);
                    for (int i = 0; i < edge; ++i) {
                        float a = inset + (edge - i) / (float)n;
                        float b = inset + i / (float)n;
                        sites.Add((a, b, inset));
                        sites.Add((inset, a, b));
                        sites.Add((b, inset, a));
                    }
                }
                if (n % 2 == 0) sites.Add((1f / 3f, 1f / 3f, 1f / 3f));
                return sites.ToArray();
            }
            void Add(float x, float y) {
                float b = x / n, c = y / n;
                sites.Add((1f - b - c, b, c));
            }
            for (int x = 0; x < n; ++x) {
                for (int y = 0; y + x < n; ++y) {
                    Add(x + 1f / 3f, y + 1f / 3f);
                    if (x + y + 1 < n) Add(x + 2f / 3f, y + 2f / 3f);
                }
            }
            return sites.ToArray();
        }
    }
}
