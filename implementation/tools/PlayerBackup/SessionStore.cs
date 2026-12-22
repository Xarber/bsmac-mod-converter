// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace PlayerBackup {
    public sealed partial class Plugin {
        const string Security = "/System/Library/Frameworks/Security.framework/Security";
        const string KeychainService = "it.xcenter.beatsaber.player-sync";
        const string KeychainAccount = "session";
        bool persistentSession;
        bool resumingSession;
        const int KeychainItemNotFound = -25300;
        const int MaxPersistentSeconds = 14 * 24 * 60 * 60;
        [DllImport(Security)]
        static extern int SecKeychainFindGenericPassword(IntPtr keychain, uint serviceLength, string service,
            uint accountLength, string account, out uint length, out IntPtr data, out IntPtr item);
        [DllImport(Security)]
        static extern int SecKeychainAddGenericPassword(IntPtr keychain, uint serviceLength, string service,
            uint accountLength, string account, uint length, byte[] data, IntPtr item);
        [DllImport(Security)]
        static extern int SecKeychainItemFreeContent(IntPtr list, IntPtr data);
        [DllImport(Security)]
        static extern int SecKeychainItemDelete(IntPtr item);
        [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
        static extern void CFRelease(IntPtr item);

        static int FindSession(out uint length, out IntPtr data, out IntPtr item) =>
            SecKeychainFindGenericPassword(IntPtr.Zero, (uint)KeychainService.Length, KeychainService,
                (uint)KeychainAccount.Length, KeychainAccount, out length, out data, out item);

        static void DeleteSession() {
            if (IsWindows) {
                File.Delete(WindowsSessionPath);
                return;
            }
            if (FindSession(out _, out var data, out var item) != 0) return;
            try { SecKeychainItemDelete(item); }
            finally { SecKeychainItemFreeContent(IntPtr.Zero, data); CFRelease(item); }
        }

        void SaveSession() {
            if (!persistentSession || !HasSession) return;
            if (!IsWindows) DeleteSession();
            byte[] bytes = Encoding.UTF8.GetBytes(session + "\n" + sessionExpiry.Ticks);
            try {
                if (IsWindows) {
                    SaveWindowsSession(bytes);
                    return;
                }
                if (SecKeychainAddGenericPassword(IntPtr.Zero, (uint)KeychainService.Length, KeychainService,
                    (uint)KeychainAccount.Length, KeychainAccount, (uint)bytes.Length, bytes, IntPtr.Zero) != 0)
                    log.Warn("Could not save the session in Keychain.");
            } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) {
                log.Warn("Could not save the session securely.");
            } finally {
                Array.Clear(bytes, 0, bytes.Length);
            }
        }

        static (int Status, byte[] Bytes) ReadKeychainSession() {
            int status = FindSession(out uint length, out var data, out var item);
            if (status != 0) return (status, null);
            try {
                if (length == 0 || length > 100) return (0, null);
                var bytes = new byte[(int)length];
                Marshal.Copy(data, bytes, 0, bytes.Length);
                return (0, bytes);
            } finally { SecKeychainItemFreeContent(IntPtr.Zero, data); CFRelease(item); }
        }

        async Task ResumeAccount() {
            int generation = menuGeneration;
            byte[] bytes;
            if (IsWindows) {
                try {
                    var saved = new FileInfo(WindowsSessionPath);
                    if (!saved.Exists || saved.Length > 4096) return;
                    bytes = ProtectWindows(File.ReadAllBytes(WindowsSessionPath), true);
                } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) {
                    SetAccountStatus("Saved sign-in unavailable. Sign in again.");
                    return;
                }
            } else {
                resumingSession = true;
                SetAccountStatus("Checking saved sign-in… Allow access if macOS asks.");
                var result = await Task.Run(ReadKeychainSession);
                if (generation != menuGeneration) {
                    if (result.Bytes != null) Array.Clear(result.Bytes, 0, result.Bytes.Length);
                    return;
                }
                resumingSession = false;
                bytes = result.Bytes;
                if (bytes == null) {
                    SetAccountStatus(result.Status == 0 || result.Status == KeychainItemNotFound
                        ? "Signed out" : "Keychain access was unavailable. Sign in again.");
                    return;
                }
            }
            var fields = Encoding.UTF8.GetString(bytes).Split('\n');
            Array.Clear(bytes, 0, bytes.Length);
            if (fields.Length != 2 || !IsToken(fields[0]) || !long.TryParse(fields[1], out long expiry) ||
                expiry <= DateTime.UtcNow.Ticks || expiry > DateTime.UtcNow.AddSeconds(MaxPersistentSeconds).Ticks) {
                SetAccountStatus("Signed out");
                return;
            }
            persistentSession = true;
            session = fields[0];
            sessionExpiry = new DateTime(expiry, DateTimeKind.Utc);

            try {
                using (var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(15)))
                {
                    await RefreshCloud(timeout.Token);
                    await PublishExports(timeout.Token);
                }
                if (!HasSession) return;
                SetAccountStatus("Signed in to X-Center ID");
                RunScheduledBackup();
            } catch (System.Net.Http.HttpRequestException) {
                session = null;
                SetAccountStatus("Could not resume X-Center ID. Sign in again.");
            } catch (OperationCanceledException) {
                session = null;
                SetAccountStatus("Cloud connection timed out. Try signing in again.");
            }
        }
    }
}
