using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PedLoader.Installer
{
    /// <summary>
    /// Minimal, comment-preserving editor for <c>PedLoader.ini</c>.
    /// Only the keys we are asked to change are touched; every other line,
    /// comment and section stays exactly as the user left it.
    /// </summary>
    internal static class PedLoaderIni
    {
        public const string FileName = "PedLoader.ini";

        public static string Read(string path, string key, string fallback = null)
        {
            try
            {
                if (!File.Exists(path)) return fallback;

                foreach (var line in File.ReadAllLines(path))
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed[0] == ';' || trimmed[0] == '#') continue;

                    var split = trimmed.IndexOf('=');
                    if (split <= 0) continue;

                    if (trimmed.Substring(0, split).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    {
                        return trimmed.Substring(split + 1).Trim();
                    }
                }
            }
            catch
            {
                // A missing or locked ini falls back to the default.
            }

            return fallback;
        }

        public static void Write(string path, IDictionary<string, string> values)
        {
            var lines = new List<string>();

            if (File.Exists(path))
            {
                // Never overwrite an existing config we could not read.
                lines.AddRange(File.ReadAllLines(path));
            }

            if (lines.Count == 0)
            {
                lines.Add("; PedLoader configuration");
                lines.Add("; MenuKey / MenuKey2: a letter, a digit, F1-F12, or a key name such as INSERT, HOME, PGUP.");
                lines.Add("; Language: en, ar, ru, es, de, pt, zh.  AccentColor / TextColor: RRGGBB hex.");
                lines.Add("; AutoSpawn: comma separated model names spawned on game start.");
                lines.Add("");
                lines.Add("[General]");
            }

            foreach (var pair in values)
            {
                bool replaced = false;

                for (int i = 0; i < lines.Count; i++)
                {
                    var trimmed = lines[i].Trim();
                    if (trimmed.Length == 0 || trimmed[0] == ';' || trimmed[0] == '#') continue;

                    var split = trimmed.IndexOf('=');
                    if (split <= 0) continue;

                    if (trimmed.Substring(0, split).Trim().Equals(pair.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        lines[i] = pair.Key + "=" + pair.Value;
                        replaced = true;
                        break;
                    }
                }

                if (!replaced) lines.Add(pair.Key + "=" + pair.Value);
            }

            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var tempPath = path + ".tmp";
            try
            {
                File.WriteAllLines(tempPath, lines, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tempPath, path, null);
                else File.Move(tempPath, path);
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
        }

        public static Dictionary<string, string> ReadAll(string path)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (!File.Exists(path)) return result;

            try
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed[0] == ';' || trimmed[0] == '#' || trimmed[0] == '[') continue;

                    var split = trimmed.IndexOf('=');
                    if (split <= 0) continue;

                    result[trimmed.Substring(0, split).Trim()] = trimmed.Substring(split + 1).Trim();
                }
            }
            catch { }

            return result;
        }

        public static List<string> SplitList(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return new List<string>();

            return value
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Trim())
                .Where(part => part.Length > 0)
                .ToList();
        }
    }
}
