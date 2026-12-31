using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Island
{
    // Windows 10 owns both the app list and the live tiles. Only change the
    // position and clipping region of its StartMenuExperienceHost window.
    bool customStart = ToolInt("CenterNativeStart", 1) != 0;
    IntPtr startWindow,
        startOriginal,
        startMask;
    bool startMoved;
    Point startOrigin,
        startTarget;
    int startRetry;

    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    static extern int StartCloak(IntPtr h, int attribute, out int result, int size);

    [DllImport("gdi32.dll")]
    static extern int GetRgnBox(IntPtr h, out RECT bounds);

    [DllImport("gdi32.dll")]
    static extern bool EqualRgn(IntPtr a, IntPtr b);

    void ToggleStartStyle()
    {
        customStart = !customStart;
        StoreTool("CenterNativeStart", customStart ? 1 : 0);
        if (!customStart)
            RestoreStart();
    }

    static bool IsStartWindow(IntPtr h)
    {
        uint pid;
        if (
            h == zero
            || GetClass(h) != "Windows.UI.Core.CoreWindow"
            || GetWindowThreadProcessId(h, out pid) == 0
        )
            return false;
        try
        {
            using (var p = System.Diagnostics.Process.GetProcessById((int)pid))
                return p.ProcessName == "StartMenuExperienceHost";
        }
        catch
        {
            return false;
        }
    }

    // CoreWindow spans the work area. Its region includes the shadow on all
    // sides. The bottom extension gives the shadow thickness at this DPI.
    static Rectangle StartContent(Rectangle region, Size host)
    {
        int shade = region.Bottom - host.Height;
        if (shade < 0 || shade > 64 || region.Left > 1 || region.Left < -64)
            return Rectangle.Empty;
        int w = region.Right - shade,
            y = region.Top + shade;
        if (w < 220 || w >= host.Width - 30 || y < 0 || host.Height - y < 150)
            return Rectangle.Empty;
        return new Rectangle(0, y, w, host.Height - y);
    }

    static Point StartPositionFor(Rectangle desktop, Rectangle panel, int gap)
    {
        return new Point(
            desktop.Left + (desktop.Width - panel.Width) / 2 - panel.Left,
            desktop.Bottom - panel.Bottom - Math.Min(gap, panel.Top)
        );
    }

    void ReleaseStartMask(bool restore)
    {
        if (startMask != zero)
        {
            if (restore)
            {
                var actual = CreateRectRgn(0, 0, 0, 0);
                if (actual != zero)
                {
                    if (
                        GetWindowRgn(startWindow, actual) > 0
                        && EqualRgn(actual, startMask)
                        && SetWindowRgn(startWindow, startOriginal, true) != 0
                    )
                        startOriginal = zero;
                    DeleteObject(actual);
                }
            }
            DeleteObject(startMask);
            startMask = zero;
        }
        if (startOriginal != zero)
        {
            DeleteObject(startOriginal);
            startOriginal = zero;
        }
    }

    void RestoreStart()
    {
        RestoreSearch();
        bool valid = (startMoved || startMask != zero) && IsStartWindow(startWindow);
        ReleaseStartMask(valid);
        if (valid && startMoved && Rect(startWindow).Location == startTarget)
            SetWindowPos(startWindow, zero, startOrigin.X, startOrigin.Y, 0, 0, 0x4015);
        startMoved = false;
        coldRetry = 0;
    }

    // The shell removes its region while cloaked. Keep the last measured
    // position through dismissal. For a cold start, measure the resize grip
    // via accessibility before the shell paints the first frame.
    int coldRetry;
    Size preparedSize;

    static Rectangle GripPanel(Rectangle host, Rectangle grip)
    {
        int width = grip.Left + grip.Width / 2 - host.Left;
        int top = grip.Top + grip.Height / 2 - host.Top;
        if (width < 220 || width >= host.Width - 30 || top < 0 || top > host.Height - 150)
            return Rectangle.Empty;
        return new Rectangle(0, top, width, host.Height - top);
    }

    static Rectangle MeasureHiddenStart(IntPtr window, Rectangle host)
    {
        try
        {
            var root = System.Windows.Automation.AutomationElement.FromHandle(window);
            var grips = root.FindAll(
                System.Windows.Automation.TreeScope.Children,
                new System.Windows.Automation.PropertyCondition(
                    System.Windows.Automation.AutomationElement.ClassNameProperty,
                    "ResizeThumb"
                )
            );
            foreach (System.Windows.Automation.AutomationElement item in grips)
            {
                var b = item.Current.BoundingRectangle;
                if (b.IsEmpty || b.Width > 48 || b.Height > 48 || b.Width <= 0)
                    continue;
                var panel = GripPanel(
                    host,
                    new Rectangle((int)b.Left, (int)b.Top, (int)b.Width, (int)b.Height)
                );
                if (!panel.IsEmpty)
                    return panel;
            }
        }
        catch (System.Windows.Automation.ElementNotAvailableException) { }
        catch (System.Runtime.InteropServices.COMException) { }
        catch (InvalidOperationException) { }
        return Rectangle.Empty;
    }

    bool PositionStart(Rectangle host, Rectangle panel)
    {
        if (!startMoved || host.Location != startTarget)
            startOrigin = Screen.FromRectangle(host).WorkingArea.Location;
        var screen = Screen.FromRectangle(new Rectangle(startOrigin, host.Size));
        var area = screen.WorkingArea;
        if (current != zero && IsWindow(current))
        {
            var bar = Rect(current);
            if (
                bar.Width > bar.Height
                && screen.Bounds.Contains(bar.Left, bar.Top)
                && bar.Top > area.Top + panel.Height
            )
                area.Height = Math.Min(area.Height, bar.Top - area.Top);
        }
        if (Math.Abs(area.Width - host.Width) > 4)
            return false;

        startTarget = StartPositionFor(area, panel, 10);
        if (!SetWindowPos(startWindow, zero, startTarget.X, startTarget.Y, 0, 0, 0x4015))
            return false;
        startMoved = true;
        preparedSize = host.Size;
        return true;
    }

    void CenterNativeStart()
    {
        if (!customStart || paused)
            return;
        if (startWindow == zero || !IsWindow(startWindow))
        {
            if (startRetry > 0)
            {
                startRetry--;
                return;
            }
            RestoreStart();
            startWindow = zero;
            startRetry = 15;
            for (var h = zero; (h = FindWindowEx(zero, h, "Windows.UI.Core.CoreWindow", null)) != zero; )
                if (IsStartWindow(h))
                {
                    startWindow = h;
                    break;
                }
            if (startWindow == zero)
                return;
        }
        int hidden;
        if (!IsWindowVisible(startWindow) || StartCloak(startWindow, 14, out hidden, 4) != 0)
            return;
        var host = Rect(startWindow);
        if (hidden != 0)
        {
            if (startMask != zero)
                ReleaseStartMask(true);
            if (startMoved && host.Size == preparedSize && host.Location == startTarget)
                return;
            if (coldRetry > 0)
            {
                coldRetry--;
                return;
            }
            coldRetry = 20;
            if (!IsStartWindow(startWindow))
            {
                startWindow = zero;
                return;
            }
            var measured = MeasureHiddenStart(startWindow, host);
            if (!measured.IsEmpty)
                PositionStart(host, measured);
            return;
        }
        coldRetry = 0;
        var region = CreateRectRgn(0, 0, 0, 0);
        if (region == zero)
            return;
        try
        {
            int kind = GetWindowRgn(startWindow, region);
            if (startMask != zero && kind > 0 && EqualRgn(region, startMask))
            {
                if (host.Location != startTarget && host.Location == startOrigin)
                    SetWindowPos(startWindow, zero, startTarget.X, startTarget.Y, 0, 0, 0x4015);
                return;
            }
            if (kind != 2 || !IsStartWindow(startWindow))
                return;
            RECT box;
            GetRgnBox(region, out box);
            var panel = StartContent(Rectangle.FromLTRB(box.l, box.t, box.r, box.b), host.Size);
            if (panel.IsEmpty)
            {
                RestoreStart();
                return;
            }
            ReleaseStartMask(false);
            if (!PositionStart(host, panel))
                return;
            var clip = CreateRoundRectRgn(0, panel.Top, panel.Right + 1, panel.Bottom + 1, 32, 32);
            if (clip == zero)
                return;
            if (SetWindowRgn(startWindow, clip, true) == 0)
            {
                DeleteObject(clip);
                return;
            }
            startOriginal = region;
            region = zero;
            startMask = CreateRoundRectRgn(0, panel.Top, panel.Right + 1, panel.Bottom + 1, 32, 32);
        }
        finally
        {
            if (region != zero)
                DeleteObject(region);
        }
    }

    // SearchApp also hosts a hidden input surface over Start. Its empty
    // region must remain empty until Windows opens the actual search pane.
    IntPtr searchPane,
        searchMask;
    Rectangle originalSearch,
        styledSearch;
    int searchRetry;

    static bool IsSearchPane(IntPtr h)
    {
        uint pid;
        if (
            h == zero
            || GetClass(h) != "Windows.UI.Core.CoreWindow"
            || GetWindowThreadProcessId(h, out pid) == 0
        )
            return false;
        try
        {
            using (var p = System.Diagnostics.Process.GetProcessById((int)pid))
                return p.ProcessName == "SearchApp" || p.ProcessName == "SearchHost";
        }
        catch
        {
            return false;
        }
    }

    Rectangle searchIsland;

    static Rectangle SearchPosition(Rectangle area, Size size, Rectangle island = default(Rectangle))
    {
        if (
            size.Width < 300
            || size.Height < 200
            || size.Width >= area.Width
            || size.Height + 10 >= area.Height
        )
            return Rectangle.Empty;
        return new Rectangle(
            Math.Max(
                area.Left,
                Math.Min(
                    area.Right - size.Width,
                    island.Width > 0
                        ? island.Left + (int)Math.Round((island.Width - size.Width) / 2.0)
                        : area.Left + (area.Width - size.Width) / 2
                )
            ),
            area.Bottom - size.Height - 10,
            size.Width,
            size.Height
        );
    }

    bool searchMoved;

    void RestoreSearch()
    {
        if (!searchMoved && searchMask == zero)
            return;
        if (IsSearchPane(searchPane))
        {
            if (searchMask != zero)
            {
                var tmp = CreateRectRgn(0, 0, 0, 0);
                if (tmp != zero)
                {
                    if (GetWindowRgn(searchPane, tmp) > 0 && EqualRgn(tmp, searchMask))
                        SetWindowRgn(searchPane, zero, true);
                    DeleteObject(tmp);
                }
            }
            if (searchMoved && Rect(searchPane) == styledSearch)
                SetWindowPos(searchPane, zero, originalSearch.Left, originalSearch.Top, 0, 0, 0x4015);
        }
        DropSearchMask();
        searchMoved = false;
    }

    void DropSearchMask()
    {
        if (searchMask != zero)
            DeleteObject(searchMask);
        searchMask = zero;
    }

    // NULLREGION is the invisible text input surface used by Start.
    // A rectangular or complex region still represents a visible search panel.
    static bool SearchVisible(int kind, int cloak)
    {
        return cloak == 0 && kind != 1;
    }

    void StyleSearch()
    {
        if (!customStart || paused)
            return;
        var active = GetForegroundWindow();
        if (
            active != searchPane
            && active != startWindow
            && GetClass(active) == "Windows.UI.Core.CoreWindow"
            && IsSearchPane(active)
        )
        {
            RestoreSearch();
            searchPane = active;
        }
        // Search Home can be visible while the shell still has keyboard focus.
        if (searchPane == zero || !IsWindow(searchPane))
        {
            RestoreSearch();
            if (searchRetry-- > 0)
                return;
            searchRetry = 20;
            for (
                var next = zero;
                (next = FindWindowEx(zero, next, "Windows.UI.Core.CoreWindow", null)) != zero;

            )
            {
                if (next != startWindow && IsSearchPane(next))
                {
                    searchPane = next;
                    break;
                }
            }
            if (searchPane == zero || !IsWindow(searchPane))
                return;
        }
        var h = searchPane;
        int hidden;
        if (!IsWindowVisible(h) || StartCloak(h, 14, out hidden, 4) != 0 || hidden != 0)
        {
            RestoreSearch();
            return;
        }
        var before = Rect(h);
        var display = Screen.FromHandle(h);
        var area = display.WorkingArea;
        if (current != zero && IsWindow(current))
        {
            var bar = Rect(current);
            if (
                bar.Width > bar.Height
                && area.Contains(bar.Left, bar.Top)
                && bar.Top > area.Top + before.Height
            )
                area.Height = bar.Top - area.Top;
        }
        var target = SearchPosition(
            area,
            before.Size,
            display.Bounds.IntersectsWith(searchIsland) ? searchIsland : Rectangle.Empty
        );
        if (target.IsEmpty)
        {
            RestoreSearch();
            return;
        }
        var tmp = CreateRectRgn(0, 0, 0, 0);
        if (tmp == zero)
            return;
        try
        {
            int kind = GetWindowRgn(h, tmp);
            if (!SearchVisible(kind, hidden))
            {
                RestoreSearch();
                return;
            }
            if (!searchMoved && !IsSearchPane(h))
            {
                searchPane = zero;
                return;
            }
            if (searchMask != zero && !EqualRgn(tmp, searchMask))
                DropSearchMask();
            if (!searchMoved)
                originalSearch = before;
            if (
                before.Location != target.Location
                && !SetWindowPos(h, zero, target.X, target.Y, 0, 0, 0x4015)
            )
                return;
            searchMoved = true;
            bool resized = styledSearch.Size != target.Size;
            styledSearch = target;
            // Never overwrite a region owned by the shell. Alignment is independent of rounding.
            if (searchMask == zero ? kind != 0 : !resized)
                return;
            var mask = CreateRoundRectRgn(0, 0, target.Width + 1, target.Height + 1, 32, 32);
            if (mask == zero)
                return;
            if (SetWindowRgn(h, mask, true) == 0)
            {
                DeleteObject(mask);
                return;
            }
            DropSearchMask();
            searchMask = CreateRoundRectRgn(0, 0, target.Width + 1, target.Height + 1, 32, 32);
        }
        finally
        {
            DeleteObject(tmp);
        }
    }
}
