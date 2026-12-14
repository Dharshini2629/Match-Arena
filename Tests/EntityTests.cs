using System;
using MatchArena.Entities;
using MatchArena.Strategies;
using System.Collections.Generic;
using MatchArena.Services;

namespace MatchArena.Tests
{
    public class EntityTests
    {
        public static void RunAllTests()
        {
            Console.WriteLine("\n===== ENTITY TESTING =====");

            TestPlayer();
            TestMatchmakingQueue();
            TestMatche();
            TestMatchParticipant();
            TestMatchResult();
            TestLeaderboardEntry();
            TestValidation();

            Console.WriteLine("\n===== STRATEGY TESTING =====");

            TestStrategies();

            Console.WriteLine("\nAll tests completed.");
        }

        // Player test
        private static void TestPlayer()
        {
            Player p1 = new Player();

            Player p2 = new Player(
                1, "Dharsh", "Chennai", 1200, "Online");

            Console.WriteLine(
                "Player: " + p2.Username +
                " | Rating: " + p2.SkillRating);

            p2.SkillRating = 1300;

            Console.WriteLine(
                "Player property update: " +
                p2.SkillRating);

            Console.WriteLine("Player constructors: PASS");
        }

        // MatchmakingQueue test
        private static void TestMatchmakingQueue()
        {
            MatchmakingQueue q1 = new MatchmakingQueue();

            MatchmakingQueue q2 = new MatchmakingQueue(
                1, 1, "Mumbai", 1200, DateTime.Now, "Waiting");

            Console.WriteLine(
                "Queue Entry: " + q2.QueueEntryID);

            Console.WriteLine(
                "Queue constructors: PASS");
        }

        // Matche test
        private static void TestMatche()
        {
            Matche m1 = new Matche();

            Matche m2 = new Matche(
                1, "Banglore", DateTime.Now, "InProgress");

            Console.WriteLine(
                "Match ID: " + m2.MatchID);

            Console.WriteLine(
                "Match constructors: PASS");
        }

        // MatchParticipant test
        private static void TestMatchParticipant()
        {
            MatchParticipant mp1 = new MatchParticipant();

            MatchParticipant mp2 = new MatchParticipant(
                1, 1, 1, "Team A");

            Console.WriteLine(
                "Participant Team: " + mp2.Team);

            Console.WriteLine(
                "MatchParticipant constructors: PASS");
        }

        // MatchResult test
        private static void TestMatchResult()
        {
            MatchResult r1 = new MatchResult();

            MatchResult r2 = new MatchResult(
                1, 1, "Team A", DateTime.Now);

            Console.WriteLine(
                "Winning Team: " + r2.WinningTeam);

            Console.WriteLine(
                "MatchResult constructors: PASS");
        }

        // LeaderboardEntry test
        private static void TestLeaderboardEntry()
        {
            LeaderboardEntry l1 = new LeaderboardEntry();

            LeaderboardEntry l2 = new LeaderboardEntry(
                1, 1, 1500, DateTime.Now);

            Console.WriteLine(
                "Leaderboard Rating: " + l2.SkillRating);

            Console.WriteLine(
                "LeaderboardEntry constructors: PASS");
        }

        // Validation test
        private static void TestValidation()
        {
            try
            {
                Player player = new Player();
                player.SkillRating = -100;

                Console.WriteLine("Negative rating: FAIL");
            }
            catch (ArgumentException)
            {
                Console.WriteLine(
                    "Negative rating validation: PASS");
            }

            try
            {
                Player player = new Player();
                player.Username = "";

                Console.WriteLine("Empty username: FAIL");
            }
            catch (ArgumentException)
            {
                Console.WriteLine(
                    "Empty username validation: PASS");
            }

            try
            {
                MatchmakingQueue queue =
                    new MatchmakingQueue();

                queue.Region = "";

                Console.WriteLine("Empty region: FAIL");
            }
            catch (ArgumentException)
            {
                Console.WriteLine(
                    "Empty region validation: PASS");
            }
        }

        // Strategy test

        private static void TestStrategies()
        {
            MatchmakingStrategy ranked = new RankedStrategy();
            MatchmakingStrategy casual = new CasualStrategy();

            DateTime joinedAt = DateTime.UtcNow;
            List<MatchmakingQueue> queue = new List<MatchmakingQueue>
            {
                new MatchmakingQueue(1, 1, "Chennai", 1000, joinedAt, "Waiting"),
                new MatchmakingQueue(2, 2, "Chennai", 1040, joinedAt, "Waiting"),
                new MatchmakingQueue(3, 3, "Chennai", 1200, joinedAt, "Waiting"),
                new MatchmakingQueue(4, 4, "Chennai", 1450, joinedAt, "Waiting")
            };

            MatchmakingService service = new MatchmakingService();
            var rankedMatches = service.FormMatches(
                CloneQueue(queue), ranked);
            var casualMatches = service.FormMatches(
                CloneQueue(queue), casual);

            Console.WriteLine("Ranked matches: " +
                rankedMatches.Matches.Count);
            Console.WriteLine("Casual matches: " +
                casualMatches.Matches.Count);

            if (rankedMatches.Matches.Count == 1 &&
                casualMatches.Matches.Count == 2)
            {
                Console.WriteLine(
                    "Polymorphism and matchmaking test: PASS");
            }
            else
            {
                Console.WriteLine(
                    "Polymorphism and matchmaking test: FAIL");
            }
        }

        private static List<MatchmakingQueue> CloneQueue(
            List<MatchmakingQueue> queue)
        {
            return queue.ConvertAll(entry => new MatchmakingQueue(
                entry.QueueEntryID,
                entry.PlayerID,
                entry.Region,
                entry.SkillRating,
                entry.JoinedAt,
                entry.Status));
        }

    }
}
