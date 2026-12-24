using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PedLoader.Installer
{
    internal sealed class AddResult
    {
        public bool Ok { get; set; }
        public string Model { get; set; }
        public string Destination { get; set; }
        public bool Streamed { get; set; }
        public int Copied { get; set; }
        public string Message { get; set; }
        public List<string> Candidates { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Copies a downloaded ped into the peds folder and writes its ped.ini.
    /// This is the "add-on ped wizard" step: point at the folder you unzipped, done.
    /// </summary>
    internal static class PedAdder
    {
        private static readonly Regex ValidModel = new Regex("^[a-z0-9_]{1,63}$", RegexOptions.Compiled);

        public static AddResult Add(string pickedPath, string pedsRoot, string displayName = null)
        {
            var result = new AddResult();

            if (string.IsNullOrWhiteSpace(pedsRoot))
            {
                result.Message = "The peds folder is not known yet.";
                return result;
            }

            var source = PedSource.Resolve(pickedPath);
            result.Candidates.AddRange(source.Candidates);
            result.Warnings.AddRange(source.Warnings);

            if (!source.Ok)
            {
                result.Message = source.Message;
                return result;
            }

            var model = (source.Model ?? string.Empty).ToLowerInvariant();
            result.Model = model;
            result.Streamed = source.Streamed;

            if (!ValidModel.IsMatch(model))
            {
                result.Message =
                    "The model name \"" + source.Model + "\" cannot be used.\r\n\r\n" +
                    "A ped's spawn name comes from its .yft file name, and the game only accepts 1-63 " +
                    "lowercase letters, digits or underscores (no spaces, dashes or dots).\r\n\r\n" +
                    "Rename the .yft (and the matching .ydd/.ytd/.ymt), then add it again.";
                return result;
            }

            var folderName = SanitizeFolderName(model);
            var destination = Path.Combine(pedsRoot, folderName);
            result.Destination = destination;

            if (Directory.Exists(destination))
            {
                result.Message = "A ped named \"" + model + "\" is already installed.\r\n\r\n" +
                                 "Remove it first, or use a different .yft name.";
                return result;
            }

            try
            {
                Directory.CreateDirectory(pedsRoot);

                var componentFolder = source.Streamed
                    ? PedSource.FindComponentFolder(source.RootFolder, model)
                    : null;
                var componentName = componentFolder == null ? null : Path.GetFileName(componentFolder);

                Directory.CreateDirectory(destination);

                var copiedFiles = new List<string>();

                // If the source folder holds several peds, only take the one that was chosen.
                var modelsInSource = Directory
                    .GetFiles(source.RootFolder, "*.yft", SearchOption.AllDirectories)
                    .Select(Path.GetFileNameWithoutExtension)
                    .Where(n => !n.EndsWith("_p", StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
                bool filterByModel = modelsInSource > 1;

                var destPrefix = Path.GetFullPath(destination).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                foreach (var file in Directory.GetFiles(source.RootFolder, "*", SearchOption.AllDirectories))
                {
                    bool isAsset = PedIni.IsAsset(file);
                    bool isMeta = IsMetadataFile(file);
                    if (!isAsset && !isMeta) continue;

                    var fullFile = Path.GetFullPath(file);
                    if (fullFile.StartsWith(destPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (filterByModel && !BelongsTo(file, source.RootFolder, model, componentFolder, isMeta)) continue;

                    var relative = file.Substring(source.RootFolder.Length).TrimStart('\\', '/');
                    var targetRelative = isMeta
                        ? Path.GetFileName(file)
                        : NormalizeRelative(relative, model, componentName, source.Streamed);
                    var target = Path.Combine(destination, targetRelative);

                    var targetDirectory = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(targetDirectory)) Directory.CreateDirectory(targetDirectory);

                    if (File.Exists(target))
                    {
                        result.Warnings.Add("Skipped a duplicate file: " + relative);
                        continue;
                    }

                    File.Copy(file, target, false);
                    copiedFiles.Add(target);
                }

                if (copiedFiles.Count == 0)
                {
                    Directory.Delete(destination, true);
                    result.Message = "No .yft / .ydd / .ytd / .ymt files were found to copy.";
                    return result;
                }

                var cleanDisplay = string.IsNullOrWhiteSpace(displayName) ? PrettyName(model) : displayName.Trim();
                if (cleanDisplay.Length > 60) cleanDisplay = cleanDisplay.Substring(0, 60);

                var ped = new PedDefinition
                {
                    FolderPath = destination,
                    FolderName = folderName,
                    Model = model,
                    DisplayName = cleanDisplay,
                    Profile = "male",
                    ProfileExplicit = false,
                    IsStreamedGfx = source.Streamed ? (bool?)true : null,
                    MetaMode = "auto"
                };

                PedIni.Write(ped);

                result.Ok = true;
                result.Copied = copiedFiles.Count;
                return result;
            }
            catch (Exception ex)
            {
                try { if (Directory.Exists(destination)) Directory.Delete(destination, true); } catch { }
                result.Message = "Could not copy the ped: " + ex.Message;
                return result;
            }
        }

        private static bool IsMetadataFile(string file)
        {
            var name = Path.GetFileName(file);
            var ext = Path.GetExtension(file).ToLowerInvariant();
            return name.Equals("peds.meta", StringComparison.OrdinalIgnoreCase) ||
                   ext == ".meta" || ext == ".xml";
        }

        private static bool BelongsTo(string file, string rootFolder, string model, string componentFolder, bool isMeta)
        {
            if (isMeta)
            {
                var name = Path.GetFileName(file);
                if (name.Equals("peds.meta", StringComparison.OrdinalIgnoreCase)) return true;
                var metaStem = Path.GetFileNameWithoutExtension(file);
                return metaStem.Equals(model, StringComparison.OrdinalIgnoreCase) ||
                       metaStem.IndexOf(model, StringComparison.OrdinalIgnoreCase) >= 0;
            }

            if (!string.IsNullOrEmpty(componentFolder))
            {
                var prefix = componentFolder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                if (file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }

            var stem = Path.GetFileNameWithoutExtension(file);
            return stem.Equals(model, StringComparison.OrdinalIgnoreCase) ||
                   stem.Equals(model + "_p", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Keeps the layout GTA V expects: the ped's own files at the top level,
        /// and the body parts in a folder named exactly after the model.
        /// </summary>
        public static string NormalizeRelative(string relative, string model, string componentName, bool streamed)
        {
            var normalized = PedLayout.RelativePathFor(model, relative, streamed);

            // A downloaded pack may use a different folder name for its body parts.
            if (!string.IsNullOrEmpty(componentName) && normalized.IndexOf('\\') > 0)
            {
                var parts = normalized.Split('\\');
                if (parts[0].Equals(componentName.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase) &&
                    !parts[0].Equals(model, StringComparison.OrdinalIgnoreCase))
                {
                    parts[0] = model;
                    normalized = string.Join("\\", parts);
                }
            }

            return normalized;
        }

        public static string SanitizeFolderName(string model)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = model.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
            var name = new string(chars).Trim();
            return name.Length == 0 ? "ped" : name;
        }

        public static string PrettyName(string model)
        {
            var parts = model.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);

            // Drop the Rockstar group/sex prefix so "a_m_y_hipster_01" reads as "Hipster 01".
            if (parts.Length > 3 && parts[0].Length == 1 && parts[1].Length == 1 && parts[2].Length == 1)
            {
                parts = parts.Skip(3).ToArray();
            }

            var words = parts.Select(p => p.Length == 0 ? p : char.ToUpperInvariant(p[0]) + p.Substring(1));
            var name = string.Join(" ", words).Trim();
            return name.Length == 0 ? model : name;
        }
    }
}
