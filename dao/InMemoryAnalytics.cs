using System;
using System.Collections.Generic;
using System.Linq;
using MatchArena.Entities;

namespace MatchArena.dao
{
    public static class InMemoryAnalytics
    {
        public static List<Player> GetPlayersByStatus(
            IEnumerable<Player>? players,
            string status)
        {
            if (string.IsNullOrWhiteSpace(status))
                throw new ArgumentException("Status cannot be empty.");

            if (players == null)
                return new List<Player>();

            return players
                .Where(player => player != null &&
                    string.Equals(
                        player.Status,
                        status,
                        StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        public static Dictionary<string, int> GetQueueDepthByRegion(
            IEnumerable<MatchmakingQueue>? entries)
        {
            Dictionary<string, int> queueDepth =
                new Dictionary<string, int>(
                    StringComparer.OrdinalIgnoreCase);

            if (entries == null)
                return queueDepth;

            foreach (MatchmakingQueue entry in entries)
            {
                if (entry == null ||
                    string.IsNullOrWhiteSpace(entry.Region))
                {
                    continue;
                }

                if (queueDepth.ContainsKey(entry.Region))
                    queueDepth[entry.Region]++;
                else
                    queueDepth[entry.Region] = 1;
            }

            return queueDepth;
        }

        public static List<MatchmakingQueue> GetLongWaitingPlayers(
            IEnumerable<MatchmakingQueue>? entries,
            DateTime now,
            TimeSpan threshold)
        {
            if (threshold < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(
                    nameof(threshold),
                    "Threshold cannot be negative.");

            if (entries == null)
                return new List<MatchmakingQueue>();

            return entries
                .Where(entry => entry != null &&
                    string.Equals(
                        entry.Status,
                        "Waiting",
                        StringComparison.OrdinalIgnoreCase) &&
                    now >= entry.JoinedAt &&
                    now - entry.JoinedAt >= threshold)
                .ToList();
        }

        public static List<Player> GetTopPlayers(
            IEnumerable<Player>? players,
            int topN)
        {
            if (players == null || topN <= 0)
                return new List<Player>();

            return players
                .Where(player => player != null)
                .OrderByDescending(player => player.SkillRating)
                .Take(topN)
                .ToList();
        }
    }
}
