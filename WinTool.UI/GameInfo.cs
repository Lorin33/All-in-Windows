using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using WinTool.Core;

partial class Island
{
    const string counterHash = "809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a";

    static bool ValidCounter(string path)
    {
        if (!File.Exists(path))
            return false;
        using (var file = File.OpenRead(path))
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return String.Equals(
                BitConverter.ToString(sha.ComputeHash(file)).Replace("-", ""),
                counterHash,
                StringComparison.OrdinalIgnoreCase
            );
    }

    static void ExtractResource(string resource, string path)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var src = typeof(Island).Assembly.GetManifestResourceStream("WinTool." + resource))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                src.CopyTo(output);
            if (resource == "Counter" && !ValidCounter(temp))
                throw new InvalidDataException();
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    static string FindCounter()
    {
        try
        {
#if WINTOOL_TEST
            string root = Directory.GetCurrentDirectory();
#else
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#endif
            string dir = Path.Combine(root, @"WinTool\PresentMon\2.6.1");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "PresentMon-2.6.1-x64.exe");
            if (!ValidCounter(file))
            {
                ExtractResource("License", Path.Combine(dir, "LICENSE.txt"));
                ExtractResource("Notices", Path.Combine(dir, "THIRD_PARTY.txt"));
                ExtractResource("Counter", file);
            }
            return ValidCounter(file) ? file : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    static readonly Lazy<string> counterPath = new Lazy<string>(FindCounter);
    static string presentMon
    {
        get { return counterPath.Value; }
    }

    // Each swap chain has its own cadence. A launcher or HUD may present first.
    // Run only on an explicit click. The Windows trace is scoped to this session.
    static void FrameReader(string token)
    {
        Guid id;
        if (!Guid.TryParseExact(token, "N", out id) || !File.Exists(presentMon))
            return;
        try
        {
            using (var shared = MemoryMappedFile.OpenExisting("ToolFrames" + token))
            using (var view = shared.CreateViewAccessor())
            using (var owner = Process.GetProcessById(view.ReadInt32(0)))
            using (var tcp = new TcpLatency())
            using (var proc = new Process())
            {
                view.Write(24, 1);
                if (
                    !String.Equals(
                        owner.MainModule.FileName,
                        Application.ExecutablePath,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    return;
                string session = "ToolFPS" + token;
                proc.StartInfo = new ProcessStartInfo(
                    presentMon,
                    "--session_name "
                        + session
                        + " --output_stdout --v1_metrics --no_track_input --no_track_gpu --no_console_stats"
                )
                {
                    WorkingDirectory = Path.GetDirectoryName(presentMon),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                var samples = new FrameSamples();
                int rows = 0;
                proc.OutputDataReceived += delegate(object o, DataReceivedEventArgs e)
                {
                    lock (samples)
                    {
                        samples.Add(e.Data);
                        if (e.Data != null)
                            rows++;
                    }
                };
                view.Write(24, 2);
                proc.Start();
                view.Write(24, 3);
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                try
                {
                    int cycle = 0,
                        empty = 0;
                    while (!proc.WaitForExit(200) && !owner.HasExited && view.ReadInt32(4) == 1)
                    {
                        uint foreground;
                        GetWindowThreadProcessId(GetForegroundWindow(), out foreground);
                        lock (samples)
                        {
                            if (samples.Focus(foreground))
                            {
                                cycle = empty = 0;
                                view.Write(8, 0);
                                view.Write(12, -1);
                                tcp.Dispose();
                            }
                            if (++cycle >= 5)
                            {
                                int value = samples.Take();
                                view.Write(20, rows);
                                try
                                {
                                    view.Write(
                                        12,
                                        tcp.Read(view.ReadInt32(16) == 3 && value > 0 ? foreground : 0)
                                    );
                                }
                                catch (Exception)
                                {
                                    view.Write(12, -1);
                                }
                                if (value > 0 || ++empty >= 2)
                                    view.Write(8, value);
                                if (value > 0)
                                    empty = 0;
                                cycle = 0;
                            }
                        }
                    }
                    if (proc.HasExited)
                        view.Write(24, 1000 + proc.ExitCode);
                }
                finally
                {
                    if (!proc.HasExited)
                    {
                        using (
                            var end = Process.Start(
                                new ProcessStartInfo(
                                    presentMon,
                                    "--session_name " + session + " --terminate_existing_session"
                                )
                                {
                                    UseShellExecute = false,
                                    CreateNoWindow = true,
                                    WorkingDirectory = Path.GetDirectoryName(presentMon),
                                }
                            )
                        )
                            end.WaitForExit(1700);
                        if (!proc.WaitForExit(1800))
                            proc.Kill();
                    }
                }
            }
        }
        catch (Exception) { }
    }

    static Color PingColor(int milliseconds)
    {
        switch (FrameState.Band(milliseconds))
        {
            case LatencyBand.Good:
                return C(0x64e2a0);
            case LatencyBand.Moderate:
                return C(0xffd166);
            case LatencyBand.High:
                return C(0xff707a);
            default:
                return C(0xb7c5d6);
        }
    }

    static string PingText(int milliseconds)
    {
        return milliseconds < 0 ? "—"
            : milliseconds == 0 ? "<1 мс"
            : milliseconds + " мс";
    }

    sealed class GameInfo : Form
    {
        readonly PerfIsland meter;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 1000 };
        MemoryMappedFile shared;
        MemoryMappedViewAccessor view;
        Process reader;
        volatile int latency = -1;
#if !WINTOOL_TEST
        int testing;
#endif
        int fps,
            diagnostic;
#if !WINTOOL_TEST
        int revision;
#endif
        public bool enabled;
        int selection;
        public string hostIp = "";
        public int target
        {
            get { return selection; }
            set
            {
                selection = value;
                latency = -1;
#if !WINTOOL_TEST
                Interlocked.Increment(ref revision);
#endif
                if (view != null)
                    view.Write(16, value);
            }
        }

        public void ChooseHost(Form owner)
        {
            using (
                var dlg = new Form
                {
                    Text = "IPv4 хоста партии",
                    StartPosition = FormStartPosition.CenterParent,
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    ClientSize = new Size(310, 92),
                    MaximizeBox = false,
                    MinimizeBox = false,
                }
            )
            {
                var field = new TextBox
                {
                    Text = hostIp,
                    Left = 14,
                    Top = 12,
                    Width = 280,
                };
                var ok = new Button
                {
                    Text = "Сохранить",
                    Left = 180,
                    Top = 48,
                    Width = 114,
                    DialogResult = DialogResult.OK,
                };
                dlg.Controls.Add(field);
                dlg.Controls.Add(ok);
                dlg.AcceptButton = ok;
                if (dlg.ShowDialog(owner) != DialogResult.OK)
                    return;
                IPAddress address;
                if (
                    !IPAddress.TryParse(field.Text.Trim(), out address)
                    || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork
                    || address.GetAddressBytes()[0] >= 224
                )
                {
                    MessageBox.Show(owner, "Введите IPv4-адрес хоста партии.");
                    return;
                }
                hostIp = address.ToString();
                target = 4;
                using (var k = Registry.CurrentUser.CreateSubKey(prefs))
                    k.SetValue("GameHost", hostIp);
                meter.Apply();
            }
        }

        public string note = "Для измерения нажмите «Запустить FPS»";
        public FrameState Snapshot
        {
            get { return new FrameState(Running, fps, latency); }
        }
        public bool Running
        {
            get { return reader != null; }
        }

        public GameInfo(PerfIsland m, Island host)
        {
            meter = m;
            Text = "All in Windows • FPS и пинг";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            enabled = host.Read("StatsSide", 1, 0, 1) != 0;
            target = host.Read("StatsTarget", 3, 0, 4);
            using (var k = Registry.CurrentUser.OpenSubKey(prefs))
                if (k != null)
                    hostIp = k.GetValue("GameHost", "") as string ?? "";
            tick.Tick += delegate
            {
                Sample();
            };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x080800a0;
                return p;
            }
        }
        int appliedOpacity;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetMeterAlpha(Handle, appliedOpacity = meter.opacity);
        }

        public void ToggleFrames()
        {
            if (reader != null)
            {
                StopFrames();
                return;
            }
            if (!File.Exists(presentMon))
            {
                note = "Ошибка распаковки PresentMon";
                return;
            }
            try
            {
                string id = Guid.NewGuid().ToString("N");
                shared = MemoryMappedFile.CreateNew("ToolFrames" + id, 32);
                view = shared.CreateViewAccessor();
                using (var self = Process.GetCurrentProcess())
                    view.Write(0, self.Id);
                view.Write(4, 1);
                view.Write(12, -1);
                view.Write(16, target);
                reader = Process.Start(
                    new ProcessStartInfo(Application.ExecutablePath, "--fps " + id)
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                    }
                );
                note = "Счётчик FPS запущен";
                enabled = true;
                meter.enabled = true;
                meter.Apply();
            }
            catch (Exception ex)
            {
                diagnostic = ex.HResult;
                StopFrames();
                note = "Для FPS нужно разрешение Windows";
            }
        }

        void StopFrames()
        {
            if (view != null)
            {
                view.Write(4, 0);
                view.Dispose();
                view = null;
            }
            if (shared != null)
            {
                shared.Dispose();
                shared = null;
            }
            if (reader != null)
            {
                reader.Dispose();
                reader = null;
            }
            fps = 0;
            if (target == 3)
                latency = -1;
            note = "FPS активного окна через PresentMon";
            Invalidate();
        }

        void Sample()
        {
            if (reader != null)
            {
                if (reader.HasExited)
                {
                    diagnostic = view.ReadInt32(24);
                    StopFrames();
                    note = "Счётчик остановлен · код " + diagnostic;
                }
                else
                {
                    fps = view.ReadInt32(8);
                    if (target == 3)
                        latency = view.ReadInt32(12);
                    note =
                        fps > 0
                            ? "Активное окно · " + fps + " FPS"
                            : "Счётчик работает · переключитесь в игру";
                }
            }
#if !WINTOOL_TEST
            if (target != 3 && !meter.bubble && Interlocked.Exchange(ref testing, 1) == 0)
            {
                int pick = target,
                    version = revision;
                string address = hostIp;
                ThreadPool.QueueUserWorkItem(
                    delegate
                    {
                        try
                        {
                            int ms = NetworkProbe.Measure(pick, address);
                            if (version == revision)
                                latency = ms;
                        }
                        catch
                        {
                            if (version == revision)
                                latency = -1;
                        }
                        finally
                        {
                            Interlocked.Exchange(ref testing, 0);
                        }
                    }
                );
            }
#endif
            Text =
                "All in Windows • FPS "
                + fps
                + " / "
                + (reader == null ? "off " + diagnostic : view.ReadInt32(20).ToString())
                + " / RTT "
                + latency;
            Invalidate();
        }

        public void Sync()
        {
            if (!enabled || !meter.enabled || !meter.Visible)
            {
                tick.Stop();
                Hide();
                if (!enabled || !meter.enabled)
                    StopFrames();
                return;
            }
            int width = meter.bubble ? meter.Width : 108 * meter.scale / 100,
                h = meter.bubble ? meter.Height : 58 * meter.scale / 100;
            var area = Screen.FromControl(meter).WorkingArea;
            int x = meter.Right + meter.Gap;
            if (x + width > area.Right)
                x = meter.Left - width - meter.Gap;
            var bounds = new Rectangle(
                Math.Max(area.Left, x),
                Math.Max(area.Top, Math.Min(area.Bottom - h, meter.Top + (meter.Height - h) / 2)),
                width,
                h
            );
            if (Size != bounds.Size)
            {
                Size = bounds.Size;
                ShapeIsland(this, meter.bubble ? h : Math.Min(h, 34 * meter.scale / 100));
            }
            Location = bounds.Location;
            BackColor = meter.BackColor;
            TopMost = meter.above;
            if (!Visible)
                Show(meter);
            if (appliedOpacity != meter.opacity)
                SetMeterAlpha(Handle, appliedOpacity = meter.opacity);
            if (!tick.Enabled)
            {
                Sample();
                tick.Start();
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var frame = Snapshot;
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float zoom = meter.bubble ? Width / 48f : meter.scale / 100f;
            g.ScaleTransform(zoom, zoom);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (!meter.bubble)
                Outline(g, this, 34 * meter.scale / 100, Color.FromArgb(55, 255, 255, 255));
            if (meter.bubble)
            {
                using (
                    var brush = new LinearGradientBrush(
                        new Rectangle(0, 0, 48, 48),
                        ControlPaint.Light(BackColor, .08f),
                        BackColor,
                        85f
                    )
                )
                    g.FillRectangle(brush, 0, 0, 48, 48);
                float inset = (float)Math.Round(4 * zoom) / zoom;
                var ring = new RectangleF(inset, inset, 48 - 2 * inset - 1 / zoom, 48 - 2 * inset - 1 / zoom);
                using (var pen = new Pen(Color.FromArgb(48, 255, 255, 255), 3))
                    g.DrawEllipse(pen, ring);
                using (var pen = new Pen(accents[0], 3))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, ring, -90, frame.Fps > 0 ? Math.Min(358, frame.Fps * 2.5f) : 18);
                }
                Txt(
                    g,
                    frame.Fps > 0 ? frame.Fps.ToString()
                        : frame.Running ? "…"
                        : "выкл",
                    new Rectangle(4, 7, 40, 21),
                    frame.Fps == 0 || frame.Fps > 999 ? 12 : 15,
                    Color.White,
                    true,
                    1
                );
                Txt(g, "FPS", new Rectangle(4, 25, 40, 13), 9, accents[0], true, 1);
                return;
            }
            Txt(g, "FPS", new Rectangle(9, 6, 40, 22), 11, accents[0], true);
            Txt(
                g,
                frame.Fps > 0 ? frame.Fps.ToString()
                    : frame.Running ? "…"
                    : "выкл",
                new Rectangle(42, 5, 55, 22),
                frame.Fps == 0 ? 12 : 15,
                Color.White,
                true,
                2
            );
            Txt(
                g,
                new[] { "LAN", "CF", "DNS", "TCP", "HOST" }[target],
                new Rectangle(7, 29, 42, 22),
                11,
                accents[1],
                true
            );
            int ms = frame.Latency;
            Txt(
                g,
                ms < 0 ? (target == 3 && !frame.Running ? "выкл" : "нет") : PingText(ms),
                new Rectangle(41, 28, 58, 22),
                13,
                PingColor(ms),
                true,
                2
            );
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tick.Dispose();
                StopFrames();
            }
            base.Dispose(disposing);
        }
    }
}
