// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

namespace BsmacMenuRecovery {
    // Offline expansion of one known animation. No dynamic or remote image
    // input, DllImport, unmanaged pointers, or build-time copies in Git.
    internal static class MenuIcon {
        const string ResourceSHA = "00c036fa3de33cad2a4a219a590547ebaba4a87c3c7d8559a4fdfdb7fbb8258b";
        const int Size = 192, Count = 72;
        const int Length = Count * (Size * Size * 4 + 2);

        internal static bool Matches(byte[] image) {
            if (image?.Length != 324094) return false;
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(image)).Replace("-", "").ToLowerInvariant() == ResourceSHA;
        }

        internal static object Load(string path, Type type) {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(file);
            if (file.Length != Length + 36 || reader.ReadUInt32() != 0x31494d42)
                throw new InvalidDataException("Unexpected menu animation header");
            var expected = reader.ReadBytes(32);
            using var hash = SHA256.Create();
            var digest = hash.ComputeHash(file);
            for (int i = 0; i < digest.Length; ++i)
                if (expected[i] != digest[i]) throw new InvalidDataException("Damaged menu animation");
            file.Position = 36;
            var animation = Activator.CreateInstance(type, Size, Size, (uint)Count);
            var frames = (Color32[][])type.GetField("Frames").GetValue(animation);
            var durations = (ushort[])type.GetField("Delays").GetValue(animation);
            var bytes = new byte[Size * Size * 4];
            for (int i = 0; i < Count; ++i) {
                durations[i] = reader.ReadUInt16();
                if (durations[i] == 0) throw new InvalidDataException("Invalid menu animation delay");
                int used = 0;
                while (used < bytes.Length) {
                    int n = file.Read(bytes, used, bytes.Length - used);
                    if (n == 0) throw new EndOfStreamException();
                    used += n;
                }
                var frame = frames[i];
                for (int j = 0; j < frame.Length; j++) {
                    int offset = 4*j;
                    frame[j] = new Color32(bytes[offset], bytes[offset+1], bytes[offset+2], bytes[offset+3]);
                }
            }
            return animation;
        }
    }
}
