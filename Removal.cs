using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

partial class Island
{
    const string stopName = @"Local\WinTool.Session.Stop";
    const string component = "{42A994FA-FBB8-4D30-B34B-DB85283C901A}";

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern int MsiGetComponentPath(string product, string id, StringBuilder path, ref int size);

    static string InstalledProduct()
    {
        foreach (
            string code in new[]
            {
                "{A9206909-DFBA-45CD-B5EC-B2D835A634D2}",
                "{584CBC04-5595-4532-9E2E-46EA42B7FF6D}",
            }
        )
        {
            int size = 1024;
            var path = new StringBuilder(size);
            if (
                MsiGetComponentPath(code, component, path, ref size) == 3
                && String.Equals(
                    path.ToString(),
                    Application.ExecutablePath,
                    StringComparison.OrdinalIgnoreCase
                )
            )
                return code;
        }
        return null;
    }

    bool resetOnExit;

    void Uninstall()
    {
        string code = InstalledProduct();
        if (code != null)
        {
            try
            {
                // Windows Installer asks for confirmation before signalling the running instance.
                Process
                    .Start(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), "/x " + code)
                    .Dispose();
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, NameApp);
            }
            return;
        }
        if (
            MessageBox.Show(
                "Вернуть панель Windows, убрать автозапуск и удалить настройки All in Windows? После выхода удалите переносной EXE вручную.",
                NameApp,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2
            ) != DialogResult.Yes
        )
            return;
        resetOnExit = true;
        Quit();
    }

    static bool StopAndWait(string name, int timeout)
    {
        EventWaitHandle running;
        if (!EventWaitHandle.TryOpenExisting(name, out running))
            return true;
        using (running)
            running.Set();
        // The last handle is closed after Finish(), including Explorer and monitor cleanup.
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < timeout)
        {
            Thread.Sleep(50);
            if (!EventWaitHandle.TryOpenExisting(name, out running))
                return true;
            running.Dispose();
        }
        return false;
    }

    static bool IsOwnStartup(string value, string exe)
    {
        if (String.IsNullOrEmpty(value))
            return false;
        string command = value.Trim();
        foreach (string path in new[] { exe, "\"" + exe + "\"" })
            if (
                command.Equals(path, StringComparison.OrdinalIgnoreCase)
                || command.StartsWith(path + " ", StringComparison.OrdinalIgnoreCase)
            )
                return true;
        return false;
    }

    static void ClearOptions(string exe)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(runKey, true))
        {
            if (key != null && IsOwnStartup(key.GetValue(NameApp) as string, exe))
                key.DeleteValue(NameApp, false);
        }
        Registry.CurrentUser.DeleteSubKeyTree(prefs, false);
    }

    static bool PlainDirectory(string dir)
    {
        return Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0;
    }

    static void RemoveCounterFile(string dir)
    {
        string file = Path.Combine(dir, "PresentMon-2.6.1-x64.exe");
        if (!ValidCounter(file))
            return;
        for (int i = 0; ; i++)
        {
            try
            {
                File.Delete(file);
                return;
            }
            catch (IOException)
            {
                if (i >= 50)
                    throw;
            }
            catch (UnauthorizedAccessException)
            {
                if (i >= 50)
                    throw;
            }
            Thread.Sleep(100);
        }
    }

    static void RemoveEmpty(string dir)
    {
        if (Directory.GetFileSystemEntries(dir).Length == 0)
            Directory.Delete(dir, false);
    }

    static void ClearCache(string root)
    {
        string counters = Path.Combine(root, "PresentMon");
        string dir = Path.Combine(counters, "2.6.1");
        if (!PlainDirectory(root) || !PlainDirectory(counters) || !PlainDirectory(dir))
            return;
        RemoveCounterFile(dir);
        foreach (string resource in new[] { "License", "Notices" })
        {
            string file = Path.Combine(dir, resource == "License" ? "LICENSE.txt" : "THIRD_PARTY.txt");
            if (!File.Exists(file))
                continue;
            using (var src = typeof(Island).Assembly.GetManifestResourceStream("WinTool." + resource))
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                if (
                    src == null
                    || src.Length != new FileInfo(file).Length
                    || BitConverter.ToString(sha.ComputeHash(src))
                        != BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file)))
                )
                    continue;
            }
            File.Delete(file);
        }
        RemoveEmpty(dir);
        RemoveEmpty(counters);
        RemoveEmpty(root);
    }

    static void ClearUpdates(string exe)
    {
        string dir = Path.GetDirectoryName(exe);
        if (!PlainDirectory(dir))
            return;
        string previous = exe + ".previous";
        if (
            File.Exists(previous)
            && Array.IndexOf(
                new[] { "All in Windows", NameApp },
                FileVersionInfo.GetVersionInfo(previous).ProductName
            ) >= 0
        )
            File.Delete(previous);
        foreach (string item in Directory.GetFiles(dir, Path.GetFileName(exe) + ".*.download"))
        {
            Guid id;
            if (
                item.StartsWith(exe + ".", StringComparison.OrdinalIgnoreCase)
                && item.Length == exe.Length + 42
                && Guid.TryParseExact(item.Substring(exe.Length + 1, 32), "N", out id)
            )
                File.Delete(item);
        }
    }

    static void CleanRemoval()
    {
        string exe = Application.ExecutablePath;
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        bool failed = false;
        foreach (
            Action action in new Action[]
            {
                delegate
                {
                    ClearBadges();
                    AutoHideState(false);
                    SetSearchIcon(false);
                    ClearOptions(exe);
                },
                delegate
                {
                    ClearCache(Path.Combine(local, NameApp));
                },
                delegate
                {
                    ClearUpdates(exe);
                },
                delegate
                {
                    string installed = Path.Combine(local, @"Programs\WinTool");
                    if (
                        PlainDirectory(installed)
                        && String.Equals(
                            Path.GetDirectoryName(exe),
                            installed,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                        RemoveCounterFile(installed);
                },
            }
        )
        {
            try
            {
                action();
            }
            catch (Exception)
            {
                failed = true;
            }
        }
        if (failed)
            Environment.ExitCode = 1;
    }
}
