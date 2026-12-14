
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using MatchArena.dao;
using MatchArena.Entities;

namespace MatchArena.Tests
{
    public class MatchArenaPerformanceTests
    {
        public static async Task RunPerformanceTest()
        {
            const int totalPlayers = 2000;

            string[] regions =
            {
                "PerfSouth",
                "PerfNorth",
                "PerfEast",
                "PerfWest",
                "PerfCentral"
            };

            using MatchArenaServiceImpl service =
                new MatchArenaServiceImpl();

            // Record the existing database totals.
            var initialAnalytics = service.GetAnalyticsSnapshot();
            int initialPlayerCount = initialAnalytics.TotalPlayers;
            int initialWaitingPlayers = initialAnalytics.WaitingPlayers;

            // Unique username prefix for this test run.
            string runId = Guid.NewGuid().ToString("N").Substring(0, 8);

            TextWriter originalOutput = Console.Out;

            Stopwatch setupWatch = new Stopwatch();
            Stopwatch processingWatch = new Stopwatch();

            int totalMatches = 0;

            try
            {
                Console.SetOut(TextWriter.Null);

                // =====================================
                // 1. CREATE AND ENQUEUE 2000 PLAYERS
                // =====================================

                setupWatch.Start();

                for (int i = 1; i <= totalPlayers; i++)
                {
                    string region =
                        regions[(i - 1) % regions.Length];

                    Player player = new Player(
                        0, // Let SQL Server generate PlayerID
                        $"Perf{runId}_{i}",
                        region,
                        1000,
                        "Online"
                    );

                    service.AddPlayer(player);
                    Console.Error.WriteLine( $"Testing PlayerID: {player.PlayerID}, Username: {player.Username}");
                    // Use the generated PlayerID.
                    service.EnqueuePlayer(player.PlayerID, region);
                }

                setupWatch.Stop();

                // =====================================
                // 2. PROCESS REGIONAL QUEUES
                // =====================================

                processingWatch.Start();

                while (true)
                {
                    var formedMatches =
                        await service.ProcessRegionalQueuesConcurrentlyAsync();

                    if (formedMatches.Count == 0)
                        break;

                    totalMatches += formedMatches.Count;
                }

                processingWatch.Stop();
            }
            finally
            {
                Console.SetOut(originalOutput);
            }

            // =====================================
            // 3. GET ANALYTICS
            // =====================================

            var analytics = service.GetAnalyticsSnapshot();

            // =====================================
            // 4. DISPLAY RESULTS
            // =====================================

            Console.WriteLine();
            Console.WriteLine("==============================================");
            Console.WriteLine("       SPRINT 3 PERFORMANCE TEST");
            Console.WriteLine("==============================================");

            Console.WriteLine(
                "New players registered: " + totalPlayers);

            Console.WriteLine(
                "Existing players before test: " + initialPlayerCount);

            Console.WriteLine(
                "Total players after test: " + analytics.TotalPlayers);

            Console.WriteLine(
                "Number of test regions: " + regions.Length);

            Console.WriteLine(
                "Total matches formed: " + totalMatches);

            Console.WriteLine(
                "Waiting players before test: " + initialWaitingPlayers);

            Console.WriteLine(
                "Waiting players after test: " + analytics.WaitingPlayers);

            Console.WriteLine();

            Console.WriteLine(
                "Setup and enqueue time: " +
                setupWatch.Elapsed.TotalSeconds.ToString("F3") +
                " seconds");

            Console.WriteLine(
                "Queue processing time: " +
                processingWatch.Elapsed.TotalSeconds.ToString("F3") +
                " seconds");

            Console.WriteLine();

            // =====================================
            // 5. PERFORMANCE VALIDATION
            // =====================================

            bool playerCountPassed =
                analytics.TotalPlayers ==
                initialPlayerCount + totalPlayers;

            bool matchingPassed =
                totalMatches > 0 &&
                analytics.WaitingPlayers <= initialWaitingPlayers;

            bool performancePassed =
                processingWatch.Elapsed.TotalSeconds <= 15;

            Console.WriteLine("===== PERFORMANCE VALIDATION =====");

            Console.WriteLine(
                "Player registration: " +
                (playerCountPassed ? "PASS" : "FAIL"));

            Console.WriteLine(
                "Regional matchmaking: " +
                (matchingPassed ? "PASS" : "FAIL"));

            Console.WriteLine(
                "15-second performance target: " +
                (performancePassed ? "PASS" : "FAIL"));

            Console.WriteLine();

            if (playerCountPassed &&
                matchingPassed &&
                performancePassed)
            {
                Console.WriteLine(
                    "OVERALL RESULT: PERFORMANCE TEST PASSED");
            }
            else
            {
                Console.WriteLine(
                    "OVERALL RESULT: PERFORMANCE TEST FAILED");
            }

            Console.WriteLine("==============================================");
        }
    }
}
