using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

partial class Island
{
    // The portable executable carries the same signed SDK as the MSI.
    // Load only the two managed WebView2 assemblies, and only when a calculator site opens.
    static class CalculatorRuntime
    {
        static bool registered,
            prepared;
        static readonly Dictionary<string, Assembly> modules = new Dictionary<string, Assembly>();
        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            NameApp,
#if WINTOOL_TEST
            "MapTests"
#else
            "MapBrowser"
#endif
        );

        static byte[] Embedded(string name)
        {
            using (var stream = typeof(Island).Assembly.GetManifestResourceStream("AIW.Web." + name))
            using (var output = new MemoryStream())
            {
                if (stream == null)
                    throw new FileNotFoundException(name);
                stream.CopyTo(output);
                return output.ToArray();
            }
        }

        public static void Register()
        {
            if (registered)
                return;
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            registered = true;
        }

        static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            var name = new AssemblyName(args.Name).Name;
            if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms")
                return null;
            lock (modules)
            {
                Assembly module;
                if (!modules.TryGetValue(name, out module))
                    modules[name] = module = Assembly.Load(Embedded(name + ".dll"));
                return module;
            }
        }

        static bool loaderReady;

        public static void EnsureLoader()
        {
            if (loaderReady)
                return;
            CoreWebView2Environment.SetLoaderDllFolderPath(Loader());
            loaderReady = true;
        }

        static string Loader()
        {
            var arch =
                IntPtr.Size == 4 ? "x86"
                : string.Equals(
                    Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"),
                    "ARM64",
                    StringComparison.OrdinalIgnoreCase
                )
                    ? "arm64"
                : "x64";
            var dir = Path.Combine(Folder, "1.0.3537.50", arch);
            if (!prepared)
            {
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "WebView2Loader.dll");
                var bytes = Embedded("win-" + arch + "-WebView2Loader.dll");
                if (!File.Exists(path))
                {
                    var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllBytes(temp, bytes);
                        File.Move(temp, path);
                    }
                    finally
                    {
                        if (File.Exists(temp))
                            File.Delete(temp);
                    }
                }
                if (!File.ReadAllBytes(path).SequenceEqual(bytes))
                    throw new InvalidDataException("WebView2Loader");
                prepared = true;
            }
            return dir;
        }
    }
}
