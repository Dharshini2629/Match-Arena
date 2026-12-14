using System;
using System.Collections.Generic;
using MatchArena.Entities;
using MatchArena.Services;

namespace MatchArena.Strategies
{
    public static class StrategyDemo
    {
        private static readonly Dictionary<int, string> _playerNames =
            new Dictionary<int, string>
            {
                { 101, "Dharsh" },
                { 102, "Laksh" },
                { 103, "Rocky" },
                { 104, "Dharsh" }
            };

        public static void Run()
        {
            DateTime now = DateTime.UtcNow;
            List<MatchmakingQueue> queue = new List<MatchmakingQueue>
            {
                new MatchmakingQueue(1, 101, "Chennai", 1000, now, "Waiting"),
                new MatchmakingQueue(2, 102, "Chennai", 1040, now, "Waiting"),
                new MatchmakingQueue(3, 103, "Chennai", 1200, now, "Waiting"),
                new MatchmakingQueue(4, 104, "Chennai", 1450, now, "Waiting")
            };

            DisplayMatches(queue, new RankedStrategy());
            DisplayMatches(queue, new CasualStrategy());
        }

        private static void DisplayMatches(
            List<MatchmakingQueue> originalQueue,
            MatchmakingStrategy strategy)
        {
            List<MatchmakingQueue> queue = originalQueue
                .ConvertAll(entry => new MatchmakingQueue(
                    entry.QueueEntryID,
                    entry.PlayerID,
                    entry.Region,
                    entry.SkillRating,
                    entry.JoinedAt,
                    entry.Status));

            var result = new MatchmakingService().FormMatches(queue, strategy);

            Console.WriteLine();
            Console.WriteLine(
                strategy.StrategyName + " strategy (skill band +/-" +
                strategy.SkillDifferenceLimit + ")");

            if (result.Matches.Count == 0)
            {
                Console.WriteLine("No compatible players found.");
                return;
            }

            foreach (Matche match in result.Matches)
            {
                Console.WriteLine(
                    "Match " + match.MatchID + " in " + match.Region);

                foreach (MatchParticipant participant in result.Participants)
                {
                    if (participant.MatchID == match.MatchID)
                    {
                        Console.WriteLine(
                            "  " + _playerNames.GetValueOrDefault(
                                participant.PlayerID,
                                "Player " + participant.PlayerID) +
                            " - " + participant.Team);
                    }
                }
            }
        }
    }
}
