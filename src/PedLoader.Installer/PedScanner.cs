using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PedLoader.Installer
{
    internal sealed class PedDefinition
    {
        public string FolderPath { get; set; }
        public string FolderName { get; set; }
        public string Model { get; set; }
        public string DisplayName { get; set; }
        public string Profile { get; set; } = "male";
        public bool ProfileExplicit { get; set; }
        public string DetectedKind { get; set; } = "";
        public string DetectionSource { get; set; } = "";
        public string KindHint { get; set; } = "";
        public string Voice { get; set; } = "";
        public System.Xml.Linq.XElement SourceItem { get; set; }
        public bool? IsStreamedGfx { get; set; }
        public string MetaMode { get; set; } = "auto";
        public List<string> Files { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public string Error { get; set; }
        public uint Hash { get; set; }

        public override string ToString()
        {
            return (string.IsNullOrWhiteSpace(DisplayName) ? Model : DisplayName) +
                   " (" + Model + (string.IsNullOrEmpty(DetectedKind) ? "" : ", " + DetectedKind) + ")";
        }
    }

    internal static class PedScanner
    {
        private static readonly string[] PedExtensions =
        {
            ".yft", ".ydd", ".ytd", ".ymt", ".yld"
        };

        private static readonly Regex ValidModel = new Regex("^[a-z0-9_]{1,63}$", RegexOptions.Compiled);

        public static List<PedDefinition> Scan(string pedsRoot)
        {
            var result = new List<PedDefinition>();

            if (!Directory.Exists(pedsRoot))
            {
                throw new DirectoryNotFoundException("Ped folder not found: " + pedsRoot);
            }

            foreach (var dir in Directory.GetDirectories(pedsRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                var folderName = Path.GetFileName(dir);
                if (folderName.StartsWith(".", StringComparison.Ordinal)) continue;

                var ped = new PedDefinition
                {
                    FolderPath = dir,
                    FolderName = folderName,
                    DisplayName = folderName
                };

                try
                {
                    ReadPedIni(ped, FindFile(dir, "ped.ini"));
                    ScanFiles(ped);
                }
                catch (Exception ex)
                {
                    ped.Error = ex.Message;
                }

                result.Add(ped);
            }

            var duplicates = result
                .Where(p => string.IsNullOrEmpty(p.Error))
                .GroupBy(p => p.Model, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            foreach (var dupe in duplicates)
            {
                foreach (var ped in result.Where(p => string.Equals(p.Model, dupe, StringComparison.OrdinalIgnoreCase)))
                {
                    ped.Error = "Model name '" + dupe + "' is used by more than one ped folder.";
                }
            }

            return result;
        }

        private static void ScanFiles(PedDefinition ped)
        {
            var all = Directory.GetFiles(ped.FolderPath, "*", SearchOption.AllDirectories)
                .Where(f => !IsIgnored(f))
                .Where(f => PedExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (all.Count == 0)
            {
                throw new InvalidDataException("No .yft / .ydd / .ytd files were found.");
            }

            var yfts = all.Where(f => Path.GetExtension(f).Equals(".yft", StringComparison.OrdinalIgnoreCase)).ToList();
            if (yfts.Count == 0)
            {
                throw new InvalidDataException("This ped has no .yft fragment. A ped model requires a .yft file (a .ydr cannot be used as a ped).");
            }

            string model = ped.Model;
            if (string.IsNullOrWhiteSpace(model))
            {
                var bases = yfts
                    .Select(f => Path.GetFileNameWithoutExtension(f))
                    .Where(s => !s.EndsWith("_p", StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (bases.Count == 1) model = bases[0];
                else if (yfts.Count == 1) model = Path.GetFileNameWithoutExtension(yfts[0]);
                else
                {
                    throw new InvalidDataException(
                        "Several .yft files were found (" + string.Join(", ", yfts.Select(Path.GetFileName)) +
                        "). Create one folder per ped, or set Model= in ped.ini to choose the main model.");
                }
            }

            model = model.Trim().ToLowerInvariant();
            if (!ValidModel.IsMatch(model))
            {
                throw new InvalidDataException(
                    "Invalid model name '" + model + "'. Use 1-63 lowercase letters, digits or underscores (no spaces, dashes or dots).");
            }

            ped.Model = model;
            ped.Hash = Joaat(model);
            DetectKindFromName(ped);

            var matchingYft = yfts.FirstOrDefault(f =>
                Path.GetFileNameWithoutExtension(f).Equals(model, StringComparison.OrdinalIgnoreCase));
            if (matchingYft == null)
            {
                throw new InvalidDataException(
                    "No " + model + ".yft was found. The model name must match the .yft file name.");
            }

            var originalStem = Path.GetFileNameWithoutExtension(matchingYft);
            if (originalStem != model)
            {
                ped.Warnings.Add("File name '" + originalStem + ".yft' is not lowercase; it will be packed as '" + model + ".yft'.");
            }

            foreach (var file in all)
            {
                if (new FileInfo(file).Length == 0)
                {
                    ped.Warnings.Add(Path.GetFileName(file) + " is empty.");
                }
                ped.Files.Add(file);
            }

            bool hasYdd = all.Any(f => Path.GetExtension(f).Equals(".ydd", StringComparison.OrdinalIgnoreCase));
            bool hasYtd = all.Any(f => Path.GetExtension(f).Equals(".ytd", StringComparison.OrdinalIgnoreCase));
            if (!hasYdd) ped.Warnings.Add("No .ydd drawable was found. The ped may load without a body.");
            if (!hasYtd) ped.Warnings.Add("No .ytd texture was found. The ped may appear untextured.");
        }

        private static bool IsIgnored(string path)
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith(".", StringComparison.Ordinal)) return true;

            var ext = Path.GetExtension(name).ToLowerInvariant();
            return ext == ".ini" || ext == ".txt" || ext == ".log" || ext == ".md" ||
                   name.Equals("peds.meta", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("readme", StringComparison.OrdinalIgnoreCase);
        }

        private static void ReadPedIni(PedDefinition ped, string iniPath)
        {
            if (iniPath == null) return;

            foreach (var raw in File.ReadAllLines(iniPath, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("[")) continue;

                var split = line.IndexOf('=');
                if (split <= 0) continue;

                var key = line.Substring(0, split).Trim().ToLowerInvariant();
                var value = line.Substring(split + 1).Trim();

                switch (key)
                {
                    case "model":
                        ped.Model = value;
                        break;
                    case "displayname":
                    case "name":
                        if (value.Length > 0) ped.DisplayName = value;
                        break;
                    case "profile":
                    case "sex":
                        ped.Profile = value.Equals("female", StringComparison.OrdinalIgnoreCase) ? "female" : "male";
                        ped.ProfileExplicit = true;
                        break;
                    case "isstreamedgfx":
                        if (value.Length == 0 || value.Equals("auto", StringComparison.OrdinalIgnoreCase))
                            ped.IsStreamedGfx = null;
                        else
                            ped.IsStreamedGfx = value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                                                value.Equals("1", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "meta":
                        var mode = value.ToLowerInvariant();
                        if (mode == "auto" || mode == "builtin" || mode == "file") ped.MetaMode = mode;
                        else throw new InvalidDataException("ped.ini Meta must be auto, builtin or file.");
                        break;
                    case "kind":
                        var kind = value.ToLowerInvariant();
                        if (kind == "male" || kind == "female" || kind == "animal") ped.KindHint = kind;
                        else if (kind == "auto" || kind.Length == 0) ped.KindHint = string.Empty;
                        else throw new InvalidDataException("ped.ini Kind must be auto, male, female or animal.");
                        break;
                    case "voice":
                        ped.Voice = value;
                        break;
                }
            }
        }

        private static string FindFile(string dir, string name)
        {
            var direct = Path.Combine(dir, name);
            if (File.Exists(direct)) return direct;

            return Directory.GetFiles(dir, name, SearchOption.TopDirectoryOnly)
                .FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        private static void DetectKindFromName(PedDefinition ped)
        {
            var parts = ped.Model.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return;

            var group = parts[0].ToLowerInvariant();
            var sex = parts[1].ToLowerInvariant();

            if (group == "a" && sex == "c")
            {
                ped.DetectedKind = "animal";
                ped.DetectionSource = "file name (a_c_ prefix)";
            }
            else if (sex == "f")
            {
                ped.DetectedKind = "female";
                ped.DetectionSource = "file name";
            }
            else if (sex == "m")
            {
                ped.DetectedKind = "male";
                ped.DetectionSource = "file name";
            }
        }

        public static uint Joaat(string text)
        {
            uint hash = 0;
            foreach (var c in text.ToLowerInvariant())
            {
                hash += c;
                hash += hash << 10;
                hash ^= hash >> 6;
            }
            hash += hash << 3;
            hash ^= hash >> 11;
            hash += hash << 15;
            return hash;
        }
    }
}
