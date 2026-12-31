using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>
    /// The disk steps of a swap. Each is on the disk before the next one starts, and a rename Windows refuses for a held
    /// file (a virus scan, the crash handler still closing) is tried again.
    /// </summary>
    public class SwapFiles
    {
        const int ReplaceExisting = 1, WriteThrough = 8;
        static readonly int[] DefaultWaits = { 250, 500, 1000, 2000, 3000, 3500 };
        static readonly bool Windows = Path.DirectorySeparatorChar == '\\';
        readonly int[] _waits;

        /// <summary><paramref name="waits"/>: ms between tries</summary>
        public SwapFiles(int[] waits = null) { _waits = waits ?? DefaultWaits; }

        /// <summary>before each step; the tests cut a swap off or hold a file here</summary>
        protected virtual void Step(string to) { }

        public void Move(string from, string to) => Rename(from, to, false);

        /// <summary>one atomic step: <paramref name="to"/> is the old file or the new one, never missing</summary>
        public void Replace(string from, string to) => Rename(from, to, true);

        /// <summary>the bytes only, so a download mark on the source (Zone.Identifier) does not come along</summary>
        public void Copy(string from, string to)
        {
            Step(to);
            using (var source = File.OpenRead(from))
            using (var target = File.Create(to))
            {
                source.CopyTo(target);
                target.Flush(true);
            }
        }

        public void Write(string file, string text)
        {
            Step(file);
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            using (var target = File.Create(file))
            {
                target.Write(bytes, 0, bytes.Length);
                target.Flush(true);
            }
        }

        public void Delete(string file)
        {
            Step(file);
            File.Delete(file);
        }

        void Rename(string from, string to, bool replace)
        {
            for (int i = 0; ; i++)
            {
                try
                {
                    Step(to);
                    RenameOnce(from, to, replace);
                    return;
                }
                catch (Exception e) when (i < _waits.Length && (e is IOException || e is UnauthorizedAccessException))
                {
                    Thread.Sleep(_waits[i]);
                }
            }
        }

        static void RenameOnce(string from, string to, bool replace)
        {
            if (Windows)
            {
                if (MoveFileEx(from, to, WriteThrough | (replace ? ReplaceExisting : 0))) return;
                throw new IOException($"{Path.GetFileName(to)}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
            }
            if (replace) File.Replace(from, to, null);
            else if (Directory.Exists(from)) Directory.Move(from, to);
            else File.Move(from, to);
        }

        [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool MoveFileEx(string from, string to, int flags);
    }
}
