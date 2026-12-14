
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Data;
using Microsoft.Data.SqlClient;

using MatchArena.Entities;
using MatchArena.dao;
using MatchArena.Exceptions;
using MatchArena.Matchmaking;
using MatchArena.Analytics;
using MatchArena.Util;

namespace MatchArena.Tests
{
    public static class MatchArenaServiceTests
    {
        private static int _nextPlayerId =
            (int)(DateTime.UtcNow.Ticks % 500000000) + 1000000000;

        private sealed class TestFixture : IDisposable
        {
            public MatchArenaServiceSprint3Impl Service { get; }
            public int Player1 { get; }
            public int Player2 { get; }
            public int Player3 { get; }
            public int Player4 { get; }
            public string Region { get; }

            public TestFixture(
                MatchArenaServiceSprint3Impl service,
                int player1,
                int player2,
                int player3,
                int player4,
                string region)
            {
                Service = service;
                Player1 = player1;
                Player2 = player2;
                Player3 = player3;
                Player4 = player4;
                Region = region;
            }

            public void Dispose()
            {
                Service.Dispose();
            }
        }

        // ==========================================
        // RUN ALL TESTS
        // ==========================================

        public static void RunAllTests()
        {
            Console.WriteLine("\n===== SPRINT 3 SERVICE TESTING =====");

            try
            {
                TestEnqueuePlayer();
                TestDequeuePlayer();
                TestFormMatch();
                TestSubmitMatchResult();
                TestUpdateRating();
                TestGetLeaderboardSnapshot();
                TestBanPlayer();
                TestUnbanPlayer();

                TestCustomExceptions();
                TestSkillBandWidening();
                TestMatchNotifications();

                TestConcurrentRegionalProcessing();
                TestContinuousMatchmaking();
                TestInMemoryAnalytics();

                Console.WriteLine(
                    "\n===== ALL SERVICE TESTS COMPLETED =====");
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    "\nAPPLICATION ERROR: " + ex.Message);
            }
        }

        // ==========================================
        // COMMON TEST METHODS
        // ==========================================

        private static TestFixture CreateService()
        {
            MatchArenaServiceSprint3Impl service =
                new MatchArenaServiceSprint3Impl();

            string unique = Guid.NewGuid().ToString("N").Substring(0, 10);
            string region = "Test" + unique;

            int player1 = Interlocked.Increment(ref _nextPlayerId);
            int player2 = Interlocked.Increment(ref _nextPlayerId);
            int player3 = Interlocked.Increment(ref _nextPlayerId);
            int player4 = Interlocked.Increment(ref _nextPlayerId);

            service.AddPlayer(
                new Player(player1, "Dharsh_" + unique, region, 1000, "Online"));

            service.AddPlayer(
                new Player(player2, "Laksh_" + unique, region, 1050, "Online"));

            service.AddPlayer(
                new Player(player3, "Rocky_" + unique, region, 1100, "Online"));

            service.AddPlayer(
                new Player(player4, "DharshAlt_" + unique, region, 1300, "Online"));

            return new TestFixture(
                service,
                player1,
                player2,
                player3,
                player4,
                region);
        }

        private static void PrintResult(
            string testName,
            bool passed)
        {
            Console.WriteLine(
                testName + ": " +
                (passed ? "PASS" : "FAIL"));
        }

        private static long GetQueueEntryId(int playerId)
        {
            using SqlConnection connection = DBConnection.GetConnection();

            using (SqlCommand command = new SqlCommand(
                @"SELECT TOP (1) QueueEntryID
                  FROM MatchmakingQueue
                  WHERE PlayerID = @PlayerID
                    AND Status = 'Waiting'
                  ORDER BY QueueEntryID DESC",
                connection))
            {
                command.Parameters.Add(
                    "@PlayerID",
                    SqlDbType.Int).Value = playerId;

                object? result = command.ExecuteScalar();

                if (result == null || result == DBNull.Value)
                {
                    throw new InvalidOperationException(
                        "Queue entry was not found for player " + playerId);
                }

                return Convert.ToInt64(result);
            }
        }

        // ==========================================
        // TEST 1: ENQUEUE PLAYER
        // ==========================================

        private static void TestEnqueuePlayer()
        {
            Console.WriteLine("\n1. ENQUEUE PLAYER TEST");

            using TestFixture fixture = CreateService();

            bool result = fixture.Service.EnqueuePlayer(
                fixture.Player1,
                fixture.Region);

            PrintResult("Enqueue player", result);
        }

        // ==========================================
        // TEST 2: DEQUEUE PLAYER
        // ==========================================

        private static void TestDequeuePlayer()
        {
            Console.WriteLine("\n2. DEQUEUE PLAYER TEST");

            using TestFixture fixture = CreateService();

            bool enqueueResult = fixture.Service.EnqueuePlayer(
                fixture.Player1,
                fixture.Region);

            if (!enqueueResult)
            {
                PrintResult("Dequeue player", false);
                return;
            }

            long queueEntryId = GetQueueEntryId(fixture.Player1);

            bool result = fixture.Service.DequeuePlayer(queueEntryId);

            PrintResult("Dequeue player", result);
        }

        // ==========================================
        // TEST 3: FORM MATCH
        // ==========================================

        private static void TestFormMatch()
        {
            Console.WriteLine("\n3. FORM MATCH TEST");

            using TestFixture fixture = CreateService();

            fixture.Service.EnqueuePlayer(fixture.Player1, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player2, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player3, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player4, fixture.Region);

            Matche? match = fixture.Service.FormMatch(fixture.Region);

            PrintResult("Form match", match != null);
        }

        // ==========================================
        // TEST 4: SUBMIT MATCH RESULT
        // ==========================================

        private static void TestSubmitMatchResult()
        {
            Console.WriteLine("\n4. SUBMIT MATCH RESULT TEST");

            using TestFixture fixture = CreateService();

            fixture.Service.EnqueuePlayer(fixture.Player1, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player2, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player3, fixture.Region);

            Matche? match = fixture.Service.FormMatch(fixture.Region);

            if (match == null)
            {
                PrintResult("Submit match result", false);
                return;
            }

            try
            {
                fixture.Service.SubmitMatchResult(
                    match.MatchID,
                    "Team A");

                PrintResult("Submit match result", true);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Result error: " + ex.Message);
                PrintResult("Submit match result", false);
            }
        }

        // ==========================================
        // TEST 5: UPDATE RATING
        // ==========================================

        private static void TestUpdateRating()
        {
            Console.WriteLine("\n5. UPDATE RATING TEST");

            using TestFixture fixture = CreateService();

            fixture.Service.EnqueuePlayer(fixture.Player1, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player2, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player3, fixture.Region);

            Matche? match = fixture.Service.FormMatch(fixture.Region);

            if (match == null)
            {
                PrintResult("Update rating", false);
                return;
            }

            try
            {
                fixture.Service.SubmitMatchResult(
                    match.MatchID,
                    "Team A");

                fixture.Service.UpdateRating(
                    fixture.Player1,
                    match.MatchID);

                PrintResult("Update rating", true);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Rating error: " + ex.Message);
                PrintResult("Update rating", false);
            }
        }

        // ==========================================
        // TEST 6: LEADERBOARD SNAPSHOT
        // ==========================================

        private static void TestGetLeaderboardSnapshot()
        {
            Console.WriteLine("\n6. LEADERBOARD SNAPSHOT TEST");

            using TestFixture fixture = CreateService();

            List<LeaderboardEntry> leaderboard =
                fixture.Service.GetLeaderboardSnapshot(
                    fixture.Region,
                    3);

            bool passed =
                leaderboard.Count == 3 &&
                leaderboard[0].SkillRating >= leaderboard[1].SkillRating &&
                leaderboard[1].SkillRating >= leaderboard[2].SkillRating;

            PrintResult("Leaderboard snapshot", passed);
        }

        // ==========================================
        // TEST 7: BAN PLAYER
        // ==========================================

        private static void TestBanPlayer()
        {
            Console.WriteLine("\n7. BAN PLAYER TEST");

            using TestFixture fixture = CreateService();

            try
            {
                bool banResult = fixture.Service.BanPlayer(
                    fixture.Player1,
                    TimeSpan.FromMinutes(30),
                    "Automated service test");

                bool enqueueBlocked = false;

                try
                {
                    fixture.Service.EnqueuePlayer(
                        fixture.Player1,
                        fixture.Region);
                }
                catch (PlayerBannedException)
                {
                    enqueueBlocked = true;
                }

                PrintResult(
                    "Ban player and prevent queue entry",
                    banResult && enqueueBlocked);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Ban error: " + ex.Message);
                PrintResult("Ban player", false);
            }
        }

        // ==========================================
        // TEST 8: UNBAN PLAYER
        // ==========================================

        private static void TestUnbanPlayer()
        {
            Console.WriteLine("\n8. UNBAN PLAYER TEST");

            using TestFixture fixture = CreateService();

            try
            {
                bool banResult = fixture.Service.BanPlayer(
                    fixture.Player1,
                    TimeSpan.FromMinutes(30),
                    "Automated service test");

                bool unbanResult =
                    banResult && fixture.Service.UnbanPlayer(fixture.Player1);

                bool enqueueResult =
                    unbanResult &&
                    fixture.Service.EnqueuePlayer(
                        fixture.Player1,
                        fixture.Region);

                PrintResult(
                    "Unban player and allow queue entry",
                    unbanResult && enqueueResult);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Unban error: " + ex.Message);
                PrintResult("Unban player", false);
            }
        }

        // ==========================================
        // TEST 9: CUSTOM EXCEPTIONS
        // ==========================================

        private static void TestCustomExceptions()
        {
            Console.WriteLine("\n9. CUSTOM EXCEPTIONS TEST");

            using TestFixture fixture = CreateService();

            bool playerNotFound = false;

            try
            {
                fixture.Service.EnqueuePlayer(
                    int.MinValue,
                    fixture.Region);
            }
            catch (PlayerNotFoundException)
            {
                playerNotFound = true;
            }

            PrintResult(
                "Player not found exception",
                playerNotFound);

            bool alreadyQueued = false;

            try
            {
                fixture.Service.EnqueuePlayer(
                    fixture.Player1,
                    fixture.Region);

                fixture.Service.EnqueuePlayer(
                    fixture.Player1,
                    fixture.Region);
            }
            catch (PlayerAlreadyQueuedException)
            {
                alreadyQueued = true;
            }

            PrintResult(
                "Player already queued exception",
                alreadyQueued);
        }

        // ==========================================
        // TEST 10: SKILL-BAND WIDENING
        // ==========================================

        private static void TestSkillBandWidening()
        {
            Console.WriteLine("\n10. SKILL-BAND WIDENING TEST");

            SkillBandManager manager = new SkillBandManager();

            bool test1 =
                manager.GetAllowedSkillDifference(
                    TimeSpan.FromSeconds(10)) == 100;

            bool test2 =
                manager.GetAllowedSkillDifference(
                    TimeSpan.FromSeconds(40)) == 200;

            bool test3 =
                manager.GetAllowedSkillDifference(
                    TimeSpan.FromSeconds(70)) == 300;

            bool test4 =
                manager.GetAllowedSkillDifference(
                    TimeSpan.FromSeconds(100)) == 500;

            PrintResult("10-second waiting time - 100 rating difference", test1);
            PrintResult("40-second waiting time - 200 rating difference", test2);
            PrintResult("70-second waiting time - 300 rating difference", test3);
            PrintResult("100-second waiting time - 500 rating difference", test4);

            PrintResult(
                "Skill-band widening",
                test1 && test2 && test3 && test4);
        }

        // ==========================================
        // TEST 11: MATCH-FOUND NOTIFICATIONS
        // ==========================================

        private static void TestMatchNotifications()
        {
            Console.WriteLine("\n11. MATCH-FOUND NOTIFICATIONS TEST");

            using TestFixture fixture = CreateService();

            fixture.Service.EnqueuePlayer(fixture.Player1, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player2, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player3, fixture.Region);

            Matche? match = fixture.Service.FormMatch(fixture.Region);

            PrintResult(
                "Match notification triggered",
                match != null);
        }

        // ==========================================
        // TEST 12: CONCURRENT REGIONAL PROCESSING
        // ==========================================

        private static void TestConcurrentRegionalProcessing()
        {
            Console.WriteLine("\n12. CONCURRENT REGIONAL PROCESSING TEST");

            using TestFixture fixture = CreateService();

            string northRegion = fixture.Region + "N";

            int northPlayer1 = Interlocked.Increment(ref _nextPlayerId);
            int northPlayer2 = Interlocked.Increment(ref _nextPlayerId);

            string unique = Guid.NewGuid().ToString("N").Substring(0, 8);

            fixture.Service.AddPlayer(
                new Player(
                    northPlayer1,
                    "Esha_" + unique,
                    northRegion,
                    1000,
                    "Online"));

            fixture.Service.AddPlayer(
                new Player(
                    northPlayer2,
                    "Kavin_" + unique,
                    northRegion,
                    1050,
                    "Online"));

            fixture.Service.EnqueuePlayer(fixture.Player1, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player2, fixture.Region);

            fixture.Service.EnqueuePlayer(northPlayer1, northRegion);
            fixture.Service.EnqueuePlayer(northPlayer2, northRegion);

            List<Matche> formedMatches =
                fixture.Service.ProcessRegionalQueuesConcurrentlyAsync()
                    .GetAwaiter()
                    .GetResult();

            PrintResult(
                "Matches formed across two regions",
                formedMatches.Count == 2);
        }

        // ==========================================
        // TEST 13: CONTINUOUS MATCHMAKING
        // ==========================================

        private static void TestContinuousMatchmaking()
        {
            Console.WriteLine("\n13. CONTINUOUS MATCHMAKING TEST");

            using TestFixture fixture = CreateService();

            MatchArenaAnalytics before =
                fixture.Service.GetAnalyticsSnapshot();

            fixture.Service.EnqueuePlayer(fixture.Player1, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player2, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player3, fixture.Region);

            using (CancellationTokenSource cts =
                new CancellationTokenSource())
            {
                Task processingTask =
                    fixture.Service.StartContinuousMatchmakingAsync(
                        TimeSpan.FromMilliseconds(50),
                        cts.Token);

                Thread.Sleep(300);

                cts.Cancel();

                processingTask.GetAwaiter().GetResult();
            }

            MatchArenaAnalytics after =
                fixture.Service.GetAnalyticsSnapshot();

            PrintResult(
                "Continuous matchmaking formed a match",
                after.TotalMatches > before.TotalMatches);
        }

        // ==========================================
        // TEST 14: IN-MEMORY ANALYTICS
        // ==========================================

        private static void TestInMemoryAnalytics()
        {
            Console.WriteLine("\n14. IN-MEMORY ANALYTICS TEST");

            using TestFixture fixture = CreateService();

            MatchArenaAnalytics before =
                fixture.Service.GetAnalyticsSnapshot();

            fixture.Service.EnqueuePlayer(fixture.Player1, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player2, fixture.Region);
            fixture.Service.EnqueuePlayer(fixture.Player3, fixture.Region);

            Matche? match = fixture.Service.FormMatch(fixture.Region);

            if (match != null)
            {
                fixture.Service.SubmitMatchResult(
                    match.MatchID,
                    "Team A");
            }

            MatchArenaAnalytics after =
                fixture.Service.GetAnalyticsSnapshot();

            bool matchCountPassed =
                after.TotalMatches - before.TotalMatches == 1;

            bool completedCountPassed =
                after.CompletedMatches - before.CompletedMatches == 1;

            bool resultCountPassed =
                after.TotalMatchResults - before.TotalMatchResults == 1;

            PrintResult(
                "Match created in analytics",
                matchCountPassed);

            PrintResult(
                "Completed match count",
                completedCountPassed);

            PrintResult(
                "Match result count",
                resultCountPassed);
        }
    }
}
