using System;
using System.IO;
using System.Text;

namespace PedLoader.Installer
{
    internal static class Log
    {
        private static readonly object Sync = new object();
        private static string _path;
        private static bool _verbose;

        /// <summary>Raised for every log line, already formatted. Used by the GUI.</summary>
        public static event Action<string> LineWritten;

        public static void Init(string path, bool verbose, bool append = false)
        {
            lock (Sync)
            {
                _path = path;
                _verbose = verbose;

                if (string.IsNullOrEmpty(path)) return;

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (var sw = new StreamWriter(path, append, new UTF8Encoding(false)))
                    {
                        if (!append)
                        {
                            sw.WriteLine("PedLoader installer log");
                            sw.WriteLine("Started: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                            sw.WriteLine("============================================================");
                        }
                        else
                        {
                            sw.WriteLine();
                            sw.WriteLine("============================================================");
                            sw.WriteLine("Session started: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                            sw.WriteLine("============================================================");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("WARNING: could not create log file: " + ex.Message);
                    _path = null;
                }
            }
        }

        public static void Debug(string message)
        {
            if (_verbose) Write("DEBUG", message);
        }

        public static void Info(string message) { Write("INFO", message); }
        public static void Warn(string message) { Write("WARN", message); }

        public static void Error(string message) { Write("ERROR", message); }

        private static void Write(string level, string message)
        {
            var line = DateTime.Now.ToString("HH:mm:ss") + " [" + level + "] " + message;

            lock (Sync)
            {
                if (level == "ERROR")
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine(line);
                    Console.ResetColor();
                }
                else if (level == "WARN")
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine(line);
                    Console.ResetColor();
                }
                else
                {
                    Console.WriteLine(line);
                }

                if (string.IsNullOrEmpty(_path)) return;

                try
                {
                    File.AppendAllText(_path, line + Environment.NewLine, new UTF8Encoding(false));
                }
                catch
                {
                    // Logging must never take the installer down.
                }
            }

            try
            {
                LineWritten?.Invoke(line);
            }
            catch
            {
                // A failing log viewer must not affect the build.
            }
        }
    }
}
