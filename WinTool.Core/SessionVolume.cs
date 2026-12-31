using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Core Audio, called only on MediaBridge's worker. No endpoint volume fallback.
namespace WinTool.Core
{
    static class SessionVolume
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class Devices { }

        [
            ComImport,
            Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
        ]
        interface IDevices
        {
            void EnumEndpoints();
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        }

        [
            ComImport,
            Guid("D666063F-1587-4E43-81F1-B948E807363F"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
        ]
        interface IDevice
        {
            void Activate(
                ref Guid iid,
                int flags,
                IntPtr args,
                [MarshalAs(UnmanagedType.IUnknown)] out object obj
            );
        }

        [
            ComImport,
            Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
        ]
        interface IManager
        {
            void GetControl();
            void GetSimpleVolume();
            void GetSessionEnumerator(out ISessions items);
        }

        [
            ComImport,
            Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
        ]
        interface ISessions
        {
            void GetCount(out int count);
            void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        }

        [
            ComImport,
            Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
        ]
        interface IControl
        {
            void GetState(out int state);
            void GetDisplayName();
            void SetDisplayName();
            void GetIconPath();
            void SetIconPath();
            void GetGroupingParam();
            void SetGroupingParam();
            void Register();
            void Unregister();
            void GetSessionIdentifier();
            void GetSessionInstanceIdentifier();
            void GetProcessId(out int pid);
        }

        [
            ComImport,
            Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
        ]
        interface IVolume
        {
            void SetMasterVolume(float level, ref Guid context);
            void GetMasterVolume(out float level);
        }

        static bool Matches(string source, string id, string process)
        {
            switch (source)
            {
                case "Edge":
                    return process == "msedge";
                case "Яндекс Музыка":
                    return process == "yandex music"
                        || process == "yandexmusic"
                        || process == "яндекс музыка";
                case "Яндекс Браузер":
                case "Браузер":
                    return process == "browser";
                case "Windows":
                    return String.Equals(id, process + ".exe", StringComparison.OrdinalIgnoreCase);
                default:
                    return source.ToLowerInvariant() == process;
            }
        }

        static void Release(object obj)
        {
            if (obj != null)
                Marshal.ReleaseComObject(obj);
        }

        public static int Access(string source, string id, int requested, out int processId)
        {
            processId = 0;
            if (String.IsNullOrEmpty(id))
                return -1;
            IDevices devices = null;
            IDevice device = null;
            object manager = null;
            ISessions items = null;
            object picked = null;
            try
            {
                devices = (IDevices)new Devices();
                devices.GetDefaultAudioEndpoint(0, 1, out device);
                Guid iid = typeof(IManager).GUID;
                device.Activate(ref iid, 23, IntPtr.Zero, out manager);
                ((IManager)manager).GetSessionEnumerator(out items);
                int count,
                    rank = -1;
                items.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    object item = null;
                    try
                    {
                        items.GetSession(i, out item);
                        var ctl = (IControl)item;
                        int state,
                            pid;
                        ctl.GetState(out state);
                        if (state == 2 || state <= rank)
                            continue;
                        ctl.GetProcessId(out pid);
                        if (pid <= 0)
                            continue;
                        using (var proc = Process.GetProcessById(pid))
                            if (!Matches(source, id, proc.ProcessName.ToLowerInvariant()))
                                continue;
                        processId = pid;
                        Release(picked);
                        picked = item;
                        item = null;
                        rank = state;
                    }
                    catch (Exception) { }
                    finally
                    {
                        Release(item);
                    }
                    if (rank == 1)
                        break;
                }
                if (picked == null)
                    return -1;
                var volume = (IVolume)picked;
                if (requested >= 0)
                {
                    Guid ctx = Guid.Empty;
                    volume.SetMasterVolume(Math.Min(100, requested) / 100f, ref ctx);
                }
                float level;
                volume.GetMasterVolume(out level);
                return (int)Math.Round(level * 100);
            }
            catch (Exception)
            {
                return -1;
            }
            finally
            {
                Release(picked);
                Release(items);
                Release(manager);
                Release(device);
                Release(devices);
            }
        }
    }
}
