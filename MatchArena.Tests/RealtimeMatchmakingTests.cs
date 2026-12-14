using System.Diagnostics;
using MatchArena.Analytics;
using MatchArena.dao;
using MatchArena.Entities;
using MatchArena.Exceptions;
using MatchArena.Matchmaking;
using MatchArena.Notifications;
using MatchArena.Pipeline;
using MatchArena.Services;
using MatchArena.Strategies;
using MatchArena.Util;
using Moq;
using Xunit;

namespace MatchArena.Tests;

public sealed class RealtimeMatchmakingTests
{
    [Fact]
    public async Task FormsMatchForCompatibleOnlinePlayers()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        await AddPlayers(engine, Player(1, "Asia", 1000), Player(2, "Asia", 1040));
        MatchmakingQueue[] entries = engine.GetQueueSnapshot().ToArray();
        Assert.True(new RankedStrategy().CanMatch(entries[0], entries[1]));

        IReadOnlyList<Matche> matches =
            await engine.FormMatchesAsync("Asia");

        Matche match = Assert.Single(matches);
        Assert.Equal("InProgress", match.Status);
        Assert.Empty(engine.GetQueueSnapshot());
        Assert.Equal(2, engine.GetMatchParticipants(match.MatchID).Count);
    }

    [Fact]
    public async Task DoesNotMatchOneWaitingPlayer()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        await engine.EnqueuePlayerAsync(Player(1, "Asia", 1000));

        Assert.Empty(await engine.FormMatchesAsync("Asia"));
        Assert.Single(engine.GetQueueSnapshot());
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(10, 100)]
    [InlineData(20, 150)]
    [InlineData(1000, 500)]
    public void SkillBandWidensEveryTenSecondsAndIsCapped(
        int waitingSeconds,
        int expectedBand)
    {
        SkillBandManager manager = new SkillBandManager();

        Assert.Equal(
            expectedBand,
            manager.GetAllowedSkillDifference(
                TimeSpan.FromSeconds(waitingSeconds)));
    }

    [Fact]
    public void FindsCompatiblePlayersWhenOldestPlayerHasNoMatch()
    {
        DateTime now = DateTime.UtcNow;
        List<MatchmakingQueue> queue =
        [
            new MatchmakingQueue(
                1, 1, "Chennai", 2740, now.AddMinutes(-2), "Waiting"),
            new MatchmakingQueue(
                2, 2, "Chennai", 1234, now.AddSeconds(-20), "Waiting"),
            new MatchmakingQueue(
                3, 3, "Chennai", 1233, now.AddSeconds(-10), "Waiting")
        ];
        List<Player> players =
        [
            Player(1, "Chennai", 2740),
            Player(2, "Chennai", 1234),
            Player(3, "Chennai", 1233)
        ];

        List<Player> selected =
            new SkillBandManager().SelectCompatiblePlayers(queue, players);

        Assert.Equal(
            new[] { 3, 2 },
            selected.Select(player => player.PlayerID));
    }

    [Fact]
    public async Task WidenedSkillBandFormsMatchAfterTenSeconds()
    {
        FakeTimeProvider time = new FakeTimeProvider();
        RealTimeMatchmakingEngine engine = CreateEngine(timeProvider: time);
        await AddPlayers(engine, Player(1, "Asia", 1000), Player(2, "Asia", 1080));
        time.Advance(TimeSpan.FromSeconds(10));

        Assert.Single(await engine.FormMatchesAsync("Asia"));
    }

    [Fact]
    public async Task ContinuousRunnerWidensSkillBandAutomatically()
    {
        FakeTimeProvider time = new FakeTimeProvider();
        RealTimeMatchmakingEngine engine = CreateEngine(timeProvider: time);
        await AddPlayers(
            engine,
            Player(1, "Asia", 1000),
            Player(2, "Asia", 1080));
        using CancellationTokenSource cancellation =
            new CancellationTokenSource();
        Task runner = engine.RunContinuouslyAsync(
            TimeSpan.FromMilliseconds(10),
            cancellation.Token);

        await Task.Delay(100);
        Assert.Empty(engine.GetAllMatchParticipants());

        time.Advance(TimeSpan.FromSeconds(10));
        Stopwatch stopwatch = Stopwatch.StartNew();
        while (engine.GetMatchedPlayerCount() < 2 &&
               stopwatch.Elapsed < TimeSpan.FromSeconds(1))
        {
            await Task.Delay(10);
        }

        cancellation.Cancel();
        await runner;

        Assert.Equal(2L, engine.GetMatchedPlayerCount());
        Assert.Equal(1, (await engine.GetDashboardSnapshotAsync())
            .TotalMatchesFormed);
    }

    [Fact]
    public void RatingUpdatesUseOnlyThePlayersInTheFormedMatch()
    {
        using MatchArenaServiceSprint3Impl service =
            new MatchArenaServiceSprint3Impl();
        service.AddPlayer(Player(1, "Chennai", 1000));
        service.AddPlayer(Player(2, "Chennai", 1050));
        service.AddPlayer(Player(3, "Chennai", 1400));
        service.EnqueuePlayer(1, "Chennai");
        service.EnqueuePlayer(2, "Chennai");
        service.EnqueuePlayer(3, "Chennai");

        Matche match = service.FormMatch("Chennai") ??
            throw new InvalidOperationException("Expected a match to form.");
        List<MatchParticipant> participants =
            service.GetMatchParticipants(match.MatchID);
        Assert.DoesNotContain(
            participants,
            participant => participant.PlayerID == 3);

        service.SubmitMatchResult(match.MatchID, "Team A");
        foreach (MatchParticipant participant in participants)
            service.UpdateRating(participant.PlayerID, match.MatchID);

        Assert.Throws<KeyNotFoundException>(
            () => service.UpdateRating(3, match.MatchID));
    }

    [Fact]
    public async Task RankedStrategyRejectsPlayersOutsideItsBand()
    {
        RealTimeMatchmakingEngine engine = CreateEngine(new RankedStrategy());
        await AddPlayers(engine, Player(1, "Asia", 1000), Player(2, "Asia", 1100));

        Assert.Empty(await engine.FormMatchesAsync("Asia"));
    }

    [Fact]
    public async Task CasualStrategyMatchesPlayersInsideItsLooserBand()
    {
        RealTimeMatchmakingEngine engine = CreateEngine(new CasualStrategy());
        await AddPlayers(engine, Player(1, "Asia", 1000), Player(2, "Asia", 1200));

        Assert.Single(await engine.FormMatchesAsync("Asia"));
    }

    [Fact]
    public void BanRejectsUnknownPlayerWithPlayerNotFoundException()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();

        Assert.Throws<PlayerNotFoundException>(
            () => engine.BanPlayer(999, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void EnqueueUnknownPlayerIdThrowsPlayerNotFoundExceptionWithMessage()
    {
        using MatchArenaServiceSprint3Impl service =
            new MatchArenaServiceSprint3Impl();
        service.AddPlayer(Player(1, "Asia", 1000));

        Assert.True(service.EnqueuePlayer(1, "Asia"));

        PlayerNotFoundException exception =
            Assert.Throws<PlayerNotFoundException>(
                () => service.EnqueuePlayer(999, "Asia"));

        Assert.Equal("Player not found.", exception.Message);
    }

    [Fact]
    public async Task RejectsBannedPlayerWithExpectedExceptionAndMessage()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Player player = Player(1, "Asia", 1000);
        await engine.EnqueuePlayerAsync(player);
        engine.BanPlayer(player.PlayerID, TimeSpan.FromMinutes(1));

        PlayerBannedException exception = await Assert.ThrowsAsync<PlayerBannedException>(
            () => engine.EnqueuePlayerAsync(player));

        Assert.Equal("Player is currently banned.", exception.Message);
        Assert.Empty(engine.GetQueueSnapshot());
    }

    [Fact]
    public async Task RejectsInvalidPlayerId()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();

        ArgumentOutOfRangeException exception =
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => engine.EnqueuePlayerAsync(
                    Player(0, "Asia", 1000)));

        Assert.Contains("Player ID must be positive", exception.Message);
    }

    [Fact]
    public async Task RejectsOfflinePlayer()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();

        InvalidOperationException exception =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => engine.EnqueuePlayerAsync(
                    Player(1, "Asia", 1000, "Offline")));

        Assert.Equal(
            "Player must be online before joining the queue.",
            exception.Message);
    }

    [Fact]
    public async Task RejectsDuplicateQueueEntryForPlayer()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Player player = Player(1, "Asia", 1000);
        await engine.EnqueuePlayerAsync(player);

        await Assert.ThrowsAsync<PlayerAlreadyQueuedException>(
            () => engine.EnqueuePlayerAsync(
                Player(1, "Europe", 1400)));
        Assert.Equal("Asia", Assert.Single(engine.GetQueueSnapshot()).Region);
    }

    [Fact]
    public async Task DoesNotMatchAcrossRegions()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        await AddPlayers(engine, Player(1, "Asia", 1000), Player(2, "Europe", 1000));

        Assert.Empty(await engine.ProcessAllRegionsAsync());
        Assert.Equal(2, engine.GetQueueSnapshot().Count);
    }

    [Fact]
    public async Task ConcurrentMatchmakingNeverAssignsPlayerTwice()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        await AddPlayers(
            engine,
            Enumerable.Range(1, 100)
                .Select(id => Player(id, "Asia", 1000))
                .ToArray());

        IReadOnlyList<Matche>[] concurrentResults = await Task.WhenAll(
            Enumerable.Range(0, 10)
                .Select(_ => engine.FormMatchesAsync("Asia")));
        List<int> matchIds = concurrentResults
            .SelectMany(result => result)
            .Select(match => match.MatchID)
            .ToList();
        List<MatchParticipant> participants = matchIds
            .SelectMany(engine.GetMatchParticipants)
            .ToList();

        Assert.Equal(10, matchIds.Count);
        Assert.Equal(100, participants.Count);
        Assert.Equal(100, participants.Select(item => item.PlayerID).Distinct().Count());
        Assert.Empty(engine.GetQueueSnapshot());
    }

    [Fact]
    public async Task ProducesTwoThousandSessionsAcrossFiveRegionsWithinFifteenSeconds()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        string[] regions = { "Asia", "Europe", "North America", "South America", "Oceania" };
        QueueJoinProducer producer = new QueueJoinProducer(engine);
        using CancellationTokenSource cancellation =
            new CancellationTokenSource();
        Task runner = engine.RunContinuouslyAsync(
            TimeSpan.FromMilliseconds(25),
            cancellation.Token);
        Stopwatch stopwatch = Stopwatch.StartNew();

        int produced = await producer.ProduceSessionsAsync(
            2000,
            regions,
            (index, _) => Player(
                index + 1,
                regions[index % regions.Length],
                Random.Shared.Next(990, 1011)),
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(10));

        while (engine.GetMatchedPlayerCount() < 2000 &&
               stopwatch.Elapsed < TimeSpan.FromSeconds(15))
        {
            await Task.Delay(10);
        }

        stopwatch.Stop();
        cancellation.Cancel();
        await runner;

        MatchmakingDashboardSnapshot snapshot =
            await engine.GetDashboardSnapshotAsync();
        IReadOnlyList<MatchParticipant> participants =
            engine.GetAllMatchParticipants();
        Assert.Equal(2000, produced);
        Assert.Equal(2000, participants.Count);
        Assert.Equal(2000, participants.Select(item => item.PlayerID)
            .Distinct().Count());
        Assert.Equal(2000, snapshot.IndividualMatchLatencies.Count);
        Assert.All(
            snapshot.IndividualMatchLatencies,
            latency => Assert.True(
                latency.Latency < TimeSpan.FromSeconds(15)));
        Assert.Equal(
            2000,
            snapshot.IndividualMatchLatencies
                .Select(sample => sample.PlayerID)
                .Distinct()
                .Count());
        Assert.All(engine.GetAllMatches(), match =>
        {
            IReadOnlyList<MatchParticipant> matchParticipants =
                engine.GetMatchParticipants(match.MatchID);
            Assert.InRange(matchParticipants.Count, 2, 10);
            Assert.All(matchParticipants, participant => Assert.Equal(
                    regions[(participant.PlayerID - 1) % regions.Length],
                    match.Region));
        });
        Assert.Equal(5, snapshot.Regions.Count);
        Assert.True(snapshot.TotalMatchesFormed > 0);
        Assert.True(snapshot.MatchesFormedLastMinute > 0);
        Assert.True(snapshot.MinimumMatchLatency >= TimeSpan.Zero);
        Assert.True(snapshot.Percentile95MatchLatency >=
            snapshot.MinimumMatchLatency);
        Assert.True(snapshot.Percentile95MatchLatency <=
            snapshot.MaximumMatchLatency);
        Assert.True(snapshot.MaximumMatchLatency < TimeSpan.FromSeconds(15));
        Assert.All(snapshot.Regions, region =>
        {
            Assert.Equal(0, region.QueueDepth);
            Assert.Equal(10, region.TopPlayers.Count);
            Assert.True(region.AverageWaitingTime >= TimeSpan.Zero);
        });
        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(15),
            "The 2,000-player five-region run took " + stopwatch.Elapsed);
    }

    [Fact]
    public async Task DashboardAggregatesRegionalQueueAndTopTen()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        await AddPlayers(
            engine,
            Enumerable.Range(1, 12)
                .Select(id => Player(id, "Asia", id * 100))
                .ToArray());
        await engine.EnqueuePlayerAsync(Player(13, "Europe", 900));

        MatchmakingDashboardSnapshot dashboard =
            await engine.GetDashboardSnapshotAsync();
        RegionalDashboardSnapshot asia = Assert.Single(
            dashboard.Regions,
            region => region.Region == "Asia");

        Assert.Equal(12, asia.QueueDepth);
        Assert.Equal(10, asia.TopPlayers.Count);
        Assert.Equal(1200, asia.TopPlayers[0].SkillRating);
        Assert.True(asia.AverageWaitingTime >= TimeSpan.Zero);
    }

    [Fact]
    public async Task DashboardReportsMatchThroughputAndLatency()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        await AddPlayers(engine, Player(1, "Asia", 1000), Player(2, "Asia", 1000));
        await engine.FormMatchesAsync("Asia");

        MatchmakingDashboardSnapshot dashboard =
            await engine.GetDashboardSnapshotAsync();

        Assert.Equal(1, dashboard.MatchesFormedLastMinute);
        Assert.Equal(1, dashboard.TotalMatchesFormed);
        Assert.True(dashboard.AverageMatchLatency >= TimeSpan.Zero);
    }

    [Fact]
    public async Task SendsConcurrentMatchFoundNotifications()
    {
        RecordingNotifier notifier = new RecordingNotifier();
        RealTimeMatchmakingEngine engine = CreateEngine(notifier: notifier);
        await AddPlayers(
            engine,
            Enumerable.Range(1, 8)
                .Select(id => Player(id, "Asia", 1000))
                .ToArray());

        await engine.FormMatchesAsync("Asia");

        Assert.Equal(8, notifier.NotificationCount);
        Assert.True(notifier.MaximumConcurrentNotifications > 1);
    }

    [Fact]
    public async Task ContinuousRunnerFormsMatchesWithoutManualCalls()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        Task runner = engine.RunContinuouslyAsync(
            TimeSpan.FromMilliseconds(10),
            cancellation.Token);
        await AddPlayers(engine, Player(1, "Asia", 1000), Player(2, "Asia", 1000));

        await Task.Delay(100);
        cancellation.Cancel();
        await runner;

        Assert.Equal(1, (await engine.GetDashboardSnapshotAsync())
            .TotalMatchesFormed);
    }

    [Fact]
    public async Task ContinuousRunnerProcessesProducerSessionsAcrossRegions()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        string[] regions = { "Asia", "Europe", "North America", "South America", "Oceania" };
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        Task runner = engine.RunContinuouslyAsync(
            TimeSpan.FromSeconds(1),
            cancellation.Token);
        QueueJoinProducer producer = new QueueJoinProducer(engine);

        await producer.ProduceSessionsAsync(
            20,
            regions,
            (index, _) => Player(
                index + 1,
                regions[index % regions.Length],
                990 + (index % 21)),
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(250));
        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        cancellation.Cancel();
        await runner;

        MatchmakingDashboardSnapshot snapshot =
            await engine.GetDashboardSnapshotAsync();
        Assert.Equal(5, snapshot.TotalMatchesFormed);
        Assert.Empty(engine.GetQueueSnapshot());
    }

    [Fact]
    public async Task DequeueRemovesOnlyTheSelectedQueueEntry()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        long first = await engine.EnqueuePlayerAsync(Player(1, "Asia", 1000));
        await engine.EnqueuePlayerAsync(Player(2, "Asia", 1000));

        Assert.True(await engine.DequeuePlayerAsync(first));
        Assert.False(await engine.DequeuePlayerAsync(first));
        Assert.Equal(2, Assert.Single(engine.GetQueueSnapshot()).PlayerID);
    }

    [Fact]
    public async Task BanRemovesWaitingPlayerAndUnbanAllowsRequeue()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Player player = Player(1, "Asia", 1000);
        await engine.EnqueuePlayerAsync(player);

        engine.BanPlayer(player.PlayerID, TimeSpan.FromMinutes(1));
        Assert.Empty(engine.GetQueueSnapshot());
        Assert.True(engine.UnbanPlayer(player.PlayerID));
        Assert.True(await engine.EnqueuePlayerAsync(player) > 0);
    }

    [Fact]
    public async Task RejectsResultForUnknownWinningTeam()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Matche match = Assert.Single(await MatchTwoPlayers(engine));

        InvalidMatchResultException exception =
            Assert.Throws<InvalidMatchResultException>(
                () => engine.SubmitMatchResult(match.MatchID, "Team C"));

        Assert.Equal(
            "Winning team has no participants in this match.",
            exception.Message);
    }

    [Fact]
    public async Task RejectsSubmittingMatchResultTwice()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Matche match = Assert.Single(await MatchTwoPlayers(engine));
        engine.SubmitMatchResult(match.MatchID, "Team A");

        Assert.Throws<MatchResultAlreadySubmittedException>(
            () => engine.SubmitMatchResult(match.MatchID, "Team A"));
    }

    [Fact]
    public async Task RejectsRatingUpdateBeforeMatchResult()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Matche match = Assert.Single(await MatchTwoPlayers(engine));
        int playerId = engine.GetMatchParticipants(match.MatchID)[0].PlayerID;

        InvalidMatchStateException exception =
            Assert.Throws<InvalidMatchStateException>(
                () => engine.UpdateRating(playerId, match.MatchID));

        Assert.Equal(
            "Match result has not been submitted.",
            exception.Message);
    }

    [Fact]
    public async Task UpdatesRatingsForWinningAndLosingPlayers()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Matche match = Assert.Single(await MatchTwoPlayers(engine));
        IReadOnlyList<MatchParticipant> participants =
            engine.GetMatchParticipants(match.MatchID);
        int winner = participants.Single(item => item.Team == "Team A").PlayerID;
        int loser = participants.Single(item => item.Team == "Team B").PlayerID;
        engine.SubmitMatchResult(match.MatchID, "Team A");

        int winnerRating = engine.UpdateRating(winner, match.MatchID);
        int loserRating = engine.UpdateRating(loser, match.MatchID);

        Assert.Equal(1016, winnerRating);
        Assert.Equal(984, loserRating);
    }

    [Fact]
    public void RatingUpdateUsesMockedDaoAndOriginalMatchRatings()
    {
        Mock<IRatingUpdateDao> dao = new Mock<IRatingUpdateDao>();
        RatingMatchData initialData = CreateRatingData(1000, 1000);
        RatingMatchData afterFirstUpdate = CreateRatingData(1016, 1000);
        int calls = 0;
        dao.Setup(repository => repository.ExecuteRatingUpdate(
                It.IsAny<int>(),
                10,
                It.IsAny<Func<RatingMatchData, int>>()))
            .Returns((
                int playerId,
                int matchId,
                Func<RatingMatchData, int> calculate) =>
                calculate(Interlocked.Increment(ref calls) == 1
                    ? initialData
                    : afterFirstUpdate));
        RatingUpdateService ratingService =
            new RatingUpdateService(dao.Object);

        RatingUpdateResult winner = ratingService.UpdateRating(1, 10);
        RatingUpdateResult loser = ratingService.UpdateRating(2, 10);

        Assert.Equal(1016, winner.NewRating);
        Assert.Equal(984, loser.NewRating);
        Assert.Equal("player-1", winner.Player.Username);
        dao.Verify(repository => repository.ExecuteRatingUpdate(
            It.IsAny<int>(),
            10,
            It.IsAny<Func<RatingMatchData, int>>()), Times.Exactly(2));
    }

    [Fact]
    public async Task RejectsRatingUpdateForNonParticipant()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Matche match = Assert.Single(await MatchTwoPlayers(engine));
        engine.SubmitMatchResult(match.MatchID, "Team A");

        Assert.Throws<InvalidMatchStateException>(
            () => engine.UpdateRating(999, match.MatchID));
    }

    [Fact]
    public async Task RejectsDuplicateRatingUpdate()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        Matche match = Assert.Single(await MatchTwoPlayers(engine));
        int playerId = engine.GetMatchParticipants(match.MatchID)[0].PlayerID;
        engine.SubmitMatchResult(match.MatchID, "Team A");
        engine.UpdateRating(playerId, match.MatchID);

        Assert.Throws<InvalidMatchStateException>(
            () => engine.UpdateRating(playerId, match.MatchID));
    }

    [Fact]
    public void InMemoryAnalyticsProvidesTheFourCollectionQueries()
    {
        DateTime now = DateTime.UtcNow;
        Player[] players =
        {
            Player(1, "Asia", 1000),
            new Player(2, "Offline", "Asia", 1200, "Offline"),
            Player(3, "Europe", 1400)
        };
        MatchmakingQueue[] entries =
        {
            new MatchmakingQueue(1, 1, "Asia", 1000,
                now.AddMinutes(-20), "Waiting"),
            new MatchmakingQueue(2, 2, "aSia", 1200,
                now.AddMinutes(-5), "Waiting"),
            new MatchmakingQueue(3, 3, "Europe", 1400,
                now.AddMinutes(-30), "Cancelled")
        };

        Assert.Equal(
            new[] { 1, 3 },
            InMemoryAnalytics.GetPlayersByStatus(players, "online")
                .Select(player => player.PlayerID));
        Assert.Equal(2, InMemoryAnalytics.GetQueueDepthByRegion(entries)["ASIA"]);
        Assert.Equal(
            new[] { 1 },
            InMemoryAnalytics.GetLongWaitingPlayers(
                entries, now, TimeSpan.FromMinutes(10))
                .Select(entry => entry.PlayerID));
        Assert.Equal(
            new[] { 3, 2 },
            InMemoryAnalytics.GetTopPlayers(players, 2)
                .Select(player => player.PlayerID));

        Assert.Empty(InMemoryAnalytics.GetPlayersByStatus(null, "Online"));
        Assert.Empty(InMemoryAnalytics.GetQueueDepthByRegion(null));
        Assert.Empty(InMemoryAnalytics.GetLongWaitingPlayers(
            null, now, TimeSpan.Zero));
        Assert.Empty(InMemoryAnalytics.GetTopPlayers(null, 3));
        Assert.Empty(InMemoryAnalytics.GetTopPlayers(players, 0));
        Assert.Throws<ArgumentException>(
            () => InMemoryAnalytics.GetPlayersByStatus(players, " "));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => InMemoryAnalytics.GetLongWaitingPlayers(
                entries, now, TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void AnalyticsHandleNullAndEmptyCollections()
    {
        Assert.Empty(MatchArenaAnalytics.GetPlayersByStatus(null, "Online"));
        Assert.Empty(MatchArenaAnalytics.GetPlayersByStatus(
            Array.Empty<Player>(),
            "Online"));
        Assert.Empty(MatchArenaAnalytics.GetQueueDepthByRegion(null));
        Assert.Empty(MatchArenaAnalytics.GetQueueDepthByRegion(
            Array.Empty<MatchmakingQueue>()));
        Assert.Empty(MatchArenaAnalytics.GetTopPlayers(null, 10));
        Assert.Empty(MatchArenaAnalytics.GetLongWaitingPlayers(
            null,
            DateTime.UtcNow,
            TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void AnalyticsHandleTiesDeterministically()
    {
        Player[] players =
        {
            Player(3, "Asia", 1200),
            Player(1, "Asia", 1200),
            Player(2, "Asia", 1200)
        };

        Assert.Equal(
            new[] { 1, 2 },
            MatchArenaAnalytics.GetTopPlayers(players, 2)
                .Select(player => player.PlayerID));
    }

    [Fact]
    public void AnalyticsCountRegionsWithoutCaseSensitivity()
    {
        MatchmakingQueue[] entries =
        {
            QueueEntry(1, "Asia"),
            QueueEntry(2, "asia"),
            QueueEntry(3, "Europe")
        };

        Dictionary<string, int> depths =
            MatchArenaAnalytics.GetQueueDepthByRegion(entries);

        Assert.Equal(2, depths["ASIA"]);
        Assert.Equal(1, depths["europe"]);
    }

    [Fact]
    public void AnalyticsRejectNegativeWaitThreshold()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => MatchArenaAnalytics.GetLongWaitingPlayers(
                Array.Empty<MatchmakingQueue>(),
                DateTime.UtcNow,
                TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void DashboardReportsPerPlayerLatencyStatistics()
    {
        MatchmakingDashboardSnapshot snapshot =
            new MatchmakingDashboardSnapshot(
                DateTime.UtcNow,
                Array.Empty<RegionalDashboardSnapshot>(),
                0,
                0,
                new[]
                {
                    new PlayerMatchLatency(
                        1, 1, TimeSpan.FromMilliseconds(20)),
                    new PlayerMatchLatency(
                        2, 1, TimeSpan.FromMilliseconds(10)),
                    new PlayerMatchLatency(
                        3, 2, TimeSpan.FromMilliseconds(30)),
                    new PlayerMatchLatency(
                        4, 2, TimeSpan.FromMilliseconds(40))
                });

        Assert.Equal(TimeSpan.FromMilliseconds(10), snapshot.MinimumMatchLatency);
        Assert.Equal(TimeSpan.FromMilliseconds(40), snapshot.MaximumMatchLatency);
        Assert.Equal(
            TimeSpan.FromMilliseconds(40),
            snapshot.Percentile95MatchLatency);
        Assert.Equal(
            new[] { 10, 20, 30, 40 },
            snapshot.IndividualMatchLatencies
                .Select(sample => (int)sample.Latency.TotalMilliseconds));
    }

    [Fact]
    public async Task PipelineStartsAndStopsWithoutLosingQueuedSessions()
    {
        RealTimeMatchmakingEngine engine = CreateEngine();
        MatchmakingPipeline pipeline = new MatchmakingPipeline(engine);
        pipeline.Start();

        int produced = await pipeline.Producer.ProduceSessionsAsync(
            4,
            new[] { "Asia" },
            (index, region) => Player(index + 1, region, 1000 + index),
            TimeSpan.Zero,
            TimeSpan.Zero);
        Stopwatch timeout = Stopwatch.StartNew();
        while (engine.GetMatchedPlayerCount() < 4 &&
               timeout.Elapsed < TimeSpan.FromSeconds(2))
        {
            await Task.Delay(10);
        }

        await pipeline.StopAsync();

        Assert.False(pipeline.IsRunning);
        Assert.Equal(4, produced);
        Assert.Equal(4L, engine.GetMatchedPlayerCount());
    }

    [Fact]
    public void DatabaseConnectionStringComesFromTheCopiedConfiguration()
    {
        string connectionString = PropertyUtil.GetPropertyString();

        Assert.Contains(
            "Initial Catalog=MatchArenaDB",
            connectionString,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "Integrated Security=True",
            connectionString,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProducerRejectsNegativeSessionCount()
    {
        QueueJoinProducer producer =
            new QueueJoinProducer(CreateEngine());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => producer.ProduceSessionsAsync(
                -1,
                new[] { "Asia" },
                (index, region) => Player(index + 1, region, 1000),
                TimeSpan.Zero,
                TimeSpan.Zero));
    }

    private static RealTimeMatchmakingEngine CreateEngine(
        MatchmakingStrategy? strategy = null,
        IMatchFoundNotifier? notifier = null,
        TimeProvider? timeProvider = null)
    {
        return new RealTimeMatchmakingEngine(
            strategy,
            notifier ?? new NullMatchFoundNotifier(),
            timeProvider);
    }

    private static Player Player(
        int id,
        string region,
        int rating,
        string status = "Online")
    {
        return new Player(
            id,
            "player-" + id,
            region,
            rating,
            status);
    }

    private static MatchmakingQueue QueueEntry(long id, string region)
    {
        return new MatchmakingQueue(
            id,
            (int)id,
            region,
            1000,
            DateTime.UtcNow,
            "Waiting");
    }

    private static RatingMatchData CreateRatingData(
        int playerOneRating,
        int playerTwoRating)
    {
        return new RatingMatchData(
            "Team A",
            new[]
            {
                new RatingMatchParticipant(
                    1,
                    "Team A",
                    playerOneRating,
                    "player-1",
                    "Asia",
                    "Online"),
                new RatingMatchParticipant(
                    2,
                    "Team B",
                    playerTwoRating,
                    "player-2",
                    "Asia",
                    "Online")
            });
    }

    private static async Task<long[]> AddPlayers(
        RealTimeMatchmakingEngine engine,
        params Player[] players)
    {
        return await Task.WhenAll(players.Select(player =>
            engine.EnqueuePlayerAsync(player)));
    }

    private static async Task<IReadOnlyList<Matche>> MatchTwoPlayers(
        RealTimeMatchmakingEngine engine)
    {
        await AddPlayers(engine, Player(1, "Asia", 1000), Player(2, "Asia", 1000));
        return await engine.FormMatchesAsync("Asia");
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _currentTime =
            new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow()
        {
            return _currentTime;
        }

        public void Advance(TimeSpan amount)
        {
            _currentTime = _currentTime.Add(amount);
        }
    }

    private sealed class RecordingNotifier : IMatchFoundNotifier
    {
        private int _currentConcurrent;
        private int _maximumConcurrent;
        private int _notificationCount;

        public int NotificationCount => _notificationCount;
        public int MaximumConcurrentNotifications => _maximumConcurrent;

        public async Task NotifyAsync(
            Matche match,
            Player player,
            CancellationToken cancellationToken)
        {
            int current = Interlocked.Increment(ref _currentConcurrent);
            int observedMaximum;
            do
            {
                observedMaximum = _maximumConcurrent;
                if (observedMaximum >= current)
                    break;
            }
            while (Interlocked.CompareExchange(
                ref _maximumConcurrent,
                current,
                observedMaximum) != observedMaximum);

            Interlocked.Increment(ref _notificationCount);
            await Task.Delay(10, cancellationToken);
            Interlocked.Decrement(ref _currentConcurrent);
        }
    }
}
