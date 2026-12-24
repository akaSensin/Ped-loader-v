using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PedLoader.Installer
{
    internal sealed class PedSourceResult
    {
        public bool Ok { get; set; }
        public string RootFolder { get; set; }
        public string Model { get; set; }
        public bool Streamed { get; set; }
        public string Message { get; set; }
        public List<string> Candidates { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Turns "the folder/file the user pointed at" into a ped source: which folder to copy,
    /// which model name to use, and whether it is a streamed (component folder) ped.
    ///
    /// Accepts any of the shapes add-on peds are actually distributed in:
    ///   ...\Black_Widow\black_widow.yft (+ .ydd .ytd .ymt)      -> non-streamed ped
    ///   ...\Black_Widow\black_widow.yft + ...\Black_Widow\black_widow\head_000_r.ydd
    ///                                                          -> streamed ped
    ///   ...\Black_Widow\black_widow\head_000_r.ydd (inner folder picked)
    ///                                                          -> resolved to the parent
    /// </summary>
    internal static class PedSource
    {
        private static readonly string[] ModelExtensions = { ".yft" };
        private static readonly string[] ComponentExtensions = { ".ydd", ".ytd" };

        public static PedSourceResult Resolve(string pickedPath)
        {
            var result = new PedSourceResult();

            if (string.IsNullOrWhiteSpace(pickedPath))
            {
                result.Message = "No folder or file was selected.";
                return result;
            }

            string path;
            try
            {
                path = Path.GetFullPath(pickedPath.Trim().Trim('"'));
            }
            catch (Exception ex)
            {
                result.Message = "That path is not valid: " + ex.Message;
                return result;
            }

            if (File.Exists(path))
            {
                var extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension != ".yft")
                {
                    // Accept any file inside the ped folder and use its directory.
                    path = Path.GetDirectoryName(path);
                    if (string.IsNullOrEmpty(path))
                    {
                        result.Message = "That file is not inside a folder.";
                        return result;
                    }
                }
                else
                {
                    var model = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                    result.Ok = true;
                    result.RootFolder = Path.GetDirectoryName(path);
                    result.Model = model;
                    DetectStreamed(result);
                    return result;
                }
            }

            if (!Directory.Exists(path))
            {
                result.Message = "That folder does not exist any more.";
                return result;
            }

            var searchRoot = path;

            var models = FindModels(searchRoot);

            if (models.Count == 1)
            {
                result.Ok = true;
                result.RootFolder = searchRoot;
                result.Model = models[0];
                DetectStreamed(result);
                return result;
            }

            if (models.Count > 1)
            {
                result.Candidates.AddRange(models);
                result.Message = "This folder contains several ped models. Choose the one you want to add.";
                return result;
            }

            // No .yft here. The user may have picked the inner body-part folder, e.g.
            // "Batman\batman" instead of "Batman". Only accept that when the parent
            // actually carries a matching "batman.yft" - never guess from loose neighbours.
            var folderName = new DirectoryInfo(searchRoot).Name;
            var parent = Directory.GetParent(searchRoot);
            if (parent != null && File.Exists(Path.Combine(parent.FullName, folderName + ".yft")))
            {
                result.Ok = true;
                result.RootFolder = parent.FullName;
                result.Model = folderName.ToLowerInvariant();
                result.Warnings.Add("The selected folder has no .yft, so \"" + parent.Name + "\" was used instead.");
                DetectStreamed(result);
                return result;
            }

            result.Message = ExplainMissingModel(searchRoot);
            return result;
        }

        private static List<string> FindModels(string folder)
        {
            try
            {
                return Directory
                    .GetFiles(folder, "*.yft", SearchOption.AllDirectories)
                    .Select(Path.GetFileNameWithoutExtension)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Where(name => !name.EndsWith("_p", StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        private static void DetectStreamed(PedSourceResult result)
        {
            var componentFolder = FindComponentFolder(result.RootFolder, result.Model);
            if (componentFolder != null)
            {
                result.Streamed = true;
                if (!string.Equals(Path.GetFileName(componentFolder), result.Model, StringComparison.OrdinalIgnoreCase))
                {
                    result.Warnings.Add("The component folder is named \"" + Path.GetFileName(componentFolder) + "\" " +
                                        "but the model is \"" + result.Model +
                                        "\". It will be packed as \"" + result.Model + "\" so the game can find it.");
                }
                return;
            }

            // Body parts sitting flat next to the .yft are still body parts: they have to end
            // up in a folder named after the model, so the ped counts as streamed.
            if (HasFlatComponents(result.RootFolder, result.Model))
            {
                result.Streamed = true;
                result.Warnings.Add("Body parts were found next to " + result.Model +
                                    ".yft with no folder; they will be put in a \"" + result.Model +
                                    "\" folder so the game can find them.");
            }
        }

        private static bool HasFlatComponents(string rootFolder, string model)
        {
            if (string.IsNullOrEmpty(rootFolder) || !Directory.Exists(rootFolder)) return false;

            try
            {
                return Directory.GetFiles(rootFolder, "*", SearchOption.TopDirectoryOnly)
                    .Where(file => ComponentExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()))
                    .Select(file => Path.GetFileNameWithoutExtension(file))
                    .Any(stem => !PedLayout.IsMainModel(stem, model) && PedLayout.IsComponentStem(stem));
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Finds the folder that holds the ped's body parts. Add-on peds use a folder whose
        /// name matches the model, but some packs use a differently named one.
        /// </summary>
        public static string FindComponentFolder(string rootFolder, string model)
        {
            if (string.IsNullOrEmpty(rootFolder) || !Directory.Exists(rootFolder)) return null;

            var direct = Path.Combine(rootFolder, model);
            if (HasComponents(direct)) return direct;

            // Another folder that holds only drawables is still a component folder when the
            // pack ships a single ped, which is the normal case.
            var candidates = Directory.GetDirectories(rootFolder)
                .Where(dir => HasComponents(dir))
                .Where(dir => !Path.GetFileName(dir).Equals("peds", StringComparison.OrdinalIgnoreCase))
                .ToList();

            return candidates.Count == 1 ? candidates[0] : null;
        }

        private static bool HasComponents(string folder)
        {
            if (!Directory.Exists(folder)) return false;

            try
            {
                return Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                    .Any(file => ComponentExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()));
            }
            catch
            {
                return false;
            }
        }

        private static string ExplainMissingModel(string folder)
        {
            bool hasDrawables = EnumerateFilesSafe(folder)
                .Any(file => ComponentExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()));

            if (hasDrawables)
            {
                return "This folder only has body-part files (.ydd / .ytd), not the ped's .yft character file.\r\n\r\n" +
                       "Pick the folder that contains the .yft \u2014 usually the outer folder you unzipped, " +
                       "for example \"Black_Widow\" rather than \"Black_Widow\\black_widow\".";
            }

            return "No .yft file was found in this folder or its parent.\r\n\r\n" +
                   "A ped model needs exactly one .yft (the character file). Check that you picked the ped " +
                   "folder itself, not the ZIP file, and that the .yft was not left behind when unzipping.";
        }

        internal static IEnumerable<string> EnumerateFilesSafe(string root)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var dir = stack.Pop();
                string[] files = null;
                try { files = Directory.GetFiles(dir); }
                catch { continue; }

                foreach (var file in files) yield return file;

                string[] subdirs = null;
                try { subdirs = Directory.GetDirectories(dir); }
                catch { continue; }

                foreach (var subdir in subdirs) stack.Push(subdir);
            }
        }
    }
}
