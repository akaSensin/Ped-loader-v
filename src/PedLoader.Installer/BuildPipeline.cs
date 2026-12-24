using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using CodeWalker.GameFiles;

namespace PedLoader.Installer
{
    internal sealed class BuildRequest
    {
        public string GameDir { get; set; }
        public string PedsRoot { get; set; }
        public string Target { get; set; } = "auto";
        public string Profile { get; set; }
        public bool DryRun { get; set; }
        public bool NoRegister { get; set; }
        public bool BackupRpf { get; set; }
        public bool AllowBase { get; set; }
        public bool RequireGameClosed { get; set; } = true;
    }

    internal sealed class BuildResult
    {
        public int ExitCode { get; set; }
        public string Target { get; set; } = "";
        public string PackPath { get; set; } = "";
        public string RuntimeDir { get; set; } = "";
        public bool Registered { get; set; }
        public List<PedDefinition> Installed { get; set; } = new List<PedDefinition>();
        public List<PedDefinition> Rejected { get; set; } = new List<PedDefinition>();
    }

    internal static class BuildPipeline
    {
        public const int ExitOk = 0;
        public const int ExitError = 1;
        public const int ExitNoPeds = 2;
        public const int ExitRegisterFailed = 3;
        public const string Version = "1.0.0";

        public static string DefaultPedsRoot(string gameDir)
        {
            return Path.Combine(gameDir, "PedLoader", "peds");
        }

        public static BuildResult Run(BuildRequest request)
        {
            var result = new BuildResult();

            var gameDir = GameLocator.Normalize(request.GameDir);
            var runtimeDir = Path.Combine(gameDir, "PedLoader");
            result.RuntimeDir = runtimeDir;

            var pedsRoot = string.IsNullOrWhiteSpace(request.PedsRoot)
                ? DefaultPedsRoot(gameDir)
                : GameLocator.Normalize(request.PedsRoot);

            Directory.CreateDirectory(runtimeDir);
            Directory.CreateDirectory(pedsRoot);
            PedIni.WriteReadme(pedsRoot);

            if (!File.Exists(Path.Combine(gameDir, "ScriptHookV.dll")))
            {
                Log.Warn("ScriptHookV.dll is not in the game folder. PedLoader.asi will not load without it.");
            }

            if (request.RequireGameClosed && IsGameRunning() && !request.NoRegister && !request.DryRun)
            {
                Log.Error("GTA V is running. Close the game before installing, otherwise the pack or update.rpf can be corrupted.");
                result.ExitCode = ExitError;
                return result;
            }

            Log.Info("Ped source folder: " + pedsRoot);

            List<PedDefinition> peds;
            try
            {
                peds = PedScanner.Scan(pedsRoot);
            }
            catch (Exception ex)
            {
                Log.Error(ex.Message);
                result.ExitCode = ExitError;
                return result;
            }

            if (peds.Count == 0)
            {
                Log.Warn("No ped folders found in " + pedsRoot);
                Log.Info("Create one folder per ped, for example: PedLoader\\peds\\Black_Widow\\black_widow.yft ...");
                result.ExitCode = ExitNoPeds;
                return result;
            }

            foreach (var ped in peds)
            {
                if (!string.IsNullOrEmpty(ped.Error))
                {
                    Log.Error(ped.FolderName + ": " + ped.Error);
                    result.Rejected.Add(ped);
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(request.Profile))
                {
                    ped.Profile = request.Profile.Equals("female", StringComparison.OrdinalIgnoreCase) ? "female" : "male";
                    ped.ProfileExplicit = true;
                }

                Log.Info("Ped " + ped.Model + " (" + ped.DisplayName + "), " + ped.Files.Count + " file(s)");
                foreach (var warning in ped.Warnings) Log.Warn("  " + warning);
            }

            var validPeds = peds.Where(p => string.IsNullOrEmpty(p.Error)).ToList();
            var warnings = new List<string>();
            byte[] meta;

            try
            {
                PedMeta.Prepare(validPeds, warnings);

                foreach (var ped in validPeds.Where(p => !string.IsNullOrEmpty(p.Error)))
                {
                    Log.Error(ped.FolderName + ": " + ped.Error);
                    result.Rejected.Add(ped);
                }

                validPeds = validPeds.Where(p => string.IsNullOrEmpty(p.Error)).ToList();

                if (validPeds.Count == 0)
                {
                    Log.Error("No usable peds were found. Nothing to install.");
                    result.ExitCode = ExitNoPeds;
                    return result;
                }

                foreach (var ped in validPeds)
                {
                    Log.Info("  " + ped.Model + ": " + ped.DetectedKind + " (" + ped.DetectionSource + ")" +
                             (ped.SourceItem != null ? ", using supplied metadata" : ", using built-in profile"));
                }

                meta = PedMeta.Build(validPeds, warnings);
            }
            catch (Exception ex)
            {
                Log.Error("Could not build peds.meta: " + ex.Message);
                result.ExitCode = ExitError;
                return result;
            }

            foreach (var warning in warnings) Log.Warn(warning);

            result.Installed = validPeds;
            result.Target = ResolveTarget(gameDir, request.Target);

            if (result.Target == "mods" && !File.Exists(Path.Combine(gameDir, "OpenIV.asi")))
            {
                Log.Warn("Using the mods folder, but OpenIV.asi was not found in the game folder. " +
                         "If the game does not load the pack, install OpenIV.asi or patch the base game instead.");
            }

            if (result.Target == "base" && !request.NoRegister && !request.DryRun && !request.AllowBase)
            {
                Log.Error("Refusing to modify the base game update.rpf without explicit approval.");
                Log.Info("Recommended: install OpenIV.asi and create a mods folder, then re-run.");
                result.ExitCode = ExitError;
                return result;
            }

            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            var buildRoot = Path.Combine(runtimeDir, ".build-" + stamp);
            var packDirectory = Path.Combine(buildRoot, PackBuilder.PackName);

            try
            {
                PackBuilder.Build(buildRoot, validPeds, meta, Log.Info);
                PackBuilder.Verify(packDirectory, validPeds);
                Log.Info("Pack verification passed.");
            }
            catch (Exception ex)
            {
                Log.Error("Pack build failed: " + ex.Message);
                Log.Info("The partial build was kept for inspection: " + buildRoot);
                result.ExitCode = ExitError;
                return result;
            }

            var dlcRoot = result.Target == "mods"
                ? Path.Combine(gameDir, "mods", "update", "x64", "dlcpacks")
                : Path.Combine(gameDir, "update", "x64", "dlcpacks");

            var finalDir = Path.Combine(dlcRoot, PackBuilder.PackName);
            var finalDlc = Path.Combine(finalDir, "dlc.rpf");
            result.PackPath = finalDlc;
            var incoming = finalDlc + ".new";

            try
            {
                Directory.CreateDirectory(finalDir);
                if (request.DryRun)
                {
                    Log.Info("[dry run] would install " + finalDlc);
                }
                else
                {
                    File.Copy(Path.Combine(packDirectory, "dlc.rpf"), incoming, true);
                    if (File.Exists(finalDlc)) File.Replace(incoming, finalDlc, null);
                    else File.Move(incoming, finalDlc);
                    Log.Info("Installed " + finalDlc);
                }
            }
            catch (Exception ex)
            {
                try { if (File.Exists(incoming)) File.Delete(incoming); } catch { }
                Log.Error("Could not install the pack: " + ex.Message);
                Log.Info("The built pack is still available at " + Path.Combine(packDirectory, "dlc.rpf"));
                result.ExitCode = ExitError;
                return result;
            }

            if (!request.DryRun)
            {
                var indexPath = Path.Combine(runtimeDir, "peds.index");
                var indexTemp = indexPath + ".tmp";
                try
                {
                    File.WriteAllText(indexTemp, BuildIndex(validPeds), new UTF8Encoding(false));
                    if (File.Exists(indexPath)) File.Replace(indexTemp, indexPath, null);
                    else File.Move(indexTemp, indexPath);
                }
                catch
                {
                    try { if (File.Exists(indexTemp)) File.Delete(indexTemp); } catch { }
                    throw;
                }
                Log.Info("Wrote " + indexPath);

                WriteDefaultConfig(Path.Combine(runtimeDir, "PedLoader.ini"));
                CopyAsi(gameDir);
            }

            CleanupBuild(buildRoot);
            CleanupStaleBuilds(runtimeDir);

            if (request.NoRegister)
            {
                Log.Warn("Registration skipped. The pack will not load until 'dlcpacks:/pedloader/' is in dlclist.xml.");
                result.ExitCode = ExitOk;
                return result;
            }

            try
            {
                var updateRpf = DlcRegistrar.FindUpdateRpf(gameDir, result.Target);
                if (DlcRegistrar.NeedsGameKeys(updateRpf))
                {
                    LoadGameKeys(gameDir);
                }
                else
                {
                    Log.Info("update.rpf is not encrypted; skipping the key scan.");
                }

                DlcRegistrar.Register(gameDir, updateRpf, Path.Combine(runtimeDir, "backup"),
                    request.DryRun, request.BackupRpf, Log.Info);

                result.Registered = !request.DryRun;
            }
            catch (Exception ex)
            {
                Log.Error("DLC registration failed: " + ex.Message);
                Log.Info("The pack is installed but will not load until registration succeeds.");
                Log.Info("If GTA V was running, close it and re-run the installer.");
                result.ExitCode = ExitRegisterFailed;
                return result;
            }

            result.ExitCode = ExitOk;
            return result;
        }

        public static string ResolveTarget(string gameDir, string requested)
        {
            if (requested == "mods" || requested == "base") return requested;

            var modsDir = Path.Combine(gameDir, "mods");
            var modsRpf = Path.Combine(modsDir, "update", "update.rpf");
            return File.Exists(modsRpf) ? "mods" : "base";
        }

        public static bool IsGameRunning()
        {
            try
            {
                return Process.GetProcessesByName("GTA5").Length > 0 ||
                       Process.GetProcessesByName("GTA5_Enhanced").Length > 0;
            }
            catch
            {
                return false;
            }
        }

        public static void LoadGameKeys(string gameDir)
        {
            if (GTA5Keys.PC_AES_KEY != null && GTA5Keys.PC_AES_KEY.Length > 0)
            {
                Log.Debug("Reusing cached GTA V RPF keys.");
                return;
            }

            var exePath = Path.Combine(gameDir, "GTA5.exe");
            if (!File.Exists(exePath))
            {
                throw new FileNotFoundException("GTA5.exe was not found; the RPF encryption keys cannot be read.");
            }

            Log.Info("Reading RPF keys from GTA5.exe (this can take a moment)...");
            try
            {
                GTA5Keys.Generate(File.ReadAllBytes(exePath), message => Log.Debug(message));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    "Could not read the RPF keys from GTA5.exe. This tool currently supports the Legacy PC build. " + ex.Message);
            }

            if (GTA5Keys.PC_AES_KEY == null)
            {
                throw new InvalidOperationException(
                    "The RPF AES key was not found in GTA5.exe. This game build is not supported yet.");
            }
        }

        public static string BuildIndex(IEnumerable<PedDefinition> peds)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# PedLoader peds index v1");
            sb.AppendLine("# hash|model|display|folder");
            foreach (var ped in peds.OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase))
            {
                sb.Append("0x").Append(ped.Hash.ToString("X8")).Append('|');
                sb.Append(ped.Model).Append('|');
                sb.Append(Clean(ped.DisplayName)).Append('|');
                sb.AppendLine(Clean(ped.FolderName));
            }
            return sb.ToString();
        }

        private static string Clean(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var chars = value.Select(c => c == '|' || char.IsControl(c) ? ' ' : c).ToArray();
            return new string(chars).Trim();
        }

        public static void WriteDefaultConfig(string path)
        {
            if (File.Exists(path))
            {
                Log.Info("Keeping existing " + path);
                return;
            }

            File.WriteAllText(path,
                "; PedLoader configuration\r\n" +
                "; MenuKey and MenuKey2 accept a letter, a digit, F1-F12, or names such as INSERT, DELETE, HOME, END,\r\n" +
                "; PGUP, PGDN, SPACE, ENTER, TAB, ESC, LSHIFT, RSHIFT, LCTRL, RCTRL, LALT, RALT and arrow keys.\r\n" +
                "; Leave MenuKey2 empty to use only one key.\r\n" +
                ";\r\n" +
                "; Language: en, ar, ru, es, de, pt or zh (in-game menu and the manager).\r\n" +
                "; AccentColor / TextColor: RRGGBB hex. Default is a black panel with white text.\r\n" +
                "; AutoSpawn: comma separated model names spawned when the game starts.\r\n" +
                "; AutoSpawnRole: None, Follower or Guard.  AutoSpawnNaked: true/false.\r\n" +
                "; ShowHints: blips on peds PedLoader spawned. Off by default.\r\n" +
                "; CameraMotion: static or bob.  CameraDistance: 0.6 - 2.0 zoom.\r\n" +
                "; MaxSpawned: how many of our peds may exist at once (1-40). The game's ped\r\n" +
                "; pool is fixed, so going far beyond this can crash it.\r\n" +
                "; Animations come from PedLoader\\animations.txt (dictionary|clip|label).\r\n" +
                "\r\n" +
                "[General]\r\n" +
                "MenuKey=L\r\n" +
                "MenuKey2=\r\n" +
                "LogLevel=Info\r\n" +
                "SpawnDistance=2.0\r\n" +
                "Language=en\r\n" +
                "AccentColor=FFFFFF\r\n" +
                "TextColor=FFFFFF\r\n" +
                "BackgroundColor=000000\r\n" +
                "ShowHints=false\r\n" +
                "CameraMotion=static\r\n" +
                "CameraDistance=1.0\r\n" +
                "MaxSpawned=12\r\n" +
                "AutoSpawn=\r\n" +
                "AutoSpawnRole=None\r\n" +
                "AutoSpawnNaked=false\r\n",
                new UTF8Encoding(false));

            Log.Info("Wrote default config " + path);
        }

        public static void CopyAsi(string gameDir)
        {
            var target = Path.Combine(gameDir, "PedLoader.asi");
            var local = FindAsiSource();
            if (local == null)
            {
                if (File.Exists(target))
                {
                    Log.Info("PedLoader.asi is already in the game folder.");
                }
                else
                {
                    Log.Warn("PedLoader.asi was not found next to this program. Copy it into the game folder manually.");
                }
                return;
            }
            if (File.Exists(target))
            {
                try
                {
                    var existing = File.ReadAllBytes(target);
                    var incoming = File.ReadAllBytes(local);
                    if (existing.Length == incoming.Length && existing.SequenceEqual(incoming))
                    {
                        Log.Info("PedLoader.asi is already up to date.");
                        return;
                    }

                    var backup = target + ".bak";
                    File.Copy(target, backup, true);
                    Log.Info("Existing PedLoader.asi differs; backed it up to " + backup);
                }
                catch (Exception ex)
                {
                    Log.Warn("Could not compare the existing PedLoader.asi (" + ex.Message + "); it will not be replaced.");
                    return;
                }
            }

            try
            {
                File.Copy(local, target, true);
                Log.Info("Installed PedLoader.asi to " + target);
            }
            catch (Exception ex)
            {
                Log.Warn("Could not copy PedLoader.asi: " + ex.Message);
            }
        }

        /// <summary>
        /// Only check beside the Manager executable so an older PedLoader.asi in a parent
        /// folder can never silently overwrite a newer ASI in the game directory.
        /// </summary>
        private static string FindAsiSource()
        {
            var candidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PedLoader.asi");
            return File.Exists(candidate) ? candidate : null;
        }

        private static void CleanupStaleBuilds(string runtimeDir)
        {
            try
            {
                var cutoff = DateTime.UtcNow.AddDays(-1);
                foreach (var dir in Directory.GetDirectories(runtimeDir, ".build-*"))
                {
                    try
                    {
                        if (Directory.GetLastWriteTimeUtc(dir) < cutoff)
                        {
                            Directory.Delete(dir, true);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void CleanupBuild(string buildRoot)
        {
            try
            {
                if (Directory.Exists(buildRoot)) Directory.Delete(buildRoot, true);
            }
            catch (Exception ex)
            {
                Log.Warn("Could not remove temporary build folder " + buildRoot + ": " + ex.Message);
            }
        }
    }
}
