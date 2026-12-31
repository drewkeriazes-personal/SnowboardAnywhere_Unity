using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-455 (U-72): Settings > Gameplay > Saves. Export writes the TS save export (core/saveExport.ts, FEAT-417:
    /// format, version, exported, saves) from the files of a FileSaveStore to `exports/` beside the saves; Import reads one
    /// with U-28's SaveImport.importFile. The file picker is the Windows open dialog (comdlg32) in the Editor and the
    /// Windows player; elsewhere the row's path field is the way in.
    /// </summary>
    public static class SavesIO
    {
        /// <summary>the export file's status line; `at` is the export time (UTC now unless a test fixes it)</summary>
        public static string Export(FileSaveStore store, string folder, DateTime? at = null)
        {
            var keys = (Directory.Exists(store.dir) ? Directory.GetFiles(store.dir, "*.json") : new string[0])
                .Select(p => Uri.UnescapeDataString(Path.GetFileNameWithoutExtension(p)))
                .Where(k => SaveImport.KEYS.Contains(k) || SaveImport.PREFIXES.Any(p => k.StartsWith(p, StringComparison.Ordinal)))
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToArray();
            var saves = new JObject();
            foreach (string k in keys)
            {
                string raw = store.getItem(k);
                saves[k] = GameJson.Parse(raw) ?? raw; // what is not JSON goes out as its text
            }
            string exported = (at ?? DateTime.UtcNow).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, $"snowboardanywhere-saves-{exported.Substring(0, 10)}.json");
            File.WriteAllText(path, GameJson.Write(new JObject
            {
                ["format"] = SaveImport.FORMAT, ["version"] = SaveImport.VERSION, ["exported"] = exported, ["saves"] = saves,
            }));
            return $"{keys.Length} {(keys.Length == 1 ? "save" : "saves")} exported to {path}";
        }

        public static string Import(string path, ISaveStore store)
        {
            if (!File.Exists(path)) return $"No file at {path}";
            var r = SaveImport.importFile(path, store);
            if (r.error != null) return $"Not imported: {r.error}";
            return $"{r.imported.Count} imported, {r.kept.Count} kept (yours were better), {r.skipped.Count} skipped";
        }

        // ---------------------------------------------------------------- the Windows open dialog

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OpenFileName
        {
            public int lStructSize;
            public IntPtr hwndOwner, hInstance;
            public string lpstrFilter, lpstrCustomFilter;
            public int nMaxCustFilter, nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public string lpstrFileTitle;
            public int nMaxFileTitle;
            public string lpstrInitialDir, lpstrTitle;
            public int Flags;
            public short nFileOffset, nFileExtension;
            public string lpstrDefExt;
            public IntPtr lCustData, lpfnHook;
            public string lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved, FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetOpenFileNameW(ref OpenFileName ofn);

        /// <summary>the picked file, or null (cancelled, or no dialog on this platform)</summary>
        public static string PickFile()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return null;
            const int MAX = 2048;
            IntPtr buf = Marshal.AllocHGlobal(MAX * 2);
            try
            {
                Marshal.WriteInt16(buf, 0);
                var ofn = new OpenFileName
                {
                    lStructSize = Marshal.SizeOf<OpenFileName>(), lpstrFilter = "Save export (*.json)\0*.json\0All files\0*.*\0\0",
                    lpstrFile = buf, nMaxFile = MAX, lpstrTitle = "Import saves", Flags = 0x00081808, // explorer, file must exist, path must exist, no change dir
                    lpstrInitialDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                };
                return GetOpenFileNameW(ref ofn) ? Marshal.PtrToStringUni(buf) : null;
            }
            catch (Exception) { return null; }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }
}
