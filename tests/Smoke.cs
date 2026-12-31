using WinTool.Core;
#if WINTOOL_TEST
using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading;
using System.Reflection;
using Microsoft.Win32;

partial class Island
{
    static void Pump(int ms)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < ms)
        {
            Application.DoEvents();
            Thread.Sleep(3);
        }
    }

    static void Check(bool success, string test)
    {
        if (!success)
            throw new Exception(test);
        Console.WriteLine("OK  " + test);
    }

    static void PressWidget(Form window, string caption)
    {
        foreach (Control c in window.Controls)
            if (c is Button && c.Text == caption)
            {
                ((Button)c).PerformClick();
                return;
            }
        throw new Exception("Missing button " + caption);
    }

    static void TestDialog(Form parent, string button, Action<Form> act)
    {
        bool seen = false;
        parent.BeginInvoke(
            (Action)
                delegate
                {
                    foreach (Form f in Application.OpenForms)
                    {
                        if (!f.Modal || f.Owner != parent)
                            continue;
                        try
                        {
                            act(f);
                            seen = true;
                        }
                        finally
                        {
                            if (f.DialogResult == DialogResult.None)
                                f.DialogResult = DialogResult.Cancel;
                        }
                        return;
                    }
                }
        );
        PressWidget(parent, button);
        Check(seen, "Edit dialog " + button);
    }

    static void Snap(Form form, string name)
    {
        using (var b = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(b, form.ClientRectangle);
            b.Save(name + ".png");
        }
    }

    static void ClickTest(Control f, int x, int y)
    {
        IntPtr point = new IntPtr(x + (y << 16));
        SendMessageTimeout(f.Handle, 0x201, new IntPtr(1), point, 2, 500, out pointResult);
        SendMessageTimeout(f.Handle, 0x202, IntPtr.Zero, point, 2, 500, out pointResult);
    }

    static IntPtr pointResult;

    public static void SmokeTest()
    {
        Check(
            PingColor(0) == PingColor(1)
                && PingColor(300) == C(0x64e2a0)
                && PingColor(301) == C(0xffd166)
                && PingColor(400) == PingColor(600)
                && PingColor(601) == C(0xff707a)
                && PingText(-1) == "—",
            "Ping thresholds"
        );
        Check(
            ReadPingText("Berlin 300 ms", false) == 300
                && ReadPingText("Пинг: 600 мс", false) == 600
                && ReadPingText("601", true) == 601
                && ReadPingText("Berlin 123", false) == -1,
            "Server latency parsing"
        );
        Check(ValidCounter(presentMon), "Embedded PresentMon SHA256");
        string testName = "WinToolTestStop" + Guid.NewGuid().ToString("N");
        var owner = new EventWaitHandle(false, EventResetMode.AutoReset, testName);
        var stopWorker = new Thread(
            delegate()
            {
                using (owner)
                {
                    owner.WaitOne(3000);
                    Thread.Sleep(200);
                }
            }
        );
        stopWorker.Start();
        Check(StopAndWait(testName, 4000) && stopWorker.Join(500), "Wait for shell cleanup");
        Check(StopAndWait(testName, 500), "Stop absent instance");
        string scratch = Directory.CreateDirectory("RemovalTest" + Guid.NewGuid().ToString("N")).FullName;
        string demo = Path.Combine(scratch, "WinTool.exe");
        string download = demo + "." + Guid.NewGuid().ToString("N") + ".download";
        File.WriteAllText(download, "partial");
        File.WriteAllText(demo + ".user.download", "keep");
        File.WriteAllText(demo + ".previous", "keep");
        ClearUpdates(demo);
        Check(
            !File.Exists(download) && File.Exists(demo + ".user.download") && File.Exists(demo + ".previous"),
            "Only owned update files"
        );
        string cache = Path.Combine(scratch, "WinTool");
        string folderTest = Directory.CreateDirectory(Path.Combine(cache, @"PresentMon\2.6.1")).FullName;
        File.Copy(presentMon, Path.Combine(folderTest, Path.GetFileName(presentMon)));
        ExtractResource("License", Path.Combine(folderTest, "LICENSE.txt"));
        File.WriteAllText(Path.Combine(folderTest, "THIRD_PARTY.txt"), "custom");
        ClearCache(cache);
        Check(
            Directory.GetFiles(folderTest).Length == 1
                && File.ReadAllText(Path.Combine(folderTest, "THIRD_PARTY.txt")) == "custom",
            "Keep foreign cache files"
        );
        ExtractResource("Notices", Path.Combine(folderTest, "THIRD_PARTY.txt"));
        ClearCache(cache);
        ClearCache(cache);
        Check(!Directory.Exists(cache), "Remove empty cache, repeat safely");
        Check(
            IsOwnStartup("\"" + demo + "\" --silent", demo) && !IsOwnStartup(demo + ".other", demo),
            "Match only own startup"
        );
        using (var key = Registry.CurrentUser.CreateSubKey(runKey))
            key.SetValue(NameApp, "\"" + demo + "\" --silent");
        ClearOptions(demo);
        Check(Registry.CurrentUser.OpenSubKey(prefs) == null, "Remove sandbox preferences");
        using (var searchKey = Registry.CurrentUser.CreateSubKey(searchSettings))
        {
            foreach (int original in new[] { -1, 0, 1, 2, 3 })
            {
                if (original < 0)
                    searchKey.DeleteValue(searchMode, false);
                else
                    searchKey.SetValue(searchMode, original);
                SetSearchIcon(true);
                SetSearchIcon(true);
                Check((int)searchKey.GetValue(searchMode) == 1, "Native search icon from " + original);
                searchKey.SetValue(searchMode, 2);
                SetSearchIcon(true);
                Check((int)searchKey.GetValue(searchMode) == 1, "Force icon after shell reset " + original);
                SetSearchIcon(false);
                Check(
                    (int)searchKey.GetValue(searchMode, -1) == original,
                    "Restore native search " + original
                );
            }
        }
        var albumPath = Directory.CreateDirectory("AlbumTest").FullName;
        foreach (var name in new[] { "10.mp3", "2.flac", "cover.png", "1.wav" })
            File.WriteAllText(Path.Combine(albumPath, name), "");
        var tracks = Music.Playlist(new[] { albumPath });
        Check(tracks.Length == 3 && Path.GetFileName(tracks[1]) == "2.flac", "Album natural order");
        var mix = Music.TrackOrder(12, 7, true, new Random(42));
        Check(
            mix[0] == 7 && new System.Collections.Generic.HashSet<int>(mix).Count == 12,
            "Shuffle permutation, preserve current"
        );
        Check(
            Music.TrackOrder(1, 0, true, new Random())[0] == 0
                && Music.TrackOrder(0, 0, true, new Random()).Length == 0,
            "Tiny playlists"
        );
        var task = new Rectangle(0, 1040, 1920, 40);
        Check(
            ClientId("v2rayN.exe") == 1 && ClientId("hiddify.exe") == 2 && ClientId("other.exe") == -1,
            "VPN client selection"
        );
        Check(
            FitSingleScreen(300, new Rectangle(0, 0, 1280, 40), 680, 148, 250, 18, true) == 266,
            "Single monitor tray reserve"
        );
        var parent = new Rectangle(392, 1040, 1200, 40);
        Check(
            NativeButtonX("Start", 689) == 0 && NativeButtonX("TrayButton", 48) == 48,
            "Recover displaced Start without moving search"
        );
        Check(
            GroupLeft(task, parent, 392, 500, 165, true) == 514
                && GroupLeft(task, parent, 392, 500, 165, false) == 165,
            "Wide search and left alignment"
        );
        var exePath = Application.ExecutablePath;
        var testAsset = new ReleaseFile { size = new FileInfo(exePath).Length, digest = "invalid" };
        Check(!VerifyRelease(exePath, testAsset, RunningVersion), "Reject corrupt digest");
        using (var sha = System.Security.Cryptography.SHA256.Create())
        using (var input = File.OpenRead(exePath))
            testAsset.digest = "sha256:" + BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
        Check(
            VerifyRelease(exePath, testAsset, RunningVersion)
                && !VerifyRelease(exePath, testAsset, new Version(99, 0, 0, 0)),
            "Verify file hash and version"
        );
        if (Environment.GetEnvironmentVariable("WINTOOL_RELEASE_CHECK") == "1")
        {
            var real = ReadLatest();
            Check(
                ReleaseVersion(real.tag_name) != null && real.assets.Length > 0,
                "Live GitHub release " + real.tag_name
            );
            var asset = Array.Find(real.assets, x => x.name == "WinTool.exe");
            string probe = Path.Combine(Directory.GetCurrentDirectory(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(probe);
            string file = Path.Combine(probe, "test.exe");
            File.Copy(exePath, file);
            Check(
                FetchVerified(file + ".temp", real.tag_name, asset, ReleaseVersion(real.tag_name)),
                "GitHub EXE verified"
            );
            File.Replace(file + ".temp", file, file + ".previous");
            Check(
                VerifyRelease(file, asset, ReleaseVersion(real.tag_name))
                    && VerifyRelease(file + ".previous", testAsset, RunningVersion),
                "Isolated EXE replacement with backup"
            );
        }
        var samples = new FrameSamples();
        samples.Focus(42);
        samples.Add("Application,ProcessID,SwapChainAddress,MsBetweenPresents");
        samples.Add("hud,42,a,200");
        samples.Add("other,3,b,1");
        samples.Add("game,42,b,8.0");
        samples.Add("game,42,b,12.0");
        Check(samples.Take() == 100, "Dominant game swap chain");
        samples.Add("game,42,b,10");
        samples.Focus(99);
        Check(samples.Take() == 0, "Reset on foreground change");
        samples.Add("Application, ProcessID, SwapChainAddress, FrameTime");
        samples.Add("name,with comma,99,0x0,6.25");
        Check(samples.Take() == 160, "FrameTime CSV");
        using (var k = Registry.CurrentUser.CreateSubKey(prefs))
        {
            k.SetValue("StatsVisible", 1);
            k.SetValue("StatsSide", 1);
            k.SetValue("StatsOpacity", 100);
            k.SetValue("StatsTarget", 0);
            k.SetValue("PlayerVisible", 1);
            k.SetValue("PlayerSource", 0);
            k.SetValue("PlayerTheme", 2);
            k.SetValue("StatsTheme", 1);
        }
        try
        {
            var app = (Island)
                System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Island));
            Check(
                SearchPosition(new Rectangle(0, 0, 1920, 1040), new Size(784, 633))
                    == new Rectangle(568, 397, 784, 633),
                "Center native search"
            );
            Check(
                SearchPosition(new Rectangle(0, 0, 1920, 1040), new Size(1920, 1040)).IsEmpty,
                "Leave full screen search alone"
            );
            Check(
                SearchVisible(0, 0)
                    && SearchVisible(2, 0)
                    && SearchVisible(3, 0)
                    && !SearchVisible(1, 0)
                    && !SearchVisible(2, 2),
                "Search home, results and hidden input"
            );
            Check(
                SearchPosition(
                    new Rectangle(0, 0, 1920, 918),
                    new Size(784, 633),
                    new Rectangle(454, 878, 744, 40)
                ).Left == 434,
                "Search home centered over screenshot island"
            );
            var searchArea = new Rectangle(0, 0, 1920, 1040);
            var searchSize = new Size(784, 633);
            Check(
                SearchPosition(searchArea, searchSize, new Rectangle(320, 1040, 540, 40)).Left == 198,
                "Search follows island off center"
            );
            Check(
                SearchPosition(searchArea, searchSize, new Rectangle(320, 1040, 620, 40)).Left == 238,
                "Search follows growing island"
            );
            Check(
                SearchPosition(searchArea, searchSize, new Rectangle(0, 1040, 200, 40)).Left == 0,
                "Search stays on left edge"
            );
            Check(
                SearchPosition(
                    new Rectangle(-1920, 0, 1920, 1040),
                    searchSize,
                    new Rectangle(-300, 1040, 240, 40)
                ).Right == 0,
                "Search stays on secondary monitor"
            );
            var nativePanel = StartContent(Rectangle.FromLTRB(-11, 395, 660, 1052), new Size(1920, 1040));
            Check(
                GripPanel(new Rectangle(0, 0, 1920, 1040), new Rectangle(644, 403, 8, 8)) == nativePanel,
                "Hidden Start matches open panel"
            );
            Check(
                GripPanel(new Rectangle(636, -10, 1920, 1040), new Rectangle(1280, 393, 8, 8)) == nativePanel,
                "Start stable after reopen"
            );
            Check(nativePanel == new Rectangle(0, 407, 648, 633), "Native Start shadow excluded");
            Check(
                StartPositionFor(new Rectangle(0, 0, 1920, 1040), nativePanel, 10) == new Point(636, -10),
                "Native Start centered"
            );
            Check(
                StartPositionFor(new Rectangle(-1920, 0, 1920, 1040), nativePanel, 10).X == -1284,
                "Start secondary monitor"
            );
            Check(
                StartContent(new Rectangle(0, 0, 1920, 1040), new Size(1920, 1040)).IsEmpty,
                "Skip full-screen Start"
            );
            foreach (
                string field in new[]
                {
                    "offsets",
                    "prefixButtons",
                    "pinnedPrefix",
                    "collapsed",
                    "prefixRegions",
                }
            )
            {
                var member = typeof(Island).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
                member.SetValue(app, Activator.CreateInstance(member.FieldType));
            }
            using (
                var strip = new Form
                {
                    FormBorderStyle = FormBorderStyle.None,
                    Opacity = .01,
                    ShowInTaskbar = false,
                    Size = new Size(1200, 40),
                }
            )
            {
                var startButton = new Panel { Bounds = new Rectangle(0, 0, 48, 40) };
                var searchBox = new Panel { Bounds = new Rectangle(48, 0, 344, 40) };
                var viewButton = new Panel { Bounds = new Rectangle(392, 0, 48, 40) };
                strip.Controls.AddRange(new Control[] { viewButton, startButton, searchBox });
                strip.Show();
                Pump(30);
                using (var bitmap = new Bitmap(64, 64))
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                        FolderArt(graphics, 32, 32, 42, accents[0]);
                    bool solid = true;
                    for (int i = 0; i < 64; i++)
                    for (int j = 0; j < 64; j++)
                    {
                        var pixel = bitmap.GetPixel(i, j);
                        if (pixel.A == 255 && pixel.ToArgb() != accents[0].ToArgb())
                            solid = false;
                    }
                    Check(
                        solid && bitmap.GetPixel(32, 32).A == 255 && bitmap.GetPixel(46, 19).A == 0,
                        "Solid single-color folder with transparent tab cutout"
                    );
                    bitmap.Save("solid.png");
                }
                string sample = Directory.CreateDirectory(Path.Combine(UserDesktop, "Sample")).FullName;
                string external = Directory
                    .CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), "DriveFolder"))
                    .FullName;
                string testLink = Path.Combine(UserDesktop, "DriveFolder.lnk");
                object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                Func<object> readShortcut = delegate
                {
                    return LinkCall(shell, "CreateShortcut", BindingFlags.InvokeMethod, testLink);
                };
                var shortcut = readShortcut();
                LinkCall(shortcut, "TargetPath", BindingFlags.SetProperty, external);
                LinkCall(shortcut, "Save", BindingFlags.InvokeMethod);
                string originalIcon = ReadLink(readShortcut(), "IconLocation");
                StyleLinks(false, 2, 100, null);
                var targets = new System.Collections.Generic.Dictionary<string, string>();
                StyleLinks(false, 2, 100, targets);
                Check(
                    targets.ContainsKey("DriveFolder")
                        && targets["DriveFolder"] == external
                        && ReadLink(readShortcut(), "IconLocation").Contains("folder-solid-2-100.ico"),
                    "Style desktop link to external folder"
                );
                StyleLinks(true, 0, 0, null);
                Check(
                    ReadLink(readShortcut(), "IconLocation") == originalIcon
                        && !File.Exists(Path.Combine(external, "desktop.ini")),
                    "Restore shortcut without modifying target"
                );
                shortcut = readShortcut();
                LinkCall(
                    shortcut,
                    "TargetPath",
                    BindingFlags.SetProperty,
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")
                );
                LinkCall(shortcut, "Arguments", BindingFlags.SetProperty, "/e,\"" + external + "\"");
                LinkCall(shortcut, "Save", BindingFlags.InvokeMethod);
                StyleLinks(false, 2, 100, null);
                Check(
                    ReadLink(readShortcut(), "IconLocation").Contains("folder-solid-2-100.ico"),
                    "Explorer folder shortcut"
                );
                StyleLinks(true, 0, 0, null);
                File.Delete(testLink);
                string ini = Path.Combine(sample, "desktop.ini");
                string art = FolderIcon(0, 100);
                Check(
                    ConfigureFolder(sample, art) && (File.GetAttributes(ini) & FileAttributes.Hidden) != 0,
                    "Hidden desktop.ini"
                );
                Check(ConfigureFolder(sample, FolderIcon(2, 150)), "Change icon");
                app.folderMode = true;
                app.folderScale = 100;
                app.ChooseFolderColor(3);
                Check(
                    File.ReadAllText(ini) == FolderConfig(FolderIcon(3, 100), false),
                    "Immediate color before first desktop scan"
                );
                app.ChooseFolderColor(0);
                Check(File.ReadAllText(ini) == FolderConfig(art, false), "Immediate return to cached color");
                var testScan = typeof(Island).GetField(
                    "scan",
                    BindingFlags.NonPublic | BindingFlags.Instance
                );
                testScan.SetValue(app, new Stopwatch());
                app.spots = new System.Collections.Generic.List<LinkSpot>();
                var created = File.GetCreationTimeUtc(ini);
                bool continuous = true;
                for (int burst = 0; burst < 16; burst++)
                {
                    app.SetFolderMode(false);
                    app.ChooseFolderColor(burst % 6);
                    app.FolderWork(app.clearAt - 1);
                    continuous &= File.Exists(ini);
                    app.SetFolderMode(true);
                    app.ChooseFolderColor((burst + 2) % 6);
                    app.FolderWork(app.clearAt + 1);
                    continuous &= File.Exists(ini) && File.GetCreationTimeUtc(ini) == created;
                }
                Check(
                    continuous && !app.clearPending && app.refreshPending,
                    "Burst toggles keep the original file and cancel pending removal"
                );
                Check(
                    File.ReadAllText(ini) == FolderConfig(FolderIcon(5, 100), false),
                    "Last color wins after 16 toggle cycles"
                );
                app.SetFolderMode(false);
                app.FolderWork(app.clearAt);
                Check(!File.Exists(ini) && !app.refreshPending, "Final disable restores native icon");
                app.SetFolderMode(true);
                Check(
                    File.ReadAllText(ini) == FolderConfig(FolderIcon(5, 100), false),
                    "Re-enable restores chosen color"
                );
                ClearBadges();
                Check(
                    !File.Exists(ini) && (File.GetAttributes(sample) & FileAttributes.ReadOnly) == 0,
                    "Restore native folder"
                );
                string priorIni =
                    "[.ShellClassInfo]\r\nLocalizedResourceName=Example\r\nIconResource=old.ico,0\r\n";
                File.WriteAllText(ini, priorIni, System.Text.Encoding.Unicode);
                Check(
                    ConfigureFolder(sample, art)
                        && File.ReadAllText(ini).Contains("LocalizedResourceName=Example"),
                    "Style existing folder settings"
                );
                Check(
                    ConfigureFolder(sample, null) && File.ReadAllText(ini) == priorIni,
                    "Restore previous icon settings"
                );
                priorIni = "[ViewState]\r\nMode=\r\n";
                File.WriteAllText(ini, priorIni, System.Text.Encoding.Unicode);
                Check(
                    ConfigureFolder(sample, art)
                        && ConfigureFolder(sample, null)
                        && File.ReadAllText(ini) == priorIni,
                    "Restore ViewState settings"
                );
                File.WriteAllText(ini, "custom");
                Check(
                    !ConfigureFolder(sample, art) && File.ReadAllText(ini) == "custom",
                    "Keep existing desktop.ini"
                );
                File.Delete(ini);
                var rect = Rect(strip.Handle);
                int prefix = app.ReadPrefix(strip.Handle, rect, rect.Left + 440);
                Check(
                    prefix == 440 && app.prefixButtons.Count == 3 && app.prefixButtons[1] == searchBox.Handle,
                    "Order Start, full search, Task View by position"
                );
                int left = 210;
                foreach (var h in app.prefixButtons)
                {
                    app.pinnedPrefix[h] = left;
                    app.MoveButton(h, rect, left);
                    left += Rect(h).Width;
                }
                Pump(50);
                Check(
                    startButton.Left == 210
                        && searchBox.Left == 258
                        && viewButton.Left == 602
                        && app.ReadPrefix(strip.Handle, rect, rect.Left + 440) == 440,
                    "Keep full search group together after move"
                );
                app.RestoreButtons();
                Pump(50);
                Check(
                    startButton.Left == 0 && searchBox.Left == 48 && viewButton.Left == 392,
                    "Restore native search group"
                );
                Check(
                    PrefixMode("SearchPane", "", 330, 40) == 1
                        && PrefixMode("Windows.UI.Input.InputSite.WindowClass", "", 330, 40) == 1,
                    "Wide search hosts"
                );
                Check(
                    PrefixMode("TrayButton", "Поиск", 48, 40) == 0
                        && PrefixMode("TrayButton", "Поиск", 344, 40) == 1
                        && PrefixMode("TrayButton", "Task View", 48, 40) == 2
                        && PrefixMode("TrayButton", "Cortana", 48, 40) == 0,
                    "Keep small search and unrelated buttons"
                );
                searchBox.Text = "Поиск";
                viewButton.Text = "Представление задач";
                int compactWidth = app.CompactPrefix(prefix, 40);
                Check(
                    compactWidth == 96
                        && app.wideSearch == searchBox.Handle
                        && app.collapsed.Contains(viewButton.Handle),
                    "Compact search and hide Task View"
                );
                app.locationHook = new IntPtr(1);
                app.PinGroup(strip.Handle, 210, compactWidth, 1200);
                app.locationHook = zero;
                foreach (var button in app.pinnedPrefix)
                    app.MoveButton(button.Key, rect, button.Value);
                Pump(50);
                Check(
                    startButton.Left == 210
                        && app.glassX == 258
                        && app.listX == 306
                        && viewButton.Right <= 0
                        && searchBox.Right <= 0,
                    "Magnifier slot, no Task View gap"
                );
                app.current = strip.Handle;
                app.SyncPrefixMasks();
                searchBox.Left = 48;
                viewButton.Left = 392;
                startButton.Left = 0;
                Pump(30);
                app.listParent = zero;
                app.AlignGroup();
                Pump(45);
                Check(
                    startButton.Left == 210 && searchBox.Right <= 0,
                    "Repin Start and search after Explorer reorder"
                );
                var probe = CreateRectRgn(0, 0, 0, 0);
                try
                {
                    Check(
                        GetWindowRgn(searchBox.Handle, probe) == 1
                            && GetWindowRgn(viewButton.Handle, probe) == 1,
                        "Start cannot expose repositioned controls"
                    );
                    SetWindowRgn(searchBox.Handle, zero, true);
                    app.SyncPrefixMasks();
                    Check(
                        GetWindowRgn(searchBox.Handle, probe) == 1,
                        "Reapply search mask when Explorer clears it"
                    );
                    foreach (var h in new System.Collections.Generic.List<IntPtr>(app.prefixRegions.Keys))
                        app.ReleasePrefixMask(h);
                    Check(
                        GetWindowRgn(searchBox.Handle, probe) == 0
                            && GetWindowRgn(viewButton.Handle, probe) == 0,
                        "Remove masks on exit"
                    );
                }
                finally
                {
                    DeleteObject(probe);
                }
                using (var glass = new TraySurface(true, true))
                {
                    glass.Place(
                        new Rectangle(rect.Left + 265, rect.Top + 3, 34, 34),
                        strip.Handle,
                        Color.FromArgb(21, 46, 53),
                        100,
                        false
                    );
                    Pump(50);
                    Snap(glass, "search");
                    Check(
                        glass.Visible && glass.AccessibleName == "Поиск Windows" && glass.Width == 34,
                        "Search control rendered"
                    );
                }
                app.RestoreButtons();
                Pump(50);
                Check(
                    startButton.Left == 0 && searchBox.Left == 48 && viewButton.Left == 392,
                    "Restore wide field and Task View on exit"
                );
                app.pinnedPrefix.Clear();
                app.prefixButtons.Clear();
            }
            app.showVPN = app.showZap = app.groupTray = app.background = app.folderMode = true;
            app.iconScale = 100;
            app.folderScale = 100;
            app.cols = 4;
            app.alpha = 88;
            app.background = false;
            using (
                var sim = new Form
                {
                    StartPosition = FormStartPosition.Manual,
                    FormBorderStyle = FormBorderStyle.None,
                    Bounds = Screen.PrimaryScreen.Bounds,
                    Opacity = .01,
                    ShowInTaskbar = false,
                    TopMost = true,
                }
            )
            using (app.quick = new QuickLinks(app))
            {
                app.current = Child(zero, "Shell_TrayWnd");
                sim.Show();
                var area = Screen.PrimaryScreen.Bounds;
                var bar = new Rectangle(area.Left, area.Bottom - 40, area.Width, 40);
                app.fullScreen = app.CoversScreen(sim.Handle);
                app.PlaceQuick(bar, area.Left + 450);
                Check(app.fullScreen && !app.quick.Visible, "Hide quick links over game");
                var list = DesktopList();
                var root = list == zero ? Child(zero, "Progman") : GetAncestor(list, 2);
                app.fullScreen = app.CoversScreen(root);
                app.PlaceQuick(bar, area.Left + 450);
                Check(
                    root != zero && !app.fullScreen && app.quick.Visible,
                    "Restore both buttons on actual desktop after game"
                );
                int workers = 0;
                bool classified = true;
                for (
                    var worker = Child(zero, "WorkerW");
                    worker != zero;
                    worker = FindWindowEx(zero, worker, "WorkerW", null)
                )
                {
                    workers++;
                    if (app.CoversScreen(worker))
                        classified = false;
                }
                Check(
                    classified && !app.CoversScreen(Child(zero, "Progman")),
                    "Recognize Progman and all WorkerW windows: " + workers
                );
                using (
                    var normal = new Form
                    {
                        StartPosition = FormStartPosition.Manual,
                        Bounds = Screen.PrimaryScreen.WorkingArea,
                        Opacity = .01,
                        ShowInTaskbar = false,
                    }
                )
                {
                    normal.Show();
                    normal.WindowState = FormWindowState.Maximized;
                    Pump(80);
                    app.fullScreen = app.CoversScreen(normal.Handle);
                    app.PlaceQuick(bar, area.Left + 450);
                    Check(
                        !app.fullScreen && app.quick.Visible,
                        "VPN and Zapret stay visible for maximized windows"
                    );
                    app.PlaceQuick(bar, area.Left + 20);
                    Check(
                        app.quick.Visible && area.Contains(app.quick.Bounds),
                        "Crowded taskbar keeps both actions"
                    );
                    normal.Close();
                }
                app.fullScreen = false;
                app.PlaceQuick(bar, area.Left + 450);
                Pump(45);
                Check(
                    app.quick.Visible && bar.Contains(app.quick.Bounds),
                    "Restore quick links with taskbar"
                );
                using (
                    var edge = new Form
                    {
                        FormBorderStyle = FormBorderStyle.None,
                        StartPosition = FormStartPosition.Manual,
                        Bounds = bar,
                    }
                )
                {
                    var original = app.current;
                    var prior = app.paused;
                    app.current = edge.Handle;
                    app.paused = true;
                    app.autoHideBar = true;
                    int y = app.quick.Top;
                    app.FollowBar();
                    edge.Top = bar.Top + 38;
                    app.FollowBar();
                    Check(!app.quick.Visible, "Hidden slide");
                    edge.Top = bar.Top + 21;
                    app.FollowBar();
                    Check(app.quick.Visible && app.quick.Top == y + 21, "Partial slide reveal");
                    edge.Top = bar.Top + 30;
                    app.FollowBar();
                    edge.Top = bar.Top;
                    app.FollowBar();
                    Check(app.quick.Top == y, "Slide reversal without drift");
                    app.current = original;
                    app.paused = prior;
                    app.autoHideBar = false;
                }
                app.shellOpen = true;
                var hit = app.quick.PointToScreen(new Point(20, 20));
                app.focus = sim.Handle;
                Check(app.QuickUnderShell(hit), "Quick button hit through Start surface");
                ClickTest(app.quick, 20, 20);
                ClickTest(app.quick, app.quick.Width / 2, 20);
                ClickTest(app.quick, app.quick.Width - 20, 20);
                Pump(50);
                Check(
                    app.quick.vpnPresses == 1 && app.quick.zapPresses == 1 && app.quick.toolPresses == 1,
                    "Exactly one action per quick button"
                );
                app.shellOpen = false;
                app.fullScreen = true;
                app.PlaceQuick(bar, area.Left + 450);
                Check(!app.quick.Visible, "Hide on return to game");
                app.fullScreen = false;
                using (var strip = new Panel { Bounds = new Rectangle(0, 0, 180, 40) })
                {
                    sim.Controls.Add(strip);
                    app.current = sim.Handle;
                    app.folded = false;
                    app.ClipTray(strip.Handle, 20, 40, 180, 178);
                    Check(app.clipped == strip.Handle, "Tray animation clips partial width");
                    app.UpdateOverflow(true);
                    var region = CreateRectRgn(0, 0, 0, 0);
                    try
                    {
                        Check(
                            app.clipped == zero && GetWindowRgn(strip.Handle, region) == 0,
                            "Overflow restores native icons"
                        );
                    }
                    finally
                    {
                        DeleteObject(region);
                    }
                    app.UpdateOverflow(false);
                    Check(app.trayRefresh > 0 && !app.overflowOpen, "Redraw on overflow close");
                    app.current = Child(zero, "Shell_TrayWnd");
                }
                sim.Close();
            }
            var here = new LinkSpot { path = Directory.GetCurrentDirectory() };
            var other = new LinkSpot { path = Directory.GetParent(here.path).FullName };
            Point pt = new Point(650, 380);
            uint stamp = unchecked((uint)Environment.TickCount);
            bool repeat = true;
            var reopen = Stopwatch.StartNew();
            for (int j = 0; j < 12; j++)
            {
                var spot = j < 8 || j % 2 == 0 ? here : other;
                repeat &= !app.FolderButton(true, pt, spot, stamp, Keys.None);
                repeat &= !app.FolderButton(false, pt, spot, stamp + 12, Keys.None);
                repeat &= app.FolderButton(true, pt, spot, stamp + 55, Keys.None);
                repeat &= app.FolderButton(false, pt, spot, stamp + 68, Keys.None);
                Pump(20);
                repeat &=
                    app.folder != null
                    && app.folder.Visible
                    && !app.folder.IsDisposed
                    && !app.folder.InvokeRequired;
                if (app.folder != null)
                    app.folder.Close();
                repeat &= app.folder == null;
                stamp += 120;
            }
            Check(repeat, "12 rapid reopen cycles, same and alternating folders");
            Console.WriteLine(
                "Reopen total including 12 x 20ms waits: " + reopen.ElapsedMilliseconds + " ms"
            );
            app.FolderButton(true, pt, here, stamp, Keys.None);
            app.FolderButton(false, pt, here, stamp + 12, Keys.None);
            Check(
                !app.FolderButton(true, pt, other, stamp + 70, Keys.None),
                "Different folders do not form a double click"
            );
            Check(!app.FolderButton(true, pt, other, stamp + 100, Keys.Control), "Preserve Ctrl selection");
            app.desktop = DesktopList();
            if (app.desktop != zero)
            {
                var scanField = typeof(Island).GetField(
                    "scan",
                    BindingFlags.NonPublic | BindingFlags.Instance
                );
                scanField.SetValue(app, new Stopwatch());
                app.RefreshFolders();
                for (int wait = 0; wait < 100 && app.readingDesktop; wait++)
                    Pump(20);
                Check(!app.readingDesktop && app.scan.IsRunning, "Background desktop refresh");
                Console.WriteLine("Desktop folder count: " + app.spots.Count);
            }
            app.folderDispatch.Dispose();
            app.background = true;
            app.toolsHub = new ToolsHub();
            app.toolsHub.Init(app);
            app.music = new Music(app);
            app.monitor = new PerfIsland(app);
            var p = app.music;
            var m = app.monitor;
            try
            {
                Pump(130);
                Check(p.theme == 3 && m.theme == 2, "Legacy palette migration");
                ClickTest(p, 94, 93);
                ClickTest(p, 259, 93);
                Check(
                    p.shuffle
                        && p.repeatOne
                        && app.Read("PlayerShuffle", 0, 0, 1) == 1
                        && app.Read("PlayerRepeatOne", 0, 0, 1) == 1,
                    "Shuffle and repeat controls"
                );
                Snap(p, "expanded");
                ClickTest(p, 94, 93);
                ClickTest(p, 259, 93);
                Check(!p.shuffle && !p.repeatOne, "Disable modes independently");
                p.TestQueue(
                    new[]
                    {
                        "Север.wav",
                        "Утро.wav",
                        "Прогулка.wav",
                        "Тишина.wav",
                        "Рассвет.wav",
                        "Дождь.wav",
                        "Полдень.wav",
                        "Закат.wav",
                    }
                );
                ClickTest(p, 177, 159);
                Pump(50);
                Check(p.Height == 341, "Expand local queue");
                ClickTest(p, 341, 310);
                Pump(30);
                Check(p.TestOffset == 3, "Scroll to last track");
                p.compact = true;
                p.Apply();
                Snap(p, "queue");
                ClickTest(p, 177, 73);
                Check(p.Height == 100, "Fold queue in compact mode");
                Snap(p, "queueClosed");
                ClickTest(p, 321, 78);
                Check(p.Height == 255, "Reopen list using chevron");
                p.compact = false;
                p.TestQueue(new string[0]);
                using (var b = new Bitmap(140, 90))
                using (var buf = new MemoryStream())
                {
                    using (var g = Graphics.FromImage(b))
                        g.Clear(Color.Coral);
                    b.Save(buf, System.Drawing.Imaging.ImageFormat.Png);
                    var bridge = (MediaBridge)
                        typeof(Music)
                            .GetField("bridge", BindingFlags.NonPublic | BindingFlags.Instance)
                            .GetValue(p);
                    bridge.Current.artwork = buf.ToArray();
                    p.source = 1;
                    using (var shot = new Bitmap(p.Width, p.Height))
                    {
                        p.DrawToBitmap(shot, p.ClientRectangle);
                        Check(shot.GetPixel(33, 32).ToArgb() == Color.Coral.ToArgb(), "Media artwork");
                    }
                    p.source = 0;
                }
                ClickTest(p, 169, 126);
                Check(p.volume == 50, "Volume 50%");
                ClickTest(p, 48, 126);
                Check(p.volume == 0, "Volume 0%");
                ClickTest(p, 290, 126);
                Check(p.volume == 100, "Volume 100%");
                ClickTest(p, 332, 32);
                Pump(330);
                Check(p.compact && p.Height == 64, "Fold player");
                Snap(p, "compact");
                ClickTest(p, 332, 32);
                Pump(105);
                Check(p.Height > 64 && p.Height < 150, "Intermediate frame");
                Snap(p, "mid");
                Pump(240);
                Check(!p.compact && p.Height == 150, "Expand player");
                ClickTest(p, 332, 32);
                Pump(50);
                ClickTest(p, 332, 32);
                Pump(310);
                Check(!p.compact && p.Height == 150, "Reverse animation");
                var before = m.Bounds;
                ClickTest(m, 12, m.Height / 2);
                Pump(100);
                Check(
                    m.bubble
                        && m.Top == m.side.Top
                        && Math.Abs(m.Left + m.side.Right - before.Left - before.Right) <= 1,
                    "Left fold and centered pair"
                );
                Check(
                    m.side.Visible && m.side.Size == m.Size && !m.Bounds.IntersectsWith(m.side.Bounds),
                    "FPS bubble"
                );
                typeof(GameInfo)
                    .GetField("fps", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(m.side, 144);
                Snap(m, "mainRing");
                Snap(m.side, "fpsRing");
                m.side.enabled = false;
                m.Apply();
                Check(!m.side.Visible, "Hide FPS");
                m.side.enabled = true;
                m.Apply();
                foreach (int n in new[] { minScale, maxScale })
                {
                    p.scale = n;
                    p.Apply();
                    m.scale = n;
                    m.Apply();
                    Check(
                        m.Size == m.side.Size && Screen.FromControl(m).WorkingArea.Contains(m.side.Bounds),
                        "Linked size " + n
                    );
                    Snap(p, "player" + n);
                    using (
                        var f = new FolderPopup(
                            Directory.GetCurrentDirectory(),
                            new Point(690, 400),
                            4,
                            0,
                            1,
                            n
                        )
                    )
                    {
                        f.Show();
                        Pump(25);
                        Check(
                            Rect(f.Handle).Size == f.Size && f.Height >= 94 + 56 + 32 * n / 100,
                            "Native folder bounds during opening " + n
                        );
                        Pump(395);
                        Check(f.Width == (56 + 32 * n / 100) * 4 + 22, "Folder size " + n);
                        for (int wait = 0; wait < 100 && !f.IconsReady; wait++)
                            Pump(20);
                        Check(f.IconsReady, "Loaded shell icons " + n);
                        Snap(f, "folder" + n);
                        f.Close();
                    }
                }
                for (int i = 0; i < 13; i++)
                    File.WriteAllText("grid-test-" + i + ".txt", "");
                foreach (var screen in Screen.AllScreens)
                {
                    var ar = screen.WorkingArea;
                    using (
                        var f = new FolderPopup(
                            Directory.GetCurrentDirectory(),
                            new Point(ar.Right - 1, ar.Bottom - 1),
                            6,
                            0
                        )
                    )
                    {
                        f.Show();
                        Pump(210);
                        f.TestTurn(1);
                        f.TestTurn(-1);
                        for (int wait = 0; wait < 100 && !f.IconsReady; wait++)
                            Pump(20);
                        Check(f.IconsReady, "Icons after quick page switch " + ar.Location);
                        Check(
                            ar.Contains(Rect(f.Handle)) && Rect(f.Handle).Size == new Size(550, 358),
                            "6-column grid at " + ar.Location
                        );
                        f.Close();
                    }
                }
                m.Fold();
                Check(!m.bubble && m.side.Width > m.side.Height, "Return from ring");
                m.Hide();
                Pump(710);
                m.UpdateFrame();
                Check(m.Visible, "Restore hidden meter");
                p.scale = m.scale = 100;
                p.Apply();
                m.Apply();
                ClickTest(m, m.Width - 12, m.Height / 2);
                Check(m.locked, "Lock on right");
                Snap(m, "locked");
                m.locked = false;
                m.Apply();
                using (var form = new Home(app, 0))
                {
                    form.Show();
                    Pump(100);
                    ClickTest(form, 360, 310);
                    Pump(80);
                    Check(
                        app.autoHideBar && app.Read("HideTaskbar", 0, 0, 1) == 1,
                        "Hide taskbar and persist"
                    );
                    ClickTest(form, 360, 310);
                    Pump(80);
                    Check(
                        !app.autoHideBar && app.Read("HideTaskbar", 1, 0, 1) == 0,
                        "Pin taskbar and persist"
                    );
                    int paints = 0;
                    form.Invalidated += delegate(object sender, InvalidateEventArgs ev)
                    {
                        if (ev.InvalidRect.Width >= 800)
                            paints++;
                    };
                    var elapsed = Stopwatch.StartNew();
                    for (int i = 0; i < 120; i++)
                    {
                        SendMessageTimeout(
                            form.Handle,
                            0x200,
                            zero,
                            new IntPtr((220 << 16) + 260 + i),
                            2,
                            500,
                            out pointResult
                        );
                        form.Update();
                    }
                    Console.WriteLine(
                        "Hover test: {0} full invalidations, {1} ms",
                        paints,
                        elapsed.ElapsedMilliseconds
                    );
                    Check(paints <= 3, "Stable hover repaint count");
                    form.Hide();
                    Pump(60);
                    var timer = (System.Windows.Forms.Timer)
                        typeof(Home)
                            .GetField("frames", BindingFlags.NonPublic | BindingFlags.Instance)
                            .GetValue(form);
                    Check(!timer.Enabled, "Idle settings timer stopped");
                    form.Show();
                    Pump(70);
                    var find = typeof(Home).GetMethod("Find", BindingFlags.NonPublic | BindingFlags.Instance);
                    bool inert = true;
                    for (int x = 245; x < 786; x += 6)
                        inert &= find.Invoke(form, new object[] { new Point(x, 135) }) == null;
                    Check(inert, "Taskbar preview has no actions");
                    Check(form.Text == "All in Windows · WinTool", "Windows mode on startup");
                    Snap(form, "windows");
                    var oldClient = app.happ;
                    app.happ = "v2rayN.exe";
                    form.SelectTab(2);
                    Pump(320);
                    Snap(form, "externalvpn");
                    Check(ClientId("INCY.exe") == 3 && ClientId("IncyVPN.exe") == 3, "Incy client");
                    app.happ = oldClient;
                    form.SelectTab(6);
                    Pump(260);
                    Snap(form, "utilities");
                    bool styled = false;
                    form.BeginInvoke(
                        (Action)
                            delegate
                            {
                                foreach (Form dialog in Application.OpenForms)
                                    if (dialog.Modal && dialog.Owner == form)
                                    {
                                        foreach (Control c in dialog.Controls)
                                            if (c is OpacityRail)
                                                ((OpacityRail)c).Value = 81;
                                        Snap(dialog, "appearance");
                                        styled = true;
                                        dialog.DialogResult = DialogResult.OK;
                                        return;
                                    }
                            }
                    );
                    ClickTest(form, 588, 117);
                    Pump(60);
                    Check(
                        styled
                            && ToolInt("ВремяOpacity", 0) == 81
                            && ToolInt("Заметки и задачиOpacity", 0) == 0,
                        "Independent utility appearance"
                    );
                    var combo = new HotkeyChord(new[] { Keys.B, Keys.A, Keys.A });
                    Check(
                        combo.Serialized == "65,66" && HotkeyChord.Parse(combo.Serialized).Name == combo.Name,
                        "Unordered chord round trip"
                    );
                    Check(
                        HotkeyChord.Parse("999") == null && HotkeyChord.Parse("").keys.Length == 0,
                        "Invalid and cleared bindings"
                    );
                    var tracker = new ChordTracker();
                    var shortcuts = new[] { HotkeyChord.FromLegacy(Keys.A), combo };
                    var activeKeys = new[] { true, true };
                    var sampleKeys = new System.Collections.Generic.HashSet<Keys> { Keys.A };
                    Check(
                        ReferenceEquals(HotkeyChord.ReadDown(new Keys[0], sampleKeys), sampleKeys)
                            && sampleKeys.Count == 0,
                        "Key polling clears and reuses the buffer"
                    );
                    var graph = new MeterHistory();
                    PointF[] curve,
                        fill;
                    for (int n = 0; n < 40; n++)
                        graph.Add(new double[] { n });
                    Check(
                        graph.Plot(0, 0, 350, 100, 100, out curve, out fill) == 36
                            && curve[0] == new PointF(0, 96)
                            && curve[35] == new PointF(350, 61)
                            && fill[37] == new PointF(0, 100),
                        "Graph wraps at 36 samples and closes the area"
                    );
                    var firstCurve = curve;
                    graph.Plot(0, 0, 350, 100, 100, out curve, out fill);
                    Check(ReferenceEquals(firstCurve, curve), "Graph reuses line storage");
                    graph.Add(new double[] { -1 });
                    graph.Add(new double[] { 50 });
                    Check(
                        graph.Plot(0, 0, 350, 100, 100, out curve, out fill) == 1 && curve == null,
                        "Missing readings break the graph"
                    );
                    graph.Clear();
                    Check(graph.Plot(0, 0, 350, 100, 100, out curve, out fill) == 0, "Graph resets");
                    var downKeys = new System.Collections.Generic.HashSet<Keys> { Keys.A };
                    Check(
                        tracker.Sample(shortcuts, activeKeys, downKeys) == -1,
                        "Wait for overlapping chord"
                    );
                    downKeys.Add(Keys.B);
                    Check(tracker.Sample(shortcuts, activeKeys, downKeys) == -1, "No repeat while held");
                    downKeys.Remove(Keys.B);
                    Check(
                        tracker.Sample(shortcuts, activeKeys, downKeys) == 1
                            && tracker.Sample(shortcuts, activeKeys, downKeys) == -1,
                        "Long chord wins once"
                    );
                    app.toolsHub.Enable(true);
                    form.BeginInvoke(
                        (Action)
                            delegate
                            {
                                foreach (Form dialog in Application.OpenForms)
                                    if (dialog is BindingEditor)
                                    {
                                        ((BindingEditor)dialog).SetDraft(combo);
                                        PressWidget(dialog, "Сохранить");
                                        return;
                                    }
                            }
                    );
                    ClickTest(form, 640, 426);
                    Pump(40);
                    using (var bindingKey = Registry.CurrentUser.OpenSubKey(prefs))
                        Check(
                            (string)bindingKey.GetValue("BindChord0") == "65,66" && !app.toolsHub.native[0],
                            "Multi-key binding saved"
                        );
                    app.toolsHub.Suspend();
                    app.toolsHub.SetBinding(0, HotkeyChord.Default(0));
                    app.toolsHub.Enable(true);
                    Check(app.toolsHub.native[0], "Default shortcut registered again");
                    app.toolsHub.Enable(false);
                    var keyPanel = (KeysPanel)app.toolsHub.windows[2];
                    Check(
                        keyPanel.UpdateKey(1, true)
                            && !keyPanel.UpdateKey(1, true)
                            && keyPanel.UpdateKey(1, false),
                        "Count one press per hold"
                    );

                    for (int i = 0; i < 3; i++)
                    {
                        ClickTest(form, 690, 115 + 60 * i);
                        Pump(100);
                        Check(app.toolsHub.windows[i].Visible, "Tool opens " + i);
                        Snap(app.toolsHub.windows[i], "tool" + i);
                        ClickTest(form, 690, 115 + 60 * i);
                        Pump(50);
                        Check(!app.toolsHub.windows[i].Visible, "Tool hides " + i);
                    }
                    keyPanel.Show();
                    Pump(60);
                    Snap(keyPanel, "keyboard");
                    TestDialog(
                        keyPanel,
                        "⚙",
                        delegate(Form editor)
                        {
                            PressWidget(editor, "Z");
                            PressWidget(editor, "V");
                            Snap(editor, "keysettings");
                            PressWidget(editor, "Сохранить");
                        }
                    );
                    Check(
                        !keyPanel.UpdateKey(13, true) && keyPanel.UpdateKey(14, true),
                        "Key selection is respected"
                    );
                    PressWidget(keyPanel, "▴");
                    Check(!keyPanel.UpdateKey(15, true), "Folded keys do not count");
                    PressWidget(keyPanel, "▾");
                    keyPanel.Hide();
                    using (var again = new KeysPanel())
                        Check(!again.UpdateKey(16, true), "Hidden keys persist");
                    var clock = app.toolsHub.windows[0];
                    clock.Show();
                    Action<string> press = delegate(string name)
                    {
                        foreach (Control c in clock.Controls)
                            if (c is Button && c.Text == name)
                            {
                                ((Button)c).PerformClick();
                                return;
                            }
                        throw new Exception(name);
                    };
                    press("Секундомер");
                    press("Старт");
                    Pump(240);
                    press("Пауза");
                    var watches = (Stopwatch[])
                        typeof(TimePanel)
                            .GetField("watches", BindingFlags.NonPublic | BindingFlags.Instance)
                            .GetValue(clock);
                    Check(
                        !watches[2].IsRunning && watches[2].ElapsedMilliseconds >= 200,
                        "Stopwatch start and pause"
                    );
                    press("Сброс");
                    press("Таймер");
                    Pump(60);
                    Snap(clock, "minutes");
                    press("+");
                    Check(ToolInt("TimerMinutes", 0) == 6, "Adjust minutes");
                    press("−");
                    press("↘");
                    Pump(60);
                    Snap(clock, "small-time");
                    press("\uE785");
                    using (var savedClock = new TimePanel())
                        Check(
                            savedClock.Width == 296 && savedClock.title.Cursor == Cursors.Default,
                            "Widget size and lock persist"
                        );
                    press("\uE72E");
                    press("↗");
                    press("1×");
                    press("▴");
                    Pump(50);
                    Check(clock.Height == 39, "Utility collapses");
                    press("▾");
                    Check(clock.Height == 186, "Utility restores");
                    press("Старт");
                    Pump(130);
                    press("Пауза");
                    press("Сброс");
                    Check(
                        watches[1].ElapsedTicks == 0 && watches[2].ElapsedTicks == 0,
                        "Timer and stopwatch reset independently"
                    );
                    clock.Hide();
                    using (var sampleNotes = new NotesPanel())
                    {
                        sampleNotes.Show();
                        PressWidget(sampleNotes, "Чек-лист");
                        sampleNotes.Controls["name"].Text = "Проверить снаряжение";
                        PressWidget(sampleNotes, "Добавить");
                        sampleNotes.Controls["name"].Text = "Собрать аптечку";
                        PressWidget(sampleNotes, "Добавить");
                        var todo = (ListBox)sampleNotes.Controls["tasks"];
                        ClickTest(todo, 24, 21);
                        Check(((NotesPanel.Item)todo.Items[0]).done, "Click task island");
                        Pump(250);
                        Snap(sampleNotes, "checklist");
                        PressWidget(sampleNotes, "Бартер");
                        var inputName = sampleNotes.Controls["name"];
                        inputName.Text = "Папоротник";
                        sampleNotes.Controls["goal"].Text = "800";
                        PressWidget(sampleNotes, "Добавить");
                        sampleNotes.Controls["amount"].Text = "124";
                        PressWidget(sampleNotes, "+");
                        PressWidget(sampleNotes, "Закрепить");
                        var trade = (NotesPanel.Item)((ListBox)sampleNotes.Controls["barter"]).Items[0];
                        sampleNotes.Controls["discount"].Text = "15";
                        Check(
                            trade.Target(15) == 680 && trade.Target(0) == 800 && trade.count == 124,
                            "Discount and original quantity"
                        );
                        sampleNotes.Controls["amount"].Text = "24";
                        PressWidget(sampleNotes, "−");
                        Check(trade.count == 100, "Subtract typed quantity");
                        inputName.Text = "Провода";
                        sampleNotes.Controls["goal"].Text = "7";
                        PressWidget(sampleNotes, "Добавить");
                        Pump(240);
                        Snap(sampleNotes, "barter");
                        foreach (Control c in sampleNotes.Controls)
                            if (c is TextBox && ((TextBox)c).Multiline)
                                c.Text = "Проверка";
                    }
                    using (var savedNotes = new NotesPanel())
                    {
                        var trade = (NotesPanel.Item)((ListBox)savedNotes.Controls["barter"]).Items[0];
                        Check(
                            trade.pinned
                                && trade.count == 100
                                && trade.total == 800
                                && savedNotes.Controls["discount"].Text == "15",
                            "Barter progress and discount restored"
                        );
                        Check(
                            ((NotesPanel.Item)((ListBox)savedNotes.Controls["tasks"]).Items[0]).done,
                            "Checked task restored"
                        );
                        foreach (Control c in savedNotes.Controls)
                            if (c is TextBox && ((TextBox)c).Multiline)
                                Check(c.Text == "Проверка", "Memo restored");
                    }
                    Check(
                        AreaPicker.Box(new Point(120, 80), new Point(-1, 20), new Rectangle(0, 0, 150, 90))
                            == new Rectangle(0, 20, 120, 60),
                        "Area selection reverse and clip"
                    );
                    form.SelectTab(0);
                    Pump(260);
                    ClickTest(form, 40, 42);
                    Pump(205);
                    Snap(form, "transition");
                    Pump(490);
                    Snap(form, "game");
                    Check(
                        form.Text == "All in Windows · GameTool" && !timer.Enabled,
                        "GameTool and suspended WinTool frames"
                    );
                    var games = typeof(Home).GetField(
                        "gamesSelected",
                        BindingFlags.NonPublic | BindingFlags.Instance
                    );
                    Check(!(bool)games.GetValue(form), "Utilities selected by default");
                    ClickTest(form, 640, 145);
                    Pump(70);
                    Snap(form, "game-list");
                    var openCard = typeof(Home).GetField(
                        "openCard",
                        BindingFlags.NonPublic | BindingFlags.Instance
                    );
                    var pulse = (System.Windows.Forms.Timer)
                        typeof(Home)
                            .GetField("demoPulse", BindingFlags.NonPublic | BindingFlags.Instance)
                            .GetValue(form);
                    Check(
                        (bool)games.GetValue(form) && (int)openCard.GetValue(form) == -1,
                        "Game cards start collapsed"
                    );
                    ClickTest(form, 645, 268);
                    Pump(70);
                    Check(
                        app.raidMap == null && (int)openCard.GetValue(form) == 0,
                        "Map is inside expanded Tarkov card"
                    );
                    ClickTest(form, 703, 354);
                    Pump(150);
                    var overlay = app.raidMap;
                    Check(
                        overlay != null
                            && overlay.Visible
                            && overlay.TopMost
                            && overlay.FormBorderStyle == FormBorderStyle.None
                            && !overlay.ShowInTaskbar,
                        "Tarkov opens a separate topmost mini-map"
                    );
                    Snap(overlay, "raidmap");
                    overlay.TestControls();
                    overlay.ShowSighting(4);
                    Pump(60);
                    Check(overlay.Text.Contains("Маяк"), "Goon report navigates to Lighthouse");
                    overlay.Dispose();

                    Pump(60);
                    Check((int)openCard.GetValue(form) == 0, "Tarkov opens");
                    ClickTest(form, 606, 353);
                    Pump(50);
                    ClickTest(form, 376, 355);
                    Pump(80);
                    Check(pulse.Enabled, "Demo stopwatch starts");
                    var demoGames = (Array)
                        typeof(Home)
                            .GetField("cards", BindingFlags.NonPublic | BindingFlags.Instance)
                            .GetValue(form);
                    var counter = demoGames.GetValue(0).GetType().GetField("Count");
                    Check((int)counter.GetValue(demoGames.GetValue(0)) == 1, "Tarkov counter increments");
                    Snap(form, "game-demo");
                    ClickTest(form, 376, 355);
                    Pump(40);
                    Check(!pulse.Enabled, "Demo stopwatch pauses");
                    ClickTest(form, 445, 355);
                    Pump(50);
                    ClickTest(form, 464, 448);
                    Pump(60);
                    Check((int)openCard.GetValue(form) == 1, "Stalcraft replaces Tarkov");
                    Check(
                        (int)counter.GetValue(demoGames.GetValue(1)) == 0,
                        "Stalcraft has a separate counter"
                    );
                    ClickTest(form, 514, 455);
                    Pump(50);
                    Check(
                        (int)counter.GetValue(demoGames.GetValue(1)) == 0
                            && (int)counter.GetValue(demoGames.GetValue(0)) == 1,
                        "Counters stay independent and non-negative"
                    );
                    Snap(form, "game-stalcraft");
                    ClickTest(form, 702, 455);
                    Pump(180);
                    Check(app.scBuild != null && app.scBuild.Visible, "Stalcraft calculator opens");
                    app.scBuild.Verify();
                    app.scBuild.Close();
                    Check(demoGames.Length == 2, "Only Tarkov and Stalcraft");
                    Check(
                        find.Invoke(form, new object[] { new Point(703, 423) }) == null,
                        "No Stalcraft minimap button"
                    );
                    ClickTest(form, 464, 350);
                    Pump(60);
                    Check((int)openCard.GetValue(form) == -1, "Game collapses on second click");
                    ClickTest(form, 360, 145);
                    Pump(70);
                    Check(!(bool)games.GetValue(form), "Utilities tab remains selectable");
                    foreach (int y in new[] { 260, 349, 438, 527 })
                        Check(
                            find.Invoke(form, new object[] { new Point(700, y) }) == null,
                            "No hidden utility action at " + y
                        );
                    ClickTest(form, 41, 43);
                    Pump(670);
                    Check(form.Text == "All in Windows · WinTool", "Sword returns to WinTool");
                    form.SelectTab(4);
                    Pump(240);
                    ClickTest(form, 41, 43);
                    Pump(140);
                    ClickTest(form, 41, 43);
                    Pump(650);
                    var current = typeof(Home).GetField(
                        "tab",
                        BindingFlags.NonPublic | BindingFlags.Instance
                    );
                    Check(
                        form.Text == "All in Windows · WinTool" && (int)current.GetValue(form) == 4,
                        "Reverse keeps folder settings tab"
                    );
                    var reduce = typeof(Home).GetField(
                        "reduced",
                        BindingFlags.NonPublic | BindingFlags.Instance
                    );
                    reduce.SetValue(form, true);
                    ClickTest(form, 41, 43);
                    Pump(50);
                    Check(form.Text == "All in Windows · GameTool", "Reduced motion switches immediately");
                    ClickTest(form, 83, 550);
                    Pump(50);
                    reduce.SetValue(form, false);
                    Check(
                        form.Text == "All in Windows · WinTool" && (int)current.GetValue(form) == 4,
                        "Back to previous tab"
                    );
                    ClickTest(form, 41, 43);
                    Pump(100);
                    form.SelectTab(0);
                    Pump(310);
                    Check(
                        form.Text == "All in Windows · WinTool" && (int)current.GetValue(form) == 0,
                        "Explicit WinTool navigation cancels mode transition"
                    );
                    var reports = QualityReport.Parse(
                        new[]
                        {
                            "general.bat : HTTP OK:  21, ERR:   3, UNSUP:  12, Ping OK:  14, Fail:   2",
                            "general b.bat : HTTP OK:  13, ERR:  11, UNSUP:  12, Ping OK:  15, Fail:   1",
                            "general c.bat : HTTP OK: 0, ERR: 3, UNSUP: 2, Ping OK: 1, Fail: 2",
                            "Best strategy: general.bat",
                        },
                        new[] { "general.bat", "general b.bat", "general c.bat" }
                    );
                    Check(
                        reports.scores["general.bat"] == 87
                            && reports.scores["general b.bat"] == 54
                            && reports.scores["general c.bat"] == 0
                            && reports.best == "general.bat",
                        "Flowseal HTTP quality and recommendation"
                    );
                    Check(
                        QualityReport
                            .Parse(new[] { "Best strategy: ..\\x.bat" }, new[] { "general.bat" })
                            .best == null,
                        "Reject unknown BAT"
                    );
                    Check(
                        MediaKind("Фото") == 2
                            && MediaKind("Music") == 1
                            && MediaKind("Видео") == 3
                            && MediaKind("Документы") == 0,
                        "Folder types"
                    );
                    var oldBounds = form.Bounds;
                    form.ClientSize = new Size(1110, 725);
                    Pump(90);
                    Snap(form, "wide");
                    ClickTest(form, 42, 45);
                    Pump(650);
                    Snap(form, "wide-game");
                    Check(form.Text == "All in Windows · GameTool", "Wide sidebar is anchored");
                    ClickTest(form, 709, 168);
                    Pump(70);
                    Check((bool)games.GetValue(form), "Wide games island follows display");
                    ClickTest(form, 42, 45);
                    Pump(650);
                    ClickTest(form, 1023, 45);
                    Pump(100);
                    Check(form.Bounds == Screen.FromControl(form).WorkingArea, "Maximize resizable settings");
                    ClickTest(
                        form,
                        form.Width - (int)(75 * Math.Min(form.Height / 622f, form.Width / 826f)),
                        (int)(38 * Math.Min(form.Height / 622f, form.Width / 826f))
                    );
                    Pump(100);
                    Check(form.ClientSize == new Size(1110, 725), "Restore settings size");
                    form.Bounds = oldBounds;
                    Pump(80);
                    var expand = typeof(Home).GetMethod(
                        "Expand",
                        BindingFlags.NonPublic | BindingFlags.Instance
                    );
                    expand.Invoke(form, new object[] { true });
                    Pump(90);
                    Check(form.Bounds == Screen.FromControl(form).Bounds, "Full screen bounds");
                    Snap(form, "full");
                    expand.Invoke(form, new object[] { true });
                    Pump(90);
                    Check(form.Bounds == oldBounds, "Leave full screen");
                    form.SelectTab(7);
                    Pump(260);
                    Snap(form, "app");
                    form.SelectTab(8);
                    Pump(320);
                    Snap(form, "project");
                    form.SelectTab(7);
                    Pump(300);
                    form.ClientSize = new Size(810, 900);
                    Pump(580);
                    Snap(form, "tall");
                    Check(
                        (int)
                            typeof(Home)
                                .GetField("navExtra", BindingFlags.NonPublic | BindingFlags.Instance)
                                .GetValue(form) > 220,
                        "Tall sidebar fills available height"
                    );
                    form.Bounds = oldBounds;
                    Pump(80);
                    form.SelectTab(4);
                    Pump(280);
                    Snap(form, "folders");
                    form.SelectTab(0);
                    Pump(280);
                    var newerVersion = new Version(
                        RunningVersion.Major,
                        RunningVersion.Minor,
                        RunningVersion.Build + 1
                    );
                    Check(
                        ReleaseVersion("v1.10.8") < RunningVersion
                            && ReleaseVersion(RunningVersion.ToString(3)) == RunningVersion
                            && ReleaseVersion("v" + newerVersion) > RunningVersion
                            && ReleaseVersion("v" + newerVersion + "-beta") == null,
                        "Numeric stable releases"
                    );
                    app.latest = ReleaseVersion("v" + newerVersion);
                    app.updateStatus = "Доступна версия " + newerVersion;
                    Check(app.Outdated, "Outdated label");
                    foreach (int i in new[] { 0, 1, 4, 6, 5 })
                    {
                        form.SelectTab(i);
                        Pump(290);
                        Snap(form, "settings" + i);
                        if (i == 1)
                        {
                            ClickTest(form, 704, 223);
                            Pump(60);
                            Check(form.AccessibleName.Contains("FPS"), "FPS page title");
                            Snap(form, "settings-fps");
                            ClickTest(form, 345, 469);
                            Pump(50);
                            Check(form.AccessibleName == "Мониторинг", "Return from FPS page");
                        }
                    }
                    ClickTest(form, 610, 483);
                    Check(p.volume == 50, "Volume in settings");
                    ClickTest(form, 310, 438);
                    Pump(215);
                    Snap(form, "palette");
                    ClickTest(form, 235, 72);
                    form.SelectTab(8);
                    Pump(320);
                    Snap(form, "about");
                    foreach (var dims in new[] { new Size(800, 512), Screen.FromControl(form).Bounds.Size })
                    {
                        form.ClientSize = dims;
                        Pump(80);
                        Snap(form, "about-" + dims.Width);
                        using (var shot = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(shot, form.ClientRectangle);
                            double z = Math.Min(form.Width / 826f, form.Height / 622f);
                            int cx = (int)(281 * z + (form.Width - 826 * z) / 2),
                                cy = (int)(129 * z + (form.Height - 622 * z) / 2);
                            int bright = 0;
                            for (int x = -10; x <= 10; x++)
                            for (int y = -10; y <= 10; y++)
                                if (shot.GetPixel(cx + x, cy + y).R > 210)
                                    bright++;
                            Check(bright > 35, "About logo inside tile " + dims.Width);
                        }
                    }
                    form.Bounds = oldBounds;
                    Pump(100);
                    ClickTest(form, 320, 359);
                    Check(
                        form.lastRepository == "https://github.com/Flowseal/zapret-discord-youtube",
                        "Zapret repository"
                    );
                    form.SelectTab(2);
                    Pump(310);
                    Snap(form, "vpn");
                    Check(ClientMessage("Happ.exe") == "VPN-клиент", "Neutral VPN errors");
                    form.Close();
                }
            }
            finally
            {
                app.toolsHub.Dispose();
                p.Dispose();
                m.Shutdown();
            }
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(prefs, false);
        }
    }
}

class Smoke
{
    [STAThread]
    static int Main()
    {
        try
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            if (Environment.GetEnvironmentVariable("AIW_CALCS_ONLY") == "1")
                Island.CheckOnlineBuilds();
            else if (Environment.GetEnvironmentVariable("AIW_BUILDS_ONLY") == "1")
                Island.CheckLocalBuilds();
            else
                Island.SmokeTest();
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return 1;
        }
    }
}
#endif
