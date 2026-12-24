using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace PedLoader.Installer
{
    /// <summary>
    /// Resolves managed dependency DLLs (CodeWalker.Core, SharpDX) directly from
    /// manifest resources embedded inside the executable so the EXE runs standalone
    /// from any folder without side-by-side DLL files.
    /// </summary>
    internal static class EmbeddedDeps
    {
        private const string Prefix = "PedLoader.Deps.";
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Assembly> Cache =
            new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        private static bool _registered;

        public static void Register()
        {
            lock (Gate)
            {
                if (_registered) return;
                _registered = true;
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            }
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            if (string.IsNullOrEmpty(args.Name)) return null;

            string simpleName;
            try
            {
                simpleName = new AssemblyName(args.Name).Name;
            }
            catch
            {
                return null;
            }

            if (string.IsNullOrEmpty(simpleName) ||
                simpleName.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            lock (Gate)
            {
                if (Cache.TryGetValue(simpleName, out var cached)) return cached;

                var resourceName = Prefix + simpleName + ".dll";
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return null;

                    var buffer = new byte[stream.Length];
                    int offset = 0;
                    while (offset < buffer.Length)
                    {
                        int read = stream.Read(buffer, offset, buffer.Length - offset);
                        if (read <= 0) break;
                        offset += read;
                    }

                    var loaded = Assembly.Load(buffer);
                    Cache[simpleName] = loaded;
                    return loaded;
                }
            }
        }
    }
}
