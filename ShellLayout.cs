using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

partial class Island
{
    [StructLayout(LayoutKind.Sequential)]
    struct AppBarData
    {
        public uint size;
        public IntPtr hwnd;
        public uint message,
            edge;
        public RECT area;
        public IntPtr state;
    }

    [DllImport("shell32.dll")]
    static extern UIntPtr SHAppBarMessage(uint command, ref AppBarData data);

    bool autoHideBar;

    static void AutoHideState(bool enable)
    {
#if !WINTOOL_TEST
        using (var key = Registry.CurrentUser.CreateSubKey(prefs))
        {
            var data = new AppBarData
            {
                size = (uint)Marshal.SizeOf(typeof(AppBarData)),
                hwnd = Child(zero, "Shell_TrayWnd"),
            };
            if (data.hwnd == zero)
                return;
            int state = (int)SHAppBarMessage(4, ref data).ToUInt64();
            object saved = key.GetValue("OriginalAutoHide");
            if (!enable && !(saved is int))
                return;
            if (enable && saved == null)
                key.SetValue("OriginalAutoHide", state & 1);
            int next = enable ? state | 1 : (state & ~1) | (int)saved;
            if (next != state)
            {
                data.state = new IntPtr(next);
                SHAppBarMessage(10, ref data);
            }
            if (!enable && ((int)SHAppBarMessage(4, ref data).ToUInt64() & 1) == (next & 1))
                key.DeleteValue("OriginalAutoHide", false);
        }
#endif
    }

    void ChangeAutoHide()
    {
        slide = null;
        lastBarY = int.MinValue;
        autoHideBar = !autoHideBar;
        StoreTool("HideTaskbar", autoHideBar ? 1 : 0);
        if (!paused)
            AutoHideState(autoHideBar);
        if (panel != null && !panel.IsDisposed)
            panel.Invalidate();
        cycle = 8;
    }

    // Follow Explorer's native slide, including partial frames on the way back.
    int lastBarY = int.MinValue;
    Dictionary<Form, int> slide;

    [DllImport("user32.dll")]
    static extern IntPtr BeginDeferWindowPos(int count);

    [DllImport("user32.dll")]
    static extern IntPtr DeferWindowPos(
        IntPtr batch,
        IntPtr h,
        IntPtr after,
        int x,
        int y,
        int w,
        int height,
        uint flags
    );

    [DllImport("user32.dll")]
    static extern bool EndDeferWindowPos(IntPtr batch);

    bool FollowBar()
    {
        if (!autoHideBar || current == zero || !IsWindow(current))
        {
            slide = null;
            return false;
        }
        var r = Rect(current);
        var desktop = Screen.FromHandle(current).Bounds;
        if (r.Width <= r.Height)
            return false;
        int home = desktop.Bottom - r.Height;
        if (r.Top <= home && slide == null)
        {
            lastBarY = r.Top;
            return false;
        }
        if (slide == null)
        {
            slide = new Dictionary<Form, int>();
            foreach (Form w in new Form[] { this, quick, chip, trayPlate, magnifier, tileMask })
                if (w != null && w.Visible)
                    slide[w] = w.Top - home;
        }
        // Explorer resets its child positions before the first visible frame.
        // Re-anchor even on child events with no change in bar height.
        if (r.Top < desktop.Bottom - 3 || lastBarY != r.Top)
            foreach (var pair in pinnedPrefix)
                AlignOne(pair.Key, current, r.Left + pair.Value);
        if (r.Top == lastBarY && r.Top > home)
            return true;
        lastBarY = r.Top;
        cycle = 8;
        if (r.Top >= desktop.Bottom - 3)
        {
            foreach (var w in slide.Keys)
                if (w.Visible)
                    w.Hide();
            return true;
        }
        // Keep the frame relative to Explorer even if location events were skipped.
        bool reveal = false;
        IntPtr batch = slide.Count == 0 ? zero : BeginDeferWindowPos(slide.Count);
        foreach (var item in slide)
        {
            var w = item.Key;
            if (!w.Visible)
            {
                w.Top = r.Top + item.Value;
                w.Show();
                reveal = true;
            }
            if (batch != zero)
                batch = DeferWindowPos(batch, w.Handle, zero, w.Left, r.Top + item.Value, 0, 0, 0x15);
        }
        if (batch == zero || !EndDeferWindowPos(batch))
            foreach (var item in slide)
                item.Key.Top = r.Top + item.Value;
        if (reveal)
            Stack();
        if (r.Top > home)
            return true;
        slide = null;
        return false;
    }

    static object LinkCall(object o, string member, System.Reflection.BindingFlags op, params object[] args)
    {
        return o.GetType().InvokeMember(member, op, null, o, args);
    }

    static string ReadLink(object link, string prop)
    {
        return (string)LinkCall(link, prop, System.Reflection.BindingFlags.GetProperty) ?? "";
    }

    static void StyleLinks(bool restore, int color, int scale, Dictionary<string, string> paths)
    {
        object shell = null;
        try
        {
            var files = new List<string>(DesktopEntries(true)).ToArray();
            if (files.Length == 0)
                return;
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            using (var saved = Registry.CurrentUser.CreateSubKey(prefs + @"\FolderLinks"))
            {
                foreach (string file in files)
                {
                    object link = null;
                    try
                    {
                        if (
                            (
                                File.GetAttributes(file)
                                & (
                                    FileAttributes.ReparsePoint
                                    | FileAttributes.Hidden
                                    | FileAttributes.ReadOnly
                                )
                            ) != 0
                        )
                            continue;
                        string label = Path.GetFileName(file);
                        string id = String.Equals(
                            Path.GetDirectoryName(file),
                            UserDesktop,
                            StringComparison.OrdinalIgnoreCase
                        )
                            ? label
                            : @"Public:" + label;
                        string old = saved.GetValue(id) as string;
                        if (restore && old == null)
                            continue;
                        link = LinkCall(
                            shell,
                            "CreateShortcut",
                            System.Reflection.BindingFlags.InvokeMethod,
                            file
                        );
                        string icon = ReadLink(link, "IconLocation");
                        bool ours = icon.StartsWith(
                            IconRoot + @"\folder-",
                            StringComparison.OrdinalIgnoreCase
                        );
                        if (restore)
                        {
                            if (!ours)
                            {
                                saved.DeleteValue(id, false);
                                continue;
                            }
                        }
                        else
                        {
                            string path = Environment.ExpandEnvironmentVariables(
                                ReadLink(link, "TargetPath")
                            );
                            if (
                                String.Equals(
                                    Path.GetFileName(path),
                                    "explorer.exe",
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                            {
                                string args = ReadLink(link, "Arguments").Trim();
                                if (args.StartsWith("/e,", StringComparison.OrdinalIgnoreCase))
                                    args = args.Substring(3).Trim();
                                path = Environment.ExpandEnvironmentVariables(args.Trim('"'));
                            }
                            if (path.Length < 3 || path[1] != ':' || !Directory.Exists(path))
                                continue;
                            if (paths != null)
                            {
                                paths[label] = path;
                                paths[Path.GetFileNameWithoutExtension(label)] = path;
                                continue;
                            }
                            if (!ours)
                                saved.SetValue(id, icon);
                            int kind = MediaKind(Path.GetFileNameWithoutExtension(label));
                            old = FolderIcon(color, scale, kind == 0 ? MediaKind(path) : kind) + ",0";
                            if (icon.Replace(", ", ",") == old)
                                continue;
                        }
                        LinkCall(link, "IconLocation", System.Reflection.BindingFlags.SetProperty, old);
                        LinkCall(link, "Save", System.Reflection.BindingFlags.InvokeMethod);
                        if (restore)
                            saved.DeleteValue(id, false);
                        SHChangeNotify(0x2000, 5, file, IntPtr.Zero);
                    }
                    catch (Exception) { }
                    finally
                    {
                        if (link != null)
                            Marshal.ReleaseComObject(link);
                    }
                }
            }
        }
        catch (Exception) { }
        finally
        {
            if (shell != null)
                Marshal.ReleaseComObject(shell);
        }
    }
}
