// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Bsmac {
    // The converter creates this bounded packet from the original mesh and
    // stream. Never call Unity's native mesh read APIs on uploaded map assets.
    internal sealed class GeometryInputs {
        internal const int Limit = 16 * 1024 * 1024;
        internal readonly string Kind, Name;
        internal readonly float[] Bounds, Data;
        internal readonly int[][] Parts;
        internal readonly int PointCount;
        internal int VertexCount => Data.Length / 12;
        internal int InputCount(int part) => Kind == "quad4" ? PointCount : Parts[part].Length;
        internal int PartForSlot(int slot) {
            // Unity redraws the last submesh for additional material slots.
            // The inspected Sphere carries the light pass as its second material.
            if (slot < 0 || slot >= Parts.Length && !(Kind == "light8" && slot == 1 && Parts.Length == 1))
                throw new InvalidDataException("Unexpected material slot");
            return Math.Min(slot, Parts.Length - 1);
        }

        static string ReadName(BinaryReader reader) {
            int length = reader.ReadByte();
            if (length < 1 || length > 128) throw new InvalidDataException("Invalid mesh label");
            byte[] data = reader.ReadBytes(length);
            if (data.Length != length || Array.Exists(data, c => c < 32 || c > 126))
                throw new InvalidDataException("Invalid mesh label");
            return Encoding.ASCII.GetString(data);
        }

        static float[] ReadFloats(BinaryReader reader, int count) {
            if (reader.BaseStream.Length - reader.BaseStream.Position < count * 4L)
                throw new InvalidDataException("Short geometry input");
            var values = new float[count];
            for (int i = 0; i < count; ++i) {
                var value = reader.ReadSingle();
                if (float.IsNaN(value) || Math.Abs(value) > 1000000f)
                    throw new InvalidDataException("Invalid mesh component");
                values[i] = value;
            }
            return values;
        }

        GeometryInputs(BinaryReader reader, ISet<string> allowed) {
            Kind = ReadName(reader);
            Name = ReadName(reader);
            int count = reader.ReadInt32(), parts = reader.ReadInt32();
            if (!allowed.Contains(Kind) || GeometryTopology.Width(Kind) == 0 ||
                count < 1 || count > 100000 || parts < 1 || parts > 8)
                throw new InvalidDataException("Unknown geometry or excessive counts");
            Bounds = ReadFloats(reader, 6);
            if (Bounds[3] < 0 || Bounds[4] < 0 || Bounds[5] < 0) throw new InvalidDataException("Invalid bounds");
            Data = ReadFloats(reader, checked(count * 12));
            Parts = new int[parts][];
            if (Kind == "quad4") {
                PointCount = reader.ReadInt32();
                if (parts != 1 || count != 1 || PointCount < 1 || PointCount > GeometryTopology.MaxPoints)
                    throw new InvalidDataException("Invalid repeated point");
                return;
            }
            int budget = 3 * GeometryTopology.MaxGrass;
            for (int i = 0; i < parts; ++i) {
                int length = reader.ReadInt32();
                if (length <= 0 || length % 3 != 0 || length > budget ||
                    length * 4L > reader.BaseStream.Length - reader.BaseStream.Position)
                    throw new InvalidDataException("Invalid index buffer length");
                budget -= length;
                var indices = new int[length];
                for (int j = 0; j < indices.Length; ++j) indices[j] = reader.ReadInt32();
                GeometryTopology.FaceCount(indices, (uint)length, VertexCount, count);
                Parts[i] = indices;
            }
        }

        internal static Dictionary<(string kind, string name), GeometryInputs> Read(
                byte[] packet, string expected, ISet<string> allowed) {
            if (packet == null || packet.Length < 12 || packet.Length > Limit || expected?.Length != 64)
                throw new InvalidDataException("Unexpected geometry input size");
            using var hash = SHA256.Create();
            if (BitConverter.ToString(hash.ComputeHash(packet)).Replace("-", "").ToLowerInvariant() != expected)
                throw new InvalidDataException("Geometry input digest mismatch");
            using var reader = new BinaryReader(new MemoryStream(packet, false));
            if (reader.ReadUInt32() != 0x474d5342 || reader.ReadInt32() != 1)
                throw new InvalidDataException("Invalid geometry input format");
            int entries = reader.ReadInt32();
            if (entries < 1 || entries > 24) throw new InvalidDataException("Invalid geometry count");
            var result = new Dictionary<(string kind, string name), GeometryInputs>();
            var found = new HashSet<string>();
            for (int i = 0; i < entries; ++i) {
                var mesh = new GeometryInputs(reader, allowed);
                if (result.ContainsKey((mesh.Kind, mesh.Name))) throw new InvalidDataException("Ambiguous input");
                found.Add(mesh.Kind);
                result.Add((mesh.Kind, mesh.Name), mesh);
            }
            if (!found.SetEquals(allowed) || reader.BaseStream.Position != packet.Length)
                throw new InvalidDataException("Unexpected geometry payload");
            return result;
        }
    }
}
