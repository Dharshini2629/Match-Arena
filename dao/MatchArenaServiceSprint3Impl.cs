
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using MatchArena.Analytics;
using MatchArena.Entities;
using MatchArena.Exceptions;
using MatchArena.Matchmaking;
using MatchArena.Notifications;
using MatchArena.Util;

namespace MatchArena.dao
{
    public class MatchArenaServiceSprint3Impl : IMatchArenaService, IDisposable
    {
        private readonly EventBatchWriter _eventBatchWriter =
            new EventBatchWriter();
        private readonly MatchAlertService _matchAlertService =
            new MatchAlertService();

        private readonly List<Player> _players =
            new List<Player>();

        private readonly List<MatchmakingQueue> _queue =
            new List<MatchmakingQueue>();

        private readonly List<Matche> _matches =
            new List<Matche>();

        private readonly List<MatchParticipant> _participants =
            new List<MatchParticipant>();

        private readonly List<MatchResult> _results =
            new List<MatchResult>();

        private readonly Dictionary<int, (DateTime Expiry, string Reason)> _bans =
            new Dictionary<int, (DateTime, string)>();

        private readonly HashSet<(int PlayerID, int MatchID)> _ratingUpdates =
            new HashSet<(int, int)>();

        private readonly SkillBandManager _skillBandManager =
            new SkillBandManager();

        private readonly MatchNotificationService _notificationService =
            new MatchNotificationService();

        private readonly object _queueLock = new object();

        private long _nextQueueEntryId = 1;
        private int _nextMatchId = 1;
        private int _nextParticipantId = 1;
        private int _nextResultId = 1;

        // Add player to the service.
        public void AddPlayer(Player player)
        {
            if (player == null)
                throw new ArgumentNullException(nameof(player));

            lock (_queueLock)
            {
                if (_players.Any(p => p.PlayerID == player.PlayerID))
                    throw new ArgumentException("Player already exists.");

                _players.Add(player);
            }
        }

        // 1. Enqueue Player
        public bool EnqueuePlayer(int playerId, string region)
        {
            EnqueuePlayerAndGetQueueEntryId(playerId, region);
            return true;
        }

        public long EnqueuePlayerAndGetQueueEntryId(int playerId, string region)
        {
            if (string.IsNullOrWhiteSpace(region))
                throw new ArgumentException("Region cannot be empty.");

            lock (_queueLock)
            {
                Player? player = _players.FirstOrDefault(
                    p => p.PlayerID == playerId);

                if (player == null)
                    throw new PlayerNotFoundException("Player not found.");

                if (player.Status != "Online")
                    throw new InvalidOperationException(
                        "Player must be online.");

                if (_queue.Any(q =>
                    q.PlayerID == playerId &&
                    q.Status == "Waiting"))
                {
                    throw new InvalidOperationException(
                        "Player is already in the queue.");
                }

                if (_bans.TryGetValue(playerId, out var ban))
                {
                    if (ban.Expiry > DateTime.Now)
                        throw new PlayerBannedException(
                            "Player is currently banned.");

                    _bans.Remove(playerId);
                }

                MatchmakingQueue entry = new MatchmakingQueue(
                    _nextQueueEntryId++,
                    playerId,
                    region,
                    player.SkillRating,
                    DateTime.Now,
                    "Waiting");

                _queue.Add(entry);

                Console.WriteLine(
                    "Player successfully added to matchmaking queue.");

                return entry.QueueEntryID;
            }
        }

        // 2. Dequeue Player
        public bool DequeuePlayer(long queueEntryId)
        {
            lock (_queueLock)
            {
                MatchmakingQueue? entry = _queue.FirstOrDefault(
                    q => q.QueueEntryID == queueEntryId &&
                         q.Status == "Waiting");

                if (entry == null)
                    return false;

                entry.Status = "Cancelled";

                Console.WriteLine(
                    "Player successfully removed from queue.");

                return true;
            }
        }

        // 3. Form Match
        public Matche? FormMatch(string region)
        {
            if (string.IsNullOrWhiteSpace(region))
                throw new ArgumentException("Region cannot be empty.");

            lock (_queueLock)
            {
                List<MatchmakingQueue> regionalQueue = _queue
                    .Where(q =>
                        q.Region.Equals(
                            region,
                            StringComparison.OrdinalIgnoreCase) &&
                        q.Status == "Waiting")
                    .OrderBy(q => q.JoinedAt)
                    .ToList();

                List<Player> availablePlayers = regionalQueue
                    .Select(q => _players.FirstOrDefault(
                        p => p.PlayerID == q.PlayerID))
                    .Where(p => p != null)
                    .Select(p => p!)
                    .Where(p => p.Status == "Online")
                    .ToList();

                if (availablePlayers.Count < 2)
                    return null;

                List<Player> selectedPlayers =
                    _skillBandManager.SelectCompatiblePlayers(
                        regionalQueue,
                        availablePlayers);

                if (selectedPlayers.Count < 2)
                    return null;

                DateTime formedAt = DateTime.Now;

                Matche newMatch = new Matche(
                    _nextMatchId++,
                    region,
                    formedAt,
                    "InProgress");

                _matches.Add(newMatch);

                int participantNumber = 1;

                foreach (Player player in selectedPlayers)
                {
                    string team = participantNumber % 2 == 0
                        ? "Team B"
                        : "Team A";

                    MatchParticipant participant =
                        new MatchParticipant(
                            _nextParticipantId++,
                            newMatch.MatchID,
                            player.PlayerID,
                            team);

                    _participants.Add(participant);

                    MatchmakingQueue? entry = regionalQueue
                        .FirstOrDefault(q =>
                            q.PlayerID == player.PlayerID);

                    if (entry != null)
                        entry.Status = "Matched";

                    participantNumber++;
                }

                _notificationService.NotifyMatchFound(
                    newMatch,
                    selectedPlayers);

                Console.WriteLine("Match successfully formed!");
                Console.WriteLine("Match ID: " + newMatch.MatchID);
                Console.WriteLine("Region: " + region);
                Console.WriteLine(
                    "Players selected: " + selectedPlayers.Count);

                return newMatch;
            }
        }

        public List<MatchParticipant> GetMatchParticipants(int matchId)
        {
            if (matchId <= 0)
                throw new ArgumentOutOfRangeException(nameof(matchId));

            lock (_queueLock)
            {
                if (!_matches.Any(match => match.MatchID == matchId))
                    throw new KeyNotFoundException("Match not found.");

                return _participants
                    .Where(participant => participant.MatchID == matchId)
                    .ToList();
            }
        }

        // 4. Submit Match Result
        public void SubmitMatchResult(
            int matchId, string winningTeam)
        {
            if (string.IsNullOrWhiteSpace(winningTeam))
                throw new ArgumentException(
                    "Winning team cannot be empty.");

            lock (_queueLock)
            {
                Matche? match = _matches.FirstOrDefault(
                    m => m.MatchID == matchId);

                if (match == null)
                    throw new KeyNotFoundException("Match not found.");

                if (match.Status != "InProgress")
                    throw new InvalidOperationException(
                        "Match is not in progress.");

                if (_results.Any(r => r.MatchID == matchId))
                    throw new InvalidOperationException(
                        "Match result already submitted.");

                bool teamExists = _participants.Any(p =>
                    p.MatchID == matchId &&
                    p.Team.Equals(
                        winningTeam,
                        StringComparison.OrdinalIgnoreCase));

                if (!teamExists)
                    throw new ArgumentException(
                        "Winning team does not exist in this match.");

                MatchResult result = new MatchResult(
                    _nextResultId++,
                    matchId,
                    winningTeam,
                    DateTime.Now);

                _results.Add(result);
                match.Status = "Completed";

                Console.WriteLine(
                    "Match result submitted successfully!");
            }
        }

        // 5. Update Player Rating (Elo-style calculation)
        public void UpdateRating(int playerId, int matchId)
        {
            lock (_queueLock)
            {
                if (_ratingUpdates.Contains((playerId, matchId)))
                    return;

                MatchResult? result = _results.FirstOrDefault(
                    r => r.MatchID == matchId);

                if (result == null)
                    throw new InvalidOperationException(
                        "Submit the match result before updating ratings.");

                MatchParticipant? playerParticipant =
                    _participants.FirstOrDefault(p =>
                        p.MatchID == matchId &&
                        p.PlayerID == playerId);

                if (playerParticipant == null)
                    throw new KeyNotFoundException(
                        "Player did not participate in this match.");

                Player? player = _players.FirstOrDefault(
                    p => p.PlayerID == playerId);

                if (player == null)
                    throw new KeyNotFoundException("Player not found.");

                List<MatchParticipant> opponents = _participants
                    .Where(p =>
                        p.MatchID == matchId &&
                        p.Team != playerParticipant.Team)
                    .ToList();

                if (opponents.Count == 0)
                    throw new InvalidOperationException(
                        "Opponent team not found.");

                double opponentAverageRating = opponents
                    .Select(p => _players.First(
                        playerItem =>
                            playerItem.PlayerID == p.PlayerID).SkillRating)
                    .Average();

                double expectedScore = 1.0 /
                    (1.0 + Math.Pow(
                        10.0,
                        (opponentAverageRating - player.SkillRating) / 400.0));

                double actualScore = playerParticipant.Team.Equals(
                    result.WinningTeam,
                    StringComparison.OrdinalIgnoreCase) ? 1.0 : 0.0;

                const int kFactor = 32;

                int newRating = (int)Math.Round(
                    player.SkillRating +
                    kFactor * (actualScore - expectedScore));

                player.SkillRating = Math.Max(0, newRating);

                _ratingUpdates.Add((playerId, matchId));

                Console.WriteLine(
                    player.Username + " new rating: " +
                    player.SkillRating);
            }
        }

        // 6. Get Leaderboard Snapshot
        public List<LeaderboardEntry> GetLeaderboardSnapshot(
            string region, int topN)
        {
            if (string.IsNullOrWhiteSpace(region))
                throw new ArgumentException("Region cannot be empty.");

            if (topN <= 0)
                throw new ArgumentException(
                    "Top N must be greater than zero.");

            lock (_queueLock)
            {
                List<Player> regionalPlayers = _players
                    .Where(p => p.Region.Equals(
                        region,
                        StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(p => p.SkillRating)
                    .ThenBy(p => p.PlayerID)
                    .Take(topN)
                    .ToList();

                List<LeaderboardEntry> snapshot =
                    new List<LeaderboardEntry>();

                int position = 1;

                foreach (Player player in regionalPlayers)
                {
                    snapshot.Add(new LeaderboardEntry(
                        position++,
                        player.PlayerID,
                        player.SkillRating,
                        DateTime.Now));
                }

                return snapshot;
            }
        }

        // 7. Ban Player
        public bool BanPlayer(
            int playerId, TimeSpan duration, string reason)
        {
            if (duration <= TimeSpan.Zero)
                throw new ArgumentException(
                    "Ban duration must be greater than zero.");

            if (string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException(
                    "Ban reason cannot be empty.");

            lock (_queueLock)
            {
                Player? player = _players.FirstOrDefault(
                    p => p.PlayerID == playerId);

                if (player == null)
                    throw new PlayerNotFoundException("Player not found.");

                if (_bans.TryGetValue(playerId, out var existingBan) &&
                    existingBan.Expiry > DateTime.Now)
                {
                    throw new InvalidOperationException(
                        "Player is already banned.");
                }

                DateTime expiry = DateTime.Now.Add(duration);

                _bans[playerId] = (expiry, reason);

                foreach (MatchmakingQueue entry in _queue.Where(q =>
                    q.PlayerID == playerId &&
                    q.Status == "Waiting"))
                {
                    entry.Status = "Cancelled";
                }

                Console.WriteLine("Player banned successfully!");

                return true;
            }
        }

        // 8. Unban Player
        public bool UnbanPlayer(int playerId)
        {
            lock (_queueLock)
            {
                if (!_bans.ContainsKey(playerId))
                    return false;

                _bans.Remove(playerId);

                Console.WriteLine("Player unbanned successfully!");

                return true;
            }
        }

        public MatchArenaAnalytics GetAnalyticsSnapshot()
        {
            lock (_queueLock)
            {
                return new MatchArenaAnalytics
                {
                    TotalPlayers = _players.Count,
                    WaitingPlayers = _queue.Count(entry =>
                        entry.Status == "Waiting"),
                    TotalMatches = _matches.Count,
                    CompletedMatches = _matches.Count(match =>
                        match.Status == "Completed"),
                    InProgressMatches = _matches.Count(match =>
                        match.Status == "InProgress"),
                    TotalMatchResults = _results.Count,
                    ActiveBans = _bans.Count(ban =>
                        ban.Value.Expiry > DateTime.Now),
                    WaitingPlayersByRegion = MatchArenaAnalytics
                        .GetQueueDepthByRegion(_queue.Where(entry =>
                            entry.Status == "Waiting"))
                };
            }
        }

        public async Task<List<Matche>>
            ProcessRegionalQueuesConcurrentlyAsync()
        {
            string[] regions;
            lock (_queueLock)
            {
                regions = _queue
                    .Where(entry => entry.Status == "Waiting")
                    .Select(entry => entry.Region)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }

            Task<Matche?>[] matchTasks = regions
                .Select(region => Task.Run(() => FormMatch(region)))
                .ToArray();
            Matche?[] formedMatches = await Task.WhenAll(matchTasks)
                .ConfigureAwait(false);

            return formedMatches
                .Where(match => match != null)
                .Select(match => match!)
                .ToList();
        }

        public async Task StartContinuousMatchmakingAsync(
            TimeSpan interval,
            CancellationToken cancellationToken)
        {
            if (interval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(interval));

            while (!cancellationToken.IsCancellationRequested)
            {
                await ProcessRegionalQueuesConcurrentlyAsync()
                    .ConfigureAwait(false);
                try
                {
                    await Task.Delay(interval, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (
                    cancellationToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        public void FlushEventRecords()
        {
            _eventBatchWriter.FlushEvents();
        }

        public void RaiseMatchAlert(
            int matchId,
            string alertType,
            string message,
            string newMatchStatus)
        {
            _matchAlertService.RaiseAlert(
                matchId,
                alertType,
                message,
                newMatchStatus);
        }

        public void Dispose()
        {
            FlushEventRecords();
        }
    }
}
