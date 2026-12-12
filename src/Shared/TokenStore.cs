using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CairoDesktop.ManagerCommon
{
    /// <summary>
    /// Stores an optional GitHub token (needed for private repos) encrypted with
    /// Windows DPAPI for the current user. P/Invoke keeps us free of extra DLLs.
    /// </summary>
    internal sealed class TokenStore
    {
        private readonly string _path;

        public TokenStore(string path) => _path = path;

        /// <summary>
        /// The token shared by all of these managers: %LOCALAPPDATA%\Cairo Desktop\GitHub\token.bin.
        /// Moves the Theme Manager's older per-extension token there on first use.
        /// </summary>
        public static TokenStore Shared(string cairoDataFolder)
        {
            string path = Path.Combine(cairoDataFolder, "GitHub", "token.bin");
            string legacy = Path.Combine(cairoDataFolder, "ThemeManager", "github-token.bin");
            try
            {
                if (!File.Exists(path) && File.Exists(legacy))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.Move(legacy, path);
                }
            }
            catch { /* keep using whichever exists */ }
            return new TokenStore(File.Exists(path) || !File.Exists(legacy) ? path : legacy);
        }

        public bool HasToken => File.Exists(_path);

        public string Load()
        {
            if (!File.Exists(_path)) return null;
            try { return Encoding.UTF8.GetString(Unprotect(File.ReadAllBytes(_path))); }
            catch { return null; }
        }

        public void Save(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                if (File.Exists(_path)) File.Delete(_path);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            File.WriteAllBytes(_path, Protect(Encoding.UTF8.GetBytes(token.Trim())));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DATA_BLOB
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref DATA_BLOB pDataIn, string szDataDescr, IntPtr pOptionalEntropy,
            IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DATA_BLOB pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy,
            IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DATA_BLOB pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

        private static byte[] Protect(byte[] data) => Run(data, true);
        private static byte[] Unprotect(byte[] data) => Run(data, false);

        private static byte[] Run(byte[] data, bool protect)
        {
            var input = new DATA_BLOB { cbData = data.Length, pbData = Marshal.AllocHGlobal(data.Length) };
            var output = new DATA_BLOB();
            try
            {
                Marshal.Copy(data, 0, input.pbData, data.Length);
                bool ok = protect
                    ? CryptProtectData(ref input, "Cairo Theme Manager", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref output);
                if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error());

                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(input.pbData);
                if (output.pbData != IntPtr.Zero) LocalFree(output.pbData);
            }
        }
    }
}
