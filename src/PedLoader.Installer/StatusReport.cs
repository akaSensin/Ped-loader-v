using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CodeWalker.GameFiles;

namespace PedLoader.Installer
{
    /// <summary>
    /// Read-only "is my install healthy?" report. Changes nothing on disk.
    /// </summary>
    internal static class StatusReport
    {
        private const string PackName = "pedloader";

        public static int Run(string gameDir, Action<string> write)
        {
            var problems = new List<string>();
            var runtimeDir = Path.Combine(gameDir, "PedLoader");
            var pedsRoot = Path.Combine(runtimeDir, "peds");

            write("GTA V folder: " + gameDir);
            write("");

            // ScriptHook
            var scriptHook = Path.Combine(gameDir, "ScriptHookV.dll");
            Line(write, File.Exists(scriptHook), "ScriptHookV.dll",
                File.Exists(scriptHook) ? "present" : "MISSING - download it from dev-c.com/gtav/scripthookv");
            if (!File.Exists(scriptHook)) problems.Add("ScriptHookV.dll is not installed.");

            // ASI
            var asi = Path.Combine(gameDir, "PedLoader.asi");
            Line(write, File.Exists(asi), "PedLoader.asi (game root)",
                File.Exists(asi) ? "present" : "not there yet - it is copied on the first successful build");
            if (!File.Exists(asi)) problems.Add("PedLoader.asi is not in the game root.");

            // Target
            var target = BuildPipeline.ResolveTarget(gameDir, "auto");
            var updateRpf = Path.Combine(gameDir, target == "mods" ? @"mods\update" : @"update", "update.rpf");
            var updateExists = File.Exists(updateRpf);
            Line(write, updateExists, "update.rpf (" + target + ")", updateExists ? updateRpf : "MISSING");
            if (!updateExists) problems.Add("update.rpf was not found; pedloader cannot be registered.");

            // Pack
            var packDir = Path.Combine(gameDir,
                target == "mods" ? @"mods\update\x64\dlcpacks" : @"update\x64\dlcpacks", PackName);
            var dlc = Path.Combine(packDir, "dlc.rpf");
            var dlcExists = File.Exists(dlc);
            Line(write, dlcExists, "pedloader\\dlc.rpf",
                dlcExists
                    ? new FileInfo(dlc).Length.ToString("N0") + " bytes, " +
                      File.GetLastWriteTime(dlc).ToString("yyyy-MM-dd HH:mm")
                    : "not built yet");
            if (!dlcExists)
            {
                problems.Add("No dlc.rpf yet. Add your peds, then click Build & install (or run PedLoader.Install.exe).");
            }
            else
            {
                DescribePack(dlc, write, problems);
            }

            // Peds
            var pedFolders = Directory.Exists(pedsRoot)
                ? Directory.GetDirectories(pedsRoot).Where(d => !Path.GetFileName(d).StartsWith(".")).ToList()
                : new List<string>();

            write("");
            if (pedFolders.Count == 0)
            {
                Line(write, false, "Ped folders", "none in " + pedsRoot);
                problems.Add("No ped folders found. Use Add ped folder in the manager.");
            }
            else
            {
                List<PedDefinition> scanned;
                try
                {
                    scanned = PedScanner.Scan(pedsRoot);
                    PedMeta.Prepare(scanned, new List<string>());
                }
                catch (Exception ex)
                {
                    scanned = new List<PedDefinition>();
                    write("  Peds            : could not scan (" + ex.Message + ")");
                }

                var usable = scanned.Count(p => string.IsNullOrEmpty(p.Error));
                write("  Peds            : " + scanned.Count + " folder(s), " + usable + " usable");
                foreach (var ped in scanned.OrderBy(p => p.Model, StringComparer.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(ped.Error))
                    {
                        var kind = string.IsNullOrEmpty(ped.DetectedKind) ? "unknown" : ped.DetectedKind;
                        write("    - " + ped.Model + " (" + ped.DisplayName + ", " + kind + ")");
                    }
                    else
                    {
                        write("    ! " + ped.FolderName + ": " + ped.Error);
                        problems.Add(ped.FolderName + ": " + ped.Error);
                    }
                }
            }

            // Index
            var index = Path.Combine(runtimeDir, "peds.index");
            if (File.Exists(index))
            {
                var count = File.ReadAllLines(index).Count(l => l.Length > 0 && !l.StartsWith("#"));
                write("  peds.index      : " + count + " ped(s)");
            }
            else
            {
                write("  peds.index      : not written yet");
            }
            // dlclist
            write("");
            var registration = CheckRegistration(updateRpf);
            Line(write, registration == true, "dlclist registration",
                registration == true ? "dlcpacks:/pedloader/ is present"
                    : registration == false ? "dlcpacks:/pedloader/ is NOT present"
                    : "could not read dlclist.xml (encrypted archive?)");
            if (registration == false) problems.Add("dlclist.xml does not list dlcpacks:/pedloader/.");

            write("");
            if (problems.Count == 0)
            {
                write("Everything looks complete. Start GTA V and press L.");
                write("If the ped still does not spawn, see PedLoader\\PedLoader.log.");
                return BuildPipeline.ExitOk;
            }

            write("To fix:");
            foreach (var problem in problems) write("  - " + problem);
            return BuildPipeline.ExitNoPeds;
        }

        private static void Line(Action<string> write, bool ok, string label, string detail)
        {
            write("  " + (ok ? "[ok]  " : "[--]  ") + label.PadRight(30) + detail);
        }

        private static void DescribePack(string dlcPath, Action<string> write, List<string> problems)
        {
            try
            {
                var rpf = new RpfFile(dlcPath, "dlc.rpf");
                var errors = new List<string>();
                rpf.ScanStructure(_ => { }, e => errors.Add(e));

                if (errors.Count > 0)
                {
                    write("  Pack contents   : could not read (" + errors[0] + ")");
                    problems.Add("The installed dlc.rpf cannot be read; rebuild it.");
                    return;
                }

                var names = new HashSet<string>(
                    rpf.AllEntries.Select(e => e.Path.Replace('/', '\\').ToLowerInvariant()),
                    StringComparer.OrdinalIgnoreCase);

                var missing = new[] { "setup2.xml", "content.xml", "common\\data\\peds.meta" }
                    .Where(required => !names.Any(n => n.EndsWith("\\" + required, StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                var nested = rpf.Children.FirstOrDefault(c =>
                    c.NameLower.Equals("peds.rpf", StringComparison.OrdinalIgnoreCase));
                var modelFiles = nested == null
                    ? 0
                    : nested.AllEntries.OfType<RpfFileEntry>().Count();

                write("  Pack contents   : " +
                      (missing.Count == 0 ? "manifests ok" : "MISSING " + string.Join(", ", missing)) +
                      ", " + modelFiles + " file(s) in peds.rpf");

                if (missing.Count > 0) problems.Add("The pack is missing " + string.Join(", ", missing) + ".");
                if (modelFiles == 0) problems.Add("peds.rpf is empty; rebuild after adding peds.");
            }
            catch (Exception ex)
            {
                write("  Pack contents   : could not read (" + ex.Message + ")");
            }
        }

        private static bool? CheckRegistration(string updateRpf)
        {
            if (!File.Exists(updateRpf)) return null;

            try
            {
                var rpf = new RpfFile(updateRpf, updateRpf);
                var errors = new List<string>();
                rpf.ScanStructure(_ => { }, e => errors.Add(e));
                if (errors.Count > 0) return null;

                var entry = rpf.AllEntries
                    .OfType<RpfFileEntry>()
                    .FirstOrDefault(e => e.Path.Replace('/', '\\')
                        .EndsWith("\\common\\data\\dlclist.xml", StringComparison.OrdinalIgnoreCase));

                if (entry == null) return null;

                var data = rpf.ExtractFile(entry);
                if (data == null || data.Length == 0) return null;

                var text = Encoding.UTF8.GetString(data);
                if (text.IndexOf('\0') >= 0) return null; // undecrypted content

                return text.IndexOf("dlcpacks:/pedloader", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       text.IndexOf("dlc_pedloader", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return null;
            }
        }
    }
}
