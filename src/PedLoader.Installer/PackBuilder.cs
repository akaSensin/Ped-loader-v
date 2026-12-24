using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CodeWalker.GameFiles;

namespace PedLoader.Installer
{
    internal static class PackBuilder
    {
        public const string PackName = "pedloader";
        public const string DeviceName = "dlc_pedloader";
        public const string ChangeSetName = "pedloader_AUTOGEN";
        private const string ModelRpfPath = "%PLATFORM%/models/cdimages/peds.rpf";

        public static void Build(string outputDirectory, IReadOnlyList<PedDefinition> peds, byte[] pedsMeta, Action<string> log)
        {
            Directory.CreateDirectory(outputDirectory);
            var packDirectory = Path.Combine(outputDirectory, PackName);
            Directory.CreateDirectory(packDirectory);

            var dlcPath = Path.Combine(packDirectory, "dlc.rpf");
            if (File.Exists(dlcPath)) File.Delete(dlcPath);

            log("Creating " + PackName + "\\dlc.rpf (unencrypted RPF7)");

            var dlc = RpfFile.CreateNew(packDirectory, "dlc.rpf", RpfEncryption.OPEN);
            var utf8 = new UTF8Encoding(false);

            AddRootFile(dlc.Root, "setup2.xml", utf8.GetBytes(BuildSetup2Xml()), log);
            AddRootFile(dlc.Root, "content.xml", utf8.GetBytes(BuildContentXml()), log);

            var common = RpfFile.CreateDirectory(dlc.Root, "common");
            var data = RpfFile.CreateDirectory(common, "data");
            AddRootFile(data, "peds.meta", pedsMeta, log);

            var x64 = RpfFile.CreateDirectory(dlc.Root, "x64");
            var models = RpfFile.CreateDirectory(x64, "models");
            var cdimages = RpfFile.CreateDirectory(models, "cdimages");
            var pedsRpf = RpfFile.CreateNew(cdimages, "peds.rpf", RpfEncryption.OPEN);

            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var ped in peds)
            {
                var streamed = ped.IsStreamedGfx == true;

                foreach (var source in ped.Files)
                {
                    var relative = MakeRelative(ped.FolderPath, source);
                    var leaf = PedLayout.RelativePathFor(ped.Model, relative, streamed);
                    var name = Path.GetFileName(leaf);

                    if (!written.Add(leaf))
                    {
                        throw new InvalidDataException(
                            "Two files map to the same path inside the pack: " + leaf +
                            ". Give each ped its own folder or remove the duplicate.");
                    }

                    var bytes = File.ReadAllBytes(source);
                    var dir = EnsureDirectory(pedsRpf.Root, Path.GetDirectoryName(leaf));
                    RpfFile.CreateFile(dir, name, bytes, false);
                    log("  + x64\\models\\cdimages\\peds.rpf\\" + leaf + " (" + bytes.Length.ToString("N0", CultureInfo.InvariantCulture) + " bytes)");
                }
            }

            log("Pack written to " + dlcPath);
        }

        public static void Verify(string packDirectory, IReadOnlyList<PedDefinition> peds)
        {
            var dlcPath = Path.Combine(packDirectory, "dlc.rpf");
            var rpf = new RpfFile(dlcPath, "dlc.rpf");
            rpf.ScanStructure(_ => { }, error => throw new InvalidDataException(error));

            var entries = new HashSet<string>(
                rpf.AllEntries.Select(e => e.Path.Replace('/', '\\').ToLowerInvariant()),
                StringComparer.OrdinalIgnoreCase);

            foreach (var required in new[] { "setup2.xml", "content.xml", "common\\data\\peds.meta" })
            {
                if (!entries.Any(e => e.EndsWith("\\" + required, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidDataException("Pack verification failed: missing " + required);
                }
            }

            if (!entries.Any(e => e.EndsWith("\\x64\\models\\cdimages\\peds.rpf", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException("Pack verification failed: missing peds.rpf");
            }

            var pedsRpf = rpf.Children.FirstOrDefault(c =>
                c.NameLower.Equals("peds.rpf", StringComparison.OrdinalIgnoreCase));
            if (pedsRpf == null)
            {
                throw new InvalidDataException("Pack verification failed: peds.rpf did not load as an archive.");
            }

            var nested = new HashSet<string>(
                pedsRpf.AllEntries.Select(e => e.Path.Replace('/', '\\').ToLowerInvariant()),
                StringComparer.OrdinalIgnoreCase);

            foreach (var ped in peds)
            {
                if (!nested.Any(e => e.EndsWith("\\" + ped.Model + ".yft", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidDataException("Pack verification failed: " + ped.Model + ".yft is not inside peds.rpf");
                }
            }
        }

        private static void AddRootFile(RpfDirectoryEntry dir, string name, byte[] data, Action<string> log)
        {
            RpfFile.CreateFile(dir, name, data, false);
            log("  + " + dir.Path.Replace('\\', '/') + "/" + name);
        }

        private static RpfDirectoryEntry EnsureDirectory(RpfDirectoryEntry root, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath) || relativePath == ".") return root;

            var current = root;
            foreach (var part in relativePath.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var existing = current.Directories.FirstOrDefault(d =>
                    d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
                current = existing ?? RpfFile.CreateDirectory(current, part);
            }
            return current;
        }

        private static string MakeRelative(string baseDir, string file)
        {
            var baseUri = new Uri(AppendSlash(Path.GetFullPath(baseDir)));
            var fileUri = new Uri(Path.GetFullPath(file));
            if (fileUri.AbsoluteUri.StartsWith(baseUri.AbsoluteUri, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(baseUri.MakeRelativeUri(fileUri).ToString()).Replace('/', '\\');
            }
            return Path.GetFileName(file);
        }

        private static string AppendSlash(string path)
        {
            return path.EndsWith("\\", StringComparison.Ordinal) || path.EndsWith("/", StringComparison.Ordinal)
                ? path
                : path + "\\";
        }

        private static string BuildContentXml()
        {
            var items = new List<(string Path, string Type, bool Overlay, bool Persistent)>
            {
                ("dlc_" + PackName + ":/common/data/peds.meta", "PED_METADATA_FILE", false, false),
                ("dlc_" + PackName + ":/" + ModelRpfPath, "PEDSTREAM_FILE", false, true)
            };

            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.AppendLine("<CDataFileMgr__ContentsOfDataFileXml>");
            sb.AppendLine("  <disabledFiles />");
            sb.AppendLine("  <includedXmlFiles />");
            sb.AppendLine("  <includedDataFiles />");
            sb.AppendLine("  <dataFiles>");
            foreach (var item in items)
            {
                sb.AppendLine("    <Item>");
                sb.AppendLine("      <filename>" + item.Path + "</filename>");
                sb.AppendLine("      <fileType>" + item.Type + "</fileType>");
                sb.AppendLine("      <overlay value=\"" + Bool(item.Overlay) + "\" />");
                sb.AppendLine("      <disabled value=\"true\" />");
                sb.AppendLine("      <persistent value=\"" + Bool(item.Persistent) + "\" />");
                sb.AppendLine("    </Item>");
            }
            sb.AppendLine("  </dataFiles>");
            sb.AppendLine("  <contentChangeSets>");
            sb.AppendLine("    <Item>");
            sb.AppendLine("      <changeSetName>" + ChangeSetName + "</changeSetName>");
            sb.AppendLine("      <mapChangeSetData />");
            sb.AppendLine("      <filesToInvalidate />");
            sb.AppendLine("      <filesToDisable />");
            sb.AppendLine("      <filesToEnable>");
            foreach (var item in items)
            {
                sb.AppendLine("        <Item>" + item.Path + "</Item>");
            }
            sb.AppendLine("      </filesToEnable>");
            sb.AppendLine("      <txdToLoad />");
            sb.AppendLine("      <txdToUnload />");
            sb.AppendLine("      <residentResources />");
            sb.AppendLine("      <unregisterResources />");
            sb.AppendLine("      <requiresLoadingScreen value=\"false\" />");
            sb.AppendLine("    </Item>");
            sb.AppendLine("  </contentChangeSets>");
            sb.AppendLine("  <patchFiles />");
            sb.AppendLine("</CDataFileMgr__ContentsOfDataFileXml>");
            return sb.ToString();
        }

        private static string BuildSetup2Xml()
        {
            var timestamp = DateTime.Now.ToString("MM/dd/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.AppendLine("<SSetupData>");
            sb.AppendLine("  <deviceName>" + DeviceName + "</deviceName>");
            sb.AppendLine("  <datFile>content.xml</datFile>");
            sb.AppendLine("  <timeStamp>" + timestamp + "</timeStamp>");
            sb.AppendLine("  <nameHash>" + PackName + "</nameHash>");
            sb.AppendLine("  <contentChangeSets />");
            sb.AppendLine("  <contentChangeSetGroups>");
            sb.AppendLine("    <Item>");
            sb.AppendLine("      <NameHash>GROUP_STARTUP</NameHash>");
            sb.AppendLine("      <ContentChangeSets>");
            sb.AppendLine("        <Item>" + ChangeSetName + "</Item>");
            sb.AppendLine("      </ContentChangeSets>");
            sb.AppendLine("    </Item>");
            sb.AppendLine("  </contentChangeSetGroups>");
            sb.AppendLine("  <startupScript />");
            sb.AppendLine("  <scriptCallstackSize value=\"0\" />");
            sb.AppendLine("  <type>EXTRACONTENT_COMPAT_PACK</type>");
            sb.AppendLine("  <order value=\"100\" />");
            sb.AppendLine("  <minorOrder value=\"0\" />");
            sb.AppendLine("  <isLevelPack value=\"false\" />");
            sb.AppendLine("  <dependencyPackHash />");
            sb.AppendLine("  <requiredVersion />");
            sb.AppendLine("  <subPackCount value=\"0\" />");
            sb.AppendLine("</SSetupData>");
            return sb.ToString();
        }

        private static string Bool(bool value) => value ? "true" : "false";
    }
}
