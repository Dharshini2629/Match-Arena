using MatchArena.dao;
using MatchArena.Entities;
using MatchArena.Exceptions;
using MatchArena.Services;
using MatchArena.Strategies;
using Microsoft.Data.SqlClient;
using MatchArena.Tests.TestHelpers;
using Moq;
using Xunit;

namespace MatchArena.Tests;

public sealed class AcceptanceCoverageTests
{
    [Fact]
    public async Task FormsBalancedTeamsWhenEnoughCompatiblePlayersAreQueued()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        await QueuePlayers(engine, Enumerable.Range(1, 4)
            .Select(id => TestDataFactory.CreatePlayer(id, rating: 1000)));

        Matche match = Assert.Single(await engine.FormMatchesAsync("Asia"));
        MatchParticipant[] participants = engine.GetMatchParticipants(match.MatchID).ToArray();

        Assert.Equal(2, participants.Count(item => item.Team == "Team A"));
        Assert.Equal(2, participants.Count(item => item.Team == "Team B"));
        Assert.Empty(engine.GetQueueSnapshot());
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public async Task RankedStrategyAppliesInclusiveInitialSkillBoundary(
        int skillDifference,
        bool expectedMatch)
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        await QueuePlayers(engine, new[]
        {
            TestDataFactory.CreatePlayer(1, rating: 1000),
            TestDataFactory.CreatePlayer(2, rating: 1000 + skillDifference)
        });

        IReadOnlyList<Matche> matches = await engine.FormMatchesAsync("Asia");

        Assert.Equal(expectedMatch, matches.Count == 1);
        Assert.Equal(expectedMatch ? 0 : 2, engine.GetQueueSnapshot().Count);
    }

    [Fact]
    public async Task ConcurrentEnqueuesCreateOneUniqueEntryPerPlayer()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Task<long>[] requests = Enumerable.Range(1, 100)
            .Select(id => engine.EnqueuePlayerAsync(
                TestDataFactory.CreatePlayer(id)))
            .ToArray();

        long[] entryIds = await Task.WhenAll(requests);

        Assert.Equal(100, entryIds.Distinct().Count());
        Assert.Equal(100, engine.GetQueueSnapshot().Count);
    }

    [Fact]
    public async Task ConcurrentDequeuesRemoveAQueueEntryOnlyOnce()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        long queueEntryId = await engine.EnqueuePlayerAsync(
            TestDataFactory.CreatePlayer(1));

        bool[] results = await Task.WhenAll(
            engine.DequeuePlayerAsync(queueEntryId),
            engine.DequeuePlayerAsync(queueEntryId));

        Assert.Single(results, result => result);
        Assert.Empty(engine.GetQueueSnapshot());
    }

    [Fact]
    public async Task PlayerCannotQueueIntoASecondActiveMatchButCanRequeueAfterCompletion()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Player first = TestDataFactory.CreatePlayer(1);
        await QueuePlayers(engine, new[]
        {
            first,
            TestDataFactory.CreatePlayer(2)
        });
        Matche match = Assert.Single(await engine.FormMatchesAsync("Asia"));

        InvalidMatchStateException exception =
            await Assert.ThrowsAsync<InvalidMatchStateException>(
                () => engine.EnqueuePlayerAsync(first));
        Assert.Equal("Player is already in an active match.", exception.Message);

        engine.SubmitMatchResult(match.MatchID, "Team A");
        Assert.True(await engine.EnqueuePlayerAsync(first) > 0);
    }

    [Fact]
    public async Task DuplicateQueueAttemptHasExactCustomExceptionAndMessage()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Player player = TestDataFactory.CreatePlayer(1);
        await engine.EnqueuePlayerAsync(player);

        PlayerAlreadyQueuedException exception =
            await Assert.ThrowsAsync<PlayerAlreadyQueuedException>(
                () => engine.EnqueuePlayerAsync(player));

        Assert.Equal("Player is already in the queue.", exception.Message);
    }

    [Fact]
    public void UnknownPlayerHasExactNotFoundExceptionAndMessage()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();

        PlayerNotFoundException exception = Assert.Throws<PlayerNotFoundException>(
            () => engine.BanPlayer(999, TimeSpan.FromMinutes(1)));

        Assert.Equal("Player not found.", exception.Message);
    }

    [Fact]
    public void RatingServicePropagatesDaoExceptionWithoutWrapping()
    {
        Mock<IRatingUpdateDao> dao = new Mock<IRatingUpdateDao>();
        InvalidOperationException expected =
            new InvalidOperationException("DAO unavailable.");
        dao.Setup(repository => repository.ExecuteRatingUpdate(
                1,
                10,
                It.IsAny<Func<RatingMatchData, int>>()))
            .Throws(expected);
        RatingUpdateService service = new RatingUpdateService(dao.Object);

        InvalidOperationException actual = Assert.Throws<InvalidOperationException>(
            () => service.UpdateRating(1, 10));

        Assert.Same(expected, actual);
        Assert.Equal("DAO unavailable.", actual.Message);
        dao.Verify(repository => repository.ExecuteRatingUpdate(
            1,
            10,
            It.IsAny<Func<RatingMatchData, int>>()), Times.Once);
    }

    [Fact]
    public void MockedRatingDaoProcessesParticipantDataWithoutOpeningDatabase()
    {
        RatingMatchData matchData = TestDataFactory.CreateRatingMatchData();
        Mock<IRatingUpdateDao> dao = MockDaoFactory.CreateRatingDao(matchData);
        RatingUpdateService service = new RatingUpdateService(dao.Object);

        RatingUpdateResult result = service.UpdateRating(1, 10);

        Assert.Equal(1016, result.NewRating);
        Assert.Equal(1, result.Player.PlayerID);
        dao.Verify(repository => repository.ExecuteRatingUpdate(
            1,
            10,
            It.IsAny<Func<RatingMatchData, int>>()), Times.Once);
    }

    [Fact]
    public void DatabaseConnectionFailureSurfacesSqlException()
    {
        using SqlConnection connection = new SqlConnection(
            "Data Source=127.0.0.1,1;Initial Catalog=Unavailable;" +
            "Integrated Security=True;Encrypt=False;Connect Timeout=1");

        Assert.Throws<SqlException>(() => connection.Open());
    }

    [Fact]
    public async Task LargeQueueMatchesEveryPlayerExactlyOnce()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        string[] regions = { "Asia", "Europe", "North America", "South America", "Oceania" };
        Player[] players = Enumerable.Range(1, 500)
            .Select(id => TestDataFactory.CreatePlayer(
                id,
                regions[(id - 1) % regions.Length],
                1000 + (id % 11)))
            .ToArray();
        await QueuePlayers(engine, players);

        IReadOnlyList<Matche>[] matches = await Task.WhenAll(
            regions.Select(region => engine.FormMatchesAsync(region)));
        MatchParticipant[] participants = matches
            .SelectMany(regionMatches => regionMatches)
            .SelectMany(match => engine.GetMatchParticipants(match.MatchID))
            .ToArray();

        Assert.Equal(players.Length, participants.Length);
        Assert.Equal(players.Length, participants.Select(item => item.PlayerID).Distinct().Count());
        Assert.Empty(engine.GetQueueSnapshot());
    }

    private static RealTimeMatchmakingEngine CreateEngine()
    {
        return new RealTimeMatchmakingEngine(new RankedStrategy());
    }

    private static async Task QueuePlayers(
        RealTimeMatchmakingEngine engine,
        IEnumerable<Player> players)
    {
        await Task.WhenAll(players.Select(player => engine.EnqueuePlayerAsync(player)));
    }
}
