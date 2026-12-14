
using System;
using System.Collections.Generic;
using MatchArena.Entities;
using MatchArena.dao;

namespace MatchArena.Tests
{
    public static class MatchArenaDemo
    {
        public static void Run(IMatchArenaService service)
        {
            // Register players.
            // AddPlayer is a setup method on the implementation,
            // not one of the eight interface methods.
            MatchArenaServiceSprint3Impl implementation =
                (MatchArenaServiceSprint3Impl)service;

            implementation.AddPlayer(
                new Player(1, "Dharsh", "Chennai", 1000, "Online"));

            implementation.AddPlayer(
                new Player(2, "Laksh", "Chennai", 1050, "Online"));

            implementation.AddPlayer(
                new Player(3, "Rocky", "Chennai", 1100, "Online"));

            implementation.AddPlayer(
                new Player(4, "DharshAlt", "Chennai", 1300, "Online"));
            implementation.AddPlayer(
                 new Player(5, "LakshAlt", "Chennai", 1200, "Online"));

            // Enqueue players.
            Console.WriteLine("\n===== ENQUEUE PLAYER TESTING =====");

            service.EnqueuePlayer(1, "Chennai");
            service.EnqueuePlayer(2, "Chennai");
            service.EnqueuePlayer(3, "Chennai");
            service.EnqueuePlayer(4, "Chennai");

            Console.WriteLine("\n===== DEQUEUE PLAYER TESTING =====");

            service.EnqueuePlayer(5, "Chennai");

            bool dequeueResult = service.DequeuePlayer(5);

            Console.WriteLine("Dequeue result: " + dequeueResult);

            // Form match.
            Console.WriteLine("\n===== FORM MATCH TESTING =====");

            Matche? match = service.FormMatch("Chennai");

            if (match == null)
            {
                Console.WriteLine("No compatible players found.");
                return;
            }

            Console.WriteLine("\nMatch created successfully!");
            Console.WriteLine("Match ID: " + match.MatchID);
            Console.WriteLine("Region: " + match.Region);

            // Submit match result.
            Console.WriteLine(
                "\n===== SUBMIT MATCH RESULT TESTING =====");

            service.SubmitMatchResult(
                match.MatchID, "Team A");

            // Update ratings.
            Console.WriteLine(
                "\n===== UPDATE RATING TESTING =====");

            foreach (MatchParticipant participant in
                implementation.GetMatchParticipants(match.MatchID))
            {
                service.UpdateRating(
                    participant.PlayerID,
                    match.MatchID);
            }

            // Leaderboard.
            Console.WriteLine(
                "\n===== LEADERBOARD TESTING =====");

            List<LeaderboardEntry> leaderboard =
                service.GetLeaderboardSnapshot("Chennai", 10);

            foreach (LeaderboardEntry entry in leaderboard)
            {
                Console.WriteLine(
                    "Player ID: " + entry.PlayerID +
                    " | Rating: " + entry.SkillRating);
            }

            // Ban player.
            Console.WriteLine(
                "\n===== BAN PLAYER TESTING =====");

            service.BanPlayer(
                4,
                TimeSpan.FromMinutes(30),
                "Violation of matchmaking rules");

            // Check that a banned player cannot enqueue.
            Console.WriteLine(
                "\n===== BANNED PLAYER QUEUE TESTING =====");

            try
            {
                service.EnqueuePlayer(4, "Chennai");
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }

            // Unban player.
            Console.WriteLine(
                "\n===== UNBAN PLAYER TESTING =====");

            bool unbanned = service.UnbanPlayer(4);

            Console.WriteLine("Unban result: " + unbanned);

            // Check that the player can enqueue again.
            Console.WriteLine(
                "\n===== ENQUEUE AFTER UNBAN TESTING =====");

            bool enqueueResult =
                service.EnqueuePlayer(4, "Chennai");

            Console.WriteLine(
                "Enqueue result: " + enqueueResult);
        }
    }
}
