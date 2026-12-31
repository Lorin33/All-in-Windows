using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;

namespace WinTool.Core
{
    // Pausing suspends the layout without changing saved preferences.
    internal sealed class TaskbarState
    {
        public readonly bool Paused,
            Centered,
            Grouped,
            Folded;

        public TaskbarState(bool paused, bool centered, bool grouped, bool folded = false)
        {
            Paused = paused;
            Centered = !paused && centered;
            Grouped = !paused && grouped;
            Folded = Grouped && folded;
        }
    }

    // There is always a valid page, even in an empty directory.
    internal sealed class FolderState
    {
        public readonly int Count,
            Page,
            Pages,
            PerPage;
        public readonly bool Denied;

        public FolderState(int count, int columns, int page, bool denied)
        {
            Denied = denied;
            Count = denied ? 0 : Math.Max(0, count);
            PerPage = 3 * Math.Max(1, Math.Min(100, columns));
            Pages = Count == 0 ? 1 : 1 + (Count - 1) / PerPage;
            Page = Math.Max(0, Math.Min(Pages - 1, page));
        }
    }

    // Missing readings are -1. Real readings are finite percentages in [0,100].
    internal sealed class MonitorState
    {
        public readonly double Cpu,
            Gpu,
            Memory,
            Disk;

        public MonitorState(double cpu, double gpu, double memory, double disk)
        {
            Cpu = Percent(cpu);
            Gpu = Percent(gpu);
            Memory = Percent(memory);
            Disk = Percent(disk);
        }

        public static double Percent(double n)
        {
            return n < 0 || double.IsNaN(n) || double.IsInfinity(n) ? -1 : Math.Min(100, n);
        }

        public double this[int index]
        {
            get
            {
                switch (index)
                {
                    case 0:
                        return Cpu;
                    case 1:
                        return Gpu;
                    case 2:
                        return Memory;
                    case 3:
                        return Disk;
                    default:
                        throw new IndexOutOfRangeException();
                }
            }
        }

        public double[] Readings()
        {
            return new[] { Cpu, Gpu, Memory, Disk };
        }

        public static double CpuUsage(long previousTotal, long previousIdle, long total, long idle)
        {
            if (previousTotal <= 0 || total <= previousTotal || idle < previousIdle)
                return -1;
            return Percent(
                Math.Max(0, 100.0 * (1 - (idle - previousIdle) / (double)(total - previousTotal)))
            );
        }
    }

    internal enum LatencyBand
    {
        Missing,
        Good,
        Moderate,
        High,
    }

    // Never infer latency or a frame rate when the source has no samples.
    internal sealed class FrameState
    {
        public readonly int Fps,
            Latency;
        public readonly bool Running;

        public FrameState(bool running, int fps, int latency)
        {
            Running = running;
            Fps = running ? Math.Max(0, fps) : 0;
            Latency = Math.Max(-1, latency);
        }

        public static LatencyBand Band(int ms)
        {
            return ms < 0 ? LatencyBand.Missing
                : ms <= 300 ? LatencyBand.Good
                : ms <= 600 ? LatencyBand.Moderate
                : LatencyBand.High;
        }
    }

    internal static class NetworkProbe
    {
        public static int FirstReply(IEnumerable<IPAddress> targets, Func<IPAddress, int> probe)
        {
            foreach (var addr in targets)
                try
                {
                    int n = probe(addr);
                    if (n >= 0)
                        return n;
                }
                catch (PingException) { }
            return -1;
        }

        public static int Measure(int pick, string address)
        {
            if (pick == 3)
                return -1;
            var addresses = new System.Collections.Generic.List<IPAddress>();
            if (pick == 4)
                addresses.Add(IPAddress.Parse(address));
            else if (pick != 0)
                addresses.Add(IPAddress.Parse(pick == 1 ? "1.1.1.1" : "8.8.8.8"));
            else
                foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (
                        card.OperationalStatus != OperationalStatus.Up
                        || (
                            card.NetworkInterfaceType != NetworkInterfaceType.Ethernet
                            && card.NetworkInterfaceType != NetworkInterfaceType.Wireless80211
                        )
                    )
                        continue;
                    foreach (var gateway in card.GetIPProperties().GatewayAddresses)
                        if (
                            gateway.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                            && !addresses.Contains(gateway.Address)
                        )
                            addresses.Add(gateway.Address);
                }

            using (var ping = new Ping())
            {
                return FirstReply(
                    addresses,
                    addr =>
                    {
                        var reply = ping.Send(addr, 750);
                        return reply.Status == IPStatus.Success ? (int)reply.RoundtripTime : -1;
                    }
                );
            }
        }
    }

    // A paused session never advances. Unknown duration permits a non-negative position.
    internal sealed class PlaybackState
    {
        public readonly bool Remote,
            Empty,
            Playing;
        public readonly int Level;

        public PlaybackState(bool remote, bool available, bool playing, int volume)
        {
            Remote = remote;
            Empty = !available;
            Playing = available && playing;
            Level = volume < 0 ? -1 : Math.Min(100, volume);
        }
    }

    internal static class MediaPolicy
    {
        public static double Position(double position, double length, bool playing, double elapsed)
        {
            double seconds = position + (playing ? Math.Max(0, elapsed) : 0);
            if (double.IsNaN(seconds) || double.IsInfinity(seconds))
                return 0;
            return Math.Max(0, length > 0 ? Math.Min(length, seconds) : seconds);
        }

        public static int Rank(bool playing, bool paused, bool preferred)
        {
            return (
                    playing ? 8
                    : paused ? 4
                    : 0
                ) + (preferred ? 2 : 0);
        }

        public static bool Matches(int filter, string source, bool browser)
        {
            return filter == 1
                || filter == 2 && browser
                || filter == 3 && source == "Spotify"
                || filter == 4 && source == "Яндекс Музыка";
        }
    }
}
