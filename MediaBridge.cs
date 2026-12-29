using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using State = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

partial class Island
{
    sealed class MediaBridge : IDisposable
    {
        public sealed class Track
        {
            public byte[] artwork;
            public string title = "",
                artist = "",
                source = "",
                id = "",
                message = "";
            public int level = -1;
            public bool playing,
                seek,
                previous,
                next,
                toggle,
                canRepeat,
                canShuffle,
                repeating,
                shuffled;
            public double length,
                position;
            public long stamp = Stopwatch.GetTimestamp();
            public double Elapsed
            {
                get
                {
                    var seconds =
                        position
                        + (playing ? (Stopwatch.GetTimestamp() - stamp) / (double)Stopwatch.Frequency : 0);
                    return length > 0 ? Math.Min(length, seconds) : Math.Max(0, seconds);
                }
            }
        }

        sealed class Command
        {
            public int button;
            public double fraction;
            public string id,
                title;
        }

        readonly object gate = new object();
        readonly Queue<Command> queue = new Queue<Command>();
        readonly AutoResetEvent changed = new AutoResetEvent(false);
        Command pendingLevel;
        volatile bool closed;
        volatile int mode;
        volatile Track current = new Track();
        public Track Current
        {
            get { return current; }
        }

        public MediaBridge()
        {
            new Thread(Work) { Name = "WinTool Media", IsBackground = true }.Start();
        }

        public void Set(int n)
        {
            if (closed || mode == n)
                return;
            lock (gate)
            {
                mode = n;
                queue.Clear();
                pendingLevel = null;
                current = new Track();
            }
            changed.Set();
        }

        public void Volume(int value, string id)
        {
            if (closed || id == "" || current.id != id)
                return;
            lock (gate)
                pendingLevel = new Command { id = id, button = value };
            changed.Set();
        }

        public void Send(int button, double fraction)
        {
            var t = current;
            if (closed || mode == 0 || t.id == "")
                return;
            lock (gate)
            {
                if (queue.Count < 5)
                    queue.Enqueue(
                        new Command
                        {
                            button = button,
                            fraction = fraction,
                            id = t.id,
                            title = t.title,
                        }
                    );
            }
            changed.Set();
        }

        T Await<T>(IAsyncOperation<T> operation)
        {
            try
            {
                var sw = Stopwatch.StartNew();
                while (operation.Status == AsyncStatus.Started)
                {
                    if (closed || sw.ElapsedMilliseconds > 2200)
                    {
                        operation.Cancel();
                        throw new TimeoutException();
                    }
                    Thread.Sleep(12);
                }
                return operation.GetResults();
            }
            finally
            {
                try
                {
                    operation.Close();
                }
                catch { }
            }
        }

        static string Source(string id, out bool browser)
        {
            string name = id.ToLowerInvariant();
            browser = false;
            if (name.Contains("spotify"))
                return "Spotify";
            if (
                name.Contains("yandexmusic")
                || name.Contains("yandex music")
                || name.Contains("яндекс музыка")
                || name.Contains("yandex.music")
            )
                return "Яндекс Музыка";
            string[] keys =
            {
                "brave",
                "firefox",
                "chrome",
                "msedge",
                "microsoftedge",
                "opera",
                "vivaldi",
                "yandex",
                "browser",
                "chromium",
            };
            string[] apps =
            {
                "Brave",
                "Firefox",
                "Chrome",
                "Edge",
                "Edge",
                "Opera",
                "Vivaldi",
                "Яндекс Браузер",
                "Браузер",
                "Chromium",
            };
            for (int i = 0; i < keys.Length; i++)
                if (name.Contains(keys[i]))
                {
                    browser = true;
                    return apps[i];
                }
            return "Windows";
        }

        static Session Pick(Manager manager, int filter)
        {
            Session best = null;
            int rank = -1;
            var preferred = manager.GetCurrentSession();
            foreach (var s in manager.GetSessions())
            {
                try
                {
                    bool browser;
                    var src = Source(s.SourceAppUserModelId, out browser);
                    if (
                        (filter == 2 && !browser)
                        || (filter == 3 && src != "Spotify")
                        || (filter == 4 && src != "Яндекс Музыка")
                    )
                        continue;
                    var status = s.GetPlaybackInfo().PlaybackStatus;
                    if (status == State.Closed)
                        continue;
                    int score =
                        (
                            status == State.Playing ? 8
                            : status == State.Paused ? 4
                            : 0
                        ) + (s == preferred ? 2 : 0);
                    if (score > rank)
                    {
                        rank = score;
                        best = s;
                    }
                }
                catch (Exception) { }
            }
            return best;
        }

        string artKey;
        byte[] art,
            appIcon;
        int iconPid;
        DateTime retryArt;

        byte[] Artwork(Track t, IRandomAccessStreamReference thumbnail)
        {
            string key = t.id + "\n" + t.artist + "\n" + t.title;
            if (artKey != key)
            {
                artKey = key;
                art = null;
                retryArt = DateTime.MinValue;
            }
            if (thumbnail == null || DateTime.UtcNow < retryArt)
                return art;
            retryArt = DateTime.UtcNow.AddSeconds(art == null ? 3 : 30);
            try
            {
                using (var stream = Await(thumbnail.OpenReadAsync()))
                {
                    if (stream.Size == 0 || stream.Size > 8388608)
                        return art;
                    uint count = (uint)stream.Size;
                    using (var input = stream.GetInputStreamAt(0))
                    using (var reader = new DataReader(input))
                    {
                        if (Await<uint>(reader.LoadAsync(count)) == count)
                        {
                            var bytes = new byte[count];
                            reader.ReadBytes(bytes);
                            art = bytes;
                        }
                    }
                }
            }
            catch (Exception) { }
            return art;
        }

        byte[] AppIcon(int pid)
        {
            if (pid == iconPid)
                return appIcon;
            iconPid = pid;
            appIcon = null;
            if (pid > 0)
                try
                {
                    using (var p = Process.GetProcessById(pid))
                    using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(p.MainModule.FileName))
                    using (var bmp = icon.ToBitmap())
                    using (var buffer = new System.IO.MemoryStream())
                    {
                        bmp.Save(buffer, System.Drawing.Imaging.ImageFormat.Png);
                        appIcon = buffer.ToArray();
                    }
                }
                catch (Exception) { }
            return appIcon;
        }

        Track Read(Session s)
        {
            if (s == null)
                return new Track();
            var meta = Await(s.TryGetMediaPropertiesAsync());
            var info = s.GetPlaybackInfo();
            var ctl = info.Controls;
            bool browser;
            var t = new Track
            {
                id = s.SourceAppUserModelId,
                source = Source(s.SourceAppUserModelId, out browser),
                title = meta.Title ?? "",
                artist = meta.Artist ?? "",
                playing = info.PlaybackStatus == State.Playing,
                toggle =
                    ctl.IsPlayPauseToggleEnabled
                    || (info.PlaybackStatus == State.Playing ? ctl.IsPauseEnabled : ctl.IsPlayEnabled),
                canRepeat = ctl.IsRepeatEnabled,
                canShuffle = ctl.IsShuffleEnabled,
                repeating = info.AutoRepeatMode == Windows.Media.MediaPlaybackAutoRepeatMode.Track,
                shuffled = info.IsShuffleActive == true,
                next = ctl.IsNextEnabled,
                previous = ctl.IsPreviousEnabled,
                seek = ctl.IsPlaybackPositionEnabled,
            };
            try
            {
                var line = s.GetTimelineProperties();
                t.length = Math.Max(0, (line.EndTime - line.StartTime).TotalSeconds);
                t.position = Math.Max(0, (line.Position - line.StartTime).TotalSeconds);
                double extra = (DateTimeOffset.UtcNow - line.LastUpdatedTime).TotalSeconds;
                if (t.playing && extra > 0 && extra < 86400 && t.position + extra <= t.length)
                    t.position += extra;
            }
            catch
            {
                t.seek = false;
            }
            try
            {
                t.artwork = Artwork(t, meta.Thumbnail);
            }
            catch (Exception) { }
            return t;
        }

        bool Control(Session s, Track t, Command c)
        {
            if (c.id != t.id || c.title != t.title || s == null)
                return false;
            if (c.button == 6)
                return t.canShuffle && Await(s.TryChangeShuffleActiveAsync(!t.shuffled));
            if (c.button == 7)
                return t.canRepeat
                    && Await(
                        s.TryChangeAutoRepeatModeAsync(
                            t.repeating
                                ? Windows.Media.MediaPlaybackAutoRepeatMode.None
                                : Windows.Media.MediaPlaybackAutoRepeatMode.Track
                        )
                    );
            if (c.button == 0)
                return t.previous && Await(s.TrySkipPreviousAsync());
            if (c.button == 2)
                return t.next && Await(s.TrySkipNextAsync());
            if (c.button == 3)
                return t.seek
                    && t.length > 0
                    && Await(
                        s.TryChangePlaybackPositionAsync(
                            s.GetTimelineProperties().StartTime.Ticks
                                + (long)(c.fraction * t.length * TimeSpan.TicksPerSecond)
                        )
                    );
            if (!t.toggle)
                return false;
            if (s.GetPlaybackInfo().Controls.IsPlayPauseToggleEnabled)
                return Await(s.TryTogglePlayPauseAsync());
            return t.playing ? Await(s.TryPauseAsync()) : Await(s.TryPlayAsync());
        }

        void Work()
        {
            Manager manager = null;
            while (!closed)
            {
                int src = mode;
                if (src == 0)
                {
                    manager = null;
                    changed.WaitOne();
                    continue;
                }
                int delay = 1050;
                try
                {
                    if (manager == null)
                        manager = Await(Manager.RequestAsync());
                    var selected = Pick(manager, src);
                    var t = Read(selected);
                    Command command = null,
                        level = null;
                    lock (gate)
                    {
                        if (mode == src)
                        {
                            if (queue.Count > 0)
                                command = queue.Dequeue();
                            level = pendingLevel;
                            pendingLevel = null;
                        }
                    }
                    int pid;
                    t.level = SessionVolume.Access(
                        t.source,
                        t.id,
                        level != null && level.id == t.id && mode == src ? level.button : -1,
                        out pid
                    );
                    if (t.artwork == null)
                        t.artwork = AppIcon(pid);
                    if (command != null && src == mode)
                    {
                        if (Control(selected, t, command))
                            delay = 160;
                        else
                            t.message = "Команда недоступна";
                    }
                    if (t.id == "")
                        delay = 1700;
                    if (mode == src)
                        current = t;
                }
                catch (Exception)
                {
                    manager = null;
                    if (mode == src)
                        current = new Track { message = "Нет доступа к медиасессии" };
                    delay = 2600;
                }
                changed.WaitOne(delay);
            }
            changed.Dispose();
        }

        public void Dispose()
        {
            if (!closed)
            {
                closed = true;
                try
                {
                    changed.Set();
                }
                catch (ObjectDisposedException) { }
            }
        }
    }
}
