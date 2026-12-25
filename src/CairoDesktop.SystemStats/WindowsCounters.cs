using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CairoDesktop.SystemStats
{
    /// <summary>
    /// Reads the counters straight from Win32. Unlike performance counters, these need no warm-up,
    /// aren't localized and still work when the counter registry is corrupt.
    /// </summary>
    public sealed class WindowsCounters : ICounterSource
    {
        private const uint IfTypeLoopback = 24;
        private const uint IfTypeTunnel = 131;
        private const int IfOperStatusUp = 1;
        private const byte HardwareInterface = 0x01;
        private const byte FilterInterface = 0x02;

        public RawCounters Read()
        {
            var c = new RawCounters { Seconds = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency };

            if (!GetSystemTimes(out ulong idle, out ulong kernel, out ulong user)) throw new Win32Exception();
            c.CpuIdle = idle;
            c.CpuTotal = kernel + user; // kernel time already includes idle time

            var memory = new MemoryStatusEx { Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx)) };
            if (!GlobalMemoryStatusEx(ref memory)) throw new Win32Exception();
            c.MemoryTotal = memory.TotalPhys;
            c.MemoryAvailable = memory.AvailPhys;

            ReadAdapters(c.Adapters);
            return c;
        }

        /// <summary>
        /// Physical adapters only: VPNs and virtual switches pass the same bytes through a physical adapter,
        /// so counting them too would double the numbers. Falls back to virtual ones if that is all there is.
        /// </summary>
        private static void ReadAdapters(Dictionary<ulong, AdapterBytes> physical)
        {
            if (GetIfTable2(out IntPtr table) != 0) return; // no network numbers beats no numbers at all
            try
            {
                var others = new Dictionary<ulong, AdapterBytes>();
                int count = Marshal.ReadInt32(table), size = Marshal.SizeOf(typeof(MibIfRow2));
                for (int i = 0; i < count; i++)
                {
                    // The rows start 8 bytes in: the count, then padding up to their alignment.
                    var row = (MibIfRow2)Marshal.PtrToStructure(new IntPtr(table.ToInt64() + 8 + (long)i * size), typeof(MibIfRow2));
                    if (row.OperStatus != IfOperStatusUp || row.Type == IfTypeLoopback || row.Type == IfTypeTunnel) continue;
                    if ((row.Flags & FilterInterface) != 0) continue;
                    ((row.Flags & HardwareInterface) != 0 ? physical : others)[row.Luid] = new AdapterBytes { Received = row.InOctets, Sent = row.OutOctets };
                }
                if (physical.Count > 0) return;
                foreach (KeyValuePair<ulong, AdapterBytes> a in others) physical[a.Key] = a.Value;
            }
            finally { FreeMibTable(table); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }

        /// <summary>MIB_IF_ROW2 (netioapi.h), only the fields used here. The layout is the same on x86, x64 and ARM64.</summary>
        [StructLayout(LayoutKind.Explicit, Size = 1352)]
        internal struct MibIfRow2
        {
            [FieldOffset(0)] public ulong Luid;
            [FieldOffset(1128)] public uint Type;
            [FieldOffset(1152)] public byte Flags;
            [FieldOffset(1156)] public int OperStatus;
            [FieldOffset(1208)] public ulong InOctets;
            [FieldOffset(1280)] public ulong OutOctets;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

        [DllImport("iphlpapi.dll")]
        private static extern int GetIfTable2(out IntPtr table);

        [DllImport("iphlpapi.dll")]
        private static extern void FreeMibTable(IntPtr table);
    }
}
