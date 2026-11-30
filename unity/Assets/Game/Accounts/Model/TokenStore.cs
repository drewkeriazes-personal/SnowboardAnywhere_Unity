using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>Where the refresh token waits between runs. Only the refresh token is kept: never a password,
    /// never the GitHub access token, never the ID token.</summary>
    public interface ITokenStore
    {
        /// <summary>null when there is none or it can't be read</summary>
        string Load();
        void Save(string refreshToken);
        void Clear();
    }

    /// <summary>U-78: one file per OS user (the Unity side puts it under Application.persistentDataPath). On Windows the
    /// bytes are DPAPI-encrypted for the current user (CryptProtectData), so another user or a copied disk can't read
    /// them. Elsewhere it is plain UTF-8 under the user's home Library folder, which only that user can open.</summary>
    public sealed class FileTokenStore : ITokenStore
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SnowboardAnywhere refresh token");
        readonly string path;
        readonly bool dpapi;

        public FileTokenStore(string path) : this(path, RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { }
        public FileTokenStore(string path, bool dpapi) { this.path = path; this.dpapi = dpapi; }

        public string Load()
        {
            try
            {
                if (!File.Exists(path)) return null;
                var bytes = File.ReadAllBytes(path);
                string s = Encoding.UTF8.GetString(dpapi ? Dpapi.Unprotect(bytes) : bytes);
                return s == "" ? null : s;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { return null; }
        }

        public void Save(string refreshToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var bytes = Encoding.UTF8.GetBytes(refreshToken);
            File.WriteAllBytes(path, dpapi ? Dpapi.Protect(bytes) : bytes);
        }

        public void Clear()
        {
            try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        static class Dpapi
        {
            [StructLayout(LayoutKind.Sequential)]
            struct Blob { public int Size; public IntPtr Data; }

            [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
            static extern bool CryptProtectData(ref Blob dataIn, string description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

            [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
            static extern bool CryptUnprotectData(ref Blob dataIn, IntPtr description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

            [DllImport("kernel32.dll")]
            static extern IntPtr LocalFree(IntPtr mem);

            const int UiForbidden = 0x1;

            internal static byte[] Protect(byte[] data) => Run(data, true);
            internal static byte[] Unprotect(byte[] data) => Run(data, false);

            static byte[] Run(byte[] data, bool protect)
            {
                var din = Pin(data, out var h1);
                var ent = Pin(Entropy, out var h2);
                try
                {
                    bool ok = protect
                        ? CryptProtectData(ref din, "SnowboardAnywhere", ref ent, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var dout)
                        : CryptUnprotectData(ref din, IntPtr.Zero, ref ent, IntPtr.Zero, IntPtr.Zero, UiForbidden, out dout);
                    if (!ok) throw new InvalidOperationException($"DPAPI failed ({Marshal.GetLastWin32Error()})");
                    var r = new byte[dout.Size];
                    Marshal.Copy(dout.Data, r, 0, dout.Size);
                    LocalFree(dout.Data);
                    return r;
                }
                finally { h1.Free(); h2.Free(); }
            }

            static Blob Pin(byte[] b, out GCHandle h)
            {
                h = GCHandle.Alloc(b, GCHandleType.Pinned);
                return new Blob { Size = b.Length, Data = h.AddrOfPinnedObject() };
            }
        }
    }
}
