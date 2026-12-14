
using System;
using Microsoft.Data.SqlClient;
using System.Data;
using MatchArena.dao;
using MatchArena.Entities;
using MatchArena.Exceptions;
using MatchArena.Util;

namespace MatchArena.Tests
{
    public class Sprint4DatabaseTests
    {
        public static void TestDatabaseConnection()
        {
            try
            {
                using SqlConnection connection =
                    new SqlConnection(
                        PropertyUtil.getPropertyString());

                connection.Open();

                Console.WriteLine(
                    "PASS: Database connection test");
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    "FAIL: Database connection test - " +
                    ex.Message);

                throw;
            }
        }

        public static void TestBatchEventRecording()
        {
            EventBatchWriter writer =
                new EventBatchWriter();

            writer.RecordEvent(
                new MatchEvent(
                    "TEST_EVENT_1",
                    1,
                    null,
                    "Sprint 4 test event one"));

            writer.RecordEvent(
                new MatchEvent(
                    "TEST_EVENT_2",
                    1,
                    null,
                    "Sprint 4 test event two"));

            if (writer.GetBufferedEventCount() != 2)
            {
                throw new Exception(
                    "Event buffering test failed.");
            }

            writer.FlushEvents();

            if (writer.GetBufferedEventCount() != 0)
            {
                throw new Exception(
                    "Event buffer was not cleared.");
            }

            Console.WriteLine(
                "PASS: Batch event recording test");
        }

        public static void TestAlertTransaction()
        {
            int matchId;
            using (SqlConnection connection =
                   new SqlConnection(
                       PropertyUtil.getPropertyString()))
            {
                connection.Open();

                using SqlCommand command =
                    new SqlCommand(
                        @"INSERT INTO Matche (Region, FormedAt, Status)
                          OUTPUT INSERTED.MatchID
                          VALUES (@Region, @FormedAt, @Status)",
                        connection);

                command.Parameters.Add(
                    "@Region",
                    System.Data.SqlDbType.NVarChar,
                    20).Value = "Sprint4Test";
                command.Parameters.Add(
                    "@FormedAt",
                    System.Data.SqlDbType.DateTime2).Value = DateTime.UtcNow;
                command.Parameters.Add(
                    "@Status",
                    System.Data.SqlDbType.NVarChar,
                    20).Value = "InProgress";
                matchId = Convert.ToInt32(command.ExecuteScalar());
            }

            try
            {
                new MatchAlertService().RaiseAlert(
                    matchId,
                    "TEST_ALERT",
                    "Sprint 4 transaction test",
                    "Completed");

                using (SqlConnection connection =
                       new SqlConnection(
                           PropertyUtil.getPropertyString()))
                {
                    connection.Open();

                    using SqlCommand command =
                        new SqlCommand(
                            @"SELECT m.Status,
                                     (SELECT COUNT(*)
                                      FROM MatchAlert a
                                      WHERE a.MatchID = m.MatchID
                                        AND a.AlertType = @AlertType
                                        AND a.Message = @Message)
                              FROM Matche m
                              WHERE m.MatchID = @MatchID",
                            connection);

                    command.Parameters.Add(
                        "@MatchID",
                        System.Data.SqlDbType.Int).Value = matchId;
                    command.Parameters.Add(
                        "@AlertType",
                        System.Data.SqlDbType.NVarChar,
                        50).Value = "TEST_ALERT";
                    command.Parameters.Add(
                        "@Message",
                        System.Data.SqlDbType.NVarChar,
                        500).Value = "Sprint 4 transaction test";

                    using SqlDataReader reader = command.ExecuteReader();
                    if (!reader.Read() ||
                        reader.GetString(0) != "Completed" ||
                        reader.GetInt32(1) != 1)
                    {
                        throw new Exception(
                            "Alert transaction test failed.");
                    }
                }

                Console.WriteLine(
                    "PASS: Alert transaction test");
            }
            finally
            {
                using SqlConnection connection =
                    new SqlConnection(
                        PropertyUtil.getPropertyString());
                connection.Open();

                using SqlCommand cleanup =
                    new SqlCommand(
                        @"DELETE FROM MatchAlert WHERE MatchID = @MatchID;
                          DELETE FROM Matche WHERE MatchID = @MatchID;",
                        connection);
                cleanup.Parameters.Add(
                    "@MatchID",
                    System.Data.SqlDbType.Int).Value = matchId;
                cleanup.ExecuteNonQuery();
            }
        }

        public static void TestAlertTransactionRollback()
        {
            int nonexistentMatchId = -1;
            string message =
                "Rollback test " + Guid.NewGuid().ToString("N");
            bool failedAsExpected = false;

            try
            {
                new MatchAlertService().RaiseAlert(
                    nonexistentMatchId,
                    "ROLLBACK_TEST",
                    message,
                    "Completed");
            }
            catch (SqlException)
            {
                failedAsExpected = true;
            }

            if (!failedAsExpected)
                throw new Exception(
                    "Alert transaction unexpectedly accepted an unknown match.");

            using (SqlConnection connection = new SqlConnection(
                   PropertyUtil.getPropertyString()))
            {
                connection.Open();
                using SqlCommand command = new SqlCommand(
                    @"SELECT COUNT(*)
                      FROM MatchAlert
                      WHERE MatchID = @MatchID
                        AND AlertType = @AlertType
                        AND Message = @Message",
                    connection);
                command.Parameters.Add("@MatchID", SqlDbType.Int).Value =
                    nonexistentMatchId;
                command.Parameters.Add(
                    "@AlertType",
                    SqlDbType.NVarChar,
                    50).Value = "ROLLBACK_TEST";
                command.Parameters.Add(
                    "@Message",
                    SqlDbType.NVarChar,
                    500).Value = message;

                if (Convert.ToInt32(command.ExecuteScalar()) != 0)
                    throw new Exception(
                        "Failed alert transaction left a database record.");
            }

            Console.WriteLine(
                "PASS: Failed alert transaction rolled back");
        }

        public static void TestCompleteMatchmakingWorkflow()
        {
            MatchArenaServiceImpl? service = null;
            int firstPlayerId = 0;
            int secondPlayerId = 0;
            int matchId = 0;
            string suffix = Guid.NewGuid().ToString("N");
            string region = "Workflow" + suffix.Substring(0, 8);

            try
            {
                service = new MatchArenaServiceImpl();
                Player firstPlayer = new Player(
                    0,
                    "wf-a-" + suffix,
                    region,
                    1000,
                    "Online");
                Player secondPlayer = new Player(
                    0,
                    "wf-b-" + suffix,
                    region,
                    1020,
                    "Online");

                service.AddPlayer(firstPlayer);
                service.AddPlayer(secondPlayer);
                firstPlayerId = firstPlayer.PlayerID;
                secondPlayerId = secondPlayer.PlayerID;

                long firstQueueEntryId = service
                    .EnqueuePlayerAndGetQueueEntryId(firstPlayerId, region);
                long secondQueueEntryId = service
                    .EnqueuePlayerAndGetQueueEntryId(secondPlayerId, region);
                if (firstQueueEntryId <= 0 || secondQueueEntryId <= 0 ||
                    firstQueueEntryId == secondQueueEntryId)
                    throw new Exception(
                        "Enqueue did not return distinct generated queue IDs.");

                Matche? match = service.FormMatch(region);
                if (match == null)
                    throw new Exception(
                        "Workflow test did not form a match.");

                matchId = match.MatchID;
                service.SubmitMatchResult(matchId, "Team A");
                service.UpdateRating(firstPlayerId, matchId);
                service.UpdateRating(secondPlayerId, matchId);
                service.FlushEventRecords();

                using SqlConnection connection = new SqlConnection(
                    PropertyUtil.getPropertyString());
                connection.Open();

                using SqlCommand command = new SqlCommand(
                    @"SELECT
                          (SELECT Status FROM Matche WHERE MatchID = @MatchID),
                          (SELECT COUNT(*) FROM MatchResult WHERE MatchID = @MatchID),
                          (SELECT COUNT(*) FROM MatchParticipant WHERE MatchID = @MatchID),
                          (SELECT COUNT(*) FROM MatchmakingQueue
                           WHERE PlayerID IN (@FirstPlayerID, @SecondPlayerID)
                             AND Status = 'Matched'),
                          (SELECT COUNT(*) FROM LeaderboardEntry
                           WHERE PlayerID IN (@FirstPlayerID, @SecondPlayerID)),
                          (SELECT COUNT(*) FROM RatingHistory
                           WHERE MatchID = @MatchID)",
                    connection);

                command.Parameters.Add("@MatchID", SqlDbType.Int).Value = matchId;
                command.Parameters.Add("@FirstPlayerID", SqlDbType.Int).Value =
                    firstPlayerId;
                command.Parameters.Add("@SecondPlayerID", SqlDbType.Int).Value =
                    secondPlayerId;

                using SqlDataReader reader = command.ExecuteReader();
                if (!reader.Read() ||
                    reader.GetString(0) != "Completed" ||
                    reader.GetInt32(1) != 1 ||
                    reader.GetInt32(2) != 2 ||
                    reader.GetInt32(3) != 2 ||
                    reader.GetInt32(4) != 2 ||
                    reader.GetInt32(5) != 2)
                {
                    throw new Exception(
                        "Workflow records did not reach the expected database state.");
                }

                Console.WriteLine(
                    "PASS: Enqueue -> form match -> submit result -> update ratings");
            }
            finally
            {
                service?.Dispose();
                using SqlConnection connection = new SqlConnection(
                    PropertyUtil.GetPropertyString());
                connection.Open();

                using SqlTransaction transaction =
                    connection.BeginTransaction();
                using SqlCommand cleanup = new SqlCommand(
                    @"DELETE FROM MatchEvent
                          WHERE MatchID = @MatchID
                             OR PlayerID IN (@FirstPlayerID, @SecondPlayerID);
                          DELETE FROM MatchAlert WHERE MatchID = @MatchID;
                          DELETE FROM MatchResult WHERE MatchID = @MatchID;
                          DELETE FROM MatchParticipant
                          WHERE MatchID = @MatchID
                             OR PlayerID IN (@FirstPlayerID, @SecondPlayerID);
                          DELETE FROM RatingHistory
                          WHERE MatchID = @MatchID
                             OR PlayerID IN (@FirstPlayerID, @SecondPlayerID);
                          DELETE FROM LeaderboardEntry
                          WHERE PlayerID IN (@FirstPlayerID, @SecondPlayerID);
                          DELETE FROM MatchmakingQueue
                          WHERE PlayerID IN (@FirstPlayerID, @SecondPlayerID);
                          DELETE FROM PlayerBan
                          WHERE PlayerID IN (@FirstPlayerID, @SecondPlayerID);
                          DELETE FROM Matche WHERE MatchID = @MatchID;
                          DELETE FROM Player
                          WHERE PlayerID IN (@FirstPlayerID, @SecondPlayerID);",
                    connection,
                    transaction);

                cleanup.Parameters.Add("@MatchID", SqlDbType.Int).Value =
                    matchId;
                cleanup.Parameters.Add(
                    "@FirstPlayerID",
                    SqlDbType.Int).Value = firstPlayerId;
                cleanup.Parameters.Add(
                    "@SecondPlayerID",
                    SqlDbType.Int).Value = secondPlayerId;
                cleanup.ExecuteNonQuery();
                transaction.Commit();
            }
        }

        public static void TestDatabasePlayerExceptions()
        {
            MatchArenaServiceImpl? service = null;
            int playerId = 0;
            string username = "exception-" + Guid.NewGuid().ToString("N");

            try
            {
                service = new MatchArenaServiceImpl();
                int missingPlayerId = int.MaxValue;
                using (SqlConnection connection = new SqlConnection(
                       PropertyUtil.GetPropertyString()))
                {
                    connection.Open();
                    using SqlCommand command = new SqlCommand(
                        "SELECT COUNT(*) FROM dbo.Player WHERE PlayerID = @PlayerID",
                        connection);
                    SqlParameter playerIdParameter = command.Parameters.Add(
                        "@PlayerID", SqlDbType.Int);
                    playerIdParameter.Value = missingPlayerId;
                    while (Convert.ToInt32(command.ExecuteScalar()) != 0)
                        playerIdParameter.Value = --missingPlayerId;
                }

                bool missingPlayerThrown = false;
                try
                {
                    service.EnqueuePlayer(missingPlayerId, "Mumbai");
                }
                catch (PlayerNotFoundException exception)
                {
                    if (exception.Message != "Player not found.")
                        throw new Exception(
                            "PlayerNotFoundException message did not match.");
                    missingPlayerThrown = true;
                }
                if (!missingPlayerThrown)
                    throw new Exception(
                        "Enqueue did not raise PlayerNotFoundException.");

                Player player = new Player(
                    0, username, "Mumbai", 1200, "Online");
                service.AddPlayer(player);
                playerId = player.PlayerID;
                service.BanPlayer(
                    playerId,
                    TimeSpan.FromMinutes(10),
                    "Database exception test");

                bool bannedPlayerThrown = false;
                try
                {
                    service.EnqueuePlayer(playerId, "Mumbai");
                }
                catch (PlayerBannedException exception)
                {
                    if (exception.Message != "Player is currently banned.")
                        throw new Exception(
                            "PlayerBannedException message did not match.");
                    bannedPlayerThrown = true;
                }
                if (!bannedPlayerThrown)
                    throw new Exception(
                        "Enqueue did not raise PlayerBannedException.");

                service.UnbanPlayer(playerId);
                long queueEntryId = service
                    .EnqueuePlayerAndGetQueueEntryId(playerId, "Mumbai");
                if (queueEntryId <= 0)
                    throw new Exception(
                        "Valid player did not rejoin after unbanning.");
                service.DequeuePlayer(queueEntryId);

                Console.WriteLine(
                    "PASS: Database PlayerNotFoundException and " +
                    "PlayerBannedException conditions");
            }
            finally
            {
                service?.Dispose();
                if (playerId > 0)
                {
                    using SqlConnection connection = new SqlConnection(
                        PropertyUtil.GetPropertyString());
                    connection.Open();
                    using SqlCommand cleanup = new SqlCommand(
                        @"DELETE FROM MatchEvent WHERE PlayerID = @PlayerID;
                          DELETE FROM MatchmakingQueue WHERE PlayerID = @PlayerID;
                          DELETE FROM PlayerBan WHERE PlayerID = @PlayerID;
                          DELETE FROM Player WHERE PlayerID = @PlayerID;",
                        connection);
                    cleanup.Parameters.Add("@PlayerID", SqlDbType.Int).Value =
                        playerId;
                    cleanup.ExecuteNonQuery();
                }
            }
        }

        public static void TestDatabaseEnqueueAndDequeue()
        {
            MatchArenaServiceImpl? service = null;
            int playerId = 0;
            long queueEntryId = 0;
            string username =
                "Dharsh_" + Guid.NewGuid().ToString("N");

            try
            {
                service = new MatchArenaServiceImpl();
                Player player = new Player(
                    0,
                    username,
                    "Mumbai",
                    1200,
                    "Online");
                service.AddPlayer(player);
                playerId = player.PlayerID;

                queueEntryId = service
                    .EnqueuePlayerAndGetQueueEntryId(playerId, "Mumbai");
                if (queueEntryId <= 0)
                    throw new Exception(
                        "Database enqueue did not return a queue entry ID.");

                if (!service.DequeuePlayer(queueEntryId))
                    throw new Exception(
                        "Database dequeue did not claim the waiting entry.");

                using (SqlConnection connection = new SqlConnection(
                       PropertyUtil.getPropertyString()))
                {
                    connection.Open();
                    using SqlCommand command = new SqlCommand(
                        @"SELECT Status
                          FROM MatchmakingQueue
                          WHERE QueueEntryID = @QueueEntryID",
                        connection);
                    command.Parameters.Add(
                        "@QueueEntryID",
                        SqlDbType.BigInt).Value = queueEntryId;
                    object? status = command.ExecuteScalar();
                    if (!string.Equals(
                            Convert.ToString(status),
                            "Cancelled",
                            StringComparison.OrdinalIgnoreCase))
                        throw new Exception(
                            "Queue entry did not transition to Cancelled.");
                }

                Console.WriteLine(
                    "PASS: SQL enqueue and dequeue for QueueEntryID " +
                    queueEntryId);
            }
            finally
            {
                service?.Dispose();
                using SqlConnection connection = new SqlConnection(
                    PropertyUtil.GetPropertyString());
                connection.Open();
                using SqlCommand cleanup = new SqlCommand(
                    @"DELETE FROM MatchEvent WHERE PlayerID = @PlayerID;
                          DELETE FROM MatchmakingQueue WHERE PlayerID = @PlayerID;
                          DELETE FROM PlayerBan WHERE PlayerID = @PlayerID;
                          DELETE FROM Player WHERE PlayerID = @PlayerID;",
                    connection);
                cleanup.Parameters.Add(
                    "@PlayerID",
                    SqlDbType.Int).Value = playerId;
                cleanup.ExecuteNonQuery();
            }
        }

        public static void RunAll()
        {
            Console.WriteLine(
                "===== SPRINT 4 DATABASE TESTS =====");

            TestDatabaseConnection();
            TestBatchEventRecording();
            TestAlertTransaction();
            TestAlertTransactionRollback();
            TestCompleteMatchmakingWorkflow();
            TestDatabasePlayerExceptions();
            TestDatabaseEnqueueAndDequeue();

            Console.WriteLine(
                "===== ALL SPRINT 4 TESTS PASSED =====");
        }
    }
}
