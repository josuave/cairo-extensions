using System.Collections.Generic;
using System.Linq;

namespace CairoDesktop.SystemStats
{
    /// <summary>The last couple of minutes of samples, oldest first, for the graphs.</summary>
    public sealed class StatsHistory
    {
        public const int Capacity = 60;

        private readonly Queue<Sample> _samples = new Queue<Sample>();

        public Sample Latest { get; private set; }

        public void Add(Sample s)
        {
            _samples.Enqueue(s);
            if (_samples.Count > Capacity) _samples.Dequeue();
            Latest = s;
        }

        public double[] Cpu() => _samples.Select(s => s.CpuPercent).ToArray();
        public double[] Memory() => _samples.Select(s => s.MemoryPercent).ToArray();
        public double[] Down() => _samples.Select(s => s.DownPerSecond).ToArray();
        public double[] Up() => _samples.Select(s => s.UpPerSecond).ToArray();

        /// <summary>Top of the network graph: the busiest moment, but never so low that background chatter fills the graph.</summary>
        public double NetworkScale() =>
            _samples.Select(s => s.DownPerSecond > s.UpPerSecond ? s.DownPerSecond : s.UpPerSecond).Concat(new[] { 100.0 * 1024 }).Max();
    }
}
