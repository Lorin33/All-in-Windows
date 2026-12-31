using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace WinTool.Core
{
    sealed class FrameSamples
    {
        sealed class Batch
        {
            public int frames;
            public double ms;
        }

        readonly Dictionary<string, Batch> chains = new Dictionary<string, Batch>();
        int pidCol = -1,
            msCol = -1,
            swapCol = -1,
            columns;
        uint active;

        public bool Focus(uint pid)
        {
            if (pid == active)
                return false;
            active = pid;
            chains.Clear();
            return true;
        }

        public void Add(string line)
        {
            if (String.IsNullOrEmpty(line))
                return;
            var fields = line.Split(',');
            if (pidCol < 0 || line.IndexOf("ProcessID", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                int pid = -1,
                    delta = -1,
                    swap = -1;
                for (int i = 0; i < fields.Length; i++)
                {
                    switch (fields[i].Trim(' ', '"', '\ufeff').ToLowerInvariant())
                    {
                        case "processid":
                        case "pid":
                            pid = i;
                            break;
                        case "msbetweenpresents":
                        case "frametime":
                            delta = i;
                            break;
                        case "swapchainaddress":
                            swap = i;
                            break;
                    }
                }
                if (pid >= 0 && delta >= 0)
                {
                    pidCol = pid;
                    msCol = delta;
                    swapCol = swap;
                    columns = fields.Length;
                }
                return;
            }
            // Account for commas in the application name (the first column).
            int extra = fields.Length - columns;
            uint process;
            double dt;
            if (
                active == 0
                || extra < 0
                || !uint.TryParse(fields[pidCol + extra].Trim('"'), out process)
                || process != active
                || !double.TryParse(
                    fields[msCol + extra].Trim('"'),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out dt
                )
                || !(dt >= .1 && dt <= 1000)
            )
                return;
            string key = swapCol < 0 ? "" : fields[swapCol + extra];
            Batch b;
            if (!chains.TryGetValue(key, out b))
                chains.Add(key, b = new Batch());
            b.frames++;
            b.ms += dt;
        }

        public int Take()
        {
            Batch best = null;
            foreach (var b in chains.Values)
                if (best == null || b.frames > best.frames || (b.frames == best.frames && b.ms > best.ms))
                    best = b;
            chains.Clear();
            return best == null ? 0 : (int)Math.Round(1000 * best.frames / best.ms);
        }
    }

    // IPv4 RTT for the most active established connection of the foreground process.
    // Sample Windows counters only. No packet capture or connection probing.
    sealed class TcpLatency : IDisposable
    {
        [DllImport("iphlpapi.dll")]
        static extern uint GetExtendedTcpTable(
            IntPtr table,
            ref int size,
            bool sort,
            int family,
            int type,
            int reserved
        );

        [DllImport("iphlpapi.dll")]
        static extern uint GetPerTcpConnectionEStats(
            ref Row row,
            int type,
            out byte enabled,
            int a,
            int b,
            IntPtr ros,
            int c,
            int d,
            [Out] uint[] data,
            int e,
            int size
        );

        [DllImport("iphlpapi.dll")]
        static extern uint SetPerTcpConnectionEStats(
            ref Row row,
            int type,
            ref byte enabled,
            int a,
            int b,
            int reserved
        );

        [StructLayout(LayoutKind.Sequential)]
        struct Row
        {
            public uint state,
                local,
                port,
                remote,
                peer;
        }

        sealed class Record
        {
            public bool owned;
            public uint count;
        }

        Dictionary<Row, Record> previous = new Dictionary<Row, Record>();

        static void Release(Row row, Record r)
        {
            if (r.owned)
            {
                byte off = 0;
                SetPerTcpConnectionEStats(ref row, 3, ref off, 0, 1, 0);
            }
        }

        public void Dispose()
        {
            foreach (var pair in previous)
                Release(pair.Key, pair.Value);
            previous.Clear();
        }

        public int Read(uint pid)
        {
            int size = 0;
            if (pid == 0)
            {
                Dispose();
                return -1;
            }
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 5, 0);
            if (size < 4 || size > 16777216)
                return -1;
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(ptr, ref size, false, 2, 5, 0) != 0)
                    return -1;
                int n = Math.Min(Marshal.ReadInt32(ptr), (size - 4) / 24);
                var next = new Dictionary<Row, Record>();
                uint best = 0;
                int result = -1;
                for (int i = 0; i < n; i++)
                {
                    var p = IntPtr.Add(ptr, 4 + i * 24);
                    if ((uint)Marshal.ReadInt32(p, 20) != pid)
                        continue;
                    var row = (Row)Marshal.PtrToStructure(p, typeof(Row));
                    if (row.state != 5 || (row.remote & 255) == 127)
                        continue;
                    byte enabled;
                    var path = new uint[40];
                    if (
                        GetPerTcpConnectionEStats(
                            ref row,
                            3,
                            out enabled,
                            0,
                            1,
                            IntPtr.Zero,
                            0,
                            0,
                            path,
                            0,
                            160
                        ) != 0
                    )
                        continue;
                    Record r;
                    bool known = previous.TryGetValue(row, out r);
                    if (!known)
                        r = new Record();
                    if (enabled == 0)
                    {
                        byte on = 1;
                        if (SetPerTcpConnectionEStats(ref row, 3, ref on, 0, 1, 0) != 0)
                            continue;
                        r.owned = true;
                        r.count = 0;
                    }
                    else
                    {
                        // TCP_ESTATS_PATH_ROD_v0: CountRtt and SmoothedRtt (ms).
                        uint delta = known && path[32] >= r.count ? path[32] - r.count : 0;
                        if (delta > best && path[27] < 60000)
                        {
                            result = (int)path[27];
                            best = delta;
                        }
                        r.count = path[32];
                    }
                    next[row] = r;
                }
                foreach (var pair in previous)
                    if (!next.ContainsKey(pair.Key))
                        Release(pair.Key, pair.Value);
                previous = next;
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
    }

    sealed class Meter : IDisposable
    {
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [StructLayout(LayoutKind.Sequential)]
        struct Mem
        {
            public uint length,
                load;
            public ulong total,
                avail,
                a,
                b,
                c,
                d,
                e;
        }

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref Mem m);

        [DllImport("pdh.dll")]
        static extern uint PdhOpenQueryW(IntPtr source, IntPtr data, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr data, out IntPtr counter);

        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterArrayW(
            IntPtr counter,
            uint flags,
            ref uint bytes,
            out uint count,
            IntPtr buffer
        );

        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        [StructLayout(LayoutKind.Sequential)]
        struct Value
        {
            public uint status;
            public double value;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Item
        {
            public IntPtr name;
            public Value data;
        }

        IntPtr query,
            gpu,
            disk;
        long lastTotal,
            lastIdle;

        public Meter()
        {
            if (PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out query) == 0)
            {
                PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out gpu);
                PdhAddEnglishCounterW(query, @"\PhysicalDisk(*)\% Idle Time", IntPtr.Zero, out disk);
            }
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero)
                PdhCloseQuery(query);
            query = IntPtr.Zero;
        }

        static double Clamp(double x)
        {
            return Math.Max(0, Math.Min(100, x));
        }

        double Use(IntPtr counter, bool graphics)
        {
            if (counter == IntPtr.Zero)
                return -1;
            uint size = 0,
                count;
            PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out count, IntPtr.Zero);
            if (size == 0 || size > 16777216)
                return -1;
            var ptr = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out count, ptr) != 0)
                    return -1;
                int step = Marshal.SizeOf(typeof(Item));
                var engines = new Dictionary<string, double>();
                double max = -1;
                for (int n = 0; n < count && (n + 1) * step <= size; n++)
                {
                    Item item = (Item)Marshal.PtrToStructure(IntPtr.Add(ptr, n * step), typeof(Item));
                    if (item.data.status > 1 || double.IsNaN(item.data.value))
                        continue;
                    if (graphics && item.data.value == 0)
                    {
                        max = Math.Max(max, 0);
                        continue;
                    }
                    string name = Marshal.PtrToStringUni(item.name);
                    if (String.IsNullOrEmpty(name))
                        continue;
                    if (graphics)
                    {
                        int idx = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                        if (idx < 0)
                            continue;
                        int suffix = name.IndexOf('#', idx);
                        string key = suffix < 0 ? name.Substring(idx) : name.Substring(idx, suffix - idx);
                        double prev;
                        engines.TryGetValue(key, out prev);
                        double now = prev + item.data.value;
                        engines[key] = now;
                        max = Math.Max(max, Clamp(now));
                    }
                    else if (name.StartsWith("0 ", StringComparison.Ordinal) || name == "0")
                        max = Clamp(100 - item.data.value);
                }
                return max;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public MonitorState ReadAll()
        {
            var v = new double[] { -1, -1, -1, -1 };
            long idle,
                kernel,
                user;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                long total = kernel + user;
                v[0] = MonitorState.CpuUsage(lastTotal, lastIdle, total, idle);
                lastIdle = idle;
                lastTotal = total;
            }
            Mem m = new Mem();
            m.length = (uint)Marshal.SizeOf(typeof(Mem));
            if (GlobalMemoryStatusEx(ref m) && m.total != 0)
                v[2] = Clamp(100.0 * (m.total - m.avail) / m.total);
            if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0)
            {
                v[1] = Use(gpu, true);
                v[3] = Use(disk, false);
            }
            return new MonitorState(v[0], v[1], v[2], v[3]);
        }
    }
}
