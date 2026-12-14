using System;
using System.Collections.Generic;
using System.Linq;
using MatchArena.Entities;
using MatchArena.Pipeline;

namespace MatchArena.Analytics
{
    public sealed class RegionalDashboardSnapshot
    {
        public string Region { get; }
        public int QueueDepth { get; }
        public TimeSpan AverageWaitingTime { get; }
        public IReadOnlyList<Player> TopPlayers { get; }

        public RegionalDashboardSnapshot(
            string region,
            int queueDepth,
            TimeSpan averageWaitingTime,
            IReadOnlyList<Player> topPlayers)
        {
            Region = region;
            QueueDepth = queueDepth;
            AverageWaitingTime = averageWaitingTime;
            TopPlayers = topPlayers;
        }
    }

    public sealed class MatchmakingDashboardSnapshot
    {
        public DateTime CapturedAt { get; }
        public IReadOnlyList<RegionalDashboardSnapshot> Regions { get; }
        public long MatchesFormedLastMinute { get; }
        public long TotalMatchesFormed { get; }
        public TimeSpan AverageMatchLatency { get; }
        public TimeSpan MinimumMatchLatency { get; }
        public TimeSpan MaximumMatchLatency { get; }
        public TimeSpan Percentile95MatchLatency { get; }
        public IReadOnlyList<PlayerMatchLatency> IndividualMatchLatencies
        { get; }

        public MatchmakingDashboardSnapshot(
            DateTime capturedAt,
            IReadOnlyList<RegionalDashboardSnapshot> regions,
            long matchesFormedLastMinute,
            long totalMatchesFormed,
            IReadOnlyList<PlayerMatchLatency> individualMatchLatencies)
        {
            ArgumentNullException.ThrowIfNull(individualMatchLatencies);

            CapturedAt = capturedAt;
            Regions = regions;
            MatchesFormedLastMinute = matchesFormedLastMinute;
            TotalMatchesFormed = totalMatchesFormed;
            PlayerMatchLatency[] samples = individualMatchLatencies
                .OrderBy(sample => sample.Latency)
                .ToArray();
            IndividualMatchLatencies = Array.AsReadOnly(samples);
            if (samples.Length == 0)
                return;

            AverageMatchLatency = TimeSpan.FromTicks((long)samples.Average(
                sample => sample.Latency.Ticks));
            MinimumMatchLatency = samples[0].Latency;
            MaximumMatchLatency = samples[samples.Length - 1].Latency;
            int percentileIndex = (int)Math.Ceiling(samples.Length * 0.95) - 1;
            Percentile95MatchLatency = samples[percentileIndex].Latency;
        }
    }
}
