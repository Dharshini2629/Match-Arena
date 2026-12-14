
using System;
using System.Collections.Generic;
using MatchArena.Entities;
using MatchArena.Analytics;

namespace MatchArena.Tests
{
    public static class InMemoryAnalyticsTests
    {
        public static void RunAllTests()
        {
            Console.WriteLine();
            Console.WriteLine("==============================================");
            Console.WriteLine("       IN-MEMORY ANALYTICS TESTING");
            Console.WriteLine("==============================================");

            TestGetPlayersByStatus();
            TestGetQueueDepthByRegion();
            TestGetLongWaitingPlayers();
            TestGetTopPlayers();

            Console.WriteLine();
            Console.WriteLine("===== ALL ANALYTICS TESTS COMPLETED =====");
        }

        private static void PrintResult(
            string testName,
            bool passed)
        {
            Console.WriteLine(
                testName + ": " +
                (passed ? "PASS" : "FAIL"));
        }


        // ==========================================
        // TEST 1: GET PLAYERS BY STATUS
        // ==========================================

        private static void TestGetPlayersByStatus()
        {
            Console.WriteLine();
            Console.WriteLine("1. GET PLAYERS BY STATUS TEST");

            List<Player> players = new List<Player>
            {
                new Player(1, "Dharsh", "Chennai", 1000, "Online"),
                new Player(2, "Laksh", "Chennai", 1100, "Offline"),
                new Player(3, "Rocky", "Mumbai", 1200, "Online"),
                new Player(4, "Dharsh", "Banglore", 1300, "Offline")
            };

            List<Player> result =
                MatchArenaAnalytics.GetPlayersByStatus(
                    players, "Online");

            PrintResult(
                "Filter online players",
                result.Count == 2);

            PrintResult(
                "Status comparison ignores case",
                MatchArenaAnalytics.GetPlayersByStatus(
                    players, "online").Count == 2);

            PrintResult(
                "Empty collection handling",
                MatchArenaAnalytics.GetPlayersByStatus(
                    new List<Player>(), "Online").Count == 0);

            PrintResult(
                "Null collection handling",
                MatchArenaAnalytics.GetPlayersByStatus(
                    null, "Online").Count == 0);
        }


        // ==========================================
        // TEST 2: GET QUEUE DEPTH BY REGION
        // ==========================================

        private static void TestGetQueueDepthByRegion()
        {
            Console.WriteLine();
            Console.WriteLine("2. GET QUEUE DEPTH BY REGION TEST");

            DateTime now = DateTime.Now;

            List<MatchmakingQueue> entries =
                new List<MatchmakingQueue>
                {
                    new MatchmakingQueue(
                        1, 1, "Chennai", 1000,
                        now, "Waiting"),

                    new MatchmakingQueue(
                        2, 2, "Chennai", 1050,
                        now, "Waiting"),

                    new MatchmakingQueue(
                        3, 3, "Mumbai", 1100,
                        now, "Waiting"),

                    new MatchmakingQueue(
                        4, 4, "Banglore", 1150,
                        now, "Waiting")
                };

            Dictionary<string, int> result =
                MatchArenaAnalytics.GetQueueDepthByRegion(
                    entries);

            PrintResult(
                "Chennai queue count",
                result.ContainsKey("Chennai") &&
                result["Chennai"] == 2);

            PrintResult(
                "Mumbai queue count",
                result.ContainsKey("Mumbai") &&
                result["Mumbai"] == 1);

            PrintResult(
                "Banglore queue count",
                result.ContainsKey("Banglore") &&
                result["Banglore"] == 1);

            PrintResult(
                "Empty collection handling",
                MatchArenaAnalytics.GetQueueDepthByRegion(
                    new List<MatchmakingQueue>()).Count == 0);

            PrintResult(
                "Null collection handling",
                MatchArenaAnalytics.GetQueueDepthByRegion(
                    null).Count == 0);
        }


        // ==========================================
        // TEST 3: GET LONG WAITING PLAYERS
        // ==========================================

        private static void TestGetLongWaitingPlayers()
        {
            Console.WriteLine();
            Console.WriteLine("3. GET LONG WAITING PLAYERS TEST");

            DateTime now = DateTime.Now;

            List<MatchmakingQueue> entries =
                new List<MatchmakingQueue>
                {
                    new MatchmakingQueue(
                        1, 1, "Chennai", 1000,
                        now.AddMinutes(-15), "Waiting"),

                    new MatchmakingQueue(
                        2, 2, "Chennai", 1050,
                        now.AddMinutes(-10), "Waiting"),

                    new MatchmakingQueue(
                        3, 3, "Mumbai", 1100,
                        now.AddMinutes(-2), "Waiting"),

                    new MatchmakingQueue(
                        4, 4, "Mumbai", 1150,
                        now.AddMinutes(2), "Waiting"),

                    new MatchmakingQueue(
                        5, 5, "Banglore", 1200,
                        now.AddMinutes(-20), "Cancelled")
                };

            List<MatchmakingQueue> result =
                MatchArenaAnalytics.GetLongWaitingPlayers(
                    entries,
                    now,
                    TimeSpan.FromMinutes(5));

            PrintResult(
                "Long waiting players identified",
                result.Count == 2);

            PrintResult(
                "Oldest waiting player comes first",
                result.Count == 2 &&
                result[0].QueueEntryID == 1);

            PrintResult(
                "Empty collection handling",
                MatchArenaAnalytics.GetLongWaitingPlayers(
                    new List<MatchmakingQueue>(),
                    now,
                    TimeSpan.FromMinutes(5)).Count == 0);

            PrintResult(
                "Null collection handling",
                MatchArenaAnalytics.GetLongWaitingPlayers(
                    null,
                    now,
                    TimeSpan.FromMinutes(5)).Count == 0);

            bool negativeThresholdRejected = false;

            try
            {
                MatchArenaAnalytics.GetLongWaitingPlayers(
                    entries,
                    now,
                    TimeSpan.FromMinutes(-1));
            }
            catch (ArgumentOutOfRangeException)
            {
                negativeThresholdRejected = true;
            }

            PrintResult(
                "Negative threshold validation",
                negativeThresholdRejected);
        }


        // ==========================================
        // TEST 4: GET TOP PLAYERS
        // ==========================================

        private static void TestGetTopPlayers()
        {
            Console.WriteLine();
            Console.WriteLine("4. GET TOP PLAYERS TEST");

            List<Player> players = new List<Player>
            {
                new Player(1, "Dharsh", "Chennai", 1000, "Online"),
                new Player(2, "Laksh", "Mumbai", 1500, "Online"),
                new Player(3, "Rocky", "Banglore", 1200, "Online"),
                new Player(4, "Dharsh", "Chennai", 1800, "Online")
            };

            List<Player> result =
                MatchArenaAnalytics.GetTopPlayers(
                    players, 2);

            PrintResult(
                "Top two players selected",
                result.Count == 2);

            PrintResult(
                "Descending skill-rating order",
                result.Count == 2 &&
                result[0].SkillRating == 1800 &&
                result[1].SkillRating == 1500);

            PrintResult(
                "Empty collection handling",
                MatchArenaAnalytics.GetTopPlayers(
                    new List<Player>(), 2).Count == 0);

            PrintResult(
                "Null collection handling",
                MatchArenaAnalytics.GetTopPlayers(
                    null, 2).Count == 0);

            PrintResult(
                "Zero topN handling",
                MatchArenaAnalytics.GetTopPlayers(
                    players, 0).Count == 0);

            PrintResult(
                "Negative topN handling",
                MatchArenaAnalytics.GetTopPlayers(
                    players, -1).Count == 0);
        }
    }
}
