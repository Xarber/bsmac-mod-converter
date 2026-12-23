// SPDX-License-Identifier: AGPL-3.0-only
// Write-only Unity fixtures. A read of native asset arrays cannot compile here.
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Bsmac;
using BsmacMenuRecovery;
using UnityEngine;

namespace UnityEngine {
    public readonly record struct Vector2(float x, float y);
    public readonly record struct Vector3(float x, float y, float z) {
        public static Vector3 zero => default;
        public float magnitude => MathF.Sqrt(x*x + y*y + z*z);
        public static Vector3 operator *(Vector3 v, float k) => new(v.x*k, v.y*k, v.z*k);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x, a.y+b.y, a.z+b.z);
    }
    public readonly record struct Vector4(float x, float y, float z, float w) {
        public static Vector4 operator *(Vector4 v, float k) => new(v.x*k, v.y*k, v.z*k, v.w*k);
        public static Vector4 operator +(Vector4 a, Vector4 b) => new(a.x+b.x, a.y+b.y, a.z+b.z, a.w+b.w);
    }
    public readonly record struct Color32(byte r, byte g, byte b, byte a);
    public record struct Bounds(Vector3 center, Vector3 size) {
        public void Expand(float fraction) { size += new Vector3(fraction, fraction, fraction); }
    }
    public enum MeshTopology { Triangles }
    public class Mesh {
        internal Vector3[] Written;
        internal Vector2[] Markers;
        internal List<Vector4> Sizes;
        internal Dictionary<int,int[]> Parts = new();
        internal HashSet<int> Channels = new();
        public Vector3[] vertices { set => Written = value; }
        public Vector2[] uv { set { CheckSize(value.Length); Markers = value; } }
        public Vector3[] normals { set => CheckSize(value.Length); }
        public Vector4[] tangents { set => CheckSize(value.Length); }
        public int subMeshCount { get; set; } = 1;
        public Bounds bounds { set { if (!float.IsFinite(value.size.magnitude)) throw new Exception("bounds"); } }
        void CheckSize(int length) {
            if (Written.Length != length) throw new Exception("incomplete vertex stream");
        }
        public void SetUVs(int slot, List<Vector4> packed) {
            CheckSize(packed.Count);
            if (slot == 1) Sizes = packed;
            if (!Channels.Add(slot) || slot < 1 || slot > 6) throw new Exception("UV slot");
        }
        public void SetIndices(int[] values, MeshTopology type, int slot, bool recalc) {
            if (slot < 0 || slot >= subMeshCount || values.Length == 0 || values.Length % 3 != 0 ||
                values.Any(i => i < 0 || i >= Written.Length)) throw new Exception("bad draw indices");
            Parts.Add(slot, values);
        }
    }
    [Flags] public enum AdditionalCanvasShaderChannels { TexCoord1 = 1, TexCoord2 = 2 }
    public class Canvas {
        public AdditionalCanvasShaderChannels additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
        public static event Action preWillRenderCanvases;
        internal static void Refresh() => preWillRenderCanvases?.Invoke();
        internal static bool Listening => preWillRenderCanvases != null;
    }
    public static class Time { public static int frameCount { get; set; } }
}

namespace HMUI {
    public class CurvedCanvasSettings {
        public Canvas canvas, local;
        public int dirty;
        public T GetComponent<T>() where T : class => local as T;
        public void SetAllDirty() { dirty++; }
    }
}

internal static class RenderFixtures {
    internal static int Expand(GeometryInputs entry, float tessellation) {
        int slot = (entry.Kind == "light8" && entry.Name == "Sphere") || entry.Parts.Length == 2 ? 1 : 0;
        var target = new Mesh();
        if (entry.Kind == "quad4") GeometryExpansion.Points(entry, target, slot);
        else {
            var size = entry.Name switch {
                "Plane.001" => new Vector4(.005f, .003f, .0005f, .0002f),
                "PT_Fruit_Tree_01_green_cut" => new Vector4(.15f, .15f, .06f, .03f),
                _ => new Vector4(.7f, .3f, .05f, .02f),
            };
            GeometryExpansion.Surface(entry, target, slot, entry.Kind, tessellation, size);
            if (entry.Kind == "blade3") {
                if (target.Channels.Count != 1 || target.Parts[slot].Any(i => target.Sizes[i] != size))
                    throw new Exception("grass dimensions");
                if (slot != 0 && target.Parts[0].Any(i => target.Sizes[i] != default))
                    throw new Exception("trunk dimensions");
                try {
                    GeometryExpansion.Surface(entry, new Mesh(), slot, entry.Kind, tessellation,
                                              new Vector4(.005f, .003f, 0, 75f));
                    throw new Exception("accepted culling distance in place of blade size");
                } catch (InvalidDataException) {}
            }
        }
        if (target.Parts.Count != target.subMeshCount || target.Written.Any(v => !float.IsFinite(v.magnitude)))
            throw new Exception("incomplete draw");
        if (slot > 0 && !target.Parts[0].SequenceEqual(entry.Parts[0]))
            throw new Exception("base pass overwritten");
        int width = GeometryTopology.Width(entry.Kind);
        if (entry.Kind.StartsWith("blade")) {
            foreach (int i in target.Parts[slot]) {
                var uv = target.Markers[i];
                if (uv.x != -width || uv.y != i % width) throw new Exception("unmarked grass");
                if (target.Written[i] != target.Written[i - i % width]) throw new Exception("detached corner");
            }
        } else if (entry.Kind == "quad4") {
            if (target.Written.Length != 4 * entry.PointCount) throw new Exception("points");
        } else if (target.Channels.Count != 6) throw new Exception("packed geometry");
        return target.Written.Length;
    }

    public sealed class Animation {
        public Color32[][] Frames;
        public ushort[] Delays;
        public Animation(int width, int height, uint count) {
            Frames = Enumerable.Range(0, (int)count).Select(_ => new Color32[width * height]).ToArray();
            Delays = new ushort[count];
        }
    }

    internal static void TestMenuRecovery() {
        var settings = new HMUI.CurvedCanvasSettings();
        if (CanvasBinding.TryBind(settings)) throw new Exception("orphan acquired canvas");
        CanvasBinding.Defer(settings, _ => {});
        Canvas.Refresh();
        settings.local = new Canvas();
        Canvas.Refresh();
        Canvas.Refresh();
        if (Canvas.Listening || settings.dirty != 1 || (int)settings.local.additionalShaderChannels != 3)
            throw new Exception("disabled canvas did not recover exactly once");
        CanvasBinding.Defer(new HMUI.CurvedCanvasSettings(), _ => {});
        Time.frameCount += 121;
        Canvas.Refresh();
        if (Canvas.Listening) throw new Exception("orphan leaked");
        if (MenuIcon.Matches(new byte[324094]) || MenuIcon.Matches(null)) throw new Exception("arbitrary image");
        var directory = Environment.GetEnvironmentVariable("BSMAC_GEOMETRY_TEST_INPUTS");
        if (string.IsNullOrEmpty(directory) || !File.Exists(Path.Combine(directory, "menu-logo.frames"))) return;
        if (!MenuIcon.Matches(File.ReadAllBytes(Path.Combine(directory, "menu-logo.webp"))))
            throw new Exception("local resource");
        var a = (Animation)MenuIcon.Load(Path.Combine(directory, "menu-logo.frames"), typeof(Animation));
        if (a.Frames.Length != 72 || a.Delays.Min() != 30 || a.Delays.Max() != 1080 ||
            a.Frames.Any(f => f.Length != 192 * 192) || !a.Frames.SelectMany(f => f).Any(c => c.a != 0))
            throw new Exception("invalid menu animation");
        Console.WriteLine("Read 72 verified local menu frames and delays.");
    }
}
