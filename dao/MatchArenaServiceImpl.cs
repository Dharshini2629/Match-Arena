using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using MatchArena.Analytics;
using MatchArena.Entities;
using MatchArena.Exceptions;
using MatchArena.Matchmaking;
using MatchArena.Notifications;
using MatchArena.Util;

namespace MatchArena.dao
{
    public sealed class MatchArenaServiceImpl : IMatchArenaService, IDisposable
    {
        private static readonly object _databaseLock = new object();
        private static SqlConnection? _connection;
        private readonly EventBatchWriter _eventBatchWriter = new EventBatchWriter();
        private readonly MatchAlertService _matchAlertService = new MatchAlertService();
        private readonly MatchNotificationService _notificationService = new MatchNotificationService();
        private readonly SkillBandManager _skillBandManager = new SkillBandManager();
        private readonly RatingUpdateService _ratingUpdateService;
        private bool _disposed;

        public MatchArenaServiceImpl()
        {
            _connection = DBConnection.getConnection();
            _ratingUpdateService = new RatingUpdateService(new SqlMatchRatingDao(GetConnection));
        }

        public void AddPlayer(Player player)
        {
            ArgumentNullException.ThrowIfNull(player);
            lock (_databaseLock)
            {
                using SqlCommand command = new SqlCommand(
                    @"INSERT INTO dbo.Player (Username, Region, SkillRating, Status)
                      OUTPUT INSERTED.PlayerID
                      VALUES (@Username, @Region, @SkillRating, @Status)", GetConnection());
                AddParameter(command, "@Username", SqlDbType.NVarChar, 50, player.Username);
                AddParameter(command, "@Region", SqlDbType.NVarChar, 20, player.Region);
                AddParameter(command, "@SkillRating", SqlDbType.Int, player.SkillRating);
                AddParameter(command, "@Status", SqlDbType.NVarChar, 20, player.Status);
                player.PlayerID = Convert.ToInt32(command.ExecuteScalar());
            }
            _eventBatchWriter.RecordEvent(new MatchEvent("PLAYER_ADDED", player.PlayerID, null, player.Username));
        }

        public bool EnqueuePlayer(int playerId, string region)
        {
            EnqueuePlayerAndGetQueueEntryId(playerId, region);
            return true;
        }

        public long EnqueuePlayerAndGetQueueEntryId(
            int playerId,
            string region)
        {
            if (playerId <= 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            if (string.IsNullOrWhiteSpace(region))
                throw new ArgumentException("Region cannot be empty.", nameof(region));

            Player player;
            long queueEntryId;
            lock (_databaseLock)
            {
                SqlConnection activeConnection = GetConnection();
                using SqlTransaction transaction = activeConnection.BeginTransaction();
                try
                {
                    using (SqlCommand command = new SqlCommand(
                        @"SELECT PlayerID, Username, Region, SkillRating, Status
                          FROM dbo.Player WITH (UPDLOCK, ROWLOCK) WHERE PlayerID = @PlayerID",
                        activeConnection, transaction))
                    {
                        AddParameter(command, "@PlayerID", SqlDbType.Int, playerId);
                        using SqlDataReader reader = command.ExecuteReader();
                        if (!reader.Read())
                            throw new PlayerNotFoundException("Player not found.");
                        player = new Player(reader.GetInt32(0), reader.GetString(1),
                            reader.GetString(2), reader.GetInt32(3), reader.GetString(4));
                    }
                    using (SqlCommand command = new SqlCommand(
                        @"SELECT TOP (1) ExpiresAt FROM dbo.PlayerBan WITH (UPDLOCK, ROWLOCK)
                          WHERE PlayerID = @PlayerID AND IsActive = 1 ORDER BY ExpiresAt DESC",
                        activeConnection, transaction))
                    {
                        AddParameter(command, "@PlayerID", SqlDbType.Int, playerId);
                        object? expiry = command.ExecuteScalar();
                        if (expiry != null && expiry != DBNull.Value &&
                            (DateTime)expiry > DateTime.UtcNow)
                            throw new PlayerBannedException("Player is currently banned.");
                    }
                    if (!string.Equals(player.Status, "Online", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Player must be online before joining the queue.");
                    using (SqlCommand command = new SqlCommand(
                        @"SELECT COUNT(*) FROM dbo.MatchmakingQueue
                          WHERE PlayerID = @PlayerID AND Status = N'Waiting'",
                        activeConnection, transaction))
                    {
                        AddParameter(command, "@PlayerID", SqlDbType.Int, playerId);
                        if (Convert.ToInt32(command.ExecuteScalar()) > 0)
                            throw new PlayerAlreadyQueuedException("Player is already in the queue.");
                    }
                    using (SqlCommand command = new SqlCommand(
                        @"INSERT INTO dbo.MatchmakingQueue
                              (PlayerID, Region, SkillRating, JoinedAt, Status)
                          VALUES (@PlayerID, @Region, @SkillRating, @JoinedAt, N'Waiting');
                          SELECT CAST(SCOPE_IDENTITY() AS bigint);",
                        activeConnection, transaction))
                    {
                        AddParameter(command, "@PlayerID", SqlDbType.Int, playerId);
                        AddParameter(command, "@Region", SqlDbType.NVarChar, 20, region);
                        AddParameter(command, "@SkillRating", SqlDbType.Int, player.SkillRating);
                        AddParameter(command, "@JoinedAt", SqlDbType.DateTime2, DateTime.UtcNow);
                        queueEntryId = Convert.ToInt64(command.ExecuteScalar());
                    }
                    transaction.Commit();
                }
                catch (Exception operationException)
                {
                    Rollback(transaction, operationException);
                    throw;
                }
            }
            _eventBatchWriter.RecordEvent(new MatchEvent("PLAYER_QUEUED", playerId, null, region));
            return queueEntryId;
        }

        public bool DequeuePlayer(long queueEntryId)
        {
            if (queueEntryId <= 0)
                throw new ArgumentOutOfRangeException(nameof(queueEntryId));
            int? playerId;
            lock (_databaseLock)
            {
                using SqlCommand command = new SqlCommand(
                    @"UPDATE dbo.MatchmakingQueue SET Status = N'Cancelled'
                      OUTPUT INSERTED.PlayerID
                      WHERE QueueEntryID = @QueueEntryID AND Status = N'Waiting'",
                    GetConnection());
                AddParameter(command, "@QueueEntryID", SqlDbType.BigInt, queueEntryId);
                object? result = command.ExecuteScalar();
                playerId = result == null || result == DBNull.Value ? null : Convert.ToInt32(result);
            }
            if (!playerId.HasValue)
                return false;
            _eventBatchWriter.RecordEvent(new MatchEvent("PLAYER_DEQUEUED", playerId.Value,
                null, "Queue entry " + queueEntryId));
            return true;
        }

        public Matche? FormMatch(string region)
        {
            if (string.IsNullOrWhiteSpace(region))
                throw new ArgumentException("Region cannot be empty.", nameof(region));
            Matche? formedMatch = null;
            List<Player> selectedPlayers = new List<Player>();
            lock (_databaseLock)
            {
                SqlConnection activeConnection = GetConnection();
                using SqlTransaction transaction = activeConnection.BeginTransaction();
                try
                {
                    List<(MatchmakingQueue Entry, Player Player)> waiting =
                        new List<(MatchmakingQueue, Player)>();
                    using (SqlCommand command = new SqlCommand(
                        @"SELECT q.QueueEntryID, q.PlayerID, q.Region, q.SkillRating,
                                 q.JoinedAt, q.Status, p.Username, p.Status
                          FROM dbo.MatchmakingQueue AS q WITH (UPDLOCK, ROWLOCK)
                          INNER JOIN dbo.Player AS p ON p.PlayerID = q.PlayerID
                          WHERE q.Region = @Region AND q.Status = N'Waiting'
                            AND p.Status = N'Online'
                          ORDER BY q.JoinedAt, q.QueueEntryID",
                        activeConnection, transaction))
                    {
                        AddParameter(command, "@Region", SqlDbType.NVarChar, 20, region);
                        using SqlDataReader reader = command.ExecuteReader();
                        while (reader.Read())
                        {
                            MatchmakingQueue entry = new MatchmakingQueue(
                                reader.GetInt64(0), reader.GetInt32(1), reader.GetString(2),
                                reader.GetInt32(3),
                                DateTime.SpecifyKind(
                                    reader.GetDateTime(4), DateTimeKind.Utc),
                                reader.GetString(5));
                            Player player = new Player(entry.PlayerID, reader.GetString(6),
                                entry.Region, entry.SkillRating, reader.GetString(7));
                            waiting.Add((entry, player));
                        }
                    }
                    if (waiting.Count < 2)
                    {
                        transaction.Commit();
                        return null;
                    }
                    List<Player> compatiblePlayers =
                        _skillBandManager.SelectCompatiblePlayers(
                            waiting.Select(item => item.Entry).ToList(),
                            waiting.Select(item => item.Player).ToList());
                    HashSet<int> selectedPlayerIds = compatiblePlayers
                        .Select(player => player.PlayerID)
                        .ToHashSet();
                    List<(MatchmakingQueue Entry, Player Player)> selected =
                        waiting
                            .Where(item =>
                                selectedPlayerIds.Contains(item.Player.PlayerID))
                            .Take(10)
                            .ToList();
                    if (selected.Count < 2)
                    {
                        transaction.Commit();
                        return null;
                    }
                    DateTime formedAt = DateTime.UtcNow;
                    int matchId;
                    using (SqlCommand command = new SqlCommand(
                        @"INSERT INTO dbo.Matche (Region, FormedAt, Status)
                          OUTPUT INSERTED.MatchID VALUES (@Region, @FormedAt, N'InProgress')",
                        activeConnection, transaction))
                    {
                        AddParameter(command, "@Region", SqlDbType.NVarChar, 20, region);
                        AddParameter(command, "@FormedAt", SqlDbType.DateTime2, formedAt);
                        matchId = Convert.ToInt32(command.ExecuteScalar());
                    }
                    for (int index = 0; index < selected.Count; index++)
                    {
                        var item = selected[index];
                        using (SqlCommand command = new SqlCommand(
                            @"INSERT INTO dbo.MatchParticipant (MatchID, PlayerID, Team)
                              VALUES (@MatchID, @PlayerID, @Team)", activeConnection, transaction))
                        {
                            AddParameter(command, "@MatchID", SqlDbType.Int, matchId);
                            AddParameter(command, "@PlayerID", SqlDbType.Int, item.Player.PlayerID);
                            AddParameter(command, "@Team", SqlDbType.NVarChar, 20,
                                index % 2 == 0 ? "Team A" : "Team B");
                            command.ExecuteNonQuery();
                        }
                        using (SqlCommand command = new SqlCommand(
                            @"UPDATE dbo.MatchmakingQueue SET Status = N'Matched'
                              WHERE QueueEntryID = @QueueEntryID AND Status = N'Waiting'",
                            activeConnection, transaction))
                        {
                            AddParameter(command, "@QueueEntryID", SqlDbType.BigInt,
                                item.Entry.QueueEntryID);
                            if (command.ExecuteNonQuery() != 1)
                                throw new InvalidOperationException("A selected queue entry was no longer waiting.");
                        }
                        selectedPlayers.Add(item.Player);
                    }
                    transaction.Commit();
                    formedMatch = new Matche(matchId, region, formedAt, "InProgress");
                }
                catch (Exception operationException)
                {
                    Rollback(transaction, operationException);
                    throw;
                }
            }
            if (formedMatch != null)
            {
                _notificationService.NotifyMatchFound(formedMatch, selectedPlayers);
                _eventBatchWriter.RecordEvent(new MatchEvent("MATCH_FORMED", null,
                    formedMatch.MatchID, region));
            }
            return formedMatch;
        }

        public List<MatchParticipant> GetMatchParticipants(int matchId)
        {
            if (matchId <= 0)
                throw new ArgumentOutOfRangeException(nameof(matchId));
            lock (_databaseLock)
            {
                List<MatchParticipant> participants = new List<MatchParticipant>();
                using SqlCommand command = new SqlCommand(
                    @"SELECT ParticipantID, MatchID, PlayerID, Team
                      FROM dbo.MatchParticipant WHERE MatchID = @MatchID ORDER BY ParticipantID",
                    GetConnection());
                AddParameter(command, "@MatchID", SqlDbType.Int, matchId);
                using SqlDataReader reader = command.ExecuteReader();
                while (reader.Read())
                    participants.Add(new MatchParticipant(reader.GetInt32(0),
                        reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3)));
                if (participants.Count == 0)
                    throw new KeyNotFoundException("Match participants not found.");
                return participants;
            }
        }

        public void SubmitMatchResult(int matchId, string winningTeam)
        {
            if (matchId <= 0)
                throw new ArgumentOutOfRangeException(nameof(matchId));
            if (string.IsNullOrWhiteSpace(winningTeam))
                throw new ArgumentException("Winning team cannot be empty.", nameof(winningTeam));
            lock (_databaseLock)
            {
                SqlConnection activeConnection = GetConnection();
                using SqlTransaction transaction = activeConnection.BeginTransaction();
                try
                {
                    using (SqlCommand command = new SqlCommand(
                        @"SELECT Status FROM dbo.Matche WITH (UPDLOCK, ROWLOCK)
                          WHERE MatchID = @MatchID", activeConnection, transaction))
                    {
                        AddParameter(command, "@MatchID", SqlDbType.Int, matchId);
                        object? status = command.ExecuteScalar();
                        if (status == null || status == DBNull.Value)
                            throw new KeyNotFoundException("Match not found.");
                        if (!string.Equals(Convert.ToString(status), "InProgress",
                                StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("Match is not in progress.");
                    }
                    using (SqlCommand command = new SqlCommand(
                        @"SELECT COUNT(*) FROM dbo.MatchParticipant
                          WHERE MatchID = @MatchID AND Team = @Team", activeConnection, transaction))
                    {
                        AddParameter(command, "@MatchID", SqlDbType.Int, matchId);
                        AddParameter(command, "@Team", SqlDbType.NVarChar, 20, winningTeam);
                        if (Convert.ToInt32(command.ExecuteScalar()) == 0)
                            throw new ArgumentException("Winning team does not exist in this match.");
                    }
                    using (SqlCommand command = new SqlCommand(
                        @"INSERT INTO dbo.MatchResult (MatchID, WinningTeam, RecordedAt)
                          VALUES (@MatchID, @WinningTeam, @RecordedAt);
                          UPDATE dbo.Matche SET Status = N'Completed' WHERE MatchID = @MatchID",
                        activeConnection, transaction))
                    {
                        AddParameter(command, "@MatchID", SqlDbType.Int, matchId);
                        AddParameter(command, "@WinningTeam", SqlDbType.NVarChar, 20, winningTeam);
                        AddParameter(command, "@RecordedAt", SqlDbType.DateTime2, DateTime.UtcNow);
                        command.ExecuteNonQuery();
                    }
                    transaction.Commit();
                }
                catch (Exception operationException)
                {
                    Rollback(transaction, operationException);
                    throw;
                }
            }
            _eventBatchWriter.RecordEvent(new MatchEvent("MATCH_RESULT_SUBMITTED", null,
                matchId, winningTeam));
        }

        public void UpdateRating(int playerId, int matchId)
        {
            if (playerId <= 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            if (matchId <= 0)
                throw new ArgumentOutOfRangeException(nameof(matchId));
            lock (_databaseLock)
            {
                RatingUpdateResult result = _ratingUpdateService.UpdateRating(playerId, matchId);
                _eventBatchWriter.RecordEvent(new MatchEvent("PLAYER_RATING_UPDATED",
                    playerId, matchId, result.NewRating.ToString()));
            }
        }

        public List<LeaderboardEntry> GetLeaderboardSnapshot(string region, int topN)
        {
            if (string.IsNullOrWhiteSpace(region))
                throw new ArgumentException("Region cannot be empty.", nameof(region));
            if (topN <= 0)
                throw new ArgumentOutOfRangeException(nameof(topN));
            lock (_databaseLock)
            {
                List<LeaderboardEntry> entries = new List<LeaderboardEntry>();
                using SqlCommand command = new SqlCommand(
                    @"SELECT TOP (@TopN) ROW_NUMBER() OVER
                              (ORDER BY p.SkillRating DESC, p.PlayerID) AS EntryID,
                              p.PlayerID, p.SkillRating,
                              COALESCE(latest.UpdatedAt, SYSUTCDATETIME())
                      FROM dbo.Player AS p
                      OUTER APPLY (SELECT TOP (1) le.UpdatedAt
                          FROM dbo.LeaderboardEntry AS le WHERE le.PlayerID = p.PlayerID
                          ORDER BY le.UpdatedAt DESC, le.EntryID DESC) AS latest
                      WHERE p.Region = @Region
                      ORDER BY p.SkillRating DESC, p.PlayerID", GetConnection());
                AddParameter(command, "@TopN", SqlDbType.Int, topN);
                AddParameter(command, "@Region", SqlDbType.NVarChar, 20, region);
                using SqlDataReader reader = command.ExecuteReader();
                while (reader.Read())
                    entries.Add(new LeaderboardEntry(Convert.ToInt32(reader.GetInt64(0)),
                        reader.GetInt32(1), reader.GetInt32(2), reader.GetDateTime(3)));
                return entries;
            }
        }

        public bool BanPlayer(int playerId, TimeSpan duration, string reason)
        {
            if (playerId <= 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            if (duration <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(duration));
            if (string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException("Ban reason cannot be empty.", nameof(reason));
            lock (_databaseLock)
            {
                SqlConnection activeConnection = GetConnection();
                using SqlTransaction transaction = activeConnection.BeginTransaction();
                try
                {
                    using (SqlCommand command = new SqlCommand(
                        @"SELECT COUNT(*) FROM dbo.Player WITH (UPDLOCK, ROWLOCK)
                          WHERE PlayerID = @PlayerID", activeConnection, transaction))
                    {
                        AddParameter(command, "@PlayerID", SqlDbType.Int, playerId);
                        if (Convert.ToInt32(command.ExecuteScalar()) == 0)
                            throw new PlayerNotFoundException("Player not found.");
                    }
                    using (SqlCommand command = new SqlCommand(
                        @"SELECT COUNT(*) FROM dbo.PlayerBan WITH (UPDLOCK, ROWLOCK)
                          WHERE PlayerID = @PlayerID AND IsActive = 1 AND ExpiresAt > @Now",
                        activeConnection, transaction))
                    {
                        AddParameter(command, "@PlayerID", SqlDbType.Int, playerId);
                        AddParameter(command, "@Now", SqlDbType.DateTime2, DateTime.UtcNow);
                        if (Convert.ToInt32(command.ExecuteScalar()) > 0)
                            throw new InvalidOperationException("Player is already banned.");
                    }
                    DateTime now = DateTime.UtcNow;
                    using (SqlCommand command = new SqlCommand(
                        @"UPDATE dbo.PlayerBan SET IsActive = 0
                          WHERE PlayerID = @PlayerID AND IsActive = 1;
                          INSERT INTO dbo.PlayerBan (PlayerID, Reason, BannedAt, ExpiresAt, IsActive)
                          VALUES (@PlayerID, @Reason, @BannedAt, @ExpiresAt, 1);
                          UPDATE dbo.MatchmakingQueue SET Status = N'Cancelled'
                          WHERE PlayerID = @PlayerID AND Status = N'Waiting'",
                        activeConnection, transaction))
                    {
                        AddParameter(command, "@PlayerID", SqlDbType.Int, playerId);
                        AddParameter(command, "@Reason", SqlDbType.NVarChar, 500, reason);
                        AddParameter(command, "@BannedAt", SqlDbType.DateTime2, now);
                        AddParameter(command, "@ExpiresAt", SqlDbType.DateTime2, now.Add(duration));
                        command.ExecuteNonQuery();
                    }
                    transaction.Commit();
                }
                catch (Exception operationException)
                {
                    Rollback(transaction, operationException);
                    throw;
                }
            }
            _eventBatchWriter.RecordEvent(new MatchEvent("PLAYER_BANNED", playerId, null, reason));
            return true;
        }

        public bool UnbanPlayer(int playerId)
        {
            if (playerId <= 0)
                throw new ArgumentOutOfRangeException(nameof(playerId));
            int changed;
            lock (_databaseLock)
            {
                using SqlCommand command = new SqlCommand(
                    @"UPDATE dbo.PlayerBan SET IsActive = 0
                      WHERE PlayerID = @PlayerID AND IsActive = 1 AND ExpiresAt > @Now",
                    GetConnection());
                AddParameter(command, "@PlayerID", SqlDbType.Int, playerId);
                AddParameter(command, "@Now", SqlDbType.DateTime2, DateTime.UtcNow);
                changed = command.ExecuteNonQuery();
            }
            if (changed > 0)
                _eventBatchWriter.RecordEvent(new MatchEvent("PLAYER_UNBANNED", playerId, null, null));
            return changed > 0;
        }

        public MatchArenaAnalytics GetAnalyticsSnapshot()
        {
            lock (_databaseLock)
            {
                MatchArenaAnalytics analytics = new MatchArenaAnalytics();
                using (SqlCommand command = new SqlCommand(
                    @"SELECT (SELECT COUNT(*) FROM dbo.Player),
                             (SELECT COUNT(*) FROM dbo.MatchmakingQueue WHERE Status = N'Waiting'),
                             (SELECT COUNT(*) FROM dbo.Matche),
                             (SELECT COUNT(*) FROM dbo.Matche WHERE Status = N'Completed'),
                             (SELECT COUNT(*) FROM dbo.Matche WHERE Status = N'InProgress'),
                             (SELECT COUNT(*) FROM dbo.MatchResult),
                             (SELECT COUNT(*) FROM dbo.PlayerBan WHERE IsActive = 1 AND ExpiresAt > @Now)",
                    GetConnection()))
                {
                    AddParameter(command, "@Now", SqlDbType.DateTime2, DateTime.UtcNow);
                    using SqlDataReader reader = command.ExecuteReader();
                    if (reader.Read())
                    {
                        analytics.TotalPlayers = reader.GetInt32(0);
                        analytics.WaitingPlayers = reader.GetInt32(1);
                        analytics.TotalMatches = reader.GetInt32(2);
                        analytics.CompletedMatches = reader.GetInt32(3);
                        analytics.InProgressMatches = reader.GetInt32(4);
                        analytics.TotalMatchResults = reader.GetInt32(5);
                        analytics.ActiveBans = reader.GetInt32(6);
                    }
                }
                Dictionary<string, int> depths = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                using (SqlCommand command = new SqlCommand(
                    @"SELECT Region, COUNT(*) FROM dbo.MatchmakingQueue
                      WHERE Status = N'Waiting' GROUP BY Region", GetConnection()))
                using (SqlDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                        depths[reader.GetString(0)] = reader.GetInt32(1);
                }
                analytics.WaitingPlayersByRegion = depths;
                return analytics;
            }
        }

        public IReadOnlyList<EditableRecord> GetEditableRecords(
            EditableRecordType recordType)
        {
            lock (_databaseLock)
            {
                switch (recordType)
                {
                    case EditableRecordType.PlayerProfiles:
                        return ReadEditableRecords(
                            @"SELECT PlayerID, Username, Region, SkillRating, Status
                              FROM dbo.Player ORDER BY PlayerID",
                            reader => new EditableRecord(
                                reader.GetInt32(0).ToString(CultureInfo.InvariantCulture),
                                "Player " + reader.GetInt32(0),
                                new[]
                                {
                                    new EditableField("Username", reader.GetString(1), true),
                                    new EditableField("Region", reader.GetString(2), true),
                                    new EditableField("SkillRating", reader.GetInt32(3).ToString(CultureInfo.InvariantCulture), true),
                                    new EditableField("Status", reader.GetString(4), true)
                                }));
                    case EditableRecordType.WaitingQueueEntries:
                        return ReadEditableRecords(
                            @"SELECT QueueEntryID, PlayerID, Region, SkillRating,
                                     JoinedAt, Status
                              FROM dbo.MatchmakingQueue
                              WHERE Status = N'Waiting'
                              ORDER BY JoinedAt, QueueEntryID",
                            reader => new EditableRecord(
                                reader.GetInt64(0).ToString(CultureInfo.InvariantCulture),
                                "Queue entry " + reader.GetInt64(0) +
                                    " for player " + reader.GetInt32(1),
                                new[]
                                {
                                    new EditableField("PlayerID", reader.GetInt32(1).ToString(CultureInfo.InvariantCulture), false),
                                    new EditableField("Region", reader.GetString(2), true),
                                    new EditableField("SkillRating", reader.GetInt32(3).ToString(CultureInfo.InvariantCulture), true),
                                    new EditableField("JoinedAt", reader.GetDateTime(4).ToString("O", CultureInfo.InvariantCulture), false),
                                    new EditableField("Status", reader.GetString(5), false)
                                }));
                    case EditableRecordType.ActiveMatches:
                        return ReadEditableRecords(
                            @"SELECT MatchID, Region, FormedAt, Status
                              FROM dbo.Matche
                              WHERE Status = N'InProgress'
                              ORDER BY MatchID",
                            reader => new EditableRecord(
                                reader.GetInt32(0).ToString(CultureInfo.InvariantCulture),
                                "Active match " + reader.GetInt32(0),
                                new[]
                                {
                                    new EditableField("Region", reader.GetString(1), true),
                                    new EditableField("FormedAt", reader.GetDateTime(2).ToString("O", CultureInfo.InvariantCulture), false),
                                    new EditableField("Status", reader.GetString(3), false)
                                }));
                    case EditableRecordType.ActivePlayerBans:
                        return ReadEditableRecords(
                            @"SELECT BanID, PlayerID, Reason, BannedAt, ExpiresAt, IsActive
                              FROM dbo.PlayerBan
                              WHERE IsActive = 1 AND ExpiresAt > @Now
                              ORDER BY BanID",
                            reader => new EditableRecord(
                                reader.GetInt32(0).ToString(CultureInfo.InvariantCulture),
                                "Active ban " + reader.GetInt32(0) +
                                    " for player " + reader.GetInt32(1),
                                new[]
                                {
                                    new EditableField("PlayerID", reader.GetInt32(1).ToString(CultureInfo.InvariantCulture), false),
                                    new EditableField("Reason", reader.GetString(2), true),
                                    new EditableField("BannedAt", reader.GetDateTime(3).ToString("O", CultureInfo.InvariantCulture), false),
                                    new EditableField("ExpiresAt", reader.GetDateTime(4).ToString("O", CultureInfo.InvariantCulture), true),
                                    new EditableField("IsActive", reader.GetBoolean(5).ToString(), false)
                                }),
                            command => AddParameter(
                                command, "@Now", SqlDbType.DateTime2, DateTime.UtcNow));
                    case EditableRecordType.MatchAlerts:
                        return ReadEditableRecords(
                            @"SELECT AlertID, MatchID, AlertType, Message, CreatedAt
                              FROM dbo.MatchAlert ORDER BY AlertID",
                            reader => new EditableRecord(
                                reader.GetInt64(0).ToString(CultureInfo.InvariantCulture),
                                "Alert " + reader.GetInt64(0) +
                                    " for match " + reader.GetInt32(1),
                                new[]
                                {
                                    new EditableField("MatchID", reader.GetInt32(1).ToString(CultureInfo.InvariantCulture), false),
                                    new EditableField("AlertType", reader.GetString(2), true),
                                    new EditableField("Message", reader.GetString(3), true),
                                    new EditableField("CreatedAt", reader.GetDateTime(4).ToString("O", CultureInfo.InvariantCulture), false)
                                }));
                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(recordType),
                            "Unsupported record type.");
                }
            }
        }

        public void UpdateEditableRecord(
            EditableRecordType recordType,
            string recordId,
            string fieldName,
            string newValue)
        {
            if (!long.TryParse(
                    recordId,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out long id) ||
                id <= 0)
                throw new ArgumentException("Record ID must be a positive integer.", nameof(recordId));
            if (string.IsNullOrWhiteSpace(fieldName))
                throw new ArgumentException("Field name cannot be empty.", nameof(fieldName));
            if (newValue == null)
                throw new ArgumentNullException(nameof(newValue));

            string eventType = "RECORD_UPDATED";
            int? playerId = null;
            int? matchId = null;
            int updated;

            lock (_databaseLock)
            {
                switch (recordType)
                {
                    case EditableRecordType.PlayerProfiles:
                        if (id > int.MaxValue)
                            throw new ArgumentOutOfRangeException(nameof(recordId));
                        updated = UpdatePlayerField(
                            (int)id, fieldName, newValue);
                        playerId = (int)id;
                        eventType = "PLAYER_PROFILE_UPDATED";
                        break;
                    case EditableRecordType.WaitingQueueEntries:
                        updated = UpdateWaitingQueueField(id, fieldName, newValue);
                        eventType = "WAITING_QUEUE_ENTRY_UPDATED";
                        break;
                    case EditableRecordType.ActiveMatches:
                        if (id > int.MaxValue)
                            throw new ArgumentOutOfRangeException(nameof(recordId));
                        updated = UpdateActiveMatchField(
                            (int)id, fieldName, newValue);
                        matchId = (int)id;
                        eventType = "ACTIVE_MATCH_UPDATED";
                        break;
                    case EditableRecordType.ActivePlayerBans:
                        if (id > int.MaxValue)
                            throw new ArgumentOutOfRangeException(nameof(recordId));
                        updated = UpdateActiveBanField(
                            (int)id, fieldName, newValue);
                        eventType = "ACTIVE_PLAYER_BAN_UPDATED";
                        break;
                    case EditableRecordType.MatchAlerts:
                        updated = UpdateMatchAlertField(id, fieldName, newValue);
                        eventType = "MATCH_ALERT_UPDATED";
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(recordType),
                            "Unsupported record type.");
                }
            }

            if (updated != 1)
                throw new KeyNotFoundException(
                    "The selected record no longer exists or is no longer editable.");

            _eventBatchWriter.RecordEvent(new MatchEvent(
                eventType,
                playerId,
                matchId,
                fieldName + " updated for record " + recordId));
        }

        private List<EditableRecord> ReadEditableRecords(
            string query,
            Func<SqlDataReader, EditableRecord> map,
            Action<SqlCommand>? configureCommand = null)
        {
            List<EditableRecord> records = new List<EditableRecord>();
            using SqlCommand command = new SqlCommand(query, GetConnection());
            configureCommand?.Invoke(command);
            using SqlDataReader reader = command.ExecuteReader();
            while (reader.Read())
                records.Add(map(reader));
            return records;
        }

        private int UpdatePlayerField(
            int playerId,
            string fieldName,
            string newValue)
        {
            using SqlCommand command = new SqlCommand(
                "UPDATE dbo.Player SET " + GetPlayerColumn(fieldName) +
                " = @Value WHERE PlayerID = @ID",
                GetConnection());
            AddParameter(command, "@ID", SqlDbType.Int, playerId);

            switch (fieldName.ToUpperInvariant())
            {
                case "USERNAME":
                    AddParameter(command, "@Value", SqlDbType.NVarChar, 50,
                        ValidateText(newValue, "Username", 50));
                    break;
                case "REGION":
                    AddParameter(command, "@Value", SqlDbType.NVarChar, 20,
                        ValidateText(newValue, "Region", 20));
                    break;
                case "SKILLRATING":
                    AddParameter(command, "@Value", SqlDbType.Int,
                        ParseNonNegativeInt(newValue, "Skill rating"));
                    break;
                case "STATUS":
                    string status = ValidateText(newValue, "Status", 20);
                    if (!status.Equals("Online", StringComparison.OrdinalIgnoreCase) &&
                        !status.Equals("Offline", StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("Status must be Online or Offline.");
                    AddParameter(command, "@Value", SqlDbType.NVarChar, 20, status);
                    break;
                default:
                    throw new ArgumentException("This player field cannot be edited.", nameof(fieldName));
            }

            return command.ExecuteNonQuery();
        }

        private int UpdateWaitingQueueField(
            long queueEntryId,
            string fieldName,
            string newValue)
        {
            using SqlCommand command = new SqlCommand(
                "UPDATE dbo.MatchmakingQueue SET " +
                GetQueueColumn(fieldName) +
                " = @Value WHERE QueueEntryID = @ID AND Status = N'Waiting'",
                GetConnection());
            AddParameter(command, "@ID", SqlDbType.BigInt, queueEntryId);

            if (fieldName.Equals("Region", StringComparison.OrdinalIgnoreCase))
                AddParameter(command, "@Value", SqlDbType.NVarChar, 20,
                    ValidateText(newValue, "Region", 20));
            else if (fieldName.Equals("SkillRating", StringComparison.OrdinalIgnoreCase))
                AddParameter(command, "@Value", SqlDbType.Int,
                    ParseNonNegativeInt(newValue, "Skill rating"));
            else
                throw new ArgumentException(
                    "Only Region and SkillRating can be edited for a waiting queue entry.",
                    nameof(fieldName));

            return command.ExecuteNonQuery();
        }

        private int UpdateActiveMatchField(
            int matchId,
            string fieldName,
            string newValue)
        {
            if (!fieldName.Equals("Region", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException(
                    "Only Region can be edited for an active match.",
                    nameof(fieldName));

            using SqlCommand command = new SqlCommand(
                @"UPDATE dbo.Matche SET Region = @Region
                  WHERE MatchID = @MatchID AND Status = N'InProgress'",
                GetConnection());
            AddParameter(command, "@Region", SqlDbType.NVarChar, 20,
                ValidateText(newValue, "Region", 20));
            AddParameter(command, "@MatchID", SqlDbType.Int, matchId);
            return command.ExecuteNonQuery();
        }

        private int UpdateActiveBanField(
            int banId,
            string fieldName,
            string newValue)
        {
            using SqlCommand command = new SqlCommand(
                "UPDATE dbo.PlayerBan SET " + GetBanColumn(fieldName) +
                " = @Value WHERE BanID = @ID AND IsActive = 1 AND ExpiresAt > @Now",
                GetConnection());
            AddParameter(command, "@ID", SqlDbType.Int, banId);
            AddParameter(command, "@Now", SqlDbType.DateTime2, DateTime.UtcNow);

            if (fieldName.Equals("Reason", StringComparison.OrdinalIgnoreCase))
                AddParameter(command, "@Value", SqlDbType.NVarChar, 500,
                    ValidateText(newValue, "Reason", 500));
            else if (fieldName.Equals("ExpiresAt", StringComparison.OrdinalIgnoreCase))
            {
                if (!DateTime.TryParse(
                        newValue,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out DateTime expiry) ||
                    expiry.ToUniversalTime() <= DateTime.UtcNow)
                    throw new ArgumentException(
                        "Ban expiry must be a valid future date and time.");
                AddParameter(command, "@Value", SqlDbType.DateTime2,
                    expiry.ToUniversalTime());
            }
            else
                throw new ArgumentException(
                    "Only Reason and ExpiresAt can be edited for an active ban.",
                    nameof(fieldName));

            return command.ExecuteNonQuery();
        }

        private int UpdateMatchAlertField(
            long alertId,
            string fieldName,
            string newValue)
        {
            using SqlCommand command = new SqlCommand(
                "UPDATE dbo.MatchAlert SET " + GetAlertColumn(fieldName) +
                " = @Value WHERE AlertID = @ID",
                GetConnection());
            AddParameter(command, "@ID", SqlDbType.BigInt, alertId);

            if (fieldName.Equals("AlertType", StringComparison.OrdinalIgnoreCase))
                AddParameter(command, "@Value", SqlDbType.NVarChar, 50,
                    ValidateText(newValue, "Alert type", 50));
            else if (fieldName.Equals("Message", StringComparison.OrdinalIgnoreCase))
                AddParameter(command, "@Value", SqlDbType.NVarChar, 500,
                    ValidateText(newValue, "Message", 500));
            else
                throw new ArgumentException(
                    "Only AlertType and Message can be edited.",
                    nameof(fieldName));

            return command.ExecuteNonQuery();
        }

        private static string GetPlayerColumn(string fieldName)
        {
            if (fieldName.Equals("Username", StringComparison.OrdinalIgnoreCase))
                return "Username";
            if (fieldName.Equals("Region", StringComparison.OrdinalIgnoreCase))
                return "Region";
            if (fieldName.Equals("SkillRating", StringComparison.OrdinalIgnoreCase))
                return "SkillRating";
            if (fieldName.Equals("Status", StringComparison.OrdinalIgnoreCase))
                return "Status";
            throw new ArgumentException("This player field cannot be edited.", nameof(fieldName));
        }

        private static string GetQueueColumn(string fieldName)
        {
            if (fieldName.Equals("Region", StringComparison.OrdinalIgnoreCase))
                return "Region";
            if (fieldName.Equals("SkillRating", StringComparison.OrdinalIgnoreCase))
                return "SkillRating";
            throw new ArgumentException(
                "Only Region and SkillRating can be edited for a waiting queue entry.",
                nameof(fieldName));
        }

        private static string GetBanColumn(string fieldName)
        {
            if (fieldName.Equals("Reason", StringComparison.OrdinalIgnoreCase))
                return "Reason";
            if (fieldName.Equals("ExpiresAt", StringComparison.OrdinalIgnoreCase))
                return "ExpiresAt";
            throw new ArgumentException(
                "Only Reason and ExpiresAt can be edited for an active ban.",
                nameof(fieldName));
        }

        private static string GetAlertColumn(string fieldName)
        {
            if (fieldName.Equals("AlertType", StringComparison.OrdinalIgnoreCase))
                return "AlertType";
            if (fieldName.Equals("Message", StringComparison.OrdinalIgnoreCase))
                return "Message";
            throw new ArgumentException(
                "Only AlertType and Message can be edited.",
                nameof(fieldName));
        }

        private static string ValidateText(
            string value,
            string label,
            int maximumLength)
        {
            string trimmed = value.Trim();
            if (trimmed.Length == 0)
                throw new ArgumentException(label + " cannot be empty.");
            if (trimmed.Length > maximumLength)
                throw new ArgumentException(
                    label + " cannot exceed " + maximumLength + " characters.");
            return trimmed;
        }

        private static int ParseNonNegativeInt(string value, string label)
        {
            if (!int.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int parsed) ||
                parsed < 0)
                throw new ArgumentException(label + " must be a non-negative integer.");
            return parsed;
        }

        public async Task<List<Matche>> ProcessRegionalQueuesConcurrentlyAsync()
        {
            string[] regions;
            lock (_databaseLock)
            {
                List<string> found = new List<string>();
                using SqlCommand command = new SqlCommand(
                    @"SELECT DISTINCT Region FROM dbo.MatchmakingQueue WHERE Status = N'Waiting'",
                    GetConnection());
                using SqlDataReader reader = command.ExecuteReader();
                while (reader.Read())
                    found.Add(reader.GetString(0));
                regions = found.ToArray();
            }
            Matche?[] matches = await Task.WhenAll(regions
                .Select(region => Task.Run(() => FormMatch(region)))).ConfigureAwait(false);
            return matches.Where(match => match != null).Select(match => match!).ToList();
        }

        public async Task StartContinuousMatchmakingAsync(
            TimeSpan interval, CancellationToken cancellationToken)
        {
            if (interval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(interval));
            while (!cancellationToken.IsCancellationRequested)
            {
                await ProcessRegionalQueuesConcurrentlyAsync().ConfigureAwait(false);
                try
                {
                    await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        public void FlushEventRecords() => _eventBatchWriter.FlushEvents();

        public void RaiseMatchAlert(int matchId, string alertType, string message,
            string newMatchStatus) =>
            _matchAlertService.RaiseAlert(matchId, alertType, message, newMatchStatus);

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            try
            {
                FlushEventRecords();
            }
            finally
            {
                lock (_databaseLock)
                {
                    if (_connection != null)
                    {
                        DBConnection.CloseConnection(_connection);
                        _connection = null;
                    }
                }
            }
        }

        private static SqlConnection GetConnection()
        {
            _connection = DBConnection.getConnection();
            return _connection;
        }

        private static void AddParameter(SqlCommand command, string name,
            SqlDbType type, object value)
        {
            command.Parameters.Add(name, type).Value = value;
        }

        private static void AddParameter(SqlCommand command, string name,
            SqlDbType type, int size, object value)
        {
            command.Parameters.Add(name, type, size).Value = value;
        }

        private static void Rollback(SqlTransaction transaction, Exception operationException)
        {
            try
            {
                transaction.Rollback();
            }
            catch (Exception rollbackException)
            {
                throw new AggregateException(
                    "The database operation and its rollback both failed.",
                    operationException, rollbackException);
            }
        }
    }
}
