using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

partial class Island
{
    sealed class Provider
    {
        public HappRow heading;
        public List<HappRow> locations = new List<HappRow>();
    }

    sealed class HappRow
    {
        public int y,
            hash,
            latency = -1;
        public bool fastest;
        public byte[] pingLabel;
        public bool header,
            selected;
        public double scroll;
        public Bitmap label;
    }

    sealed class Catalog : IDisposable
    {
        public readonly List<Provider> groups = new List<Provider>();
        public int activeGroup,
            activeServer;
        public int Total
        {
            get
            {
                int n = 0;
                foreach (var g in groups)
                    n += g.locations.Count;
                return n;
            }
        }

        public void Dispose()
        {
            foreach (var group in groups)
            {
                if (group.heading != null)
                    group.heading.label.Dispose();
                foreach (var row in group.locations)
                    row.label.Dispose();
            }
            groups.Clear();
        }
    }

    int tunnel;
    bool vpnBusy;
    static int happAction;

    // Hide only the selected client's window, without exiting its tunnel or tray process.
    static bool HideHappWindow(string file, int request)
    {
        foreach (var p in Process.GetProcessesByName("Happ"))
            using (p)
                try
                {
                    var window = p.MainWindowHandle;
                    if (
                        window != zero
                        && String.Equals(p.MainModule.FileName, file, StringComparison.OrdinalIgnoreCase)
                        && request == Volatile.Read(ref happAction)
                    )
                        return ShowWindowAsync(window, 0);
                }
                catch (Exception) { }
        return false;
    }

    static void HappCommand(string file, string uri)
    {
        int request = Interlocked.Increment(ref happAction);
        Launch(file, uri, false);
        if (uri == "happ://open")
            return;
        bool connect = uri == "happ://connect";
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                string core = Path.Combine(Path.GetDirectoryName(file), @"core\xray.exe");
                for (int i = 0; i < 32; i++)
                {
                    Thread.Sleep(200);
                    if (request != Volatile.Read(ref happAction))
                        return;
                    if (i < 2 || (i < 30 && Running("xray", core) != connect))
                        continue;
                    if (HideHappWindow(file, request))
                        return;
                }
            }
        );
    }

    void QuickVpn()
    {
        if (vpnBusy)
            return;
        if (vpnMode == 1 && vpnRunning)
        {
            HappCommand(happ, "happ://disconnect");
            return;
        }
        if (vpnRunning || tunnel == 0)
        {
            HappCommand(happ, "happ://connect");
            return;
        }
        string file = happ;
        int mode = tunnel;
        vpnBusy = true;
        Interlocked.Increment(ref happAction);
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                string message = null;
                try
                {
                    using (var h = new HappView(file))
                        h.SetMode(mode);
                }
                catch (Exception e)
                {
                    message = ClientMessage(e.Message);
                }
                try
                {
                    quick.BeginInvoke(
                        new Action(
                            delegate
                            {
                                vpnBusy = false;
                                if (message == null)
                                    HappCommand(file, "happ://connect");
                                else
                                    MessageBox.Show(message, NameApp);
                            }
                        )
                    );
                }
                catch (Exception) { }
            }
        );
    }

    static bool Sponsored(Catalog current)
    {
        // Exact raster fingerprint of the 'VPN' title as rendered by Happ 4.8.3 on this desktop.
        return current != null
            && current.groups.Exists(
                delegate(Provider p)
                {
                    return p.heading != null && p.heading.hash == 1497374564;
                }
            );
    }

    static void SaveCache(Catalog c, string file)
    {
        try
        {
            using (var data = new MemoryStream())
            using (var w = new BinaryWriter(data))
            {
                w.Write(file);
                w.Write(DateTime.UtcNow.Ticks);
                w.Write(c.activeGroup);
                w.Write(c.activeServer);
                w.Write(c.groups.Count);
                foreach (var group in c.groups)
                {
                    w.Write(group.locations.Count);
                    var rows = new List<HappRow>(group.locations);
                    rows.Insert(0, group.heading);
                    foreach (var row in rows)
                    {
                        w.Write(row != null);
                        if (row == null)
                            continue;
                        w.Write(row.hash);
                        w.Write(row.y);
                        w.Write(row.scroll);
                        using (var image = new MemoryStream())
                        {
                            row.label.Save(image, ImageFormat.Png);
                            w.Write((int)image.Length);
                            w.Write(image.ToArray());
                        }
                    }
                }
                // Append optional ping values without invalidating older cached catalogs.
                w.Write(0x50494e47);
                foreach (var group in c.groups)
                foreach (var row in group.locations)
                    w.Write(row.latency);
                w.Flush();
                using (var k = Registry.CurrentUser.CreateSubKey(prefs))
                    k.SetValue(
                        "HappLabels",
                        ProtectedData.Protect(data.ToArray(), null, DataProtectionScope.CurrentUser),
                        RegistryValueKind.Binary
                    );
            }
        }
        catch (Exception) { }
    }

    static Catalog LoadCache(string file)
    {
        Catalog c = new Catalog();
        try
        {
            var b = Registry.GetValue(@"HKEY_CURRENT_USER\" + prefs, "HappLabels", null) as byte[];
            if (
                b == null
                || b.Length > 12000000
                || !File.Exists(file)
                || !File.Exists(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        @"Happ\subs.db"
                    )
                )
            )
                return null;
            using (
                var r = new BinaryReader(
                    new MemoryStream(ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser))
                )
            )
            {
                if (
                    r.ReadString() != file
                    || DateTime.UtcNow.Ticks - r.ReadInt64() > TimeSpan.FromDays(7).Ticks
                )
                    return null;
                c.activeGroup = r.ReadInt32();
                c.activeServer = r.ReadInt32();
                int groups = r.ReadInt32();
                for (int i = 0; i < groups; i++)
                {
                    var group = new Provider();
                    c.groups.Add(group);
                    int n = r.ReadInt32();
                    for (int j = 0; j <= n; j++)
                    {
                        if (!r.ReadBoolean())
                            continue;
                        var row = new HappRow
                        {
                            header = j == 0,
                            hash = r.ReadInt32(),
                            y = r.ReadInt32(),
                            scroll = r.ReadDouble(),
                        };
                        using (var stream = new MemoryStream(r.ReadBytes(r.ReadInt32())))
                        using (var img = Image.FromStream(stream))
                            row.label = new Bitmap(img);
                        if (j == 0)
                            group.heading = row;
                        else
                            group.locations.Add(row);
                    }
                }
                if (
                    r.BaseStream.Length - r.BaseStream.Position == 4L * (1 + c.Total)
                    && r.ReadInt32() == 0x50494e47
                )
                    foreach (var group in c.groups)
                    foreach (var row in group.locations)
                        row.latency = Math.Max(-1, r.ReadInt32());
                if (
                    c.activeGroup < 0
                    || c.activeGroup >= c.groups.Count
                    || c.activeServer < 0
                    || c.activeServer >= Math.Max(1, c.groups[c.activeGroup].locations.Count)
                )
                    throw new IOException();
                return c;
            }
        }
        catch
        {
            c.Dispose();
            return null;
        }
    }

    // Only read latency exposed by Happ's UI, never the subscription URLs or
    // credentials. A missing or ambiguous measurement stays unknown.
    static int ReadPingText(string text, bool allowBare)
    {
        if (String.IsNullOrWhiteSpace(text))
            return -1;
        string value = text.Trim();
        if (
            allowBare
            && (value == "<1" || Regex.IsMatch(value, @"^<\s*1\s*(?:ms|мс)$", RegexOptions.IgnoreCase))
        )
            return 0;
        var match = Regex.Match(
            value,
            @"(?:^|\s|[:=])(?<ms>[0-9]{1,6})\s*(?:ms|мс)\s*$",
            RegexOptions.IgnoreCase
        );
        if (!match.Success && allowBare)
            match = Regex.Match(value, @"^\s*(?<ms>[0-9]{1,6})\s*$");
        if (!match.Success)
            match = Regex.Match(
                value,
                @"(?:^|\s)(?:ping|пинг|latency|задержка)\s*[:=]?\s*(?<ms>[0-9]{1,6})\s*$",
                RegexOptions.IgnoreCase
            );
        int result;
        return match.Success && Int32.TryParse(match.Groups["ms"].Value, out result) ? result : -1;
    }

    sealed class HappView : IDisposable
    {
        [DllImport("user32.dll")]
        static extern bool PrintWindow(IntPtr h, IntPtr dc, int flags);

        [DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr h, out RECT r);

        [DllImport("user32.dll")]
        static extern bool ClientToScreen(IntPtr h, ref Point point);

        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr h, int message, IntPtr w, IntPtr l);

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr h);

        [DllImport("user32.dll")]
        static extern bool IsHungAppWindow(IntPtr h);

        IntPtr h;
        bool minimized;
        uint pid;
        double scale,
            original;
        int w,
            height,
            start,
            x,
            right,
            bottom;
        RangeValuePattern range;
        AutomationElement root;

        static Exception Fail()
        {
            return new IOException("Откройте в VPN-клиенте список серверов и нажмите «Обновить».");
        }

        public static bool Available()
        {
            bool shown = false;
            foreach (var p in Process.GetProcessesByName("Happ"))
                using (p)
                    try
                    {
                        if (p.MainWindowHandle != zero && !IsIconic(p.MainWindowHandle))
                            shown = true;
                    }
                    catch (Exception) { }
            return shown;
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        static extern int ChangeStyle(IntPtr h, int index, int value);

        int hiddenStyle;
        bool concealed;
        bool measure;
        AutomationElement gauge;

        bool FindTrayWindow(string file)
        {
            foreach (var p in Process.GetProcessesByName("Happ"))
                using (p)
                {
                    try
                    {
                        if (!String.Equals(p.MainModule.FileName, file, StringComparison.OrdinalIgnoreCase))
                            continue;
                        uint target = (uint)p.Id;
                        EnumWindows(
                            delegate(IntPtr window, IntPtr ignored)
                            {
                                uint owner;
                                RECT rc;
                                GetWindowThreadProcessId(window, out owner);
                                if (
                                    owner != target
                                    || IsWindowVisible(window)
                                    || !GetClientRect(window, out rc)
                                    || rc.r < 650
                                    || rc.b < 330
                                )
                                    return true;
                                var el = AutomationElement.FromHandle(window);
                                foreach (
                                    AutomationElement c in el.FindAll(
                                        TreeScope.Descendants,
                                        Condition.TrueCondition
                                    )
                                )
                                {
                                    if (!c.Current.ClassName.StartsWith("TextField_"))
                                        continue;
                                    h = window;
                                    pid = owner;
                                    return false;
                                }
                                return true;
                            },
                            zero
                        );
                        if (h != zero)
                            return true;
                    }
                    catch (Exception) { }
                }
            return false;
        }

        public HappView(string file, bool passive = false, bool ping = false)
        {
            measure = ping;
            if (ping && !Available())
            {
                foreach (var process in Process.GetProcessesByName("Happ"))
                    using (process)
                    {
                        if (
                            process.MainWindowHandle != zero
                            && IsIconic(process.MainWindowHandle)
                            && String.Equals(
                                process.MainModule.FileName,
                                file,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            h = process.MainWindowHandle;
                            pid = (uint)process.Id;
                            minimized = true;
                            break;
                        }
                    }
                if (h == zero && !FindTrayWindow(file))
                    throw new IOException("Запустите Happ и сверните его в трей.");
                hiddenStyle = GetWindowLong(h, -20);
                if ((hiddenStyle & 0x80000) != 0 || (!minimized && IsWindowVisible(h)))
                    throw Fail();
                ChangeStyle(h, -20, hiddenStyle | 0x800a0);
                if (!SetLayeredWindowAttributes(h, 0, 0, 2))
                {
                    ChangeStyle(h, -20, hiddenStyle);
                    throw Fail();
                }
                concealed = true;
                ShowWindowAsync(h, 4);
                Thread.Sleep(700);
            }
            for (int n = 0; n < 20 && h == zero; n++)
            {
                foreach (var p in Process.GetProcessesByName("Happ"))
                    using (p)
                    {
                        try
                        {
                            if (
                                p.MainWindowHandle == zero
                                || !String.Equals(
                                    p.MainModule.FileName,
                                    file,
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                                continue;
                            h = p.MainWindowHandle;
                            pid = (uint)p.Id;
                            break;
                        }
                        catch (Exception) { }
                    }
                if (h == zero)
                {
                    if (passive || ping)
                        throw Fail();
                    if (n == 0)
                        Launch(file, "happ://open", false);
                    Thread.Sleep(210);
                }
            }
            if (h == zero)
                throw Fail();
            try
            {
                if (IsIconic(h))
                {
                    if (passive)
                        throw Fail();
                    minimized = true;
                    ShowWindowAsync(h, 4);
                    Thread.Sleep(480);
                }
                RECT rect;
                if (
                    !GetClientRect(h, out rect)
                    || rect.r < 650
                    || rect.b < 330
                    || rect.r > 7680
                    || rect.b > 4320
                )
                    throw Fail();
                w = rect.r;
                height = rect.b;
                scale = Math.Max(1, GetDpiForWindow(h) / 96.0);
                root = AutomationElement.FromHandle(h);
                Point origin = new Point();
                ClientToScreen(h, ref origin);
                foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    var cls = e.Current.ClassName;
                    var r = e.Current.BoundingRectangle;
                    if (
                        cls.StartsWith("TextField_")
                        && r.X - origin.X < w / 3
                        && r.Y - origin.Y < 180 * scale
                    )
                    {
                        x = (int)r.X - origin.X;
                        start = (int)r.Bottom - origin.Y + P(8);
                        object val;
                        if (
                            e.TryGetCurrentPattern(ValuePattern.Pattern, out val)
                            && !String.IsNullOrEmpty(((ValuePattern)val).Current.Value)
                        )
                            throw new IOException("Очистите поиск в VPN-клиенте, чтобы увидеть все серверы.");
                    }
                    if (cls.StartsWith("ScrollBar_") && r.X - origin.X < w * .72 && r.Height > 100 * scale)
                    {
                        object pat;
                        if (e.TryGetCurrentPattern(RangeValuePattern.Pattern, out pat))
                        {
                            range = (RangeValuePattern)pat;
                            original = range.Current.Value;
                            right = (int)r.X - origin.X;
                            bottom = Math.Min(height, (int)r.Bottom - origin.Y);
                        }
                    }
                }
                if (x < 1 || start < 1)
                    throw Fail();
                if (ping)
                {
                    foreach (
                        AutomationElement c in root.FindAll(TreeScope.Descendants, Condition.TrueCondition)
                    )
                    {
                        var b = c.Current.BoundingRectangle;
                        if (
                            c.Current.ClassName.StartsWith("ImageButton_")
                            && Math.Abs(b.Y - origin.Y + P(38) - start) <= P(4)
                            && Math.Abs(b.X - origin.X + P(60) - right) <= P(8)
                            && Math.Abs(b.Width - P(20)) <= P(3)
                        )
                        {
                            gauge = c;
                            break;
                        }
                    }
                }
                if (right == 0)
                {
                    right = (w + P(68)) / 2 - P(18);
                    bottom = height;
                }
                if (right - x < P(210) || bottom - start < P(140))
                    throw Fail();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        int P(double n)
        {
            return (int)Math.Round(n * scale);
        }

        bool Same()
        {
            uint id;
            RECT rect;
            return h != zero
                && GetWindowThreadProcessId(h, out id) != 0
                && id == pid
                && !IsIconic(h)
                && GetClientRect(h, out rect)
                && rect.r == w
                && rect.b == height
                && !IsHungAppWindow(h);
        }

        public void Dispose()
        {
            try
            {
                if (Same() && range != null && Math.Abs(range.Current.Value - original) > .01)
                    range.SetValue(original);
            }
            catch (Exception) { }
            if (concealed && h != zero)
            {
                ShowWindowAsync(h, minimized ? 7 : 0);
                for (int n = 0; n < 40 && (minimized ? !IsIconic(h) : IsWindowVisible(h)); n++)
                    Thread.Sleep(25);
                ChangeStyle(h, -20, hiddenStyle);
                concealed = false;
            }
            if (!measure && minimized && h != zero && IsWindow(h) && GetForegroundWindow() != h)
                ShowWindowAsync(h, 7);
            h = zero;
        }

        Bitmap Frame()
        {
            if (!Same())
                throw Fail();
            var img = new Bitmap(w, height, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(img))
            {
                var dc = g.GetHdc();
                bool ok;
                try
                {
                    ok = PrintWindow(h, dc, 3);
                }
                finally
                {
                    g.ReleaseHdc(dc);
                }
                if (!ok)
                {
                    img.Dispose();
                    throw Fail();
                }
            }
            return img;
        }

        void Scroll(double to)
        {
            if (range == null || Math.Abs(range.Current.Value - to) < .01)
                return;
            range.SetValue(to);
            Thread.Sleep(310);
        }

        HappRow Label(Bitmap img, int y, bool header, double scroll)
        {
            int left = x + P(header ? 40 : 10),
                top = y + P(header ? 6 : 5);
            int width = Math.Min(right - left - P(82), P(header ? 295 : 403)),
                high = P(header ? 24 : 37);
            var label = new Bitmap(width, high, PixelFormat.Format32bppArgb);
            int hash = 17;
            // Keep the flag, name and transport directly from the rendered row, never subscription URLs.
            int bg = img.GetPixel(x + P(8), y + P(10)).R;
            for (int j = 0; j < high; j++)
            for (int i = 0; i < width; i++)
            {
                var c = img.GetPixel(left + i, top + j);
                int level = Math.Max(c.R, Math.Max(c.G, c.B));
                if (i < P(23) && !header && Math.Abs(level - bg) > 9)
                    label.SetPixel(i, j, c);
                else if (level > bg + 7)
                {
                    int a = Math.Min(255, (level - bg) * 255 / Math.Max(1, 255 - bg));
                    if (c.G > c.R + 40)
                        label.SetPixel(i, j, c);
                    else
                        label.SetPixel(i, j, Color.FromArgb(a, 241, 247, 254));
                }
                if ((header || i > P(29)) && level > 172)
                    hash = unchecked(hash * 31 + i + width * j);
            }
            var stripe = img.GetPixel(x + P(2), y + P(22));
            return new HappRow
            {
                header = header,
                hash = hash,
                scroll = scroll,
                y = y,
                label = label,
                selected = !header && stripe.B > stripe.R + 35 && stripe.B > stripe.G + 35,
            };
        }

        void ReadVisiblePings(AutomationElementCollection elements, Point origin, List<HappRow> rows)
        {
            foreach (AutomationElement e in elements)
                try
                {
                    var r = e.Current.BoundingRectangle;
                    double left = r.Left - origin.X,
                        top = r.Top - origin.Y,
                        edge = r.Right - origin.X;
                    if (r.IsEmpty || top < start - P(2) || left < x - P(5) || edge > right + P(5))
                        continue;
                    bool server = e.Current.ClassName.StartsWith("ServerItem_");
                    bool trailing = !server && left >= right - P(130) && r.Width <= P(130);
                    if (!server && !trailing)
                        continue;
                    double low = r.Bottom - origin.Y;
                    var row = rows.Find(item => top >= item.y - P(2) && low <= item.y + P(50));
                    if (row == null)
                        continue;
                    int ms = ReadPingText(e.Current.Name, trailing);
                    if (ms < 0)
                        ms = ReadPingText(e.Current.HelpText, false);
                    if (ms < 0 && trailing)
                    {
                        object pattern;
                        if (e.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                            ms = ReadPingText(((ValuePattern)pattern).Current.Value, true);
                    }
                    if (ms >= 0 && (trailing || row.latency < 0))
                        row.latency = ms;
                }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
        }

        public List<HappRow> Page(double at)
        {
            Scroll(at);
            if (!Same())
                throw Fail();
            PostMessage(h, 0x200, zero, new IntPtr((start - 5) * 65536 + x));
            Thread.Sleep(65);
            var rows = new List<HappRow>();
            Point o = new Point();
            ClientToScreen(h, ref o);
            var ys = new List<int>();
            var elements = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            foreach (AutomationElement e in elements)
            {
                if (!e.Current.ClassName.StartsWith("ServerItem_"))
                    continue;
                var r = e.Current.BoundingRectangle;
                int y = (int)r.Y - o.Y;
                if (
                    Math.Abs(r.X - o.X - x) < P(5)
                    && Math.Abs(r.Height - P(48)) < P(2)
                    && y >= start
                    && y + P(45) <= bottom
                    && !ys.Contains(y)
                )
                    ys.Add(y);
            }
            using (var img = Frame())
            {
                // Qt may only expose the delegates allocated on the previous page.
                // Recover the remaining rows from their 48px separators and flag column.
                for (int y = start + 1; y + P(47) < bottom; y++)
                {
                    if (img.GetPixel(x + P(8), y - 1).R != 69 || img.GetPixel(x + P(8), y + P(47)).R != 69)
                        continue;
                    int bg = img.GetPixel(x + P(8), y + P(10)).R;
                    if (bg != 39 && bg != 29 && bg != 69)
                        continue;
                    bool duplicate = false;
                    foreach (int other in ys)
                        if (Math.Abs(other - y) < P(43))
                        {
                            duplicate = true;
                            break;
                        }
                    if (duplicate)
                        continue;
                    for (int i = P(13); i < P(30); i++)
                        if (Math.Abs(img.GetPixel(x + i, y + P(24)).R - bg) > 12)
                        {
                            ys.Add(y);
                            break;
                        }
                }
                foreach (int y in ys)
                    rows.Add(Label(img, y, false, at));
                ReadVisiblePings(elements, o, rows);
                if (measure && rows.Count > 0)
                    ReadTimes(img, rows);
                // Happ paints its subscription headings outside the accessible server rows.
                for (int y = start; y + P(50) < bottom; y++)
                {
                    var c = img.GetPixel(x + P(10), y);
                    if (c.R != 54 || c.G != 54 || c.B != 54)
                        continue;
                    if (
                        img.GetPixel(x + P(10), y + P(49)).R != 54
                        || img.GetPixel(x + P(10), y + P(25)).R != 54
                    )
                        continue;
                    int arrow = 0;
                    for (int i = P(16); i <= P(28); i++)
                    for (int j = P(20); j < P(32); j++)
                        if (img.GetPixel(x + i, y + j).R > 83)
                            arrow++;
                    if (arrow < 4)
                        continue;
                    rows.Add(Label(img, y, true, at));
                    y += P(50);
                }
            }
            rows.Sort(
                delegate(HappRow a, HappRow b)
                {
                    return a.y.CompareTo(b.y);
                }
            );
            return rows;
        }

        static int Match(List<HappRow> before, List<HappRow> after)
        {
            for (int k = Math.Min(before.Count, after.Count); k > 0; k--)
            {
                int different = 0;
                for (int j = 0; j < k; j++)
                {
                    var a = before[before.Count - k + j];
                    var b = after[j];
                    if (a.hash != b.hash || a.header != b.header)
                        different++;
                }
                if (different == 0 || (k >= 5 && different <= 1))
                    return k;
            }
            return 0;
        }

        // Green-channel 5x7 coverage samples for Happ's small fixed-width numerals.
        // Match only the measured DPI and reject uncertain digits, never infer missing ones.
        static readonly string[] digits =
        {
            "ALMOFFJADMIGABNKFAANJFABNGJADLBMMND",
            "ADMJABLHJAAAFJAAAFJABAFJABAFJAAAFJA",
            "EOLOEDBAFJAAAGIAAENCAHLBAELAAAHNNNM",
            "ENLOCAAAIHAABLDAKOJBAAAGJAAAFKHMLOD",
            "AACODAAJNDAFKLDCMBLDMHHMHGHGMHAAALD",
            "ANNNHBMAAABMEBACJJOFAAAEMAAAELENMOD",
            "AFOLICMBAAGJGFAHMHKLHIABNEKABNBLMNG",
            "INNNOAAAIGAABMBAAHHAAAMCAADMAAAGIAA",
            "BMMOEFKAELCNDIHBMMNFIHABNIHABNCNMOH",
            "CNMOEHHADLJGABNEOHKMADHEMAAAGIEMMMB",
            "AAAAAABBBAEMMOJEMADOEKACMEKACMEKACM",
        };

        static int Distance(Bitmap img, int x, int y, int bg, int glyph)
        {
            int score = 0;
            for (int n = 0; n < 35; n++)
            {
                int level =
                    Math.Max(0, img.GetPixel(x + n % 5, y + n / 5).G - bg) * 15 / Math.Max(1, 255 - bg);
                int diff = level - (digits[glyph][n] - 'A');
                score += diff * diff;
            }
            return score;
        }

        static int Millis(Bitmap image, int edge, int cy)
        {
            int bg = image.GetPixel(edge - 96, cy).G;
            for (int y = cy - 5; y <= cy - 2; y++)
            for (int x = edge - 55; x <= edge - 50; x++)
            {
                if (Distance(image, x, y, bg, 10) > 130)
                    continue;
                int value = 0,
                    mult = 1;
                for (int pos = 1; pos <= 6; pos++)
                {
                    int left = x - 5 * pos,
                        best = 99999,
                        num = -1;
                    bool blank = true;
                    for (int n = 0; n < 35; n++)
                        if (image.GetPixel(left + n % 5, y + n / 5).G > bg + 65)
                        {
                            blank = false;
                            break;
                        }
                    if (blank)
                        return pos > 1 ? value : -1;
                    for (int d = 0; d < 10; d++)
                    {
                        int score = Distance(image, left, y, bg, d);
                        if (score < best)
                        {
                            best = score;
                            num = d;
                        }
                    }
                    if (best > 150)
                        break;
                    value += num * mult;
                    mult *= 10;
                }
            }
            return -1;
        }

        void ReadTimes(Bitmap image, List<HappRow> rows)
        {
            foreach (var row in rows)
            {
                if (scale == 1 && row.latency < 0)
                    row.latency = Millis(image, right, row.y + P(24));
                if (row.latency < 0)
                {
                    var rect = new Rectangle(right - P(100), row.y + P(15), P(66), P(18));
                    using (var sample = image.Clone(rect, PixelFormat.Format32bppRgb))
                    using (var stream = new MemoryStream())
                    {
                        sample.Save(stream, ImageFormat.Png);
                        row.pingLabel = stream.ToArray();
                    }
                }
            }
        }

        public void StartTest()
        {
            if (gauge == null || !Same())
                throw new IOException("Не найдена кнопка пинга в списке Happ.");
            ((InvokePattern)gauge.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            Thread.Sleep(1200);
            for (int n = 0; n < 45; n++)
            {
                if (!Same())
                    throw Fail();
                using (var img = Frame())
                {
                    bool busy = false;
                    foreach (
                        AutomationElement el in root.FindAll(TreeScope.Descendants, Condition.TrueCondition)
                    )
                    {
                        if (!el.Current.ClassName.StartsWith("ServerItem_"))
                            continue;
                        Point origin = new Point();
                        ClientToScreen(h, ref origin);
                        int y = (int)el.Current.BoundingRectangle.Y - origin.Y;
                        if (y < start || y + P(48) > bottom)
                            continue;
                        int lines = 0;
                        for (int j = P(15); j < P(33); j++)
                        {
                            for (int i = P(36); i < P(70); i++)
                                if (img.GetPixel(right - i, y + j).G > 130)
                                {
                                    lines++;
                                    break;
                                }
                        }
                        if (lines > 0 && lines <= P(5))
                        {
                            busy = true;
                            break;
                        }
                    }
                    if (!busy && n >= 3)
                        return;
                }
                Thread.Sleep(1000);
            }
        }

        public Catalog Read()
        {
            var result = new Catalog();
            var last = new List<HappRow>();
            Provider group = null;
            double pos = 0,
                step = 100,
                prev = 0;
            try
            {
                for (int page = 0; page < 140; page++)
                {
                    var current = Page(pos);
                    int n = Match(last, current);
                    if (pos > 0 && n == 0 && step > .1 && last.Count > 0 && current.Count > 0)
                    {
                        foreach (var row in current)
                            row.label.Dispose();
                        step = (pos - prev) * .5;
                        pos = prev + step;
                        continue;
                    }
                    for (int i = 0; i < n; i++)
                        current[i].label.Dispose();
                    for (int i = n; i < current.Count; i++)
                    {
                        var row = current[i];
                        if (group == null || row.header)
                        {
                            group = new Provider();
                            result.groups.Add(group);
                            if (row.header)
                            {
                                group.heading = row;
                                continue;
                            }
                        }
                        if (row.selected)
                        {
                            result.activeGroup = result.groups.Count - 1;
                            result.activeServer = group.locations.Count;
                        }
                        group.locations.Add(row);
                    }
                    if (
                        range == null
                        || pos >= 99.999
                        || (pos > 0 && n == current.Count && current.Count > 0 && last[0].y == current[0].y)
                    )
                        break;
                    if (pos > 0 && n == 0)
                        throw new IOException("Список обновился. Повторите поиск серверов.");
                    prev = pos;
                    last = current;
                    pos = Math.Min(100, pos + step);
                }
                if (result.groups.Count == 0)
                    throw Fail();
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        void ClickAt(int xx, int yy)
        {
            if (!Same())
                throw Fail();
            IntPtr at = new IntPtr(xx + (yy << 16));
            PostMessage(h, 0x200, zero, at);
            if (!PostMessage(h, 0x201, new IntPtr(1), at) || !PostMessage(h, 0x202, zero, at))
                throw Fail();
            Thread.Sleep(260);
        }

        public void SetMode(int mode)
        {
            if (mode == 0)
                return;
            Point origin = new Point();
            ClientToScreen(h, ref origin);
            foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                if (!e.Current.ClassName.StartsWith("ComboBox_"))
                    continue;
                string name = e.Current.Name;
                if (name != "Прокси" && name != "Proxy" && name != "TUN" && name != "Xray TUN")
                    continue;
                if (mode == 1 ? (name == "Прокси" || name == "Proxy") : name == "TUN")
                    return;
                var r = e.Current.BoundingRectangle;
                int xx = (int)r.Right - origin.X - P(18),
                    yy = (int)r.Top - origin.Y;
                if (r.Height < P(25) || r.Height > P(39) || yy > P(115) || xx < w / 2)
                    throw Fail();
                ClickAt(xx, yy + P(16));
                // Happ 4.8: first item Proxy, second TUN. Check the popup before interacting.
                using (var img = Frame())
                {
                    int left = (int)r.Left - origin.X;
                    bool expanded = false;
                    for (int i = 1; i <= 3; i++)
                    {
                        var c = img.GetPixel(left + P(6), yy + P(24 + i * 32));
                        if (c.B > c.R + 35 && c.B > c.G + 35)
                            expanded = true;
                    }
                    if (!expanded)
                    {
                        ClickAt(xx, yy + P(16));
                        throw new IOException("VPN-клиент не открыл выбор режима. Проверьте подключение.");
                    }
                }
                ClickAt(xx - P(70), yy + P(mode == 1 ? 56 : 88));
                Thread.Sleep(220);
                name = e.Current.Name;
                if (mode == 1 ? (name == "Прокси" || name == "Proxy") : name == "TUN")
                    return;
                break;
            }
            throw new IOException("VPN-клиент не подтвердил режим. Отключите VPN и повторите.");
        }

        public void Choose(HappRow wanted)
        {
            var rows = Page(wanted.scroll);
            try
            {
                foreach (var row in rows)
                {
                    if (
                        row.header != wanted.header
                        || Math.Abs(row.y - wanted.y) > 1
                        || row.hash != wanted.hash
                    )
                        continue;
                    if (!Same())
                        throw Fail();
                    int yy = row.y + P(row.header ? 26 : 19),
                        xx = x + P(row.header ? 22 : 96);
                    var coords = new IntPtr(xx + (yy << 16));
                    PostMessage(h, 0x200, zero, coords);
                    if (!PostMessage(h, 0x201, new IntPtr(1), coords) || !PostMessage(h, 0x202, zero, coords))
                        throw Fail();
                    Thread.Sleep(380);
                    if (row.header)
                        return;
                    using (var img = Frame())
                    {
                        var c = img.GetPixel(x + P(2), row.y + P(22));
                        if (c.B > c.R + 35 && c.B > c.G + 35)
                            return;
                    }
                    throw new IOException("VPN-клиент не подтвердил выбор. Проверьте сервер в VPN-клиенте.");
                }
                throw new IOException("Список изменился. Обновите его и выберите сервер снова.");
            }
            finally
            {
                foreach (var row in rows)
                    row.label.Dispose();
            }
        }
    }

    static void DrawLock(Graphics g, int x, int y, int d, double latch, Color ink)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.ScaleTransform(d / 40f, d / 40f);
        using (var pen = new Pen(ink, 2.1f))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            var top = g.Save();
            g.TranslateTransform(5, -1);
            g.RotateTransform((float)(38 * (1 - latch)));
            g.TranslateTransform(-5, 1);
            g.DrawArc(pen, -5, -10, 10, 10, 180, 180);
            g.DrawLine(pen, 5, -5, 5, 0);
            g.DrawLine(pen, -5, -5, -5, -1);
            g.Restore(top);
            using (var path = Round(new Rectangle(-8, -1, 16, 11), 5))
                g.DrawPath(pen, path);
            g.DrawLine(pen, 0, 3, 0, 6);
        }
        g.Restore(state);
    }

    [DllImport("kernel32.dll")]
    static extern bool AttachConsole(uint id);

    [DllImport("kernel32.dll")]
    static extern bool FreeConsole();

    [DllImport("kernel32.dll")]
    static extern uint GetConsoleProcessList([Out] uint[] ids, uint count);

    [DllImport("kernel32.dll")]
    static extern bool SetConsoleCtrlHandler(IntPtr callback, bool ignore);

    [DllImport("kernel32.dll")]
    static extern bool GenerateConsoleCtrlEvent(uint type, uint group);

    static void StopZapret(string strategy)
    {
        try
        {
            if (!ValidFile(strategy, false))
                throw new IOException("Проверьте путь к стратегии Flowseal.");
            var bin = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(strategy)), "bin");
            using (var self = Process.GetCurrentProcess())
            {
                foreach (var name in new[] { "winws2", "winws" })
                {
                    foreach (var proc in Process.GetProcessesByName(name))
                        using (proc)
                        {
                            var expected = Path.Combine(bin, name + ".exe");
                            if (!String.Equals(ImagePath(proc), expected, StringComparison.OrdinalIgnoreCase))
                                continue;
                            if (proc.HasExited || (proc.SessionId != self.SessionId && proc.SessionId != 0))
                                continue;
                            if (proc.SessionId == 0)
                            {
                                using (var svc = new System.ServiceProcess.ServiceController("zapret"))
                                {
                                    if (!ServiceMatches(expected) || !svc.CanStop)
                                        continue;
                                    svc.Stop();
                                    svc.WaitForStatus(
                                        System.ServiceProcess.ServiceControllerStatus.Stopped,
                                        TimeSpan.FromSeconds(7)
                                    );
                                    return;
                                }
                            }
                            bool requested = false;
                            if (AttachConsole((uint)proc.Id))
                            {
                                try
                                {
                                    var ids = new uint[3];
                                    if (
                                        GetConsoleProcessList(ids, 3) == 2
                                        && Array.IndexOf(ids, (uint)proc.Id) >= 0
                                        && Array.IndexOf(ids, (uint)self.Id) >= 0
                                    )
                                    {
                                        if (SetConsoleCtrlHandler(IntPtr.Zero, true))
                                            requested = GenerateConsoleCtrlEvent(0, 0);
                                    }
                                }
                                finally
                                {
                                    FreeConsole();
                                }
                            }
                            if (!requested && !proc.HasExited)
                            {
                                uint pid;
                                var window = proc.MainWindowHandle;
                                if (
                                    window != zero
                                    && GetWindowThreadProcessId(window, out pid) != 0
                                    && pid == proc.Id
                                )
                                    proc.CloseMainWindow();
                            }
                            if (proc.HasExited || proc.WaitForExit(requested ? 1700 : 700))
                                return;
                            // Some WinDivert console hosts ignore Ctrl+C. Stop only the verified
                            // process in this session, never other copies by process name.
                            if (
                                proc.SessionId == self.SessionId
                                && String.Equals(
                                    ImagePath(proc),
                                    expected,
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                            {
                                proc.Kill();
                                if (proc.WaitForExit(3000))
                                    return;
                            }
                            throw new IOException(
                                "Zapret не завершился. Проверьте его окно или службу через service.bat."
                            );
                        }
                }
            }
            throw new IOException(
                "В выбранной папке нет запущенного экземпляра Zapret. Проверьте стратегию или службу в service.bat."
            );
        }
        catch (InvalidOperationException)
        {
            throw new IOException("Процесс Zapret уже завершился.");
        }
    }

    [DllImport("kernel32.dll")]
    static extern IntPtr OpenProcess(int access, bool inherit, int id);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(
        IntPtr process,
        int flags,
        StringBuilder name,
        ref int length
    );

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    static string ImagePath(Process p)
    {
        IntPtr h = OpenProcess(0x1000, false, p.Id);
        if (h == zero)
            return "";
        try
        {
            int length = 4096;
            var b = new StringBuilder(length);
            return QueryFullProcessImageName(h, 0, b, ref length) ? b.ToString() : "";
        }
        finally
        {
            CloseHandle(h);
        }
    }

    static bool ServiceMatches(string file)
    {
        var path =
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\zapret", "ImagePath", "")
            as string;
        return !String.IsNullOrEmpty(path)
            && (
                path.StartsWith("\"" + file + "\"", StringComparison.OrdinalIgnoreCase)
                || (path + " ").StartsWith(file + " ", StringComparison.OrdinalIgnoreCase)
            );
    }

    static bool CurrentZap(string bat, out string title)
    {
        title = "";
        bool active = false;
        if (!ValidFile(bat, false))
            return false;
        string folder = Path.GetDirectoryName(bat);
        foreach (string name in new[] { "winws2", "winws" })
        foreach (var p in Process.GetProcessesByName(name))
            using (p)
            {
                try
                {
                    var image = ImagePath(p);
                    var caption = p.MainWindowTitle;
                    if (
                        String.Equals(
                            image,
                            Path.Combine(folder, "bin", name + ".exe"),
                            StringComparison.OrdinalIgnoreCase
                        )
                        || (
                            image == ""
                            && caption.StartsWith("zapret: general", StringComparison.OrdinalIgnoreCase)
                        )
                    )
                    {
                        active = true;
                        title = caption.StartsWith("zapret: ", StringComparison.OrdinalIgnoreCase)
                            ? caption.Substring(8)
                            : name;
                    }
                }
                catch (Exception) { }
            }
        return active;
    }

    string zapTitle = "";
    readonly Stopwatch zapWait = new Stopwatch();
    bool stopping;
    bool ZapBusy
    {
        get { return zapWait.IsRunning && zapWait.ElapsedMilliseconds < 12000; }
    }

    void ToggleZap()
    {
        if (ZapBusy || testingFlow)
            return;
        stopping = zapRunning;
        try
        {
            var file = stopping ? Application.ExecutablePath : zap;
            var args = stopping ? "--stop-zapret \"" + zap + "\"" : "";
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(file),
            };
            using (Process.Start(psi)) { }
            zapWait.Restart();
            statusClock.Restart();
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            if (e.NativeErrorCode != 1223)
                MessageBox.Show(e.Message, NameApp);
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, NameApp);
        }
    }

    sealed class FlowOptions
    {
        public readonly string root,
            ip,
            game,
            ws,
            auto;
        public readonly string[] strategies;
        public int gameMode,
            wsMode,
            ipMode,
            lines;
        public bool updates;
        static readonly string[] games =  { "disabled", "all", "tcp", "udp" },
            modes =  { "disabled", "ws-disorder", "ws-disorder2", "ws-fake" };

        static int Mode(string file, string[] values, int defaultMode)
        {
            if (File.Exists(file))
                foreach (string line in File.ReadAllLines(file))
                {
                    string setting = line.Trim().ToLowerInvariant();
                    if (setting.StartsWith("mode="))
                        setting = setting.Substring(5);
                    int i = Array.IndexOf(values, setting);
                    if (i >= 0)
                        return i;
                }
            return defaultMode;
        }

        public FlowOptions(string strategy)
        {
            root = Path.GetDirectoryName(strategy);
            if (!ValidFile(strategy, false))
                throw new IOException("Выберите стратегию Flowseal.");
            var files = new List<string>();
            foreach (string path in Directory.GetFiles(root, "general*.bat"))
                if (ValidFile(path, false))
                    files.Add(Path.GetFileName(path));
            files.Sort(
                delegate(string a, string b)
                {
                    return StrCmpLogicalW(a, b);
                }
            );
            strategies = files.ToArray();
            game = Path.Combine(root, @"utils\game_filter.enabled");
            ws = Path.Combine(root, @"utils\youtube_ws.enabled");
            auto = Path.Combine(root, @"utils\check_updates.enabled");
            ip = Path.Combine(root, @"lists\ipset-all.txt");
            gameMode = Mode(game, games, 0);
            wsMode = Mode(ws, modes, 1);
            updates = File.Exists(auto);
            ipMode = 2;
            if (File.Exists(ip))
                foreach (var line in File.ReadLines(ip))
                {
                    if (String.IsNullOrWhiteSpace(line))
                        continue;
                    lines++;
                    if (line.Trim() == "203.0.113.113/32")
                    {
                        ipMode = 1;
                        break;
                    }
                    ipMode = 0;
                }
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int StrCmpLogicalW(string a, string b);

        static void Write(string file, string content)
        {
            string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                if (File.Exists(file))
                    File.Replace(tmp, file, null);
                else
                    File.Move(tmp, file);
            }
            finally
            {
                if (File.Exists(tmp))
                    File.Delete(tmp);
            }
        }

        public void SetGame(int n)
        {
            var parts = new List<string> { "mode=" + games[n] };
            if (File.Exists(game))
                foreach (var line in File.ReadAllLines(game))
                    if (
                        line.StartsWith("tcp=", StringComparison.OrdinalIgnoreCase)
                        || line.StartsWith("udp=", StringComparison.OrdinalIgnoreCase)
                    )
                        parts.Add(line);
            Write(game, String.Join("\r\n", parts) + "\r\n");
        }

        public void SetWS(int n)
        {
            Write(ws, "mode=" + modes[n] + "\r\n");
        }

        public void SetAuto()
        {
            if (updates)
                File.Delete(auto);
            else
                Write(auto, "ENABLED\r\n");
        }

        public void SetIp(int n)
        {
            if (n == ipMode)
                return;
            if (n == 0)
            {
                string backup = ip + ".backup";
                if (!File.Exists(backup) || new FileInfo(backup).Length < 1)
                    throw new IOException("Нет сохранённого списка. Нажмите «Обновить IPSet».");
                Write(ip, File.ReadAllText(backup));
            }
            else
            {
                if (ipMode == 0)
                    Write(ip + ".backup", File.ReadAllText(ip));
                Write(ip, n == 1 ? "203.0.113.113/32\r\n" : "");
            }
        }

        public int UpdateIp()
        {
            var req = (HttpWebRequest)
                WebRequest.Create(
                    "https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/refs/heads/main/.service/ipset-service.txt"
                );
            req.Timeout = 18000;
            req.ReadWriteTimeout = 15000;
            req.AllowAutoRedirect = false;
            var data = new StringBuilder();
            int count = 0;
            using (var res = (HttpWebResponse)req.GetResponse())
            using (var reader = new StreamReader(res.GetResponseStream()))
            {
                if (res.StatusCode != HttpStatusCode.OK || res.ContentLength > 16000000)
                    throw new IOException("Ошибка загрузки IPSet.");
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line == "" || line.StartsWith("#"))
                        continue;
                    string[] parts = line.Split('/');
                    IPAddress addr;
                    int bits;
                    if (
                        parts.Length > 2
                        || !IPAddress.TryParse(parts[0], out addr)
                        || (
                            parts.Length == 2
                            && (
                                !Int32.TryParse(parts[1], out bits)
                                || bits < 0
                                || bits > addr.GetAddressBytes().Length * 8
                            )
                        )
                        || line.Length > 80
                        || data.Length > 16000000
                    )
                        throw new IOException("Недопустимый формат IPSet. Старый список сохранён.");
                    data.AppendLine(line);
                    count++;
                }
            }
            if (count < 10)
                throw new IOException("Список пуст или неполный. Старый список сохранён.");
            if (ipMode == 0)
                Write(ip + ".backup", File.ReadAllText(ip));
            Write(ip, data.ToString());
            return count;
        }
    }
}
