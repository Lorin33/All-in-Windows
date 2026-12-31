using System;
using System.Net;
using System.Net.NetworkInformation;
using WinTool.Core;

namespace WinTool.Tests
{
    static class CoreTests
    {
        static int count;

        static void Assert(bool ok, string name)
        {
            if (!ok)
                throw new Exception(name);
            count++;
        }

        static void Main()
        {
            var bar = new TaskbarState(true, true, true);
            Assert(!bar.Centered && !bar.Grouped && bar.Paused, "Paused bar");
            Assert(new TaskbarState(false, true, false).Centered, "Centered bar");
            var grid = new FolderState(13, 4, 10, false);
            Assert(grid.Pages == 2 && grid.Page == 1 && grid.PerPage == 12, "Folder bounds");
            var denied = new FolderState(5, 0, -1, true);
            Assert(denied.Page == 0 && denied.Count == 0 && denied.Pages == 1, "Folder denied");
            Assert(new FolderState(0, 3, 2, false).Pages == 1, "Empty folder");
            var sample = new MonitorState(-1, double.NaN, 120, 0);
            Assert(
                sample.Cpu == -1 && sample.Gpu == -1 && sample.Memory == 100 && sample.Disk == 0,
                "Monitor range"
            );
            Assert(
                MonitorState.CpuUsage(0, 0, 10, 5) == -1 && MonitorState.CpuUsage(30, 8, 20, 7) == -1,
                "CPU baseline and reset"
            );
            Assert(MonitorState.CpuUsage(10, 5, 50, 15) == 75, "CPU delta");
            var frames = new FrameSamples();
            frames.Focus(1);
            frames.Add("ProcessID,SwapChainAddress,FrameTime");
            frames.Add("1,a,10");
            frames.Add("1,a,15");
            frames.Add("1,b,8");
            frames.Add("2,b,25");
            frames.Add("1,b,NaN");
            Assert(frames.Take() == 80 && frames.Take() == 0, "FPS primary chain and reset");
            frames.Add("1,a,10");
            frames.Focus(2);
            Assert(frames.Take() == 0, "Changing active window");
            var off = new FrameState(false, 60, -2);
            Assert(off.Fps == 0 && off.Latency == -1, "Inactive counters");
            Assert(
                FrameState.Band(-1) == LatencyBand.Missing
                    && FrameState.Band(300) == LatencyBand.Good
                    && FrameState.Band(301) == LatencyBand.Moderate
                    && FrameState.Band(600) == LatencyBand.Moderate
                    && FrameState.Band(601) == LatencyBand.High,
                "Ping boundaries"
            );
            int tries = 0;
            Assert(
                NetworkProbe.FirstReply(
                    new[] { IPAddress.Loopback, IPAddress.Loopback, IPAddress.Loopback },
                    ip =>
                    {
                        if (tries++ == 0)
                            throw new PingException("offline");
                        return 0;
                    }
                ) == 0
                    && tries == 2,
                "Ping fallback"
            );
            Assert(NetworkProbe.FirstReply(new IPAddress[0], ip => 1) == -1, "No addresses");
            Assert(
                MediaPolicy.Rank(true, false, false) > MediaPolicy.Rank(false, true, true),
                "Playing first"
            );
            Assert(
                MediaPolicy.Matches(2, "Brave", true)
                    && !MediaPolicy.Matches(3, "Brave", true)
                    && MediaPolicy.Matches(3, "Spotify", false),
                "Session filters"
            );
            Assert(
                MediaPolicy.Position(5, 10, true, 8) == 10
                    && MediaPolicy.Position(2, 9, false, 6) == 2
                    && MediaPolicy.Position(-2, 10, false, 0) == 0,
                "Playback timeline"
            );
            string body =
                @"<script id=""__NEXT_DATA__"" type=""application/json"">{""page"":""/pve"",""props"":{""pageProps"":{""trackings"":[{""map"":{""slug"":""woods""},""currentDate"":""2026-01-02T10:00:00Z""},{""map"":{""slug"":""customs""},""currentDate"":""2026-01-02T11:00:00Z""},{""map"":{""slug"":""unknown""},""currentDate"":""2026-01-02T12:00:00Z""},null]}}}</script>";
            var sightings = GoonFeed.Parse(body, new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero));
            Assert(
                sightings.Length == 2 && sightings[0].Map == "customs",
                "PvE report sorting and filtering"
            );
            bool invalid = false;
            try
            {
                GoonFeed.Parse(body.Replace("/pve", "/pvp"), DateTimeOffset.UtcNow);
            }
            catch (System.IO.InvalidDataException)
            {
                invalid = true;
            }
            Assert(invalid, "Reject PvP feed");
            var empty = new PlaybackState(true, false, true, -1);
            Assert(empty.Empty && !empty.Playing && empty.Level == -1, "No active media session");
            Assert(new PlaybackState(false, true, true, 110).Level == 100, "Playback volume");
            Assert(
                !new TaskbarState(false, true, false, true).Folded
                    && new TaskbarState(false, true, true, true).Folded,
                "Tray folding requires grouping"
            );
            var ordered = new MonitorState(4, 3, 2, 1);
            Assert(ordered[0] == 4 && ordered[3] == 1, "CPU and disk order");
            Console.WriteLine("Core tests passed: " + count);
        }
    }
}
