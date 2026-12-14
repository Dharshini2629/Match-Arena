
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using MatchArena.Entities;
using MatchArena.Strategies;
using MatchArena.dao;
using MatchArena.Util;

namespace MatchArena
{
    internal class Program
    {
        static async Task Main(string[] args)   
        {
            await MatchArena.main.MainModule.RunAsync();
        }

        private static void RunSprint2Demonstration()
        {
            Console.WriteLine("    OBJECT ORIENTED PROGRAMMING   MATCHARENA - SPRINT 2 \n ");

            // SPRINT 2 - DEFAULT CONSTRUCTOR
            Player defaultPlayer = new Player();

            Console.WriteLine("\nDefault Constructor:");
            Console.WriteLine("Default Player Rating: " +
                              defaultPlayer.SkillRating);
            Console.WriteLine("Default Player Status: " +
                              defaultPlayer.Status);

            // SPRINT 2 - PLAYER QUEUE
            List<Player> playerQueue = new List<Player>
            {
                new Player(1, "Dharsh", "Chennai", 1000, "Online"),
                new Player(2, "Laksh", "Chennai", 1050, "Online"),
                new Player(3, "Rocky", "Chennai", 1100, "Online"),
                new Player(4, "Jack", "Chennai", 1300, "Online")
            };

            Console.WriteLine("\nPlayers in Matchmaking Queue:");

            foreach (Player player in playerQueue)
                Console.WriteLine(player);

            // RANKED MATCHMAKING
            Console.WriteLine("       RANKED MATCHMAKING \n");

            MatchmakingStrategy strategy = new RankedStrategy();
            DisplayMatches(strategy, playerQueue);

            // CASUAL MATCHMAKING
            Console.WriteLine("       CASUAL MATCHMAKING");
            strategy = new CasualStrategy();
            DisplayMatches(strategy, playerQueue);

            // VALIDATION
            Console.WriteLine("       VALIDATION TESTING");

            try
            {
                Player invalidPlayer =
                    new Player(5, "", "South", -100, "Online");
            }
            catch (ArgumentException ex)
            {
                Console.WriteLine("Validation Passed: " + ex.Message);
            }

            Console.WriteLine("\nSprint 2 Demonstration Completed!");

            // SPRINT 4 - DATABASE CONNECTIVITY
            RunDatabaseConnectivityTest();

            // SPRINT 3 - SERVICE DEMONSTRATION
            RunSprint3Demo();

            // SPRINT 3 - ANALYTICS
            RunInMemoryAnalyticsDemo();

            Console.WriteLine("MATCHARENA EXECUTION COMPLETED");
        }

        // SPRINT 4 - DATABASE CONNECTION TEST
        static void RunDatabaseConnectivityTest()
        {
            Console.WriteLine(" DATABASE CONNECTIVITY   MATCHARENA - SPRINT 4 ");

            SqlConnection? connection = null;

            try
            {
                Console.WriteLine("\nConnecting to SQL Server...");

                connection = DBConnection.GetConnection();

                Console.WriteLine("\nDatabase connected successfully!");
                Console.WriteLine("Database: " + connection.Database);
                Console.WriteLine("Server: " + connection.DataSource);
                Console.WriteLine("Connection Status: " + connection.State);

                Console.WriteLine("\nDatabase Connectivity Test: PASS");
            }
            catch (SqlException ex)
            {
                Console.WriteLine("\nDatabase Connectivity Test: FAIL");
                Console.WriteLine("SQL Server Error: " + ex.Message);
            }
            catch (Exception ex)
            {
                Console.WriteLine("\nDatabase Connectivity Test: FAIL");
                Console.WriteLine("Error: " + ex.Message);
            }
            finally
            {
                if (connection != null)
                {
                    DBConnection.CloseConnection(connection);
                    Console.WriteLine("\nDatabase connection closed.");
                }
            }
        }

        // MATCHMAKING DISPLAY
        static void DisplayMatches(
            MatchmakingStrategy strategy,
            List<Player> players)
        {
            Console.WriteLine("Strategy: " + strategy.StrategyName);
            Console.WriteLine("Skill Band Limit: " +
                              strategy.SkillBandLimit);

            List<List<Player>> matches = strategy.FormMatches(players);

            if (matches.Count == 0)
            {
                Console.WriteLine("No matches formed.");
                return;
            }

            int matchNumber = 1;

            foreach (List<Player> match in matches)
            {
                Console.WriteLine("\nMatch " + matchNumber + ":");

                foreach (Player player in match)
                {
                    Console.WriteLine(
                        player.Username + " - " + player.SkillRating);
                }

                matchNumber++;
            }
        }

        // SPRINT 3 - ADVANCED PROGRAMMING
        static void RunSprint3Demo()
        {
            Console.WriteLine("       ADVANCED PROGRAMMING   MATCHARENA - SPRINT 3 \n");

            MatchArenaServiceSprint3Impl service =
                new MatchArenaServiceSprint3Impl();

            // ADD PLAYERS
            service.AddPlayer(
                new Player(1, "Dharsh", "Chennai", 1000, "Online"));

            service.AddPlayer(
                new Player(2, "Laksh", "Chennai", 1050, "Online"));

            service.AddPlayer(
                new Player(3, "Rocky", "Chennai", 1100, "Online"));

            service.AddPlayer(
                new Player(4, "Jack", "Chennai", 1300, "Online"));

            // ENQUEUE
            Console.WriteLine("\n--- ENQUEUE PLAYERS ---");

            for (int i = 1; i <= 4; i++)
            {
                Console.WriteLine(
                    "Player " + i + ": " +
                    service.EnqueuePlayer(i, "Chennai"));
            }

            // DEQUEUE
            Console.WriteLine("\n--- DEQUEUE PLAYER ---");

            Console.WriteLine(
                "Dequeue Result: " + service.DequeuePlayer(4));

            // FORM MATCH
            Console.WriteLine("\n--- FORM MATCH ---");

            Matche? match = service.FormMatch("Chennai");

            if (match != null)
            {
                Console.WriteLine("Match formed successfully!");
                Console.WriteLine("Match ID: " + match.MatchID);

                // SUBMIT RESULT
                Console.WriteLine("\n--- SUBMIT MATCH RESULT ---");

                service.SubmitMatchResult(
                    match.MatchID, "Team A");

                Console.WriteLine("Match result submitted.");

                // UPDATE RATINGS
                Console.WriteLine("\n--- UPDATE RATINGS ---");

                foreach (MatchParticipant participant in
                    service.GetMatchParticipants(match.MatchID))
                {
                    service.UpdateRating(
                        participant.PlayerID,
                        match.MatchID);
                }

                Console.WriteLine("Player ratings updated.");
            }
            else
            {
                Console.WriteLine("No compatible match found.");
            }

            // LEADERBOARD
            Console.WriteLine("\n--- LEADERBOARD ---");

            List<LeaderboardEntry> leaderboard =
                service.GetLeaderboardSnapshot("Chennai", 10);

            foreach (LeaderboardEntry entry in leaderboard)
                Console.WriteLine(entry);

            // BAN PLAYER
            Console.WriteLine("\n--- BAN PLAYER ---");

            bool banned = service.BanPlayer(
                4,
                TimeSpan.FromMinutes(5),
                "Rule violation");

            Console.WriteLine("Ban Result: " + banned);

            // UNBAN PLAYER
            Console.WriteLine("\n--- UNBAN PLAYER ---");

            bool unbanned = service.UnbanPlayer(4);

            Console.WriteLine("Unban Result: " + unbanned);

            Console.WriteLine("\nSprint 3 Demonstration Completed!");
        }

        // SPRINT 3 - IN-MEMORY ANALYTICS
        static void RunInMemoryAnalyticsDemo()
        {
            Console.WriteLine("   SPRINT 3 - IN-MEMORY ANALYTICS \n");

            List<Player> players = new List<Player>
            {
                new Player(1, "Dharsh", "Chennai", 1000, "Online"),
                new Player(2, "Laksh", "Chennai", 1050, "Online"),
                new Player(3, "Rocky", "Chennai", 1100, "Offline"),
                new Player(4, "Jack", "Mumbai", 1300, "Online"),
                new Player(5, "Maya", "Mumbai", 1250, "Offline")
            };

            DateTime now = DateTime.Now;

            List<MatchmakingQueue> entries = new List<MatchmakingQueue>
            {
                new MatchmakingQueue(
                    1, 1, "Chennai", 1000,
                    now.AddMinutes(-20), "Waiting"),

                new MatchmakingQueue(
                    2, 2, "Chennai", 1050,
                    now.AddMinutes(-5), "Waiting"),

                new MatchmakingQueue(
                    3, 3, "Mumbai", 1100,
                    now.AddMinutes(-30), "Waiting"),

                new MatchmakingQueue(
                    4, 4, "Mumbai", 1300,
                    now.AddMinutes(-40), "Cancelled")
            };

            // PLAYERS BY STATUS
            Console.WriteLine("\n--- PLAYERS BY STATUS ---");

            List<Player> onlinePlayers =
                InMemoryAnalytics.GetPlayersByStatus(players, "Online");

            foreach (Player player in onlinePlayers)
                Console.WriteLine(player.Username + " - " + player.Status);

            Console.WriteLine("Total online players: " + onlinePlayers.Count);

            // QUEUE DEPTH
            Console.WriteLine("\n--- QUEUE DEPTH BY REGION ---");

            Dictionary<string, int> queueDepth =
                InMemoryAnalytics.GetQueueDepthByRegion(entries);

            foreach (KeyValuePair<string, int> item in queueDepth)
                Console.WriteLine(item.Key + ": " + item.Value + " players");

            // LONG WAITING PLAYERS
            Console.WriteLine("\n--- LONG WAITING PLAYERS ---");

            List<MatchmakingQueue> longWaitingPlayers =
                InMemoryAnalytics.GetLongWaitingPlayers(
                    entries,
                    now,
                    TimeSpan.FromMinutes(10));

            foreach (MatchmakingQueue entry in longWaitingPlayers)
            {
                Console.WriteLine(
                    "Player ID: " + entry.PlayerID +
                    " | Region: " + entry.Region +
                    " | Waiting Since: " + entry.JoinedAt);
            }

            Console.WriteLine(
                "Total long waiting players: " + longWaitingPlayers.Count);

            // TOP PLAYERS
            Console.WriteLine("\n--- TOP 3 PLAYERS ---");

            List<Player> topPlayers =
                InMemoryAnalytics.GetTopPlayers(players, 3);

            for (int i = 0; i < topPlayers.Count; i++)
            {
                Player player = topPlayers[i];

                Console.WriteLine(
                    (i + 1) + ". " + player.Username +
                    " - Rating: " + player.SkillRating);
            }

            Console.WriteLine(
                "\nIn-Memory Analytics Demonstration Completed!");
        }
    }
}
