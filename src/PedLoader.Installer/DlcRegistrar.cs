using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using CodeWalker.GameFiles;

namespace PedLoader.Installer
{
    internal static class DlcRegistrar
    {
        private const string EntryPath = "common\\data\\dlclist.xml";
        private const string DlcListValue = "dlcpacks:/pedloader/";

        public static string FindUpdateRpf(string gameDir, string target)
        {
            var mods = Path.Combine(gameDir, "mods", "update", "update.rpf");
            var baseRpf = Path.Combine(gameDir, "update", "update.rpf");

            if (target == "mods")
            {
                if (!File.Exists(mods))
                {
                    throw new FileNotFoundException(
                        "mods\\update\\update.rpf was not found. Install OpenIV.asi and create a mods folder, or use --target base.");
                }
                return mods;
            }

            if (target == "base")
            {
                if (!File.Exists(baseRpf)) throw new FileNotFoundException("update\\update.rpf was not found.");
                return baseRpf;
            }

            if (File.Exists(mods)) return mods;
            if (File.Exists(baseRpf))
            {
                throw new InvalidOperationException(
                    "No mods\\update\\update.rpf was found. Refusing to modify the base game by default. " +
                    "Install OpenIV.asi and enable the mods folder, or re-run with --target base --yes.");
            }

            throw new FileNotFoundException("Neither mods\\update\\update.rpf nor update\\update.rpf was found.");
        }

        public static bool NeedsGameKeys(string updateRpf)
        {
            using (var stream = File.OpenRead(updateRpf))
            {
                var header = new byte[16];
                int read = stream.Read(header, 0, header.Length);
                if (read < 16) return true;

                uint encryption = BitConverter.ToUInt32(header, 12);
                return encryption != 0x4E45504F; // "OPEN"
            }
        }

        public static void Register(string gameDir, string updateRpf, string backupDirectory, bool dryRun, bool backupRpf, Action<string> log)
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var backupPath = UniquePath(Path.Combine(backupDirectory, "dlclist." + stamp + ".xml"));

            Log.Info("Opening " + updateRpf);
            var rpf = new RpfFile(updateRpf, updateRpf);
            rpf.ScanStructure(status => Log.Debug(status), error => throw new InvalidDataException(error));

            var entry = rpf.AllEntries
                .OfType<RpfFileEntry>()
                .FirstOrDefault(e => e.Path.Replace('/', '\\')
                    .EndsWith("\\" + EntryPath, StringComparison.OrdinalIgnoreCase));

            if (entry == null)
            {
                throw new InvalidDataException("dlclist.xml was not found inside " + updateRpf);
            }

            var original = rpf.ExtractFile(entry);
            if (original == null || original.Length == 0)
            {
                throw new InvalidDataException("Could not read dlclist.xml from " + updateRpf);
            }

            var xmlText = Encoding.UTF8.GetString(original).TrimStart('\uFEFF');

            XDocument document;
            try
            {
                document = ParseXmlSafe(xmlText, LoadOptions.PreserveWhitespace);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("dlclist.xml is not valid XML: " + ex.Message);
            }

            if (document.Root == null)
            {
                throw new InvalidDataException("dlclist.xml has no root element.");
            }

            var listNode = FindListElement(document);
            if (listNode == null)
            {
                throw new InvalidDataException("dlclist.xml does not contain a list of DLC items.");
            }

            var already = listNode.Elements()
                .Where(e => e.Name.LocalName.Equals("Item", StringComparison.OrdinalIgnoreCase))
                .Select(e => Normalize(e.Value))
                .Any(v => v == "dlcpacks:/pedloader" || v == "dlc_pedloader");

            if (already)
            {
                Log.Info("dlclist.xml already contains " + DlcListValue + " - no change needed.");
                return;
            }

            if (dryRun)
            {
                Log.Info("[dry run] would add " + DlcListValue + " to " + EntryPath);
                return;
            }

            Directory.CreateDirectory(backupDirectory);
            File.WriteAllBytes(backupPath, original);
            Log.Info("Backed up the original dlclist.xml to " + backupPath);

            if (backupRpf)
            {
                var rpfBackup = UniquePath(Path.Combine(backupDirectory,
                    Path.GetFileName(updateRpf) + "." + stamp + ".bak"));
                log("Copying " + updateRpf + " to " + rpfBackup + " (this can take a while)...");
                File.Copy(updateRpf, rpfBackup, false);
                log("Backup written: " + rpfBackup);
            }

            listNode.Add(new XElement("Item", DlcListValue));

            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = true,
                OmitXmlDeclaration = false,
                NewLineChars = "\r\n"
            };

            byte[] updated;
            using (var stream = new MemoryStream())
            {
                using (var writer = XmlWriter.Create(stream, settings))
                {
                    document.Save(writer);
                }
                updated = stream.ToArray();
            }

            var parent = entry.Parent;
            if (parent == null) throw new InvalidDataException("dlclist.xml has no parent directory entry.");

            Log.Info("Writing dlclist.xml (" + updated.Length.ToString("N0") + " bytes) into " + Path.GetFileName(updateRpf));
            RpfFile.CreateFile(parent, entry.Name, updated, true);

            Verify(updateRpf);
            Log.Info("Registered " + DlcListValue + " in " + EntryPath);
        }

        private static XElement FindListElement(XDocument document)
        {
            var candidates = document.Descendants()
                .Where(e => e.Elements().Any(c => c.Name.LocalName.Equals("Item", StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var exact = candidates.FirstOrDefault(e => e.Name.LocalName.Equals("dlcList", StringComparison.OrdinalIgnoreCase))
                        ?? candidates.FirstOrDefault(e => e.Name.LocalName.IndexOf("dlc", StringComparison.OrdinalIgnoreCase) >= 0);
            if (exact != null) return exact;

            if (candidates.Count == 1) return candidates[0];

            return document.Root.Elements().FirstOrDefault(e =>
                e.Name.LocalName.IndexOf("dlc", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        internal static bool ContainsActiveEntry(string xmlText)
        {
            if (string.IsNullOrWhiteSpace(xmlText)) return false;
            var doc = ParseXmlSafe(xmlText.TrimStart('\uFEFF'), LoadOptions.None);
            if (doc.Root == null) return false;
            var listNode = FindListElement(doc);
            if (listNode == null) return false;

            return listNode.Elements()
                .Where(e => e.Name.LocalName.Equals("Item", StringComparison.OrdinalIgnoreCase))
                .Select(e => Normalize(e.Value))
                .Any(v => v == "dlcpacks:/pedloader" || v == "dlc_pedloader");
        }

        private static XDocument ParseXmlSafe(string xmlText, LoadOptions options)
        {
            var readerSettings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };
            using (var sr = new StringReader(xmlText))
            using (var xr = XmlReader.Create(sr, readerSettings))
            {
                return XDocument.Load(xr, options);
            }
        }

        private static string UniquePath(string path)
        {
            if (!File.Exists(path)) return path;
            var dir = Path.GetDirectoryName(path) ?? string.Empty;
            var stem = Path.GetFileNameWithoutExtension(path);
            var ext = Path.GetExtension(path);
            for (int i = 1; i < 1000; i++)
            {
                var candidate = Path.Combine(dir, stem + "-" + i + ext);
                if (!File.Exists(candidate)) return candidate;
            }
            return Path.Combine(dir, stem + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ext);
        }

        private static string Normalize(string value)
        {
            return (value ?? string.Empty).Trim().Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
        }

        private static void Verify(string updateRpf)
        {
            var rpf = new RpfFile(updateRpf, updateRpf);
            rpf.ScanStructure(_ => { }, error => throw new InvalidDataException(error));

            var entry = rpf.AllEntries
                .OfType<RpfFileEntry>()
                .FirstOrDefault(e => e.Path.Replace('/', '\\')
                    .EndsWith("\\" + EntryPath, StringComparison.OrdinalIgnoreCase));

            if (entry == null) throw new InvalidDataException("Verification failed: dlclist.xml is missing after the edit.");

            var data = rpf.ExtractFile(entry);
            var text = data == null ? string.Empty : Encoding.UTF8.GetString(data);

            if (!ContainsActiveEntry(text))
            {
                throw new InvalidDataException("Verification failed: pedloader is not an active entry in dlclist.xml after the edit.");
            }
        }
    }
}
