using System.Collections.Generic;

namespace CairoDesktop.SystemStats
{
    /// <summary>Bytes an adapter has moved since it came up.</summary>
    public struct AdapterBytes
    {
        public ulong Received;
        public ulong Sent;
    }

    /// <summary>Raw, ever-growing system counters read at one moment.</summary>
    public sealed class RawCounters
    {
        /// <summary>When it was read, from a monotonic clock.</summary>
        public double Seconds;
        public ulong CpuIdle;
        /// <summary>Kernel + user time, idle included.</summary>
        public ulong CpuTotal;
        public ulong MemoryTotal;
        public ulong MemoryAvailable;
        /// <summary>By adapter id, so an adapter coming or going doesn't look like traffic.</summary>
        public Dictionary<ulong, AdapterBytes> Adapters = new Dictionary<ulong, AdapterBytes>();
    }

    public interface ICounterSource
    {
        RawCounters Read();
    }

    /// <summary>What the user sees: usage between two reads.</summary>
    public sealed class Sample
    {
        public double CpuPercent;
        public ulong MemoryUsed;
        public ulong MemoryTotal;
        public double DownPerSecond;
        public double UpPerSecond;

        public double MemoryPercent => MemoryTotal == 0 ? 0 : 100.0 * MemoryUsed / MemoryTotal;

        public static Sample Between(RawCounters before, RawCounters now)
        {
            var s = new Sample
            {
                MemoryTotal = now.MemoryTotal,
                MemoryUsed = now.MemoryTotal > now.MemoryAvailable ? now.MemoryTotal - now.MemoryAvailable : 0,
            };

            ulong total = Delta(before.CpuTotal, now.CpuTotal), idle = Delta(before.CpuIdle, now.CpuIdle);
            if (total > 0 && idle <= total) s.CpuPercent = 100.0 * (total - idle) / total;

            double seconds = now.Seconds - before.Seconds;
            if (seconds > 0)
            {
                double down = 0, up = 0;
                foreach (KeyValuePair<ulong, AdapterBytes> a in now.Adapters)
                {
                    if (!before.Adapters.TryGetValue(a.Key, out AdapterBytes old)) continue; // just connected: no baseline yet
                    down += Delta(old.Received, a.Value.Received);
                    up += Delta(old.Sent, a.Value.Sent);
                }
                s.DownPerSecond = down / seconds;
                s.UpPerSecond = up / seconds;
            }
            return s;
        }

        /// <summary>A counter that went backwards was reset (adapter restarted): count nothing.</summary>
        private static ulong Delta(ulong before, ulong now) => now > before ? now - before : 0;
    }
}
