using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MatchArena.Analytics;
using MatchArena.dao;
using MatchArena.Entities;
using MatchArena.Exceptions;
using MatchArena.Matchmaking;
using MatchArena.Notifications;
using MatchArena.Strategies;
using MatchArena.Pipeline;

namespace MatchArena.Services
{
    public sealed class RealTimeMatchmakingEngine
    {
        private sealed class QueueTicket
        {
            public MatchmakingQueue Entry { get; }
            public Player Player { get; }
            public int AllowedSkillDifference;

            public QueueTicket(
                MatchmakingQueue entry,
                Player player,
                int startingSkillBand)
            {
                Entry = entry;
                Player = player;
                AllowedSkillDifference = startingSkillBand;
            }
        }

        private sealed class MatchRecord
        {
            public Matche Match { get; }
            public List<MatchParticipant> Participants { get; }
            public Dictionary<int, int> InitialRatings { get; }
            public MatchResult? Result { get; set; }
            public object SyncRoot { get; } = new object();

            public MatchRecord(
                Matche match,
                List<MatchParticipant> participants,
                Dictionary<int, int> initialRatings)
            {
                Match = match;
                Participants = participants;
                InitialRatings = initialRatings;
            }
        }

        private readonly ConcurrentDictionary<long, QueueTicket> _waiting =
            new ConcurrentDictionary<long, QueueTicket>();
        private readonly ConcurrentDictionary<int, Player> _players =
            new ConcurrentDictionary<int, Player>();
        private readonly ConcurrentDictionary<int, byte> _queuedPlayers =
            new ConcurrentDictionary<int, byte>();
        private readonly object _playerStateLock = new object();
        private readonly HashSet<int> _activeMatchPlayers = new HashSet<int>();
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _regionLocks =
            new ConcurrentDictionary<string, SemaphoreSlim>(
                StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<int, DateTime> _bans =
            new ConcurrentDictionary<int, DateTime>();
        private readonly ConcurrentDictionary<int, MatchRecord> _matches =
            new ConcurrentDictionary<int, MatchRecord>();
        private readonly ConcurrentDictionary<(int PlayerId, int MatchId), byte>
            _ratingUpdates =
                new ConcurrentDictionary<(int PlayerId, int MatchId), byte>();
        private readonly ConcurrentQueue<DateTime> _formedMatchTimes =
            new ConcurrentQueue<DateTime>();
        private readonly PipelineMetrics _pipelineMetrics =
            new PipelineMetrics();
        private readonly ConcurrentDictionary<string, ConcurrentQueue<TimeSpan>>
            _regionalWaitSamples =
                new ConcurrentDictionary<string, ConcurrentQueue<TimeSpan>>(
                    StringComparer.OrdinalIgnoreCase);
        private readonly SkillBandManager _skillBandManager =
            new SkillBandManager();
        private readonly RegionalAggregator _regionalAggregator =
            new RegionalAggregator();
        private readonly MatchmakingStrategy _strategy;
        private readonly IMatchFoundNotifier _notifier;
        private readonly TimeProvider _timeProvider;
        private long _nextQueueEntryId;
        private int _nextMatchId;
        private int _nextParticipantId;
        private int _nextResultId;
        private long _totalMatchesFormed;
        private long _totalParticipantsMatched;

        public RealTimeMatchmakingEngine(
            MatchmakingStrategy? strategy = null,
            IMatchFoundNotifier? notifier = null,
            TimeProvider? timeProvider = null)
        {
            this._strategy = strategy ?? new RankedStrategy();
            this._notifier = notifier ?? new NullMatchFoundNotifier();
            this._timeProvider = timeProvider ?? TimeProvider.System;
        }

        public Task<long> EnqueuePlayerAsync(
            Player player,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(player);
            cancellationToken.ThrowIfCancellationRequested();

            if (player.PlayerID <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(player),
                    "Player ID must be positive.");

            if (!string.Equals(
                    player.Status,
                    "Online",
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    "Player must be online before joining the queue.");

            DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
            if (_bans.TryGetValue(player.PlayerID, out DateTime expiresAt))
            {
                if (expiresAt > now)
                    throw new PlayerBannedException(
                        "Player is currently banned.");

                _bans.TryRemove(player.PlayerID, out _);
            }

            lock (_playerStateLock)
            {
                if (_activeMatchPlayers.Contains(player.PlayerID))
                    throw new InvalidMatchStateException(
                        "Player is already in an active match.");
                if (!_queuedPlayers.TryAdd(player.PlayerID, 0))
                    throw new PlayerAlreadyQueuedException(
                        "Player is already in the queue.");
            }

            try
            {
                Player registeredPlayer = _players.AddOrUpdate(
                    player.PlayerID,
                    player,
                    (_, existing) =>
                    {
                        if (!string.Equals(
                                existing.Username,
                                player.Username,
                                StringComparison.Ordinal))
                            throw new InvalidOperationException(
                                "Player ID is already registered to another player.");

                        existing.Status = player.Status;
                        existing.Region = player.Region;
                        return existing;
                    });

                long queueEntryId =
                    Interlocked.Increment(ref _nextQueueEntryId);
                MatchmakingQueue entry = new MatchmakingQueue(
                    queueEntryId,
                    registeredPlayer.PlayerID,
                    registeredPlayer.Region,
                    registeredPlayer.SkillRating,
                    now,
                    "Waiting");

                if (!_waiting.TryAdd(
                        queueEntryId,
                        new QueueTicket(
                            entry,
                            registeredPlayer,
                            _strategy.InitialSkillDifferenceLimit)))
                    throw new InvalidOperationException(
                        "Could not add the player to the queue.");

                return Task.FromResult(queueEntryId);
            }
            catch
            {
                _queuedPlayers.TryRemove(player.PlayerID, out _);
                throw;
            }
        }

        public async Task<bool> DequeuePlayerAsync(
            long queueEntryId,
            CancellationToken cancellationToken = default)
        {
            if (!_waiting.TryGetValue(queueEntryId, out QueueTicket? ticket))
                return false;

            SemaphoreSlim regionLock = GetRegionLock(ticket.Entry.Region);
            await regionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!_waiting.TryRemove(queueEntryId, out ticket))
                    return false;

                ticket.Entry.Status = "Cancelled";
                lock (_playerStateLock)
                    _queuedPlayers.TryRemove(ticket.Entry.PlayerID, out _);
                return true;
            }
            finally
            {
                regionLock.Release();
            }
        }

        public void BanPlayer(int playerId, TimeSpan duration)
        {
            if (playerId <= 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            if (duration <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(duration));
            if (!_players.ContainsKey(playerId))
                throw new PlayerNotFoundException("Player not found.");

            _bans[playerId] = _timeProvider.GetUtcNow().UtcDateTime.Add(duration);
            QueueTicket? ticket = _waiting.Values.FirstOrDefault(
                entry => entry.Entry.PlayerID == playerId);
            if (ticket != null)
                DequeuePlayerAsync(ticket.Entry.QueueEntryID)
                    .GetAwaiter()
                    .GetResult();
        }

        public bool UnbanPlayer(int playerId)
        {
            if (playerId <= 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            return _bans.TryRemove(playerId, out _);
        }

        public async Task<IReadOnlyList<Matche>> FormMatchesAsync(
            string region,
            CancellationToken cancellationToken = default,
            int maximumPlayersPerMatch = 10)
        {
            if (string.IsNullOrWhiteSpace(region))
                throw new ArgumentException(
                    "Region is required.",
                    nameof(region));
            if (maximumPlayersPerMatch < 2)
                throw new ArgumentOutOfRangeException(
                    nameof(maximumPlayersPerMatch));

            List<Matche> formed = new List<Matche>();
            List<(Matche Match, List<Player> Players)> notifications =
                new List<(Matche, List<Player>)>();
            SemaphoreSlim regionLock = GetRegionLock(region);

            await regionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    List<QueueTicket> regionalQueue = _waiting.Values
                        .Where(ticket => string.Equals(
                            ticket.Entry.Region,
                            region,
                            StringComparison.OrdinalIgnoreCase))
                        .OrderBy(ticket => ticket.Entry.JoinedAt)
                        .ToList();

                    if (regionalQueue.Count < 2)
                        break;

                    QueueTicket anchor = regionalQueue[0];
                    DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
                    TimeSpan waitingTime = now - anchor.Entry.JoinedAt;
                    int allowedDifference =
                        Math.Max(
                            Volatile.Read(ref anchor.AllowedSkillDifference),
                            Math.Min(
                                _strategy.SkillDifferenceLimit,
                                _skillBandManager.GetAllowedSkillDifference(
                                    waitingTime,
                                    _strategy.InitialSkillDifferenceLimit)));

                    List<QueueTicket> selected = new List<QueueTicket>
                    {
                        anchor
                    };
                    selected.AddRange(regionalQueue
                        .Skip(1)
                        .Where(ticket => _strategy.CanMatch(
                            anchor.Entry,
                            ticket.Entry,
                            allowedDifference))
                        .Take(maximumPlayersPerMatch - 1));

                    if (selected.Count < 2)
                        break;

                    lock (_playerStateLock)
                    {
                        if (selected.Any(ticket =>
                                _activeMatchPlayers.Contains(
                                    ticket.Entry.PlayerID)))
                            throw new InvalidOperationException(
                                "A selected player already has an active match.");

                        foreach (QueueTicket ticket in selected)
                        {
                            _activeMatchPlayers.Add(ticket.Entry.PlayerID);
                            _waiting.TryRemove(ticket.Entry.QueueEntryID, out _);
                            _queuedPlayers.TryRemove(ticket.Entry.PlayerID, out _);
                            ticket.Entry.Status = "Matched";
                        }
                    }

                    DateTime formedAt = _timeProvider.GetUtcNow().UtcDateTime;
                    int matchId = Interlocked.Increment(ref _nextMatchId);
                    Matche match = new Matche(
                        matchId,
                        region,
                        formedAt,
                        "InProgress");
                    List<MatchParticipant> participants =
                        new List<MatchParticipant>(selected.Count);
                    Dictionary<int, int> initialRatings =
                        new Dictionary<int, int>(selected.Count);

                    for (int index = 0; index < selected.Count; index++)
                    {
                        QueueTicket ticket = selected[index];
                        string team = index % 2 == 0 ? "Team A" : "Team B";
                        participants.Add(new MatchParticipant(
                            Interlocked.Increment(ref _nextParticipantId),
                            matchId,
                            ticket.Player.PlayerID,
                            team));
                        initialRatings[ticket.Player.PlayerID] =
                            ticket.Player.SkillRating;
                        TimeSpan latency = formedAt - ticket.Entry.JoinedAt;
                        _pipelineMetrics.RecordPlayerMatch(
                            ticket.Entry.PlayerID,
                            matchId,
                            latency);
                        ConcurrentQueue<TimeSpan> regionalSamples =
                            _regionalWaitSamples.GetOrAdd(
                                region,
                                _ => new ConcurrentQueue<TimeSpan>());
                        regionalSamples.Enqueue(latency);
                        while (regionalSamples.Count > 10000)
                            regionalSamples.TryDequeue(out _);
                    }

                    _matches[matchId] = new MatchRecord(
                        match,
                        participants,
                        initialRatings);
                    Interlocked.Add(
                        ref _totalParticipantsMatched,
                        participants.Count);
                    RecordMatchFormed(formedAt);
                    formed.Add(match);
                    notifications.Add((
                        match,
                        selected.Select(ticket => ticket.Player).ToList()));
                }
            }
            finally
            {
                regionLock.Release();
            }

            await Task.WhenAll(notifications.SelectMany(notification =>
                notification.Players.Select(player =>
                    _notifier.NotifyAsync(
                        notification.Match,
                        player,
                        cancellationToken)))).ConfigureAwait(false);

            return formed;
        }

        public async Task<IReadOnlyList<Matche>> ProcessAllRegionsAsync(
            CancellationToken cancellationToken = default)
        {
            string[] regions = _waiting.Values
                .Select(ticket => ticket.Entry.Region)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            IReadOnlyList<Matche>[] matchesByRegion = await Task.WhenAll(
                regions.Select(region =>
                    FormMatchesAsync(region, cancellationToken)))
                .ConfigureAwait(false);

            return matchesByRegion.SelectMany(items => items).ToList();
        }

        public async Task RunContinuouslyAsync(
            TimeSpan interval,
            CancellationToken cancellationToken)
        {
            if (interval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(interval));

            using PeriodicTimer timer = new PeriodicTimer(interval);
            try
            {
                do
                {
                    await ProcessAllRegionsAsync(cancellationToken)
                        .ConfigureAwait(false);
                }
                while (await timer.WaitForNextTickAsync(cancellationToken)
                    .ConfigureAwait(false));
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
            }
        }

        public void WidenWaitingPlayerSkillBands()
        {
            DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
            foreach (QueueTicket ticket in _waiting.Values)
            {
                TimeSpan waitingTime = now - ticket.Entry.JoinedAt;
                int allowedDifference = Math.Min(
                    _strategy.SkillDifferenceLimit,
                    _skillBandManager.GetAllowedSkillDifference(
                        waitingTime,
                        _strategy.InitialSkillDifferenceLimit));
                Interlocked.Exchange(
                    ref ticket.AllowedSkillDifference,
                    allowedDifference);
            }
        }

        public void SubmitMatchResult(int matchId, string winningTeam)
        {
            if (string.IsNullOrWhiteSpace(winningTeam))
                throw new ArgumentException(
                    "Winning team is required.",
                    nameof(winningTeam));
            if (!_matches.TryGetValue(matchId, out MatchRecord? record))
                throw new KeyNotFoundException("Match not found.");

            lock (record.SyncRoot)
            {
                if (record.Result != null)
                    throw new MatchResultAlreadySubmittedException(
                        "Result already submitted for this match.");
                if (!string.Equals(
                        record.Match.Status,
                        "InProgress",
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidMatchStateException(
                        "Match is not in progress.");
                if (!record.Participants.Any(participant =>
                        string.Equals(
                            participant.Team,
                            winningTeam,
                            StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidMatchResultException(
                        "Winning team has no participants in this match.");

                record.Result = new MatchResult(
                    Interlocked.Increment(ref _nextResultId),
                    matchId,
                    winningTeam,
                    _timeProvider.GetUtcNow().UtcDateTime);
                record.Match.Status = "Completed";
                lock (_playerStateLock)
                {
                    foreach (MatchParticipant participant in record.Participants)
                        _activeMatchPlayers.Remove(participant.PlayerID);
                }
            }
        }

        public int UpdateRating(int playerId, int matchId)
        {
            if (!_matches.TryGetValue(matchId, out MatchRecord? record))
                throw new KeyNotFoundException("Match not found.");

            lock (record.SyncRoot)
            {
                if (record.Result == null)
                    throw new InvalidMatchStateException(
                        "Match result has not been submitted.");
                if (!_ratingUpdates.TryAdd((playerId, matchId), 0))
                    throw new InvalidMatchStateException(
                        "Player rating already updated for this match.");

                try
                {
                    MatchParticipant? participant =
                        record.Participants.FirstOrDefault(item =>
                            item.PlayerID == playerId);
                    if (participant == null)
                        throw new InvalidMatchStateException(
                            "Player did not participate in this match.");

                    List<MatchParticipant> opponents =
                        record.Participants.Where(item =>
                            !string.Equals(
                                item.Team,
                                participant.Team,
                                StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    if (opponents.Count == 0)
                        throw new InvalidMatchStateException(
                            "No opponents were recorded for this match.");
                    if (!_players.TryGetValue(playerId, out Player? player))
                        throw new PlayerNotFoundException("Player not found.");

                    int rating = record.InitialRatings[playerId];
                    double opponentAverage = opponents.Average(item =>
                        record.InitialRatings[item.PlayerID]);
                    bool won = string.Equals(
                        participant.Team,
                        record.Result.WinningTeam,
                        StringComparison.OrdinalIgnoreCase);

                    int newRating = EloRatingCalculator.Calculate(
                        rating,
                        opponentAverage,
                        won);
                    player.SkillRating = newRating;
                    return newRating;
                }
                catch
                {
                    _ratingUpdates.TryRemove((playerId, matchId), out _);
                    throw;
                }
            }
        }

        public List<LeaderboardEntry> GetLeaderboardSnapshot(
            string region,
            int topN)
        {
            if (string.IsNullOrWhiteSpace(region))
                throw new ArgumentException(
                    "Region is required.",
                    nameof(region));
            if (topN <= 0)
                throw new ArgumentOutOfRangeException(nameof(topN));

            return _players.Values
                .Where(player => string.Equals(
                    player.Region,
                    region,
                    StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(player => player.SkillRating)
                .ThenBy(player => player.PlayerID)
                .Take(topN)
                .Select((player, index) => new LeaderboardEntry(
                    index + 1,
                    player.PlayerID,
                    player.SkillRating,
                _timeProvider.GetUtcNow().UtcDateTime))
                .ToList();
        }

        public IReadOnlyList<Matche> GetAllMatches()
        {
            return _matches.Values
                .Select(record =>
                {
                    lock (record.SyncRoot)
                    {
                        return new Matche(
                            record.Match.MatchID,
                            record.Match.Region,
                            record.Match.FormedAt,
                            record.Match.Status);
                    }
                })
                .ToList();
        }

        public IReadOnlyList<MatchmakingQueue> GetQueueSnapshot()
        {
            return _waiting.Values
                .Select(ticket => new MatchmakingQueue(
                    ticket.Entry.QueueEntryID,
                    ticket.Entry.PlayerID,
                    ticket.Entry.Region,
                    ticket.Entry.SkillRating,
                    ticket.Entry.JoinedAt,
                    ticket.Entry.Status))
                .ToList();
        }

        public IReadOnlyList<MatchParticipant> GetMatchParticipants(int matchId)
        {
            if (!_matches.TryGetValue(matchId, out MatchRecord? record))
                throw new KeyNotFoundException("Match not found.");

            lock (record.SyncRoot)
            {
                return record.Participants
                    .Select(participant => new MatchParticipant(
                        participant.ParticipantID,
                        participant.MatchID,
                        participant.PlayerID,
                        participant.Team))
                    .ToList();
            }
        }

        public IReadOnlyList<MatchParticipant> GetAllMatchParticipants()
        {
            return _matches.Values
                .SelectMany(record =>
                {
                    lock (record.SyncRoot)
                    {
                        return record.Participants
                            .Select(participant => new MatchParticipant(
                                participant.ParticipantID,
                                participant.MatchID,
                                participant.PlayerID,
                                participant.Team))
                            .ToArray();
                    }
                })
                .ToList();
        }

        public long GetMatchedPlayerCount()
        {
            return Interlocked.Read(ref _totalParticipantsMatched);
        }

        public async Task<MatchmakingDashboardSnapshot>
            GetDashboardSnapshotAsync(
                CancellationToken cancellationToken = default)
        {
            DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
            string[] regions = _players.Values
                .Select(player => player.Region)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(region => region)
                .ToArray();

            RegionalDashboardSnapshot[] regionalSnapshots =
                await _regionalAggregator.AggregateAsync(
                    regions,
                    region => AggregateRegion(region, now),
                    cancellationToken).ConfigureAwait(false);

            TrimMatchTimestamps(now);
            return new MatchmakingDashboardSnapshot(
                now,
                regionalSnapshots,
                _formedMatchTimes.Count,
                Interlocked.Read(ref _totalMatchesFormed),
                _pipelineMetrics.GetPlayerLatencies());
        }

        private RegionalDashboardSnapshot AggregateRegion(
            string region,
            DateTime now)
        {
            QueueTicket[] regionalQueue = _waiting.Values
                .Where(ticket => string.Equals(
                    ticket.Entry.Region,
                    region,
                    StringComparison.OrdinalIgnoreCase))
                .ToArray();

            TimeSpan[] waitingSamples = regionalQueue
                .Select(ticket => now - ticket.Entry.JoinedAt)
                .Concat(
                    _regionalWaitSamples.TryGetValue(
                        region,
                        out ConcurrentQueue<TimeSpan>? completedWaits)
                        ? completedWaits.ToArray()
                        : Array.Empty<TimeSpan>())
                .ToArray();
            TimeSpan averageWaiting = waitingSamples.Length == 0
                ? TimeSpan.Zero
                : TimeSpan.FromTicks((long)waitingSamples.Average(
                    waitingTime => waitingTime.Ticks));

            List<Player> topPlayers = _players.Values
                .Where(player => string.Equals(
                    player.Region,
                    region,
                    StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(player => player.SkillRating)
                .ThenBy(player => player.PlayerID)
                .Take(10)
                .ToList();

            return new RegionalDashboardSnapshot(
                region,
                regionalQueue.Length,
                averageWaiting,
                topPlayers);
        }

        private SemaphoreSlim GetRegionLock(string region)
        {
            return _regionLocks.GetOrAdd(
                region,
                _ => new SemaphoreSlim(1, 1));
        }

        private void RecordMatchFormed(DateTime formedAt)
        {
            _formedMatchTimes.Enqueue(formedAt);
            Interlocked.Increment(ref _totalMatchesFormed);
            TrimMatchTimestamps(formedAt);
        }

        private void TrimMatchTimestamps(DateTime now)
        {
            DateTime cutoff = now.AddMinutes(-1);
            while (_formedMatchTimes.TryPeek(out DateTime formedAt) &&
                   formedAt < cutoff)
            {
                _formedMatchTimes.TryDequeue(out _);
            }

        }
    }
}
