using System;
using System.IO;

namespace PedLoader.Installer
{
    /// <summary>
    /// Decides where a ped's files live, both in the peds folder and inside peds.rpf.
    ///
    /// The game looks for a ped like this:
    ///   peds.rpf\lana.yft                  the model itself, at the root
    ///   peds.rpf\lana.ytd                  its texture, at the root
    ///   peds.rpf\lana\head_000_r.ydd       body parts, in a folder named after the model
    ///
    /// Many downloads ship the body parts flat, next to the .yft, because AddonPeds asked for a
    /// folder by hand. Dropping them at the root makes the game find no components, so every
    /// non-model file is moved into the model folder here.
    /// </summary>
    internal static class PedLayout
    {
        // GTA V ped component names: <component>_<variant>_<r|u|a>_<drawable>[+<part>]
        private static readonly string[] ComponentStems =
        {
            "head", "berd", "hair", "uppr", "lowr", "hand", "feet", "teef",
            "accs", "task", "decl", "jbib", "eyes", "skel", "props", "glasses"
        };

        /// <summary>True when a file name looks like a body part rather than the model itself.</summary>
        public static bool IsComponentStem(string stem)
        {
            if (string.IsNullOrEmpty(stem)) return false;

            var lower = stem.ToLowerInvariant();

            // Props are named p_<component>, for example p_head or p_eyes.
            if (lower.StartsWith("p_", StringComparison.Ordinal)) return true;

            foreach (var name in ComponentStems)
            {
                if (lower.StartsWith(name + "_", StringComparison.Ordinal) || lower.Equals(name, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsMainModel(string stem, string model)
        {
            return stem.Equals(model, StringComparison.OrdinalIgnoreCase) ||
                   stem.Equals(model + "_p", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The path a file should use, relative to the ped folder root and to peds.rpf.
        /// <paramref name="streamed"/> is the ped's IsStreamedGfx flag: true moves body parts into
        /// the model folder even when their name does not look like a component.
        /// </summary>
        public static string RelativePathFor(string model, string relative, bool streamed)
        {
            var normalized = (relative ?? string.Empty).Replace('/', '\\').TrimStart('\\');
            if (normalized.Length == 0) return normalized;

            var fileName = Path.GetFileName(normalized);
            var stem = Path.GetFileNameWithoutExtension(fileName);
            var extension = Path.GetExtension(fileName).ToLowerInvariant();

            if (IsMainModel(stem, model))
            {
                // <model>.yft, <model>.ytd, <model>_p.ymt and friends stay at the root.
                var suffix = stem.Equals(model + "_p", StringComparison.OrdinalIgnoreCase) ? "_p" : string.Empty;
                return model + suffix + extension;
            }

            // Metadata is not a body part and stays where it was.
            if (extension == ".ymt" || extension == ".yld")
            {
                return normalized.ToLowerInvariant();
            }

            var directory = Path.GetDirectoryName(normalized) ?? string.Empty;

            if (directory.Length == 0)
            {
                // Flat download: a body part, or a ped explicitly marked as streamed.
                if (streamed || IsComponentStem(stem))
                {
                    return model + "\\" + fileName.ToLowerInvariant();
                }

                return normalized.ToLowerInvariant();
            }

            // Already nested. Keep the nesting but make the top folder the model name, so a
            // pack that used a different folder name still loads.
            var parts = normalized.Split('\\');
            parts[0] = model;
            return string.Join("\\", parts).ToLowerInvariant();
        }
    }
}
