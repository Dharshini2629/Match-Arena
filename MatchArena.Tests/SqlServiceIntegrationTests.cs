using System.Data;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using MatchArena.dao;
using MatchArena.Entities;
using MatchArena.Exceptions;
using MatchArena.main;
using MatchArena.Util;
using NUnit.Framework;

namespace MatchArena.Tests;

[TestFixture]
public sealed class SqlServiceIntegrationTests
{
    [SetUp]
    public void SkipDatabaseTestsUnlessOptedIn()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable(
                    "MATCHARENA_RUN_DATABASE_TESTS"),
                "1",
                StringComparison.Ordinal))
        {
            Assert.Ignore(
                "Set MATCHARENA_RUN_DATABASE_TESTS=1 to use the configured test database.");
        }
    }

    [Test]
    [Category("Database")]
    public void DatabaseServiceCompletesMatchmakingAndRatingWorkflow()
    {
        Sprint4DatabaseTests.TestCompleteMatchmakingWorkflow();
    }

    [Test]
    [Category("Database")]
    public void DatabaseServiceImplementsAllSprintThreeOperations()
    {
        MatchArenaServiceImpl? implementation = null;
        int firstPlayerId = 0;
        int secondPlayerId = 0;
        int leaderboardPlayerId = 0;
        int matchId = 0;
        string suffix = Guid.NewGuid().ToString("N");
        string region = "Api" + suffix.Substring(0, 8);

        try
        {
            implementation = new MatchArenaServiceImpl();
            IMatchArenaService service = implementation;

            Player firstPlayer = new Player(
                0, "api-a-" + suffix, region, 1000, "Online");
            Player secondPlayer = new Player(
                0, "api-b-" + suffix, region, 1020, "Online");
            Player leaderboardPlayer = new Player(
                0, "api-c-" + suffix, region, 3000, "Online");

            implementation.AddPlayer(firstPlayer);
            firstPlayerId = firstPlayer.PlayerID;
            implementation.AddPlayer(secondPlayer);
            secondPlayerId = secondPlayer.PlayerID;
            implementation.AddPlayer(leaderboardPlayer);
            leaderboardPlayerId = leaderboardPlayer.PlayerID;

            Assert.That(service.EnqueuePlayer(firstPlayerId, region), Is.True);
            Assert.That(service.EnqueuePlayer(secondPlayerId, region), Is.True);

            Task<Matche?>[] claimAttempts =
            {
                Task.Run(() => service.FormMatch(region)),
                Task.Run(() => service.FormMatch(region))
            };
            Matche?[] claimedMatches = Task.WhenAll(claimAttempts)
                .GetAwaiter()
                .GetResult();
            Matche match = (claimedMatches).Single(candidate => candidate != null)!;
            matchId = match.MatchID;

            service.SubmitMatchResult(matchId, "Team A");
            service.UpdateRating(firstPlayerId, matchId);
            service.UpdateRating(secondPlayerId, matchId);

            List<LeaderboardEntry> leaderboard =
                service.GetLeaderboardSnapshot(region, 2);
            Assert.That(leaderboard.Count, Is.EqualTo(2));
            Assert.That(leaderboard[0].PlayerID, Is.EqualTo(leaderboardPlayerId));
            Assert.That(leaderboard[0].SkillRating >= leaderboard[1].SkillRating, Is.True);

            Assert.That(service.BanPlayer(
                leaderboardPlayerId,
                TimeSpan.FromMinutes(5),
                "Integration test"), Is.True);
            Assert.Throws<PlayerBannedException>(
                () => service.EnqueuePlayer(leaderboardPlayerId, region));
            Assert.That(service.UnbanPlayer(leaderboardPlayerId), Is.True);

            long queueEntryId = implementation
                .EnqueuePlayerAndGetQueueEntryId(leaderboardPlayerId, region);
            Assert.That(service.DequeuePlayer(queueEntryId), Is.True);
        }
        finally
        {
            implementation?.Dispose();
            CleanupDatabaseServicePlayers(
                firstPlayerId,
                secondPlayerId,
                leaderboardPlayerId);
        }
    }

    [Test]
    [Category("Database")]
    public void DatabaseServiceHandlesMissingAndBannedPlayers()
    {
        Sprint4DatabaseTests.TestDatabasePlayerExceptions();
    }

    [Test]
    [Category("Database")]
    public async Task MainModuleCompletesDatabaseMatchmakingWorkflow()
    {
        string suffix = Guid.NewGuid().ToString("N");
        string firstUsername = "cov-a-" + suffix;
        string secondUsername = "cov-b-" + suffix;
        string region = "Cov" + suffix.Substring(0, 8);
        TextReader originalInput = Console.In;
        TextWriter originalOutput = Console.Out;
        using StringReader input = new StringReader(string.Join(
            Environment.NewLine,
            "1", firstUsername, region, "1000",
            "2", "", region,
            "1", secondUsername, region, "1020",
            "2", "", region,
            "4", region,
            "5", "", "Team A",
            "0", ""));
        using StringWriter output = new StringWriter();

        try
        {
            Console.SetIn(input);
            Console.SetOut(output);
            await MainModule.RunAsync(TimeSpan.FromMilliseconds(10));

            Assert.That(output.ToString(), Does.Not.Contain("Operation failed:"));
            Assert.That(output.ToString(), Does.Contain("Match formed. Match ID:"));
            AssertDatabaseWorkflowCompleted(
                firstUsername,
                secondUsername,
                region);
        }
        finally
        {
            Console.SetIn(originalInput);
            Console.SetOut(originalOutput);
            CleanUpMainModuleWorkflow(
                firstUsername,
                secondUsername);
        }
    }

    [Test]
    [Category("Database")]
    public async Task LiveDashboardDisplaysDatabaseLeaderboardEntries()
    {
        MatchArenaServiceImpl? service = null;
        int playerId = 0;
        string username = "dashboard-" + Guid.NewGuid().ToString("N");
        TextReader originalInput = Console.In;
        TextWriter originalOutput = Console.Out;
        using StringReader input = new StringReader("11\n0\n");
        using StringWriter output = new StringWriter();

        try
        {
            service = new MatchArenaServiceImpl();
            Player player = new Player(
                0, username, "Chennai", 5000, "Online");
            service.AddPlayer(player);
            playerId = player.PlayerID;

            Console.SetIn(input);
            Console.SetOut(output);
            await MainModule.RunAsync(TimeSpan.FromMilliseconds(10));

            Assert.That(output.ToString(), Does.Contain("Current top-10 regional leaderboard (SQL Server)"));
            Assert.That(output.ToString(), Does.Contain("Player [ID: " + playerId + "] (5000)"));
            Assert.That(output.ToString(), Does.Contain("Manual database ban/unban"));
        }
        finally
        {
            Console.SetIn(originalInput);
            Console.SetOut(originalOutput);
            service?.Dispose();
            CleanupDatabaseServicePlayers(0, 0, playerId);
        }
    }

    private static void AssertDatabaseWorkflowCompleted(
        string firstUsername,
        string secondUsername,
        string region)
    {
        using SqlConnection connection =
            new SqlConnection(PropertyUtil.GetPropertyString());
        connection.Open();
        using SqlCommand command = new SqlCommand(
            @"SELECT
                  (SELECT COUNT(*) FROM dbo.Player
                   WHERE Username IN (@FirstUsername, @SecondUsername)),
                  (SELECT COUNT(*) FROM dbo.Matche
                   WHERE Region = @Region AND Status = N'Completed'),
                  (SELECT COUNT(*) FROM dbo.MatchParticipant participant
                   INNER JOIN dbo.Matche match
                       ON match.MatchID = participant.MatchID
                   WHERE match.Region = @Region),
                  (SELECT COUNT(*) FROM dbo.MatchResult result
                   INNER JOIN dbo.Matche match
                       ON match.MatchID = result.MatchID
                   WHERE match.Region = @Region)",
            connection);
        command.Parameters.Add(
            "@FirstUsername",
            SqlDbType.NVarChar,
            50).Value = firstUsername;
        command.Parameters.Add(
            "@SecondUsername",
            SqlDbType.NVarChar,
            50).Value = secondUsername;
        command.Parameters.Add(
            "@Region",
            SqlDbType.NVarChar,
            20).Value = region;

        using SqlDataReader reader = command.ExecuteReader();
        Assert.That(reader.Read(), Is.True);
        Assert.That(reader.GetInt32(0), Is.EqualTo(2));
        Assert.That(reader.GetInt32(1), Is.EqualTo(1));
        Assert.That(reader.GetInt32(2), Is.EqualTo(2));
        Assert.That(reader.GetInt32(3), Is.EqualTo(1));
    }

    private static void CleanUpMainModuleWorkflow(
        string firstUsername,
        string secondUsername)
    {
        using SqlConnection connection =
            new SqlConnection(PropertyUtil.GetPropertyString());
        connection.Open();
        using SqlTransaction transaction = connection.BeginTransaction();
        using SqlCommand command = new SqlCommand(
            @"DECLARE @Players TABLE (PlayerID INT PRIMARY KEY);
              INSERT INTO @Players
                  SELECT PlayerID FROM dbo.Player
                  WHERE Username IN (@FirstUsername, @SecondUsername);
              DECLARE @Matches TABLE (MatchID INT PRIMARY KEY);
              INSERT INTO @Matches
                  SELECT DISTINCT participant.MatchID
                  FROM dbo.MatchParticipant participant
                  INNER JOIN @Players player
                      ON player.PlayerID = participant.PlayerID;

              DELETE FROM dbo.MatchEvent
              WHERE PlayerID IN (SELECT PlayerID FROM @Players)
                 OR MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.MatchAlert
              WHERE MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.MatchResult
              WHERE MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.MatchParticipant
              WHERE MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.RatingHistory
              WHERE PlayerID IN (SELECT PlayerID FROM @Players)
                 OR MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.LeaderboardEntry
              WHERE PlayerID IN (SELECT PlayerID FROM @Players);
              DELETE FROM dbo.MatchmakingQueue
              WHERE PlayerID IN (SELECT PlayerID FROM @Players);
              DELETE FROM dbo.PlayerBan
              WHERE PlayerID IN (SELECT PlayerID FROM @Players);
              DELETE FROM dbo.Matche
              WHERE MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.Player
              WHERE PlayerID IN (SELECT PlayerID FROM @Players);",
            connection,
            transaction);
        command.Parameters.Add(
            "@FirstUsername",
            SqlDbType.NVarChar,
            50).Value = firstUsername;
        command.Parameters.Add(
            "@SecondUsername",
            SqlDbType.NVarChar,
            50).Value = secondUsername;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private static void CleanupDatabaseServicePlayers(
        int firstPlayerId,
        int secondPlayerId,
        int leaderboardPlayerId)
    {
        using SqlConnection connection =
            new SqlConnection(PropertyUtil.GetPropertyString());
        connection.Open();
        using SqlTransaction transaction = connection.BeginTransaction();
        using SqlCommand command = new SqlCommand(
            @"DECLARE @Players TABLE (PlayerID INT PRIMARY KEY);
              INSERT INTO @Players (PlayerID)
              SELECT PlayerID FROM dbo.Player
              WHERE PlayerID IN (@FirstPlayerID, @SecondPlayerID, @LeaderboardPlayerID);
              DECLARE @Matches TABLE (MatchID INT PRIMARY KEY);
              INSERT INTO @Matches (MatchID)
              SELECT DISTINCT MatchID FROM dbo.MatchParticipant
              WHERE PlayerID IN (SELECT PlayerID FROM @Players);

              DELETE FROM dbo.MatchEvent
              WHERE PlayerID IN (SELECT PlayerID FROM @Players)
                 OR MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.MatchAlert
              WHERE MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.MatchResult
              WHERE MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.MatchParticipant
              WHERE MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.RatingHistory
              WHERE PlayerID IN (SELECT PlayerID FROM @Players)
                 OR MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.LeaderboardEntry
              WHERE PlayerID IN (SELECT PlayerID FROM @Players);
              DELETE FROM dbo.MatchmakingQueue
              WHERE PlayerID IN (SELECT PlayerID FROM @Players);
              DELETE FROM dbo.PlayerBan
              WHERE PlayerID IN (SELECT PlayerID FROM @Players);
              DELETE FROM dbo.Matche
              WHERE MatchID IN (SELECT MatchID FROM @Matches);
              DELETE FROM dbo.Player
              WHERE PlayerID IN (SELECT PlayerID FROM @Players);",
            connection,
            transaction);
        command.Parameters.Add(
            "@FirstPlayerID", SqlDbType.Int).Value = firstPlayerId;
        command.Parameters.Add(
            "@SecondPlayerID", SqlDbType.Int).Value = secondPlayerId;
        command.Parameters.Add(
            "@LeaderboardPlayerID", SqlDbType.Int).Value =
            leaderboardPlayerId;
        command.ExecuteNonQuery();
        transaction.Commit();
    }
}
