using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;
using WinTool.Core;

partial class Island
{
    Music music;

    sealed class Music : Form
    {
        readonly Island app;
        readonly System.Windows.Media.MediaPlayer audio = new System.Windows.Media.MediaPlayer();
        readonly Timer tick = new Timer { Interval = 300 };
        readonly ToolTip hint = new ToolTip();
        public bool enabled,
            above,
            compact,
            loop;
        public int theme,
            accent,
            opacity,
            volume,
            scale;
        public Point anchor;
        string[] tracks = new string[0];
        int current,
            cursor;
        int[] order = new int[0];
        readonly Random random = new Random();
        public bool repeatOne,
            shuffle;

        public static int[] TrackOrder(int count, int first, bool shuffled, Random random)
        {
            var result = new int[count];
            for (int i = 0; i < count; i++)
                result[i] = i;
            if (shuffled && count > 0)
            {
                result[first] = 0;
                result[0] = first;
                for (int i = count - 1; i > 1; i--)
                {
                    int j = random.Next(1, i + 1);
                    int temp = result[i];
                    result[i] = result[j];
                    result[j] = temp;
                }
            }
            return result;
        }

        void ResetOrder()
        {
            order = TrackOrder(tracks.Length, current, shuffle, random);
            cursor = shuffle ? 0 : current;
            FollowTrack();
        }

        public bool Available(int id)
        {
            return !Remote || (id == 6 ? bridge.Current.canShuffle : bridge.Current.canRepeat);
        }

        bool Active(int id)
        {
            if (Remote)
                return id == 6 ? bridge.Current.shuffled : bridge.Current.repeating;
            return id == 6 ? shuffle : repeatOne;
        }

        public void Mode(int id)
        {
            if (!Available(id))
                return;
            if (Remote)
            {
                bridge.Send(id, 0);
                return;
            }
            if (id == 6)
            {
                shuffle = !shuffle;
                ResetOrder();
            }
            else
                repeatOne = !repeatOne;
            Store();
            Invalidate();
        }

        void EndTrack()
        {
            if (Remote || !playing || tracks.Length == 0)
                return;
            if (repeatOne)
            {
                audio.Position = TimeSpan.Zero;
                audio.Play();
                return;
            }
            if (cursor + 1 < order.Length || loop)
                MoveTrack(1);
            else
            {
                audio.Stop();
                playing = false;
                Invalidate();
            }
        }

        readonly MediaBridge bridge = new MediaBridge(new WinTool.UI.MediaArtwork().AppIcon);
        public int source;
        public bool Remote
        {
            get { return source != 0; }
        }
        public readonly string[] sources =
        {
            "Файлы",
            "Авто · Windows",
            "Браузер",
            "Spotify",
            "Яндекс Музыка",
        };

        public void SetSource(int n)
        {
            if (source == n)
                return;
            if (n != 0 && playing)
            {
                audio.Pause();
                playing = false;
            }
            volumeAge.Reset();
            source = n;
            Apply();
        }

        bool previewActive;

        public void Observe(bool preview)
        {
            previewActive = preview;
            bridge.Set(enabled || preview ? source : 0);
        }

        bool playing,
            ready,
            drag,
            seeking;
        Point grip,
            hover = new Point(-1, -1);
        string error = "";
        readonly Timer unfold = new Timer { Interval = 10 };
        readonly Stopwatch transition = new Stopwatch();
        double expansion,
            from;
        bool changingVolume;
        string volumeId = "";
        int selectedVolume;
        readonly Stopwatch volumeAge = new Stopwatch();
        public int Level
        {
            get
            {
                if (!Remote)
                    return volume;
                var t = bridge.Current;
                if (
                    volumeId == t.id
                    && volumeAge.IsRunning
                    && (changingVolume || volumeAge.ElapsedMilliseconds < 650)
                )
                    return selectedVolume;
                return t.level;
            }
        }

        public void SetLevel(int n)
        {
            n = Math.Max(0, Math.Min(100, n));
            if (Remote)
            {
                var live = bridge.Current;
                if (live.level < 0 || (changingVolume && volumeId != live.id))
                    return;
                selectedVolume = n;
                volumeId = live.id;
                volumeAge.Restart();
                bridge.Volume(n, live.id);
            }
            else
            {
                volume = n;
                audio.Volume = volume / 100.0;
                if (!changingVolume)
                    Store();
            }
            Invalidate();
        }

        public void ToggleCompact()
        {
            compact = !compact;
            from = expansion;
            if (enabled && Visible && app.Read("ReduceMotion", 0, 0, 1) == 0)
            {
                transition.Restart();
                unfold.Start();
                tick.Enabled = true;
                Store();
            }
            else
                Apply();
        }

        void Animate()
        {
            double t = Math.Min(1, transition.Elapsed.TotalMilliseconds / 230);
            expansion = from + ((compact ? 0 : 1) - from) * t * t * (3 - 2 * t);
            if (t >= 1)
            {
                Apply();
                return;
            }
            SizeToContent();
            Invalidate();
        }

        public Music(Island owner)
        {
            app = owner;
            Text = "All in Windows • Плеер";
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            source = app.Read("PlayerSource", 1, 0, 4);
            enabled = app.Read("PlayerVisible", 0, 0, 1) != 0;
            above = app.Read("PlayerTop", 1, 0, 1) != 0;
            compact = app.Read("PlayerCompact", 0, 0, 1) != 0;
            loop = app.Read("PlayerLoop", 0, 0, 1) != 0;
            shuffle = app.Read("PlayerShuffle", 0, 0, 1) != 0;
            repeatOne = app.Read("PlayerRepeatOne", 0, 0, 1) != 0;
            volume = app.Read("PlayerVolume", 45, 0, 100);
            opacity = app.Read("PlayerOpacity", 96, 25, 100);
            scale = app.Read("PlayerScale", 100, minScale, maxScale);
            theme = app.ReadTheme("PlayerTheme", new[] { 0, 2, 3, 5, 6 });
            accent = app.Read("PlayerAccent", 0, 0, 5);
            var ar = Screen.PrimaryScreen.WorkingArea;
            anchor = new Point(
                app.Read("PlayerX", ar.Right - 390, -50000, 50000),
                app.Read("PlayerY", ar.Top + 136, -50000, 50000)
            );
            audio.MediaOpened += delegate
            {
                ready = true;
                Invalidate();
            };
            audio.MediaEnded += delegate
            {
                EndTrack();
            };
            audio.MediaFailed += delegate
            {
                ready = playing = false;
                error = "Не удалось воспроизвести файл";
                Invalidate();
            };
            unfold.Tick += delegate
            {
                Animate();
            };
            MediaBridge.Track shown = null;
            tick.Tick += delegate
            {
                if (!Visible || unfold.Enabled)
                    return;
                if (!Remote)
                {
                    if (playing && !compact)
                        Invalidate();
                    return;
                }
                var live = bridge.Current;
                if (
                    live != shown
                    || (!compact && live.playing)
                    || changingVolume
                    || (volumeAge.IsRunning && volumeAge.ElapsedMilliseconds < 1000)
                )
                {
                    shown = live;
                    Invalidate();
                }
            };
            var menu = new ContextMenuStrip();
            var pickSource = new ToolStripMenuItem("Источник");
            for (int j = 0; j < sources.Length; j++)
            {
                int n = j;
                pickSource.DropDownItems.Add(
                    sources[n],
                    null,
                    delegate
                    {
                        SetSource(n);
                    }
                );
            }
            menu.Opening += delegate
            {
                for (int j = 0; j < sources.Length; j++)
                    ((ToolStripMenuItem)pickSource.DropDownItems[j]).Checked = j == source;
            };
            menu.Items.Add(pickSource);
            menu.Items.Add(
                "Открыть файлы",
                null,
                delegate
                {
                    Pick();
                }
            );
            menu.Items.Add(
                "Открыть папку или альбом",
                null,
                delegate
                {
                    PickFolder();
                }
            );
            var queueItem = new ToolStripMenuItem("Список треков");
            queueItem.Click += delegate
            {
                ToggleQueue();
            };
            menu.Opening += delegate
            {
                queueItem.Visible = HasQueue;
                queueItem.Checked = queueOpen;
            };
            menu.Items.Add(queueItem);
            foreach (int id in new[] { 6, 7 })
            {
                var item = new ToolStripMenuItem(id == 6 ? "Перемешать" : "Повторять трек");
                item.Click += delegate
                {
                    Mode(id);
                };
                menu.Opening += delegate
                {
                    item.Enabled = Available(id);
                    item.Checked = Active(id);
                };
                menu.Items.Add(item);
            }
            menu.Items.Add(
                "Настроить плеер",
                null,
                delegate
                {
                    app.Go(5);
                }
            );
            menu.Items.Add(
                "Скрыть плеер",
                null,
                delegate
                {
                    enabled = false;
                    Apply();
                }
            );
            ContextMenuStrip = menu;
            AllowDrop = true;
            DragEnter += delegate(object o, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                    e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object o, DragEventArgs e)
            {
                LoadTracks((string[])e.Data.GetData(DataFormats.FileDrop));
            };
            Apply();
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
                p.ExStyle |= 0x08000080;
                return p;
            }
        }

        public void Pick()
        {
            using (
                var dlg = new OpenFileDialog
                {
                    Multiselect = true,
                    Title = "Выберите музыку",
                    Filter = "Музыка|*.mp3;*.wav;*.wma;*.m4a;*.aac;*.flac",
                    RestoreDirectory = true,
                }
            )
            {
                if (
                    dlg.ShowDialog(app.panel != null && app.panel.Visible ? app.panel : this)
                    == DialogResult.OK
                )
                    LoadTracks(dlg.FileNames);
            }
        }

        public void PickFolder()
        {
            using (
                var dlg = new FolderBrowserDialog
                {
                    Description = "Выберите папку с музыкой или альбомом",
                    ShowNewFolderButton = false,
                }
            )
            {
                if (
                    dlg.ShowDialog(app.panel != null && app.panel.Visible ? app.panel : this)
                    == DialogResult.OK
                )
                    LoadTracks(new[] { dlg.SelectedPath });
            }
        }

        [System.Runtime.InteropServices.DllImport(
            "shlwapi.dll",
            CharSet = System.Runtime.InteropServices.CharSet.Unicode,
            ExactSpelling = true
        )]
        static extern int StrCmpLogicalW(string a, string b);

        static readonly string[] formats = { ".mp3", ".wav", ".wma", ".m4a", ".aac", ".flac" };

        public static string[] Playlist(string[] files)
        {
            var queue = new System.Collections.Generic.List<string>();
            foreach (string path in files)
            {
                if (Directory.Exists(path))
                {
                    var album = Directory.GetFiles(path);
                    Array.Sort(
                        album,
                        delegate(string a, string b)
                        {
                            return StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b));
                        }
                    );
                    foreach (var track in album)
                        if (Array.IndexOf(formats, Path.GetExtension(track).ToLowerInvariant()) >= 0)
                            queue.Add(track);
                }
                else if (
                    File.Exists(path)
                    && Array.IndexOf(formats, Path.GetExtension(path).ToLowerInvariant()) >= 0
                )
                    queue.Add(path);
            }
            return queue.ToArray();
        }

        void LoadTracks(string[] files)
        {
            string[] list;
            try
            {
                list = Playlist(files);
            }
            catch (Exception)
            {
                MessageBox.Show("Не удалось прочитать папку с музыкой.", NameApp);
                return;
            }
            if (list.Length == 0)
            {
                MessageBox.Show("Нет поддерживаемых аудиофайлов.", NameApp);
                return;
            }
            tracks = list;
            current = shuffle ? random.Next(list.Length) : 0;
            ResetOrder();
            enabled = true;
            source = 0;
            Apply();
            MoveTrack(0);
        }

        void MoveTrack(int delta)
        {
            if (tracks.Length == 0)
            {
                Pick();
                return;
            }
            if (shuffle && delta > 0 && cursor == order.Length - 1 && order.Length > 1)
            {
                int first = random.Next(order.Length - 1);
                current = first >= current ? first + 1 : first;
                ResetOrder();
            }
            else
            {
                cursor = (cursor + delta + order.Length) % order.Length;
                current = order[cursor];
            }
            FollowTrack();
            error = "";
            ready = false;
            try
            {
                audio.Close();
                audio.Open(new Uri(tracks[current]));
                audio.Volume = volume / 100.0;
                audio.Play();
                playing = true;
            }
            catch
            {
                error = "Проверьте файл";
                playing = false;
            }
            Invalidate();
        }

        public PlaybackState Snapshot
        {
            get
            {
                var live = bridge.Current;
                return new PlaybackState(
                    Remote,
                    Remote ? live.id != "" : tracks.Length > 0,
                    Remote ? live.playing : playing,
                    Level
                );
            }
        }
        public string Title
        {
            get
            {
                return Remote ? bridge.Current.title
                    : error != "" ? error
                    : tracks.Length == 0 ? "Выберите музыку"
                    : Path.GetFileNameWithoutExtension(tracks[current]);
            }
        }

        void Store()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(prefs))
            {
                k.SetValue("PlayerSource", source);
                k.SetValue("PlayerVisible", enabled ? 1 : 0);
                k.SetValue("PlayerTop", above ? 1 : 0);
                k.SetValue("PlayerX", anchor.X);
                k.SetValue("PlayerY", anchor.Y);
                k.SetValue("PlayerThemePalette", theme);
                k.SetValue("PlayerAccent", accent);
                k.SetValue("PlayerVolume", volume);
                k.SetValue("PlayerShuffle", shuffle ? 1 : 0);
                k.SetValue("PlayerRepeatOne", repeatOne ? 1 : 0);
                k.SetValue("PlayerScale", scale);
                k.SetValue("PlayerOpacity", opacity);
                k.SetValue("PlayerLoop", loop ? 1 : 0);
                k.SetValue("PlayerCompact", compact ? 1 : 0);
            }
        }

        int U(int n)
        {
            return (int)Math.Round(n * scale / 100.0);
        }

        const int QueueHeader = 36;
        bool queueOpen;

        void ToggleQueue()
        {
            if (!HasQueue)
                return;
            queueOpen = !queueOpen;
            if (queueOpen)
                FollowTrack();
            SizeToContent();
            Invalidate();
        }

        int offset,
            queuePress = -1;
        bool HasQueue
        {
            get { return !Remote && tracks.Length > 0; }
        }
        int Rows
        {
            get { return Math.Min(5, tracks.Length); }
        }
        int QueueTop
        {
            get { return HeightAt(expansion); }
        }
        int QueueHeight
        {
            get { return !HasQueue ? 0 : QueueHeader + (queueOpen ? Rows * 29 + 10 : 0); }
        }

        void ScrollQueue(int value)
        {
            offset = Math.Max(0, Math.Min(tracks.Length - Rows, value));
            Invalidate();
        }

        void FollowTrack()
        {
            ScrollQueue(cursor - 2);
        }

        int QueueHit(Point p)
        {
            if (!HasQueue || p.Y < QueueTop || p.X < 0 || p.X >= 360)
                return -1;
            int y = p.Y - QueueTop;
            if (y < QueueHeader)
                return 0;
            if (!queueOpen || y >= QueueHeader + Rows * 29)
                return -1;
            if (p.X >= 332 && tracks.Length > Rows)
                return -2;
            return 1 + offset + (y - QueueHeader) / 29;
        }

        void ScrollBar(int y)
        {
            double t = (y - QueueTop - (double)QueueHeader) / (Rows * 29);
            ScrollQueue((int)Math.Round((tracks.Length - Rows) * t));
        }

        void PaintQueue(Graphics g, Color ink)
        {
            int y = QueueTop;
            var muted = C(0xb7c5d6);
            bool hot = QueueHit(hover) == 0;
            Fill(g, new Rectangle(12, y, 336, 29), 14, Color.FromArgb(hot ? 42 : 22, ink));
            using (var pen = new Pen(ink, 1.6f))
            {
                for (int line = 0; line < 3; line++)
                {
                    int top = y + 10 + line * 5;
                    g.DrawLine(pen, 25, top, 27, top);
                    g.DrawLine(pen, 31, top, 41, top);
                }
            }
            Txt(g, "Список треков", new Rectangle(49, y, 170, 29), 13, Color.White, true);
            Txt(g, (cursor + 1) + " / " + tracks.Length, new Rectangle(218, y, 85, 29), 12, ink, false, 2);
            Txt(
                g,
                queueOpen ? "\uE70E" : "\uE70D",
                new Rectangle(307, y, 35, 29),
                12,
                ink,
                false,
                1,
                "Segoe MDL2 Assets"
            );
            if (!queueOpen)
                return;
            y += QueueHeader;
            for (int i = 0; i < Rows; i++)
            {
                int n = offset + i,
                    top = y + 29 * i;
                var row = new Rectangle(12, top, 318, 27);
                if (n == cursor || row.Contains(hover))
                    Fill(g, row, 12, Color.FromArgb(n == cursor ? 42 : 19, ink));
                Txt(
                    g,
                    (n + 1).ToString(),
                    new Rectangle(14, top, 38, 27),
                    12,
                    n == cursor ? ink : muted,
                    false,
                    1
                );
                Txt(
                    g,
                    Path.GetFileNameWithoutExtension(tracks[order[n]]),
                    new Rectangle(55, top, 266, 27),
                    13,
                    n == cursor ? ink : Color.White,
                    n == cursor
                );
            }
            if (tracks.Length > Rows)
            {
                int length = Rows * 29 - 4,
                    thumb = Math.Max(19, length * Rows / tracks.Length);
                Fill(g, new Rectangle(339, y + 1, 4, length), 2, Color.FromArgb(38, ink));
                Fill(
                    g,
                    new Rectangle(339, y + 1 + (length - thumb) * offset / (tracks.Length - Rows), 4, thumb),
                    2,
                    ink
                );
            }
        }

#if WINTOOL_TEST
        public void TestQueue(string[] list)
        {
            tracks = list;
            current = 0;
            ResetOrder();
            queueOpen = false;
            Apply();
        }

        public int TestOffset
        {
            get { return offset; }
        }
#endif

        int HeightAt(double t)
        {
            return 64 + (int)Math.Round(86 * t);
        }

        void SizeToContent()
        {
            var area = Screen.FromPoint(anchor).WorkingArea;
            var size = new Size(U(360), U(HeightAt(expansion) + QueueHeight));
            anchor = new Point(
                Math.Max(area.Left, Math.Min(anchor.X, area.Right - size.Width)),
                Math.Max(area.Top, Math.Min(anchor.Y, area.Bottom - size.Height))
            );
            Bounds = new Rectangle(anchor, size);
            ShapeIsland(this, U(44));
        }

        public void Apply()
        {
            unfold.Stop();
            expansion = compact ? 0 : 1;
            SizeToContent();
            TopMost = above;
            Opacity = opacity / 100.0;
            BackColor = surfaces[theme];
            audio.Volume = volume / 100.0;
            if (enabled && !Visible)
                Show();
            if (!enabled && Visible)
            {
                audio.Pause();
                playing = false;
                Hide();
            }
            Observe(previewActive);
            tick.Enabled = enabled && (Remote || !compact);
            Store();
            Invalidate();
        }

        double LengthSeconds
        {
            get
            {
                return ready && audio.NaturalDuration.HasTimeSpan
                    ? audio.NaturalDuration.TimeSpan.TotalSeconds
                    : 0;
            }
        }

        static string Stamp(double seconds)
        {
            return ((int)seconds / 60) + ":" + ((int)seconds % 60).ToString("00");
        }

        Rectangle Btn(int i, double t)
        {
            if (i == 6 || i == 7)
                return new Rectangle(i == 6 ? 77 : 242, 76, 34, 34);
            if (i == 3)
                return new Rectangle(11, 10, 44, 44);
            if (i == 4)
                return new Rectangle(276, 13, 35, 38);
            if (i == 5)
                return new Rectangle(314, 12, 36, 40);
            return new Rectangle(
                189 - (int)Math.Round(73 * t) + i * 42,
                13 + (int)Math.Round(61 * t),
                38,
                38
            );
        }

        int ButtonAt(Point p)
        {
            if (!compact)
                for (int j = 6; j <= 7; j++)
                    if (Btn(j, expansion).Contains(p))
                        return j;
            for (int i = 0; i < 6; i++)
                if ((i != 4 || !compact) && Btn(i, expansion).Contains(p))
                    return i;
            return -1;
        }

        byte[] lastArt;
        Bitmap cover;

        static Bitmap DecodeCover(byte[] bytes)
        {
            try
            {
                using (var input = new MemoryStream(bytes, false))
                using (var img = Image.FromStream(input))
                {
                    int size = Math.Min(img.Width, img.Height);
                    var square = new Bitmap(96, 96);
                    using (var g = Graphics.FromImage(square))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(
                            img,
                            new Rectangle(0, 0, 96, 96),
                            (img.Width - size) / 2,
                            (img.Height - size) / 2,
                            size,
                            size,
                            GraphicsUnit.Pixel
                        );
                    }
                    return square;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        void PaintCover(Graphics g, Rectangle bounds, byte[] bytes, Color accent)
        {
            if (lastArt != bytes)
            {
                if (cover != null)
                    cover.Dispose();
                lastArt = bytes;
                cover = bytes == null ? null : DecodeCover(bytes);
            }
            Fill(g, bounds, 14, Color.FromArgb(38, accent));
            if (cover == null)
            {
                Txt(g, "\uE8D6", bounds, 20, accent, false, 1, "Segoe MDL2 Assets");
                return;
            }
            var state = g.Save();
            using (var path = Round(bounds, 26))
            {
                g.SetClip(path, CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(cover, bounds);
            }
            g.Restore(state);
        }

        void PaintPlayer(Graphics g, bool preview)
        {
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double t = preview ? (compact ? 0 : 1) : expansion;
            int h = HeightAt(t);
            Color a = accents[accent];
            if (preview)
            {
                using (var path = FramePath(new Rectangle(0, 0, 360, h), 44))
                using (var fill = new SolidBrush(surfaces[theme]))
                using (var pen = new Pen(Color.FromArgb(86, a)))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }
            }
            else
                Outline(g, this, U(44), Color.FromArgb(86, a));
            var live = bridge.Current;
            var playback = Snapshot;
            PaintCover(g, Btn(3, t), Remote ? live.artwork : null, a);
            string title =
                !Remote ? Title
                : live.title != "" ? live.title
                : live.id == "" ? "Запустите музыку"
                : live.source;
            int width = 122 + (int)(85 * Math.Max(0, 3 * t - 2));
            Txt(g, title, new Rectangle(64, 9, width, 25), 15, Color.White, true);
            string sub =
                tracks.Length == 0
                    ? "Нажмите на обложку"
                    : (cursor + 1)
                        + " / "
                        + tracks.Length
                        + "   ·   "
                        + Path.GetExtension(tracks[current]).TrimStart('.').ToUpperInvariant();
            if (Remote)
                sub =
                    live.message != "" ? live.message
                    : live.id == "" ? "Источник · " + sources[source]
                    : live.artist == "" ? live.source
                    : live.artist + "  ·  " + live.source;
            Txt(g, sub, new Rectangle(64, 32, width, 19), 12, C(0xb7c5d6));
            if (t > .55)
                Txt(
                    g,
                    "\uE713",
                    Btn(4, t),
                    16,
                    Color.FromArgb((int)(255 * (t - .55) / .45), C(0xd0d8e6)),
                    false,
                    1,
                    "Segoe MDL2 Assets"
                );
            Fill(
                g,
                new Rectangle(316, 15, 32, 34),
                15,
                Color.FromArgb(!preview && Btn(5, t).Contains(hover) ? 65 : 26, a)
            );
            var state = g.Save();
            g.TranslateTransform(332, 32);
            g.RotateTransform((float)(180 * (1 - t)));
            using (var pen = new Pen(a, 2))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] { new Point(-3, -6), new Point(3, 0), new Point(-3, 6) });
            }
            g.Restore(state);
            if (t > .70)
            {
                int fade = (int)Math.Round(255 * (t - .70) / .30);
                double len = Remote ? live.length : LengthSeconds,
                    pos = Remote ? live.Elapsed
                    : ready ? audio.Position.TotalSeconds
                    : 0;
                var muted = Color.FromArgb(fade, C(0xb7c5d6));
                var ink = Color.FromArgb(fade, a);
                Fill(g, new Rectangle(18, 62, 324, 4), 2, Color.FromArgb(fade, C(0x465063)));
                int x = len > 0 ? (int)(324 * Math.Max(0, Math.Min(1, pos / len))) : 0;
                Fill(g, new Rectangle(18, 62, x, 4), 2, ink);
                Fill(g, new Rectangle(14 + x, 60, 8, 8), 4, ink);
                Txt(g, Stamp(pos), new Rectangle(17, 79, 80, 28), 12, muted);
                Txt(
                    g,
                    Remote && len <= 0 ? "—" : Stamp(len),
                    new Rectangle(268, 79, 74, 28),
                    12,
                    muted,
                    false,
                    2
                );
                for (int j = 6; j <= 7; j++)
                {
                    var box = Btn(j, t);
                    bool on = Active(j),
                        allowed = Available(j);
                    if (on || (allowed && !preview && box.Contains(hover)))
                        Fill(g, box, 17, Color.FromArgb(fade * (on ? 44 : 25) / 255, a));
                    Txt(
                        g,
                        j == 6 ? "\uE8B1" : "\uE8ED",
                        box,
                        17,
                        !allowed ? Color.FromArgb(fade, C(0x687485))
                            : on ? ink
                            : muted,
                        false,
                        1,
                        "Segoe MDL2 Assets"
                    );
                }
                int level = playback.Level;
                Txt(
                    g,
                    level == 0 ? "\uE74F" : "\uE767",
                    new Rectangle(14, 113, 26, 26),
                    15,
                    level < 0 ? muted : ink,
                    false,
                    1,
                    "Segoe MDL2 Assets"
                );
                if (level >= 0)
                {
                    Fill(g, new Rectangle(48, 124, 242, 5), 3, Color.FromArgb(fade, C(0x465063)));
                    int fill = 242 * level / 100;
                    Fill(g, new Rectangle(48, 124, fill, 5), 3, ink);
                    Fill(g, new Rectangle(42 + fill, 120, 13, 13), 7, ink);
                    Txt(g, level + " %", new Rectangle(294, 113, 52, 26), 12, ink, true, 2);
                }
                else
                    Txt(g, "Громкость источника недоступна", new Rectangle(47, 113, 290, 26), 12, muted);
            }
            if (!preview && HasQueue)
                PaintQueue(g, a);
            for (int i = 0; i < 3; i++)
            {
                var r = Btn(i, t);
                if (i == 1 || (!preview && r.Contains(hover)))
                    Fill(g, r, 19, i == 1 ? a : Color.FromArgb(34, a));
                bool available =
                    !Remote
                    || (
                        i == 1 ? live.toggle
                        : i == 0 ? live.previous
                        : live.next
                    );
                Txt(
                    g,
                    i == 1 ? (playback.Playing ? "\uE769" : "\uE768")
                        : i == 0 ? "\uE892"
                        : "\uE893",
                    r,
                    16,
                    !available ? C(0x738399)
                        : i == 1 ? C(0x101923)
                        : Color.White,
                    false,
                    1,
                    "Segoe MDL2 Assets"
                );
            }
        }

        public void Preview(Graphics g)
        {
            var st = g.Save();
            g.TranslateTransform(351, compact ? 131 : 93);
            g.ScaleTransform(.9f, .9f);
            PaintPlayer(g, true);
            g.Restore(st);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.ScaleTransform(scale / 100f, scale / 100f);
            PaintPlayer(e.Graphics, false);
        }

        Point Local(Point p)
        {
            return new Point(p.X * 100 / scale, p.Y * 100 / scale);
        }

        void Seek(int x)
        {
            if (Remote)
                return;
            if (LengthSeconds > 0)
                audio.Position = TimeSpan.FromSeconds(
                    LengthSeconds * Math.Max(0, Math.Min(1, (x - 18) / 324.0))
                );
            Invalidate();
        }

        bool OnLevel(Point p)
        {
            return !compact && p.X >= 39 && p.X <= 299 && p.Y >= 114 && p.Y <= 139;
        }

        void Slide(int x)
        {
            SetLevel((int)Math.Round((x - 48) * 100.0 / 242));
        }

        int pressed = -1;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;
            Point p = Local(e.Location);
            pressed = -1;
            if (Btn(5, expansion).Contains(p))
            {
                pressed = 5;
                return;
            }
            if (unfold.Enabled)
                return;
            queuePress = QueueHit(p);
            if (queuePress != -1)
            {
                Capture = true;
                if (queuePress == -2)
                    ScrollBar(p.Y);
                return;
            }
            if (OnLevel(p))
            {
                if (Level >= 0)
                {
                    volumeId = bridge.Current.id;
                    changingVolume = true;
                    Capture = true;
                    Slide(p.X);
                }
                return;
            }
            if (!compact && Math.Abs(p.Y - 64) < 8)
            {
                seeking = true;
                Capture = true;
                Seek(p.X);
                return;
            }
            pressed = ButtonAt(p);
            if (pressed >= 0)
                return;
            drag = true;
            grip = e.Location;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int oldButton = ButtonAt(hover);
            hover = Local(e.Location);
            if (drag && Capture)
            {
                var p = Control.MousePosition;
                Location = new Point(p.X - grip.X, p.Y - grip.Y);
                return;
            }
            if (changingVolume && Capture)
            {
                Slide(hover.X);
                return;
            }
            if (seeking && Capture)
                Seek(hover.X);
            if (queuePress == -2 && Capture)
            {
                ScrollBar(hover.Y);
                return;
            }
            if (HasQueue && hover.Y >= QueueTop)
            {
                Cursor = Cursors.Hand;
                string msg = QueueHit(hover) == 0 ? (queueOpen ? "Свернуть список" : "Показать список") : "";
                if (hint.GetToolTip(this) != msg)
                    hint.SetToolTip(this, msg);
                Invalidate();
                return;
            }
            int i = ButtonAt(hover);
            bool level = OnLevel(hover);
            Cursor =
                i >= 0 || level || (!compact && Math.Abs(hover.Y - 64) < 8) ? Cursors.Hand : Cursors.SizeAll;
            string label =
                level ? (Remote ? "Громкость приложения в микшере Windows" : "Громкость плеера")
                : i < 0 ? "Переместить · Колесо — громкость"
                : new[]
                {
                    "Предыдущий",
                    "Пуск / пауза",
                    "Следующий",
                    "Выбрать файлы",
                    "Настройки",
                    compact ? "Развернуть" : "Компактный вид",
                    "Перемешать",
                    "Повторять трек",
                }[i];
            if (i >= 6 && !Available(i))
                label += " · недоступно у источника";
            if (hint.GetToolTip(this) != label)
                hint.SetToolTip(this, label);
            if (oldButton != i || seeking)
                Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = new Point(-1, -1);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
                return;
            Point p = Local(e.Location);
            int down = pressed;
            pressed = -1;
            int hit = queuePress;
            queuePress = -1;
            if (hit != -1)
            {
                Capture = false;
                if (hit != QueueHit(p))
                    return;
                if (hit == 0)
                    ToggleQueue();
                else if (hit > 0 && hit <= order.Length)
                {
                    cursor = hit - 1;
                    MoveTrack(0);
                }
                return;
            }
            bool move = drag,
                seek = seeking,
                level = changingVolume;
            if (level)
                Slide(p.X);
            drag = seeking = changingVolume = false;
            Capture = false;
            if (level)
            {
                if (!Remote)
                    Store();
                return;
            }
            if (move)
            {
                anchor = Location;
                Apply();
                return;
            }
            if (seek)
            {
                if (Remote)
                    bridge.Send(3, Math.Max(0, Math.Min(1, (p.X - 18) / 324.0)));
                return;
            }
            if (down < 0 || down != ButtonAt(p))
                return;
            if (down >= 6)
            {
                Mode(down);
                return;
            }
            if (down == 5)
            {
                ToggleCompact();
                return;
            }
            if (down == 4)
            {
                app.Go(5);
                return;
            }
            if (down == 3)
            {
                Pick();
                return;
            }
            if (Remote)
            {
                bridge.Send(down, 0);
                return;
            }
            if (down == 0)
                MoveTrack(-1);
            else if (down == 2)
                MoveTrack(1);
            else if (down == 1)
            {
                if (tracks.Length == 0 || error != "")
                {
                    Pick();
                    return;
                }
                if (playing)
                    audio.Pause();
                else
                    audio.Play();
                playing = !playing;
                Invalidate();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && (MouseButtons & MouseButtons.Left) != 0)
            {
                drag = seeking = changingVolume = false;
                queuePress = pressed = -1;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (HasQueue && queueOpen && Local(e.Location).Y >= QueueTop)
            {
                ScrollQueue(offset - Math.Sign(e.Delta) * 2);
                return;
            }
            if (Level >= 0)
                SetLevel(Level + Math.Sign(e.Delta) * 4);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (cover != null)
                    cover.Dispose();
                bridge.Dispose();
                unfold.Dispose();
                tick.Dispose();
                hint.Dispose();
                audio.Close();
            }
            base.Dispose(disposing);
        }
    }
}
