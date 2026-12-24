using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PedLoader.Installer
{
    internal static class GameLocator
    {
        public static string Find(string explicitPath)
        {
            if (!string.IsNullOrWhiteSpace(explicitPath))
            {
                var dir = Normalize(explicitPath);
                if (IsGameFolder(dir)) return dir;
                throw new DirectoryNotFoundException("The --game path does not contain GTA5.exe: " + dir);
            }

            foreach (var candidate in EnumerateCandidates())
            {
                if (IsGameFolder(candidate)) return Normalize(candidate);
            }

            throw new DirectoryNotFoundException(
                "GTA V was not found. Choose your Grand Theft Auto V folder (containing GTA5.exe) in Ped Loader V.");
        }

        public static bool IsGameFolder(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
            return File.Exists(Path.Combine(dir, "GTA5.exe"));
        }

        public static string Normalize(string dir)
        {
            var full = Path.GetFullPath(dir);
            var root = Path.GetPathRoot(full);
            if (string.Equals(full.TrimEnd('\\', '/'), root?.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                return root;
            }
            return full.TrimEnd('\\', '/');
        }

        private static IEnumerable<string> EnumerateCandidates()
        {
            // Strongest signal first: if this tool lives inside a GTA V folder tree
            // (for example <game>\scripts\PedLoader\ or <game>\PedLoader\), use that.
            // A registry entry can point at a different or stale install.
            var current = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            for (int i = 0; i < 5 && current != null; i++, current = current.Parent)
            {
                if (IsGameFolder(current.FullName)) yield return current.FullName;
            }

            var cwd = Directory.GetCurrentDirectory();
            for (int i = 0; i < 5; i++)
            {
                if (IsGameFolder(cwd)) yield return cwd;
                var parent = Directory.GetParent(cwd);
                if (parent == null) break;
                cwd = parent.FullName;
            }

            foreach (var baseKey in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                {
                    var rockstar = ReadRegistry(baseKey, view, @"SOFTWARE\Rockstar Games\Grand Theft Auto V", "InstallFolder");
                    if (rockstar != null) yield return rockstar;

                    var steam = ReadRegistry(baseKey, view, @"SOFTWARE\Valve\Steam", "InstallPath") ??
                                ReadRegistry(baseKey, view, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
                    if (steam != null)
                    {
                        foreach (var lib in EnumerateSteamLibraries(steam))
                        {
                            yield return Path.Combine(lib, "steamapps", "common", "Grand Theft Auto V");
                        }
                    }
                }
            }

            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            yield return Path.Combine(programFiles, "Epic Games", "GTAV");
            yield return Path.Combine(programFilesX86, "Epic Games", "GTAV");
            yield return Path.Combine(programFiles, "Rockstar Games", "Grand Theft Auto V");
            yield return Path.Combine(programFilesX86, "Rockstar Games", "Grand Theft Auto V");
            yield return Path.Combine(programFilesX86, "Steam", "steamapps", "common", "Grand Theft Auto V");

            foreach (var fromEpic in EnumerateEpicCandidates()) yield return fromEpic;
        }

        private static string ReadRegistry(RegistryHive hive, RegistryView view, string keyPath, string valueName)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (var key = baseKey.OpenSubKey(keyPath))
                {
                    return key?.GetValue(valueName) as string;
                }
            }
            catch
            {
                return null;
            }
        }

        private static IEnumerable<string> EnumerateSteamLibraries(string steamPath)
        {
            yield return steamPath;

            var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) yield break;

            string text;
            try { text = File.ReadAllText(vdf); }
            catch { yield break; }

            foreach (Match match in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
            {
                var path = match.Groups[1].Value.Replace("\\\\", "\\");
                if (Directory.Exists(path)) yield return path;
            }
        }

        private static IEnumerable<string> EnumerateEpicCandidates()
        {
            var manifest = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");

            if (!File.Exists(manifest)) yield break;

            string text;
            try { text = File.ReadAllText(manifest); }
            catch { yield break; }

            foreach (Match match in Regex.Matches(text, "\"InstallLocation\"\\s*:\\s*\"([^\"]+)\""))
            {
                var path = match.Groups[1].Value.Replace("\\\\", "\\");
                if (Directory.Exists(path)) yield return path;
            }
        }
    }
}
