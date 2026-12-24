using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CodeWalker.GameFiles;

namespace PedLoader.Installer
{
    internal static class PackInspector
    {
        public static void Inspect(string dlcRpfPath, string outputDirectory)
        {
            if (!File.Exists(dlcRpfPath))
            {
                throw new FileNotFoundException("Pack not found: " + dlcRpfPath);
            }

            Directory.CreateDirectory(outputDirectory);

            var rpf = new RpfFile(dlcRpfPath, "dlc.rpf");
            rpf.ScanStructure(_ => { }, error => throw new InvalidDataException(error));

            Console.WriteLine("Pack: " + dlcRpfPath);
            Console.WriteLine("Encryption: " + rpf.Encryption);
            Console.WriteLine();

            foreach (var entry in rpf.AllEntries)
            {
                if (entry is RpfDirectoryEntry)
                {
                    Console.WriteLine("  [dir]  " + entry.Path);
                }
                else if (entry is RpfFileEntry fileEntry)
                {
                    Console.WriteLine("  [file] " + entry.Path + "  (" + fileEntry.GetFileSize().ToString("N0") + " bytes)");
                }
            }

            var nested = rpf.Children.FirstOrDefault(c =>
                c.NameLower.Equals("peds.rpf", StringComparison.OrdinalIgnoreCase));
            if (nested != null)
            {
                Console.WriteLine();
                Console.WriteLine("peds.rpf:");
                foreach (var entry in nested.AllEntries.OfType<RpfFileEntry>())
                {
                    Console.WriteLine("  [file] " + entry.Path + "  (" + entry.GetFileSize().ToString("N0") + " bytes)");
                }
            }

            foreach (var name in new[] { "setup2.xml", "content.xml", "common\\data\\peds.meta" })
            {
                var entry = rpf.AllEntries.OfType<RpfFileEntry>()
                    .FirstOrDefault(e => e.Path.Replace('/', '\\')
                        .EndsWith("\\" + name, StringComparison.OrdinalIgnoreCase));

                if (entry == null)
                {
                    Console.WriteLine("MISSING: " + name);
                    continue;
                }

                var data = rpf.ExtractFile(entry);
                var localPath = Path.Combine(outputDirectory, name.Replace('\\', '_'));
                File.WriteAllBytes(localPath, data ?? Array.Empty<byte>());

                Console.WriteLine();
                Console.WriteLine("--- " + name + " -> " + localPath + " ---");
                if (data != null && data.Length < 64 * 1024)
                {
                    Console.WriteLine(Encoding.UTF8.GetString(data).TrimStart('\uFEFF'));
                }
            }
        }
    }
}
