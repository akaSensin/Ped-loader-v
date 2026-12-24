using System;
using System.IO;
using System.Linq;
using System.Text;

namespace PedLoader.Installer
{
    internal static class PedIni
    {
        public const string FileName = "ped.ini";

        /// <summary>
        /// Writes the ped.ini for a ped folder. Only values that differ from the
        /// defaults are written, so the file stays readable and minimal.
        /// </summary>
        public static void Write(PedDefinition ped)
        {
            if (ped == null || string.IsNullOrWhiteSpace(ped.FolderPath)) throw new ArgumentException("Ped has no folder.");
            Directory.CreateDirectory(ped.FolderPath);

            var sb = new StringBuilder();
            sb.AppendLine("; PedLoader ped settings");
            sb.AppendLine("; DisplayName is what the in-game menu shows.");
            sb.AppendLine("; Profile is male / female. Kind=animal marks animals, which always need their own .ymt.");
            sb.AppendLine();
            sb.AppendLine("DisplayName=" + StripLineBreaks(ped.DisplayName));

            if (!string.IsNullOrWhiteSpace(ped.Model) &&
                !ped.Model.Equals(ped.FolderName, StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("Model=" + StripLineBreaks(ped.Model));
            }

            if (ped.ProfileExplicit)
            {
                sb.AppendLine("Profile=" + (string.Equals(ped.Profile, "female", StringComparison.OrdinalIgnoreCase) ? "female" : "male"));
            }

            if (ped.IsStreamedGfx.HasValue)
            {
                sb.AppendLine("IsStreamedGfx=" + (ped.IsStreamedGfx.Value ? "true" : "false"));
            }

            if (!string.IsNullOrEmpty(ped.KindHint))
            {
                sb.AppendLine("Kind=" + StripLineBreaks(ped.KindHint));
            }

            if (!string.IsNullOrWhiteSpace(ped.Voice))
            {
                sb.AppendLine("Voice=" + StripLineBreaks(ped.Voice));
            }

            if (!string.IsNullOrWhiteSpace(ped.MetaMode) && !ped.MetaMode.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("Meta=" + ped.MetaMode);
            }

            var path = Path.Combine(ped.FolderPath, FileName);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        public static void WriteReadme(string pedsRoot)
        {
            var path = Path.Combine(pedsRoot, "_README.txt");
            if (File.Exists(path)) return;

            File.WriteAllText(path,
                "PedLoader - add-on peds\r\n" +
                "=======================\r\n\r\n" +
                "One folder per ped, for example:\r\n\r\n" +
                "  PedLoader\\peds\\Black_Widow\\\r\n" +
                "      black_widow.yft\r\n" +
                "      black_widow.ydd\r\n" +
                "      black_widow.ytd\r\n" +
                "      black_widow.ymt      (optional for humans, required for animals)\r\n\r\n" +
                "Then run PedLoader.Manager.exe and rebuild.\r\n\r\n" +
                "Optional ped.ini in the ped folder:\r\n" +
                "  DisplayName=Black Widow\r\n" +
                "  Model=black_widow\r\n" +
                "  Profile=female\r\n" +
                "  IsStreamedGfx=false\r\n" +
                "  Meta=auto\r\n\r\n" +
                "Profile is male or female and only controls the walk/voice defaults\r\n" +
                "when the ped has no usable .ymt metadata.\r\n",
                new UTF8Encoding(false));
        }

        public static string[] AssetExtensions()
        {
            return new[] { ".yft", ".ydd", ".ytd", ".ymt", ".yld" };
        }

        public static bool IsAsset(string path)
        {
            return AssetExtensions().Contains(Path.GetExtension(path).ToLowerInvariant());
        }

        private static string StripLineBreaks(string value)
        {
            return (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        }
    }
}
