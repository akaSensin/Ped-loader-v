using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

namespace PedLoader.Installer
{
    internal sealed class Options
    {
        public string GamePath { get; set; }
        public string PedsPath { get; set; }
        public string Target { get; set; } = "auto";
        public string Profile { get; set; }
        public bool Yes { get; set; }
        public bool DryRun { get; set; }
        public bool NoRegister { get; set; }
        public bool BackupRpf { get; set; }
        public bool Verbose { get; set; }
        public bool Inspect { get; set; }
        public bool Status { get; set; }
        public string AddPath { get; set; }
        public string AddName { get; set; }
        public bool Help { get; set; }
    }

    internal static class Program
    {
        private static int Main(string[] args)
        {
            EmbeddedDeps.Register();
            return Run(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Run(string[] args)
        {
            try { Console.OutputEncoding = Encoding.UTF8; }
            catch { /* No console attached (for example when started from a shortcut). */ }

            Options options;
            try
            {
                options = ParseArgs(args);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ERROR: " + ex.Message);
                Console.Error.WriteLine("Run PedLoader.Install.exe --help for usage.");
                return BuildPipeline.ExitError;
            }

            if (options.Help)
            {
                PrintHelp();
                return BuildPipeline.ExitOk;
            }

            string gameDir;
            try
            {
                gameDir = GameLocator.Find(options.GamePath);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ERROR: " + ex.Message);
                return BuildPipeline.ExitError;
            }

            var runtimeDir = Path.Combine(gameDir, "PedLoader");
            var logPath = Path.Combine(runtimeDir, "PedLoader.install.log");
            Directory.CreateDirectory(runtimeDir);
            Log.Init(logPath, options.Verbose, false);

            Log.Info("PedLoader installer " + BuildPipeline.Version + " - GTA V folder: " + gameDir);
            Log.Info("Log file: " + logPath);

            if (options.Status)
            {
                return StatusReport.Run(gameDir, Console.WriteLine);
            }

            if (options.Inspect)
            {
                var inspectTarget = BuildPipeline.ResolveTarget(gameDir, options.Target);
                var inspectDlc = inspectTarget == "mods"
                    ? Path.Combine(gameDir, "mods", "update", "x64", "dlcpacks", PackBuilder.PackName, "dlc.rpf")
                    : Path.Combine(gameDir, "update", "x64", "dlcpacks", PackBuilder.PackName, "dlc.rpf");

                try
                {
                    PackInspector.Inspect(inspectDlc, Path.Combine(runtimeDir, "inspect"));
                    return BuildPipeline.ExitOk;
                }
                catch (Exception ex)
                {
                    Log.Error("Inspect failed: " + ex.Message);
                    return BuildPipeline.ExitError;
                }
            }

            if (BuildPipeline.IsGameRunning() && !options.NoRegister && !options.DryRun)
            {
                Log.Warn("GTA V appears to be running. Close the game before installing the pack.");
            }

            if (!string.IsNullOrWhiteSpace(options.AddPath))
            {
                return AddPed(options, gameDir);
            }

            var result = BuildPipeline.Run(new BuildRequest
            {
                GameDir = gameDir,
                PedsRoot = options.PedsPath,
                Target = options.Target,
                Profile = options.Profile,
                DryRun = options.DryRun,
                NoRegister = options.NoRegister,
                BackupRpf = options.BackupRpf,
                AllowBase = options.Yes
            });

            PrintSummary(result, logPath);
            return result.ExitCode;
        }

        private static int AddPed(Options options, string gameDir)
        {
            var pedsRoot = string.IsNullOrWhiteSpace(options.PedsPath)
                ? BuildPipeline.DefaultPedsRoot(gameDir)
                : GameLocator.Normalize(options.PedsPath);

            Log.Info("Ped source folder: " + pedsRoot);

            var result = PedAdder.Add(options.AddPath, pedsRoot, options.AddName);

            if (!result.Ok)
            {
                if (result.Candidates.Count > 1)
                {
                    Log.Error(result.Message);
                    Log.Info("Models found: " + string.Join(", ", result.Candidates));
                    Log.Info("Re-run with --add \"<path to the .yft>\" to pick one.");
                    return BuildPipeline.ExitError;
                }

                Log.Error(result.Message);
                return BuildPipeline.ExitError;
            }

            foreach (var warning in result.Warnings) Log.Warn(warning);

            Log.Info("Added " + result.Model + " (" + result.Copied + " files, " +
                     (result.Streamed ? "streamed" : "non-streamed") + ") to " + result.Destination);

            if (!options.NoRegister || options.DryRun)
            {
                Log.Info("Set the display name and gender in PedLoader\\peds\\" + result.Model + "\\ped.ini, " +
                         "then rebuild with PedLoader.Install.exe or the manager.");
            }

            return BuildPipeline.ExitOk;
        }

        private static void PrintSummary(BuildResult result, string logPath)
        {
            Console.WriteLine();
            Console.WriteLine("------------------------------------------------------------");
            Console.WriteLine("PedLoader install summary");

            if (result.Installed.Count > 0)
            {
                Console.WriteLine("  Peds installed : " + result.Installed.Count);
                foreach (var ped in result.Installed)
                {
                    Console.WriteLine("    - " + ped.Model + "  (" + ped.DisplayName + ", " + ped.DetectedKind + ")");
                }
            }

            if (result.Rejected.Count > 0)
            {
                Console.WriteLine("  Peds skipped   : " + result.Rejected.Count);
                foreach (var ped in result.Rejected)
                {
                    Console.WriteLine("    - " + ped.FolderName + ": " + ped.Error);
                }
            }

            if (!string.IsNullOrEmpty(result.Target)) Console.WriteLine("  Target         : " + result.Target);
            if (!string.IsNullOrEmpty(result.PackPath)) Console.WriteLine("  Pack           : " + result.PackPath);
            Console.WriteLine("  Registered     : " + (result.Registered ? "yes" : "no"));
            Console.WriteLine("  Log            : " + logPath);

            if (result.ExitCode == BuildPipeline.ExitOk)
            {
                Console.WriteLine();
                Console.WriteLine("Next steps:");
                Console.WriteLine("  1. Start GTA V (one restart is required after installing or removing peds).");
                Console.WriteLine("  2. In game, press the menu key (default L).");
                Console.WriteLine("  3. Select a ped with the arrow keys and press Enter to spawn it.");
            }

            Console.WriteLine("------------------------------------------------------------");
        }

        private static Options ParseArgs(string[] args)
        {
            var options = new Options();

            for (int i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                switch (arg.ToLowerInvariant())
                {
                    case "--game":
                        options.GamePath = Next(args, ref i, arg);
                        break;
                    case "--peds":
                        options.PedsPath = Next(args, ref i, arg);
                        break;
                    case "--target":
                        options.Target = Next(args, ref i, arg).ToLowerInvariant();
                        if (options.Target != "auto" && options.Target != "mods" && options.Target != "base")
                            throw new ArgumentException("--target must be auto, mods or base.");
                        break;
                    case "--profile":
                        var profile = Next(args, ref i, arg).ToLowerInvariant();
                        if (profile != "male" && profile != "female")
                            throw new ArgumentException("--profile must be male or female.");
                        options.Profile = profile;
                        break;
                    case "--yes":
                    case "-y":
                        options.Yes = true;
                        break;
                    case "--dry-run":
                        options.DryRun = true;
                        break;
                    case "--no-register":
                        options.NoRegister = true;
                        break;
                    case "--backup-rpf":
                        options.BackupRpf = true;
                        break;
                    case "--inspect":
                        options.Inspect = true;
                        break;
                    case "--status":
                        options.Status = true;
                        break;
                    case "--add":
                        options.AddPath = Next(args, ref i, arg);
                        break;
                    case "--name":
                        options.AddName = Next(args, ref i, arg);
                        break;
                    case "--verbose":
                    case "-v":
                        options.Verbose = true;
                        break;
                    case "--help":
                    case "-h":
                    case "/?":
                        options.Help = true;
                        break;
                    default:
                        throw new ArgumentException("Unknown argument: " + arg);
                }
            }

            return options;
        }

        private static string Next(string[] args, ref int index, string name)
        {
            if (index + 1 >= args.Length) throw new ArgumentException("Missing value for " + name);
            return args[++index];
        }

        private static void PrintHelp()
        {
            Console.WriteLine(
                "PedLoader.Install.exe - build and register the PedLoader DLC pack\r\n\r\n" +
                "Usage:\r\n" +
                "  PedLoader.Install.exe [options]\r\n\r\n" +
                "Options:\r\n" +
                "  --game <path>      GTA V folder (auto-detected from the registry/Steam/Epic if omitted)\r\n" +
                "  --peds <path>      Ped folder (default: <game>\\PedLoader\\peds)\r\n" +
                "  --target <mode>    auto | mods | base (default: auto; prefers the mods folder)\r\n" +
                "  --profile <sex>    Force male or female defaults for peds without metadata\r\n" +
                "  --no-register      Build and copy the pack, but do not edit dlclist.xml\r\n" +
                "  --backup-rpf       Copy update.rpf before editing it (needs ~2 GB free)\r\n" +
                "  --dry-run          Validate and build everything, do not write the pack or dlclist\r\n" +
                "  --inspect          Dump the installed pack (entries + XML) to PedLoader\\inspect\r\n" +
                "  --status           Check the install and list what is missing (changes nothing)\r\n" +
                "  --add <path>       Add a ped from a folder or .yft, then stop (no build)\r\n" +
                "  --name <text>      Display name to use with --add\r\n" +
                "  --yes, -y          Required when the base game update.rpf would be patched\r\n" +
                "  --verbose, -v      Verbose log output\r\n" +
                "  --help, -h         Show this help\r\n\r\n" +
                "Prefer the graphical tool: PedLoader.Manager.exe\r\n" +
                "The installer writes PedLoader.install.log next to the ped folders.\r\n");
        }
    }
}
