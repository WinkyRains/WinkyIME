// WinkyIME self-extracting setup stub.
// The file layout produced by scripts/build-setup.py is:
//   [stub exe] [payload zip] [8-byte ASCII "WINKYIM1"] [int64 zip length, little-endian]
// Running it extracts the payload to %TEMP%\WinkyIME\bundle and launches
//   program\WinkyIME.exe --setup --payload <bundle>
// which shows the normal install wizard.
// Usage:
//   WinkyIME-v1.0.1-Setup.exe
//   WinkyIME-v1.0.1-Setup.exe --extract-only <dir>   (unpack and exit, for tests)
// Built with csc 4.x (C# 5) - avoid C# 6+ syntax.

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;

namespace WinkyIMESetup
{
    internal static class Program
    {
        private static readonly byte[] TrailerMagic = new byte[]
        {
            (byte)'W', (byte)'I', (byte)'N', (byte)'K', (byte)'Y',
            (byte)'I', (byte)'M', (byte)'1'
        };

        [STAThread]
        private static int Main(string[] args)
        {
            string extractOnly = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--extract-only" && i + 1 < args.Length)
                {
                    extractOnly = args[i + 1];
                }
            }

            try
            {
                string self = Assembly.GetExecutingAssembly().Location;
                string bundle = extractOnly;
                if (string.IsNullOrEmpty(bundle))
                {
                    bundle = Path.Combine(Path.GetTempPath(), "WinkyIME", "bundle");
                }
                string tempZip = Path.Combine(Path.GetTempPath(), "WinkyIME", "payload-" +
                    Process.GetCurrentProcess().Id + ".zip");

                ExtractBundle(self, bundle, tempZip);
                try { File.Delete(tempZip); } catch { }

                if (extractOnly != null)
                {
                    Console.WriteLine("extracted " + bundle);
                    return 0;
                }

                string exe = Path.Combine(bundle, "program", "WinkyIME.exe");
                if (!File.Exists(exe))
                {
                    throw new FileNotFoundException("安装包不完整，未找到安装向导。", exe);
                }
                ProcessStartInfo psi = new ProcessStartInfo(exe,
                    "--setup --payload \"" + bundle + "\"");
                psi.WorkingDirectory = Path.Combine(bundle, "program");
                psi.UseShellExecute = false;
                Process.Start(psi);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法启动 WinkyIME 安装程序：\n" + ex.Message,
                    "WinkyIME 安装", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static void ExtractBundle(string self, string bundle, string tempZip)
        {
            long zipStart, zipLength;
            using (FileStream fs = File.OpenRead(self))
            {
                if (fs.Length < 16)
                {
                    throw new InvalidDataException("安装包不完整。");
                }
                byte[] tail = new byte[16];
                fs.Seek(-16, SeekOrigin.End);
                ReadExactly(fs, tail, 16);
                for (int i = 0; i < 8; i++)
                {
                    if (tail[i] != TrailerMagic[i])
                    {
                        throw new InvalidDataException("安装包已损坏（缺少数据尾部标记）。");
                    }
                }
                zipLength = BitConverter.ToInt64(tail, 8);
                zipStart = fs.Length - 16 - zipLength;
                if (zipLength <= 0 || zipStart < 0)
                {
                    throw new InvalidDataException("安装包已损坏（数据长度无效）。");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(tempZip));
                fs.Seek(zipStart, SeekOrigin.Begin);
                using (FileStream outs = File.Create(tempZip))
                {
                    CopyBytes(fs, outs, zipLength);
                }
            }

            Directory.CreateDirectory(bundle);
            using (ZipArchive zip = ZipFile.OpenRead(tempZip))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (name.Length == 0) continue;
                    string dst = Path.Combine(bundle, name.Replace('/', Path.DirectorySeparatorChar));
                    if (name.EndsWith("/"))
                    {
                        Directory.CreateDirectory(dst);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    entry.ExtractToFile(dst, true);
                }
            }
        }

        private static void ReadExactly(Stream s, byte[] buf, int count)
        {
            int got = 0;
            while (got < count)
            {
                int n = s.Read(buf, got, count - got);
                if (n <= 0) throw new InvalidDataException("安装包不完整。");
                got += n;
            }
        }

        private static void CopyBytes(Stream src, Stream dst, long count)
        {
            byte[] buf = new byte[81920];
            long left = count;
            while (left > 0)
            {
                int want = left < buf.Length ? (int)left : buf.Length;
                int n = src.Read(buf, 0, want);
                if (n <= 0) throw new InvalidDataException("安装包不完整。");
                dst.Write(buf, 0, n);
                left -= n;
            }
        }
    }
}
