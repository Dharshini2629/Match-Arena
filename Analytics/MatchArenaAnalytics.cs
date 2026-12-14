
using System;
using System.Collections.Generic;
using System.Linq;
using MatchArena.Entities;

namespace MatchArena.Analytics
{
    public class MatchArenaAnalytics
    {
        // Existing analytics properties
        public int TotalPlayers { get; set; }
        public int WaitingPlayers { get; set; }
        public int TotalMatches { get; set; }
        public int CompletedMatches { get; set; }
        public int InProgressMatches { get; set; }
        public int TotalMatchResults { get; set; }
        public int ActiveBans { get; set; }

        public Dictionary<string, int> WaitingPlayersByRegion
        { get; set; } =
            new Dictionary<string, int>();


        // ==========================================
        // 1. GET PLAYERS BY STATUS
        // ==========================================

        public static List<Player> GetPlayersByStatus(
            IEnumerable<Player>? players,
            string status)
        {
            if (players == null || string.IsNullOrWhiteSpace(status))
                return new List<Player>();

            return players
                .Where(p =>
                    p != null &&
                    string.Equals(
                        p.Status,
                        status,
                        StringComparison.OrdinalIgnoreCase))
                .ToList();
        }


        // ==========================================
        // 2. GET QUEUE DEPTH BY REGION
        // ==========================================

        public static Dictionary<string, int> GetQueueDepthByRegion(
            IEnumerable<MatchmakingQueue>? entries)
        {
            if (entries == null)
                return new Dictionary<string, int>(
                    StringComparer.OrdinalIgnoreCase);

            return entries
                .Where(e =>
                    e != null &&
                    !string.IsNullOrWhiteSpace(e.Region))
                .GroupBy(
                    e => e.Region,
                    StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => group.Count(),
                    StringComparer.OrdinalIgnoreCase);
        }


        // ==========================================
        // 3. GET LONG WAITING PLAYERS
        // ==========================================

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
                .Where(e =>
                    e != null &&
                    string.Equals(
                        e.Status,
                        "Waiting",
                        StringComparison.OrdinalIgnoreCase) &&
                    now >= e.JoinedAt &&
                    now - e.JoinedAt >= threshold)
                .OrderBy(e => e.JoinedAt)
                .ToList();
        }


        // ==========================================
        // 4. GET TOP PLAYERS
        // ==========================================

        public static List<Player> GetTopPlayers(
            IEnumerable<Player>? players,
            int topN)
        {
            if (players == null || topN <= 0)
                return new List<Player>();

            return players
                .Where(p => p != null)
                .OrderByDescending(p => p.SkillRating)
                .ThenBy(p => p.PlayerID)
                .Take(topN)
                .ToList();
        }
    }
}
